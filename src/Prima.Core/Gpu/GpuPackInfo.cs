namespace Prima.Core.Gpu
{
    using System;

    /// <summary>
    /// One GPU support pack: PyTorch's own CUDA build of libtorch for one runtime, pinned by its SHA-256 so that a
    /// download that differs in any byte is refused.
    /// </summary>
    public sealed class GpuPackInfo
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="GpuPackInfo"/> class.
        /// </summary>
        /// <param name="runtime">The .NET runtime identifier the pack is for, such as win-x64.</param>
        /// <param name="libtorchVersion">The libtorch version, which must match the one Prima is built with.</param>
        /// <param name="cudaVersion">The CUDA version the pack is built for, such as 12.8.</param>
        /// <param name="url">Where to download the archive: an https URL, or a local file path.</param>
        /// <param name="sha256">The archive's SHA-256, in hexadecimal.</param>
        /// <param name="downloadBytes">The archive's size in bytes.</param>
        /// <param name="installedBytes">The size of the extracted libraries in bytes.</param>
        public GpuPackInfo(string runtime, string libtorchVersion, string cudaVersion, string url, string sha256, long downloadBytes, long installedBytes)
        {
            Runtime = Require(runtime, nameof(runtime));
            LibtorchVersion = Require(libtorchVersion, nameof(libtorchVersion));
            CudaVersion = Require(cudaVersion, nameof(cudaVersion));
            Url = Require(url, nameof(url));
            Sha256 = Require(sha256, nameof(sha256)).ToLowerInvariant();
            if (downloadBytes <= 0) throw new ArgumentOutOfRangeException(nameof(downloadBytes));
            if (installedBytes <= 0) throw new ArgumentOutOfRangeException(nameof(installedBytes));
            DownloadBytes = downloadBytes;
            InstalledBytes = installedBytes;
        }

        /// <summary>The .NET runtime identifier the pack is for, such as win-x64.</summary>
        public string Runtime { get; }

        /// <summary>The libtorch version.</summary>
        public string LibtorchVersion { get; }

        /// <summary>The CUDA version the pack is built for.</summary>
        public string CudaVersion { get; }

        /// <summary>Where the archive is downloaded from.</summary>
        public string Url { get; }

        /// <summary>The archive's SHA-256, in lowercase hexadecimal.</summary>
        public string Sha256 { get; }

        /// <summary>The archive's size in bytes.</summary>
        public long DownloadBytes { get; }

        /// <summary>The size of the extracted libraries in bytes.</summary>
        public long InstalledBytes { get; }

        /// <summary>Whether the pack is for Windows.</summary>
        public bool IsWindows
        {
            get { return Runtime.StartsWith("win", StringComparison.OrdinalIgnoreCase); }
        }

        /// <summary>The name of the folder the pack is installed in, such as libtorch-2.10.0-cu128-win-x64.</summary>
        public string FolderName
        {
            get { return "libtorch-" + LibtorchVersion + "-cu" + CudaVersion.Replace(".", string.Empty, StringComparison.Ordinal) + "-" + Runtime; }
        }

        /// <summary>The name the archive is saved under while it downloads.</summary>
        public string ArchiveName
        {
            get { return FolderName + ".zip"; }
        }

        /// <summary>
        /// Returns the same pack downloaded from somewhere else, such as a mirror or a local copy. The checksum does
        /// not change, so the other source must hold exactly the same file.
        /// </summary>
        /// <param name="url">The other source: an https URL, or a local file path.</param>
        /// <returns>The pack with the other source.</returns>
        public GpuPackInfo WithUrl(string url)
        {
            return new GpuPackInfo(Runtime, LibtorchVersion, CudaVersion, url, Sha256, DownloadBytes, InstalledBytes);
        }

        private static string Require(string value, string name)
        {
            if (string.IsNullOrWhiteSpace(value)) throw new ArgumentNullException(name);
            return value;
        }
    }
}
