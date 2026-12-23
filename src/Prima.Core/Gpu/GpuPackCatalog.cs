namespace Prima.Core.Gpu
{
    using System;
    using System.Collections.Generic;
    using System.Runtime.InteropServices;

    /// <summary>
    /// The GPU support packs Prima can install. The installers for Windows x64 and Linux x64 carry the CPU build of
    /// libtorch, because the CUDA build is larger than a release download can be. These packs are PyTorch's own CUDA
    /// builds of the same libtorch version, downloaded from download.pytorch.org.
    /// </summary>
    public static class GpuPackCatalog
    {
        /// <summary>
        /// The libtorch version of every pack. It must equal LibTorchVersion in eng/TorchSharp.props, the version
        /// Prima's TorchSharp is built against; a test checks this.
        /// </summary>
        public const string LibtorchVersion = "2.10.0";

        /// <summary>The CUDA version of every pack.</summary>
        public const string CudaVersion = "12.8";

        /// <summary>
        /// Windows x64: libtorch-win-shared-with-deps-2.10.0+cu128.zip.
        /// </summary>
        public static GpuPackInfo WindowsX64 { get; } = new GpuPackInfo(
            "win-x64",
            LibtorchVersion,
            CudaVersion,
            "https://download.pytorch.org/libtorch/cu128/libtorch-win-shared-with-deps-2.10.0%2Bcu128.zip",
            "16803eea936230646e6c48464887893c0c6f6db4fbc2f7ec9329da6549ad63e8",
            2919031116,
            4367367840);

        /// <summary>
        /// Linux x64: libtorch-shared-with-deps-2.10.0+cu128.zip.
        /// </summary>
        public static GpuPackInfo LinuxX64 { get; } = new GpuPackInfo(
            "linux-x64",
            LibtorchVersion,
            CudaVersion,
            "https://download.pytorch.org/libtorch/cu128/libtorch-shared-with-deps-2.10.0%2Bcu128.zip",
            "429aa9fead3cf3d557e7c310442a1fae3879cdc14a469ff452043b39b61666a9",
            3917843662,
            6064831736);

        /// <summary>Every pack.</summary>
        public static IReadOnlyList<GpuPackInfo> All { get; } = new List<GpuPackInfo> { WindowsX64, LinuxX64 };

        /// <summary>
        /// The runtime identifier of this process when a pack exists for it (win-x64 or linux-x64), otherwise null.
        /// </summary>
        public static string? CurrentRuntime
        {
            get
            {
                if (RuntimeInformation.ProcessArchitecture != Architecture.X64) return null;
                if (OperatingSystem.IsWindows()) return "win-x64";
                if (OperatingSystem.IsLinux()) return "linux-x64";
                return null;
            }
        }

        /// <summary>The pack for this process, or null when there is none (macOS, ARM64).</summary>
        public static GpuPackInfo? Current
        {
            get { return For(CurrentRuntime); }
        }

        /// <summary>
        /// Finds the pack for a runtime.
        /// </summary>
        /// <param name="runtime">A runtime identifier such as linux-x64.</param>
        /// <returns>The pack, or null when there is none.</returns>
        public static GpuPackInfo? For(string? runtime)
        {
            foreach (GpuPackInfo pack in All)
            {
                if (string.Equals(pack.Runtime, runtime, StringComparison.OrdinalIgnoreCase)) return pack;
            }

            return null;
        }
    }
}
