namespace Prima.Core
{
    using System;

    /// <summary>
    /// Hash metadata for a dataset file.
    /// </summary>
    public class DatasetFileHash
    {
        /// <summary>
        /// Gets or sets the dataset file path (relative or name).
        /// </summary>
        public string Path { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the file size in bytes.
        /// </summary>
        public long SizeBytes { get; set; }

        /// <summary>
        /// Gets or sets the last write time in UTC.
        /// </summary>
        public DateTime LastWriteUtc { get; set; }

        /// <summary>
        /// Gets or sets the SHA-256 hash (hex).
        /// </summary>
        public string Sha256 { get; set; } = string.Empty;
    }
}
