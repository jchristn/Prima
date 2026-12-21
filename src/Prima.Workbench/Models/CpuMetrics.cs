using System;

namespace Prima.Workbench.Models;

/// <summary>
/// CPU metrics for monitoring in CPU-only mode when no GPU is available.
/// </summary>
/// <param name="UsagePercent">CPU utilization percentage (0-100).</param>
/// <param name="ThreadCount">Number of logical processors available.</param>
/// <param name="Timestamp">UTC timestamp when metrics were captured.</param>
public record CpuMetrics(
    int UsagePercent,
    int ThreadCount,
    DateTime Timestamp
)
{
    /// <summary>
    /// Gets an empty metrics instance with system defaults.
    /// </summary>
    public static CpuMetrics Empty => new(0, Environment.ProcessorCount, DateTime.UtcNow);

    /// <summary>
    /// Gets a description of CPU capacity.
    /// </summary>
    public string CapacityDescription => $"{ThreadCount} logical processors";
}
