using System.Text.Json;
using Kiy.Core;
using Kiy.Server;
using Kiy.Server.Data;
using Xunit;

public class DailyShotServerTests
{
    private static DailyShotDto Read(Msg m) => JsonSerializer.Deserialize<DailyShotDto>(m.data, Progress.Json);

    private static async Task<DailyShotDto> Try(TestClient c, Shot s)
    {
        await c.Send(new Msg { t = "dshot_try", angle = s.Angle, power = s.Power, spinX = s.SpinX, spinY = s.SpinY });
        return Read(await c.Expect("dshot"));
    }

    [Fact]
    public async Task The_server_plays_each_try_and_pays_a_solve_once()
    {
        using var host = new TestHost();
        var (c, p0) = await host.Ready("dev-shot");
        await using var _c = c;
        await c.Send(new Msg { t = "dshot" });
        DailyShotDto s = Read(await c.Expect("dshot"));
        Assert.Equal(0, s.attempts);
        Assert.False(s.solved);
        Assert.Equal(16, s.px.Length);
        DailyShot puzzle = host.Get<DailyShots>().Puzzle(s.day);
        Assert.Equal(puzzle.Target, s.target);
        Assert.Equal(150, s.chalk);

        DailyShotDto miss = await Try(c, new Shot(puzzle.Solution.Angle + FxTrig.FullTurn / 4, 500, 0, 0));
        Assert.Equal("missed", miss.result);
        Assert.Equal(1, miss.attempts);

        DailyShotDto win = await Try(c, puzzle.Solution);
        Assert.Equal("solved", win.result);
        Assert.Equal(150, win.reward);
        Assert.True(win.solved);
        Assert.Equal(1, win.streak);
        Assert.Equal(p0.chalk + 150, (await c.Expect("profile")).chalk);

        Assert.Equal("done", (await Try(c, puzzle.Solution)).result);   // paid once
    }

    [Fact]
    public async Task Three_misses_end_the_day_and_a_streak_raises_the_chalk()
    {
        using var host = new TestHost();
        var (c, _) = await host.Ready("dev-miss");
        await using var _c = c;
        int today = host.Get<DailyShots>().Today;
        DailyShot puzzle = host.Get<DailyShots>().Puzzle(today);
        var off = new Shot(puzzle.Solution.Angle + FxTrig.FullTurn / 4, 500, 0, 0);
        for (int i = 0; i < 3; i++) Assert.Equal("missed", (await Try(c, off)).result);
        Assert.Equal("no_tries", (await Try(c, puzzle.Solution)).result);

        // solved the two days before: today pays ×1.2
        await using (var conn = await host.Get<Db>().Open())
        await using (var cmd = new Npgsql.NpgsqlCommand("INSERT INTO daily_shots (player_id, day, attempts, solved) VALUES ('dev-shot2', $1, 1, true), ('dev-shot2', $2, 1, true)", conn))
        {
            var (c2, _) = await host.Ready("dev-shot2");
            await using var _c2 = c2;
            cmd.Parameters.AddWithValue(today - 1); cmd.Parameters.AddWithValue(today - 2);
            await cmd.ExecuteNonQueryAsync();
            await c2.Send(new Msg { t = "dshot" });
            DailyShotDto s = Read(await c2.Expect("dshot"));
            Assert.Equal(2, s.streak);
            Assert.Equal(1.2, s.mult, 3);
            Assert.Equal(180, s.chalk);
        }
    }
}
