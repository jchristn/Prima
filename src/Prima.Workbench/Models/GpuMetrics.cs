using System;

namespace Prima.Workbench.Models;

/// <summary>
/// Snapshot of GPU metrics at a specific point in time.
/// Used for real-time monitoring and historical data visualization.
/// </summary>
/// <param name="DeviceName">Name of the GPU device (e.g., "NVIDIA GeForce RTX 3080").</param>
/// <param name="TemperatureCelsius">Current GPU core temperature in degrees Celsius.</param>
/// <param name="UtilizationPercent">GPU compute utilization (0-100%).</param>
/// <param name="MemoryUsedBytes">Currently used GPU memory in bytes.</param>
/// <param name="MemoryTotalBytes">Total available GPU memory in bytes.</param>
/// <param name="PowerDrawWatts">Current power consumption in watts.</param>
/// <param name="PowerLimitWatts">Maximum power limit in watts.</param>
/// <param name="Status">Current thermal/operational status.</param>
/// <param name="Timestamp">UTC timestamp when metrics were captured.</param>
public record GpuMetrics(
    string DeviceName,
    int TemperatureCelsius,
    int UtilizationPercent,
    long MemoryUsedBytes,
    long MemoryTotalBytes,
    int PowerDrawWatts,
    int PowerLimitWatts,
    GpuStatus Status,
    DateTime Timestamp
)
{
    /// <summary>
    /// Gets the memory usage as a percentage (0-100).
    /// </summary>
    public double MemoryUsagePercent => MemoryTotalBytes > 0
        ? (double)MemoryUsedBytes / MemoryTotalBytes * 100
        : 0;

    /// <summary>
    /// Gets the memory used formatted as a human-readable string (e.g., "4.2 GB").
    /// </summary>
    public string MemoryUsedFormatted => FormatBytes(MemoryUsedBytes);

    /// <summary>
    /// Gets the total memory formatted as a human-readable string (e.g., "10 GB").
    /// </summary>
    public string MemoryTotalFormatted => FormatBytes(MemoryTotalBytes);

    /// <summary>
    /// Gets a metrics instance representing an unavailable GPU.
    /// </summary>
    public static GpuMetrics Unavailable => new(
        "No GPU",
        0, 0, 0, 0, 0, 0,
        GpuStatus.Unavailable,
        DateTime.UtcNow
    );

    private static string FormatBytes(long bytes)
    {
        if (bytes == 0) return "0 B";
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
