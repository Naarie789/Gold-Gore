using System;

namespace GoldAndGore.Core
{
    /// <summary>
    /// Deterministic <see cref="IRandomSource"/> backed by <see cref="System.Random"/>.
    /// </summary>
    public sealed class SystemRandomSource : IRandomSource
    {
        private readonly Random _random;

        public SystemRandomSource()
        {
            _random = new Random();
        }

        public SystemRandomSource(int seed)
        {
            _random = new Random(seed);
        }

        public float NextFloat01()
        {
            return (float)_random.NextDouble();
        }

        public float Range(float minInclusive, float maxInclusive)
        {
            if (maxInclusive <= minInclusive)
            {
                return minInclusive;
            }

            double t = _random.NextDouble();
            return (float)(minInclusive + (t * (maxInclusive - minInclusive)));
        }

        public int Range(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
            {
                return minInclusive;
            }

            return _random.Next(minInclusive, maxExclusive);
        }
    }
}
