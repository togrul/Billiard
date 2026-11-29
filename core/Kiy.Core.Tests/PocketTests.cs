using Kiy.Core;
using Xunit;

/// <summary>
/// Pockets: a ball over the hole needs time to fall, and the back wall throws a ball that has not sunk yet back out.
/// So a pocket is a bigger target for a slow ball than for a fast one, and smaller still at an angle
/// (Alciatore/Jewett, "slower speed, bigger pockets"); side pockets feel it most.
/// </summary>
public class PocketTests
{
    private static readonly TableSpec T = Games.Table(GameMode.EightBall);
    private static readonly PhysicsParams P = Games.Physics(GameMode.EightBall);

    /// <summary>
    /// Width (mm) of the band of parallel lines along which a rolling ball drops on this visit to the pocket: aimed from
    /// 0.5 m out at `entry` degrees to the pocket's axis, moved sideways 1 mm at a time.
    /// </summary>
    private static int EffectiveWidth(bool corner, double entry, double speed)
    {
        double R = P.BallRadius.ToDouble(), hx = T.HalfWidth.ToDouble(), hy = T.HalfLength.ToDouble();
        double mx = corner ? hx - 0.041 : hx, my = corner ? hy - 0.041 : 0;
        double dir = ((corner ? 45 : 0) + entry) * Math.PI / 180, dx = Math.Cos(dir), dy = Math.Sin(dir);
        int made = 0;
        for (int mm = -80; mm <= 80; mm++)
        {
            double off = mm / 1000.0, sx = mx - dx * 0.5 - dy * off, sy = my - dy * 0.5 + dx * off;
            if (Math.Abs(sx) > hx - R || Math.Abs(sy) > hy - R) continue;
            var balls = new Ball[1];
            balls[0].OnTable = true; balls[0].Pocket = -1;
            balls[0].Pos = new FxVec2(Fx.FromMicro((long)(sx * 1e6)), Fx.FromMicro((long)(sy * 1e6)));
            balls[0].Vel = new FxVec2(Fx.FromMicro((long)(dx * speed * 1e6)), Fx.FromMicro((long)(dy * speed * 1e6)));
            balls[0].Wx = -(balls[0].Vel.Y / P.BallRadius); balls[0].Wy = balls[0].Vel.X / P.BallRadius;
            var sim = new ShotSim(T, P, balls);
            bool near = false;
            while (sim.Step())
            {
                double bx = sim.Balls[0].Pos.X.ToDouble(), by = sim.Balls[0].Pos.Y.ToDouble();
                double d = Math.Sqrt((bx - mx) * (bx - mx) + (by - my) * (by - my));
                if (d < 0.1) near = true;
                else if (near && d > 0.15 && Math.Abs(bx) < hx && Math.Abs(by) < hy) break;   // thrown back out
            }
            if (!sim.Balls[0].OnTable) made++;
        }
        return made;
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(20.0)]
    [InlineData(40.0)]
    public void A_side_pocket_takes_a_slow_ball_more_easily_than_a_fast_one(double entry)
    {
        int slow = EffectiveWidth(false, entry, 0.6), firm = EffectiveWidth(false, entry, 1.5), fast = EffectiveWidth(false, entry, 3.0);
        Assert.True(slow >= firm && firm > fast, $"side {entry} deg: {slow} / {firm} / {fast} mm");
        Assert.True(slow - fast >= 15, $"side {entry} deg: slow {slow} mm, fast {fast} mm");
    }

    [Fact]
    public void A_side_pocket_is_smaller_at_an_angle_and_most_of_all_for_a_fast_ball()
    {
        Assert.True(EffectiveWidth(false, 40, 0.6) < EffectiveWidth(false, 0, 0.6));
        Assert.True(EffectiveWidth(false, 40, 3.0) < EffectiveWidth(false, 20, 3.0));
        Assert.True(EffectiveWidth(false, 20, 3.0) < EffectiveWidth(false, 0, 3.0));
    }

    [Fact]
    public void A_corner_pocket_still_takes_a_firm_straight_ball()
    {
        // straight in, a corner barely cares about speed (about 2.6 in either way); a slow one is never smaller
        int slow = EffectiveWidth(true, 0, 0.6), fast = EffectiveWidth(true, 0, 3.0);
        Assert.InRange(slow, 60, 80);
        Assert.InRange(fast, 55, slow);
    }

    [Fact]
    public void The_cue_ball_rarely_scratches_on_an_accurate_break()
    {
        // full-power 8-ball breaks from the head spot on the server's loose racks, aim within +-0.15 degrees (a
        // professional's accuracy); pros scratch on 7.6% of breaks (Billiards Digest, Aug 2016)
        var random = new Random(3);
        var seeds = new Rng(424242);
        int noise = (int)(0.15 / 360 * FxTrig.FullTurn), n = 150, scratches = 0, potted = 0;
        for (int i = 0; i < n; i++)
        {
            Ball[] balls = Games.Rack(GameMode.EightBall, T, P, Games.NewRackSeed(ref seeds));
            FxVec2 to = balls[1].Pos - balls[0].Pos;
            var sim = new ShotSim(T, P, balls);
            sim.Strike(new Shot(FxTrig.Atan2(to.Y, to.X) + random.Next(-noise, noise + 1), random.Next(850, 1001), 0, random.Next(-50, 51)));
            sim.RunToRest();
            if (!sim.Balls[0].OnTable) scratches++;
            for (int b = 1; b < balls.Length; b++) if (!sim.Balls[b].OnTable) potted++;
        }
        Assert.True(scratches <= n * 10 / 100, $"cue ball scratched on {scratches} of {n} breaks");
        Assert.InRange(potted / (double)n, 0.6, 1.4);
    }
}
