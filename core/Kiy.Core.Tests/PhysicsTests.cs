using Kiy.Core;
using Xunit;

public class PhysicsTests
{
    private const int Quarter = FxTrig.FullTurn / 4;
    private static readonly TableSpec Table = TableSpec.Pool9Ft();
    private static readonly PhysicsParams P = PhysicsParams.Pool();

    private static Fx M(double metres) => Fx.FromMicro((long)Math.Round(metres * 1e6));

    /// <summary>Cue ball plus the given object balls; everything else is off the table.</summary>
    private static ShotSim Sim(double cueX, double cueY, params (double x, double y)[] others)
    {
        var balls = new Ball[1 + others.Length];
        for (int i = 0; i < balls.Length; i++) { balls[i].OnTable = true; balls[i].Pocket = -1; }
        balls[0].Pos = new FxVec2(M(cueX), M(cueY));
        for (int i = 0; i < others.Length; i++) balls[i + 1].Pos = new FxVec2(M(others[i].x), M(others[i].y));
        return new ShotSim(Table, P, balls);
    }

    private static double Energy(ShotSim s)
    {
        double e = 0, r = P.BallRadius.ToDouble();
        foreach (var b in s.Balls)
        {
            if (!b.OnTable) continue;
            double vx = b.Vel.X.ToDouble(), vy = b.Vel.Y.ToDouble();
            double wx = b.Wx.ToDouble(), wy = b.Wy.ToDouble(), wz = b.Wz.ToDouble();
            e += 0.5 * (vx * vx + vy * vy) + 0.2 * r * r * (wx * wx + wy * wy + wz * wz);
        }
        return e;
    }

    [Fact]
    public void A_centre_hit_slides_then_rolls_and_stops_where_the_formula_says()
    {
        var s = Sim(0, -1.0);
        double vmax = PhysicsParams.Pool().MaxCueSpeed.ToDouble();
        s.Strike(new Shot(Quarter, 200, 0, 0)); // a fifth of full power, straight up the table
        s.RunToRest();

        double v = vmax * 0.2, g = 9.81, muS = 0.2, muR = 0.011;
        double slide = 12 * v * v / (49 * muS * g);
        double roll = Math.Pow(5 * v / 7, 2) / (2 * muR * g);
        // the ball meets the top cushion before stopping, so compare with a shorter shot instead
        Assert.True(slide + roll > 2.0);

        var s2 = Sim(0, -1.0);
        s2.Strike(new Shot(Quarter, 60, 0, 0)); // 6% of full power
        s2.RunToRest();
        v = vmax * 0.06;
        double expected = 12 * v * v / (49 * muS * g) + Math.Pow(5 * v / 7, 2) / (2 * muR * g);
        Assert.Equal(-1.0 + expected, s2.Balls[0].Pos.Y.ToDouble(), 2);
        Assert.Equal(0.0, s2.Balls[0].Pos.X.ToDouble(), 6);
        Assert.False(s2.AnyMoving);
    }

    // Cue ball and object ball on the diagonal into the top-right corner pocket, so the object
    // ball leaves the table and cannot come back to disturb the cue ball.
    private static ShotSim Diagonal() => Sim(0.1, 0.735, (0.4, 1.035));
    private const int Diag = FxTrig.FullTurn / 8;

    /// <summary>How far the cue ball ended past the point where it met the object ball, along the shot line.</summary>
    private static double PastContact(ShotSim s)
    {
        double c = 0.4 - 2 * P.BallRadius.ToDouble() * Math.Sqrt(0.5); // contact x (and y - 0.635)
        double dx = s.Balls[0].Pos.X.ToDouble() - c, dy = s.Balls[0].Pos.Y.ToDouble() - (c + 0.635);
        return (dx + dy) * Math.Sqrt(0.5);
    }

    [Fact]
    public void Stun_shot_stops_the_cue_ball_and_sends_the_object_ball_on()
    {
        var s = Diagonal();
        s.Strike(new Shot(Diag, 400, 0, -60)); // a touch below centre so it arrives without roll
        s.RunToRest();
        Assert.True(s.Balls[0].OnTable);
        Assert.InRange(PastContact(s), -0.12, 0.12);
        Assert.False(s.Balls[1].OnTable);
        Assert.Contains(s.Events, e => e.Type == SimEventType.BallBall && e.A == 0 && e.B == 1);
    }

    [Fact]
    public void Follow_goes_forward_and_draw_comes_back()
    {
        var follow = Diagonal();
        follow.Strike(new Shot(Diag, 250, 0, 900));
        follow.RunToRest();
        Assert.True(!follow.Balls[0].OnTable || PastContact(follow) > 0.15, "follow should run forward");

        var draw = Diagonal();
        draw.Strike(new Shot(Diag, 400, 0, -900));
        for (int i = 0; i < 400; i++) draw.Step(); // 0.8 s: before it can reach a cushion
        Assert.True(PastContact(draw) < -0.15, "draw should pull back");
    }

    [Fact]
    public void Side_spin_changes_the_rebound_direction_off_a_cushion()
    {
        double SidewaysSpeedAfterCushion(int spin)
        {
            var s = Sim(0, 0.6);
            s.Strike(new Shot(Quarter, 300, spin, 0));
            while (s.Events.Count == 0 && s.Step()) { }
            Assert.Equal(SimEventType.Cushion, s.Events[0].Type);
            Assert.True(s.Balls[0].Vel.Y.Raw < 0, "must come back off the top cushion");
            return s.Balls[0].Vel.X.ToDouble();
        }
        Assert.Equal(0.0, SidewaysSpeedAfterCushion(0), 5);
        Assert.True(SidewaysSpeedAfterCushion(800) > 0.2, "right english should come off to the right");
        Assert.True(SidewaysSpeedAfterCushion(-800) < -0.2, "left english should come off to the left");
    }

    [Fact]
    public void A_straight_shot_pots_the_object_ball_in_the_corner()
    {
        // object ball on the diagonal of the top-right corner, cue ball behind it on the same line
        var s = Sim(0.1, 0.735, (0.4, 1.035));
        s.Strike(new Shot(FxTrig.FullTurn / 8, 400, 0, 0));
        s.RunToRest();
        Assert.False(s.Balls[1].OnTable);
        Assert.Equal(3, s.Balls[1].Pocket);
        Assert.Contains(s.Events, e => e.Type == SimEventType.Pocket && e.A == 1);
    }

    [Fact]
    public void A_ball_sent_into_the_side_pocket_drops()
    {
        var s = Sim(0, 0);
        s.Strike(new Shot(0, 300, 0, 0));
        s.RunToRest();
        Assert.False(s.Balls[0].OnTable);
        Assert.Equal(5, s.Balls[0].Pocket);
    }

    [Fact]
    public void A_cut_shot_sends_the_object_ball_along_the_line_of_centres()
    {
        // half-ball hit: cue ball aimed at the edge of the object ball
        double r = P.BallRadius.ToDouble();
        var s = Sim(r, -0.5, (0, 0));
        s.Strike(new Shot(Quarter, 300, 0, 0));
        for (int i = 0; i < 200 && s.Events.Count == 0; i++) s.Step();
        Assert.NotEmpty(s.Events);
        double vx = s.Balls[1].Vel.X.ToDouble(), vy = s.Balls[1].Vel.Y.ToDouble();
        double angle = Math.Atan2(-vx, vy) * 180 / Math.PI;
        Assert.InRange(angle, 26, 32); // 30 degrees, minus a little throw
    }

    [Fact]
    public void Break_shot_ends_with_every_ball_at_rest_inside_the_table_and_not_overlapping()
    {
        var s = new ShotSim(Table, P, Rack.EightBall(Table, P));
        s.Strike(new Shot(Quarter, 1000, 0, 0));
        double before = Energy(s);
        double last = before;
        while (s.Step())
        {
            double e = Energy(s);
            Assert.True(e <= last * 1.0001 + 1e-9, $"energy grew at step {s.StepCount}: {last} -> {e}");
            last = e;
            Assert.True(s.StepCount < ShotSim.MaxSeconds * P.StepsPerSecond, "never came to rest");
        }

        double r = P.BallRadius.ToDouble(), hx = Table.HalfWidth.ToDouble(), hy = Table.HalfLength.ToDouble();
        int moved = 0;
        for (int i = 0; i < s.Balls.Length; i++)
        {
            var b = s.Balls[i];
            if (!b.OnTable) { moved++; continue; }
            Assert.InRange(b.Pos.X.ToDouble(), -hx + r - 1e-4, hx - r + 1e-4);
            Assert.InRange(b.Pos.Y.ToDouble(), -hy + r - 1e-4, hy - r + 1e-4);
            for (int j = i + 1; j < s.Balls.Length; j++)
            {
                if (!s.Balls[j].OnTable) continue;
                double dx = (b.Pos.X - s.Balls[j].Pos.X).ToDouble(), dy = (b.Pos.Y - s.Balls[j].Pos.Y).ToDouble();
                Assert.True(Math.Sqrt(dx * dx + dy * dy) > 2 * r - 1e-4, $"balls {i} and {j} overlap");
            }
        }
        // a full-power break must scatter the rack
        int scattered = 0;
        var fresh = Rack.EightBall(Table, P);
        for (int i = 1; i < 16; i++)
            if (!s.Balls[i].OnTable || (s.Balls[i].Pos - fresh[i].Pos).Length.ToDouble() > 0.05) scattered++;
        Assert.True(scattered >= 12, $"only {scattered} balls left the rack");
    }

    [Fact]
    public void A_loosened_rack_is_deterministic_never_touches_and_moves_balls_less_than_half_a_millimetre()
    {
        double r = P.BallRadius.ToDouble();
        foreach (bool nine in new[] { false, true })
        {
            System.Func<Ball[]> make = () => nine ? Rack.NineBall(Table, P) : Rack.EightBall(Table, P);
            void loosen(Ball[] x, ref Rng rng) { if (nine) Rack.LoosenNineBall(x, Table, P, ref rng); else Rack.Loosen(x, Table, P, ref rng); }
            for (ulong seed = 1; seed <= 50; seed++)
            {
                var tight = make();
                var a = make(); var rngA = new Rng(seed); loosen(a, ref rngA);
                var b = make(); var rngB = new Rng(seed); loosen(b, ref rngB);
                Assert.True(tight[0].Pos.X == a[0].Pos.X && tight[0].Pos.Y == a[0].Pos.Y); // the cue ball stays where it is
                for (int i = 1; i < a.Length; i++)
                {
                    Assert.True(a[i].Pos.X == b[i].Pos.X && a[i].Pos.Y == b[i].Pos.Y, $"seed {seed}: ball {i} differs");
                    Assert.True((a[i].Pos - tight[i].Pos).Length.ToDouble() < 4e-4, $"ball {i} moved too far");
                    for (int j = i + 1; j < a.Length; j++)
                    {
                        double gap = (a[i].Pos - a[j].Pos).Length.ToDouble() - 2 * r;
                        Assert.True(gap > 1e-6, $"seed {seed}: balls {i} and {j} touch (gap {gap})");
                    }
                }
            }
        }
    }

    [Fact]
    public void The_same_shot_always_gives_the_same_hash()
    {
        ulong Run()
        {
            var s = new ShotSim(Table, P, Rack.EightBall(Table, P));
            s.Strike(new Shot(Quarter + 1234, 930, 150, -200));
            s.RunToRest();
            return s.Hash();
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void Golden_shots_reproduce_exactly()
    {
        string path = Golden.FindFile();
        var lines = File.ReadAllLines(path).Where(l => l.Length > 0 && l[0] != '#').ToArray();
        Assert.NotEmpty(lines);
        foreach (string line in lines)
        {
            var g = Golden.Parse(line);
            Assert.True(Golden.Run(g.shot) == g.hash, $"golden shot changed: {line}");
        }
    }
}
