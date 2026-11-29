using System.Collections.Concurrent;
using System.Text.Json;
using Kiy.Core;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

/// <summary>"Günün zərbəsi" as the phone shows it (data of a "dshot" message).</summary>
public sealed class DailyShotDto
{
    public int day, number, target, pocket, attempts, maxAttempts, streak, chalk, secondsLeft;
    public double mult;
    public bool solved;
    public string result;          // after a try: "solved", "missed", "no_tries", "done" (already solved); otherwise empty
    public int reward;             // chalk the try just paid
    public long[] px, py;          // the layout: raw fixed-point positions of the 16 balls
    public bool[] on;              // which of them are on the table
}

/// <summary>
/// The daily puzzle (Kiy.Core.DailyShot): the same layout for everyone each day, three tries; the server plays every try
/// itself, so only a shot that really works pays. Solving on days in a row raises the chalk (progression.json dailyShot).
/// Messages: dshot (the state), dshot_try(angle, power, spinX, spinY).
/// </summary>
public sealed class DailyShots
{
    public static readonly HashSet<string> Messages = new() { "dshot", "dshot_try" };

    private readonly Db _db;
    private readonly Progression _rules;
    private readonly TimeProvider _time;
    // one puzzle a day, made once: a few hundred play-outs of the physics
    private readonly ConcurrentDictionary<int, Lazy<DailyShot>> _puzzles = new();

    public DailyShots(Db db, Progression rules, TimeProvider time) { _db = db; _rules = rules; _time = time; }

    /// <summary>Today, as days since 1970-01-01 in the game's own time zone (the day changes at the same hour as quests).</summary>
    public int Today => (int)Math.Floor((_time.GetUtcNow() + TimeSpan.FromHours(_rules.UtcOffsetHours)).ToUnixTimeSeconds() / 86400.0);

    public DailyShot Puzzle(int day) => _puzzles.GetOrAdd(day, d => new Lazy<DailyShot>(() => DailyShot.For(d))).Value;

    public async Task Handle(Session s, Msg m, CancellationToken ct, Shop shop)
    {
        switch (m.t)
        {
            case "dshot":
                s.Send(Message(await State(s.Player.Id, ct)));
                break;
            case "dshot_try":
                DailyShotDto dto = await Try(s.Player.Id, new Shot(m.angle, m.power, m.spinX, m.spinY), ct);
                s.Send(Message(dto));
                if (dto.reward > 0) await shop.SendProfile(s, ct);
                break;
        }
    }

    private static Msg Message(DailyShotDto d) => new() { t = "dshot", data = JsonSerializer.Serialize(d, Progress.Json) };

    public async Task<DailyShotDto> State(string playerId, CancellationToken ct)
    {
        await using var c = await _db.Open(ct);
        return await State(c, null, playerId, ct);
    }

    private async Task<DailyShotDto> State(NpgsqlConnection c, NpgsqlTransaction tx, string playerId, CancellationToken ct)
    {
        int day = Today;
        DailyShot puzzle = Puzzle(day);
        var dto = new DailyShotDto
        {
            day = day, number = day - FirstDay() + 1, target = puzzle.Target, pocket = puzzle.Pocket, maxAttempts = DailyShot.MaxAttempts,
            px = puzzle.Balls.Select(b => b.Pos.X.Raw).ToArray(), py = puzzle.Balls.Select(b => b.Pos.Y.Raw).ToArray(),
            on = puzzle.Balls.Select(b => b.OnTable).ToArray(), result = "",
        };
        var next = _time.GetUtcNow() + TimeSpan.FromHours(_rules.UtcOffsetHours);
        dto.secondsLeft = (int)(86400 - (next.ToUnixTimeSeconds() % 86400));
        await using (var cmd = new NpgsqlCommand("SELECT attempts, solved FROM daily_shots WHERE player_id = $1 AND day = $2", c, tx))
        {
            cmd.Parameters.AddWithValue(playerId); cmd.Parameters.AddWithValue(day);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            if (await r.ReadAsync(ct)) { dto.attempts = r.GetInt32(0); dto.solved = r.GetBoolean(1); }
        }
        // days in a row solved before today (today's, once solved, counts too)
        var days = new List<int>();
        await using (var cmd = new NpgsqlCommand("SELECT day FROM daily_shots WHERE player_id = $1 AND solved AND day <= $2 ORDER BY day DESC LIMIT 400", c, tx))
        {
            cmd.Parameters.AddWithValue(playerId); cmd.Parameters.AddWithValue(day);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct)) days.Add(r.GetInt32(0));
        }
        int before = 0;
        foreach (int d in days) { if (d == day) continue; if (d != day - 1 - before) break; before++; }
        dto.streak = before + (dto.solved ? 1 : 0);
        dto.mult = Math.Round(Math.Min(_rules.DailyShot.maxMult, 1 + _rules.DailyShot.streakStep * before), 2);
        dto.chalk = (int)Math.Round(_rules.DailyShot.chalk * dto.mult);
        return dto;
    }

    /// <summary>One try: counted first (a dropped connection cannot buy a fourth), then played; a solve pays once a day.</summary>
    public async Task<DailyShotDto> Try(string playerId, Shot shot, CancellationToken ct)
    {
        if (shot.Power < 1 || shot.Power > 1000 || Math.Abs(shot.SpinX) > 1000 || Math.Abs(shot.SpinY) > 1000)
            return Result(await State(playerId, ct), "missed");
        int day = Today;
        await using var c = await _db.Open(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        await using (var ins = new NpgsqlCommand("INSERT INTO daily_shots (player_id, day) VALUES ($1, $2) ON CONFLICT DO NOTHING", c, tx))
        {
            ins.Parameters.AddWithValue(playerId); ins.Parameters.AddWithValue(day);
            await ins.ExecuteNonQueryAsync(ct);
        }
        int attempts; bool solved;
        await using (var sel = new NpgsqlCommand("SELECT attempts, solved FROM daily_shots WHERE player_id = $1 AND day = $2 FOR UPDATE", c, tx))
        {
            sel.Parameters.AddWithValue(playerId); sel.Parameters.AddWithValue(day);
            await using var r = await sel.ExecuteReaderAsync(ct);
            await r.ReadAsync(ct);
            attempts = r.GetInt32(0); solved = r.GetBoolean(1);
        }
        if (solved) { await tx.RollbackAsync(ct); return Result(await State(playerId, ct), "done"); }
        if (attempts >= DailyShot.MaxAttempts) { await tx.RollbackAsync(ct); return Result(await State(playerId, ct), "no_tries"); }

        bool works = Puzzle(day).Solves(shot);
        await using (var up = new NpgsqlCommand("UPDATE daily_shots SET attempts = attempts + 1, solved = $3 WHERE player_id = $1 AND day = $2", c, tx))
        {
            up.Parameters.AddWithValue(playerId); up.Parameters.AddWithValue(day); up.Parameters.AddWithValue(works);
            await up.ExecuteNonQueryAsync(ct);
        }
        int paid = 0;
        if (works)
        {
            DailyShotDto before = await State(c, tx, playerId, ct);   // solved now: its chalk is today's, with the days before
            paid = before.chalk;
            await Wallet.Post(c, tx, playerId, "chalk", paid, "daily_shot", "dshot:" + playerId + ":" + day, false, ct);
        }
        await tx.CommitAsync(ct);
        DailyShotDto dto = await State(playerId, ct);
        dto.reward = paid;
        return Result(dto, works ? "solved" : "missed");
    }

    private static DailyShotDto Result(DailyShotDto d, string result) { d.result = result; return d; }

    private int FirstDay()
    {
        DateTime first = DateTime.Parse(_rules.DailyShot.firstDay, System.Globalization.CultureInfo.InvariantCulture);
        return (int)(new DateTimeOffset(first, TimeSpan.Zero).ToUnixTimeSeconds() / 86400);
    }
}
