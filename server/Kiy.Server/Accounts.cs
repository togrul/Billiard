using Kiy.Core;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

public sealed class Player
{
    public string Id, Name;
    public byte[] SecretHash;
    public int Rating = 1000, Wins, Losses;
    // equipped cosmetics, kept in memory so the lobby and rooms can show them without a database call
    public volatile string Cue, Table, Balls;
    /// <summary>Everything worn, "slot=item" (see <see cref="Economy.Loadout"/>); replaced as a whole, never edited in place.</summary>
    public volatile string[] Loadout = Array.Empty<string>();
    // where the player says they are (country and city leaderboards); empty = not set
    public volatile string Country = "", City = "";
    // the phone's guess at login (its region or language), used for LiveOps events when Country is not set; never stored
    public volatile string DeviceCountry = "";
    public volatile bool Banned;   // set from the admin panel: the account cannot log in
    /// <summary>A VIP subscription runs (Vip.cs): set whenever the profile is built; the loadout then carries the badge.</summary>
    public volatile bool IsVip;

    /// <summary>Ratings of the other games (9ball, pyramid, snooker); 8-ball is <see cref="Rating"/>. 1000 until played.</summary>
    public readonly ConcurrentDictionary<GameMode, (int rating, int wins, int losses)> Games = new();

    /// <summary>Wins with each cue (cue mastery), by item id.</summary>
    public readonly ConcurrentDictionary<string, int> Mastery = new();

    public int RatingFor(GameMode game) => game == GameMode.EightBall ? Rating : Games.TryGetValue(game, out var g) ? g.rating : 1000;

    /// <summary>The four ratings in <see cref="Kiy.Core.Games.All"/> order (8-ball, 9-ball, pyramid, snooker), for the phone.</summary>
    public int[] AllRatings() => Kiy.Core.Games.All.Select(RatingFor).ToArray();

    /// <summary>A ranked result in one game: the game's rating moves; wins and losses count for that game and overall.</summary>
    public void Rated(GameMode game, int delta, bool won)
    {
        if (game == GameMode.EightBall) { Rating += delta; return; }
        (int rating, int wins, int losses) g = Games.TryGetValue(game, out var cur) ? cur : (1000, 0, 0);
        Games[game] = (g.rating + delta, g.wins + (won ? 1 : 0), g.losses + (won ? 0 : 1));
    }
}

/// <summary>
/// Guest accounts: the device makes up an id and a secret on first start and shows them on every
/// connection; only a hash of the secret is stored. Loaded players stay cached, so the lobby and
/// the database always talk about the same object. (Google/Apple account linking comes later.)
/// </summary>
public sealed class Accounts
{
    private readonly Db _db;
    private readonly Economy _econ;
    private readonly ConcurrentDictionary<string, Player> _cache = new();
    private readonly SemaphoreSlim _loginGate = new(1, 1);

    private readonly Kiy.Server.Cluster.IBackplane _cluster;

    public Accounts(Db db, Economy econ, Kiy.Server.Cluster.IBackplane cluster) { _db = db; _econ = econ; _cluster = cluster; }

    public async Task<Player> Login(string id, string secret, string name, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 64 || string.IsNullOrEmpty(secret) || secret.Length > 128) return null;
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(secret));
        await _loginGate.WaitAsync(ct);   // one login at a time keeps "load or create" simple; logins are rare
        try
        {
            if (!_cache.TryGetValue(id, out Player p)) p = await Load(id, ct);
            // several servers: the account may have played on another one since it was cached here (ADR 0004)
            else if (_cluster.Shared || p.SecretHash == null) await Refresh(p, ct);
            if (p == null) p = await Create(id, hash, Clean(name), ct);
            if (!CryptographicOperations.FixedTimeEquals(p.SecretHash, hash)) return null;
            _cache[id] = p;
            return p;
        }
        finally { _loginGate.Release(); }
    }

    /// <summary>
    /// A player whose socket is on another server, seated in a room here: the cached object takes the card's values
    /// (that server's view is the newest), so a later login here finds the same object.
    /// </summary>
    public Player Adopt(Kiy.Server.Cluster.PlayerCard card)
    {
        Player p = _cache.GetOrAdd(card.Id, id => new Player { Id = id });
        card.ApplyTo(p);
        return p;
    }

    /// <summary>The accounts as another server needs them to seat these players (cached, or read from the database).</summary>
    public async Task<List<Kiy.Server.Cluster.PlayerCard>> Cards(IEnumerable<string> ids, CancellationToken ct = default)
    {
        var cards = new List<Kiy.Server.Cluster.PlayerCard>();
        foreach (string id in ids)
        {
            Player p = Cached(id) ?? await Load(id, ct);
            if (p != null) cards.Add(Kiy.Server.Cluster.PlayerCard.Of(p));
        }
        return cards;
    }

    /// <summary>Reloads a cached player from the database (another server changed it). Null when not cached.</summary>
    public async Task<Player> Reload(string id, CancellationToken ct = default)
    {
        if (!_cache.TryGetValue(id, out Player p)) return null;
        await Refresh(p, ct);
        return p;
    }

    /// <summary>
    /// The cached object takes the database's values. Ratings and counts only when the database has played at least as many games:
    /// a result still on its way to the database must not be undone.
    /// </summary>
    private async Task Refresh(Player p, CancellationToken ct)
    {
        Player fresh = await Load(p.Id, ct);
        if (fresh == null) return;
        p.SecretHash = fresh.SecretHash; p.Name = fresh.Name; p.Country = fresh.Country; p.City = fresh.City; p.Banned = fresh.Banned;
        p.Loadout = Vip.Decorate(fresh.Loadout, p.IsVip, _econ); p.Cue = fresh.Cue; p.Table = fresh.Table; p.Balls = fresh.Balls;
        foreach (var (cue, wins) in fresh.Mastery) p.Mastery[cue] = Math.Max(wins, p.Mastery.TryGetValue(cue, out int w) ? w : 0);
        if (fresh.Wins + fresh.Losses >= p.Wins + p.Losses)
        {
            p.Rating = fresh.Rating; p.Wins = fresh.Wins; p.Losses = fresh.Losses;
            p.Games.Clear();
            foreach (var (game, g) in fresh.Games) p.Games[game] = g;
        }
    }

    /// <summary>The in-memory player (logged in since the server started), or null.</summary>
    public Player Cached(string id) => _cache.TryGetValue(id, out Player p) ? p : null;

    /// <summary>The admin panel banned or let back an account: the cached player follows.</summary>
    public void SetBanned(string id, bool banned)
    {
        if (_cache.TryGetValue(id, out Player p)) p.Banned = banned;
    }

    private async Task<Player> Load(string id, CancellationToken ct)
    {
        await using var c = await _db.Open(ct);
        Player p;
        await using (var cmd = new NpgsqlCommand("SELECT secret_hash, name, rating, wins, losses, country, city, banned_at IS NOT NULL FROM players WHERE id = $1", c))
        {
            cmd.Parameters.AddWithValue(id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            p = new Player { Id = id, SecretHash = (byte[])r[0], Name = r.GetString(1), Rating = r.GetInt32(2), Wins = r.GetInt32(3), Losses = r.GetInt32(4), Country = r.GetString(5), City = r.GetString(6), Banned = r.GetBoolean(7) };
        }
        SetLoadout(p, await Inventory.Rows(c, null, id, ct), _econ);
        await using (var cmd = new NpgsqlCommand("SELECT game, rating, wins, losses FROM game_ratings WHERE player_id = $1", c))
        {
            cmd.Parameters.AddWithValue(id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) p.Games[Kiy.Core.Games.Parse(r.GetString(0))] = (r.GetInt32(1), r.GetInt32(2), r.GetInt32(3));
        }
        await using (var cmd = new NpgsqlCommand("SELECT item_id, wins FROM cue_mastery WHERE player_id = $1", c))
        {
            cmd.Parameters.AddWithValue(id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) p.Mastery[r.GetString(0)] = r.GetInt32(1);
        }
        return p;
    }

    private async Task<Player> Create(string id, byte[] hash, string name, CancellationToken ct)
    {
        name ??= "Oyunçu " + RandomNumberGenerator.GetInt32(1000, 10000);
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await using (var cmd = new NpgsqlCommand("INSERT INTO players (id, secret_hash, name) VALUES ($1, $2, $3)", c, tx))
        {
            cmd.Parameters.AddWithValue(id); cmd.Parameters.AddWithValue(hash); cmd.Parameters.AddWithValue(name);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        if (_econ.StartingBalance.chalk > 0) await Wallet.Post(c, tx, id, "chalk", _econ.StartingBalance.chalk, "start", "start:chalk:" + id, false, ct);
        if (_econ.StartingBalance.gold > 0) await Wallet.Post(c, tx, id, "gold", _econ.StartingBalance.gold, "start", "start:gold:" + id, false, ct);
        await tx.CommitAsync(ct);
        var p = new Player { Id = id, SecretHash = hash, Name = name };
        SetLoadout(p, null, _econ);
        return p;
    }

    /// <summary>Caches what the player wears from their equipped rows (null = none: all defaults).</summary>
    public static void SetLoadout(Player p, IReadOnlyDictionary<string, string> rows, Economy econ)
    {
        string[] loadout = Vip.Decorate(econ.Loadout(rows), p.IsVip, econ);
        p.Loadout = loadout;
        p.Cue = Economy.InSlot(loadout, "cue"); p.Table = Economy.InSlot(loadout, "table"); p.Balls = Economy.InSlot(loadout, "balls");
    }

    public async Task SaveResult(Player p, CancellationToken ct = default, GameMode game = GameMode.EightBall)
    {
        await using var c = await _db.Open(ct);
        await using (var cmd = new NpgsqlCommand("UPDATE players SET rating = $2, wins = $3, losses = $4 WHERE id = $1", c))
        {
            cmd.Parameters.AddWithValue(p.Id); cmd.Parameters.AddWithValue(p.Rating); cmd.Parameters.AddWithValue(p.Wins); cmd.Parameters.AddWithValue(p.Losses);
            await cmd.ExecuteNonQueryAsync(ct);
        }
        if (game != GameMode.EightBall && p.Games.TryGetValue(game, out var g))
        {
            await using var up = new NpgsqlCommand("""
                INSERT INTO game_ratings (player_id, game, rating, wins, losses, max_rating) VALUES ($1, $2, $3, $4, $5, greatest($3, 1000))
                ON CONFLICT (player_id, game) DO UPDATE SET rating = $3, wins = $4, losses = $5, max_rating = greatest(game_ratings.max_rating, $3)
                """, c);
            up.Parameters.AddWithValue(p.Id); up.Parameters.AddWithValue(Kiy.Core.Games.Name(game));
            up.Parameters.AddWithValue(g.rating); up.Parameters.AddWithValue(g.wins); up.Parameters.AddWithValue(g.losses);
            await up.ExecuteNonQueryAsync(ct);
        }
    }

    /// <summary>Changes the shown name. Returns the cleaned name, or null if nothing usable is left.</summary>
    public async Task<string> Rename(Player p, string name, CancellationToken ct = default)
    {
        string clean = Clean(name);
        if (clean == null) return null;
        await using var c = await _db.Open(ct);
        await using var cmd = new NpgsqlCommand("UPDATE players SET name = $2 WHERE id = $1", c);
        cmd.Parameters.AddWithValue(p.Id); cmd.Parameters.AddWithValue(clean);
        await cmd.ExecuteNonQueryAsync(ct);
        p.Name = clean;
        return clean;
    }

    /// <summary>
    /// Sets the country (ISO 3166 alpha-2, "AZ") and city (cleaned like a name, at most 32 characters). Empty clears one.
    /// Returns false when the country is not two letters.
    /// </summary>
    public async Task<bool> SetPlace(Player p, string country, string city, CancellationToken ct = default)
    {
        country = (country ?? "").Trim().ToUpperInvariant();
        if (country.Length != 0 && (country.Length != 2 || !country.All(ch => ch >= 'A' && ch <= 'Z'))) return false;
        city = Clean(city, 32) ?? "";
        await using var c = await _db.Open(ct);
        await using var cmd = new NpgsqlCommand("UPDATE players SET country = $2, city = $3 WHERE id = $1", c);
        cmd.Parameters.AddWithValue(p.Id); cmd.Parameters.AddWithValue(country); cmd.Parameters.AddWithValue(city);
        await cmd.ExecuteNonQueryAsync(ct);
        p.Country = country; p.City = city;
        return true;
    }

    public async Task SaveMatch(MatchRecord r, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO matches (id, kind, player0, player1, winner, reason, replay, game) VALUES ($1, $2, $3, $4, $5, $6, $7, $8) ON CONFLICT (id) DO NOTHING", c);
        cmd.Parameters.AddWithValue(r.RoomId); cmd.Parameters.AddWithValue(r.Kind.ToString().ToLowerInvariant());
        cmd.Parameters.AddWithValue((object)r.Player0 ?? DBNull.Value); cmd.Parameters.AddWithValue((object)r.Player1 ?? DBNull.Value);
        cmd.Parameters.AddWithValue(r.Winner); cmd.Parameters.AddWithValue(r.Reason); cmd.Parameters.AddWithValue(r.Replay); cmd.Parameters.AddWithValue(r.Game ?? "8ball");
        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>The replay of a match this player took part in; an empty id means their latest match.</summary>
    public async Task<string> Replay(Player p, string matchId, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        await using var cmd = new NpgsqlCommand(string.IsNullOrEmpty(matchId)
            ? "SELECT replay FROM matches WHERE player0 = $1 OR player1 = $1 ORDER BY created_at DESC LIMIT 1"
            : "SELECT replay FROM matches WHERE id = $2 AND (player0 = $1 OR player1 = $1)", c);
        cmd.Parameters.AddWithValue(p.Id);
        if (!string.IsNullOrEmpty(matchId)) cmd.Parameters.AddWithValue(matchId);
        return await cmd.ExecuteScalarAsync(ct) as string;
    }

    /// <summary>Deletes the account and everything that belongs to it (store rule). Store purchase records stay, unlinked.</summary>
    /// <summary>The season's soft reset reached the database: the players kept in memory follow (else their next save would undo it).</summary>
    public void SoftReset(Func<int, int> reset)
    {
        foreach (Player p in _cache.Values)
        {
            p.Rating = reset(p.Rating);
            foreach (var kv in p.Games.ToArray()) p.Games[kv.Key] = (reset(kv.Value.rating), kv.Value.wins, kv.Value.losses);
        }
    }

    public async Task Delete(Player p, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        await using var cmd = new NpgsqlCommand("DELETE FROM players WHERE id = $1", c);
        cmd.Parameters.AddWithValue(p.Id);
        await cmd.ExecuteNonQueryAsync(ct);
        _cache.TryRemove(p.Id, out _);
    }

    /// <summary>Letters, digits, spaces and underscores only, cut to <paramref name="max"/>; null if nothing is left.</summary>
    public static string Clean(string name, int max = 16)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        name = new string(name.Trim().Where(c => char.IsLetterOrDigit(c) || c == ' ' || c == '_').ToArray()).Trim();
        return name.Length == 0 ? null : (name.Length > max ? name[..max].TrimEnd() : name);
    }
}
