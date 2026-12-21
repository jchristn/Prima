namespace Prima.Workbench.Data
{
    using System;
    using System.IO;

    /// <summary>
    /// The size and modification time of a file, used to notice that another process changed it.
    /// </summary>
    /// <param name="Length">The size in bytes.</param>
    /// <param name="ModifiedUtc">When the file was last written.</param>
    public record FileStamp(long Length, DateTime ModifiedUtc)
    {
        /// <summary>
        /// Reads the stamp of a file.
        /// </summary>
        /// <param name="path">The file.</param>
        /// <returns>The stamp, or null when there is no such file.</returns>
        public static FileStamp? Read(string path)
        {
            FileInfo info = new FileInfo(path);
            return info.Exists ? new FileStamp(info.Length, info.LastWriteTimeUtc) : null;
        }
    }
}
