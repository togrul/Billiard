using System.IO;
using Kiy.Core;
using Xunit;

/// <summary>Snooker: the rack and spots, the red-colour sequence, fouls and their values, the clearance, the frame's end.</summary>
public class SnookerTests
{
    private static SimEvent Hit(int a, int b) => new SimEvent { Type = SimEventType.BallBall, A = a, B = b };
    private static SimEvent Rail(int ball) => new SimEvent { Type = SimEventType.Cushion, A = ball, B = -1 };

    private static SimEvent Pot(Ball[] balls, int ball)
    {
        balls[ball].OnTable = false;
        balls[ball].Pocket = 0;
        return new SimEvent { Type = SimEventType.Pocket, A = ball, B = 0 };
    }

    private static (SnookerRules rules, Ball[] balls, TableSpec t, PhysicsParams p) Frame()
    {
        TableSpec t = Games.Table(GameMode.Snooker);
        PhysicsParams p = Games.Physics(GameMode.Snooker);
        return ((SnookerRules)Games.NewRules(GameMode.Snooker), Games.Rack(GameMode.Snooker, t, p), t, p);
    }

    [Fact]
    public void The_rack_has_fifteen_reds_behind_the_pink_and_the_colours_on_their_spots()
    {
        var (rules, balls, t, p) = Frame();
        Assert.Equal(22, balls.Length);
        Assert.True(rules.BallInHand);   // the break is played from the D
        Assert.True(SnookerRules.InD(t, p, balls[0].Pos));
        for (int c = SnookerRules.Yellow; c <= SnookerRules.Black; c++)
            Assert.Equal(SnookerRules.Spot(t, p, c).Y.Raw, balls[c].Pos.Y.Raw);
        Fx two = p.BallRadius + p.BallRadius;
        for (int i = 0; i < balls.Length; i++)
            for (int j = i + 1; j < balls.Length; j++)
                Assert.True((balls[i].Pos - balls[j].Pos).Length > two, i + " touches " + j);
        for (int r = 1; r <= 15; r++)
        {
            Assert.True(balls[r].Pos.Y > balls[SnookerRules.Pink].Pos.Y);
            Assert.True(balls[r].Pos.Y < balls[SnookerRules.Black].Pos.Y);
        }
        Assert.True(balls[SnookerRules.Yellow].Pos.X > Fx.Zero && balls[SnookerRules.Green].Pos.X < Fx.Zero);
        Assert.Equal(147, rules.PointsLeft(balls));
    }

    [Fact]
    public void Ball_in_hand_is_only_in_the_d()
    {
        var (rules, balls, t, p) = Frame();
        Assert.False(rules.CanPlace(t, p, balls, FxVec2.Zero));
        Assert.False(rules.CanPlace(t, p, balls, balls[SnookerRules.Brown].Pos));   // on the brown
        Fx baulk = SnookerRules.BaulkY(t);
        Assert.True(rules.CanPlace(t, p, balls, new FxVec2(-Fx.FromMicro(70000), baulk - Fx.FromMicro(60000))));
        Assert.False(rules.CanPlace(t, p, balls, new FxVec2(Fx.FromMicro(300000), baulk - Fx.FromMicro(10000))));
    }

    [Fact]
    public void A_red_then_a_colour_scores_and_the_colour_comes_back()
    {
        var (rules, balls, t, p) = Frame();
        rules.Resolve(t, p, balls, new[] { Hit(0, 3), Pot(balls, 3) });
        Assert.Equal(Foul.None, rules.LastFoul);
        Assert.Equal(1, rules.Score[0]);
        Assert.True(rules.OnColour);
        Assert.Equal(0, rules.Turn);
        Assert.False(rules.IsLegalTarget(balls, 5));
        Assert.True(rules.IsLegalTarget(balls, SnookerRules.Black));
        rules.Resolve(t, p, balls, new[] { Hit(0, SnookerRules.Black), Pot(balls, SnookerRules.Black) });
        Assert.Equal(8, rules.Score[0]);
        Assert.True(balls[SnookerRules.Black].OnTable);
        Assert.False(rules.OnColour);
        Assert.Equal(0, rules.Turn);
        Assert.True(rules.IsLegalTarget(balls, 5));
    }

    [Fact]
    public void Two_reds_in_one_shot_are_two_points()
    {
        var (rules, balls, t, p) = Frame();
        rules.Resolve(t, p, balls, new[] { Hit(0, 1), Hit(1, 2), Pot(balls, 1), Pot(balls, 2) });
        Assert.Equal(2, rules.Score[0]);
    }

    [Fact]
    public void Hitting_a_colour_first_when_on_a_red_gives_its_value_to_the_opponent()
    {
        var (rules, balls, t, p) = Frame();
        rules.Resolve(t, p, balls, new[] { Hit(0, SnookerRules.Pink), Rail(SnookerRules.Pink) });
        Assert.Equal(Foul.WrongBall, rules.LastFoul);
        Assert.Equal(6, rules.Score[1]);
        Assert.Equal(1, rules.Turn);
        Assert.False(rules.BallInHand);
    }

    [Fact]
    public void A_miss_costs_four_and_a_potted_colour_on_a_red_comes_back()
    {
        var (rules, balls, t, p) = Frame();
        rules.Resolve(t, p, balls, new[] { Rail(0) });
        Assert.Equal(Foul.NoHit, rules.LastFoul);
        Assert.Equal(4, rules.Score[1]);
        // seat 1 hits a red, which knocks the blue in: a foul worth 5, the blue back on its spot
        rules.Resolve(t, p, balls, new[] { Hit(0, 4), Hit(4, SnookerRules.Blue), Pot(balls, SnookerRules.Blue) });
        Assert.Equal(Foul.WrongPot, rules.LastFoul);
        Assert.Equal(5, rules.Score[0]);
        Assert.True(balls[SnookerRules.Blue].OnTable);
        Assert.Equal(0, balls[SnookerRules.Blue].Pos.Y.Raw);
    }

    [Fact]
    public void On_a_colour_potting_another_than_the_one_touched_first_is_a_foul()
    {
        var (rules, balls, t, p) = Frame();
        rules.Resolve(t, p, balls, new[] { Hit(0, 3), Pot(balls, 3) });
        rules.Resolve(t, p, balls, new[] { Hit(0, SnookerRules.Yellow), Hit(SnookerRules.Yellow, SnookerRules.Pink), Pot(balls, SnookerRules.Pink) });
        Assert.Equal(Foul.WrongPot, rules.LastFoul);
        Assert.Equal(6, rules.Score[1]);
        Assert.True(balls[SnookerRules.Pink].OnTable);
        Assert.Equal(1, rules.Turn);
        Assert.False(rules.OnColour);
    }

    [Fact]
    public void An_in_off_gives_ball_in_hand_in_the_d()
    {
        var (rules, balls, t, p) = Frame();
        rules.Resolve(t, p, balls, new[] { Hit(0, 2), Pot(balls, 2), Pot(balls, 0) });
        Assert.Equal(Foul.Scratch, rules.LastFoul);
        Assert.Equal(4, rules.Score[1]);
        Assert.Equal(0, rules.Score[0]);
        Assert.True(rules.BallInHand);
        Assert.True(balls[0].OnTable);
        Assert.True(SnookerRules.InD(t, p, balls[0].Pos));
        Assert.False(balls[2].OnTable);   // a red potted on a foul stays down
    }

    private static void ClearReds(Ball[] balls)
    {
        for (int r = 1; r <= 15; r++) { balls[r].OnTable = false; balls[r].Pocket = 0; }
    }

    [Fact]
    public void With_the_reds_gone_the_colours_go_in_order_and_stay_down()
    {
        var (rules, balls, t, p) = Frame();
        ClearReds(balls);
        rules.BreakShot = false; rules.BallInHand = false;
        Assert.True(rules.IsLegalTarget(balls, SnookerRules.Yellow));
        Assert.False(rules.IsLegalTarget(balls, SnookerRules.Green));
        rules.Resolve(t, p, balls, new[] { Hit(0, SnookerRules.Yellow), Pot(balls, SnookerRules.Yellow) });
        Assert.Equal(2, rules.Score[0]);
        Assert.False(balls[SnookerRules.Yellow].OnTable);
        Assert.True(rules.IsLegalTarget(balls, SnookerRules.Green));
        // touching the blue before the green: a foul of 5
        rules.Resolve(t, p, balls, new[] { Hit(0, SnookerRules.Blue), Rail(SnookerRules.Blue) });
        Assert.Equal(Foul.WrongBall, rules.LastFoul);
        Assert.Equal(5, rules.Score[1]);
    }

    [Fact]
    public void The_black_ends_the_frame_and_a_tie_brings_it_back()
    {
        var (rules, balls, t, p) = Frame();
        ClearReds(balls);
        for (int c = SnookerRules.Yellow; c < SnookerRules.Black; c++) { balls[c].OnTable = false; balls[c].Pocket = 0; }
        rules.BreakShot = false; rules.BallInHand = false;
        rules.Score[0] = 50; rules.Score[1] = 57;
        rules.Resolve(t, p, balls, new[] { Hit(0, SnookerRules.Black), Pot(balls, SnookerRules.Black) });
        Assert.Equal(-1, rules.Winner);
        Assert.True(balls[SnookerRules.Black].OnTable);
        Assert.Equal(1, rules.Turn);
        Assert.True(rules.BallInHand);
        rules.Resolve(t, p, balls, new[] { Hit(0, SnookerRules.Black), Pot(balls, SnookerRules.Black) });
        Assert.Equal(1, rules.Winner);
    }

    [Fact]
    public void The_frame_ends_when_the_player_behind_cannot_catch_up()
    {
        var (rules, balls, t, p) = Frame();
        ClearReds(balls);
        rules.BreakShot = false; rules.BallInHand = false;
        rules.Score[0] = 40; rules.Score[1] = 10;   // 27 left: seat 1 needs snookers
        rules.Resolve(t, p, balls, new[] { Hit(0, SnookerRules.Yellow), Rail(SnookerRules.Yellow) });
        Assert.Equal(0, rules.Winner);
    }

    [Fact]
    public void A_colour_whose_spot_is_covered_goes_as_near_it_as_it_fits()
    {
        var (rules, balls, t, p) = Frame();
        balls[3].Pos = SnookerRules.Spot(t, p, SnookerRules.Pink);   // a red sits on the pink spot
        rules.Resolve(t, p, balls, new[] { Hit(0, 1), Pot(balls, 1) });
        rules.Resolve(t, p, balls, new[] { Hit(0, SnookerRules.Pink), Pot(balls, SnookerRules.Pink) });
        Assert.True(balls[SnookerRules.Pink].OnTable);
        // every other spot holds its own colour: the pink goes behind its spot, towards the top cushion
        FxVec2 at = balls[SnookerRules.Pink].Pos;
        Assert.True(at.Y > SnookerRules.Spot(t, p, SnookerRules.Pink).Y);
        Assert.Equal(0, at.X.Raw);
    }

    [Fact]
    public void The_snooker_pockets_take_a_straight_ball_and_refuse_a_wide_one()
    {
        TableSpec t = TableSpec.Snooker();
        PhysicsParams p = PhysicsParams.Snooker();
        var balls = new Ball[1];
        balls[0] = new Ball { OnTable = true, Pocket = -1, Pos = new FxVec2(t.HalfWidth - Fx.FromMicro(250000), t.HalfLength - Fx.FromMicro(250000)) };
        var sim = new ShotSim(t, p, balls);
        sim.Strike(new Shot(FxTrig.FullTurn / 8, 300, 0, 0));
        sim.RunToRest();
        Assert.False(balls[0].OnTable);
        balls[0] = new Ball { OnTable = true, Pocket = -1, Pos = new FxVec2(t.HalfWidth - Fx.FromMicro(300000), Fx.Zero) };
        sim = new ShotSim(t, p, balls);
        sim.Strike(new Shot(0, 300, 0, 0));
        sim.RunToRest();
        Assert.False(balls[0].OnTable);
        balls[0] = new Ball { OnTable = true, Pocket = -1, Pos = new FxVec2(t.HalfWidth - Fx.FromMicro(80000), Fx.Zero) };
        sim = new ShotSim(t, p, balls);
        sim.Strike(new Shot(FxTrig.FullTurn / 4, 350, 0, 0));
        sim.RunToRest();
        Assert.True(balls[0].OnTable);
    }

    [Fact]
    public void The_compiled_snooker_constants_match_shared_physics_json()
    {
        string dir = Directory.GetCurrentDirectory(), file = null;
        for (int i = 0; i < 10 && dir != null && file == null; i++)
        {
            string c = Path.Combine(dir, "shared", "config", "physics.json");
            if (File.Exists(c)) file = c;
            dir = Path.GetDirectoryName(dir);
        }
        Assert.NotNull(file);
        Assert.True(PhysicsParams.FromJson(File.ReadAllText(file), "snooker").SameAs(PhysicsParams.Snooker()));
    }

    [Fact]
    public void The_state_goes_through_a_message()
    {
        var (rules, balls, t, p) = Frame();
        rules.Resolve(t, p, balls, new[] { Hit(0, 3), Pot(balls, 3) });
        var m = new Msg();
        m.Capture(balls, rules);
        var back = new SnookerRules();
        var copy = Games.Rack(GameMode.Snooker, t, p);
        m.Restore(copy, back);
        Assert.True(back.OnColour);
        Assert.Equal(1, back.Score[0]);
        Assert.False(copy[3].OnTable);
    }

    [Theory]
    [InlineData(7UL)]
    [InlineData(19UL)]
    public void Bots_finish_a_frame(ulong seed)
    {
        var (winner, shots, _) = BotMatch.Play(2, 1, seed, 900, GameMode.Snooker);
        Assert.InRange(winner, 0, 1);
        Assert.True(shots > 1);
    }

    [Fact]
    public void A_snooker_replay_reads_back_and_plays_to_the_same_winner()
    {
        GameMode mode = GameMode.Snooker;
        TableSpec t = Games.Table(mode);
        PhysicsParams p = Games.Physics(mode);
        Ball[] balls = Games.Rack(mode, t, p);
        Rules rules = Games.NewRules(mode);
        var rng = new Rng(23);
        var replay = new Replay(mode);
        for (int n = 0; rules.Winner < 0 && n < 900; n++)
        {
            BotDecision d = Bot.Choose(t, p, balls, rules, 2, ref rng);
            int by = rules.Turn;
            if (d.PlaceCue) balls[Rack.CueBall].Pos = d.CuePos;
            var sim = new ShotSim(t, p, balls);
            sim.Strike(d.Shot);
            sim.RunToRest();
            replay.AddShot(by, d.Shot, d.PlaceCue, d.CuePos, sim.Hash());
            rules.Resolve(t, p, balls, sim.Events, d.Shot.Ball);
        }
        Assert.InRange(rules.Winner, 0, 1);
        string text = replay.Write();
        Assert.StartsWith(Replay.Header3 + " snooker", text);
        Assert.Equal((rules.Winner, -1), Replay.Read(text).Play());
    }
}
