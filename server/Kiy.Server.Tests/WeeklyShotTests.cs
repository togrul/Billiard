using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Kiy.Server.Data;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

/// <summary>"Həftənin zərbəsi": the server plays every try, solvers rank by tries then time, a week pays exactly once.</summary>
public class WeeklyShotTests
{
    private static WeeklyShotDto Read(Msg m) => JsonSerializer.Deserialize<WeeklyShotDto>(m.data, Progress.Json);

    private static async Task<WeeklyShotDto> Try(TestClient c, Shot s)
    {
        await c.Send(new Msg { t = "wshot_try", angle = s.Angle, power = s.Power, spinX = s.SpinX, spinY = s.SpinY, ball = s.Ball });
        return Read(await c.Expect("wshot"));
    }

    /// <summary>This week's puzzle (made before the first message: a hard one takes a few seconds).</summary>
    private static async Task<DailyPuzzle> ThisWeek(TestHost host)
    {
        var shots = host.Get<WeeklyShots>();
        await using var c = await host.Get<Db>().Open();
        var (game, seed, _) = await shots.Choice(c, shots.CurrentWeek, default);
        return await shots.Puzzle(game, seed);
    }

    private static async Task Exec(TestHost host, string sql, params object[] args)
    {
        await using var c = await host.Get<Db>().Open();
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (object a in args) cmd.Parameters.AddWithValue(a);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<long> Scalar(TestHost host, string sql, params object[] args)
    {
        await using var c = await host.Get<Db>().Open();
        await using var cmd = new NpgsqlCommand(sql, c);
        foreach (object a in args) cmd.Parameters.AddWithValue(a);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync() ?? 0L);
    }

    [Fact]
    public void The_week_runs_Monday_to_Sunday_in_Baku_and_its_puzzle_is_hard()
    {
        using var host = new TestHost();
        var shots = host.Get<WeeklyShots>();
        // 28.11.2026 12:00 UTC is Saturday 16:00 in Baku
        var (week, left) = shots.Window(host.Time.GetUtcNow());
        Assert.Equal("2026-11-23", week);
        Assert.Equal((int)TimeSpan.FromHours(32).TotalSeconds, left);   // to Monday 00:00 Baku
        // Sunday 19:59:59 UTC = 23:59:59 Baku: still this week; one second later the next
        Assert.Equal("2026-11-23", shots.Window(new DateTimeOffset(2026, 11, 29, 19, 59, 59, TimeSpan.Zero)).week);
        Assert.Equal("2026-11-30", shots.Window(new DateTimeOffset(2026, 11, 29, 20, 0, 0, TimeSpan.Zero)).week);
        // the seed is a weekend day (the generator's hard band), far from every real day, and the game rotates weekly
        int seed = WeeklyShots.DefaultSeed(week);
        Assert.Equal(3, DailyPuzzle.BandFor(seed));
        Assert.True(seed > WeeklyShots.SeedBase);
        Assert.NotEqual(shots.DefaultGame("2026-11-23"), shots.DefaultGame("2026-11-30"));
    }

    [Fact]
    public async Task Every_try_is_played_by_the_server_tries_are_unlimited_and_a_solve_counts_once()
    {
        using var host = new TestHost();
        DailyPuzzle puzzle = await ThisWeek(host);
        var (c, _) = await host.Ready("ws-try");
        await using var _c = c;
        await c.Send(new Msg { t = "wshot" });
        WeeklyShotDto s = Read(await c.Expect("wshot"));
        Assert.Equal("2026-11-23", s.week);
        Assert.Equal(Games.Name(puzzle.Game), s.game);
        Assert.Equal(puzzle.Target, s.target);
        Assert.Equal(0, s.attempts);
        Assert.Equal(0, s.players);

        // a shot out of range is not played and not counted
        WeeklyShotDto bad = await Try(c, new Shot(puzzle.Solution.Angle, 1_000_000, 0, 0));
        Assert.Equal("missed", bad.result);
        Assert.Equal(0, bad.attempts);

        // more misses than any daily puzzle allows: still open
        var off = new Shot(puzzle.Solution.Angle + FxTrig.FullTurn / 4, 500, 0, 0);
        for (int i = 1; i <= 5; i++)
        {
            WeeklyShotDto miss = await Try(c, off);
            Assert.Equal("missed", miss.result);
            Assert.Equal(i, miss.attempts);
            Assert.False(miss.solved);
        }

        // the phone cannot claim a solve: only a shot that works on the server counts
        WeeklyShotDto win = await Try(c, puzzle.Solution);
        Assert.Equal("solved", win.result);
        Assert.True(win.solved);
        Assert.Equal(6, win.solveAttempts);
        Assert.Equal(1, win.rank);
        Assert.Equal(1, win.players);
        Assert.Equal(1, win.solvers);
        Assert.Equal(1.0, win.solveRate);

        WeeklyShotDto again = await Try(c, puzzle.Solution);
        Assert.Equal("done", again.result);
        Assert.Equal(6, again.attempts);
        Assert.Equal(6, again.solveAttempts);

        // a second player tries and misses: half have solved it
        var (d, _) = await host.Ready("ws-try2");
        await using var _d = d;
        WeeklyShotDto other = await Try(d, off);
        Assert.Equal(2, other.players);
        Assert.Equal(0.5, other.solveRate);
        Assert.Equal(0, other.rank);
    }

    [Fact]
    public async Task Solvers_rank_by_fewest_tries_then_earliest_solve_in_every_scope()
    {
        using var host = new TestHost();
        await ThisWeek(host);
        string week = host.Get<WeeklyShots>().CurrentWeek;
        var players = new List<TestClient>();
        foreach (string id in new[] { "ws-a", "ws-b", "ws-c", "ws-d", "ws-e" }) players.Add((await host.Ready(id, "P" + id[3..].ToUpperInvariant())).c);
        // A and B both took two tries: B solved first. C one try, later than both. D and E tied on tries and time: the id decides.
        var t0 = new DateTime(2026, 11, 25, 10, 0, 0, DateTimeKind.Utc);
        await Exec(host, """
            INSERT INTO weekly_shot_tries (week, player_id, attempts, solve_attempts, solved_at) VALUES
              ($1, 'ws-a', 2, 2, $2), ($1, 'ws-b', 5, 2, $3), ($1, 'ws-c', 1, 1, $4), ($1, 'ws-d', 3, 3, $2), ($1, 'ws-e', 3, 3, $2)
            """, week, t0, t0.AddHours(-1), t0.AddHours(5));

        TestClient a = players[0];
        await a.Send(new Msg { t = "wshot_lb" });
        Msg m = await a.Expect("wshot_lb");
        var board = JsonSerializer.Deserialize<WeeklyBoardDto>(m.data, Progress.Json);
        Assert.Equal("global", board.scope);
        Assert.Equal(new[] { "PC", "PB", "PA", "PD", "PE" }, board.top.Select(r => r.name).ToArray());
        Assert.Equal(new[] { 1, 2, 2, 3, 3 }, board.top.Select(r => r.attempts).ToArray());
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, board.top.Select(r => r.rank).ToArray());
        Assert.Equal(3, board.myRank);
        Assert.True(board.top[2].me);
        Assert.Equal(5, board.solvers);

        // the country scope: only A and D are in AZ; their places are among themselves
        await a.Send(new Msg { t = "set_place", country = "AZ", city = "Bakı" }); await a.Expect("profile");
        await players[3].Send(new Msg { t = "set_place", country = "AZ", city = "Gəncə" }); await players[3].Expect("profile");
        await players[2].Send(new Msg { t = "set_place", country = "TR", city = "İstanbul" }); await players[2].Expect("profile");
        await a.Send(new Msg { t = "wshot_lb", code = "country" });
        board = JsonSerializer.Deserialize<WeeklyBoardDto>((await a.Expect("wshot_lb")).data, Progress.Json);
        Assert.Equal(new[] { "PA", "PD" }, board.top.Select(r => r.name).ToArray());
        Assert.Equal(1, board.myRank);
        Assert.Equal("AZ", board.label);

        // friends: only me until someone is a friend
        await a.Send(new Msg { t = "wshot_lb", code = "friends" });
        board = JsonSerializer.Deserialize<WeeklyBoardDto>((await a.Expect("wshot_lb")).data, Progress.Json);
        Assert.Equal(new[] { "PA" }, board.top.Select(r => r.name).ToArray());

        // a scope that needs a place the player has not set
        await players[1].Send(new Msg { t = "wshot_lb", code = "country" });
        Assert.Equal("no_place", (await players[1].Expect("error")).error);
        foreach (TestClient p in players) await p.DisposeAsync();
    }

    [Fact]
    public async Task A_finished_week_pays_every_solver_and_the_top_places_exactly_once()
    {
        using var host = new TestHost();
        var rules = host.Get<Progression>();
        rules.WeeklyShot.solverChalk = 300;
        rules.WeeklyShot.prizes = new()
        {
            new PlacePrize { place = 1, trophy = true, item = "frame_tacli", gold = 5 },
            new PlacePrize { place = 2, trophy = true },
            new PlacePrize { place = 3 },
        };
        var shots = host.Get<WeeklyShots>();
        string week = shots.CurrentWeek;
        foreach (string id in new[] { "wp-a", "wp-b", "wp-c", "wp-d" }) await (await host.Ready(id)).c.DisposeAsync();
        var t0 = new DateTime(2026, 11, 24, 10, 0, 0, DateTimeKind.Utc);
        await Exec(host, """
            INSERT INTO weekly_shot_tries (week, player_id, attempts, solve_attempts, solved_at) VALUES
              ($1, 'wp-a', 1, 1, $2), ($1, 'wp-b', 4, 4, $2), ($1, 'wp-c', 4, 4, $3)
            """, week, t0, t0.AddMinutes(1));
        await Exec(host, "INSERT INTO weekly_shot_tries (week, player_id, attempts) VALUES ($1, 'wp-d', 7)", week);
        long chalkBefore = await Scalar(host, "SELECT coalesce(sum(balance), 0) FROM wallets WHERE currency = 'chalk' AND player_id = 'wp-c'");

        Assert.Null(await shots.PayWeek(week));   // still running: nothing paid
        Assert.Equal(0, await Scalar(host, "SELECT count(*) FROM weekly_shot_paid"));

        // Monday 00:00 Baku: the week is over. Two servers' closers and a retry, all at once
        host.Time.Advance(TimeSpan.FromHours(32));
        Assert.NotEqual(week, shots.CurrentWeek);
        var closer = host.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<WeeklyShotCloser>().Single();
        int?[] results = await Task.WhenAll(shots.PayWeek(week), shots.PayWeek(week), closer.Run().ContinueWith(_ => (int?)-1));
        Assert.True(results.Count(r => r == 3) <= 1);
        await closer.Run();
        Assert.Equal(-1, await shots.PayWeek(week));

        Assert.Equal(1, await Scalar(host, "SELECT count(*) FROM weekly_shot_paid WHERE week = $1 AND solvers = 3", week));
        // every solver's chalk once, nothing for the player who did not solve it
        Assert.Equal(3, await Scalar(host, "SELECT count(*) FROM ledger WHERE idem_key LIKE 'wshot:' || $1 || ':%:chalk'", week));
        Assert.Equal(0, await Scalar(host, "SELECT count(*) FROM ledger WHERE idem_key LIKE '%:wp-d:%'"));
        Assert.Equal(chalkBefore + 300, await Scalar(host, "SELECT coalesce(sum(balance), 0) FROM wallets WHERE currency = 'chalk' AND player_id = 'wp-c'"));
        // the top two: a trophy each; first also the frame and gold
        Assert.Equal(new long[] { 1, 1, 0 }, new[]
        {
            await Scalar(host, "SELECT count(*) FROM trophies WHERE player_id = 'wp-a' AND kind = 'weekly_shot' AND place = 1"),
            await Scalar(host, "SELECT count(*) FROM trophies WHERE player_id = 'wp-b' AND kind = 'weekly_shot' AND place = 2"),
            await Scalar(host, "SELECT count(*) FROM trophies WHERE player_id = 'wp-c'"),
        });
        Assert.Equal(1, await Scalar(host, "SELECT count(*) FROM inventory WHERE player_id = 'wp-a' AND item_id = 'frame_tacli'"));
        Assert.Equal(1, await Scalar(host, "SELECT count(*) FROM ledger WHERE idem_key = 'wshot:' || $1 || ':wp-a:gold'", week));
    }

    [Fact]
    public async Task The_admin_picks_the_weeks_puzzle_until_someone_has_tried_it_and_sees_the_solve_rate()
    {
        using var host = new TestHost();
        var shots = host.Get<WeeklyShots>();
        HttpClient admin = host.Admin();

        // preview a daily puzzle of another table, then make it this week's
        var preview = await admin.PostAsJsonAsync("/admin/weeklyshot/preview", new { game = "snooker", day = "2026-11-28" });
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        using (JsonDocument p = JsonDocument.Parse(await preview.Content.ReadAsStringAsync()))
        {
            Assert.Equal("snooker", p.RootElement.GetProperty("game").GetString());
            Assert.True(p.RootElement.GetProperty("balls").GetArrayLength() > 1);
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/admin/weeklyshot/preview", new { game = "golf", random = true })).StatusCode);
        var put = await admin.PutAsJsonAsync("/admin/weeklyshot", new { game = "snooker", day = "2026-11-28" });
        Assert.Equal(HttpStatusCode.OK, put.StatusCode);

        var (c, _) = await host.Ready("wa-p");
        await using var _c = c;
        await c.Send(new Msg { t = "wshot" });
        WeeklyShotDto s = Read(await c.Expect("wshot"));
        Assert.Equal("snooker", s.game);

        // a new hard one for next week is fine; this week is locked once someone tried
        DailyPuzzle now = await ThisWeek(host);
        await Try(c, new Shot(now.Solution.Angle + FxTrig.FullTurn / 4, 500, 0, 0));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync("/admin/weeklyshot", new { game = "9ball", random = true })).StatusCode);
        string next = DateTime.ParseExact(shots.CurrentWeek, "yyyy-MM-dd", null).AddDays(7).ToString("yyyy-MM-dd");
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/admin/weeklyshot", new { week = next, game = "9ball", random = true })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/admin/weeklyshot", new { week = "2026-11-16", game = "9ball", random = true })).StatusCode);

        using JsonDocument doc = JsonDocument.Parse(await admin.GetStringAsync("/admin/weeklyshot"));
        JsonElement r = doc.RootElement;
        Assert.Equal(shots.CurrentWeek, r.GetProperty("week").GetString());
        Assert.Equal("admin_daily", r.GetProperty("source").GetString());
        Assert.Equal(1, r.GetProperty("players").GetInt64());
        Assert.Equal(0, r.GetProperty("solvers").GetInt64());
        Assert.Equal(0, r.GetProperty("solveRate").GetDouble());
        Assert.Equal(2, r.GetProperty("weeks").GetArrayLength());
    }

    [Fact]
    public async Task Closing_a_week_sends_the_prize_winners_a_push_once()
    {
        using var host = new TestHost();
        var rules = host.Get<Progression>();
        rules.WeeklyShot.prizes = new() { new PlacePrize { place = 1, trophy = true }, new PlacePrize { place = 2, chalk = 50 }, new PlacePrize { place = 3 } };
        var shots = host.Get<WeeklyShots>();
        string week = shots.CurrentWeek;
        foreach (string id in new[] { "wpp-a", "wpp-b", "wpp-c" }) await (await host.Ready(id)).c.DisposeAsync();
        var t0 = new DateTime(2026, 11, 24, 10, 0, 0, DateTimeKind.Utc);
        await Exec(host, """
            INSERT INTO weekly_shot_tries (week, player_id, attempts, solve_attempts, solved_at) VALUES
              ($1, 'wpp-a', 1, 1, $2), ($1, 'wpp-b', 2, 2, $2), ($1, 'wpp-c', 5, 5, $2)
            """, week, t0);
        var sent = new System.Collections.Concurrent.ConcurrentQueue<(string[] who, string title, string body)>();
        host.Get<Push>().Sending = (who, title, body) => sent.Enqueue((who.ToArray(), title, body));

        var closer = host.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<WeeklyShotCloser>().Single();
        await closer.Run();
        Assert.Empty(sent);   // the week is still running
        host.Time.Advance(TimeSpan.FromHours(32));
        await closer.Run();
        await closer.Run();   // a second pass: nothing again

        var got = sent.OrderBy(x => x.body).ToArray();
        Assert.Equal(2, got.Length);   // place 3 has an empty prize: no push
        Assert.Equal(new[] { "wpp-a" }, got[0].who);
        Assert.Equal(new[] { "wpp-b" }, got[1].who);
        Assert.All(got, x => Assert.Equal("Həftənin zərbəsi", x.title));
        Assert.Contains("1. yeri", got[0].body);
        Assert.Contains("2. yeri", got[1].body);
    }
}
