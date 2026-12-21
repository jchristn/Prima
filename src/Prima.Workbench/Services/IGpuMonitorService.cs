using System;
using System.Collections.Generic;
using Prima.Workbench.Models;

namespace Prima.Workbench.Services;

/// <summary>
/// Service for monitoring GPU temperature, utilization, and thermal events.
/// Provides real-time metrics and historical data for UI visualization.
/// </summary>
public interface IGpuMonitorService : IDisposable
{
    /// <summary>
    /// Gets the most recent GPU metrics snapshot.
    /// </summary>
    GpuMetrics CurrentMetrics { get; }

    /// <summary>
    /// Raised when GPU metrics are updated during polling.
    /// </summary>
    event Action<GpuMetrics>? MetricsUpdated;

    /// <summary>
    /// Raised when a thermal threshold is crossed (warning, throttling, critical).
    /// Parameters are the new status and current temperature in Celsius.
    /// </summary>
    event Action<GpuStatus, int>? ThermalThresholdCrossed;

    /// <summary>
    /// Gets whether a GPU is available and monitoring is supported.
    /// </summary>
    bool IsGpuAvailable { get; }

    /// <summary>
    /// Starts continuous GPU monitoring with the specified polling interval.
    /// </summary>
    /// <param name="interval">Polling interval. Defaults to 2 seconds if not specified.</param>
    void StartMonitoring(TimeSpan? interval = null);

    /// <summary>
    /// Stops continuous GPU monitoring.
    /// </summary>
    void StopMonitoring();

    /// <summary>
    /// Gets immediate GPU metrics with a forced refresh.
    /// </summary>
    /// <returns>Current GPU metrics snapshot.</returns>
    GpuMetrics GetCurrentMetrics();

    /// <summary>
    /// Gets or sets the current training run ID for thermal event association.
    /// Set by TrainingService when training starts, cleared when it ends.
    /// </summary>
    Guid? CurrentTrainingRunId { get; set; }

    /// <summary>
    /// Gets the historical metrics buffer for mini-chart visualization.
    /// Contains the most recent metrics up to <see cref="MaxHistorySize"/>.
    /// </summary>
    IReadOnlyList<GpuMetrics> MetricsHistory { get; }

    /// <summary>
    /// Gets or sets the maximum number of historical metrics to retain.
    /// Default is 60 samples (~2 minutes at 2-second polling).
    /// </summary>
    int MaxHistorySize { get; set; }

    /// <summary>
    /// Clears the metrics history buffer.
    /// </summary>
    void ClearHistory();
}
