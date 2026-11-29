using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Kiy.Core;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

/// <summary>progression.json "weeklyShot": the contest's games in turn, what every solver gets, and the top places' prizes.</summary>
public sealed class WeeklyShotRules
{
    /// <summary>The week's game, in turn by ISO week number (the admin can pick another puzzle for any week).</summary>
    public List<string> games { get; set; } = new() { "9ball", "snooker", "pyramid", "8ball" };
    /// <summary>Chalk for every player who solved the week's puzzle, paid when the week closes.</summary>
    public int solverChalk { get; set; } = 300;
    /// <summary>Prizes by place among the solvers (as Grand Prix prizes: an entry covers its place down to the next one's).</summary>
    public List<PlacePrize> prizes { get; set; } = new();
    /// <summary>Rows a leaderboard sends.</summary>
    public int boardSize { get; set; } = 50;
    /// <summary>The push sent to the prize winners when the week closes ({0} = the place).</summary>
    public string pushTitle { get; set; } = "Həftənin zərbəsi";
    public string pushBody { get; set; } = "Həftənin zərbəsində {0}. yeri tutdun! Mükafatın hesabındadır.";
}

/// <summary>"Həftənin zərbəsi" as the phone shows it (data of a "wshot" message). The layout fields are DailyShotDto's.</summary>
public sealed class WeeklyShotDto
{
    public string week;            // Monday of the week, "2026-11-23" (Baku time)
    public string game = "8ball", kind = "pot";
    public int target, pocket, via = -1, difficulty = 3;
    public long[] px, py;
    public bool[] on;
    public int attempts;           // my tries this week (no limit)
    public bool solved;
    public int solveAttempts;      // the tries it took me (0 = not solved)
    public int rank;               // my place among the solvers worldwide (0 = not solved)
    public int players, solvers;   // who tried this week, who solved it
    public double solveRate;       // solvers / players, 0..1
    public int secondsLeft;        // to Sunday 23:59:59 Baku time
    public int solverChalk, topPrizes;   // what a solver gets at the close; how many top places win a prize
    public string result = "";     // after a try: "solved", "missed", "done" (solved before)
}

public sealed class WeeklyRowDto
{
    public int rank, attempts;
    public string name, avatar, frame, handle, country;
    public bool me;
}

/// <summary>The contest's table in one scope (data of a "wshot_lb" message).</summary>
public sealed class WeeklyBoardDto
{
    public string week, scope, label;
    public WeeklyRowDto[] top = Array.Empty<WeeklyRowDto>();
    public int myRank, solvers, players;   // in the scope; myRank 0 = I have not solved it
}

/// <summary>
/// The weekly trick-shot contest ("Həftənin zərbəsi"): one hard puzzle a week, Monday 00:00 to Sunday 23:59 Baku time,
/// built by the daily-shot generator (<see cref="DailyPuzzle.For"/> with a seed whose day is a hard one), the game in turn
/// (progression.json weeklyShot.games) unless the admin picked another. Tries are unlimited, and every try is a shot the
/// server plays itself (as for the daily puzzle): the phone never says it solved it. Solvers rank by the fewest tries to
/// the first solve, then by who solved first. When the week is over every server runs <see cref="WeeklyShotCloser"/>; the
/// one that inserts the week into weekly_shot_paid pays it in the same transaction (the Grand Prix's gp_paid, ADR 0004
/// §9), and every payment has its own ledger key, so a week pays exactly once however many servers there are.
/// Messages: wshot (state), wshot_try(angle, power, spinX, spinY, ball), wshot_lb(code = scope).
/// </summary>
public sealed class WeeklyShots
{
    public static readonly HashSet<string> Messages = new() { "wshot", "wshot_try", "wshot_lb" };
    /// <summary>Seeds of made-up puzzles start here: far past every real day, so they never repeat a daily puzzle.</summary>
    public const int SeedBase = 100_000;

    private readonly Db _db;
    private readonly Progression _rules;
    private readonly Economy _econ;
    private readonly TimeProvider _time;
    private readonly ConcurrentDictionary<(GameMode, int), Lazy<Task<DailyPuzzle>>> _puzzles = new();

    public WeeklyShots(Db db, Progression rules, Economy econ, TimeProvider time) { _db = db; _rules = rules; _econ = econ; _time = time; }

    // ---------------------------------------------------------------- the week

    /// <summary>The week (its Monday in Baku time, "2026-11-23") that <paramref name="now"/> is in, and the seconds left in it.</summary>
    public (string week, int secondsLeft) Window(DateTimeOffset now)
    {
        DateTime l = _rules.Local(now);
        DateTime monday = l.Date.AddDays(-(((int)l.DayOfWeek + 6) % 7));
        return (monday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), (int)Math.Ceiling((monday.AddDays(7) - l).TotalSeconds));
    }

    public string CurrentWeek => Window(_time.GetUtcNow()).week;

    public static DateTime Monday(string week) => DateTime.ParseExact(week, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>The week's game by default: in turn by ISO week number, like the Grand Prix.</summary>
    public GameMode DefaultGame(string week)
    {
        List<string> list = _rules.WeeklyShot.games;
        if (list == null || list.Count == 0) return GameMode.NineBall;
        DateTime monday = Monday(week);
        int n = ISOWeek.GetWeekOfYear(monday) + 53 * ISOWeek.GetYear(monday);
        return Games.Parse(list[n % list.Count]);
    }

    /// <summary>The first seed at or after <paramref name="from"/> that the generator treats as a hard day (a weekend).</summary>
    public static int HardSeed(int from)
    {
        int s = from;
        while (DailyPuzzle.BandFor(s) != 3) s++;
        return s;
    }

    /// <summary>The week's own seed: its Monday's day number past <see cref="SeedBase"/>, moved onto a hard day.</summary>
    public static int DefaultSeed(string week) => HardSeed(SeedBase + (int)(Monday(week) - DateTime.UnixEpoch).TotalDays);

    /// <summary>A new hard seed nobody has played (the admin's "create a new one").</summary>
    public static int RandomSeed() => HardSeed(SeedBase + 50_000 + RandomNumberGenerator.GetInt32(0, 1_000_000));

    public static bool KnownGame(string name) => Games.All.Any(g => Games.Name(g) == name);

    /// <summary>A puzzle, made once per (game, seed) in the background: a few hundred play-outs.</summary>
    public Task<DailyPuzzle> Puzzle(GameMode game, int seed) =>
        _puzzles.GetOrAdd((game, seed), k => new Lazy<Task<DailyPuzzle>>(() => Task.Run(() => DailyPuzzle.For(k.Item1, k.Item2)))).Value;

    /// <summary>The week's puzzle choice: the admin's, else the default, written down the first time so every server agrees.</summary>
    public async Task<(GameMode game, int seed, string source)> Choice(NpgsqlConnection c, string week, CancellationToken ct)
    {
        for (int pass = 0; pass < 2; pass++)
        {
            await using (var sel = new NpgsqlCommand("SELECT game, seed, source FROM weekly_shots WHERE week = $1", c))
            {
                sel.Parameters.AddWithValue(week);
                await using var r = await sel.ExecuteReaderAsync(ct);
                if (await r.ReadAsync(ct)) return (Games.Parse(r.GetString(0)), r.GetInt32(1), r.GetString(2));
            }
            await using var ins = new NpgsqlCommand("INSERT INTO weekly_shots (week, game, seed) VALUES ($1, $2, $3) ON CONFLICT DO NOTHING", c);
            ins.Parameters.AddWithValue(week); ins.Parameters.AddWithValue(Games.Name(DefaultGame(week))); ins.Parameters.AddWithValue(DefaultSeed(week));
            await ins.ExecuteNonQueryAsync(ct);
        }
        throw new InvalidOperationException("weekly shot " + week);
    }

    // ---------------------------------------------------------------- messages

    public async Task Handle(Session s, Msg m, CancellationToken ct)
    {
        switch (m.t)
        {
            case "wshot":
                s.Send(Message(await State(s.Player.Id, ct)));
                break;
            case "wshot_try":
                s.Send(Message(await Try(s.Player.Id, new Shot(m.angle, m.power, m.spinX, m.spinY, m.ball), ct)));
                break;
            case "wshot_lb":
                var (board, error) = await Board(s.Player, m.code, ct);
                if (error != null) s.Error(error);
                else s.Send(new Msg { t = "wshot_lb", code = board.scope, data = JsonSerializer.Serialize(board, Progress.Json) });
                break;
        }
    }

    private static Msg Message(WeeklyShotDto d) => new() { t = "wshot", game = d.game, data = JsonSerializer.Serialize(d, Progress.Json) };

    public async Task<WeeklyShotDto> State(string playerId, CancellationToken ct = default)
    {
        var (week, left) = Window(_time.GetUtcNow());
        await using var c = await _db.Open(ct);
        var (game, seed, _) = await Choice(c, week, ct);
        DailyPuzzle p = await Puzzle(game, seed);
        var dto = new WeeklyShotDto
        {
            week = week, secondsLeft = left, game = Games.Name(game), kind = DailyShots.KindName(p.Kind),
            target = p.Target, pocket = p.Pocket, via = p.Via, difficulty = p.Difficulty,
            px = p.Balls.Select(b => b.Pos.X.Raw).ToArray(), py = p.Balls.Select(b => b.Pos.Y.Raw).ToArray(), on = p.Balls.Select(b => b.OnTable).ToArray(),
            solverChalk = _rules.WeeklyShot.solverChalk, topPrizes = TopPrizes(),
        };
        await using (var cmd = new NpgsqlCommand("SELECT attempts, coalesce(solve_attempts, 0), solved_at IS NOT NULL FROM weekly_shot_tries WHERE week = $1 AND player_id = $2", c))
        {
            cmd.Parameters.AddWithValue(week); cmd.Parameters.AddWithValue(playerId);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) { dto.attempts = r.GetInt32(0); dto.solveAttempts = r.GetInt32(1); dto.solved = r.GetBoolean(2); }
        }
        await using (var cmd = new NpgsqlCommand("SELECT count(*), count(*) FILTER (WHERE solved_at IS NOT NULL) FROM weekly_shot_tries WHERE week = $1", c))
        {
            cmd.Parameters.AddWithValue(week);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            dto.players = (int)r.GetInt64(0); dto.solvers = (int)r.GetInt64(1);
        }
        dto.solveRate = dto.players > 0 ? Math.Round((double)dto.solvers / dto.players, 4) : 0;
        if (dto.solved) dto.rank = await RankOf(c, week, playerId, "true", ct);
        return dto;
    }

    /// <summary>How many top places win more than the solver's chalk (0 when the prizes never end or there are none).</summary>
    private int TopPrizes()
    {
        bool on = false;
        foreach (PlacePrize pr in _rules.WeeklyShot.prizes.OrderBy(x => x.place))
        {
            bool has = pr.trophy || pr.item != null || pr.gold > 0 || pr.chalk > 0;
            if (on && !has) return pr.place - 1;
            on = has;
        }
        return 0;
    }

    /// <summary>The order of the solvers: fewest tries to the first solve, then who solved first (the id only breaks a dead heat).</summary>
    private const string Order = "solve_attempts, solved_at, player_id";

    private static async Task<int> RankOf(NpgsqlConnection c, string week, string playerId, string where, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand($"""
            SELECT rank FROM (SELECT w.player_id, row_number() OVER (ORDER BY w.{Order.Replace(", ", ", w.")}) AS rank
                              FROM weekly_shot_tries w JOIN players o ON o.id = w.player_id
                              WHERE w.week = $2 AND w.solved_at IS NOT NULL AND {where}) s
            WHERE s.player_id = $1
            """, c);
        cmd.Parameters.AddWithValue(playerId); cmd.Parameters.AddWithValue(week);
        object v = await cmd.ExecuteScalarAsync(ct);
        return v is long n ? (int)n : 0;
    }

    /// <summary>
    /// One try: counted first (in a row lock, so a dropped connection or two phones cannot lose one), then played by the
    /// server; the first solve keeps the count it took and the time. After a solve nothing more is counted.
    /// </summary>
    public async Task<WeeklyShotDto> Try(string playerId, Shot shot, CancellationToken ct = default)
    {
        string week = CurrentWeek;
        GameMode game; int seed;
        await using (var c0 = await _db.Open(ct)) (game, seed, _) = await Choice(c0, week, ct);
        DailyPuzzle puzzle = await Puzzle(game, seed);
        if (!puzzle.ValidShot(shot)) return Result(await State(playerId, ct), "missed");

        await using (var c = await _db.Open(ct))
        await using (var tx = await c.BeginTransactionAsync(ct))
        {
            await using (var ins = new NpgsqlCommand("INSERT INTO weekly_shot_tries (week, player_id) VALUES ($1, $2) ON CONFLICT DO NOTHING", c, tx))
            {
                ins.Parameters.AddWithValue(week); ins.Parameters.AddWithValue(playerId);
                await ins.ExecuteNonQueryAsync(ct);
            }
            bool solved;
            await using (var sel = new NpgsqlCommand("SELECT solved_at IS NOT NULL FROM weekly_shot_tries WHERE week = $1 AND player_id = $2 FOR UPDATE", c, tx))
            {
                sel.Parameters.AddWithValue(week); sel.Parameters.AddWithValue(playerId);
                solved = (bool)(await sel.ExecuteScalarAsync(ct))!;
            }
            if (solved) { await tx.RollbackAsync(ct); return Result(await State(playerId, ct), "done"); }
            bool works = puzzle.Solves(shot);
            await using (var up = new NpgsqlCommand("""
                UPDATE weekly_shot_tries SET attempts = attempts + 1,
                    solve_attempts = CASE WHEN $3 THEN attempts + 1 END, solved_at = CASE WHEN $3 THEN $4 END
                WHERE week = $1 AND player_id = $2
                """, c, tx))
            {
                up.Parameters.AddWithValue(week); up.Parameters.AddWithValue(playerId); up.Parameters.AddWithValue(works);
                up.Parameters.AddWithValue(_time.GetUtcNow().UtcDateTime);
                await up.ExecuteNonQueryAsync(ct);
            }
            await tx.CommitAsync(ct);
            return Result(await State(playerId, ct), works ? "solved" : "missed");
        }
    }

    private static WeeklyShotDto Result(WeeklyShotDto d, string result) { d.result = result; return d; }

    /// <summary>This week's solvers in one scope (the rating table's scopes: global, country, city, friends, club).</summary>
    public async Task<(WeeklyBoardDto board, string error)> Board(Player p, string scope, CancellationToken ct = default, string week = null)
    {
        scope = string.IsNullOrEmpty(scope) ? "global" : scope.Trim().ToLowerInvariant();
        week ??= CurrentWeek;
        await using var c = await _db.Open(ct);
        var (where, label, error) = await LeaderScope.Where(c, p, scope, ct);
        if (error != null) return (null, error);
        var dto = new WeeklyBoardDto { week = week, scope = scope, label = label };
        var rows = new List<WeeklyRowDto>();
        var ids = new List<string>();
        await using (var cmd = new NpgsqlCommand($"""
            SELECT w.player_id, o.name, w.solve_attempts, coalesce(o.country, ''), row_number() OVER (ORDER BY w.{Order.Replace(", ", ", w.")})
            FROM weekly_shot_tries w JOIN players o ON o.id = w.player_id
            WHERE w.week = $2 AND w.solved_at IS NOT NULL AND {where}
            ORDER BY 5 LIMIT $3
            """, c))
        {
            cmd.Parameters.AddWithValue(p.Id); cmd.Parameters.AddWithValue(week); cmd.Parameters.AddWithValue(Math.Clamp(_rules.WeeklyShot.boardSize, 1, 200));
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                ids.Add(r.GetString(0));
                rows.Add(new WeeklyRowDto { name = r.GetString(1), attempts = r.GetInt32(2), country = r.GetString(3), rank = (int)r.GetInt64(4), me = r.GetString(0) == p.Id });
            }
        }
        var faces = await Inventory.Faces(c, _econ, ids, ct);
        for (int i = 0; i < rows.Count; i++) { (rows[i].avatar, rows[i].frame) = faces[ids[i]]; rows[i].handle = Social.Handle(ids[i]); }
        dto.top = rows.ToArray();
        dto.myRank = await RankOf(c, week, p.Id, where, ct);
        await using (var cmd = new NpgsqlCommand($"""
            SELECT count(*), count(*) FILTER (WHERE w.solved_at IS NOT NULL)
            FROM weekly_shot_tries w JOIN players o ON o.id = w.player_id WHERE w.week = $2 AND {where}
            """, c))
        {
            cmd.Parameters.AddWithValue(p.Id); cmd.Parameters.AddWithValue(week);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            dto.players = (int)r.GetInt64(0); dto.solvers = (int)r.GetInt64(1);
        }
        return (dto, null);
    }

    // ---------------------------------------------------------------- the close

    /// <summary>
    /// Pays a finished week once: every solver gets weeklyShot.solverChalk, the top places their prize (a trophy, an item,
    /// gold or chalk). Returns how many solvers were paid, -1 when the week was paid before, null while it is not over.
    /// The weekly_shot_paid row, inserted first in the same transaction, makes a second server (or a second pass) wait
    /// and then do nothing; each payment also carries its own ledger key ("wshot:week:player:..."), as Wallet requires.
    /// </summary>
    public async Task<int?> PayWeek(string week, CancellationToken ct = default) => await PayWeek(week, null, ct);

    /// <param name="winners">filled with the players who won a place prize and their place (only when this call paid the week)</param>
    public async Task<int?> PayWeek(string week, List<(string player, int place)> winners, CancellationToken ct = default)
    {
        if (string.CompareOrdinal(week, CurrentWeek) >= 0) return null;
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await using (var mark = new NpgsqlCommand("INSERT INTO weekly_shot_paid (week) VALUES ($1) ON CONFLICT DO NOTHING", c, tx))
        {
            mark.Parameters.AddWithValue(week);
            if (await mark.ExecuteNonQueryAsync(ct) == 0) return -1;
        }
        var solvers = new List<string>();
        await using (var cmd = new NpgsqlCommand($"SELECT player_id FROM weekly_shot_tries WHERE week = $1 AND solved_at IS NOT NULL ORDER BY {Order}", c, tx))
        {
            cmd.Parameters.AddWithValue(week);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) solvers.Add(r.GetString(0));
        }
        WeeklyShotRules rules = _rules.WeeklyShot;
        for (int i = 0; i < solvers.Count; i++)
        {
            string player = solvers[i], key = "wshot:" + week + ":" + player;
            int place = i + 1;
            int chalk = rules.solverChalk;
            PlacePrize prize = Progression.PrizeFor(rules.prizes, place);
            // the trophy and the item are no ledger rows: a zero-amount mark goes first, as for the Grand Prix final
            bool first = await Wallet.Post(c, tx, player, "chalk", 0, "weekly_shot", key + ":prize", false, ct) != null;
            if (prize != null && first)
            {
                if (prize.trophy || prize.item != null || prize.gold > 0 || prize.chalk > 0) winners?.Add((player, place));
                chalk += prize.chalk;
                if (prize.item != null && _econ.Items.TryGetValue(prize.item, out CatalogItem it))
                {
                    Inventory.Grant g = await Inventory.GrantOne(c, tx, _econ, player, it, "weekly_shot", ct);
                    if (g == Inventory.Grant.Granted) await Inventory.CheckAuras(c, tx, _econ, player, ct);
                    else chalk += it.chalk > 0 ? it.chalk : 500;   // already owned or sold out: chalk, like any duplicate prize
                }
                if (prize.trophy)
                    await using (var t = new NpgsqlCommand("INSERT INTO trophies (player_id, kind, place, label) VALUES ($1, 'weekly_shot', $2, 'Həftənin zərbəsi')", c, tx))
                    {
                        t.Parameters.AddWithValue(player); t.Parameters.AddWithValue(place);
                        await t.ExecuteNonQueryAsync(ct);
                    }
                if (prize.gold > 0) await Wallet.Post(c, tx, player, "gold", prize.gold, "weekly_shot", key + ":gold", false, ct);
            }
            if (chalk > 0) await Wallet.Post(c, tx, player, "chalk", chalk, "weekly_shot", key + ":chalk", false, ct);
        }
        await using (var done = new NpgsqlCommand("UPDATE weekly_shot_paid SET solvers = $2 WHERE week = $1", c, tx))
        {
            done.Parameters.AddWithValue(week); done.Parameters.AddWithValue(solvers.Count);
            await done.ExecuteNonQueryAsync(ct);
        }
        await tx.CommitAsync(ct);
        return solvers.Count;
    }

    /// <summary>Finished weeks that someone played and nobody has paid yet (the last one, or more after a long stop).</summary>
    public async Task<List<string>> UnpaidWeeks(CancellationToken ct = default)
    {
        await using var c = await _db.Open(ct);
        await using var cmd = new NpgsqlCommand("""
            SELECT DISTINCT w.week FROM weekly_shot_tries w
            WHERE w.week < $1 AND NOT EXISTS (SELECT 1 FROM weekly_shot_paid p WHERE p.week = w.week) ORDER BY 1 LIMIT 8
            """, c);
        cmd.Parameters.AddWithValue(CurrentWeek);
        var weeks = new List<string>();
        await using var r = await cmd.ExecuteReaderAsync(ct);
        while (await r.ReadAsync(ct)) weeks.Add(r.GetString(0));
        return weeks;
    }
}

/// <summary>
/// Closes each finished contest week (checked every minute). It runs on every server; the paid mark and the ledger keys
/// make sure only one pays it (ADR 0004 §9: like GrandPrixPayer, no owner lease is needed since nothing is played live).
/// </summary>
public sealed class WeeklyShotCloser : BackgroundService
{
    private readonly WeeklyShots _shots;
    private readonly Push _push;
    private readonly Progression _rules;
    private readonly ILogger<WeeklyShotCloser> _log;

    public WeeklyShotCloser(WeeklyShots shots, Push push, Progression rules, ILogger<WeeklyShotCloser> log) { _shots = shots; _push = push; _rules = rules; _log = log; }

    /// <summary>One pass (also for tests): pays every finished, unpaid week.</summary>
    public async Task Run(CancellationToken ct = default)
    {
        foreach (string week in await _shots.UnpaidWeeks(ct))
        {
            var winners = new List<(string player, int place)>();
            int? paid = await _shots.PayWeek(week, winners, ct);
            if (paid < 0) continue;
            _log.LogInformation("weekly shot {Week}: paid {Count} solvers", week, paid);
            // the prize winners hear of it (only the server that paid the week sends: a second pass gets -1 above)
            WeeklyShotRules rules = _rules.WeeklyShot;
            foreach (var w in winners)
            {
                try { await _push.Send(new[] { w.player }, rules.pushTitle, string.Format(CultureInfo.InvariantCulture, rules.pushBody, w.place), ct); }
                catch (Exception e) when (e is not OperationCanceledException) { _log.LogWarning(e, "weekly shot push to {Player} failed", w.player); }
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try { await Run(ct); }
            catch (Exception e) when (e is not OperationCanceledException) { _log.LogError(e, "closing the weekly shot failed"); }
        } while (await timer.WaitForNextTickAsync(ct));
    }
}
