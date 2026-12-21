using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Prima.Workbench.Data;

/// <summary>
/// Represents a thermal event.
/// </summary>
public class ThermalEvent
{
    public Guid Id { get; set; }
    public string Severity { get; set; } = "warning";
    public DateTime Timestamp { get; set; }
    public int Temperature { get; set; }
    public int PowerDraw { get; set; }
    public long MemoryUsage { get; set; }
    public string Action { get; set; } = string.Empty;
    public Guid? RelatedRunId { get; set; }
}

/// <summary>
/// Repository for thermal event logging.
/// </summary>
public interface IThermalEventRepository
{
    IAsyncEnumerable<ThermalEvent> GetAllAsync();
    IAsyncEnumerable<ThermalEvent> GetRecentAsync(int count = 10);
    IAsyncEnumerable<ThermalEvent> GetBySeverityAsync(string severity);
    Task<Guid> LogEventAsync(string severity, int temperature, int powerDraw, long memoryUsage, string action, Guid? relatedRunId = null);

    /// <summary>
    /// Get thermal events for a specific training run.
    /// </summary>
    IAsyncEnumerable<ThermalEvent> GetForTrainingRunAsync(Guid runId);

    /// <summary>
    /// Get thermal events within a date range.
    /// </summary>
    IAsyncEnumerable<ThermalEvent> GetByDateRangeAsync(DateTime from, DateTime to);

    /// <summary>
    /// Apply retention policy by deleting events older than the specified number of days.
    /// </summary>
    /// <param name="retentionDays">Number of days to retain events. Events older than this will be deleted.</param>
    /// <returns>Number of events deleted.</returns>
    Task<int> ApplyRetentionPolicyAsync(int retentionDays);

    /// <summary>
    /// Get the total count of events.
    /// </summary>
    Task<int> GetEventCountAsync();

    /// <summary>
    /// Get the date of the oldest event.
    /// </summary>
    Task<DateTime?> GetOldestEventDateAsync();
}
