using System.Security.Cryptography;
using System.Text.Json;
using Kiy.Core;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

/// <summary>
/// Where a player is (country and city leaderboards), friends and clubs. Everything lives in the database, so these
/// messages run outside the lobby lock; the lobby is only asked who is online.
/// Friends are made by playing: a friend-code duel between two players makes them friends (<see cref="FriendWriter"/>).
/// A club has a unique name, a 6-letter code to join with, an owner and at most clubs.maxMembers members; a player is in
/// at most one club. The owner leaving passes the club to the member who joined first; the last one leaving closes it.
/// </summary>
public sealed class Social
{
    public static readonly HashSet<string> Messages = new() { "set_place", "friends", "club", "club_create", "club_join", "club_leave", "visit", "like" };

    /// <summary>A player's public handle: the start of md5(id) (as the players_handle index has it). Lists carry it; ids never leave.</summary>
    public static string Handle(string id) =>
        Convert.ToHexString(System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(id))).ToLowerInvariant()[..12];
    private const int CodeLength = 6;

    private readonly Db _db;
    private readonly Accounts _accounts;
    private readonly Lobby _lobby;
    private readonly Progression _rules;
    private readonly Economy _econ;

    private readonly TimeProvider _time;

    public Social(Db db, Accounts accounts, Lobby lobby, Progression rules, Economy econ, TimeProvider time) { _db = db; _accounts = accounts; _lobby = lobby; _rules = rules; _econ = econ; _time = time; }

    public async Task Handle(Session s, Msg m, CancellationToken ct, Shop shop)
    {
        Player p = s.Player;
        switch (m.t)
        {
            case "set_place":
                if (!await _accounts.SetPlace(p, m.country, m.city, ct)) s.Error("bad_place");
                await shop.SendProfile(s, ct);
                _lobby.SendEvents(s);   // a country's events open or close with it
                break;
            case "friends":
                s.Send(new Msg { t = "friends", data = JsonSerializer.Serialize(await Friends(p, ct), Progress.Json) });
                break;
            case "club":
                await SendClub(s, ct);
                break;
            case "club_create":
            {
                string error = await CreateClub(p, m.name, ct);
                if (error != null) s.Error(error);
                await SendClub(s, ct);
                break;
            }
            case "club_join":
            {
                string error = await JoinClub(p, m.code, ct);
                if (error != null) s.Error(error);
                await SendClub(s, ct);
                break;
            }
            case "club_leave":
                await LeaveClub(p, ct);
                await SendClub(s, ct);
                break;
            case "visit":
            case "like":
            {
                VisitDto v = await Visit(p, m.code, m.t == "like", ct);
                if (v == null) { s.Error("no_player"); break; }
                s.Send(new Msg { t = "visit", data = JsonSerializer.Serialize(v, Progress.Json) });
                break;
            }
        }
    }

    /// <summary>How many players like this player's profile room.</summary>
    public async Task<int> Likes(string playerId, CancellationToken ct)
    {
        await using var c = await _db.Open(ct);
        await using var cmd = new NpgsqlCommand("SELECT count(*) FROM profile_likes WHERE owner_id = $1", c);
        cmd.Parameters.AddWithValue(playerId);
        return (int)(long)(await cmd.ExecuteScalarAsync(ct))!;
    }

    /// <summary>A profile room by handle; <paramref name="toggle"/> likes it (or takes the like back). One's own room can't be liked.</summary>
    private async Task<VisitDto> Visit(Player me, string handle, bool toggle, CancellationToken ct)
    {
        handle = (handle ?? "").Trim().ToLowerInvariant();
        if (handle.Length != 12) return null;
        await using var c = await _db.Open(ct);
        string id = null;
        var v = new VisitDto { handle = handle };
        await using (var cmd = new NpgsqlCommand("SELECT id, name, rating, wins, losses, coalesce(country, ''), coalesce(city, '') FROM players WHERE substr(md5(id), 1, 12) = $1 LIMIT 1", c))
        {
            cmd.Parameters.AddWithValue(handle);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (!await r.ReadAsync(ct)) return null;
            id = r.GetString(0); v.name = r.GetString(1); v.rating = r.GetInt32(2); v.wins = r.GetInt32(3); v.losses = r.GetInt32(4);
            v.country = r.GetString(5); v.city = r.GetString(6);
        }
        v.me = id == me.Id;
        if (toggle && !v.me)
        {
            await using var del = new NpgsqlCommand("DELETE FROM profile_likes WHERE owner_id = $1 AND liker_id = $2", c);
            del.Parameters.AddWithValue(id); del.Parameters.AddWithValue(me.Id);
            if (await del.ExecuteNonQueryAsync(ct) == 0)
            {
                await using var ins = new NpgsqlCommand("INSERT INTO profile_likes (owner_id, liker_id) VALUES ($1, $2) ON CONFLICT DO NOTHING", c);
                ins.Parameters.AddWithValue(id); ins.Parameters.AddWithValue(me.Id);
                await ins.ExecuteNonQueryAsync(ct);
            }
        }
        await using (var cmd = new NpgsqlCommand("SELECT count(*), bool_or(liker_id = $2) FROM profile_likes WHERE owner_id = $1", c))
        {
            cmd.Parameters.AddWithValue(id); cmd.Parameters.AddWithValue(me.Id);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            v.likes = (int)r.GetInt64(0); v.liked = !r.IsDBNull(1) && r.GetBoolean(1);
        }
        await using (var cmd = new NpgsqlCommand("SELECT coalesce((SELECT xp FROM progress WHERE player_id = $1), 0)", c))
        {
            cmd.Parameters.AddWithValue(id);
            v.level = _rules.LevelOf((long)(await cmd.ExecuteScalarAsync(ct))!).level;
        }
        v.loadout = Vip.Decorate(_econ.Loadout(await Inventory.Rows(c, null, id, ct)), await Vip.ActiveUntil(c, null, id, _time.GetUtcNow(), ct) != null, _econ);
        return v;
    }

    private async Task SendClub(Session s, CancellationToken ct)
    {
        ClubDto club = await Club(s.Player, ct);
        s.Send(new Msg { t = "club", code = club?.code, data = club == null ? "" : JsonSerializer.Serialize(club, Progress.Json) });
    }

    // ---------------------------------------------------------------- friends

    public async Task AddFriends(string a, string b, CancellationToken ct = default)
    {
        if (a == null || b == null || a == b) return;
        if (string.CompareOrdinal(a, b) > 0) (a, b) = (b, a);
        await using var c = await _db.Open(ct);
        // either account may have been deleted meanwhile: then there is nobody to be friends with
        await using var cmd = new NpgsqlCommand(
            "INSERT INTO friendships (a, b) SELECT $1, $2 WHERE EXISTS (SELECT 1 FROM players WHERE id = $1) AND EXISTS (SELECT 1 FROM players WHERE id = $2) ON CONFLICT DO NOTHING", c);
        cmd.Parameters.AddWithValue(a); cmd.Parameters.AddWithValue(b);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<FriendsDto> Friends(Player p, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        var list = await People(c, """
            SELECT o.id, o.name, o.rating FROM players o
            WHERE o.id IN (SELECT b FROM friendships WHERE a = $1 UNION SELECT a FROM friendships WHERE b = $1)
            """, p.Id, ct);
        return new FriendsDto { friends = list.OrderByDescending(f => f.online).ThenByDescending(f => f.rating).ToArray() };
    }

    // ---------------------------------------------------------------- clubs

    /// <summary>The player's club, or null.</summary>
    public async Task<ClubDto> Club(Player p, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        var dto = new ClubDto { maxMembers = _rules.Clubs.maxMembers };
        long clubId;
        await using (var cmd = new NpgsqlCommand("SELECT cl.name, cl.code, cl.owner, cl.id FROM club_members m JOIN clubs cl ON cl.id = m.club_id WHERE m.player_id = $1", c))
        {
            cmd.Parameters.AddWithValue(p.Id);
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            if (!await rd.ReadAsync(ct)) return null;
            dto.name = rd.GetString(0); dto.code = rd.GetString(1); dto.owner = !rd.IsDBNull(2) && rd.GetString(2) == p.Id;
            clubId = rd.GetInt64(3);
        }
        dto.week = await ClubWeek.Standing(c, _rules, clubId, _time.GetUtcNow(), ct);   // the club weekly league
        var members = await People(c, """
            SELECT o.id, o.name, o.rating FROM club_members m JOIN players o ON o.id = m.player_id
            WHERE m.club_id = (SELECT club_id FROM club_members WHERE player_id = $1)
            """, p.Id, ct);
        dto.members = members.OrderByDescending(x => x.rating).ToArray();
        return dto;
    }

    /// <summary>Creates a club with the player as owner and only member. Returns an error code, or null when done.</summary>
    public async Task<string> CreateClub(Player p, string name, CancellationToken ct = default)
    {
        string clean = Accounts.Clean(name, 64);
        if (clean == null || clean.Length < 3 || clean.Length > 20) return "bad_name";
        await using var c = await _db.Open(ct);
        for (int attempt = 0; attempt < 5; attempt++)
        {
            await using var tx = await c.BeginTransactionAsync(ct);
            try
            {
                if (await Exists(c, tx, "SELECT 1 FROM club_members WHERE player_id = $1", ct, p.Id)) { await tx.RollbackAsync(ct); return "in_club"; }
                if (await Exists(c, tx, "SELECT 1 FROM clubs WHERE lower(name) = lower($1)", ct, clean)) { await tx.RollbackAsync(ct); return "club_name_taken"; }
                long id;
                await using (var ins = new NpgsqlCommand("INSERT INTO clubs (name, code, owner) VALUES ($1, $2, $3) RETURNING id", c, tx))
                {
                    ins.Parameters.AddWithValue(clean); ins.Parameters.AddWithValue(MakeCode()); ins.Parameters.AddWithValue(p.Id);
                    id = (long)(await ins.ExecuteScalarAsync(ct))!;
                }
                await using (var mem = new NpgsqlCommand("INSERT INTO club_members (club_id, player_id) VALUES ($1, $2)", c, tx))
                {
                    mem.Parameters.AddWithValue(id); mem.Parameters.AddWithValue(p.Id);
                    await mem.ExecuteNonQueryAsync(ct);
                }
                await tx.CommitAsync(ct);
                return null;
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                await tx.RollbackAsync(ct);
                if (e.ConstraintName == "clubs_name") return "club_name_taken";
                if (e.ConstraintName == "club_members_pkey") return "in_club";
                // the random code was taken: try another
            }
        }
        return "server";
    }

    public async Task<string> JoinClub(Player p, string code, CancellationToken ct = default)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        object found;
        await using (var sel = new NpgsqlCommand("SELECT id FROM clubs WHERE code = $1 FOR UPDATE", c, tx))   // the club row serialises joins: no 31st member
        {
            sel.Parameters.AddWithValue(code);
            found = await sel.ExecuteScalarAsync(ct);
        }
        if (found == null) return "club_not_found";
        long id = (long)found;
        if (await Exists(c, tx, "SELECT 1 FROM club_members WHERE player_id = $1", ct, p.Id)) return "in_club";
        await using (var count = new NpgsqlCommand("SELECT count(*) FROM club_members WHERE club_id = $1", c, tx))
        {
            count.Parameters.AddWithValue(id);
            if ((long)(await count.ExecuteScalarAsync(ct))! >= _rules.Clubs.maxMembers) return "club_full";
        }
        try
        {
            await using var ins = new NpgsqlCommand("INSERT INTO club_members (club_id, player_id) VALUES ($1, $2)", c, tx);
            ins.Parameters.AddWithValue(id); ins.Parameters.AddWithValue(p.Id);
            await ins.ExecuteNonQueryAsync(ct);
            await ClubFeed.AddTo(c, tx, _rules, id, p.Id, "join", ct);
            await tx.CommitAsync(ct);
        }
        catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation) { return "in_club"; }
        return null;
    }

    /// <summary>Leaves the club (if any). An owner hands it to the member who joined first; the last member closes it.</summary>
    public Task LeaveClub(Player p, CancellationToken ct = default) => LeaveClub(p.Id, ct);

    /// <summary>Same, by id (the admin panel removes a member).</summary>
    public async Task LeaveClub(string playerId, CancellationToken ct = default)
    {
        var p = new { Id = playerId };
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        object found;
        await using (var sel = new NpgsqlCommand("SELECT club_id FROM club_members WHERE player_id = $1", c, tx))
        {
            sel.Parameters.AddWithValue(p.Id);
            found = await sel.ExecuteScalarAsync(ct);
        }
        if (found == null) return;
        long id = (long)found;
        string owner;
        await using (var lockClub = new NpgsqlCommand("SELECT owner FROM clubs WHERE id = $1 FOR UPDATE", c, tx))
        {
            lockClub.Parameters.AddWithValue(id);
            owner = await lockClub.ExecuteScalarAsync(ct) as string;
        }
        await using (var del = new NpgsqlCommand("DELETE FROM club_members WHERE player_id = $1", c, tx))
        {
            del.Parameters.AddWithValue(p.Id);
            await del.ExecuteNonQueryAsync(ct);
        }
        if (!await Exists(c, tx, "SELECT 1 FROM club_members WHERE club_id = $1", ct, id))
        {
            await using var close = new NpgsqlCommand("DELETE FROM clubs WHERE id = $1", c, tx);
            close.Parameters.AddWithValue(id);
            await close.ExecuteNonQueryAsync(ct);
        }
        else
        {
            await ClubFeed.AddTo(c, tx, _rules, id, p.Id, "leave", ct);   // the club stays: its feed hears of it
            if (owner == null || owner == p.Id)
            {
                await using var pass = new NpgsqlCommand(
                    "UPDATE clubs SET owner = (SELECT player_id FROM club_members WHERE club_id = $1 ORDER BY joined_at, player_id LIMIT 1) WHERE id = $1", c, tx);
                pass.Parameters.AddWithValue(id);
                await pass.ExecuteNonQueryAsync(ct);
            }
        }
        await tx.CommitAsync(ct);
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>Rows of (id, name, rating) as people, with who is online right now. $1 is the asking player.</summary>
    private async Task<List<PersonDto>> People(NpgsqlConnection c, string sql, string playerId, CancellationToken ct)
    {
        var list = new List<PersonDto>();
        var ids = new List<string>();
        await using (var cmd = new NpgsqlCommand(sql, c))
        {
            cmd.Parameters.AddWithValue(playerId);
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            while (await rd.ReadAsync(ct))
            {
                string id = rd.GetString(0);
                ids.Add(id);
                list.Add(new PersonDto { name = rd.GetString(1), rating = rd.GetInt32(2), online = _lobby.IsOnline(id), me = id == playerId });
            }
        }
        var faces = await Inventory.Faces(c, _econ, ids, ct);
        for (int i = 0; i < list.Count; i++) { (list[i].avatar, list[i].frame) = faces[ids[i]]; list[i].handle = Handle(ids[i]); }
        return list;
    }

    private static async Task<bool> Exists(NpgsqlConnection c, NpgsqlTransaction tx, string sql, CancellationToken ct, params object[] args)
    {
        await using var cmd = new NpgsqlCommand(sql, c, tx);
        foreach (object a in args) cmd.Parameters.AddWithValue(a);
        return await cmd.ExecuteScalarAsync(ct) != null;
    }

    private static string MakeCode()
    {
        var chars = new char[CodeLength];
        for (int i = 0; i < chars.Length; i++) chars[i] = Lobby.CodeAlphabet[RandomNumberGenerator.GetInt32(Lobby.CodeAlphabet.Length)];
        return new string(chars);
    }
}

/// <summary>Stores the friendships the lobby makes (a friend-code duel started), outside the lobby lock.</summary>
public sealed class FriendWriter : BackgroundService
{
    private readonly ResultQueue _queue;
    private readonly Social _social;
    private readonly ILogger<FriendWriter> _log;

    public FriendWriter(ResultQueue queue, Social social, ILogger<FriendWriter> log) { _queue = queue; _social = social; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await foreach (var (a, b) in _queue.Friends.Reader.ReadAllAsync(ct))
        {
            try { await _social.AddFriends(a, b, ct); }
            catch (Exception e) when (e is not OperationCanceledException) { _log.LogError(e, "saving the friendship of {A} and {B} failed", a, b); }
        }
    }
}
