namespace Prima.Workbench.Data
{
    using System;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Writes files so that a reader sees either the old or the new content, never half of it.
    /// </summary>
    public static class AtomicFile
    {
        /// <summary>
        /// Replaces the content of a text file.
        /// </summary>
        /// <param name="path">The file to write.</param>
        /// <param name="content">The new content.</param>
        /// <param name="token">A token to cancel the write.</param>
        /// <returns>A task that completes when the file has been replaced.</returns>
        public static async Task WriteAllTextAsync(string path, string content, CancellationToken token = default)
        {
            ArgumentException.ThrowIfNullOrEmpty(path);
            ArgumentNullException.ThrowIfNull(content);

            string temporary = $"{path}.{Guid.NewGuid():N}.tmp";
            try
            {
                await File.WriteAllTextAsync(temporary, content, token).ConfigureAwait(false);
                File.Move(temporary, path, overwrite: true);
            }
            finally
            {
                File.Delete(temporary);
            }
        }
    }
}
