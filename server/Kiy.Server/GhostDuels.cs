using System.Security.Cryptography;
using System.Text.Json;
using Kiy.Core;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

/// <summary>economy.json "ghostDuel": the Ruh duel's rewards and limits.</summary>
public sealed class GhostConfig
{
    public int hours { get; set; } = 24;
    public int maxOpen { get; set; } = 5;
    public int foulPenalty { get; set; } = 2;
    public int thinkCapSeconds { get; set; } = 60;
    public int winChalk { get; set; } = 20;
    public int drawChalk { get; set; } = 10;
    public int playChalk { get; set; } = 5;
    public int rewardsPerDay { get; set; } = 6;
    public int rivalWindow { get; set; } = 150;
    public int rivalMaxWindow { get; set; } = 400;
    public int rivalDays { get; set; } = 30;
    public Dictionary<string, GhostGame> games { get; set; } = new();

    public int MaxStrokes(GameMode g) => games.TryGetValue(Games.Name(g), out GhostGame x) ? x.maxStrokes : g == GameMode.NineBall ? 20 : 30;
}

public sealed class GhostGame { public int maxStrokes { get; set; } }

/// <summary>One side of a Ruh duel as a phone sees it. The other side's numbers stay hidden until your own run is over.</summary>
public sealed class GhostSideDto
{
    public string name, handle, avatar, frame;
    public bool played, done, ghost;   // ghost: a stored run (random rival), not a live player
    public int cleared, strokes, fouls, seconds, penalized;
}

public sealed class GhostDuelDto
{
    public string id, game, kind, status, link, url;
    public string result = "";     // "win", "loss", "draw" once decided (for me); "" otherwise
    public int seat, reward, secondsLeft, maxStrokes, total;
    public bool myTurn;            // I can play my run now
    public GhostSideDto me, them;
}

public sealed class GhostListDto
{
    public GhostDuelDto[] items = Array.Empty<GhostDuelDto>();
    public int open, maxOpen;
}

/// <summary>A run's table as the server has it (after a stroke, or to resume).</summary>
public sealed class GhostRunDto
{
    public string id, game;
    public long[] px, py;
    public bool[] on;
    public bool ballInHand, breakShot, done;
    public int strokes, fouls, cleared, total, maxStrokes, foul, potted, seconds;
}

/// <summary>
/// "Ruh duel": two players compete without being online together. Both clear the same seeded rack alone
/// (Kiy.Core.SoloRules: 8-ball clear-the-table or 9-ball rotation); the server plays every stroke, as in an online match
/// (ADR 0002), so the numbers come only from here: balls cleared, then strokes with each foul costing
/// <see cref="GhostConfig.foulPenalty"/>, then time at the table (server clock, each stroke's think time capped).
/// Kinds: "friend" (a friend from the list; push + inbox), "link" (kiy://ghost/&lt;id&gt; sent with the share sheet; the first
/// other player to open it takes the seat), "random" (a stored run of a player of similar rating on its seed, or a new
/// run put in the pool when there is none). The challenger plays first; the opponent then has <see cref="GhostConfig.hours"/>.
/// Rewards are a little chalk (no rating, no stake), idempotent per duel and seat, at most rewardsPerDay a day.
/// Messages: ghost_list, ghost_create(game, code = friend handle | empty for a link), ghost_random(game), ghost_open(code),
/// ghost_play(code), ghost_shot(code, the stroke, hasCue/cueX/cueY), ghost_end(code), ghost_watch(code, by = seat).
/// Answers: ghost, ghost_list, ghost_run, ghost_replay. There is no message that carries a score.
/// </summary>
public sealed class GhostDuels
{
    public static readonly HashSet<string> Messages = new()
    {
        "ghost_list", "ghost_create", "ghost_random", "ghost_open", "ghost_play", "ghost_shot", "ghost_end", "ghost_watch",
    };
    private const string Letters = "abcdefghijkmnpqrstuvwxyz23456789";

    private readonly Db _db;
    private readonly Economy _econ;
    private readonly Lobby _lobby;
    private readonly Push _push;
    private readonly TimeProvider _time;
    private readonly ILogger<GhostDuels> _log;
    private (DateTime at, GhostConfig cfg) _config;

    public GhostDuels(Db db, Economy econ, Lobby lobby, Push push, TimeProvider time, ILogger<GhostDuels> log)
    {
        _db = db; _econ = econ; _lobby = lobby; _push = push; _time = time; _log = log;
    }

    /// <summary>The "ghostDuel" section of economy.json (read again when the file changes; defaults without it).</summary>
    public GhostConfig Config
    {
        get
        {
            string path = Path.Combine(_econ.Dir ?? "", "economy.json");
            DateTime at = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            if (_config.cfg != null && _config.at == at) return _config.cfg;
            GhostConfig cfg = new();
            if (File.Exists(path))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                if (doc.RootElement.TryGetProperty("ghostDuel", out JsonElement g)) cfg = g.Deserialize<GhostConfig>() ?? cfg;
            }
            _config = (at, cfg);
            return cfg;
        }
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public async Task Handle(Session s, Msg m, CancellationToken ct, Shop shop)
    {
        Player p = s.Player;
        switch (m.t)
        {
            case "ghost_list":
                await Expire(ct);
                s.Send(new Msg { t = "ghost_list", data = Json(await List(p.Id, ct)) });
                break;
            case "ghost_create":
            {
                var (id, error) = await Create(p, m.Game, m.code, ct);
                if (error != null) { s.Error(error); break; }
                s.Send(await DuelMsg(id, p.Id, ct));
                break;
            }
            case "ghost_random":
            {
                var (id, error) = await Random(p, m.Game, ct);
                if (error != null) { s.Error(error); break; }
                s.Send(await DuelMsg(id, p.Id, ct));
                break;
            }
            case "ghost_open":
            {
                string error = await Open(p.Id, m.code, ct);
                if (error != null) { s.Error(error); break; }
                s.Send(await DuelMsg(m.code, p.Id, ct));
                break;
            }
            case "ghost_play":
            {
                var (run, error) = await Play(p.Id, m.code, ct);
                if (error != null) s.Error(error);
                else s.Send(new Msg { t = "ghost_run", code = m.code, data = Json(run) });
                break;
            }
            case "ghost_shot":
            case "ghost_end":
            {
                var (run, finished, error) = m.t == "ghost_end"
                    ? await End(p.Id, m.code, ct)
                    : await Shot(p.Id, m.code, m.ToShot(), m.hasCue, new FxVec2(new Fx(m.cueX), new Fx(m.cueY)), ct);
                if (error != null) { s.Error(error); break; }
                s.Send(new Msg { t = "ghost_run", code = m.code, data = Json(run) });
                if (finished)
                {
                    s.Send(await DuelMsg(m.code, p.Id, ct));
                    await shop.SendProfile(s, ct);   // a reward may have come
                    await Tell(m.code, p.Id, ct);
                }
                break;
            }
            case "ghost_watch":
            {
                var (text, name, error) = await Watch(p.Id, m.code, m.by, ct);
                if (error != null) s.Error(error);
                else s.Send(new Msg { t = "ghost_replay", code = m.code, by = m.by, name = name, data = text });
                break;
            }
        }
    }

    private static string Json(object o) => JsonSerializer.Serialize(o, Progress.Json);

    private async Task<Msg> DuelMsg(string id, string viewer, CancellationToken ct) =>
        new() { t = "ghost", code = id, data = Json(await Duel(id, viewer, ct)) };

    private static string NewId() => new(Enumerable.Range(0, 8).Select(_ => Letters[RandomNumberGenerator.GetInt32(Letters.Length)]).ToArray());

    private static ulong NewSeed()
    {
        ulong s = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8));
        return s == 0 ? 1UL : s;
    }

    // ---------------------------------------------------------------- creating

    private async Task<int> OpenCount(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SELECT count(*) FROM ghost_duels WHERE requester = $1 AND status = 'open'", c, tx);
        cmd.Parameters.AddWithValue(playerId);
        return (int)(long)(await cmd.ExecuteScalarAsync(ct))!;
    }

    /// <summary>A challenge to a friend (by the handle the friends list carries) or, with no handle, one to send as a link.</summary>
    public async Task<(string id, string error)> Create(Player p, GameMode game, string handle, CancellationToken ct = default)
    {
        if (!SoloRun.Supports(game)) return (null, "bad_game");
        await Expire(ct);
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await Lock(c, tx, p.Id, ct);
        if (await OpenCount(c, tx, p.Id, ct) >= Config.maxOpen) return (null, "too_many_ghosts");
        string opponent = null;
        if (!string.IsNullOrWhiteSpace(handle))
        {
            await using var f = new NpgsqlCommand("""
                SELECT o.id FROM players o
                WHERE substr(md5(o.id), 1, 12) = $2 AND o.id <> $1
                  AND o.id IN (SELECT b FROM friendships WHERE a = $1 UNION SELECT a FROM friendships WHERE b = $1)
                """, c, tx);
            f.Parameters.AddWithValue(p.Id); f.Parameters.AddWithValue(handle.Trim().ToLowerInvariant());
            opponent = await f.ExecuteScalarAsync(ct) as string;
            if (opponent == null) return (null, "not_friend");
        }
        string id = NewId();
        await Insert(c, tx, id, game, NewSeed(), opponent == null ? "link" : "friend", p.Id, opponent, p.Id, null, ct);
        await tx.CommitAsync(ct);
        return (id, null);
    }

    /// <summary>
    /// A random rival: the closest stored run (a finished run of another player, rating within the window, not raced by
    /// this player before) becomes the challenger's seat of a new duel on its seed; with none, a new run for the pool.
    /// </summary>
    public async Task<(string id, string error)> Random(Player p, GameMode game, CancellationToken ct = default)
    {
        if (!SoloRun.Supports(game)) return (null, "bad_game");
        await Expire(ct);
        GhostConfig cfg = Config;
        int rating = p.RatingFor(game);
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await Lock(c, tx, p.Id, ct);
        if (await OpenCount(c, tx, p.Id, ct) >= cfg.maxOpen) return (null, "too_many_ghosts");
        string id = NewId();
        foreach (int window in new[] { cfg.rivalWindow, cfg.rivalMaxWindow })
        {
            long runId; string owner; long seed;
            await using (var find = new NpgsqlCommand("""
                SELECT r.id, r.player_id, r.seed FROM ghost_runs r
                WHERE r.done AND NOT r.copied AND r.game = $2 AND r.player_id <> $1 AND r.finished_at > $5
                  AND abs(r.rating - $3) <= $4
                  AND NOT EXISTS (SELECT 1 FROM ghost_duels d WHERE d.opponent = $1 AND d.source_run = r.id)
                  AND NOT EXISTS (SELECT 1 FROM ghost_runs mine WHERE mine.player_id = $1 AND mine.seed = r.seed)
                ORDER BY abs(r.rating - $3), r.finished_at DESC LIMIT 1
                """, c, tx))
            {
                find.Parameters.AddWithValue(p.Id); find.Parameters.AddWithValue(Games.Name(game)); find.Parameters.AddWithValue(rating);
                find.Parameters.AddWithValue(window); find.Parameters.AddWithValue(Now.AddDays(-cfg.rivalDays));
                await using var r = await find.ExecuteReaderAsync(ct);
                if (!await r.ReadAsync(ct)) continue;
                runId = r.GetInt64(0); owner = r.GetString(1); seed = r.GetInt64(2);
            }
            await Insert(c, tx, id, game, unchecked((ulong)seed), "random", owner, p.Id, p.Id, runId, ct);
            // the stored run, copied as the challenger's (finished) seat: the opponent's 24 hours start now
            await using (var copy = new NpgsqlCommand("""
                INSERT INTO ghost_runs (duel_id, seat, player_id, game, seed, rating, replay, strokes, fouls, cleared, think_ms, done, copied, started_at, last_at, finished_at)
                SELECT $1, 0, player_id, game, seed, rating, replay, strokes, fouls, cleared, think_ms, true, true, started_at, last_at, finished_at FROM ghost_runs WHERE id = $2
                """, c, tx))
            {
                copy.Parameters.AddWithValue(id); copy.Parameters.AddWithValue(runId);
                await copy.ExecuteNonQueryAsync(ct);
            }
            await using (var sent = new NpgsqlCommand("UPDATE ghost_duels SET sent_at = $2, expires_at = $3 WHERE id = $1", c, tx))
            {
                sent.Parameters.AddWithValue(id); sent.Parameters.AddWithValue(Now); sent.Parameters.AddWithValue(Now.AddHours(cfg.hours));
                await sent.ExecuteNonQueryAsync(ct);
            }
            await tx.CommitAsync(ct);
            return (id, null);
        }
        // nobody to race yet: this run waits in the pool for the next player
        await Insert(c, tx, id, game, NewSeed(), "random", p.Id, null, p.Id, null, ct);
        await tx.CommitAsync(ct);
        return (id, null);
    }

    private async Task Insert(NpgsqlConnection c, NpgsqlTransaction tx, string id, GameMode game, ulong seed, string kind,
        string challenger, string opponent, string requester, long? sourceRun, CancellationToken ct)
    {
        await using var ins = new NpgsqlCommand("""
            INSERT INTO ghost_duels (id, game, seed, kind, challenger, opponent, requester, source_run, created_at, expires_at)
            VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $9, $10)
            """, c, tx);
        ins.Parameters.AddWithValue(id); ins.Parameters.AddWithValue(Games.Name(game)); ins.Parameters.AddWithValue(unchecked((long)seed));
        ins.Parameters.AddWithValue(kind); ins.Parameters.AddWithValue(challenger); ins.Parameters.AddWithValue((object)opponent ?? DBNull.Value);
        ins.Parameters.AddWithValue(requester); ins.Parameters.AddWithValue((object)sourceRun ?? DBNull.Value);
        ins.Parameters.AddWithValue(Now); ins.Parameters.AddWithValue(Now.AddHours(Config.hours));
        await ins.ExecuteNonQueryAsync(ct);
    }

    /// <summary>One player's duel creations one at a time (the open-challenge cap is a count).</summary>
    private static async Task Lock(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, CancellationToken ct)
    {
        await using var l = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtext('ghost:' || $1))", c, tx);
        l.Parameters.AddWithValue(playerId);
        await l.ExecuteNonQueryAsync(ct);
    }

    /// <summary>kiy://ghost/&lt;id&gt; opened: a link challenge without an opponent is taken by the first other player.</summary>
    public async Task<string> Open(string playerId, string id, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 16) return "no_ghost";
        await using var c = await _db.Open(ct);
        await using var cmd = new NpgsqlCommand("""
            UPDATE ghost_duels SET opponent = $2
            WHERE id = $1 AND kind = 'link' AND opponent IS NULL AND challenger <> $2 AND status = 'open'
            """, c);
        cmd.Parameters.AddWithValue(id); cmd.Parameters.AddWithValue(playerId);
        bool claimed = await cmd.ExecuteNonQueryAsync(ct) > 0;
        DuelRow d = await LoadDuel(c, null, id, false, ct);
        if (d == null || SeatOf(d, playerId) < 0) return "no_ghost";
        if (claimed) await Tell(id, playerId, ct);   // the challenger hears that the link was taken
        return null;
    }

    // ---------------------------------------------------------------- playing

    private sealed class DuelRow
    {
        public string Id, Kind, Status, Challenger, Opponent;
        public GameMode Game;
        public ulong Seed;
        public DateTime? SentAt;
        public DateTime ExpiresAt;
        public int Winner;
    }

    private static async Task<DuelRow> LoadDuel(NpgsqlConnection c, NpgsqlTransaction tx, string id, bool forUpdate, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT id, kind, status, challenger, opponent, game, seed, sent_at, expires_at, winner FROM ghost_duels WHERE id = $1" + (forUpdate ? " FOR UPDATE" : ""), c, tx);
        cmd.Parameters.AddWithValue(id ?? "");
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new DuelRow
        {
            Id = r.GetString(0), Kind = r.GetString(1), Status = r.GetString(2), Challenger = r.GetString(3),
            Opponent = r.IsDBNull(4) ? null : r.GetString(4), Game = Games.Parse(r.GetString(5)), Seed = unchecked((ulong)r.GetInt64(6)),
            SentAt = r.IsDBNull(7) ? null : DateTime.SpecifyKind(r.GetDateTime(7), DateTimeKind.Utc),
            ExpiresAt = DateTime.SpecifyKind(r.GetDateTime(8), DateTimeKind.Utc), Winner = r.GetInt32(9),
        };
    }

    private static int SeatOf(DuelRow d, string playerId) =>
        d.Opponent == playerId ? 1 : d.Challenger == playerId && (d.Kind != "random" || d.Opponent == null) ? 0 : -1;

    private sealed class RunRow
    {
        public long Id;
        public string Player, Replay;
        public int Strokes, Fouls, Cleared;
        public long ThinkMs;
        public bool Done;
        public DateTime LastAt;
    }

    private static async Task<RunRow> LoadRun(NpgsqlConnection c, NpgsqlTransaction tx, string duel, int seat, bool forUpdate, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(
            "SELECT id, player_id, replay, strokes, fouls, cleared, think_ms, done, last_at FROM ghost_runs WHERE duel_id = $1 AND seat = $2" + (forUpdate ? " FOR UPDATE" : ""), c, tx);
        cmd.Parameters.AddWithValue(duel); cmd.Parameters.AddWithValue(seat);
        await using var r = await cmd.ExecuteReaderAsync(ct);
        if (!await r.ReadAsync(ct)) return null;
        return new RunRow
        {
            Id = r.GetInt64(0), Player = r.GetString(1), Replay = r.GetString(2), Strokes = r.GetInt32(3), Fouls = r.GetInt32(4),
            Cleared = r.GetInt32(5), ThinkMs = r.GetInt64(6), Done = r.GetBoolean(7), LastAt = DateTime.SpecifyKind(r.GetDateTime(8), DateTimeKind.Utc),
        };
    }

    /// <summary>Why this player cannot play their run of the duel now (null: they can).</summary>
    private string CannotPlay(DuelRow d, int seat)
    {
        if (d == null || seat < 0) return "no_ghost";
        if (d.Status != "open" || d.ExpiresAt <= Now) return "ghost_closed";
        if (seat == 1 && d.SentAt == null) return "ghost_waiting";   // the challenger plays first
        return null;
    }

    /// <summary>Starts (or resumes) this player's run: the table as it stands.</summary>
    public async Task<(GhostRunDto run, string error)> Play(string playerId, string id, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        DuelRow d = await LoadDuel(c, tx, id, true, ct);
        int seat = d == null ? -1 : SeatOf(d, playerId);
        RunRow run = d == null ? null : await LoadRun(c, tx, d.Id, seat, true, ct);
        if (run == null || !run.Done)
        {
            string why = CannotPlay(d, seat);
            if (why != null) return (null, why);
        }
        if (run == null)
        {
            var empty = new Replay(d.Game, d.Seed);
            await using var ins = new NpgsqlCommand("""
                INSERT INTO ghost_runs (duel_id, seat, player_id, game, seed, rating, replay, started_at, last_at)
                VALUES ($1, $2, $3, $4, $5, $6, $7, $8, $8)
                """, c, tx);
            Player p = _lobby.SessionOf(playerId)?.Player;
            ins.Parameters.AddWithValue(d.Id); ins.Parameters.AddWithValue(seat); ins.Parameters.AddWithValue(playerId);
            ins.Parameters.AddWithValue(Games.Name(d.Game)); ins.Parameters.AddWithValue(unchecked((long)d.Seed));
            ins.Parameters.AddWithValue(p?.RatingFor(d.Game) ?? await Rating(c, tx, playerId, d.Game, ct));
            ins.Parameters.AddWithValue(empty.Write()); ins.Parameters.AddWithValue(Now);
            await ins.ExecuteNonQueryAsync(ct);
            run = await LoadRun(c, tx, d.Id, seat, true, ct);
        }
        else if (!run.Done)
        {
            // back at the table: the thinking clock starts again from now (time away does not count)
            await using var up = new NpgsqlCommand("UPDATE ghost_runs SET last_at = $2 WHERE id = $1", c, tx);
            up.Parameters.AddWithValue(run.Id); up.Parameters.AddWithValue(Now);
            await up.ExecuteNonQueryAsync(ct);
            run.LastAt = Now;
        }
        await tx.CommitAsync(ct);
        Replay replay = Kiy.Core.Replay.Read(run.Replay);
        SoloRules rules = SoloRun.Replay(replay, Config.MaxStrokes(d.Game), out Ball[] balls, out _);
        return (RunDto(d, run, rules, balls), null);
    }

    private static async Task<int> Rating(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, GameMode game, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand(game == GameMode.EightBall
            ? "SELECT rating FROM players WHERE id = $1"
            : "SELECT rating FROM game_ratings WHERE player_id = $1 AND game = $2", c, tx);
        cmd.Parameters.AddWithValue(playerId);
        if (game != GameMode.EightBall) cmd.Parameters.AddWithValue(Games.Name(game));
        return await cmd.ExecuteScalarAsync(ct) is int r ? r : 1000;
    }

    private GhostRunDto RunDto(DuelRow d, RunRow run, SoloRules rules, Ball[] balls) => new()
    {
        id = d.Id, game = Games.Name(d.Game),
        px = balls.Select(b => b.Pos.X.Raw).ToArray(), py = balls.Select(b => b.Pos.Y.Raw).ToArray(), on = balls.Select(b => b.OnTable).ToArray(),
        ballInHand = rules.BallInHand, breakShot = rules.BreakShot, done = run.Done,
        strokes = run.Strokes, fouls = run.Fouls, cleared = run.Cleared, total = balls.Length - 1, maxStrokes = Config.MaxStrokes(d.Game),
        foul = (int)rules.LastFoul, potted = rules.LastPotted, seconds = (int)(run.ThinkMs / 1000),
    };

    /// <summary>One stroke of this player's run, played here. The run's numbers change only this way.</summary>
    public async Task<(GhostRunDto run, bool finished, string error)> Shot(string playerId, string id, Shot shot, bool placeCue, FxVec2 cue, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        DuelRow d = await LoadDuel(c, tx, id, true, ct);
        int seat = d == null ? -1 : SeatOf(d, playerId);
        string why = CannotPlay(d, seat);
        if (why != null) return (null, false, why);
        RunRow run = await LoadRun(c, tx, d.Id, seat, true, ct);
        if (run == null) return (null, false, "ghost_not_started");
        if (run.Done) return (null, false, "ghost_done");
        GhostConfig cfg = Config;
        Replay replay = Kiy.Core.Replay.Read(run.Replay);
        SoloRules rules = SoloRun.Replay(replay, cfg.MaxStrokes(d.Game), out Ball[] balls, out _);
        if (!SoloRun.Play(rules, balls, shot, placeCue, cue, out ShotSim sim)) return (null, false, "bad_shot");
        shot.Call = 0;
        replay.AddShot(0, shot, placeCue, placeCue ? cue : FxVec2.Zero, sim.Hash());
        long think = (long)Math.Clamp((Now - run.LastAt).TotalMilliseconds, 0, cfg.thinkCapSeconds * 1000.0);
        run.Strokes = rules.Strokes; run.Fouls = rules.Fouls; run.Cleared = SoloRules.Cleared(balls); run.ThinkMs += think; run.Done = rules.Done;
        await SaveRun(c, tx, run, replay.Write(), ct);
        if (run.Done) await RunDone(c, tx, d, seat, ct);
        await tx.CommitAsync(ct);
        return (RunDto(d, run, rules, balls), run.Done, null);
    }

    /// <summary>The player stops: the run counts as it stands.</summary>
    public async Task<(GhostRunDto run, bool finished, string error)> End(string playerId, string id, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        DuelRow d = await LoadDuel(c, tx, id, true, ct);
        int seat = d == null ? -1 : SeatOf(d, playerId);
        string why = CannotPlay(d, seat);
        if (why != null) return (null, false, why);
        RunRow run = await LoadRun(c, tx, d.Id, seat, true, ct);
        if (run == null) return (null, false, "ghost_not_started");
        if (run.Done) return (null, false, "ghost_done");
        Replay replay = Kiy.Core.Replay.Read(run.Replay);
        SoloRules rules = SoloRun.Replay(replay, Config.MaxStrokes(d.Game), out Ball[] balls, out _);
        run.Done = true;
        await SaveRun(c, tx, run, run.Replay, ct);
        await RunDone(c, tx, d, seat, ct);
        await tx.CommitAsync(ct);
        return (RunDto(d, run, rules, balls), true, null);
    }

    private async Task SaveRun(NpgsqlConnection c, NpgsqlTransaction tx, RunRow run, string replay, CancellationToken ct)
    {
        await using var up = new NpgsqlCommand("""
            UPDATE ghost_runs SET replay = $2, strokes = $3, fouls = $4, cleared = $5, think_ms = $6, done = $7, last_at = $8,
                finished_at = CASE WHEN $7 THEN $8 ELSE NULL END
            WHERE id = $1
            """, c, tx);
        up.Parameters.AddWithValue(run.Id); up.Parameters.AddWithValue(replay); up.Parameters.AddWithValue(run.Strokes);
        up.Parameters.AddWithValue(run.Fouls); up.Parameters.AddWithValue(run.Cleared); up.Parameters.AddWithValue(run.ThinkMs);
        up.Parameters.AddWithValue(run.Done); up.Parameters.AddWithValue(Now);
        run.LastAt = Now;
        await up.ExecuteNonQueryAsync(ct);
    }

    /// <summary>A run is over: the challenger's sends the challenge on (the opponent's hours start); the opponent's decides it.</summary>
    private async Task RunDone(NpgsqlConnection c, NpgsqlTransaction tx, DuelRow d, int seat, CancellationToken ct)
    {
        if (seat == 0)
        {
            if (d.Kind == "random" && d.Opponent == null)
            {
                // a pool run: it waits for a rival; playing it pays the little "played" chalk
                await SetStatus(c, tx, d.Id, "pool", -2, ct);
                await Pay(c, tx, d.Id, 0, d.Challenger, Config.playChalk, ct);
                return;
            }
            await using var sent = new NpgsqlCommand("UPDATE ghost_duels SET sent_at = $2, expires_at = $3 WHERE id = $1", c, tx);
            sent.Parameters.AddWithValue(d.Id); sent.Parameters.AddWithValue(Now); sent.Parameters.AddWithValue(Now.AddHours(Config.hours));
            await sent.ExecuteNonQueryAsync(ct);
            return;
        }
        await Decide(c, tx, d, ct);
    }

    /// <summary>Both runs are in (or the time is up): the better run wins; chalk to each live player, once.</summary>
    private async Task Decide(NpgsqlConnection c, NpgsqlTransaction tx, DuelRow d, CancellationToken ct)
    {
        GhostConfig cfg = Config;
        RunRow a = await LoadRun(c, tx, d.Id, 0, false, ct), b = await LoadRun(c, tx, d.Id, 1, false, ct);
        int cmp = SoloScore.Compare(Score(a), Score(b), cfg.foulPenalty);
        int winner = cmp > 0 ? 0 : cmp < 0 ? 1 : -1;
        await SetStatus(c, tx, d.Id, "done", winner, ct);
        for (int seat = 0; seat < 2; seat++)
        {
            if (seat == 0 && d.Kind == "random") continue;   // a stored run: its owner is not in this duel
            string player = seat == 0 ? d.Challenger : d.Opponent;
            int chalk = winner < 0 ? cfg.drawChalk : winner == seat ? cfg.winChalk : cfg.playChalk;
            await Pay(c, tx, d.Id, seat, player, chalk, ct);
        }
    }

    private static SoloScore Score(RunRow r) => r == null ? default : new SoloScore { Cleared = r.Cleared, Strokes = r.Strokes, Fouls = r.Fouls, ThinkMs = r.ThinkMs };

    private async Task SetStatus(NpgsqlConnection c, NpgsqlTransaction tx, string id, string status, int winner, CancellationToken ct)
    {
        await using var up = new NpgsqlCommand("UPDATE ghost_duels SET status = $2, winner = $3, finished_at = $4 WHERE id = $1", c, tx);
        up.Parameters.AddWithValue(id); up.Parameters.AddWithValue(status); up.Parameters.AddWithValue(winner); up.Parameters.AddWithValue(Now);
        await up.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Chalk for a duel seat: once (the ledger key), and at most rewardsPerDay such payments a day.</summary>
    private async Task Pay(NpgsqlConnection c, NpgsqlTransaction tx, string duel, int seat, string player, int chalk, CancellationToken ct)
    {
        if (chalk <= 0 || player == null) return;
        await using (var count = new NpgsqlCommand(
            "SELECT count(*) FROM ledger WHERE player_id = $1 AND reason = 'ghost_duel' AND created_at > now() - interval '1 day'", c, tx))
        {
            count.Parameters.AddWithValue(player);
            if ((long)(await count.ExecuteScalarAsync(ct))! >= Config.rewardsPerDay) return;
        }
        await Wallet.Post(c, tx, player, "chalk", chalk, "ghost_duel", "ghost:" + duel + ":" + seat, false, ct);
        await using var up = new NpgsqlCommand("UPDATE ghost_runs SET reward = $3 WHERE duel_id = $1 AND seat = $2", c, tx);
        up.Parameters.AddWithValue(duel); up.Parameters.AddWithValue(seat); up.Parameters.AddWithValue(chalk);
        await up.ExecuteNonQueryAsync(ct);
    }

    // ---------------------------------------------------------------- expiry

    /// <summary>
    /// Duels whose hours ran out: a challenger who never finished, or an opponent who never started, ends it with no
    /// winner ("expired", no chalk); an opponent who started has their run counted as it stands, and the duel is decided.
    /// Returns how many duels it closed.
    /// </summary>
    public async Task<int> Expire(CancellationToken ct = default)
    {
        var ids = new List<string>();
        await using (var c = await _db.Open(ct))
        await using (var cmd = new NpgsqlCommand("SELECT id FROM ghost_duels WHERE status = 'open' AND expires_at <= $1 LIMIT 200", c))
        {
            cmd.Parameters.AddWithValue(Now);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) ids.Add(r.GetString(0));
        }
        int closed = 0;
        foreach (string id in ids)
        {
            await using var c = await _db.Open(ct);
            await using var tx = await c.BeginTransactionAsync(ct);
            DuelRow d = await LoadDuel(c, tx, id, true, ct);
            if (d == null || d.Status != "open" || d.ExpiresAt > Now) continue;
            RunRow a = await LoadRun(c, tx, id, 0, true, ct), b = await LoadRun(c, tx, id, 1, true, ct);
            if (a is { Done: true } && b != null)
            {
                if (!b.Done) { b.Done = true; await SaveRun(c, tx, b, b.Replay, ct); }
                await Decide(c, tx, d, ct);
            }
            else await SetStatus(c, tx, id, "expired", -2, ct);
            await tx.CommitAsync(ct);
            closed++;
            try
            {
                if (d.Kind != "random") await Tell(id, d.Opponent, ct);
                else if (d.Opponent != null) await Tell(id, d.Challenger, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException) { _log.LogWarning(e, "telling about ghost duel {Id} failed", id); }
        }
        return closed;
    }

    // ---------------------------------------------------------------- telling and showing

    /// <summary>Tells the other player of the duel what changed (<paramref name="actor"/> did it): the inbox entry if online, else a push.</summary>
    private async Task Tell(string id, string actor, CancellationToken ct)
    {
        DuelRow d;
        await using (var c = await _db.Open(ct)) d = await LoadDuel(c, null, id, false, ct);
        if (d == null) return;
        if (d.Kind == "random") return;   // the stored run's owner is not told about every race
        string other = actor == d.Challenger ? d.Opponent : actor == d.Opponent ? d.Challenger : actor;
        if (other == null) return;
        Session s = _lobby.SessionOf(other);
        if (s != null) { s.Send(await DuelMsg(id, other, ct)); return; }
        string name;
        await using (var c = await _db.Open(ct))
        await using (var cmd = new NpgsqlCommand("SELECT name FROM players WHERE id = $1", c))
        {
            cmd.Parameters.AddWithValue(actor ?? "");
            name = await cmd.ExecuteScalarAsync(ct) as string ?? "";
        }
        (string title, string body) = d.Status switch
        {
            "done" => ("Ruh duelinin nəticəsi", name + " oynadı: nəticəyə bax"),
            "expired" => ("Ruh dueli bitdi", "Vaxt doldu"),
            _ when d.SentAt != null && other == d.Opponent => ("Ruh dueli", name + " səni Ruh duelinə çağırır · 24 saatın var"),
            _ => ("Ruh dueli", name + " çağırışını qəbul etdi"),
        };
        await _push.Send(new[] { other }, title, body, ct);
    }

    /// <summary>The duels this player is in (the open ones first), the last 30 days.</summary>
    public async Task<GhostListDto> List(string playerId, CancellationToken ct = default)
    {
        var ids = new List<string>();
        int open;
        await using (var c = await _db.Open(ct))
        {
            await using (var cmd = new NpgsqlCommand("""
                SELECT id FROM ghost_duels
                WHERE (opponent = $1 OR challenger = $1 AND (kind <> 'random' OR opponent IS NULL)) AND created_at > $2
                ORDER BY (status = 'open') DESC, created_at DESC LIMIT 40
                """, c))
            {
                cmd.Parameters.AddWithValue(playerId); cmd.Parameters.AddWithValue(Now.AddDays(-30));
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) ids.Add(r.GetString(0));
            }
            open = await OpenCount(c, null, playerId, ct);
        }
        var items = new List<GhostDuelDto>();
        foreach (string id in ids) if (await Duel(id, playerId, ct) is GhostDuelDto dto) items.Add(dto);
        return new GhostListDto { items = items.ToArray(), open = open, maxOpen = Config.maxOpen };
    }

    /// <summary>A duel as <paramref name="viewer"/> sees it.</summary>
    public async Task<GhostDuelDto> Duel(string id, string viewer, CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        DuelRow d = await LoadDuel(c, null, id, false, ct);
        if (d == null) return null;
        int seat = SeatOf(d, viewer);
        if (seat < 0) seat = 1;   // someone opening a link that is not theirs (yet): as the opponent would
        RunRow[] runs = { await LoadRun(c, null, id, 0, false, ct), await LoadRun(c, null, id, 1, false, ct) };
        string[] players = { d.Challenger, d.Opponent };
        var known = players.Where(x => x != null).Distinct().ToList();
        var names = new Dictionary<string, string>();
        await using (var cmd = new NpgsqlCommand("SELECT id, name FROM players WHERE id = ANY($1)", c))
        {
            cmd.Parameters.AddWithValue(known.ToArray());
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) names[r.GetString(0)] = r.GetString(1);
        }
        var faces = await Inventory.Faces(c, _econ, known, ct);
        int reward = 0;
        await using (var cmd = new NpgsqlCommand("SELECT reward FROM ghost_runs WHERE duel_id = $1 AND seat = $2", c))
        {
            cmd.Parameters.AddWithValue(id); cmd.Parameters.AddWithValue(seat);
            if (await cmd.ExecuteScalarAsync(ct) is int rw) reward = rw;
        }
        bool mineDone = runs[seat]?.Done == true || d.Status != "open";
        GhostSideDto Side(int s, bool show)
        {
            string pl = players[s];
            RunRow run = runs[s];
            var side = new GhostSideDto { played = run != null, done = run?.Done == true, ghost = s == 0 && d.Kind == "random" && d.Opponent != null };
            if (pl != null)
            {
                side.name = names.GetValueOrDefault(pl, "");
                side.handle = Social.Handle(pl);
                (side.avatar, side.frame) = faces.TryGetValue(pl, out var f) ? f : (null, null);
            }
            if (run != null && show)
            {
                side.cleared = run.Cleared; side.strokes = run.Strokes; side.fouls = run.Fouls; side.seconds = (int)(run.ThinkMs / 1000);
                side.penalized = run.Strokes + run.Fouls * Config.foulPenalty;
            }
            return side;
        }
        var dto = new GhostDuelDto
        {
            id = d.Id, game = Games.Name(d.Game), kind = d.Kind, status = d.Status, seat = seat, reward = reward,
            link = "kiy://ghost/" + d.Id, url = "/g/" + d.Id,
            maxStrokes = Config.MaxStrokes(d.Game), total = d.Game == GameMode.NineBall ? 9 : 15,
            secondsLeft = d.Status == "open" ? (int)Math.Max(0, (d.ExpiresAt - Now).TotalSeconds) : 0,
            me = Side(seat, true), them = Side(1 - seat, mineDone),
        };
        dto.myTurn = d.Status == "open" && runs[seat]?.Done != true && CannotPlay(d, SeatOf(d, viewer)) == null;
        if (d.Status == "done") dto.result = d.Winner < 0 ? "draw" : d.Winner == seat ? "win" : "loss";
        return dto;
    }

    /// <summary>A run to watch (its strokes as a replay): only once the watcher's own run is over, so nobody scouts the rack.</summary>
    public async Task<(string replay, string name, string error)> Watch(string playerId, string id, int seat, CancellationToken ct = default)
    {
        if (seat is < 0 or > 1) return (null, null, "no_ghost");
        await using var c = await _db.Open(ct);
        DuelRow d = await LoadDuel(c, null, id, false, ct);
        int mine = d == null ? -1 : SeatOf(d, playerId);
        if (mine < 0) return (null, null, "no_ghost");
        RunRow own = await LoadRun(c, null, id, mine, false, ct);
        if (seat != mine && d.Status == "open" && own?.Done != true) return (null, null, "ghost_play_first");
        RunRow run = await LoadRun(c, null, id, seat, false, ct);
        if (run == null) return (null, null, "ghost_no_run");
        await using var cmd = new NpgsqlCommand("SELECT name FROM players WHERE id = $1", c);
        cmd.Parameters.AddWithValue(run.Player);
        return (run.Replay, await cmd.ExecuteScalarAsync(ct) as string ?? "", null);
    }

    /// <summary>The web page a shared challenge link opens (kiy://ghost/&lt;id&gt; in the game, or where to get it).</summary>
    public static void Map(WebApplication app)
    {
        app.MapGet("/g/{id}", async (GhostDuels ghosts, string id) =>
        {
            if (string.IsNullOrEmpty(id) || id.Length > 16) return Results.NotFound();
            GhostDuelDto d = await ghosts.Duel(id, "", default);
            if (d == null) return Results.NotFound();
            string name = System.Net.WebUtility.HtmlEncode(d.them?.name ?? ""), safe = System.Net.WebUtility.HtmlEncode(d.id);
            string html = $$"""
                <!doctype html><html lang="az"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
                <title>Kiy · Ruh dueli</title><meta property="og:title" content="{{name}} səni Ruh duelinə çağırır">
                <style>body{margin:0;min-height:100vh;display:flex;align-items:center;justify-content:center;background:#0c0b0c;color:#f3ead8;font:16px/1.5 -apple-system,Inter,sans-serif}
                main{max-width:340px;padding:24px;text-align:center}h1{font:600 28px Georgia,serif;margin:0 0 8px}p{color:#b9ad97;margin:0 0 24px}
                a{display:block;padding:14px;border-radius:14px;background:linear-gradient(#fce9b6,#d9a84f);color:#241703;font-weight:700;text-decoration:none}</style></head>
                <body><main><h1>Ruh dueli</h1><p>{{name}} eyni stolu təmizlədi. Sən daha yaxşısını bacararsan? 24 saatın var.</p><a href="kiy://ghost/{{safe}}">Oyunda aç</a></main></body></html>
                """;
            return Results.Content(html, "text/html; charset=utf-8");
        }).RequireRateLimiting(Limits.Store);
    }
}

/// <summary>Closes Ruh duels whose time ran out, once a minute.</summary>
public sealed class GhostSweeper : BackgroundService
{
    private readonly GhostDuels _ghosts;
    private readonly ILogger<GhostSweeper> _log;

    public GhostSweeper(GhostDuels ghosts, ILogger<GhostSweeper> log) { _ghosts = ghosts; _log = log; }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        while (await timer.WaitForNextTickAsync(ct))
        {
            try { await _ghosts.Expire(ct); }
            catch (Exception e) when (e is not OperationCanceledException) { _log.LogError(e, "closing expired ghost duels failed"); }
        }
    }
}
