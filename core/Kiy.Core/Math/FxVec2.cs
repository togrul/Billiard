namespace Kiy.Core
{
    public struct FxVec2
    {
        public Fx X, Y;

        public FxVec2(Fx x, Fx y) { X = x; Y = y; }

        public static readonly FxVec2 Zero = new FxVec2(Fx.Zero, Fx.Zero);

        public static FxVec2 operator +(FxVec2 a, FxVec2 b) { return new FxVec2(a.X + b.X, a.Y + b.Y); }
        public static FxVec2 operator -(FxVec2 a, FxVec2 b) { return new FxVec2(a.X - b.X, a.Y - b.Y); }
        public static FxVec2 operator -(FxVec2 a) { return new FxVec2(-a.X, -a.Y); }
        public static FxVec2 operator *(FxVec2 a, Fx s) { return new FxVec2(a.X * s, a.Y * s); }

        public static Fx Dot(FxVec2 a, FxVec2 b) { return a.X * b.X + a.Y * b.Y; }

        public Fx LengthSq { get { return X * X + Y * Y; } }
        public Fx Length { get { return Fx.Sqrt(X * X + Y * Y); } }
        public bool IsZero { get { return X.Raw == 0 && Y.Raw == 0; } }

        /// <summary>Unit vector, or zero when the vector is zero.</summary>
        public FxVec2 Normalized()
        {
            Fx len = Length;
            if (len.Raw == 0) return Zero;
            return new FxVec2(X / len, Y / len);
        }
    }
}
