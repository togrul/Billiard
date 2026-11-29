using System.Globalization;
using System.Text.Json;
using Kiy.Core;
using Kiy.Server.Data;
using Kiy.Server.Store;
using Npgsql;

namespace Kiy.Server;

/// <summary>
/// economy.json "vip": the monthly subscription. Everything it gives is looks or convenience: gold once a day, a badge and
/// name colour others see, one more showcase shelf in the profile room, and one VIP-only cosmetic a month that stays. It never
/// touches a shot, matchmaking or rating (docs/adr/0003).
/// </summary>
public sealed class VipConfig
{
    public string product { get; set; }                 // store SKU of the auto-renewable subscription (same id on both stores)
    public decimal priceUsd { get; set; }               // what the store page says; the store itself shows the local price
    public int periodDays { get; set; } = 30;           // the dev fake store's period; the real stores send their own expiry
    public int graceDays { get; set; } = 16;            // the dev fake store's grace period ("vip_dev grace")
    public int dailyGold { get; set; }                  // claimed in the lobby, once per UTC day while active
    public string badge { get; set; }                   // catalog item (slot "vip"): badge and name colour, never owned
    public int extraShowcase { get; set; } = 1;         // shelves beyond the normal one (the server knows one: room_shelf2)
    public Dictionary<string, string> monthly { get; set; } = new();   // "2026-12" → the VIP-only frame or nameplate of that month

    public void Validate(Economy econ)
    {
        void Fail(string what) => throw new InvalidOperationException("economy: vip " + what);
        if (string.IsNullOrWhiteSpace(product)) Fail("needs a product");
        if (econ.GoldPacks.Any(p => p.product == product) || econ.Bundles.Values.Any(b => b.product == product)) Fail("product is sold as something else");
        if (dailyGold < 0 || periodDays < 1 || graceDays < 0) Fail("values below zero");
        if (string.IsNullOrEmpty(badge) || !econ.Items.TryGetValue(badge, out CatalogItem b) || b.slot != "vip") Fail("badge must be a catalog item in slot \"vip\"");
        foreach (var (month, id) in monthly)
        {
            if (!DateTime.TryParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) Fail("month " + month + " is not yyyy-MM");
            if (!econ.Items.TryGetValue(id, out CatalogItem it) || it.slot is not ("frame" or "nameplate") || !it.earnOnly)
                Fail("monthly item " + id + " must be an earn-only frame or nameplate");
        }
    }
}

/// <summary>What the phone's VIP page shows ("vip" message, data).</summary>
public sealed class VipDto
{
    public bool active, autoRenew, claimable, monthOwned;
    public long expiresAt;               // unix seconds (0 = never subscribed)
    public string state = "none", store, product, monthItem, badge;
    public int dailyGold, periodDays;
    public double priceUsd;
}

/// <summary>
/// The VIP entitlement. A store subscription (verified on the server, Store/Subscriptions.cs) becomes a vip_subscriptions row
/// with an expiry; renewals move the expiry, a cancellation only stops the next renewal (it runs to the end of the period),
/// grace keeps it running, a refund ends it at once and takes back the month's item it gave. Gold goes through Wallet.Post.
/// </summary>
public sealed class Vip
{
    public static readonly HashSet<string> Messages = new() { "vip", "vip_claim", "vip_dev" };

    private readonly Db _db;
    private readonly Economy _econ;
    private readonly TimeProvider _time;
    private readonly Lobby _lobby;
    private readonly IServiceProvider _services;
    private readonly ILogger<Vip> _log;
    private readonly Dictionary<string, ISubscriptionVerifier> _verifiers;
    private readonly bool _allowFake;

    public Vip(Db db, Economy econ, TimeProvider time, Lobby lobby, IServiceProvider services, IEnumerable<ISubscriptionVerifier> verifiers,
        IConfiguration config, ILogger<Vip> log)
    {
        _db = db; _econ = econ; _time = time; _lobby = lobby; _services = services; _log = log;
        _allowFake = config.GetValue<bool>("Store:AllowFake");
        _verifiers = verifiers.Where(v => v.Store != "fake" || _allowFake).ToDictionary(v => v.Store);
    }

    public enum Outcome { Ok, ReceiptUsed, NotActive, AlreadyClaimed }

    private DateTimeOffset Now => _time.GetUtcNow();

    public bool IsProduct(string product) => _econ.Vip != null && !string.IsNullOrEmpty(product) && product == _econ.Vip.product;

    // ---------------------------------------------------------------- the wire

    public async Task Handle(Session s, Msg m, CancellationToken ct)
    {
        Player p = s.Player;
        switch (m.t)
        {
            case "vip":
                await SendState(s, null, ct);
                break;
            case "vip_claim":
            {
                var (outcome, gold) = await Claim(p, ct);
                if (outcome == Outcome.NotActive) s.Error("vip_inactive");
                else if (outcome == Outcome.AlreadyClaimed) s.Error("vip_claimed");
                else s.Send(new Msg { t = "vip_claimed", gold = gold });
                await SendState(s, null, ct);
                await Profile(s, ct);
                break;
            }
            case "vip_dev":
                // the dev fake store only: what the real stores do over a month, at once
                if (!_allowFake) { s.Error("not_available"); break; }
                if (!await Dev(p, m.code, ct)) s.Error("vip_inactive");
                await SendState(s, null, ct);
                await Profile(s, ct);
                break;
        }
    }

    /// <summary>"iap" for the VIP product (Shop routes it here): verify with the store, then the entitlement.</summary>
    public async Task Purchase(Session s, Msg m, CancellationToken ct)
    {
        if (m.store == null || !_verifiers.TryGetValue(m.store, out ISubscriptionVerifier verifier)) { s.Error("unknown_store"); return; }
        SubscriptionInfo info;
        try { info = await verifier.VerifySubscriptionAsync(_econ.Vip.product, m.receipt, ct); }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            _log.LogWarning(e, "store {Store} unreachable", m.store);
            s.Error("store_unreachable");   // the phone keeps the purchase pending and retries
            return;
        }
        if (!info.Valid) { s.Error("iap_" + info.Error); return; }
        if (await Activate(s.Player, m.store, info, ct) == Outcome.ReceiptUsed) { s.Error("receipt_used"); return; }
        await SendState(s, m.receipt, ct);   // the receipt tells the phone to finish the store transaction
        await Profile(s, ct);
    }

    public async Task SendState(Session s, string receipt, CancellationToken ct)
    {
        VipDto dto = await State(s.Player, ct);
        s.Send(new Msg { t = "vip", data = JsonSerializer.Serialize(dto, Progress.Json), receipt = receipt, product = dto.product });
    }

    private Task Profile(Session s, CancellationToken ct) => _services.GetRequiredService<Shop>().SendProfile(s, ct);

    // ---------------------------------------------------------------- entitlement

    /// <summary>When the player's VIP ends, or null when it does not run now.</summary>
    public static async Task<DateTimeOffset?> ActiveUntil(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, DateTimeOffset now, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT max(expires_at) FROM vip_subscriptions WHERE player_id = $1 AND state <> 'refunded' AND expires_at > $2", c, tx);
        cmd.Parameters.AddWithValue(playerId); cmd.Parameters.AddWithValue(now);
        return await cmd.ExecuteScalarAsync(ct) is DateTime t ? new DateTimeOffset(DateTime.SpecifyKind(t, DateTimeKind.Utc)) : null;
    }

    /// <summary>Which of these players are VIP now (league tables).</summary>
    public static async Task<HashSet<string>> ActiveAmong(NpgsqlConnection c, IReadOnlyCollection<string> ids, DateTimeOffset now, CancellationToken ct)
    {
        var set = new HashSet<string>();
        if (ids.Count == 0) return set;
        await using var cmd = new NpgsqlCommand("SELECT DISTINCT player_id FROM vip_subscriptions WHERE player_id = ANY($1) AND state <> 'refunded' AND expires_at > $2", c);
        cmd.Parameters.AddWithValue(ids.ToArray()); cmd.Parameters.AddWithValue(now);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) set.Add(r.GetString(0));
        return set;
    }

    /// <summary>
    /// The loadout others see: the badge ("vip=&lt;badge item&gt;") while VIP, and the extra shelf only then. Any "vip" row a
    /// player managed to equip is dropped: the badge comes from the subscription alone.
    /// </summary>
    public static string[] Decorate(string[] loadout, bool vip, Economy econ)
    {
        loadout ??= Array.Empty<string>();
        var list = loadout.Where(e => !e.StartsWith("vip=", StringComparison.Ordinal) && (vip || !e.StartsWith("room_shelf2=", StringComparison.Ordinal))).ToList();
        if (vip && econ.Vip != null && !string.IsNullOrEmpty(econ.Vip.badge)) list.Add("vip=" + econ.Vip.badge);
        return list.Count == loadout.Length && list.SequenceEqual(loadout) ? loadout : list.ToArray();
    }

    public async Task<VipDto> State(Player p, CancellationToken ct)
    {
        VipConfig cfg = _econ.Vip;
        var dto = new VipDto
        {
            product = cfg?.product, priceUsd = (double)(cfg?.priceUsd ?? 0), dailyGold = cfg?.dailyGold ?? 0, periodDays = cfg?.periodDays ?? 0,
            badge = cfg?.badge, monthItem = MonthItem(Now),
        };
        if (cfg == null) return dto;
        await using var c = await _db.Open(ct);
        await using (var cmd = new NpgsqlCommand(
            "SELECT store, expires_at, auto_renew, state FROM vip_subscriptions WHERE player_id = $1 ORDER BY (state <> 'refunded') DESC, expires_at DESC LIMIT 1", c))
        {
            cmd.Parameters.AddWithValue(p.Id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct))
            {
                var exp = new DateTimeOffset(DateTime.SpecifyKind(r.GetDateTime(1), DateTimeKind.Utc));
                dto.store = r.GetString(0); dto.expiresAt = exp.ToUnixTimeSeconds(); dto.autoRenew = r.GetBoolean(2); dto.state = r.GetString(3);
                dto.active = dto.state != "refunded" && exp > Now;
                if (!dto.active && dto.state is "active" or "canceled" or "grace") dto.state = "expired";
            }
        }
        if (dto.active)
        {
            await using var tx = await c.BeginTransactionAsync(ct);
            await GrantMonth(c, tx, p.Id, ct);   // the month's item: whoever is VIP in that month gets it, however they got here
            await tx.CommitAsync(ct);
            dto.claimable = !await KeyUsed(c, DailyKey(p.Id), ct);
        }
        if (dto.monthItem != null)
        {
            await using var own = new NpgsqlCommand("SELECT 1 FROM inventory WHERE player_id = $1 AND item_id = $2", c);
            own.Parameters.AddWithValue(p.Id); own.Parameters.AddWithValue(dto.monthItem);
            dto.monthOwned = await own.ExecuteScalarAsync(ct) != null;
        }
        return dto;
    }

    /// <summary>
    /// A verified purchase (or a renewal the phone sends again): the subscription is this account's from now on. Another account
    /// offering the same subscription is refused. A store's older transaction never moves the expiry back (only a refund does).
    /// </summary>
    public async Task<Outcome> Activate(Player p, string store, SubscriptionInfo info, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await Inventory.LockPlayer(c, tx, p.Id, ct);
        await using (var up = new NpgsqlCommand("""
            INSERT INTO vip_subscriptions (store, original_id, player_id, product_id, expires_at, auto_renew, state, last_tx)
            VALUES ($1, $2, $3, $4, $5, $6, $7, $8)
            ON CONFLICT (store, original_id) DO UPDATE SET
              expires_at = CASE WHEN EXCLUDED.state = 'refunded' OR vip_subscriptions.state = 'refunded' THEN EXCLUDED.expires_at
                                ELSE greatest(vip_subscriptions.expires_at, EXCLUDED.expires_at) END,
              state = CASE WHEN EXCLUDED.state <> 'refunded' AND vip_subscriptions.state <> 'refunded' AND vip_subscriptions.expires_at > EXCLUDED.expires_at
                           THEN vip_subscriptions.state ELSE EXCLUDED.state END,
              auto_renew = EXCLUDED.auto_renew, last_tx = EXCLUDED.last_tx, updated_at = now()
            WHERE vip_subscriptions.player_id = EXCLUDED.player_id
            RETURNING player_id
            """, c, tx))
        {
            up.Parameters.AddWithValue(store); up.Parameters.AddWithValue(info.OriginalId); up.Parameters.AddWithValue(p.Id);
            up.Parameters.AddWithValue(_econ.Vip.product); up.Parameters.AddWithValue(info.ExpiresAt); up.Parameters.AddWithValue(info.AutoRenew);
            up.Parameters.AddWithValue(info.State); up.Parameters.AddWithValue((object)info.TransactionId ?? DBNull.Value);
            if (await up.ExecuteScalarAsync(ct) is not string) return Outcome.ReceiptUsed;
        }
        if (await ActiveUntil(c, tx, p.Id, Now, ct) != null) await GrantMonth(c, tx, p.Id, ct);
        await tx.CommitAsync(ct);
        _log.LogInformation("vip {Store} {Original} for {Player}: {State} until {Expires}", store, info.OriginalId, p.Id, info.State, info.ExpiresAt);
        return Outcome.Ok;
    }

    /// <summary>
    /// What the store told us later (a notification, a renewal check): the known subscription takes this state and expiry as they
    /// are. Returns its player, or null for a subscription no account has shown us yet (the phone sends it with its next start).
    /// </summary>
    /// <param name="notify">tell the player's phone (false when the player's own request answers anyway)</param>
    public async Task<string> Apply(string store, SubscriptionInfo info, CancellationToken ct = default, bool notify = true)
    {
        if (info.State == "refunded") return await Revoke(store, info.OriginalId, ct, notify);
        string player;
        await using (var c = await _db.Open(ct))
        await using (var cmd = new NpgsqlCommand("""
            UPDATE vip_subscriptions SET expires_at = $3, auto_renew = $4, state = $5, last_tx = coalesce($6, last_tx), updated_at = now()
            WHERE store = $1 AND original_id = $2 AND state <> 'refunded' RETURNING player_id
            """, c))
        {
            cmd.Parameters.AddWithValue(store); cmd.Parameters.AddWithValue(info.OriginalId); cmd.Parameters.AddWithValue(info.ExpiresAt);
            cmd.Parameters.AddWithValue(info.AutoRenew); cmd.Parameters.AddWithValue(info.State); cmd.Parameters.AddWithValue((object)info.TransactionId ?? DBNull.Value);
            player = await cmd.ExecuteScalarAsync(ct) as string;
        }
        if (player != null && notify) await Changed(player, ct);
        return player;
    }

    /// <summary>
    /// The store refunded or revoked the subscription (<paramref name="id"/> = its original id, or its last transaction / order):
    /// it ends now, and the VIP item it gave in its last period goes back. Returns the player, or null when nothing was running.
    /// </summary>
    public async Task<string> Revoke(string store, string id, CancellationToken ct = default, bool notify = true)
    {
        if (string.IsNullOrEmpty(id)) return null;
        DateTimeOffset now = Now;
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        string player = null, original = null;
        await using (var cmd = new NpgsqlCommand("""
            UPDATE vip_subscriptions SET state = 'refunded', auto_renew = false, expires_at = least(expires_at, $3), updated_at = now()
            WHERE store = $1 AND (original_id = $2 OR last_tx = $2) AND state <> 'refunded' RETURNING player_id, original_id
            """, c, tx))
        {
            cmd.Parameters.AddWithValue(store); cmd.Parameters.AddWithValue(id); cmd.Parameters.AddWithValue(now);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) { player = r.GetString(0); original = r.GetString(1); }
        }
        if (player == null) return null;
        // the month item this subscription gave in its last period (a refund is of the latest charge)
        int period = Math.Max(1, _econ.Vip?.periodDays ?? 30);
        var taken = new List<string>();
        await using (var del = new NpgsqlCommand("DELETE FROM inventory WHERE player_id = $1 AND source = $2 AND acquired_at > $3 RETURNING item_id", c, tx))
        {
            del.Parameters.AddWithValue(player); del.Parameters.AddWithValue(Source(store, original)); del.Parameters.AddWithValue(now.AddDays(-period));
            await using var r = await del.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) taken.Add(r.GetString(0));
        }
        if (taken.Count > 0)
        {
            await using var off = new NpgsqlCommand("DELETE FROM equipped WHERE player_id = $1 AND item_id = ANY($2)", c, tx);
            off.Parameters.AddWithValue(player); off.Parameters.AddWithValue(taken.ToArray());
            await off.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        _log.LogInformation("vip {Store} {Original} refunded: ended for {Player}", store, original, player);
        if (notify) await Changed(player, ct);
        return player;
    }

    /// <summary>The daily gold: once per UTC day while VIP (the ledger key is the day), with the month's item if still missing.</summary>
    public async Task<(Outcome outcome, int gold)> Claim(Player p, CancellationToken ct = default)
    {
        VipConfig cfg = _econ.Vip;
        if (cfg == null) return (Outcome.NotActive, 0);
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await Inventory.LockPlayer(c, tx, p.Id, ct);
        if (await ActiveUntil(c, tx, p.Id, Now, ct) == null) return (Outcome.NotActive, 0);
        await GrantMonth(c, tx, p.Id, ct);
        if (cfg.dailyGold > 0 && await Wallet.Post(c, tx, p.Id, "gold", cfg.dailyGold, "vip_daily", DailyKey(p.Id), false, ct) == null)
        {
            await tx.CommitAsync(ct);   // the month's item may still have been given
            return (Outcome.AlreadyClaimed, 0);
        }
        await tx.CommitAsync(ct);
        return (Outcome.Ok, cfg.dailyGold);
    }

    private string DailyKey(string playerId) => "vip_daily:" + playerId + ":" + Now.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Source(string store, string original) => "vip:" + store + ":" + original;

    private string MonthItem(DateTimeOffset at) =>
        _econ.Vip != null && _econ.Vip.monthly.TryGetValue(at.UtcDateTime.ToString("yyyy-MM", CultureInfo.InvariantCulture), out string id) ? id : null;

    /// <summary>Gives this month's VIP item (kept forever) to a player whose VIP runs now; the source names the subscription.</summary>
    private async Task GrantMonth(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, CancellationToken ct)
    {
        string id = MonthItem(Now);
        if (id == null || !_econ.Items.TryGetValue(id, out CatalogItem item)) return;
        string source = null;
        await using (var cmd = new NpgsqlCommand(
            "SELECT store, original_id FROM vip_subscriptions WHERE player_id = $1 AND state <> 'refunded' AND expires_at > $2 ORDER BY expires_at DESC LIMIT 1", c, tx))
        {
            cmd.Parameters.AddWithValue(playerId); cmd.Parameters.AddWithValue(Now);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) source = Source(r.GetString(0), r.GetString(1));
        }
        if (source != null) await Inventory.GrantOne(c, tx, _econ, playerId, item, source, ct);
    }

    private static async Task<bool> KeyUsed(NpgsqlConnection c, string key, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT 1 FROM ledger WHERE idem_key = $1", c);
        cmd.Parameters.AddWithValue(key);
        return await cmd.ExecuteScalarAsync(ct) != null;
    }

    /// <summary>The fake store (dev): renew one period, cancel (runs to the end), grace, expire now, or refund.</summary>
    private async Task<bool> Dev(Player p, string what, CancellationToken ct)
    {
        string original = null;
        DateTimeOffset expires = default;
        await using (var c = await _db.Open(ct))
        await using (var cmd = new NpgsqlCommand(
            "SELECT original_id, expires_at FROM vip_subscriptions WHERE player_id = $1 AND store = 'fake' AND state <> 'refunded' ORDER BY expires_at DESC LIMIT 1", c))
        {
            cmd.Parameters.AddWithValue(p.Id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) { original = r.GetString(0); expires = new DateTimeOffset(DateTime.SpecifyKind(r.GetDateTime(1), DateTimeKind.Utc)); }
        }
        if (original == null) return false;
        VipConfig cfg = _econ.Vip;
        DateTimeOffset now = Now;
        SubscriptionInfo next = what switch
        {
            "renew" => new(true, original, original + ":r" + now.ToUnixTimeSeconds(), (expires > now ? expires : now).AddDays(cfg.periodDays), true, "active", null),
            "cancel" => new(true, original, null, expires, false, expires > now ? "canceled" : "expired", null),
            "grace" => new(true, original, null, now.AddDays(cfg.graceDays), true, "grace", null),
            "expire" => new(true, original, null, now, false, "expired", null),
            "refund" => new(true, original, null, now, false, "refunded", null),
            _ => null,
        };
        if (next == null) return false;
        return await Apply("fake", next, ct, notify: false) != null;
    }

    /// <summary>A subscription changed outside the player's own request: the cached badge and the phone follow.</summary>
    private async Task Changed(string playerId, CancellationToken ct)
    {
        Session s = _lobby.SessionOf(playerId);
        if (s != null)
        {
            await SendState(s, null, ct);
            await Profile(s, ct);
        }
        else _lobby.PushElsewhere(playerId, "profile");
    }

    // ---------------------------------------------------------------- admin

    /// <summary>The player's subscription for the admin panel (null = never subscribed).</summary>
    public static async Task<object> AdminStatus(NpgsqlConnection c, string playerId, DateTimeOffset now)
    {
        await using var cmd = new NpgsqlCommand("""
            SELECT store, original_id, product_id, expires_at, auto_renew, state, created_at FROM vip_subscriptions
            WHERE player_id = $1 ORDER BY (state <> 'refunded') DESC, expires_at DESC LIMIT 1
            """, c);
        cmd.Parameters.AddWithValue(playerId);
        await using var r = await cmd.ExecuteReaderAsync();
        if (!await r.ReadAsync()) return null;
        DateTime exp = DateTime.SpecifyKind(r.GetDateTime(3), DateTimeKind.Utc);
        string state = r.GetString(5);
        bool active = state != "refunded" && exp > now.UtcDateTime;
        return new
        {
            active, store = r.GetString(0), originalId = r.GetString(1), product = r.GetString(2), expiresAt = exp, autoRenew = r.GetBoolean(4),
            state = active || state == "refunded" ? state : "expired", since = r.GetDateTime(6),
        };
    }

    /// <summary>How many players are VIP right now (the admin dashboard).</summary>
    public static async Task<long> ActiveCount(NpgsqlConnection c, DateTimeOffset now)
    {
        await using var cmd = new NpgsqlCommand("SELECT count(DISTINCT player_id) FROM vip_subscriptions WHERE state <> 'refunded' AND expires_at > $1", c);
        cmd.Parameters.AddWithValue(now);
        return (long)(await cmd.ExecuteScalarAsync())!;
    }
}
