using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

public sealed class Profile
{
    public long Chalk, Gold;
    public List<(string item, int serial)> Owned = new();
    public string Cue, Table, Balls;
    public string[] Loadout = Array.Empty<string>();
    public int FirstBonus;   // the multiplier the next gold pack gets (0 = none: a pack was bought already)
}

/// <summary>
/// Chalk and gold. Every change is one ledger row written in the same transaction as the balance,
/// with the wallet row locked; the idempotency key turns a retried request into a no-op.
/// Purchases spend from here; nothing ever leaves the game (no cash-out, no transfers, no bets).
/// </summary>
public sealed class Wallet
{
    public enum Outcome { Ok, AlreadyDone, NotEnough, Owned, SoldOut, NotForSale, UnknownItem, NotOwned, ReceiptUsed, BundleOnly, PackOnly, NotAvailable, IapOnly, Once, BadSlot, VipOnly }

    private readonly Db _db;
    private readonly Economy _econ;
    private readonly GameOptions _o;
    private readonly TimeProvider _time;

    public Wallet(Db db, Economy econ, GameOptions o, TimeProvider time) { _db = db; _econ = econ; _o = o; _time = time; }

    /// <summary>
    /// Moves a balance inside an open transaction. Returns the new balance, or null when this idempotency
    /// key was already used. Throws <see cref="NotEnoughException"/> when a spend would go below zero.
    /// </summary>
    public static async Task<long?> Post(NpgsqlConnection c, NpgsqlTransaction tx, string player, string currency, long amount,
        string reason, string idemKey, bool allowNegative, CancellationToken ct)
    {
        await using (var ins = new NpgsqlCommand("INSERT INTO wallets (player_id, currency) VALUES ($1, $2) ON CONFLICT DO NOTHING", c, tx))
        {
            ins.Parameters.AddWithValue(player); ins.Parameters.AddWithValue(currency);
            await ins.ExecuteNonQueryAsync(ct);
        }
        long balance;
        await using (var sel = new NpgsqlCommand("SELECT balance FROM wallets WHERE player_id = $1 AND currency = $2 FOR UPDATE", c, tx))
        {
            sel.Parameters.AddWithValue(player); sel.Parameters.AddWithValue(currency);
            balance = (long)(await sel.ExecuteScalarAsync(ct))!;
        }
        await using (var seen = new NpgsqlCommand("SELECT 1 FROM ledger WHERE idem_key = $1", c, tx))
        {
            seen.Parameters.AddWithValue(idemKey);
            if (await seen.ExecuteScalarAsync(ct) != null) return null;
        }
        long next = balance + amount;
        if (next < 0 && amount < 0 && !allowNegative) throw new NotEnoughException();
        await using (var upd = new NpgsqlCommand("UPDATE wallets SET balance = $3 WHERE player_id = $1 AND currency = $2", c, tx))
        {
            upd.Parameters.AddWithValue(player); upd.Parameters.AddWithValue(currency); upd.Parameters.AddWithValue(next);
            await upd.ExecuteNonQueryAsync(ct);
        }
        await using (var led = new NpgsqlCommand(
            "INSERT INTO ledger (player_id, currency, amount, balance_after, reason, idem_key) VALUES ($1, $2, $3, $4, $5, $6)", c, tx))
        {
            led.Parameters.AddWithValue(player); led.Parameters.AddWithValue(currency); led.Parameters.AddWithValue(amount);
            led.Parameters.AddWithValue(next); led.Parameters.AddWithValue(reason); led.Parameters.AddWithValue(idemKey);
            await led.ExecuteNonQueryAsync(ct);
        }
        return next;
    }

    public sealed class NotEnoughException : Exception { }

    /// <summary>Adds chalk or gold once per idempotency key. Returns the new balance, or null when the key was used before.</summary>
    public async Task<long?> Credit(string player, string currency, long amount, string reason, string idemKey, CancellationToken ct = default)
    {
        if (amount <= 0) return null;
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        long? balance = await Post(c, tx, player, currency, amount, reason, idemKey, false, ct);
        await tx.CommitAsync(ct);
        return balance;
    }

    public async Task<Profile> Profile(Player p, CancellationToken ct = default)
    {
        var profile = new Profile();
        await using var c = await _db.Open(ct);
        await using (var cmd = new NpgsqlCommand("SELECT currency, balance FROM wallets WHERE player_id = $1", c))
        {
            cmd.Parameters.AddWithValue(p.Id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                if (r.GetString(0) == "chalk") profile.Chalk = r.GetInt64(1); else profile.Gold = r.GetInt64(1);
        }
        foreach (var item in _econ.Items.Values.Where(i => i.free)) profile.Owned.Add((item.id, 0));
        await using (var cmd = new NpgsqlCommand("SELECT item_id, serial FROM inventory WHERE player_id = $1 ORDER BY acquired_at, item_id", c))
        {
            cmd.Parameters.AddWithValue(p.Id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) profile.Owned.Add((r.GetString(0), r.GetInt32(1)));
        }
        // an emote pack is never stored: it shows as owned once all of its emotes are
        var have = profile.Owned.Select(o => o.item).ToHashSet();
        foreach (CatalogItem pack in _econ.Items.Values.Where(i => i.IsPack))
            if (_econ.PackItems(pack.id).All(i => have.Contains(i.id))) profile.Owned.Add((pack.id, 0));
        // the profile is sent after every change (purchase, reward, aura): refresh the cached loadout from the rows here
        p.IsVip = await Vip.ActiveUntil(c, null, p.Id, _time.GetUtcNow(), ct) != null;   // the badge and the extra shelf follow the subscription
        Accounts.SetLoadout(p, await Inventory.Rows(c, null, p.Id, ct), _econ);
        profile.Loadout = p.Loadout;
        if (_econ.FirstPurchaseMultiplier > 1 && await FirstGoldPack(c, null, p.Id, ct)) profile.FirstBonus = _econ.FirstPurchaseMultiplier;
        profile.Cue = p.Cue; profile.Table = p.Table; profile.Balls = p.Balls;
        return profile;
    }

    private static bool GoodKey(string key) => !string.IsNullOrEmpty(key) && key.Length <= 64;
    private static string SpendKey(Player p, string key) => "buy:" + p.Id + ":" + key;

    private static async Task<bool> KeyUsed(NpgsqlConnection c, NpgsqlTransaction tx, string idemKey, CancellationToken ct)
    {
        await using var seen = new NpgsqlCommand("SELECT 1 FROM ledger WHERE idem_key = $1", c, tx);
        seen.Parameters.AddWithValue(idemKey);
        return await seen.ExecuteScalarAsync(ct) != null;
    }

    /// <summary>
    /// Buys a cosmetic with its listed currency, or a bundle (<paramref name="code"/> = bundle id) with gold.
    /// <paramref name="key"/> is the client's idempotency key: a retried request is a no-op.
    /// Everything (stock, spend, items, extra gold, aura) happens in one transaction: all of it or none.
    /// </summary>
    public async Task<Outcome> Buy(Player p, string code, string key, CancellationToken ct = default)
    {
        if (code != null && _econ.Bundles.TryGetValue(code, out Bundle bundle)) return await BuyBundle(p, bundle, key, ct);
        if (code == null || !_econ.Items.TryGetValue(code, out CatalogItem item)) return Outcome.UnknownItem;
        if (item.free || item.isDefault) return Outcome.Owned;
        if (item.earnOnly || item.hidden) return Outcome.NotForSale;
        if (item.bundleOnly) return Outcome.BundleOnly;
        if (!string.IsNullOrEmpty(item.pack)) return Outcome.PackOnly;
        if ((item.chalk > 0) == (item.gold > 0)) return Outcome.NotForSale;
        if (!GoodKey(key)) return Outcome.NotForSale;
        string currency = item.chalk > 0 ? "chalk" : "gold";
        long price = item.chalk > 0 ? item.chalk : item.gold;

        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await Inventory.LockPlayer(c, tx, p.Id, ct);
        if (await KeyUsed(c, tx, SpendKey(p, key), ct)) return Outcome.AlreadyDone;
        // stock first, then the wallet: every purchase takes its locks in that order
        Inventory.Grant g = await Inventory.GrantOne(c, tx, _econ, p.Id, item, "shop", ct);
        if (g == Inventory.Grant.Owned) return Outcome.Owned;
        if (g == Inventory.Grant.SoldOut) return Outcome.SoldOut;
        try
        {
            if (await Post(c, tx, p.Id, currency, -price, "buy:" + item.id, SpendKey(p, key), false, ct) == null) return Outcome.AlreadyDone;
        }
        catch (NotEnoughException) { return Outcome.NotEnough; }
        await Inventory.CheckAuras(c, tx, _econ, p.Id, ct);
        await tx.CommitAsync(ct);
        return Outcome.Ok;
    }

    /// <summary>Whether an event (economy.json "events") is running now, or forced open by Game:OpenEvents.</summary>
    public bool EventOpen(string id)
    {
        if (_o.EventForcedOpen(id)) return true;
        if (id == null || !_econ.Events.TryGetValue(id, out EventWindow w)) return false;
        DateTimeOffset now = _time.GetUtcNow();
        return now >= w.from && now < w.to;
    }

    private async Task<Outcome> BuyBundle(Player p, Bundle b, string key, CancellationToken ct)
    {
        if (b.hidden) return Outcome.NotAvailable;
        if (b.availability == "once_per_account") return Outcome.IapOnly;   // real money only: see GrantBundlePurchase
        if (b.priceGold <= 0) return Outcome.NotForSale;
        if (b.availability == "event" && !EventOpen(b.Event)) return Outcome.NotAvailable;
        if (!GoodKey(key)) return Outcome.NotForSale;

        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await Inventory.LockPlayer(c, tx, p.Id, ct);
        if (await KeyUsed(c, tx, SpendKey(p, key), ct)) return Outcome.AlreadyDone;
        HashSet<string> owned = await Inventory.Owned(c, tx, _econ, p.Id, ct);
        int price = _econ.BundlePrice(b, owned.Contains);
        if (price <= 0) return Outcome.Owned;
        if (b.availability == "limited" && b.limited > 0 && await Inventory.TakeCopy(c, tx, b.id, b.limited, ct) == null) return Outcome.SoldOut;
        // a bundle that follows a numbered item is gone when that item is, even for someone who owns it already
        if (!string.IsNullOrEmpty(b.follows) && owned.Contains(b.follows)
            && !await Inventory.HasCopies(c, tx, b.follows, _econ.Items[b.follows].limited, ct)) return Outcome.SoldOut;
        // stock counters in one fixed order, so two bundle purchases cannot wait on each other
        foreach (string id in b.items.Where(i => !owned.Contains(i)).OrderBy(i => i, StringComparer.Ordinal))
            if (await Inventory.GrantOne(c, tx, _econ, p.Id, _econ.Items[id], "bundle:" + b.id, ct) == Inventory.Grant.SoldOut) return Outcome.SoldOut;
        try
        {
            if (await Post(c, tx, p.Id, "gold", -price, "bundle:" + b.id, SpendKey(p, key), false, ct) == null) return Outcome.AlreadyDone;
        }
        catch (NotEnoughException) { return Outcome.NotEnough; }
        if (b.gold > 0) await Post(c, tx, p.Id, "gold", b.gold, "bundle:" + b.id, "bundle_gold:" + p.Id + ":" + key, false, ct);
        await Inventory.CheckAuras(c, tx, _econ, p.Id, ct);
        await tx.CommitAsync(ct);
        return Outcome.Ok;
    }

    /// <summary>Gives a cosmetic that is not sold (season and tournament rewards). Numbered items take their serial.</summary>
    public async Task GrantItem(Player p, string itemId, string source, CancellationToken ct = default)
    {
        if (!_econ.Items.TryGetValue(itemId, out CatalogItem item)) return;
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        if (await Inventory.GrantOne(c, tx, _econ, p.Id, item, source, ct) == Inventory.Grant.Granted) await Inventory.CheckAuras(c, tx, _econ, p.Id, ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>
    /// Puts an owned item in a slot (<paramref name="slot"/> empty = the item's own slot; an emote goes to the first empty
    /// emote slot, and moves when it is already in another one). An empty <paramref name="itemId"/> empties a slot that has no default.
    /// </summary>
    public async Task<Outcome> Equip(Player p, string itemId, string slot, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(slot)) slot = null;
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        Dictionary<string, string> rows = await Inventory.Rows(c, tx, p.Id, ct);
        if (string.IsNullOrEmpty(itemId))
        {
            if (slot == null || !Economy.Clearable(slot)) return Outcome.BadSlot;
            await Inventory.SetSlot(c, tx, p.Id, slot, "", ct);   // "" rather than no row: an emptied emote slot must not fall back to its default
        }
        else
        {
            if (!_econ.Items.TryGetValue(itemId, out CatalogItem item)) return Outcome.UnknownItem;
            if (item.IsPack || (slot != null && !Economy.Fits(item, slot))) return Outcome.BadSlot;
            if (slot == "room_shelf2" && await Vip.ActiveUntil(c, tx, p.Id, _time.GetUtcNow(), ct) == null) return Outcome.VipOnly;
            if (!item.free)
            {
                await using var owned = new NpgsqlCommand("SELECT 1 FROM inventory WHERE player_id = $1 AND item_id = $2", c, tx);
                owned.Parameters.AddWithValue(p.Id); owned.Parameters.AddWithValue(itemId);
                if (await owned.ExecuteScalarAsync(ct) == null) return Outcome.NotOwned;
            }
            if (item.slot == "emote")
            {
                string[] now = _econ.Loadout(rows);
                string at = Economy.EmoteSlots.FirstOrDefault(e => Economy.InSlot(now, e) == itemId);
                slot ??= at ?? Economy.EmoteSlots.FirstOrDefault(e => Economy.InSlot(now, e) == null);
                if (slot == null) return Outcome.BadSlot;   // all four are in use: the client names the one to replace
                if (at != null && at != slot) await Inventory.SetSlot(c, tx, p.Id, at, "", ct);
            }
            slot ??= item.slot;
            await Inventory.SetSlot(c, tx, p.Id, slot, itemId, ct);
        }
        Dictionary<string, string> after = await Inventory.Rows(c, tx, p.Id, ct);
        await tx.CommitAsync(ct);
        Accounts.SetLoadout(p, after, _econ);
        return Outcome.Ok;
    }

    /// <summary>
    /// Credits a verified store purchase. A store transaction is granted once, to one account, ever:
    /// replaying it to the same account is a harmless no-op, offering it from another account is refused.
    /// </summary>
    public async Task<Outcome> GrantPurchase(Player p, string store, string transactionId, GoldPack pack, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await Inventory.LockPlayer(c, tx, p.Id, ct);
        // the first gold pack of an account counts double (economy.json firstPurchaseMultiplier); the purchases row holds
        // all the gold it gave, so a refund takes the bonus back too
        int gold = pack.gold * (await FirstGoldPack(c, tx, p.Id, ct) ? _econ.FirstPurchaseMultiplier : 1);
        Outcome? seen = await RecordPurchase(c, tx, p, store, transactionId, pack.product, gold, ct);
        if (seen != null) return seen.Value;
        await Post(c, tx, p.Id, "gold", gold, "iap:" + pack.product, "iap:" + store + ":" + transactionId, false, ct);
        await tx.CommitAsync(ct);
        return Outcome.Ok;
    }

    /// <summary>
    /// A bundle bought for real money (the starter bundle): once per account. Its items and its gold, recorded like a gold pack
    /// (the purchases row holds the bundle's gold, so a refund takes that gold back; the items stay).
    /// </summary>
    public async Task<Outcome> GrantBundlePurchase(Player p, string store, string transactionId, Bundle b, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await Inventory.LockPlayer(c, tx, p.Id, ct);
        if (b.availability == "once_per_account")
        {
            await using var once = new NpgsqlCommand("SELECT 1 FROM purchases WHERE player_id = $1 AND product_id = $2 AND NOT (store = $3 AND transaction_id = $4)", c, tx);
            once.Parameters.AddWithValue(p.Id); once.Parameters.AddWithValue(b.product); once.Parameters.AddWithValue(store); once.Parameters.AddWithValue(transactionId);
            if (await once.ExecuteScalarAsync(ct) != null) return Outcome.Once;
        }
        Outcome? seen = await RecordPurchase(c, tx, p, store, transactionId, b.product, b.gold, ct);
        if (seen != null) return seen.Value;
        // real money was paid: an item whose stock ran out is skipped rather than refusing the whole purchase
        foreach (string id in b.items.OrderBy(i => i, StringComparer.Ordinal))
            await Inventory.GrantOne(c, tx, _econ, p.Id, _econ.Items[id], "iap:" + b.id, ct);
        if (b.gold > 0) await Post(c, tx, p.Id, "gold", b.gold, "iap:" + b.product, "iap:" + store + ":" + transactionId, false, ct);
        await Inventory.CheckAuras(c, tx, _econ, p.Id, ct);
        await tx.CommitAsync(ct);
        return Outcome.Ok;
    }

    /// <summary>Has this account never bought a gold pack (so the next one is its first)?</summary>
    public async Task<bool> FirstGoldPack(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT 1 FROM purchases WHERE player_id = $1 AND product_id = ANY($2) LIMIT 1", c, tx);
        cmd.Parameters.AddWithValue(playerId);
        cmd.Parameters.AddWithValue(_econ.GoldPacks.Select(g => g.product).ToArray());
        return await cmd.ExecuteScalarAsync(ct) == null;
    }

    /// <summary>Writes the purchases row. null = new; otherwise AlreadyDone (same account) or ReceiptUsed (another one).</summary>
    private static async Task<Outcome?> RecordPurchase(NpgsqlConnection c, NpgsqlTransaction tx, Player p, string store, string transactionId,
        string product, int gold, CancellationToken ct)
    {
        await using (var ins = new NpgsqlCommand(
            "INSERT INTO purchases (store, transaction_id, player_id, product_id, gold) VALUES ($1, $2, $3, $4, $5) ON CONFLICT DO NOTHING RETURNING player_id", c, tx))
        {
            ins.Parameters.AddWithValue(store); ins.Parameters.AddWithValue(transactionId); ins.Parameters.AddWithValue(p.Id);
            ins.Parameters.AddWithValue(product); ins.Parameters.AddWithValue(gold);
            if (await ins.ExecuteScalarAsync(ct) is string) return null;
        }
        await using var who = new NpgsqlCommand("SELECT player_id FROM purchases WHERE store = $1 AND transaction_id = $2", c, tx);
        who.Parameters.AddWithValue(store); who.Parameters.AddWithValue(transactionId);
        object existing = await who.ExecuteScalarAsync(ct);
        return existing is string id && id == p.Id ? Outcome.AlreadyDone : Outcome.ReceiptUsed;
    }

    /// <summary>The store refunded a purchase: the gold goes back out, even if that leaves the balance below zero.</summary>
    public async Task<string> Refund(string store, string transactionId, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        string player = null;
        int gold = 0;
        await using (var upd = new NpgsqlCommand(
            "UPDATE purchases SET status = 'refunded' WHERE store = $1 AND transaction_id = $2 AND status = 'granted' RETURNING player_id, gold", c, tx))
        {
            upd.Parameters.AddWithValue(store); upd.Parameters.AddWithValue(transactionId);
            await using var r = await upd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) { player = r.IsDBNull(0) ? null : r.GetString(0); gold = r.GetInt32(1); }
        }
        if (player != null) await Post(c, tx, player, "gold", -gold, "refund", "refund:" + store + ":" + transactionId, true, ct);
        await tx.CommitAsync(ct);
        return player;
    }
}
