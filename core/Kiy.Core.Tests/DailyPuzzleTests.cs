using System.Collections.Generic;
using System.Diagnostics;
using Kiy.Core;
using Xunit;
using Xunit.Abstractions;

public class DailyPuzzleTests
{
    private readonly ITestOutputHelper _out;
    public DailyPuzzleTests(ITestOutputHelper output) { _out = output; }

    public static IEnumerable<object[]> NewGames()
    {
        yield return new object[] { GameMode.NineBall };
        yield return new object[] { GameMode.Pyramid };
        yield return new object[] { GameMode.Snooker };
    }

    [Theory]
    [MemberData(nameof(NewGames))]
    public void Two_weeks_of_puzzles_are_solvable_deterministic_and_spread_in_difficulty(GameMode game)
    {
        var kinds = new HashSet<PuzzleKind>();
        var levels = new int[4];
        long worst = 0, total = 0;
        for (int day = 20780; day < 20794; day++)
        {
            var clock = Stopwatch.StartNew();
            DailyPuzzle a = DailyPuzzle.For(game, day);
            long ms = clock.ElapsedMilliseconds;
            total += ms; if (ms > worst) worst = ms;
            DailyPuzzle b = DailyPuzzle.For(game, day);
            Assert.Equal(game, a.Game);
            Assert.Equal(a.Kind, b.Kind);
            Assert.Equal(a.Target, b.Target);
            Assert.Equal(a.Pocket, b.Pocket);
            Assert.Equal(a.Solutions, b.Solutions);
            Assert.Equal(a.Balls.Length, b.Balls.Length);
            for (int i = 0; i < a.Balls.Length; i++)
            {
                Assert.Equal(a.Balls[i].OnTable, b.Balls[i].OnTable);
                Assert.Equal(a.Balls[i].Pos.X.Raw, b.Balls[i].Pos.X.Raw);
                Assert.Equal(a.Balls[i].Pos.Y.Raw, b.Balls[i].Pos.Y.Raw);
            }
            Assert.True(a.Solutions >= DailyPuzzle.MinSolutions && a.Solutions <= DailyPuzzle.Grid);
            Assert.True(a.Solves(a.Solution), Games.Name(game) + " day " + day + " " + a.Kind);
            Assert.True(a.Balls[Rack.CueBall].OnTable);
            Assert.Equal(game == GameMode.NineBall ? 10 : game == GameMode.Snooker ? 22 : 16, a.Balls.Length);
            kinds.Add(a.Kind);
            levels[a.Difficulty]++;
            _out.WriteLine(Games.Name(game) + " day " + day + " (" + DailyPuzzle.Weekday(day) + "): " + a.Kind + " target " + a.Target
                + " pocket " + a.Pocket + " solutions " + a.Solutions + " difficulty " + a.Difficulty + "/band " + a.Band + " in " + ms + " ms");
        }
        _out.WriteLine(Games.Name(game) + ": total " + total + " ms, worst " + worst + " ms; easy/medium/hard " + levels[1] + "/" + levels[2] + "/" + levels[3]);
        Assert.True(kinds.Count >= 2, "more than one kind of puzzle in two weeks");
        Assert.True((levels[1] > 0 ? 1 : 0) + (levels[2] > 0 ? 1 : 0) + (levels[3] > 0 ? 1 : 0) >= 2, "a spread of difficulty");
    }

    [Fact]
    public void Eight_ball_stays_the_puzzle_it_always_was()
    {
        DailyShot old = DailyShot.For(20420);
        DailyPuzzle d = DailyPuzzle.For(GameMode.EightBall, 20420);
        Assert.Equal(PuzzleKind.Pot, d.Kind);
        Assert.Equal(old.Target, d.Target);
        Assert.Equal(old.Pocket, d.Pocket);
        Assert.Equal(old.Solutions, d.Solutions);
        Assert.True(d.Solves(old.Solution));
    }

    [Fact]
    public void Each_game_is_judged_by_its_own_rules()
    {
        DailyPuzzle nine = DailyPuzzle.For(GameMode.NineBall, 20785);
        // the ball struck must be the cue ball outside pyramid, and a quarter turn off is no solve
        var s = nine.Solution;
        Assert.False(nine.Solves(new Shot(s.Angle, s.Power, s.SpinX, s.SpinY, nine.Target)));
        Assert.False(nine.Solves(new Shot(s.Angle + FxTrig.FullTurn / 4, s.Power, s.SpinX, s.SpinY)));
        Assert.False(nine.Solves(new Shot(s.Angle, 0, 0, 0)));

        // 9-ball: potting the 9 without the lowest ball first is a foul, not a win
        var balls = (Ball[])nine.Balls.Clone();
        var events = new List<SimEvent>
        {
            new SimEvent { Type = SimEventType.BallBall, A = Rack.CueBall, B = 9 },
            new SimEvent { Type = SimEventType.Pocket, A = 9, B = nine.Pocket },
        };
        balls[9].OnTable = false; balls[9].Pocket = nine.Pocket;
        Assert.False(DailyPuzzle.Judge(GameMode.NineBall, nine.Kind, 9, nine.Pocket, nine.Table, nine.Physics, balls, events, new Shot()));
        if (nine.Via > 0)
        {
            events[0] = new SimEvent { Type = SimEventType.BallBall, A = Rack.CueBall, B = nine.Via };
            Assert.True(DailyPuzzle.Judge(GameMode.NineBall, nine.Kind, 9, nine.Pocket, nine.Table, nine.Physics, balls, events, new Shot()));
        }

        // snooker: a colour potted while on a red is a foul
        DailyPuzzle sn = DailyPuzzle.For(GameMode.Snooker, 20786);
        var sb = (Ball[])sn.Balls.Clone();
        sb[SnookerRules.Black].OnTable = true; sb[SnookerRules.Black].Pocket = 0;
        sb[SnookerRules.Black].OnTable = false;
        var se = new List<SimEvent>
        {
            new SimEvent { Type = SimEventType.BallBall, A = Rack.CueBall, B = SnookerRules.Black },
            new SimEvent { Type = SimEventType.Pocket, A = SnookerRules.Black, B = 0 },
        };
        Assert.False(DailyPuzzle.Judge(GameMode.Snooker, PuzzleKind.Red, SnookerRules.Black, 0, sn.Table, sn.Physics, sb, se, new Shot()));

        // pyramid: any ball on the table may be struck
        DailyPuzzle py = DailyPuzzle.For(GameMode.Pyramid, 20787);
        int other = -1;
        for (int i = 1; i < py.Balls.Length && other < 0; i++) if (py.Balls[i].OnTable) other = i;
        Assert.True(py.ValidShot(new Shot(0, 500, 0, 0, other)));
        Assert.False(py.ValidShot(new Shot(0, 500, 0, 0, 15 + 1)));
    }

    [Fact]
    public void The_week_climbs_from_easy_to_hard()
    {
        Assert.Equal(3, DailyPuzzle.Weekday(0));          // 1970-01-01, a Thursday
        Assert.Equal(1, DailyPuzzle.BandFor(20787));       // 2026-11-30, a Monday
        Assert.Equal(2, DailyPuzzle.BandFor(20789));       // Wednesday
        Assert.Equal(3, DailyPuzzle.BandFor(20792));       // Saturday
        Assert.Equal(1, DailyPuzzle.DifficultyOf(30));
        Assert.Equal(2, DailyPuzzle.DifficultyOf(12));
        Assert.Equal(3, DailyPuzzle.DifficultyOf(5));
    }
}
