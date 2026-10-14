namespace MiniGameKit.Core
{
    /// <summary>
    /// Provides an engine-independent deterministic stream owned by one runtime scope.
    /// </summary>
    public sealed class SeededRandomSource : IRandomSource
    {
        private uint state;

        public SeededRandomSource(int seed)
        {
            state = unchecked((uint)seed);
            if (state == 0u)
            {
                state = 0x6D2B79F5u;
            }
        }

        /// <inheritdoc />
        public float Value => (NextUInt() >> 8) * (1f / 16777215f);

        /// <inheritdoc />
        public int Range(int minInclusive, int maxExclusive)
        {
            long width = (long)maxExclusive - minInclusive;
            if (width <= 0L)
            {
                return minInclusive;
            }

            uint span = (uint)width;
            uint rejectionThreshold = unchecked(0u - span) % span;
            uint sample;
            do
            {
                sample = NextUInt();
            }
            while (sample < rejectionThreshold);

            return (int)((long)minInclusive + sample % span);
        }

        /// <inheritdoc />
        public float Range(float minInclusive, float maxInclusive)
        {
            return minInclusive + (maxInclusive - minInclusive) * Value;
        }

        private uint NextUInt()
        {
            uint value = state;
            value ^= value << 13;
            value ^= value >> 17;
            value ^= value << 5;
            state = value;
            return value;
        }
    }
}
