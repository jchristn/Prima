using System;

namespace Prima.Workbench.Models;

/// <summary>
/// Result of a model format conversion operation.
/// </summary>
/// <param name="Success">Whether the conversion completed successfully.</param>
/// <param name="OutputPath">Path to the converted file, if successful.</param>
/// <param name="OutputSizeBytes">Size of the output file in bytes, if successful.</param>
/// <param name="Duration">Total time taken for the conversion.</param>
/// <param name="ErrorMessage">Error message if the conversion failed.</param>
public record ConversionResult(
    bool Success,
    string? OutputPath,
    long? OutputSizeBytes,
    TimeSpan Duration,
    string? ErrorMessage
)
{
    /// <summary>
    /// Gets the output size formatted as a human-readable string (e.g., "12.5 MB").
    /// </summary>
    public string OutputSizeFormatted => OutputSizeBytes.HasValue
        ? FormatBytes(OutputSizeBytes.Value)
        : "N/A";

    /// <summary>
    /// Gets the duration formatted as a human-readable string (e.g., "2m 30s").
    /// </summary>
    public string DurationFormatted => Duration.TotalSeconds < 60
        ? $"{Duration.TotalSeconds:F1}s"
        : $"{(int)Duration.TotalMinutes}m {Duration.Seconds}s";

    private static string FormatBytes(long bytes)
    {
        string[] suffixes = ["B", "KB", "MB", "GB", "TB"];
        int suffixIndex = 0;
        double size = bytes;

        while (size >= 1024 && suffixIndex < suffixes.Length - 1)
        {
            size /= 1024;
            suffixIndex++;
        }

        return $"{size:F1} {suffixes[suffixIndex]}";
    }
}
