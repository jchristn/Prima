namespace Prima.Core.Gpu
{
    /// <summary>
    /// Where GPU support stands in this process.
    /// </summary>
    public enum GpuSupportState
    {
        /// <summary>This system has no GPU support pack: macOS (which uses Metal), or ARM64.</summary>
        NotApplicable,

        /// <summary>This build of Prima already includes CUDA (a build from source on Windows or Linux x64).</summary>
        BuiltIn,

        /// <summary>Turned off with PRIMA_GPU_SUPPORT=0 or FORCE_CPU.</summary>
        Disabled,

        /// <summary>The pack is not installed.</summary>
        NotInstalled,

        /// <summary>The pack is installed but this process started without it; restart Prima to use it.</summary>
        Installed,

        /// <summary>The pack is installed and in use.</summary>
        Active,

        /// <summary>The pack is installed but libtorch had already loaded, so this process uses the CPU build.</summary>
        TooLate,

        /// <summary>The pack is installed but could not be loaded; see <see cref="GpuSupport.Problem"/>.</summary>
        Failed
    }
}
