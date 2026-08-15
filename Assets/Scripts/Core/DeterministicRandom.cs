using System;

namespace OneBack.Core
{
    /// <summary>
    /// A fully specified pseudo-random generator, vendored deliberately.
    ///
    /// System.Random is NOT used for sequence generation: its algorithm is documented as
    /// implementation-defined and it already changed between .NET Framework and .NET Core.
    /// Unity's migration to CoreCLR would silently change every schedule ever generated,
    /// breaking the spec's requirement that a logged seed replays a session exactly for
    /// clinical audit. This class pins the algorithm so a seed means the same thing forever.
    ///
    /// xorshift32 with the (13, 17, 5) triple. Seeds are passed through the lowbias32
    /// finalizer so that adjacent and sign-flipped seeds diverge immediately.
    /// </summary>
    public sealed class DeterministicRandom
    {
        private uint _state;

        public DeterministicRandom(int seed)
        {
            uint s = unchecked((uint)seed);
            s ^= s >> 16; s = unchecked(s * 0x7FEB352Du);
            s ^= s >> 15; s = unchecked(s * 0x846CA68Bu);
            s ^= s >> 16;
            _state = s == 0u ? 0x9E3779B9u : s;   // xorshift is degenerate at zero
        }

        private uint NextUInt()
        {
            uint x = _state;
            x ^= x << 13;
            x ^= x >> 17;
            x ^= x << 5;
            _state = x;
            return x;
        }

        /// <summary>Uniform in [0, exclusiveMax). Rejection-sampled, so there is no modulo bias.</summary>
        public int Next(int exclusiveMax)
        {
            if (exclusiveMax <= 0)
                throw new ArgumentOutOfRangeException(nameof(exclusiveMax));

            uint bound = (uint)exclusiveMax;
            uint threshold = (uint)(((ulong)uint.MaxValue + 1UL) % bound);   // 2^32 mod bound

            uint r;
            do { r = NextUInt(); } while (r < threshold);
            return (int)(r % bound);
        }
    }
}
