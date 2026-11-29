using System.Diagnostics;
using Kiy.Core;
using Xunit;
using Xunit.Abstractions;

public class DailyShotTests
{
    private readonly ITestOutputHelper _out;
    public DailyShotTests(ITestOutputHelper output) { _out = output; }

    [Fact]
    public void Every_day_has_a_puzzle_the_physics_can_solve_and_it_is_the_same_everywhere()
    {
        var clock = Stopwatch.StartNew();
        for (int day = 20400; day < 20430; day++)
        {
            DailyShot a = DailyShot.For(day), b = DailyShot.For(day);
            Assert.Equal(a.Target, b.Target);
            Assert.Equal(a.Pocket, b.Pocket);
            for (int i = 0; i < 16; i++) { Assert.Equal(a.Balls[i].OnTable, b.Balls[i].OnTable); Assert.Equal(a.Balls[i].Pos.X.Raw, b.Balls[i].Pos.X.Raw); }
            Assert.True(a.Solutions >= 5);
            Assert.True(a.Solves(a.Solution));
            Assert.NotEqual(8, a.Target);
            Assert.True(a.Balls[0].OnTable && a.Balls[a.Target].OnTable);
        }
        _out.WriteLine("30 puzzles in " + clock.ElapsedMilliseconds + " ms");
    }

    [Fact]
    public void A_miss_or_a_scratch_does_not_count()
    {
        DailyShot d = DailyShot.For(20420);
        Assert.False(d.Solves(new Shot(d.Solution.Angle + FxTrig.FullTurn / 4, d.Solution.Power, 0, 0)));   // a quarter turn off
        Assert.False(d.Solves(new Shot(d.Solution.Angle, 1, 0, 0)));                                      // too soft to reach
    }
}
