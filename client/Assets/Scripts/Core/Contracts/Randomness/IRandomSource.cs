namespace MiniGameKit.Core
{
    /// <summary>Provides injectable random values without exposing an engine-specific generator.</summary>
    public interface IRandomSource
    {
        /// <summary>Returns a floating-point value in the inclusive range [0, 1].</summary>
        float Value { get; }

        /// <summary>Returns an integer in [minInclusive, maxExclusive).</summary>
        int Range(int minInclusive, int maxExclusive);

        /// <summary>Returns a floating-point value in the inclusive range [minInclusive, maxInclusive].</summary>
        float Range(float minInclusive, float maxInclusive);
    }
}
