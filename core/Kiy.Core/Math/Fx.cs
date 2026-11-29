using System;

namespace Kiy.Core
{
    /// <summary>
    /// Signed Q31.32 fixed-point number. All game physics uses this instead of float/double,
    /// so the server (x64) and every phone (ARM64) compute bit-identical results.
    /// Arithmetic wraps on overflow; physical values stay far inside the ±2^31 range.
    /// </summary>
    public readonly struct Fx : IEquatable<Fx>, IComparable<Fx>
    {
        public const int FracBits = 32;
        public const long OneRaw = 1L << FracBits;

        public readonly long Raw;

        public Fx(long raw) { Raw = raw; }

        public static readonly Fx Zero = new Fx(0);
        public static readonly Fx One = new Fx(OneRaw);
        public static readonly Fx Half = new Fx(OneRaw >> 1);
        public static readonly Fx Two = new Fx(OneRaw << 1);

        public static Fx FromInt(int v) { return new Fx((long)v << FracBits); }

        /// <summary>num/den, exact to the last bit. |num| must be below 2^31.</summary>
        public static Fx FromRatio(long num, long den) { return new Fx((num << FracBits) / den); }

        /// <summary>Millionths: FromMicro(28575) is 0.028575.</summary>
        public static Fx FromMicro(long micro) { return FromRatio(micro, 1000000); }

        /// <summary>For display only (rendering, logs). Never feed the result back into the simulation.</summary>
        public float ToFloat() { return (float)(Raw / (double)OneRaw); }
        public double ToDouble() { return Raw / (double)OneRaw; }

        public static Fx operator +(Fx a, Fx b) { return new Fx(a.Raw + b.Raw); }
        public static Fx operator -(Fx a, Fx b) { return new Fx(a.Raw - b.Raw); }
        public static Fx operator -(Fx a) { return new Fx(-a.Raw); }

        public static Fx operator *(Fx a, Fx b)
        {
            long x = a.Raw, y = b.Raw;
            ulong xlo = (ulong)(x & 0xFFFFFFFFL);
            long xhi = x >> FracBits;
            ulong ylo = (ulong)(y & 0xFFFFFFFFL);
            long yhi = y >> FracBits;

            ulong lolo = xlo * ylo;
            long lohi = (long)xlo * yhi;
            long hilo = xhi * (long)ylo;
            long hihi = xhi * yhi;

            return new Fx((long)(lolo >> FracBits) + lohi + hilo + (hihi << FracBits));
        }

        public static Fx operator /(Fx a, Fx b)
        {
            long x = a.Raw, y = b.Raw;
            if (y == 0) throw new DivideByZeroException();

            ulong remainder = (ulong)(x >= 0 ? x : -x);
            ulong divider = (ulong)(y >= 0 ? y : -y);
            ulong quotient = 0UL;
            int bitPos = FracBits + 1;

            while ((divider & 0xF) == 0 && bitPos >= 4)
            {
                divider >>= 4;
                bitPos -= 4;
            }

            while (remainder != 0 && bitPos >= 0)
            {
                int shift = LeadingZeros(remainder);
                if (shift > bitPos) shift = bitPos;
                remainder <<= shift;
                bitPos -= shift;

                ulong div = remainder / divider;
                remainder %= divider;
                quotient += div << bitPos;

                remainder <<= 1;
                --bitPos;
            }

            long result = (long)((quotient + 1) >> 1);
            if (((x ^ y) & long.MinValue) != 0) result = -result;
            return new Fx(result);
        }

        public static bool operator ==(Fx a, Fx b) { return a.Raw == b.Raw; }
        public static bool operator !=(Fx a, Fx b) { return a.Raw != b.Raw; }
        public static bool operator <(Fx a, Fx b) { return a.Raw < b.Raw; }
        public static bool operator >(Fx a, Fx b) { return a.Raw > b.Raw; }
        public static bool operator <=(Fx a, Fx b) { return a.Raw <= b.Raw; }
        public static bool operator >=(Fx a, Fx b) { return a.Raw >= b.Raw; }

        public static Fx Abs(Fx a) { return a.Raw < 0 ? new Fx(-a.Raw) : a; }
        public static Fx Min(Fx a, Fx b) { return a.Raw < b.Raw ? a : b; }
        public static Fx Max(Fx a, Fx b) { return a.Raw > b.Raw ? a : b; }

        public static Fx Sqrt(Fx a)
        {
            if (a.Raw <= 0) return Zero;
            // Integer square root gives 16 fractional bits; Newton steps fill in the rest.
            Fx s = new Fx((long)ISqrt((ulong)a.Raw) << (FracBits / 2));
            s = new Fx((s.Raw + (a / s).Raw) >> 1);
            s = new Fx((s.Raw + (a / s).Raw) >> 1);
            s = new Fx((s.Raw + (a / s).Raw) >> 1);
            return s;
        }

        private static ulong ISqrt(ulong n)
        {
            ulong res = 0, bit = 1UL << 62;
            while (bit > n) bit >>= 2;
            while (bit != 0)
            {
                if (n >= res + bit)
                {
                    n -= res + bit;
                    res = (res >> 1) + bit;
                }
                else res >>= 1;
                bit >>= 2;
            }
            return res;
        }

        private static int LeadingZeros(ulong x)
        {
            int n = 0;
            while ((x & 0xF000000000000000UL) == 0) { n += 4; x <<= 4; }
            while ((x & 0x8000000000000000UL) == 0) { n += 1; x <<= 1; }
            return n;
        }

        public bool Equals(Fx other) { return Raw == other.Raw; }
        public override bool Equals(object obj) { return obj is Fx && ((Fx)obj).Raw == Raw; }
        public override int GetHashCode() { return Raw.GetHashCode(); }
        public int CompareTo(Fx other) { return Raw.CompareTo(other.Raw); }
        public override string ToString() { return ToDouble().ToString("0.######", System.Globalization.CultureInfo.InvariantCulture); }
    }
}
