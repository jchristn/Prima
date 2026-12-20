namespace Prima.Core
{
    using TorchSharp;
    using static TorchSharp.torch;

    /// <summary>
    /// RNG utilities for deterministic training and generation.
    /// </summary>
    public static class RngUtilities
    {
        /// <summary>
        /// Gets a value indicating whether CUDA is available.
        /// </summary>
        public static bool IsCudaAvailable => cuda.is_available();

        /// <summary>
        /// Gets a value indicating whether Apple Metal (MPS) is available.
        /// </summary>
        public static bool IsMpsAvailable
        {
            get
            {
                try
                {
                    return mps_is_available();
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// Seeds the CPU and CUDA RNGs.
        /// </summary>
        /// <remarks>
        /// TorchSharp 0.107 exposes no way to seed Apple Metal's (MPS) generator, so random ops that run on the
        /// GPU there (dropout during training) are not bit-reproducible. Weight initialization (done on the CPU),
        /// data order and token sampling (done on the CPU) still follow the seed. Use a dropout rate of 0 on Metal
        /// when exact reproducibility matters.
        /// </remarks>
        public static void SeedAll(int seed)
        {
            manual_seed(seed);
            if (IsCudaAvailable)
            {
                cuda.manual_seed_all(seed);
            }
        }

        /// <summary>
        /// Captures the CPU RNG state.
        /// </summary>
        public static Tensor CaptureCpuState()
        {
            return get_rng_state();
        }

        /// <summary>
        /// Restores the CPU RNG state.
        /// </summary>
        public static void RestoreCpuState(Tensor state)
        {
            set_rng_state(state);
        }
    }
}
