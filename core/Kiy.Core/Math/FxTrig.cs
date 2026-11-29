namespace Kiy.Core
{
    /// <summary>
    /// Angles are integers: a full turn is <see cref="FullTurn"/> units (about 0.00002 degrees each).
    /// The aim angle travels over the network as this integer, so both sides start from the same number.
    /// </summary>
    public static class FxTrig
    {
        public const int FullTurn = 1 << 24;
        private const int QuarterBits = 22;
        private const int QuarterMask = (1 << QuarterBits) - 1;
        private const long HalfPiRaw = 6746518852L; // pi/2 in Q31.32

        private static readonly Fx I6 = Fx.FromRatio(1, 6), I20 = Fx.FromRatio(1, 20), I42 = Fx.FromRatio(1, 42),
            I72 = Fx.FromRatio(1, 72), I110 = Fx.FromRatio(1, 110), I156 = Fx.FromRatio(1, 156), I210 = Fx.FromRatio(1, 210);
        private static readonly Fx I2 = Fx.FromRatio(1, 2), I12 = Fx.FromRatio(1, 12), I30 = Fx.FromRatio(1, 30),
            I56 = Fx.FromRatio(1, 56), I90 = Fx.FromRatio(1, 90), I132 = Fx.FromRatio(1, 132), I182 = Fx.FromRatio(1, 182);

        /// <summary>Direction of an angle: 0 points along +X, a quarter turn along +Y.</summary>
        public static FxVec2 Direction(int angle)
        {
            int a = angle & (FullTurn - 1);
            int quadrant = a >> QuarterBits;
            Fx x = new Fx(((long)(a & QuarterMask) * HalfPiRaw) >> QuarterBits);
            Fx s = SinSmall(x), c = CosSmall(x);
            switch (quadrant)
            {
                case 0: return new FxVec2(c, s);
                case 1: return new FxVec2(-s, c);
                case 2: return new FxVec2(-c, -s);
                default: return new FxVec2(s, -c);
            }
        }

        /// <summary>Angle of the vector (x, y) in angle units, 0 for the zero vector.</summary>
        public static int Atan2(Fx y, Fx x)
        {
            if (x.Raw == 0 && y.Raw == 0) return 0;
            int quadrant = x.Raw > 0 && y.Raw >= 0 ? 0 : (x.Raw <= 0 && y.Raw > 0 ? 1 : (x.Raw < 0 ? 2 : 3));
            int start = quadrant << QuarterBits, lo = 0, hi = 1 << QuarterBits;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) >> 1;
                FxVec2 d = Direction(start + mid);
                if ((d.X * y - d.Y * x).Raw >= 0) lo = mid; else hi = mid;
            }
            return start + lo;
        }

        // Taylor series in nested form, x in [0, pi/2].
        private static Fx SinSmall(Fx x)
        {
            Fx x2 = x * x, one = Fx.One;
            Fx r = one - x2 * I210;
            r = one - x2 * I156 * r;
            r = one - x2 * I110 * r;
            r = one - x2 * I72 * r;
            r = one - x2 * I42 * r;
            r = one - x2 * I20 * r;
            r = one - x2 * I6 * r;
            return x * r;
        }

        private static Fx CosSmall(Fx x)
        {
            Fx x2 = x * x, one = Fx.One;
            Fx r = one - x2 * I182;
            r = one - x2 * I132 * r;
            r = one - x2 * I90 * r;
            r = one - x2 * I56 * r;
            r = one - x2 * I30 * r;
            r = one - x2 * I12 * r;
            r = one - x2 * I2 * r;
            return r;
        }
    }
}
