using Prima.Workbench.Data;
using Prima.Workbench.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using CoreGpuMonitor = Prima.Core.GpuMonitor;
using CoreGpuMetrics = Prima.Core.GpuMetrics;

namespace Prima.Workbench.Services;

public class GpuMonitorService : IGpuMonitorService
{
    private readonly CoreGpuMonitor? _coreMonitor;
    private readonly ISettingsRepository _settingsRepository;
    private readonly IThermalEventRepository _thermalEventRepository;
    private GpuMetrics _currentMetrics = GpuMetrics.Unavailable;
    private GpuStatus _lastStatus = GpuStatus.Unavailable;
    private bool _disposed;

    // Historical data for mini-chart
    private readonly List<GpuMetrics> _metricsHistory = new();
    private readonly object _historyLock = new();

    public GpuMetrics CurrentMetrics => _currentMetrics;
    public Guid? CurrentTrainingRunId { get; set; }
    public int MaxHistorySize { get; set; } = 60; // 60 samples = ~2 minutes at 2s interval

    public IReadOnlyList<GpuMetrics> MetricsHistory
    {
        get
        {
            lock (_historyLock)
            {
                return _metricsHistory.ToList().AsReadOnly();
            }
        }
    }

    public event Action<GpuMetrics>? MetricsUpdated;
    public event Action<GpuStatus, int>? ThermalThresholdCrossed;

    public bool IsGpuAvailable => _coreMonitor?.IsSupported ?? false;

    public GpuMonitorService(ISettingsRepository settingsRepository, IThermalEventRepository thermalEventRepository)
    {
        _settingsRepository = settingsRepository;
        _thermalEventRepository = thermalEventRepository;

        try
        {
            _coreMonitor = new CoreGpuMonitor();
            if (_coreMonitor.IsSupported)
            {
                _coreMonitor.MetricsUpdated += OnCoreMetricsUpdated;
            }
        }
        catch
        {
            _coreMonitor = null;
        }
    }

    public void StartMonitoring(TimeSpan? interval = null)
    {
        if (_disposed || !IsGpuAvailable) return;

        var pollInterval = interval ?? TimeSpan.FromSeconds(2);
        _coreMonitor!.PollingInterval = pollInterval;
        _coreMonitor.StartPolling();
    }

    public void StopMonitoring()
    {
        _coreMonitor?.StopPolling();
    }

    public GpuMetrics GetCurrentMetrics()
    {
        if (!IsGpuAvailable) return GpuMetrics.Unavailable;

        var coreMetrics = _coreMonitor!.QueryMetrics(forceRefresh: true);
        if (coreMetrics.HasValue)
        {
            _currentMetrics = ConvertMetrics(coreMetrics.Value);
        }
        return _currentMetrics;
    }

    private void OnCoreMetricsUpdated(object? sender, CoreGpuMetrics coreMetrics)
    {
        _currentMetrics = ConvertMetrics(coreMetrics);

        // Add to history
        AddToHistory(_currentMetrics);

        MetricsUpdated?.Invoke(_currentMetrics);

        // Check for thermal threshold crossings
        CheckThermalThresholds(_currentMetrics);
    }

    private void AddToHistory(GpuMetrics metrics)
    {
        lock (_historyLock)
        {
            _metricsHistory.Add(metrics);

            // Trim to max size
            while (_metricsHistory.Count > MaxHistorySize)
            {
                _metricsHistory.RemoveAt(0);
            }
        }
    }

    public void ClearHistory()
    {
        lock (_historyLock)
        {
            _metricsHistory.Clear();
        }
    }

    private GpuMetrics ConvertMetrics(CoreGpuMetrics core)
    {
        var status = DetermineStatus(core.TemperatureCelsius);

        return new GpuMetrics(
            DeviceName: GetDeviceName(),
            TemperatureCelsius: core.TemperatureCelsius,
            UtilizationPercent: core.UtilizationPercent,
            MemoryUsedBytes: (long)core.MemoryUsedMb * 1024 * 1024,
            MemoryTotalBytes: (long)core.MemoryTotalMb * 1024 * 1024,
            PowerDrawWatts: (int)core.PowerDrawWatts,
            PowerLimitWatts: 0, // Not available from nvidia-smi by default
            Status: status,
            Timestamp: core.Timestamp
        );
    }

    private GpuStatus DetermineStatus(int temperature)
    {
        // TODO: Get thresholds from settings
        var warningTemp = 75;
        var throttleTemp = 80;
        var criticalTemp = 85;

        if (temperature >= criticalTemp)
            return GpuStatus.Critical;
        if (temperature >= throttleTemp)
            return GpuStatus.Throttling;
        if (temperature >= warningTemp)
            return GpuStatus.Warning;
        return GpuStatus.Normal;
    }

    private void CheckThermalThresholds(GpuMetrics metrics)
    {
        if (metrics.Status != _lastStatus && metrics.Status != GpuStatus.Unavailable)
        {
            _lastStatus = metrics.Status;
            ThermalThresholdCrossed?.Invoke(metrics.Status, metrics.TemperatureCelsius);

            // Log thermal event with training run association if active
            _ = _thermalEventRepository.LogEventAsync(
                severity: metrics.Status.ToString().ToLowerInvariant(),
                temperature: metrics.TemperatureCelsius,
                powerDraw: metrics.PowerDrawWatts,
                memoryUsage: metrics.MemoryUsedBytes,
                action: $"Status changed to {metrics.Status}",
                relatedRunId: CurrentTrainingRunId
            );
        }
    }

    private string GetDeviceName()
    {
        if (!IsGpuAvailable || _coreMonitor == null)
            return "No GPU";

        return _coreMonitor.DeviceName;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        StopMonitoring();

        if (_coreMonitor != null)
        {
            _coreMonitor.MetricsUpdated -= OnCoreMetricsUpdated;
            _coreMonitor.Dispose();
        }

        GC.SuppressFinalize(this);
    }
}
