namespace Prima.Core
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Security.Cryptography;
    using System.Text;

    /// <summary>
    /// Utility for hashing dataset files.
    /// </summary>
    public static class DatasetHasher
    {
        /// <summary>
        /// Computes SHA-256 hashes for the provided files.
        /// </summary>
        public static List<DatasetFileHash> HashFiles(IEnumerable<FileInfo> files)
        {
            if (files == null)
            {
                throw new ArgumentNullException(nameof(files));
            }

            var ordered = files.OrderBy(file => file.FullName, StringComparer.OrdinalIgnoreCase).ToList();
            var result = new List<DatasetFileHash>(ordered.Count);

            foreach (FileInfo file in ordered)
            {
                string hash = ComputeSha256(file.FullName);
                result.Add(new DatasetFileHash
                {
                    Path = file.FullName,
                    SizeBytes = file.Length,
                    LastWriteUtc = file.LastWriteTimeUtc,
                    Sha256 = hash
                });
            }

            return result;
        }

        private static string ComputeSha256(string filePath)
        {
            using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var sha = SHA256.Create();
            byte[] hashBytes = sha.ComputeHash(stream);

            var sb = new StringBuilder(hashBytes.Length * 2);
            foreach (byte b in hashBytes)
            {
                sb.Append(b.ToString("x2"));
            }

            return sb.ToString();
        }
    }
}
