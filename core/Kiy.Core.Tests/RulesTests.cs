using Kiy.Core;
using Xunit;

public class RulesTests
{
    private static readonly TableSpec Table = TableSpec.Game();
    private static readonly PhysicsParams P = PhysicsParams.Pool();

    private static SimEvent Hit(int other) => new SimEvent { Type = SimEventType.BallBall, A = 0, B = other };
    private static SimEvent Rail(int ball) => new SimEvent { Type = SimEventType.Cushion, A = ball, B = -1 };

    private static SimEvent Pot(Ball[] balls, int ball)
    {
        balls[ball].OnTable = false;
        balls[ball].Pocket = 0;
        return new SimEvent { Type = SimEventType.Pocket, A = ball, B = 0 };
    }

    private static (EightBallRules rules, Ball[] balls) AfterBreak()
    {
        var rules = new EightBallRules();
        var balls = Rack.EightBall(Table, P);
        rules.Resolve(Table, P, balls, new[] { Hit(1), Rail(1) });   // dry break
        return (rules, balls);
    }

    [Fact]
    public void A_dry_break_passes_the_turn_and_leaves_the_table_open()
    {
        var (rules, _) = AfterBreak();
        Assert.Equal(1, rules.Turn);
        Assert.Equal(BallGroup.None, rules.Groups[0]);
        Assert.False(rules.BallInHand);
        Assert.False(rules.BreakShot);
    }

    [Fact]
    public void Potting_on_the_break_keeps_the_turn_but_does_not_choose_groups()
    {
        var rules = new EightBallRules();
        var balls = Rack.EightBall(Table, P);
        rules.Resolve(Table, P, balls, new[] { Hit(1), Pot(balls, 3) });
        Assert.Equal(0, rules.Turn);
        Assert.Equal(BallGroup.None, rules.Groups[0]);
    }

    [Fact]
    public void The_first_ball_potted_on_an_open_table_decides_the_groups()
    {
        var (rules, balls) = AfterBreak();
        rules.Resolve(Table, P, balls, new[] { Hit(11), Pot(balls, 11) });
        Assert.Equal(BallGroup.Stripes, rules.Groups[1]);
        Assert.Equal(BallGroup.Solids, rules.Groups[0]);
        Assert.Equal(1, rules.Turn);
        Assert.True(rules.LastShotKeptTurn);
    }

    [Fact]
    public void Scratch_wrong_ball_no_hit_and_no_rail_are_fouls_with_ball_in_hand()
    {
        var (rules, balls) = AfterBreak();
        rules.Resolve(Table, P, balls, new[] { Hit(2), Pot(balls, 2) });          // player 1 takes solids
        rules.Resolve(Table, P, balls, new[] { Hit(9), Rail(9) });                // hits a stripe first
        Assert.Equal(Foul.WrongBall, rules.LastFoul);
        Assert.True(rules.BallInHand);
        Assert.Equal(0, rules.Turn);

        rules.Resolve(Table, P, balls, new SimEvent[0]);                          // player 0 misses everything
        Assert.Equal(Foul.NoHit, rules.LastFoul);
        Assert.Equal(1, rules.Turn);

        rules.Resolve(Table, P, balls, new[] { Hit(3) });                         // soft touch, no rail
        Assert.Equal(Foul.NoRail, rules.LastFoul);
        Assert.Equal(0, rules.Turn);

        rules.Resolve(Table, P, balls, new[] { Hit(10), Rail(10), Pot(balls, 0) });
        Assert.Equal(Foul.Scratch, rules.LastFoul);
        Assert.True(balls[0].OnTable, "the cue ball comes back on the table");
        Assert.True(rules.BallInHand);
    }

    [Fact]
    public void Potting_the_eight_early_loses_and_potting_it_last_wins()
    {
        var (rules, balls) = AfterBreak();
        rules.Resolve(Table, P, balls, new[] { Hit(2), Pot(balls, 2) });          // player 1: solids
        rules.Resolve(Table, P, balls, new[] { Hit(3), Pot(balls, 8) });
        Assert.Equal(0, rules.Winner);                                            // player 1 potted the 8 too early

        (rules, balls) = AfterBreak();
        rules.Resolve(Table, P, balls, new[] { Hit(1), Pot(balls, 1) });
        for (int b = 2; b <= 7; b++) rules.Resolve(Table, P, balls, new[] { Hit(b), Pot(balls, b) });
        Assert.Equal(-1, rules.Winner);
        Assert.True(rules.IsLegalTarget(balls, 8));
        Assert.False(rules.IsLegalTarget(balls, 9));
        rules.Resolve(Table, P, balls, new[] { Hit(8), Pot(balls, 8) });
        Assert.Equal(1, rules.Winner);
    }

    [Fact]
    public void The_eight_potted_on_the_break_goes_back_on_its_spot()
    {
        var rules = new EightBallRules();
        var balls = Rack.EightBall(Table, P);
        rules.Resolve(Table, P, balls, new[] { Hit(1), Pot(balls, 8) });
        Assert.Equal(-1, rules.Winner);
        Assert.True(balls[8].OnTable);
    }

    [Fact]
    public void Atan2_is_the_inverse_of_Direction()
    {
        for (int a = 1000; a < FxTrig.FullTurn; a += 65521)
        {
            FxVec2 d = FxTrig.Direction(a);
            Assert.InRange(FxTrig.Atan2(d.Y, d.X) - a, -8, 8);
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(2, 0)]
    public void Bots_can_play_a_whole_game_to_a_winner(int levelA, int levelB)
    {
        var result = BotMatch.Play(levelA, levelB, seed: 77);
        Assert.InRange(result.winner, 0, 1);
        Assert.True(result.shots < 400, "the game took " + result.shots + " shots");
    }
}
