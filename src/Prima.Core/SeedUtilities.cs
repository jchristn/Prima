namespace Prima.Core
{
    /// <summary>
    /// Helper utilities for deriving deterministic seeds.
    /// </summary>
    public static class SeedUtilities
    {
        /// <summary>
        /// Combines seed values into a deterministic composite.
        /// </summary>
        public static int Combine(int seed, int value1, int value2)
        {
            unchecked
            {
                int combined = seed;
                combined = (combined * 397) ^ value1;
                combined = (combined * 397) ^ value2;
                return combined;
            }
        }
    }
}
