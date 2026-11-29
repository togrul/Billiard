using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Kiy.Server.Data;
using Xunit;

public class DailyShotServerTests
{
    private static DailyShotDto Read(Msg m) => JsonSerializer.Deserialize<DailyShotDto>(m.data, Progress.Json);

    private static async Task<DailyShotDto> Try(TestClient c, Shot s, string game = null)
    {
        await c.Send(new Msg { t = "dshot_try", game = game, angle = s.Angle, power = s.Power, spinX = s.SpinX, spinY = s.SpinY, ball = s.Ball });
        return Read(await c.Expect("dshot"));
    }

    /// <summary>Today's four puzzles made before the first message (each takes up to a few seconds).</summary>
    private static async Task<DailyShots> Warm(TestHost host)
    {
        var shots = host.Get<DailyShots>();
        await Task.WhenAll(Games.All.Select(g => shots.PuzzleAsync(shots.Today, g)));
        return shots;
    }

    /// <summary>What a solve pays: the table's chalk × the streak × the puzzle's difficulty (progression.json dailyShot).</summary>
    private static int Pay(TestHost host, GameMode game, DailyPuzzle p, double mult)
    {
        DailyShotRules r = host.Get<Progression>().DailyShot;
        return (int)Math.Round(r.Game(Games.Name(game)).chalk * mult * r.DifficultyMult(p.Difficulty));
    }

    [Fact]
    public async Task The_server_plays_each_try_and_pays_a_solve_once()
    {
        using var host = new TestHost();
        DailyShots shots = await Warm(host);
        var (c, p0) = await host.Ready("dev-shot");
        await using var _c = c;
        await c.Send(new Msg { t = "dshot" });
        DailyShotDto s = Read(await c.Expect("dshot"));
        Assert.Equal("8ball", s.game);
        Assert.Equal(0, s.attempts);
        Assert.False(s.solved);
        Assert.Equal(16, s.px.Length);
        Assert.Equal(4, s.tables.Length);
        DailyPuzzle puzzle = shots.Puzzle(s.day);
        Assert.Equal(puzzle.Target, s.target);
        int chalk = Pay(host, GameMode.EightBall, puzzle, 1);
        Assert.Equal(chalk, s.chalk);

        DailyShotDto miss = await Try(c, new Shot(puzzle.Solution.Angle + FxTrig.FullTurn / 4, 500, 0, 0));
        Assert.Equal("missed", miss.result);
        Assert.Equal(1, miss.attempts);

        DailyShotDto win = await Try(c, puzzle.Solution);
        Assert.Equal("solved", win.result);
        Assert.Equal(chalk, win.reward);
        Assert.True(win.solved);
        Assert.Equal(1, win.streak);
        Assert.Equal(p0.chalk + chalk, (await c.Expect("profile")).chalk);

        Assert.Equal("done", (await Try(c, puzzle.Solution)).result);   // paid once
    }

    [Fact]
    public async Task Three_misses_end_the_day_and_a_streak_raises_the_chalk()
    {
        using var host = new TestHost();
        DailyShots shots = await Warm(host);
        var (c, _) = await host.Ready("dev-miss");
        await using var _c = c;
        int today = shots.Today;
        DailyPuzzle puzzle = shots.Puzzle(today);
        var off = new Shot(puzzle.Solution.Angle + FxTrig.FullTurn / 4, 500, 0, 0);
        for (int i = 0; i < 3; i++) Assert.Equal("missed", (await Try(c, off)).result);
        Assert.Equal("no_tries", (await Try(c, puzzle.Solution)).result);

        // solved something the two days before (any table counts for the streak): today pays ×1.2
        await using (var conn = await host.Get<Db>().Open())
        await using (var cmd = new Npgsql.NpgsqlCommand("INSERT INTO daily_shots (player_id, day, game, attempts, solved) VALUES ('dev-shot2', $1, 'snooker', 1, true), ('dev-shot2', $2, '8ball', 1, true)", conn))
        {
            var (c2, _) = await host.Ready("dev-shot2");
            await using var _c2 = c2;
            cmd.Parameters.AddWithValue(today - 1); cmd.Parameters.AddWithValue(today - 2);
            await cmd.ExecuteNonQueryAsync();
            await c2.Send(new Msg { t = "dshot" });
            DailyShotDto s = Read(await c2.Expect("dshot"));
            Assert.Equal(2, s.streak);
            Assert.Equal(1.2, s.mult, 3);
            Assert.Equal(Pay(host, GameMode.EightBall, puzzle, 1.2), s.chalk);
        }
    }

    [Fact]
    public async Task Every_table_has_its_own_puzzle_tries_and_pay_and_all_four_pay_a_sweep()
    {
        using var host = new TestHost();
        DailyShots shots = await Warm(host);
        var (c, p0) = await host.Ready("dev-four");
        await using var _c = c;
        int today = shots.Today;
        DailyShotRules rules = host.Get<Progression>().DailyShot;
        long chalk = p0.chalk;
        int expected = 0;

        foreach (GameMode game in Games.All)
        {
            string name = Games.Name(game);
            DailyPuzzle p = shots.Puzzle(today, game);
            await c.Send(new Msg { t = "dshot", game = name });
            DailyShotDto s = Read(await c.Expect("dshot"));
            Assert.Equal(name, s.game);
            Assert.Equal(p.Balls.Length, s.px.Length);
            Assert.Equal(rules.Game(name).attempts, s.maxAttempts);
            Assert.Equal(DailyShots.KindName(p.Kind), s.kind);
            Assert.Equal(p.Difficulty, s.difficulty);

            if (game != GameMode.Pyramid)
            {
                // only pyramid lets the player strike another ball: elsewhere it is not a try at all
                int other = Array.FindIndex(p.Balls, b => b.OnTable) == 0 ? Array.FindIndex(p.Balls, 1, b => b.OnTable) : 1;
                DailyShotDto bad = await Try(c, new Shot(p.Solution.Angle, 500, 0, 0, other), name);
                Assert.Equal("missed", bad.result);
                Assert.Equal(0, bad.attempts);
            }
            DailyShotDto miss = await Try(c, new Shot(p.Solution.Angle + FxTrig.FullTurn / 2, 300, 0, 0, p.Solution.Ball), name);
            Assert.Equal("missed", miss.result);
            Assert.Equal(1, miss.attempts);

            int pay = Pay(host, game, p, 1);
            bool last = game == Games.All[^1];
            DailyShotDto win = await Try(c, p.Solution, name);
            Assert.Equal("solved", win.result);
            Assert.Equal(pay + (last ? rules.sweepChalk : 0), win.reward);
            Assert.Equal(last ? rules.sweepChalk : 0, win.sweepReward);
            Assert.Equal(1, win.streak);   // one streak for all tables
            Assert.True(win.tables.Single(t => t.game == name).solved);
            expected += win.reward;
            chalk = (await c.Expect("profile")).chalk;
        }
        Assert.Equal(p0.chalk + expected, chalk);

        await using var conn = await host.Get<Db>().Open();
        await using var cmd = new Npgsql.NpgsqlCommand("SELECT count(*) FROM ledger WHERE player_id = 'dev-four' AND reason = 'daily_shot_sweep'", conn);
        Assert.Equal(1L, (long)(await cmd.ExecuteScalarAsync())!);
    }

    [Fact]
    public async Task Pyramid_counts_its_extra_try_and_the_limit_holds()
    {
        using var host = new TestHost();
        DailyShots shots = await Warm(host);
        var (c, _) = await host.Ready("dev-pyr");
        await using var _c = c;
        DailyPuzzle p = shots.Puzzle(shots.Today, GameMode.Pyramid);
        int max = host.Get<Progression>().DailyShot.Game("pyramid").attempts;
        var off = new Shot(p.Solution.Angle + FxTrig.FullTurn / 2, 300, 0, 0);
        for (int i = 0; i < max; i++) Assert.Equal("missed", (await Try(c, off, "pyramid")).result);
        Assert.Equal("no_tries", (await Try(c, p.Solution, "pyramid")).result);
        // the other tables are untouched
        await c.Send(new Msg { t = "dshot", game = "snooker" });
        Assert.Equal(0, Read(await c.Expect("dshot")).attempts);
    }
}
