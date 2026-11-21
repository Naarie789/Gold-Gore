namespace GoldAndGore.Core
{
    /// <summary>
    /// Abstraction over random number generation so combat critical rolls,
    /// roulette gambling, and wave generation can be deterministically seeded and tested.
    /// </summary>
    public interface IRandomSource
    {
        /// <summary>
        /// Returns a random float in [0f, 1f).
        /// </summary>
        float NextFloat01();

        /// <summary>
        /// Returns a random float in [minInclusive, maxInclusive].
        /// </summary>
        float Range(float minInclusive, float maxInclusive);

        /// <summary>
        /// Returns a random integer in [minInclusive, maxExclusive).
        /// </summary>
        int Range(int minInclusive, int maxExclusive);
    }
}
