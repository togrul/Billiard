using System.Globalization;
using Kiy.Core;
using Kiy.Server.Data;
using Npgsql;

namespace Kiy.Server;

/// <summary>
/// The weekly trick-shot contest in the admin panel ("Rəqabət → Həftənin zərbəsi"):
///   GET  /admin/weeklyshot?week=               the week's puzzle, numbers, top solvers; the weeks before it
///   POST /admin/weeklyshot/preview             { game, seed?, day?, random? }  a puzzle without keeping it
///   PUT  /admin/weeklyshot                     { week, game, seed?, day?, random? }  the puzzle of this or a later week
/// A puzzle is the daily-shot generator's (game + seed): "day" (yyyy-MM-dd) takes that day's daily puzzle of the game,
/// "random" makes a new hard one, "seed" names one exactly. This week's puzzle can change only while nobody has tried it.
/// </summary>
public static partial class AdminApi
{
    private sealed record WeeklyPick(string week, string game, int? seed, string day, bool? random);

    private static object PuzzleInfo(DailyPuzzle p, int seed) => new
    {
        game = Games.Name(p.Game), seed, kind = DailyShots.KindName(p.Kind), target = p.Target, pocket = p.Pocket, via = p.Via,
        difficulty = p.Difficulty, solutions = p.Solutions, grid = DailyPuzzle.Grid,
        halfWidth = p.Table.HalfWidth.ToFloat(), halfLength = p.Table.HalfLength.ToFloat(), radius = p.Physics.BallRadius.ToFloat(),
        balls = p.Balls.Select((b, i) => new { i, x = Math.Round(b.Pos.X.ToFloat(), 4), y = Math.Round(b.Pos.Y.ToFloat(), 4), on = b.OnTable }).Where(b => b.on).ToList(),
    };

    /// <summary>The seed a pick asks for, or an error.</summary>
    private static (int seed, string error) SeedOf(WeeklyPick pick)
    {
        if (pick.random == true) return (WeeklyShots.RandomSeed(), null);
        if (!string.IsNullOrEmpty(pick.day))
        {
            if (!DateTime.TryParseExact(pick.day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d)) return (0, "bad_day");
            return ((int)(d - DateTime.UnixEpoch).TotalDays, null);
        }
        if (pick.seed is int s && s > 0) return (s, null);
        return (0, "seed_day_or_random");
    }

    private static async Task<(DailyPuzzle puzzle, int seed, IResult error)> MakePick(WeeklyShots shots, WeeklyPick pick)
    {
        if (pick == null || !WeeklyShots.KnownGame(pick.game ?? "")) return (null, 0, Results.BadRequest(new { error = "unknown_game" }));
        var (seed, error) = SeedOf(pick);
        if (error != null) return (null, 0, Results.BadRequest(new { error }));
        try { return (await shots.Puzzle(Games.Parse(pick.game), seed), seed, null); }
        catch (InvalidOperationException) { return (null, 0, Results.BadRequest(new { error = "no_puzzle" })); }
    }

    private static void MapWeeklyShot(RouteGroupBuilder g)
    {
        g.MapGet("/weeklyshot", async (Db db, WeeklyShots shots, Progression rules, string week) =>
        {
            string current = shots.CurrentWeek;
            week = string.IsNullOrEmpty(week) ? current : week;
            if (!DateTime.TryParseExact(week, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime monday) || monday.DayOfWeek != DayOfWeek.Monday)
                return Results.BadRequest(new { error = "bad_week" });
            await using var c = await db.Open();
            var (game, seed, source) = await shots.Choice(c, week, default);
            DailyPuzzle p = await shots.Puzzle(game, seed);
            long players = 0, solvers = 0, attempts = 0;
            await using (var cmd = new NpgsqlCommand("SELECT count(*), count(*) FILTER (WHERE solved_at IS NOT NULL), coalesce(sum(attempts), 0) FROM weekly_shot_tries WHERE week = $1", c))
            {
                cmd.Parameters.AddWithValue(week);
                await using var r = await cmd.ExecuteReaderAsync();
                await r.ReadAsync();
                players = r.GetInt64(0); solvers = r.GetInt64(1); attempts = r.GetInt64(2);
            }
            var top = new List<object>();
            await using (var cmd = new NpgsqlCommand("""
                SELECT w.player_id, pl.name, w.solve_attempts, w.solved_at FROM weekly_shot_tries w JOIN players pl ON pl.id = w.player_id
                WHERE w.week = $1 AND w.solved_at IS NOT NULL ORDER BY w.solve_attempts, w.solved_at, w.player_id LIMIT 50
                """, c))
            {
                cmd.Parameters.AddWithValue(week);
                await using var r = await cmd.ExecuteReaderAsync();
                int rank = 0;
                while (await r.ReadAsync())
                {
                    PlacePrize prize = Progression.PrizeFor(rules.WeeklyShot.prizes, ++rank);
                    top.Add(new
                    {
                        rank, playerId = r.GetString(0), name = r.GetString(1), attempts = r.GetInt32(2), solvedAt = r.GetDateTime(3),
                        trophy = prize?.trophy == true, item = prize?.item,
                    });
                }
            }
            // tries before the first solve: how hard the puzzle really was
            var spread = new List<object>();
            await using (var cmd = new NpgsqlCommand("SELECT least(solve_attempts, 10), count(*) FROM weekly_shot_tries WHERE week = $1 AND solved_at IS NOT NULL GROUP BY 1 ORDER BY 1", c))
            {
                cmd.Parameters.AddWithValue(week);
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync()) spread.Add(new { attempts = r.GetInt32(0), players = r.GetInt64(1) });
            }
            object paid = null;
            await using (var cmd = new NpgsqlCommand("SELECT solvers, paid_at FROM weekly_shot_paid WHERE week = $1", c))
            {
                cmd.Parameters.AddWithValue(week);
                await using var r = await cmd.ExecuteReaderAsync();
                if (await r.ReadAsync()) paid = new { solvers = r.GetInt32(0), at = r.GetDateTime(1) };
            }
            var weeks = new List<object>();
            await using (var cmd = new NpgsqlCommand("""
                SELECT s.week, s.game, s.source, count(w.player_id), count(w.solved_at), coalesce(sum(w.attempts), 0), p.week IS NOT NULL
                FROM weekly_shots s LEFT JOIN weekly_shot_tries w ON w.week = s.week LEFT JOIN weekly_shot_paid p ON p.week = s.week
                GROUP BY s.week, s.game, s.source, p.week ORDER BY s.week DESC LIMIT 12
                """, c))
            {
                await using var r = await cmd.ExecuteReaderAsync();
                while (await r.ReadAsync())
                    weeks.Add(new { week = r.GetString(0), game = r.GetString(1), source = r.GetString(2), players = r.GetInt64(3), solvers = r.GetInt64(4), attempts = r.GetInt64(5), paid = r.GetBoolean(6) });
            }
            return Results.Ok(new
            {
                week, current, next = DateTime.ParseExact(current, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                source, puzzle = PuzzleInfo(p, seed), players, solvers, attempts,
                solveRate = players > 0 ? Math.Round((double)solvers / players, 4) : 0, top, spread, paid, weeks,
                rules = new { rules.WeeklyShot.solverChalk, rules.WeeklyShot.prizes, rules.WeeklyShot.games },
            });
        });

        g.MapPost("/weeklyshot/preview", async (WeeklyShots shots, WeeklyPick body) =>
        {
            var (p, seed, error) = await MakePick(shots, body);
            return error ?? Results.Ok(PuzzleInfo(p, seed));
        });

        g.MapPut("/weeklyshot", async (Db db, WeeklyShots shots, WeeklyPick body) =>
        {
            string current = shots.CurrentWeek;
            string week = string.IsNullOrEmpty(body?.week) ? current : body.week;
            if (!DateTime.TryParseExact(week, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime monday) || monday.DayOfWeek != DayOfWeek.Monday)
                return Results.BadRequest(new { error = "bad_week" });
            if (string.CompareOrdinal(week, current) < 0) return Results.BadRequest(new { error = "week_over" });
            var (p, seed, error) = await MakePick(shots, body);
            if (error != null) return error;
            await using var c = await db.Open();
            await using var tx = await c.BeginTransactionAsync();
            // a puzzle someone has already tried stays: changing it would change the race under their feet
            await using (var cmd = new NpgsqlCommand("SELECT 1 FROM weekly_shot_tries WHERE week = $1 LIMIT 1", c, tx))
            {
                cmd.Parameters.AddWithValue(week);
                if (await cmd.ExecuteScalarAsync() != null) return Results.Conflict(new { error = "has_attempts" });
            }
            string source = body.random == true ? "admin_new" : !string.IsNullOrEmpty(body.day) ? "admin_daily" : "admin";
            await using (var cmd = new NpgsqlCommand("""
                INSERT INTO weekly_shots (week, game, seed, source) VALUES ($1, $2, $3, $4)
                ON CONFLICT (week) DO UPDATE SET game = excluded.game, seed = excluded.seed, source = excluded.source, created_at = now()
                """, c, tx))
            {
                cmd.Parameters.AddWithValue(week); cmd.Parameters.AddWithValue(Games.Name(p.Game)); cmd.Parameters.AddWithValue(seed); cmd.Parameters.AddWithValue(source);
                await cmd.ExecuteNonQueryAsync();
            }
            await tx.CommitAsync();
            return Results.Ok(new { week, source, puzzle = PuzzleInfo(p, seed) });
        });
    }
}
