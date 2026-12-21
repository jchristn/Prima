namespace Prima.Tui.Hosting
{
    using System;
    using System.IO;
    using System.Runtime.InteropServices;
    using Prima.Workbench.Hosting;

    /// <summary>
    /// Writes a file about a failure, which can be attached to a bug report.
    /// </summary>
    public static class CrashReport
    {
        /// <summary>
        /// Writes the report.
        /// </summary>
        /// <param name="dataPath">The data folder. Null for the default one.</param>
        /// <param name="exception">The failure.</param>
        /// <returns>The path of the report, or null when it could not be written.</returns>
        public static string? Write(string? dataPath, Exception exception)
        {
            ArgumentNullException.ThrowIfNull(exception);
            try
            {
                string folder = Path.Combine(dataPath ?? WorkbenchHost.DefaultDataPath, "logs");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, $"crash-{DateTime.UtcNow:yyyyMMdd-HHmmss}.txt");
                File.WriteAllText(path, $"Prima {CommandLine.Version}\n{RuntimeInformation.OSDescription} {RuntimeInformation.OSArchitecture}\n{RuntimeInformation.FrameworkDescription}\n\n{exception}\n");
                return path;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
