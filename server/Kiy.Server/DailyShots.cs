using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Kiy.Core;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

/// <summary>One table's puzzle of the day in the picker: how it stands for this player.</summary>
public sealed class DailyShotTableDto
{
    public string game, kind;
    public int attempts, maxAttempts, difficulty, chalk;
    public bool solved;
}

/// <summary>"Günün zərbəsi" as the phone shows it (data of a "dshot" message): one table's puzzle, and all four in short.</summary>
public sealed class DailyShotDto
{
    public int day, number, target, pocket, attempts, maxAttempts, streak, chalk, secondsLeft;
    public double mult;
    public bool solved;
    public string result;          // after a try: "solved", "missed", "no_tries", "done" (already solved); otherwise empty
    public int reward;             // chalk the try just paid (the sweep bonus included)
    public long[] px, py;          // the layout: raw fixed-point positions of the game's balls (8-ball 16, 9-ball 10, pyramid 16, snooker 22)
    public bool[] on;              // which of them are on the table
    // every table (since the puzzle came to all four games)
    public string game = "8ball";  // the table this state is about
    public string kind = "pot";    // pot, combination, carom, called_pocket, svoyak, red, colour, escape
    public int via = -1;           // combination/carom: the lowest ball, to hit first; escape: the colour in the way
    public int difficulty = 1;     // 1 easy .. 3 hard
    public int solvedToday;        // tables solved today
    public int sweepChalk;         // paid once for solving all four in a day
    public bool sweepPaid;
    public int sweepReward;        // the sweep bonus this try paid (also inside reward)
    public DailyShotTableDto[] tables = Array.Empty<DailyShotTableDto>();
    public LiveOps.PuzzleThemeDto theme;   // the open event's dress (title, table, ball set); null on an ordinary day
}

/// <summary>
/// The daily puzzles (Kiy.Core.DailyPuzzle): every table has its own, the same layout for everyone each day, with its own
/// tries (progression.json dailyShot.games); the server plays every try itself, so only a shot that really works pays.
/// One streak for all tables: a day counts when any puzzle is solved, so a player who keeps to one game keeps it too, and
/// solving all four pays a sweep bonus once. Messages: dshot(game) (the state), dshot_try(game, angle, power, spinX, spinY, ball).
/// A message without a game is the 8-ball table, as before.
/// </summary>
public sealed class DailyShots
{
    public static readonly HashSet<string> Messages = new() { "dshot", "dshot_try" };

    private readonly Db _db;
    private readonly Progression _rules;
    private readonly TimeProvider _time;
    private readonly ILogger<DailyShots> _log;
    // a puzzle per table a day, made once in the background (a few hundred play-outs, 0.1..3.5 s), tomorrow's ahead of time
    private readonly ConcurrentDictionary<(int, GameMode), Lazy<Task<DailyPuzzle>>> _puzzles = new();
    private readonly ConcurrentDictionary<(int, GameMode), long> _millis = new();

    private readonly Economy _econ;

    public DailyShots(Db db, Progression rules, Economy econ, TimeProvider time, ILogger<DailyShots> log) { _db = db; _rules = rules; _econ = econ; _time = time; _log = log; }

    /// <summary>Today, as days since 1970-01-01 in the game's own time zone (the day changes at the same hour as quests).</summary>
    public int Today => (int)Math.Floor((_time.GetUtcNow() + TimeSpan.FromHours(_rules.UtcOffsetHours)).ToUnixTimeSeconds() / 86400.0);

    public DailyPuzzle Puzzle(int day, GameMode game = GameMode.EightBall) => PuzzleAsync(day, game).GetAwaiter().GetResult();

    public Task<DailyPuzzle> PuzzleAsync(int day, GameMode game)
    {
        Task<DailyPuzzle> t = Make(day, game);
        if (!_puzzles.ContainsKey((day + 1, game)))
            foreach (GameMode g in Games.All) _ = Make(day + 1, g);   // tomorrow's, so the day turns over without a wait
        foreach (var old in _puzzles.Keys)
            if (old.Item1 < day - 2) _puzzles.TryRemove(old, out _);
        return t;
    }

    private Task<DailyPuzzle> Make(int day, GameMode game) =>
        _puzzles.GetOrAdd((day, game), k => new Lazy<Task<DailyPuzzle>>(() => Task.Run(() =>
        {
            var clock = Stopwatch.StartNew();
            DailyPuzzle p = DailyPuzzle.For(game, day);
            _millis[k] = clock.ElapsedMilliseconds;
            _log.LogInformation("daily puzzle {Game} day {Day}: {Kind}, {Solutions}/{Grid} shots work, difficulty {Difficulty}, made in {Ms} ms",
                Games.Name(game), day, p.Kind, p.Solutions, DailyPuzzle.Grid, p.Difficulty, clock.ElapsedMilliseconds);
            return p;
        }))).Value;

    /// <summary>How long a puzzle took to make (ms), -1 while it is not made.</summary>
    public long MadeIn(int day, GameMode game) => _millis.TryGetValue((day, game), out long ms) ? ms : -1;

    public static string KindName(PuzzleKind k) => k switch
    {
        PuzzleKind.Combination => "combination",
        PuzzleKind.Carom => "carom",
        PuzzleKind.CalledPocket => "called_pocket",
        PuzzleKind.Svoyak => "svoyak",
        PuzzleKind.Red => "red",
        PuzzleKind.Colour => "colour",
        PuzzleKind.Escape => "escape",
        _ => "pot",
    };

    public async Task Handle(Session s, Msg m, CancellationToken ct, Shop shop)
    {
        switch (m.t)
        {
            case "dshot":
                s.Send(Message(await State(s.Player.Id, m.Game, ct)));
                break;
            case "dshot_try":
                DailyShotDto dto = await Try(s.Player.Id, m.Game, new Shot(m.angle, m.power, m.spinX, m.spinY, m.ball), ct);
                s.Send(Message(dto));
                if (dto.reward > 0) await shop.SendProfile(s, ct);
                break;
        }
    }

    private static Msg Message(DailyShotDto d) => new() { t = "dshot", game = d.game, data = JsonSerializer.Serialize(d, Progress.Json) };

    public Task<DailyShotDto> State(string playerId, CancellationToken ct) => State(playerId, GameMode.EightBall, ct);

    public async Task<DailyShotDto> State(string playerId, GameMode game, CancellationToken ct)
    {
        await using var c = await _db.Open(ct);
        return await State(c, null, playerId, game, ct);
    }

    private async Task<DailyShotDto> State(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, GameMode game, CancellationToken ct)
    {
        int day = Today;
        // all four (the picker shows each table's difficulty and chalk); made in parallel, once a day
        DailyPuzzle[] all = await Task.WhenAll(Games.All.Select(g => PuzzleAsync(day, g)));
        DailyPuzzle puzzle = all[Array.IndexOf(Games.All, game)];
        DailyShotRules r = _rules.DailyShot;
        var dto = new DailyShotDto
        {
            day = day, number = day - FirstDay() + 1, game = Games.Name(game), kind = KindName(puzzle.Kind),
            target = puzzle.Target, pocket = puzzle.Pocket, via = puzzle.Via, difficulty = puzzle.Difficulty,
            maxAttempts = r.Game(Games.Name(game)).attempts,
            px = puzzle.Balls.Select(b => b.Pos.X.Raw).ToArray(), py = puzzle.Balls.Select(b => b.Pos.Y.Raw).ToArray(),
            on = puzzle.Balls.Select(b => b.OnTable).ToArray(), result = "", sweepChalk = r.sweepChalk,
        };
        // an open event dresses the puzzle (title, table, ball set); the layout stays the day's own
        dto.theme = LiveOps.PuzzleTheme(_econ, DateTimeOffset.FromUnixTimeSeconds(day * 86400L + 12 * 3600L - (long)(_rules.UtcOffsetHours * 3600)));
        var next = _time.GetUtcNow() + TimeSpan.FromHours(_rules.UtcOffsetHours);
        dto.secondsLeft = (int)(86400 - (next.ToUnixTimeSeconds() % 86400));
        var rows = new Dictionary<string, (int attempts, bool solved)>();
        await using (var cmd = new NpgsqlCommand("SELECT game, attempts, solved FROM daily_shots WHERE player_id = $1 AND day = $2", c, tx))
        {
            cmd.Parameters.AddWithValue(playerId); cmd.Parameters.AddWithValue(day);
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            while (await rd.ReadAsync(ct)) rows[rd.GetString(0)] = (rd.GetInt32(1), rd.GetBoolean(2));
        }
        // days in a row with a solve before today (today, once anything is solved, counts too)
        var days = new List<int>();
        await using (var cmd = new NpgsqlCommand("SELECT DISTINCT day FROM daily_shots WHERE player_id = $1 AND solved AND day <= $2 ORDER BY day DESC LIMIT 400", c, tx))
        {
            cmd.Parameters.AddWithValue(playerId); cmd.Parameters.AddWithValue(day);
            await using var rd = await cmd.ExecuteReaderAsync(ct);
            while (await rd.ReadAsync(ct)) days.Add(rd.GetInt32(0));
        }
        int before = 0;
        foreach (int d in days) { if (d == day) continue; if (d != day - 1 - before) break; before++; }
        dto.solvedToday = rows.Values.Count(v => v.solved);
        dto.sweepPaid = dto.solvedToday >= Games.All.Length;
        dto.streak = before + (dto.solvedToday > 0 ? 1 : 0);
        dto.mult = Math.Round(Math.Min(r.maxMult, 1 + r.streakStep * before), 2);

        var tables = new List<DailyShotTableDto>();
        for (int i = 0; i < Games.All.Length; i++)
        {
            string name = Games.Name(Games.All[i]);
            rows.TryGetValue(name, out var row);
            DailyShotGame cfg = r.Game(name);
            tables.Add(new DailyShotTableDto
            {
                game = name, kind = KindName(all[i].Kind), attempts = row.attempts, solved = row.solved, maxAttempts = cfg.attempts,
                difficulty = all[i].Difficulty, chalk = (int)Math.Round(cfg.chalk * dto.mult * r.DifficultyMult(all[i].Difficulty)),
            });
        }
        dto.tables = tables.ToArray();
        DailyShotTableDto mine = dto.tables[Array.IndexOf(Games.All, game)];
        dto.attempts = mine.attempts; dto.solved = mine.solved; dto.chalk = mine.chalk;
        return dto;
    }

    public Task<DailyShotDto> Try(string playerId, Shot shot, CancellationToken ct) => Try(playerId, GameMode.EightBall, shot, ct);

    /// <summary>One try: counted first (a dropped connection cannot buy one more), then played; a solve pays once a day per table.</summary>
    public async Task<DailyShotDto> Try(string playerId, GameMode game, Shot shot, CancellationToken ct)
    {
        int day = Today;
        DailyPuzzle puzzle = await PuzzleAsync(day, game);
        if (!puzzle.ValidShot(shot)) return Result(await State(playerId, game, ct), "missed");
        string name = Games.Name(game);
        int max = _rules.DailyShot.Game(name).attempts;
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await using (var ins = new NpgsqlCommand("INSERT INTO daily_shots (player_id, day, game) VALUES ($1, $2, $3) ON CONFLICT DO NOTHING", c, tx))
        {
            ins.Parameters.AddWithValue(playerId); ins.Parameters.AddWithValue(day); ins.Parameters.AddWithValue(name);
            await ins.ExecuteNonQueryAsync(ct);
        }
        int attempts; bool solved;
        await using (var sel = new NpgsqlCommand("SELECT attempts, solved FROM daily_shots WHERE player_id = $1 AND day = $2 AND game = $3 FOR UPDATE", c, tx))
        {
            sel.Parameters.AddWithValue(playerId); sel.Parameters.AddWithValue(day); sel.Parameters.AddWithValue(name);
            await using var r = await sel.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            attempts = r.GetInt32(0); solved = r.GetBoolean(1);
        }
        if (solved) { await tx.RollbackAsync(ct); return Result(await State(playerId, game, ct), "done"); }
        if (attempts >= max) { await tx.RollbackAsync(ct); return Result(await State(playerId, game, ct), "no_tries"); }

        bool works = puzzle.Solves(shot);
        await using (var up = new NpgsqlCommand("UPDATE daily_shots SET attempts = attempts + 1, solved = $4 WHERE player_id = $1 AND day = $2 AND game = $3", c, tx))
        {
            up.Parameters.AddWithValue(playerId); up.Parameters.AddWithValue(day); up.Parameters.AddWithValue(name); up.Parameters.AddWithValue(works);
            await up.ExecuteNonQueryAsync(ct);
        }
        int paid = 0, sweep = 0;
        if (works)
        {
            DailyShotDto now = await State(c, tx, playerId, game, ct);   // solved now: its chalk is today's, with the days before
            paid = now.chalk;
            // 8-ball keeps the key it always had, so a day solved before the update cannot pay twice
            string key = game == GameMode.EightBall ? "dshot:" + playerId + ":" + day : "dshot:" + playerId + ":" + day + ":" + name;
            await Wallet.Post(c, tx, playerId, "chalk", paid, "daily_shot", key, false, ct);
            if (now.solvedToday >= Games.All.Length && now.sweepChalk > 0)
            {
                sweep = now.sweepChalk;
                await Wallet.Post(c, tx, playerId, "chalk", sweep, "daily_shot_sweep", "dshot_sweep:" + playerId + ":" + day, false, ct);
            }
        }
        await tx.CommitAsync(ct);
        DailyShotDto dto = await State(playerId, game, ct);
        dto.reward = paid + sweep;
        dto.sweepReward = sweep;
        return Result(dto, works ? "solved" : "missed");
    }

    private static DailyShotDto Result(DailyShotDto d, string result) { d.result = result; return d; }

    private int FirstDay()
    {
        DateTime first = DateTime.Parse(_rules.DailyShot.firstDay, System.Globalization.CultureInfo.InvariantCulture);
        return (int)(new DateTimeOffset(first, TimeSpan.Zero).ToUnixTimeSeconds() / 86400);
    }
}
