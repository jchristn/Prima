namespace Prima.Core.Gpu
{
    using System;
    using System.IO;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The pack.json written into an installed pack's folder last, so a folder without it is an unfinished install.
    /// </summary>
    public sealed class GpuPackManifest
    {
        /// <summary>The file name.</summary>
        public const string FileName = "pack.json";

        private static readonly JsonSerializerOptions _Options = new JsonSerializerOptions { WriteIndented = true };

        /// <summary>The runtime identifier.</summary>
        [JsonPropertyName("runtime")]
        public string Runtime { get; set; } = string.Empty;

        /// <summary>The libtorch version.</summary>
        [JsonPropertyName("libtorch")]
        public string Libtorch { get; set; } = string.Empty;

        /// <summary>The CUDA version.</summary>
        [JsonPropertyName("cuda")]
        public string Cuda { get; set; } = string.Empty;

        /// <summary>The SHA-256 of the archive the libraries came from.</summary>
        [JsonPropertyName("sha256")]
        public string Sha256 { get; set; } = string.Empty;

        /// <summary>How many libraries were extracted.</summary>
        [JsonPropertyName("files")]
        public int Files { get; set; }

        /// <summary>The total size of the libraries in bytes.</summary>
        [JsonPropertyName("bytes")]
        public long Bytes { get; set; }

        /// <summary>When the pack was installed.</summary>
        [JsonPropertyName("installedUtc")]
        public DateTime InstalledUtc { get; set; }

        /// <summary>
        /// Reads the manifest in a folder.
        /// </summary>
        /// <param name="folder">The pack folder.</param>
        /// <returns>The manifest, or null when there is none or it cannot be read.</returns>
        public static GpuPackManifest? Read(string folder)
        {
            if (folder == null) throw new ArgumentNullException(nameof(folder));
            string path = Path.Combine(folder, FileName);
            if (!File.Exists(path)) return null;
            try
            {
                return JsonSerializer.Deserialize<GpuPackManifest>(File.ReadAllText(path));
            }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException)
            {
                return null;
            }
        }

        /// <summary>
        /// Writes the manifest into a folder.
        /// </summary>
        /// <param name="folder">The pack folder.</param>
        public void Write(string folder)
        {
            if (folder == null) throw new ArgumentNullException(nameof(folder));
            File.WriteAllText(Path.Combine(folder, FileName), JsonSerializer.Serialize(this, _Options));
        }

        /// <summary>
        /// Tells whether this manifest records an install of the given pack.
        /// </summary>
        /// <param name="pack">The pack.</param>
        /// <returns>True when runtime, version and checksum all match.</returns>
        public bool Matches(GpuPackInfo pack)
        {
            if (pack == null) throw new ArgumentNullException(nameof(pack));
            return string.Equals(Runtime, pack.Runtime, StringComparison.OrdinalIgnoreCase)
                && string.Equals(Libtorch, pack.LibtorchVersion, StringComparison.Ordinal)
                && string.Equals(Cuda, pack.CudaVersion, StringComparison.Ordinal)
                && string.Equals(Sha256, pack.Sha256, StringComparison.OrdinalIgnoreCase)
                && Files > 0;
        }
    }
}
