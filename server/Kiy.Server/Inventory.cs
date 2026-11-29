using Npgsql;

namespace Kiy.Server;

/// <summary>
/// Owning cosmetics, inside a transaction the caller holds: what a player owns, numbered and limited copies,
/// and the collection aura. Free items are owned by everyone and never stored; an emote pack is owned once
/// all of its emotes are. Used by purchases (<see cref="Wallet"/>) and rewards (<see cref="Progress"/>).
/// </summary>
public static class Inventory
{
    public enum Grant { Granted, Owned, SoldOut }

    /// <summary>
    /// Serialises one player's purchases (two bundles bought at once must not both see an item as missing).
    /// NO KEY UPDATE so that rows referencing the player (ledger, inventory) can still be written by others.
    /// </summary>
    public static async Task LockPlayer(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT 1 FROM players WHERE id = $1 FOR NO KEY UPDATE", c, tx);
        cmd.Parameters.AddWithValue(playerId);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Every item id the player owns: stored rows, free items and complete emote packs.</summary>
    public static async Task<HashSet<string>> Owned(NpgsqlConnection c, NpgsqlTransaction tx, Economy econ, string playerId, CancellationToken ct)
    {
        var owned = new HashSet<string>(econ.Items.Values.Where(i => i.free).Select(i => i.id));
        await using (var cmd = new NpgsqlCommand("SELECT item_id FROM inventory WHERE player_id = $1", c, tx))
        {
            cmd.Parameters.AddWithValue(playerId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) owned.Add(r.GetString(0));
        }
        foreach (CatalogItem pack in econ.Items.Values.Where(i => i.IsPack))
            if (econ.PackItems(pack.id).All(i => owned.Contains(i.id))) owned.Add(pack.id);
        return owned;
    }

    /// <summary>
    /// Takes the next copy of a limited stock (an item or a limited bundle): its number, or null when none is left.
    /// The counter only ever grows, so a refunded copy's number is never given again.
    /// </summary>
    public static async Task<int?> TakeCopy(NpgsqlConnection c, NpgsqlTransaction tx, string key, int total, CancellationToken ct)
    {
        await using (var ins = new NpgsqlCommand("INSERT INTO editions (item_id) VALUES ($1) ON CONFLICT DO NOTHING", c, tx))
        {
            ins.Parameters.AddWithValue(key);
            await ins.ExecuteNonQueryAsync(ct);
        }
        await using var next = new NpgsqlCommand("UPDATE editions SET sold = sold + 1 WHERE item_id = $1 AND sold < $2 RETURNING sold", c, tx);
        next.Parameters.AddWithValue(key); next.Parameters.AddWithValue(total);
        return await next.ExecuteScalarAsync(ct) is int sold ? sold : null;
    }

    /// <summary>Whether a limited stock still has copies (without taking one).</summary>
    public static async Task<bool> HasCopies(NpgsqlConnection c, NpgsqlTransaction tx, string key, int total, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT sold FROM editions WHERE item_id = $1", c, tx);
        cmd.Parameters.AddWithValue(key);
        return !(await cmd.ExecuteScalarAsync(ct) is int sold && sold >= total);
    }

    /// <summary>
    /// Gives one item (an emote pack gives its emotes) unless it is already owned. A limited item takes a copy from its stock;
    /// the serial is kept only when the item is numbered. A collection aura is put on at once.
    /// </summary>
    public static async Task<Grant> GrantOne(NpgsqlConnection c, NpgsqlTransaction tx, Economy econ, string playerId, CatalogItem item, string source, CancellationToken ct)
    {
        if (item.free) return Grant.Owned;
        if (item.IsPack)
        {
            bool any = false;
            foreach (CatalogItem e in econ.PackItems(item.id).OrderBy(i => i.id, StringComparer.Ordinal))
            {
                Grant g = await GrantOne(c, tx, econ, playerId, e, source, ct);
                if (g == Grant.SoldOut) return g;
                any |= g == Grant.Granted;
            }
            return any ? Grant.Granted : Grant.Owned;
        }
        await using (var has = new NpgsqlCommand("SELECT 1 FROM inventory WHERE player_id = $1 AND item_id = $2", c, tx))
        {
            has.Parameters.AddWithValue(playerId); has.Parameters.AddWithValue(item.id);
            if (await has.ExecuteScalarAsync(ct) != null) return Grant.Owned;
        }
        int serial = 0;
        if (item.limited > 0)
        {
            int? copy = await TakeCopy(c, tx, item.id, item.limited, ct);
            if (copy == null) return Grant.SoldOut;
            if (item.numbered) serial = copy.Value;
        }
        await using (var inv = new NpgsqlCommand("INSERT INTO inventory (player_id, item_id, serial, source) VALUES ($1, $2, $3, $4) ON CONFLICT DO NOTHING", c, tx))
        {
            inv.Parameters.AddWithValue(playerId); inv.Parameters.AddWithValue(item.id); inv.Parameters.AddWithValue(serial); inv.Parameters.AddWithValue(source);
            if (await inv.ExecuteNonQueryAsync(ct) == 0) return Grant.Owned;
        }
        if (item.slot == "aura") await SetSlot(c, tx, playerId, "aura", item.id, ct);
        return Grant.Granted;
    }

    /// <summary>Grants (and puts on) every collection aura whose required items the player now owns. Call after any gain.</summary>
    public static async Task CheckAuras(NpgsqlConnection c, NpgsqlTransaction tx, Economy econ, string playerId, CancellationToken ct)
    {
        var auras = econ.Items.Values.Where(i => i.IsAura).ToList();
        if (auras.Count == 0) return;
        HashSet<string> owned = await Owned(c, tx, econ, playerId, ct);
        foreach (CatalogItem aura in auras)
            if (!owned.Contains(aura.id) && aura.requires.All(owned.Contains))
                await GrantOne(c, tx, econ, playerId, aura, "collection", ct);
    }

    /// <summary>Equipped rows: slot → item ("" = the player emptied that slot on purpose).</summary>
    public static async Task<Dictionary<string, string>> Rows(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, CancellationToken ct)
    {
        var rows = new Dictionary<string, string>();
        await using var cmd = new NpgsqlCommand("SELECT slot, item_id FROM equipped WHERE player_id = $1", c, tx);
        cmd.Parameters.AddWithValue(playerId);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) rows[r.GetString(0)] = r.GetString(1);
        return rows;
    }

    /// <summary>
    /// The avatar picture and frame each of these players wears (lists show them: the leaderboard, friends, a club);
    /// a player who never chose one wears the default.
    /// </summary>
    public static async Task<Dictionary<string, (string avatar, string frame)>> Faces(NpgsqlConnection c, Economy econ, IReadOnlyCollection<string> ids, CancellationToken ct)
    {
        var faces = new Dictionary<string, (string avatar, string frame)>();
        string defAvatar = econ.DefaultFor("avatar"), defFrame = econ.DefaultFor("frame");
        foreach (string id in ids) faces[id] = (defAvatar, defFrame);
        if (ids.Count == 0) return faces;
        await using var cmd = new NpgsqlCommand("SELECT player_id, slot, item_id FROM equipped WHERE player_id = ANY($1) AND slot IN ('avatar', 'frame')", c);
        cmd.Parameters.AddWithValue(ids.ToArray());
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct))
        {
            string id = r.GetString(0), slot = r.GetString(1), item = r.GetString(2);
            if (!econ.Items.TryGetValue(item, out CatalogItem it) || !Economy.Fits(it, slot)) continue;
            var f = faces[id];
            faces[id] = slot == "avatar" ? (item, f.frame) : (f.avatar, item);
        }
        return faces;
    }

    public static async Task SetSlot(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, string slot, string itemId, CancellationToken ct)
    {
        await using var up = new NpgsqlCommand(
            "INSERT INTO equipped (player_id, slot, item_id) VALUES ($1, $2, $3) ON CONFLICT (player_id, slot) DO UPDATE SET item_id = EXCLUDED.item_id", c, tx);
        up.Parameters.AddWithValue(playerId); up.Parameters.AddWithValue(slot); up.Parameters.AddWithValue(itemId);
        await up.ExecuteNonQueryAsync(ct);
    }
}
