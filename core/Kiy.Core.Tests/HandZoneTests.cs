using Kiy.Core;
using Xunit;

/// <summary>
/// Where the cue ball may go with ball in hand, per game: 8-ball (WPA: the kitchen after a foul on the break, anywhere
/// after other fouls), 9-ball (anywhere after any foul, the break's scratch too), free pyramid (from the house on the
/// break, never after), snooker (the D). Also old replays, the bot and the wire state.
/// </summary>
public class HandZoneTests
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

    private static FxVec2 Centre => new FxVec2(Fx.Zero, Fx.Zero);

    /// <summary>A spot in the kitchen, a ball's width behind the head string.</summary>
    private static FxVec2 InKitchen(Fx x) => new FxVec2(x, Rules.HeadString(Table) - Fx.FromMicro(60000));

    /// <summary>8-ball: a legal break that pots a ball, but the cue ball follows it in.</summary>
    private static (EightBallRules rules, Ball[] balls) ScratchOnBreak(bool legacy = false)
    {
        var rules = new EightBallRules { LegacyHand = legacy };
        var balls = Rack.EightBall(Table, P);
        rules.Resolve(Table, P, balls, new[] { Hit(1), Rail(1), Rail(4), Rail(11), Rail(15), Pot(balls, 3), Pot(balls, 0) });
        return (rules, balls);
    }

    [Fact]
    public void Eight_ball_scratch_on_the_break_gives_ball_in_hand_behind_the_head_string()
    {
        var (rules, balls) = ScratchOnBreak();
        Assert.Equal(Foul.Scratch, rules.LastFoul);
        Assert.Equal(1, rules.Turn);
        Assert.True(rules.BallInHand);
        Assert.True(rules.HandInKitchen);
        Assert.Equal(HandZone.Kitchen, rules.Zone);
        Assert.False(rules.CanPlace(Table, P, balls, Centre));
        Assert.False(rules.CanPlace(Table, P, balls, new FxVec2(Fx.Zero, Rules.HeadString(Table) + Fx.FromMicro(20000))));
        Assert.True(rules.CanPlace(Table, P, balls, InKitchen(Fx.FromMicro(150000))));
        Assert.True(rules.CanPlace(Table, P, balls, balls[Rack.CueBall].Pos));   // re-spotted on the head spot: playable as it is
        foreach (FxVec2 s in rules.HandSpots(Table, P)) Assert.True(s.Y <= Rules.HeadString(Table));
    }

    [Fact]
    public void Eight_ball_scratch_with_the_eight_on_the_break_spots_the_eight_and_gives_the_kitchen()
    {
        var rules = new EightBallRules();
        var balls = Rack.EightBall(Table, P);
        rules.Resolve(Table, P, balls, new[] { Hit(1), Pot(balls, EightBallRules.EightBall), Pot(balls, 0) });
        Assert.Equal(-1, rules.Winner);
        Assert.True(balls[EightBallRules.EightBall].OnTable);
        Assert.Equal(HandZone.Kitchen, rules.Zone);
    }

    [Fact]
    public void Eight_ball_running_out_of_time_on_the_break_is_a_break_foul()
    {
        var rules = new EightBallRules();
        rules.Timeout();
        Assert.Equal(1, rules.Turn);
        Assert.Equal(HandZone.Kitchen, rules.Zone);

        // later in the rack the shot clock gives ball in hand anywhere
        var (after, balls) = ScratchOnBreak();
        after.Resolve(Table, P, balls, new[] { Hit(2), Rail(2) });   // a legal miss from the kitchen
        after.Timeout();
        Assert.Equal(HandZone.Anywhere, after.Zone);
    }

    [Fact]
    public void Eight_ball_fouls_after_the_break_give_ball_in_hand_anywhere()
    {
        var (rules, balls) = ScratchOnBreak();
        rules.Resolve(Table, P, balls, new[] { Hit(2), Rail(2), Pot(balls, 0) });   // the incoming player scratches too
        Assert.Equal(Foul.Scratch, rules.LastFoul);
        Assert.False(rules.HandInKitchen);
        Assert.Equal(HandZone.Anywhere, rules.Zone);
        Assert.True(rules.CanPlace(Table, P, balls, Centre));
        Assert.Null(rules.HandSpots(Table, P));

        // the weak break keeps its own penalty: ball in hand anywhere
        var weak = new EightBallRules();
        var rack = Rack.EightBall(Table, P);
        weak.Resolve(Table, P, rack, new[] { Hit(1), Rail(1) });
        Assert.Equal(Foul.BadBreak, weak.LastFoul);
        Assert.Equal(HandZone.Anywhere, weak.Zone);
    }

    [Fact]
    public void From_the_kitchen_a_ball_behind_the_head_string_may_not_be_hit_first_directly()
    {
        // ball 5 lies in the kitchen when the break scratches
        var rules = new EightBallRules();
        var balls = Rack.EightBall(Table, P);
        balls[5].Pos = InKitchen(Fx.FromMicro(250000));
        rules.Resolve(Table, P, balls, new[] { Hit(1), Rail(1), Rail(4), Rail(11), Rail(15), Pot(balls, 0) });
        Assert.Equal(1 << 5, rules.KitchenBalls);
        Assert.False(rules.IsLegalTarget(balls, 5));
        Assert.True(rules.IsLegalTarget(balls, 2));

        // straight at it: a foul, and the next player has ball in hand anywhere
        var direct = Clone(rules);
        var b1 = (Ball[])balls.Clone();
        direct.Resolve(Table, P, b1, new[] { Hit(5), Rail(5) });
        Assert.Equal(Foul.Kitchen, direct.LastFoul);
        Assert.Equal(0, direct.Turn);
        Assert.Equal(HandZone.Anywhere, direct.Zone);

        // after a cushion (the cue ball came back over the line) it is a legal hit
        var kick = Clone(rules);
        var b2 = (Ball[])balls.Clone();
        kick.Resolve(Table, P, b2, new[] { Rail(0), Hit(5), Rail(5) });
        Assert.Equal(Foul.None, kick.LastFoul);
        Assert.False(kick.BallInHand);

        // a ball in front of the line is fine
        var front = Clone(rules);
        var b3 = (Ball[])balls.Clone();
        front.Resolve(Table, P, b3, new[] { Hit(2), Rail(2) });
        Assert.Equal(Foul.None, front.LastFoul);
    }

    [Fact]
    public void The_head_string_restriction_holds_with_real_physics()
    {
        // the break: from the kitchen straight into the near corner pocket
        var rules = new EightBallRules();
        var balls = Rack.EightBall(Table, P);
        balls[6].Pos = InKitchen(Fx.FromMicro(-250000));
        FxVec2 pocket = Table.Pockets[1].Center;                                     // bottom right
        FxVec2 cue = pocket + new FxVec2(-Fx.FromMicro(120000), Fx.FromMicro(120000));
        Assert.True(rules.CanPlace(Table, P, balls, cue));
        Play(rules, balls, cue, pocket - cue, 220);
        Assert.Equal(Foul.Scratch, rules.LastFoul);
        Assert.Equal(HandZone.Kitchen, rules.Zone);
        Assert.Equal(1 << 6, rules.KitchenBalls);

        // the incoming player shoots straight at ball 6 from the kitchen: a foul
        var from = InKitchen(Fx.FromMicro(100000));
        Play(rules, balls, from, balls[6].Pos - from, 300);
        Assert.Equal(Foul.Kitchen, rules.LastFoul);
        Assert.Equal(0, rules.Turn);
        Assert.Equal(HandZone.Anywhere, rules.Zone);
    }

    private static void Play(Rules rules, Ball[] balls, FxVec2 cue, FxVec2 dir, int power)
    {
        Assert.True(rules.BallInHand && rules.CanPlace(Table, P, balls, cue));
        balls[Rack.CueBall].Pos = cue;
        var shot = new Shot(FxTrig.Atan2(dir.Y, dir.X), power, 0, 0);
        var sim = new ShotSim(Table, P, balls);
        sim.Strike(shot);
        sim.RunToRest();
        rules.Resolve(Table, P, balls, sim.Events, shot);
    }

    private static EightBallRules Clone(EightBallRules r)
    {
        var m = new Msg();
        m.Capture(Rack.EightBall(Table, P), r);
        var copy = new EightBallRules();
        m.Restore(Rack.EightBall(Table, P), copy);
        return copy;
    }

    [Fact]
    public void The_kitchen_survives_the_wire()
    {
        var (rules, balls) = ScratchOnBreak();
        rules.KitchenBalls = 1 << 4;
        var m = new Msg();
        m.Capture(balls, rules);
        var mirror = new EightBallRules();
        m.Restore(Rack.EightBall(Table, P), mirror);
        Assert.True(mirror.HandInKitchen);
        Assert.Equal(1 << 4, mirror.KitchenBalls);
        Assert.Equal(HandZone.Kitchen, mirror.Zone);
    }

    [Fact]
    public void Old_replays_keep_ball_in_hand_anywhere_after_a_break_scratch()
    {
        var (rules, balls) = ScratchOnBreak(legacy: true);
        Assert.Equal(HandZone.Anywhere, rules.Zone);
        Assert.True(rules.CanPlace(Table, P, balls, Centre));

        Assert.Equal(3, Replay.Read(Replay.Header3 + " 8ball\n").Version);
        Assert.True(Replay.Read(Replay.Header3 + " 8ball\n").NewRules().LegacyHand);
        Assert.Equal(1, Replay.Read(Replay.Header + "\n").Version);
        var fresh = new Replay(GameMode.NineBall);
        string text = fresh.Write();
        Assert.StartsWith(Replay.Header5 + " 9ball", text);
        Replay back = Replay.Read(text);
        Assert.Equal(5, back.Version);
        Assert.Equal(GameMode.NineBall, back.Mode);
        Assert.False(back.NewRules().LegacyHand);
    }

    [Fact]
    public void An_old_replay_with_a_placement_anywhere_after_a_break_scratch_still_plays_back()
    {
        // played under the old rules: break scratch, then the cue ball put in the middle of the table
        var rules = new EightBallRules { LegacyHand = true };
        var balls = Rack.EightBall(Table, P);
        var rep = new Replay(GameMode.EightBall);
        FxVec2 pocket = Table.Pockets[1].Center;
        FxVec2 cue = pocket + new FxVec2(-Fx.FromMicro(120000), Fx.FromMicro(120000));
        Record(rep, rules, balls, cue, pocket - cue, 220);
        Assert.Equal(Foul.Scratch, rules.LastFoul);
        FxVec2 mid = new FxVec2(Fx.FromMicro(-200000), Fx.FromMicro(100000));
        Record(rep, rules, balls, mid, balls[2].Pos - mid, 300);

        string v3 = rep.Write().Replace(Replay.Header5, Replay.Header3);
        Assert.Equal(-1, Replay.Read(v3).Play().mismatch);
        // the same match written as a new replay breaks the head string rule
        Assert.Equal(1, Replay.Read(rep.Write()).Play().mismatch);
    }

    private static void Record(Replay rep, Rules rules, Ball[] balls, FxVec2 cue, FxVec2 dir, int power)
    {
        Assert.True(rules.CanPlace(Table, P, balls, cue));
        balls[Rack.CueBall].Pos = cue;
        var shot = new Shot(FxTrig.Atan2(dir.Y, dir.X), power, 0, 0);
        var sim = new ShotSim(Table, P, balls);
        sim.Strike(shot);
        sim.RunToRest();
        rep.AddShot(rules.Turn, shot, true, cue, sim.Hash());
        rules.Resolve(Table, P, balls, sim.Events, shot);
    }

    [Fact]
    public void Nine_ball_scratch_on_the_break_gives_ball_in_hand_anywhere()
    {
        var rules = new NineBallRules();
        var balls = Rack.NineBall(Table, P);
        Assert.Equal(HandZone.Kitchen, rules.Zone);
        Assert.False(rules.CanPlace(Table, P, balls, Centre));
        rules.Resolve(Table, P, balls, new[] { Hit(1), Rail(1), Rail(2), Rail(3), Rail(4), Pot(balls, 0) });
        Assert.Equal(Foul.Scratch, rules.LastFoul);
        Assert.False(rules.HandInKitchen);
        Assert.Equal(HandZone.Anywhere, rules.Zone);
        Assert.True(rules.CanPlace(Table, P, balls, Centre));
    }

    [Fact]
    public void Pyramid_breaks_from_the_house_and_has_no_ball_in_hand_afterwards()
    {
        TableSpec t = TableSpec.Pyramid();
        PhysicsParams p = PhysicsParams.Pyramid();
        var rules = new PyramidRules();
        var balls = Rack.Pyramid(t, p);
        Assert.True(rules.BallInHand);
        Assert.Equal(HandZone.Kitchen, rules.Zone);
        Fx line = Rules.HeadString(t);
        Assert.True(rules.CanPlace(t, p, balls, balls[Rack.CueBall].Pos));             // the striker's own spot
        Assert.True(rules.CanPlace(t, p, balls, new FxVec2(Fx.FromMicro(200000), line - Fx.FromMicro(100000))));
        Assert.False(rules.CanPlace(t, p, balls, new FxVec2(Fx.Zero, line + Fx.FromMicro(50000))));
        Assert.False(rules.CanPlace(t, p, balls, new FxVec2(Fx.Zero, Fx.Zero)));
        foreach (FxVec2 s in rules.HandSpots(t, p)) Assert.True(s.Y <= line);

        // a foul on the break: the next player plays the balls where they lie, with any ball
        rules.Resolve(t, p, balls, new[] { Hit(1) });
        Assert.NotEqual(Foul.None, rules.LastFoul);
        Assert.False(rules.BallInHand);
        Assert.Equal(HandZone.None, rules.Zone);
        Assert.False(rules.CanPlace(t, p, balls, new FxVec2(Fx.FromMicro(200000), line - Fx.FromMicro(100000))));
        Assert.Null(rules.HandSpots(t, p));
    }

    [Fact]
    public void Snooker_ball_in_hand_is_in_the_d_and_only_after_the_cue_ball_goes_down()
    {
        TableSpec t = TableSpec.Snooker();
        PhysicsParams p = PhysicsParams.Snooker();
        var rules = new SnookerRules();
        var balls = Rack.Snooker(t, p);
        Assert.Equal(HandZone.D, rules.Zone);

        // in-off a red: ball in hand in the D
        rules.Resolve(t, p, balls, new[] { Hit(1), Rail(1), Pot(balls, 0) });
        Assert.Equal(Foul.Scratch, rules.LastFoul);
        Assert.Equal(HandZone.D, rules.Zone);
        Assert.False(rules.CanPlace(t, p, balls, FxVec2.Zero));
        Assert.True(rules.CanPlace(t, p, balls, balls[Rack.CueBall].Pos));

        // a foul that leaves the cue ball on the table: played from where it lies
        Fx baulk = SnookerRules.BaulkY(t);
        balls[Rack.CueBall].Pos = new FxVec2(-Fx.FromMicro(70000), baulk - Fx.FromMicro(60000));
        rules.BallInHand = false;
        rules.Resolve(t, p, balls, new[] { Hit(SnookerRules.Black) });
        Assert.NotEqual(Foul.None, rules.LastFoul);
        Assert.Equal(HandZone.None, rules.Zone);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void The_bot_places_the_cue_ball_only_where_the_rules_allow(int level)
    {
        for (ulong seed = 1; seed <= 6; seed++)
        {
            var (rules, balls) = ScratchOnBreak();
            balls[5].Pos = InKitchen(Fx.FromMicro(250000));
            rules.KitchenBalls = Rules.BallsInKitchen(Table, balls);
            var rng = new Rng(seed);
            BotDecision d = Bot.Choose(Table, P, balls, rules, level, ref rng);
            if (d.PlaceCue)
            {
                Assert.True(rules.CanPlace(Table, P, balls, d.CuePos));
                Assert.True(d.CuePos.Y <= Rules.HeadString(Table));
            }
        }
    }

    [Theory]
    [InlineData(GameMode.EightBall)]
    [InlineData(GameMode.NineBall)]
    [InlineData(GameMode.Pyramid)]
    [InlineData(GameMode.Snooker)]
    public void Bot_matches_only_make_legal_placements(GameMode mode)
    {
        TableSpec t = Games.Table(mode);
        PhysicsParams p = Games.Physics(mode);
        for (ulong seed = 1; seed <= 4; seed++)
        {
            Ball[] balls = Games.Rack(mode, t, p);
            Rules rules = Games.NewRules(mode);
            var rng = new Rng(seed * 7919);
            for (int shots = 0; shots < 120 && rules.Winner < 0; shots++)
            {
                BotDecision d = Bot.Choose(t, p, balls, rules, (int)(seed % 3), ref rng);
                if (d.PlaceCue)
                {
                    Assert.True(rules.BallInHand);
                    Assert.True(rules.CanPlace(t, p, balls, d.CuePos), $"{mode} seed {seed} shot {shots}: {rules.Zone}");
                    balls[Rack.CueBall].Pos = d.CuePos;
                }
                Assert.True(rules.CanStrike(balls, d.Shot.Ball));
                var sim = new ShotSim(t, p, balls);
                sim.Strike(d.Shot);
                sim.RunToRest();
                rules.Resolve(t, p, balls, sim.Events, d.Shot);
            }
        }
    }
}
