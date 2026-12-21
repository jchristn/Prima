namespace Prima.Core
{
    using System;
    using System.IO;
    using System.Security.Cryptography;
    using System.Text;

    /// <summary>
    /// Hashes training data, in training order, so a run is only resumed on the data it started with.
    /// File names and locations do not matter.
    /// </summary>
    public static class TrainingDataFingerprint
    {
        /// <summary>
        /// Computes the fingerprint of the files a text loader reads.
        /// </summary>
        /// <param name="loader">The text loader.</param>
        /// <returns>A lowercase hexadecimal SHA-256 hash.</returns>
        public static string Compute(TextDataLoader loader)
        {
            if (loader == null)
            {
                throw new ArgumentNullException(nameof(loader));
            }

            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[81920];
            foreach (FileInfo file in loader.GetTextFiles())
            {
                using FileStream stream = file.OpenRead();
                hash.AppendData(BitConverter.GetBytes(stream.Length));
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    hash.AppendData(buffer, 0, read);
                }
            }

            return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
        }

        /// <summary>
        /// Computes the fingerprint of the text a structured loader produces with the given options.
        /// </summary>
        /// <param name="loader">The structured loader.</param>
        /// <param name="options">The options that select records and build their text.</param>
        /// <returns>A lowercase hexadecimal SHA-256 hash.</returns>
        public static string Compute(StructuredDataLoader loader, StructuredTrainingOptions options)
        {
            if (loader == null)
            {
                throw new ArgumentNullException(nameof(loader));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (StructuredRecord record in loader.EnumerateRecords(options.Split))
            {
                byte[] text = Encoding.UTF8.GetBytes(loader.BuildTrainingText(record, options));
                hash.AppendData(BitConverter.GetBytes((long)text.Length));
                hash.AppendData(text);
            }

            return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
        }
    }
}
