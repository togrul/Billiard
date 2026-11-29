using Kiy.Core;
using Xunit;

public class FxTests
{
    private static Fx F(double v) => new Fx((long)Math.Round(v * Fx.OneRaw));

    [Fact]
    public void Multiply_and_divide_match_double()
    {
        var rng = new Random(12345);
        for (int i = 0; i < 20000; i++)
        {
            double a = (rng.NextDouble() - 0.5) * Math.Pow(10, rng.Next(-4, 4));
            double b = (rng.NextDouble() - 0.5) * Math.Pow(10, rng.Next(-4, 4));
            a = F(a).ToDouble(); b = F(b).ToDouble(); // compare against what the fixed-point inputs really hold
            Assert.True(Math.Abs(a * b - (F(a) * F(b)).ToDouble()) < 1e-9, $"{a}*{b}");
            if (Math.Abs(b) > 1e-3)
            {
                double q = a / b;
                Assert.True(Math.Abs(q - (F(a) / F(b)).ToDouble()) <= 1e-6 * Math.Max(1, Math.Abs(q)), $"{a}/{b}");
            }
        }
    }

    [Fact]
    public void Sqrt_matches_double()
    {
        var rng = new Random(7);
        for (int i = 0; i < 20000; i++)
        {
            double a = F(rng.NextDouble() * Math.Pow(10, rng.Next(-8, 6))).ToDouble();
            Assert.True(Math.Abs(Math.Sqrt(a) - Fx.Sqrt(F(a)).ToDouble()) < 1e-9 * Math.Max(1, Math.Sqrt(a)) + 1e-9, $"sqrt({a})");
        }
        Assert.Equal(Fx.Zero, Fx.Sqrt(Fx.Zero));
        Assert.Equal(Fx.FromInt(3), Fx.Sqrt(Fx.FromInt(9)));
    }

    [Fact]
    public void Direction_matches_sin_cos_over_the_whole_circle()
    {
        for (int a = -FxTrig.FullTurn; a < 2 * FxTrig.FullTurn; a += 4099)
        {
            double rad = a * (2 * Math.PI / FxTrig.FullTurn);
            FxVec2 d = FxTrig.Direction(a);
            Assert.True(Math.Abs(Math.Cos(rad) - d.X.ToDouble()) < 5e-9 && Math.Abs(Math.Sin(rad) - d.Y.ToDouble()) < 5e-9, $"angle {a}");
        }
    }

    [Fact]
    public void FromMicro_is_exact_for_whole_numbers()
    {
        Assert.Equal(Fx.FromInt(2), Fx.FromMicro(2000000));
        Assert.Equal(0.028575, Fx.FromMicro(28575).ToDouble(), 9);
    }
}
