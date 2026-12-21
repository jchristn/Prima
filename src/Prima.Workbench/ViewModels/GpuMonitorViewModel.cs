using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Prima.Workbench.Data;
using Prima.Workbench.Models;
using Prima.Workbench.Services;
using Prima.Workbench.Utilities;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Prima.Workbench.ViewModels;

public partial class GpuMonitorViewModel : ViewModelBase
{
    private readonly IGpuMonitorService _gpuMonitorService;
    private readonly IThermalEventRepository _thermalEventRepository;
    private readonly ISettingsRepository _settingsRepository;
    private readonly IDialogService _dialogService;
    private readonly INavigationService _navigationService;
    private readonly IUiDispatcher _dispatcher;
    private Timer? _cpuMonitorTimer;

    // Current Metrics
    [ObservableProperty] private string _deviceName = "Unknown";
    [ObservableProperty] private int _temperature;
    [ObservableProperty] private int _utilization;
    [ObservableProperty] private long _memoryUsed;
    [ObservableProperty] private long _memoryTotal;
    [ObservableProperty] private int _powerDraw;
    [ObservableProperty] private int _powerLimit;
    [ObservableProperty] private string _status = "Unknown";
    [ObservableProperty] private string _statusColor = "Gray";
    [ObservableProperty] private bool _isGpuAvailable;
    [ObservableProperty] private bool _isExpanded;

    // CPU-only mode
    [ObservableProperty] private bool _isCpuOnlyMode;

    /// <summary>True on Apple silicon Macs, where training and inference run on the GPU through Apple Metal.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasAnyGpu))]
    [NotifyPropertyChangedFor(nameof(DeviceCaption))]
    private bool _isAppleGpu;

    /// <summary>True when any supported GPU (NVIDIA or Apple) is present.</summary>
    public bool HasAnyGpu => IsGpuAvailable || IsAppleGpu;

    /// <summary>Second line of the device status when no NVIDIA metrics are shown.</summary>
    public string DeviceCaption => IsAppleGpu ? "Apple Metal  ·  shares system memory" : "Running on CPU";
    [ObservableProperty] private int _cpuUsagePercent;
    [ObservableProperty] private int _cpuThreadCount;
    [ObservableProperty] private string _cpuModeWarning = string.Empty;

    // Historical data for mini-chart
    public ObservableCollection<GpuMetrics> MetricsHistory { get; } = new();

    // Safety mode display
    [ObservableProperty] private string _activeSafetyMode = "Unknown";
    [ObservableProperty] private string _safetyModeDescription = string.Empty;

    // Full log view
    [ObservableProperty] private bool _isFullLogOpen;
    [ObservableProperty] private string _selectedSeverityFilter = "All";
    [ObservableProperty] private DateTime? _startDateFilter;
    [ObservableProperty] private DateTime? _endDateFilter;
    [ObservableProperty] private bool _isExportingLog;

    public ObservableCollection<string> SeverityFilterOptions { get; } = new()
    {
        "All", "normal", "warning", "throttling", "critical"
    };

    public double MemoryUsagePercent => MemoryTotal > 0 ? (double)MemoryUsed / MemoryTotal * 100 : 0;
    public double TemperaturePercent => Temperature > 0 ? Math.Min(100, Temperature / 100.0 * 100) : 0;

    public ObservableCollection<ThermalEvent> RecentEvents { get; } = new();
    public ObservableCollection<ThermalEvent> FullLogEvents { get; } = new();
    public int FullLogCount => FullLogEvents.Count;

    public GpuMonitorViewModel(
        IGpuMonitorService gpuMonitorService,
        IThermalEventRepository thermalEventRepository,
        ISettingsRepository settingsRepository,
        IDialogService dialogService,
        INavigationService navigationService,
        IUiDispatcher? dispatcher = null)
    {
        _dispatcher = dispatcher ?? ImmediateUiDispatcher.Instance;
        _gpuMonitorService = gpuMonitorService;
        _thermalEventRepository = thermalEventRepository;
        _settingsRepository = settingsRepository;
        _dialogService = dialogService;
        _navigationService = navigationService;

        IsGpuAvailable = _gpuMonitorService.IsGpuAvailable;
        IsAppleGpu = !IsGpuAvailable && Prima.Core.RngUtilities.IsMpsAvailable;
        IsCpuOnlyMode = !IsGpuAvailable && !IsAppleGpu;

        if (IsAppleGpu)
        {
            DeviceName = "Apple GPU (Metal)";
        }
        else if (!IsGpuAvailable)
        {
            DeviceName = "No GPU detected";
        }

        _gpuMonitorService.MetricsUpdated += OnMetricsUpdated;
        _gpuMonitorService.ThermalThresholdCrossed += OnThermalThresholdCrossed;

        if (IsGpuAvailable)
        {
            _gpuMonitorService.StartMonitoring();
            UpdateMetrics(_gpuMonitorService.GetCurrentMetrics());
            RefreshMetricsHistory();
        }
        else
        {
            // Start CPU monitoring in CPU-only mode
            StartCpuMonitoring();
            CpuModeWarning = IsAppleGpu
                ? string.Empty
                : "No GPU detected. Running in CPU-only mode. Training and inference will be significantly slower.";
        }

        // Load safety mode settings and apply retention policy
        _ = LoadSafetyModeAsync();
        _ = ApplyRetentionPolicyOnStartupAsync();
    }

    private async Task ApplyRetentionPolicyOnStartupAsync()
    {
        try
        {
            var settings = await _settingsRepository.LoadAsync();
            if (settings.AutoApplyRetentionPolicy && settings.ThermalLogRetentionDays > 0)
            {
                var deletedCount = await _thermalEventRepository.ApplyRetentionPolicyAsync(settings.ThermalLogRetentionDays);
                if (deletedCount > 0)
                {
                    // Refresh recent events if any were deleted
                    await LoadRecentEvents();
                }
            }
        }
        catch
        {
            // Silently ignore retention policy errors on startup
        }
    }

    private void StartCpuMonitoring()
    {
        CpuThreadCount = Environment.ProcessorCount;
        _cpuMonitorTimer = new Timer(UpdateCpuUsage, null, TimeSpan.Zero, TimeSpan.FromSeconds(2));
    }

    private void UpdateCpuUsage(object? state)
    {
        try
        {
            // Get CPU usage using Process
            using var process = Process.GetCurrentProcess();
            var cpuTime = process.TotalProcessorTime;

            // Simple approximation of CPU usage for current process
            // This is a rough estimate - for more accurate system-wide CPU, we'd need platform-specific APIs
            var elapsed = DateTime.Now - process.StartTime;
            if (elapsed.TotalMilliseconds > 0)
            {
                var cpuUsage = (cpuTime.TotalMilliseconds / (Environment.ProcessorCount * elapsed.TotalMilliseconds)) * 100;
                CpuUsagePercent = (int)Math.Min(100, cpuUsage);
            }
        }
        catch
        {
            CpuUsagePercent = 0;
        }
    }

    private void RefreshMetricsHistory()
    {
        MetricsHistory.Clear();
        foreach (var m in _gpuMonitorService.MetricsHistory)
        {
            MetricsHistory.Add(m);
        }
    }

    private async Task LoadSafetyModeAsync()
    {
        var settings = await _settingsRepository.LoadAsync();
        ActiveSafetyMode = settings.DefaultSafetyMode;
        SafetyModeDescription = GetSafetyModeDescription(settings.DefaultSafetyMode);
    }

    private static string GetSafetyModeDescription(string mode)
    {
        return mode switch
        {
            "Performance" => "Prioritizes speed, less aggressive thermal throttling",
            "Balanced" => "Balances performance with thermal protection",
            "Eco" => "Prioritizes efficiency and thermal safety",
            "Custom" => "User-defined thermal thresholds",
            _ => "Unknown safety configuration"
        };
    }

    [RelayCommand]
    private void ToggleExpanded()
    {
        IsExpanded = !IsExpanded;
    }

    [RelayCommand]
    private void NavigateToSettings()
    {
        _navigationService.NavigateTo("settings");
    }

    [RelayCommand]
    private async Task LoadRecentEvents()
    {
        await RecentEvents.ReplaceWithAsync(_thermalEventRepository.GetRecentAsync(10));
    }

    [RelayCommand]
    private async Task ViewFullLog()
    {
        IsFullLogOpen = true;
        await RefreshFullLogAsync();
    }

    [RelayCommand]
    private void CloseFullLog()
    {
        IsFullLogOpen = false;
    }

    [RelayCommand]
    private async Task ApplyLogFilters()
    {
        await RefreshFullLogAsync();
    }

    [RelayCommand]
    private void ClearLogFilters()
    {
        SelectedSeverityFilter = "All";
        StartDateFilter = null;
        EndDateFilter = null;
        _ = RefreshFullLogAsync();
    }

    private async Task RefreshFullLogAsync()
    {
        FullLogEvents.Clear();

        var events = new List<ThermalEvent>();

        // Get events based on severity filter
        if (SelectedSeverityFilter == "All")
        {
            await foreach (var evt in _thermalEventRepository.GetRecentAsync(1000))
            {
                events.Add(evt);
            }
        }
        else
        {
            await foreach (var evt in _thermalEventRepository.GetBySeverityAsync(SelectedSeverityFilter))
            {
                events.Add(evt);
            }
        }

        // Apply date range filters
        if (StartDateFilter.HasValue)
        {
            events = events.Where(e => e.Timestamp >= StartDateFilter.Value).ToList();
        }
        if (EndDateFilter.HasValue)
        {
            events = events.Where(e => e.Timestamp <= EndDateFilter.Value.AddDays(1)).ToList();
        }

        foreach (var evt in events.OrderByDescending(e => e.Timestamp))
        {
            FullLogEvents.Add(evt);
        }

        OnPropertyChanged(nameof(FullLogCount));
    }

    [RelayCommand]
    private async Task ExportLog()
    {
        if (FullLogEvents.Count == 0)
        {
            await _dialogService.ShowInfoAsync("No Events", "There are no thermal events to export.");
            return;
        }

        var path = await _dialogService.PickSaveFileAsync(
            "Export Thermal Log",
            $"thermal_log_{DateTime.Now:yyyyMMdd_HHmmss}.csv");

        if (string.IsNullOrEmpty(path)) return;

        try
        {
            IsExportingLog = true;

            var sb = new StringBuilder();
            sb.AppendLine("Timestamp,Severity,Temperature,PowerDraw,MemoryUsage,Action,RelatedRunId");

            foreach (var evt in FullLogEvents)
            {
                sb.AppendLine($"\"{evt.Timestamp:yyyy-MM-dd HH:mm:ss}\",\"{evt.Severity}\",{evt.Temperature},{evt.PowerDraw},{evt.MemoryUsage},\"{evt.Action?.Replace("\"", "\"\"")}\",\"{evt.RelatedRunId}\"");
            }

            await File.WriteAllTextAsync(path, sb.ToString());

            await _dialogService.ShowInfoAsync("Export Complete",
                $"Exported {FullLogEvents.Count} events to:\n{path}");
        }
        catch (Exception ex)
        {
            await _dialogService.ShowErrorAsync("Export Failed", $"Could not export log:\n{ex.Message}");
        }
        finally
        {
            IsExportingLog = false;
        }
    }

    private void OnMetricsUpdated(GpuMetrics metrics)
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.Post(() => OnMetricsUpdated(metrics));
            return;
        }

        UpdateMetrics(metrics);
        UpdateMetricsHistory(metrics);
    }

    private void UpdateMetrics(GpuMetrics metrics)
    {
        DeviceName = metrics.DeviceName;
        Temperature = metrics.TemperatureCelsius;
        Utilization = metrics.UtilizationPercent;
        MemoryUsed = metrics.MemoryUsedBytes;
        MemoryTotal = metrics.MemoryTotalBytes;
        PowerDraw = metrics.PowerDrawWatts;
        PowerLimit = metrics.PowerLimitWatts;
        Status = metrics.Status.ToString();

        StatusColor = metrics.Status switch
        {
            GpuStatus.Normal => "Green",
            GpuStatus.Warning => "Orange",
            GpuStatus.Throttling => "OrangeRed",
            GpuStatus.Critical => "Red",
            _ => "Gray"
        };

        OnPropertyChanged(nameof(MemoryUsagePercent));
        OnPropertyChanged(nameof(TemperaturePercent));
    }

    private void UpdateMetricsHistory(GpuMetrics metrics)
    {
        // Keep history in sync with service (in case of UI refresh)
        MetricsHistory.Add(metrics);

        // Trim to max size (same as service)
        while (MetricsHistory.Count > _gpuMonitorService.MaxHistorySize)
        {
            MetricsHistory.RemoveAt(0);
        }
    }

    private async void OnThermalThresholdCrossed(GpuStatus status, int temperature)
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.Post(() => OnThermalThresholdCrossed(status, temperature));
            return;
        }

        await LoadRecentEvents();
    }

    protected override void OnDispose()
    {
        _gpuMonitorService.MetricsUpdated -= OnMetricsUpdated;
        _gpuMonitorService.ThermalThresholdCrossed -= OnThermalThresholdCrossed;
        _gpuMonitorService.StopMonitoring();

        // Dispose CPU monitoring timer
        _cpuMonitorTimer?.Dispose();
        _cpuMonitorTimer = null;
    }
}
