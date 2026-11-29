namespace Kiy.Core
{
    /// <summary>Small deterministic random generator (xorshift64*). Same seed, same numbers, everywhere.</summary>
    public struct Rng
    {
        private ulong _s;

        public Rng(ulong seed) { _s = seed == 0 ? 0x9E3779B97F4A7C15UL : seed; }

        public ulong Next()
        {
            _s ^= _s >> 12; _s ^= _s << 25; _s ^= _s >> 27;
            return _s * 2685821657736338717UL;
        }

        /// <summary>Whole number in [min, max].</summary>
        public int Range(int min, int max)
        {
            if (max <= min) return min;
            return min + (int)(Next() % (ulong)(max - min + 1));
        }
    }
}
