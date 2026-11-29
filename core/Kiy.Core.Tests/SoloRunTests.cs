using Kiy.Core;
using Xunit;

/// <summary>The solo run of the "Ruh duel" (SoloRules, SoloRun, SoloScore).</summary>
public class SoloRunTests
{
    // straight up the table from the head spot: the break into the rack
    private static readonly Shot Break = new Shot(FxTrig.FullTurn / 4, 1000, 0, 0);

    private static Replay Play(GameMode mode, ulong seed, int strokes, int maxStrokes, out SoloRules rules, out Ball[] balls)
    {
        var run = new Replay(mode, seed);
        rules = new SoloRules(mode, maxStrokes);
        balls = SoloRun.Rack(mode, seed);
        var rng = new Rng(5);
        TableSpec t = Games.Table(mode);
        PhysicsParams p = Games.Physics(mode);
        for (int n = 0; n < strokes && !rules.Done; n++)
        {
            Shot shot = Break; bool place = false; FxVec2 cue = FxVec2.Zero;
            if (n > 0)
            {
                BotDecision d = Bot.Choose(t, p, balls, rules, 2, ref rng);
                shot = d.Shot; place = d.PlaceCue; cue = d.CuePos;
            }
            ShotSim sim;
            Assert.True(SoloRun.Play(rules, balls, shot, place, cue, out sim));
            run.AddShot(0, shot, place, cue, sim.Hash());
        }
        return run;
    }

    [Theory]
    [InlineData(GameMode.EightBall)]
    [InlineData(GameMode.NineBall)]
    public void A_run_is_always_seat_0_and_plays_back_the_same_from_its_seed(GameMode mode)
    {
        SoloRules rules; Ball[] balls;
        Replay run = Play(mode, 0x1234abcdUL, 8, 30, out rules, out balls);
        Assert.Equal(0, rules.Turn);
        Assert.True(rules.Strokes > 0);

        Replay back = Replay.Read(run.Write());
        Ball[] again; int mismatch;
        SoloRules r2 = SoloRun.Replay(back, 30, out again, out mismatch);
        Assert.Equal(-1, mismatch);
        Assert.Equal(rules.Strokes, r2.Strokes);
        Assert.Equal(rules.Fouls, r2.Fouls);
        Assert.Equal(SoloRules.Cleared(balls), SoloRules.Cleared(again));

        // the same shots on another rack are caught
        var other = new Replay(mode, 0x777UL);
        foreach (ReplayEntry e in back.Entries) other.Entries.Add(e);
        SoloRun.Replay(other, 30, out again, out mismatch);
        Assert.NotEqual(-1, mismatch);
    }

    [Fact]
    public void The_stroke_limit_ends_the_run_and_nothing_more_is_played()
    {
        SoloRules rules; Ball[] balls;
        Play(GameMode.NineBall, 99, 50, 3, out rules, out balls);
        Assert.True(rules.Done);
        Assert.True(rules.Strokes <= 3);
        ShotSim sim;
        Assert.False(SoloRun.Play(rules, balls, Break, false, FxVec2.Zero, out sim));
    }

    [Fact]
    public void The_break_is_from_the_kitchen_and_bad_strokes_are_refused()
    {
        var rules = new SoloRules(GameMode.EightBall, 30);
        Ball[] balls = SoloRun.Rack(GameMode.EightBall, 42);
        ShotSim sim;
        Assert.Equal(HandZone.Kitchen, rules.Zone);
        // the cue ball in front of the head string on the break
        Assert.False(SoloRun.Play(rules, balls, Break, true, new FxVec2(Fx.Zero, Fx.Zero), out sim));
        Assert.False(SoloRun.Play(rules, balls, new Shot(0, 2000, 0, 0), false, FxVec2.Zero, out sim));
        Assert.False(SoloRun.Play(rules, balls, new Shot(0, 500, 0, 0, 3), false, FxVec2.Zero, out sim));   // only the cue ball
        Assert.Equal(0, rules.Strokes);
        Assert.Throws<System.ArgumentException>(() => new SoloRules(GameMode.Snooker, 30));
    }

    [Fact]
    public void A_shot_at_nothing_is_a_foul_and_pots_nothing()
    {
        var rules = new SoloRules(GameMode.EightBall, 30);
        Ball[] balls = SoloRun.Rack(GameMode.EightBall, 42);
        ShotSim sim;
        // softly away from the rack, towards the head rail
        Assert.True(SoloRun.Play(rules, balls, new Shot(FxTrig.FullTurn * 3 / 4, 40, 0, 0), false, FxVec2.Zero, out sim));
        Assert.Equal(Foul.NoHit, rules.LastFoul);
        Assert.Equal(1, rules.Fouls);
        Assert.Equal(0, SoloRules.Cleared(balls));
    }

    [Fact]
    public void Scores_compare_by_balls_then_strokes_with_foul_penalty_then_seconds()
    {
        var a = new SoloScore { Cleared = 15, Strokes = 20, Fouls = 0, ThinkMs = 90_000 };
        var b = new SoloScore { Cleared = 14, Strokes = 10, Fouls = 0, ThinkMs = 10_000 };
        Assert.True(SoloScore.Compare(a, b, 2) > 0);
        Assert.True(SoloScore.Compare(b, a, 2) < 0);
        var c = new SoloScore { Cleared = 15, Strokes = 17, Fouls = 2, ThinkMs = 10_000 };   // 17 + 4 = 21 > 20
        Assert.True(SoloScore.Compare(a, c, 2) > 0);
        var d = new SoloScore { Cleared = 15, Strokes = 20, Fouls = 0, ThinkMs = 60_400 };
        Assert.True(SoloScore.Compare(d, a, 2) > 0);
        var e = new SoloScore { Cleared = 15, Strokes = 20, Fouls = 0, ThinkMs = 90_900 };   // the same second: a draw
        Assert.Equal(0, SoloScore.Compare(a, e, 2));
    }
}
