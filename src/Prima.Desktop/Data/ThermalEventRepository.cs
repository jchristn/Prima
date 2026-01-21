using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace Prima.Desktop.Data;

public class ThermalEventRepository : IThermalEventRepository
{
    private readonly string _filePath;
    private List<ThermalEvent> _events = new();
    private bool _loaded;

    public ThermalEventRepository(IPrimaDatabase db)
    {
        _filePath = Path.Combine(db.DataPath, "thermal_events.json");
    }

    private async Task EnsureLoadedAsync()
    {
        if (_loaded) return;
        if (File.Exists(_filePath))
        {
            var json = await File.ReadAllTextAsync(_filePath);
            _events = JsonSerializer.Deserialize<List<ThermalEvent>>(json) ?? new();
        }
        _loaded = true;
    }

    private async Task SaveAsync()
    {
        var json = JsonSerializer.Serialize(_events, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(_filePath, json);
    }

    public async IAsyncEnumerable<ThermalEvent> GetAllAsync()
    {
        await EnsureLoadedAsync();
        foreach (var evt in _events)
            yield return evt;
    }

    public async IAsyncEnumerable<ThermalEvent> GetRecentAsync(int count = 10)
    {
        await EnsureLoadedAsync();
        foreach (var evt in _events.OrderByDescending(e => e.Timestamp).Take(count))
            yield return evt;
    }

    public async IAsyncEnumerable<ThermalEvent> GetBySeverityAsync(string severity)
    {
        await EnsureLoadedAsync();
        foreach (var evt in _events.Where(e => e.Severity.Equals(severity, StringComparison.OrdinalIgnoreCase)))
            yield return evt;
    }

    public async Task<Guid> LogEventAsync(string severity, int temperature, int powerDraw, long memoryUsage, string action, Guid? relatedRunId = null)
    {
        await EnsureLoadedAsync();
        var evt = new ThermalEvent
        {
            Id = Guid.NewGuid(),
            Severity = severity,
            Timestamp = DateTime.UtcNow,
            Temperature = temperature,
            PowerDraw = powerDraw,
            MemoryUsage = memoryUsage,
            Action = action,
            RelatedRunId = relatedRunId
        };
        _events.Add(evt);
        await SaveAsync();
        return evt.Id;
    }

    public async IAsyncEnumerable<ThermalEvent> GetForTrainingRunAsync(Guid runId)
    {
        await EnsureLoadedAsync();
        foreach (var evt in _events.Where(e => e.RelatedRunId == runId))
            yield return evt;
    }

    public async IAsyncEnumerable<ThermalEvent> GetByDateRangeAsync(DateTime from, DateTime to)
    {
        await EnsureLoadedAsync();
        foreach (var evt in _events.Where(e => e.Timestamp >= from && e.Timestamp <= to))
            yield return evt;
    }

    public async Task<int> ApplyRetentionPolicyAsync(int retentionDays)
    {
        await EnsureLoadedAsync();

        if (retentionDays <= 0)
            return 0;

        var cutoffDate = DateTime.UtcNow.AddDays(-retentionDays);
        var countBefore = _events.Count;
        _events.RemoveAll(e => e.Timestamp < cutoffDate);
        var deletedCount = countBefore - _events.Count;

        if (deletedCount > 0)
        {
            await SaveAsync();
        }

        return deletedCount;
    }

    public async Task<int> GetEventCountAsync()
    {
        await EnsureLoadedAsync();
        return _events.Count;
    }

    public async Task<DateTime?> GetOldestEventDateAsync()
    {
        await EnsureLoadedAsync();
        if (_events.Count == 0)
            return null;

        return _events.Min(e => e.Timestamp);
    }
}
