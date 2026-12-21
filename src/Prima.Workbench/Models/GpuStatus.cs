namespace Prima.Workbench.Models;

/// <summary>
/// Thermal and operational status levels for GPU monitoring.
/// </summary>
public enum GpuStatus
{
    /// <summary>
    /// GPU operating within normal temperature range.
    /// All operations proceed at full speed.
    /// </summary>
    Normal,

    /// <summary>
    /// GPU temperature approaching warning threshold.
    /// Operations continue but user is notified.
    /// </summary>
    Warning,

    /// <summary>
    /// GPU temperature has triggered thermal throttling.
    /// Operations continue at reduced speed to lower temperature.
    /// </summary>
    Throttling,

    /// <summary>
    /// GPU temperature is critically high.
    /// Training/inference operations are paused until temperature drops.
    /// </summary>
    Critical,

    /// <summary>
    /// No GPU is available or GPU monitoring is not supported.
    /// Application falls back to CPU-only mode.
    /// </summary>
    Unavailable
}
