using System.IO;
using Kiy.Core;
using Xunit;

/// <summary>9-ball and free pyramid: racks, rules, the narrow pyramid pockets, bots and replays.</summary>
public class GameModesTests
{
    private static SimEvent Hit(int a, int b) => new SimEvent { Type = SimEventType.BallBall, A = a, B = b };
    private static SimEvent Rail(int ball) => new SimEvent { Type = SimEventType.Cushion, A = ball, B = -1 };

    private static SimEvent Pot(Ball[] balls, int ball)
    {
        balls[ball].OnTable = false;
        balls[ball].Pocket = 0;
        return new SimEvent { Type = SimEventType.Pocket, A = ball, B = 0 };
    }

    // ---------------------------------------------------------------- 9-ball

    private static (NineBallRules rules, Ball[] balls, TableSpec t, PhysicsParams p) NineAfterBreak()
    {
        TableSpec t = Games.Table(GameMode.NineBall);
        PhysicsParams p = Games.Physics(GameMode.NineBall);
        var balls = Games.Rack(GameMode.NineBall, t, p);
        var rules = (NineBallRules)Games.NewRules(GameMode.NineBall);
        rules.Resolve(t, p, balls, new[] { Hit(0, 1), Rail(1) });   // dry break: turn passes
        return (rules, balls, t, p);
    }

    [Fact]
    public void Nine_ball_racks_ten_balls_with_the_one_in_front_and_the_nine_in_the_middle()
    {
        TableSpec t = TableSpec.Game();
        Ball[] balls = Rack.NineBall(t, PhysicsParams.Pool());
        Assert.Equal(10, balls.Length);
        Fx foot = new Fx(t.HalfLength.Raw / 2);
        Assert.Equal(foot.Raw, balls[1].Pos.Y.Raw);
        Assert.Equal(0, balls[1].Pos.X.Raw);
        Assert.Equal(0, balls[9].Pos.X.Raw);
        Assert.True(balls[9].Pos.Y > balls[1].Pos.Y);
        Assert.True(balls[8].Pos.Y > balls[9].Pos.Y);   // the back of the diamond
    }

    [Fact]
    public void Nine_ball_hitting_a_higher_ball_first_is_a_foul_with_ball_in_hand()
    {
        var (rules, balls, t, p) = NineAfterBreak();
        Assert.Equal(1, rules.Turn);
        rules.Resolve(t, p, balls, new[] { Hit(0, 4), Rail(4) });
        Assert.Equal(Foul.WrongBall, rules.LastFoul);
        Assert.True(rules.BallInHand);
        Assert.Equal(0, rules.Turn);
    }

    [Fact]
    public void Nine_ball_any_ball_potted_after_hitting_the_lowest_keeps_the_turn()
    {
        var (rules, balls, t, p) = NineAfterBreak();
        rules.Resolve(t, p, balls, new[] { Hit(0, 1), Hit(1, 6), Pot(balls, 6) });
        Assert.Equal(Foul.None, rules.LastFoul);
        Assert.Equal(1, rules.Turn);
        Assert.True(rules.LastShotKeptTurn);
    }

    [Fact]
    public void Nine_ball_a_legal_combination_on_the_nine_wins()
    {
        var (rules, balls, t, p) = NineAfterBreak();
        rules.Resolve(t, p, balls, new[] { Hit(0, 1), Hit(1, 9), Pot(balls, 9) });
        Assert.Equal(1, rules.Winner);
    }

    [Fact]
    public void Nine_ball_the_nine_potted_on_a_foul_comes_back()
    {
        var (rules, balls, t, p) = NineAfterBreak();
        rules.Resolve(t, p, balls, new[] { Hit(0, 5), Hit(5, 9), Pot(balls, 9) });
        Assert.Equal(-1, rules.Winner);
        Assert.True(balls[9].OnTable);
        Assert.True(rules.BallInHand);
    }

    // ---------------------------------------------------------------- free pyramid

    private static (PyramidRules rules, Ball[] balls, TableSpec t, PhysicsParams p) Pyramid()
    {
        TableSpec t = Games.Table(GameMode.Pyramid);
        PhysicsParams p = Games.Physics(GameMode.Pyramid);
        return ((PyramidRules)Games.NewRules(GameMode.Pyramid), Games.Rack(GameMode.Pyramid, t, p), t, p);
    }

    [Fact]
    public void Pyramid_breaks_with_the_striker_and_then_any_ball_may_be_struck()
    {
        var (rules, balls, t, p) = Pyramid();
        Assert.Equal(16, balls.Length);
        Assert.True(rules.CanStrike(balls, 0));
        Assert.False(rules.CanStrike(balls, 5));
        rules.Resolve(t, p, balls, new[] { Hit(0, 1), Rail(3) });
        Assert.True(rules.CanStrike(balls, 5));
        Assert.False(rules.BallInHand);
    }

    [Fact]
    public void Pyramid_every_ball_dropped_on_a_legal_shot_is_a_point_the_struck_one_too()
    {
        var (rules, balls, t, p) = Pyramid();
        rules.Resolve(t, p, balls, new[] { Hit(0, 1), Rail(3) });   // break, turn passes
        rules.Resolve(t, p, balls, new[] { Hit(7, 4), Pot(balls, 4), Pot(balls, 7) }, 7);
        Assert.Equal(2, rules.Score[1]);
        Assert.Equal(1, rules.Turn);
        Assert.True(rules.LastShotKeptTurn);
    }

    [Fact]
    public void Pyramid_a_foul_returns_the_shots_balls_and_costs_a_point()
    {
        var (rules, balls, t, p) = Pyramid();
        rules.Resolve(t, p, balls, new[] { Hit(0, 1), Rail(3) });
        rules.Resolve(t, p, balls, new[] { Hit(2, 3), Pot(balls, 3) }, 2);   // seat 1: one point
        rules.Resolve(t, p, balls, new[] { Hit(5, 6), Rail(6) }, 5);          // seat 1 misses: seat 0
        rules.Resolve(t, p, balls, new[] { Hit(5, 6), Rail(6) }, 5);          // seat 0 misses: seat 1
        int onTable = 0;
        for (int i = 0; i < balls.Length; i++) if (balls[i].OnTable) onTable++;
        Assert.Equal(15, onTable);
        rules.Resolve(t, p, balls, new[] { Pot(balls, 9) }, 9);              // seat 1: no contact, a foul
        Assert.Equal(Foul.NoHit, rules.LastFoul);
        Assert.Equal(0, rules.Score[1]);
        Assert.True(balls[9].OnTable);
        Assert.Equal(16, Count(balls));
        Assert.Equal(0, rules.Turn);
    }

    private static int Count(Ball[] balls) { int n = 0; foreach (Ball b in balls) if (b.OnTable) n++; return n; }

    [Fact]
    public void Pyramid_eight_points_win()
    {
        var (rules, balls, t, p) = Pyramid();
        rules.Resolve(t, p, balls, new[] { Hit(0, 1), Rail(3) });
        rules.Score[1] = 7;
        rules.Resolve(t, p, balls, new[] { Hit(2, 3), Pot(balls, 3) }, 2);
        Assert.Equal(1, rules.Winner);
    }

    [Fact]
    public void The_narrow_pyramid_pockets_still_take_a_straight_ball()
    {
        TableSpec t = TableSpec.Pyramid();
        PhysicsParams p = PhysicsParams.Pyramid();
        // into the top right corner along the diagonal
        var balls = new Ball[1];
        balls[0].OnTable = true; balls[0].Pocket = -1;
        balls[0].Pos = new FxVec2(t.HalfWidth - Fx.FromMicro(250000), t.HalfLength - Fx.FromMicro(250000));
        var sim = new ShotSim(t, p, balls);
        sim.Strike(new Shot(FxTrig.FullTurn / 8, 300, 0, 0));
        sim.RunToRest();
        Assert.False(balls[0].OnTable);
        // into the right side pocket, straight across
        balls[0] = new Ball { OnTable = true, Pocket = -1, Pos = new FxVec2(t.HalfWidth - Fx.FromMicro(300000), Fx.Zero) };
        sim = new ShotSim(t, p, balls);
        sim.Strike(new Shot(0, 300, 0, 0));
        sim.RunToRest();
        Assert.False(balls[0].OnTable);
    }

    [Fact]
    public void Pyramid_pockets_refuse_a_ball_that_comes_in_wide()
    {
        TableSpec t = TableSpec.Pyramid();
        PhysicsParams p = PhysicsParams.Pyramid();
        var balls = new Ball[1];
        // along the long cushion, a ball's width off it, into the corner: the jaw turns it away
        balls[0] = new Ball { OnTable = true, Pocket = -1, Pos = new FxVec2(t.HalfWidth - Fx.FromMicro(110000), Fx.Zero) };
        var sim = new ShotSim(t, p, balls);
        sim.Strike(new Shot(FxTrig.FullTurn / 4, 350, 0, 0));
        sim.RunToRest();
        Assert.True(balls[0].OnTable);
    }

    [Fact]
    public void The_compiled_pyramid_constants_match_shared_physics_json()
    {
        string dir = Directory.GetCurrentDirectory(), file = null;
        for (int i = 0; i < 10 && dir != null && file == null; i++)
        {
            string c = Path.Combine(dir, "shared", "config", "physics.json");
            if (File.Exists(c)) file = c;
            dir = Path.GetDirectoryName(dir);
        }
        Assert.NotNull(file);
        Assert.True(PhysicsParams.FromJson(File.ReadAllText(file), "pyramid").SameAs(PhysicsParams.Pyramid()));
    }

    // ---------------------------------------------------------------- bots and replays

    [Theory]
    [InlineData(GameMode.NineBall, 3UL)]
    [InlineData(GameMode.NineBall, 11UL)]
    [InlineData(GameMode.Pyramid, 5UL)]
    [InlineData(GameMode.Pyramid, 13UL)]
    public void Bots_finish_a_game(GameMode mode, ulong seed)
    {
        var (winner, shots, _) = BotMatch.Play(2, 1, seed, 600, mode);
        Assert.InRange(winner, 0, 1);
        Assert.True(shots > 1);
    }

    [Theory]
    [InlineData(GameMode.NineBall, 21UL)]
    [InlineData(GameMode.Pyramid, 22UL)]
    public void A_replay_of_another_game_reads_back_and_plays_to_the_same_winner(GameMode mode, ulong seed)
    {
        TableSpec t = Games.Table(mode);
        PhysicsParams p = Games.Physics(mode);
        Ball[] balls = Games.Rack(mode, t, p);
        Rules rules = Games.NewRules(mode);
        var rng = new Rng(seed);
        var replay = new Replay(mode);
        for (int n = 0; rules.Winner < 0 && n < 600; n++)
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
        Assert.StartsWith(Replay.Header2 + " " + Games.Name(mode), text);
        Replay back = Replay.Read(text);
        Assert.Equal(mode, back.Mode);
        Assert.Equal(text, back.Write());
        Assert.Equal((rules.Winner, -1), back.Play());
    }
}
