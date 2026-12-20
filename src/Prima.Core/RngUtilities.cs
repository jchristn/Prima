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
        /// Seeds the CPU, CUDA and Apple Metal (MPS) RNGs.
        /// </summary>
        /// <remarks>
        /// torch.manual_seed seeds the CPU and, in Prima's TorchSharp build (third_party/TorchSharp), the Apple Metal
        /// generator as PyTorch does; CUDA generators are seeded explicitly.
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
