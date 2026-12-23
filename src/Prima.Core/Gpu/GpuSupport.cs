namespace Prima.Core.Gpu
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;

    /// <summary>
    /// NVIDIA GPU support for the installed builds of Prima on Windows x64 and Linux x64.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Those installers carry the CPU build of libtorch. A GPU support pack (PyTorch's own CUDA build of the same
    /// libtorch, see <see cref="GpuPackCatalog"/>) is installed per user by <see cref="GpuPackInstaller"/>.
    /// </para>
    /// <para>
    /// <see cref="Activate"/> makes TorchSharp use it by setting <see cref="TorchSharp.NativeLibraryLocation.LibTorchDirectory"/>
    /// (a patch in Prima's TorchSharp, see eng/torchsharp/README.md): TorchSharp then loads torch_cpu, torch_cuda and
    /// the CUDA libraries from the pack's folder, where they find each other, and LibTorchSharp, which stays in the
    /// app folder, links against the copies already loaded. The first use of TorchSharp loads libtorch, so Activate
    /// must run before it: every Prima program calls it first thing in Main.
    /// </para>
    /// </remarks>
    public static class GpuSupport
    {
        /// <summary>Overrides the folder packs are installed in.</summary>
        public const string FolderVariable = "PRIMA_GPU_DIR";

        /// <summary>Downloads the pack from another URL or a local file; its SHA-256 must still match.</summary>
        public const string SourceVariable = "PRIMA_GPU_PACK_URL";

        /// <summary>Set to 0 or off to leave an installed pack unused.</summary>
        public const string SwitchVariable = "PRIMA_GPU_SUPPORT";

        /// <summary>The command that installs the pack.</summary>
        public const string InstallCommand = "prima gpu install";

        private static readonly object _Lock = new object();
        private static bool _Activated;
        private static GpuSupportState _State = GpuSupportState.NotInstalled;
        private static string? _Problem;
        private static string? _ActiveFolder;

        /// <summary>The pack for this system, with <see cref="SourceVariable"/> applied, or null when there is none.</summary>
        public static GpuPackInfo? Pack
        {
            get
            {
                GpuPackInfo? pack = GpuPackCatalog.Current;
                string? source = Environment.GetEnvironmentVariable(SourceVariable);
                return pack != null && !string.IsNullOrWhiteSpace(source) ? pack.WithUrl(source.Trim()) : pack;
            }
        }

        /// <summary>
        /// The folder packs are installed in: %LOCALAPPDATA%\Prima\gpu on Windows, $XDG_DATA_HOME/prima/gpu (by
        /// default ~/.local/share/prima/gpu) on Linux, or <see cref="FolderVariable"/> when it is set.
        /// </summary>
        public static string Root
        {
            get
            {
                string? custom = Environment.GetEnvironmentVariable(FolderVariable);
                if (!string.IsNullOrWhiteSpace(custom)) return Path.GetFullPath(custom.Trim());
                if (OperatingSystem.IsWindows())
                {
                    return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Prima", "gpu");
                }

                string? data = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
                if (string.IsNullOrWhiteSpace(data))
                {
                    data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
                }

                return Path.Combine(data, "prima", "gpu");
            }
        }

        /// <summary>
        /// Whether this build of Prima already includes CUDA, so it needs no pack: a build from source on Windows or
        /// Linux x64 does.
        /// </summary>
        public static bool HasBuiltInCuda
        {
            get { return File.Exists(Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "torch_cuda.dll" : "libtorch_cuda.so")); }
        }

        /// <summary>The state found by the last <see cref="Activate"/> or <see cref="Check"/>.</summary>
        public static GpuSupportState State
        {
            get
            {
                lock (_Lock)
                {
                    return _State;
                }
            }
        }

        /// <summary>Why the pack is not in use, when <see cref="State"/> is TooLate or Failed.</summary>
        public static string? Problem
        {
            get
            {
                lock (_Lock)
                {
                    return _Problem;
                }
            }
        }

        /// <summary>The folder of the pack in use, or null.</summary>
        public static string? ActiveFolder
        {
            get
            {
                lock (_Lock)
                {
                    return _ActiveFolder;
                }
            }
        }

        /// <summary>
        /// The folder a pack is installed in.
        /// </summary>
        /// <param name="pack">The pack.</param>
        /// <returns>The folder, whether or not the pack is installed.</returns>
        public static string FolderFor(GpuPackInfo pack)
        {
            if (pack == null) throw new ArgumentNullException(nameof(pack));
            return Path.Combine(Root, pack.FolderName);
        }

        /// <summary>
        /// Tells whether a pack is fully installed.
        /// </summary>
        /// <param name="pack">The pack.</param>
        /// <returns>True when its folder holds a manifest that matches the pack.</returns>
        public static bool IsInstalled(GpuPackInfo pack)
        {
            if (pack == null) throw new ArgumentNullException(nameof(pack));
            GpuPackManifest? manifest = GpuPackManifest.Read(FolderFor(pack));
            return manifest != null && manifest.Matches(pack);
        }

        /// <summary>
        /// Makes TorchSharp use the installed pack, if there is one. Call it before anything touches libtorch: first
        /// thing in Main. Calling it again does nothing.
        /// </summary>
        /// <returns>The resulting state.</returns>
        public static GpuSupportState Activate()
        {
            lock (_Lock)
            {
                if (_Activated) return _State;
                _Activated = true;
                _State = Evaluate(out GpuPackInfo? pack);
                if (_State != GpuSupportState.Installed || pack == null) return _State;

                if (NativeMethods.IsLibtorchLoaded())
                {
                    _State = GpuSupportState.TooLate;
                    _Problem = "libtorch was already loaded when GPU support was turned on, so this process uses the CPU build.";
                    return _State;
                }

                string folder = FolderFor(pack);

                // A class of its own, so setting it does not start TorchSharp (whose first use loads libtorch).
                TorchSharp.NativeLibraryLocation.LibTorchDirectory = folder;
                if (OperatingSystem.IsWindows())
                {
                    // CUDA and cuDNN load some of their own parts by name at run time; this lets Windows find them.
                    NativeMethods.AddWindowsSearchFolder(folder);
                }

                _ActiveFolder = folder;
                _State = GpuSupportState.Active;
                return _State;
            }
        }

        /// <summary>
        /// Finds the state of GPU support without changing anything: whether a pack applies, is installed, and is in
        /// use by this process.
        /// </summary>
        /// <returns>The state.</returns>
        public static GpuSupportState Check()
        {
            lock (_Lock)
            {
                if (_State == GpuSupportState.Active || _State == GpuSupportState.TooLate || _State == GpuSupportState.Failed)
                {
                    return _State;
                }

                _State = Evaluate(out GpuPackInfo? _);
                return _State;
            }
        }

        /// <summary>
        /// The file libtorch's CPU library was loaded from in this process, or null when libtorch is not loaded yet.
        /// With GPU support in use it is in the pack's folder; otherwise in the app folder.
        /// </summary>
        /// <returns>The full path, or null.</returns>
        public static string? LoadedLibtorchPath()
        {
            return NativeMethods.LoadedLibtorchPath();
        }

        /// <summary>
        /// Checks, once libtorch is loaded, that it came from the pack's folder. When it did not, the state becomes
        /// Failed with the path it came from instead.
        /// </summary>
        /// <returns>The state.</returns>
        public static GpuSupportState VerifyLoaded()
        {
            string? loaded = LoadedLibtorchPath();
            lock (_Lock)
            {
                if (_State == GpuSupportState.Active && _ActiveFolder != null && loaded != null
                    && !loaded.StartsWith(_ActiveFolder, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                {
                    _State = GpuSupportState.Failed;
                    _Problem = "libtorch was loaded from " + loaded + " instead of " + _ActiveFolder + ".";
                }

                return _State;
            }
        }

        /// <summary>
        /// Describes the state in one sentence for people.
        /// </summary>
        /// <param name="state">The state.</param>
        /// <returns>The description.</returns>
        public static string Describe(GpuSupportState state)
        {
            GpuPackInfo? pack = Pack;
            string size = pack != null ? FormatBytes(pack.DownloadBytes) : "a few GB";
            switch (state)
            {
                case GpuSupportState.NotApplicable:
                    return OperatingSystem.IsMacOS()
                        ? "Not needed: on a Mac, Prima uses the Apple GPU (Metal) directly."
                        : "Not available on this system: NVIDIA GPU support is for Windows and Linux on x64.";
                case GpuSupportState.BuiltIn:
                    return "Built in: this build of Prima includes CUDA.";
                case GpuSupportState.Disabled:
                    return "Installed, but turned off by " + SwitchVariable + " or FORCE_CPU.";
                case GpuSupportState.NotInstalled:
                    return "Not installed. Install it (a " + size + " download from PyTorch) to train on an NVIDIA GPU.";
                case GpuSupportState.Installed:
                    return "Installed. Restart Prima to use it.";
                case GpuSupportState.Active:
                    return "Installed and in use (libtorch " + GpuPackCatalog.LibtorchVersion + ", CUDA " + GpuPackCatalog.CudaVersion + ").";
                case GpuSupportState.TooLate:
                    return "Installed, but not in use by this process. Restart Prima.";
                default:
                    return "Installed, but it could not be loaded" + (Problem != null ? ": " + Problem : ".");
            }
        }

        /// <summary>
        /// Formats a size for people, such as "2.9 GB" or "480 MB".
        /// </summary>
        /// <param name="bytes">The size.</param>
        /// <returns>The text.</returns>
        public static string FormatBytes(long bytes)
        {
            if (bytes >= 1_000_000_000L) return (bytes / 1e9).ToString("0.0", CultureInfo.InvariantCulture) + " GB";
            if (bytes >= 1_000_000L) return (bytes / 1e6).ToString("0", CultureInfo.InvariantCulture) + " MB";
            if (bytes >= 1_000L) return (bytes / 1e3).ToString("0", CultureInfo.InvariantCulture) + " KB";
            return bytes.ToString(CultureInfo.InvariantCulture) + " bytes";
        }

        /// <summary>
        /// Formats a size in gigabytes without the unit, such as "1.2", for "1.2 of 2.9 GB".
        /// </summary>
        /// <param name="bytes">The size.</param>
        /// <returns>The text.</returns>
        public static string FormatGigabytes(long bytes)
        {
            return (bytes / 1e9).ToString("0.0", CultureInfo.InvariantCulture);
        }

        private static GpuSupportState Evaluate(out GpuPackInfo? pack)
        {
            pack = Pack;
            if (pack == null) return GpuSupportState.NotApplicable;
            if (HasBuiltInCuda) return GpuSupportState.BuiltIn;
            if (!IsInstalled(pack)) return GpuSupportState.NotInstalled;
            if (IsSwitchedOff()) return GpuSupportState.Disabled;
            return _ActiveFolder != null ? GpuSupportState.Active : GpuSupportState.Installed;
        }

        private static bool IsSwitchedOff()
        {
            string? value = Environment.GetEnvironmentVariable(SwitchVariable);
            string? forceCpu = Environment.GetEnvironmentVariable("FORCE_CPU");
            return string.Equals(value, "0", StringComparison.Ordinal)
                || string.Equals(value, "off", StringComparison.OrdinalIgnoreCase)
                || string.Equals(value, "false", StringComparison.OrdinalIgnoreCase)
                || string.Equals(forceCpu, "1", StringComparison.Ordinal)
                || string.Equals(forceCpu, "true", StringComparison.OrdinalIgnoreCase);
        }
    }
}
