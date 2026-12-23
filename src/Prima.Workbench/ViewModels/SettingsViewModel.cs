using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Prima.Workbench.Data;
using Prima.Workbench.Models;
using Prima.Workbench.Services;
using Prima.Workbench.Utilities;
using System;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;

namespace Prima.Workbench.ViewModels;

public partial class SettingsViewModel : WorkspaceViewModel
{
    private readonly ISettingsRepository _settingsRepository;
    private readonly IDialogService _dialogService;
    private readonly IPrimaDatabase _database;
    private readonly IGpuMonitorService _gpuMonitorService;
    private readonly IAppearanceService? _appearance;
    private AppSettings _settings = new();

    public override string Title => "Settings";
    public override string NavigationKey => "settings";

    // Appearance
    [ObservableProperty] private string _theme = "Default";
    [ObservableProperty] private string _accentColor = "Blue";
    [ObservableProperty] private string _fontSize = "Medium";

    partial void OnThemeChanged(string value)
    {
        OnPropertyChanged(nameof(ThemeHasOwnAccent));
        OnPropertyChanged(nameof(AccentColorDescription));
        OnPropertyChanged(nameof(ThemeDescription));
        // Apply theme immediately
        _appearance?.SetTheme(value);
    }

    partial void OnAccentColorChanged(string value)
    {
        // Apply accent immediately
        _appearance?.SetAccentColor(value);
    }

    partial void OnFontSizeChanged(string value)
    {
        // Apply text size immediately
        _appearance?.SetFontSize(value);
    }

    // Paths
    [ObservableProperty] private string? _modelLibraryPath;
    [ObservableProperty] private string? _dataLibraryPath;
    [ObservableProperty] private string? _exportPath;

    // Device
    [ObservableProperty] private string _defaultDevice = "Auto";
    [ObservableProperty] private int _minimumGpuMemoryMb = 512;
    [ObservableProperty] private bool _forceCpu;

    // GPU Safety
    [ObservableProperty] private string _defaultSafetyMode = "Balanced";
    [ObservableProperty] private int _warningTemperature = 75;
    [ObservableProperty] private int _throttleTemperature = 80;
    [ObservableProperty] private int _criticalTemperature = 85;
    [ObservableProperty] private int _shutdownTemperature = 90;
    [ObservableProperty] private bool _enableEcoMode;
    [ObservableProperty] private bool _enableThermalLogging = true;

    // Inference Safety
    [ObservableProperty] private int _maxTokensPerSecond = 100;
    [ObservableProperty] private int _generationTimeoutSeconds = 300;
    [ObservableProperty] private bool _enableRateLimiting = true;

    // Training Safety
    [ObservableProperty] private int _checkpointIntervalMinutes = 15;
    [ObservableProperty] private bool _autoCheckpointOnThermalPause = true;
    [ObservableProperty] private bool _resumeFromCheckpoint = true;
    [ObservableProperty] private string? _checkpointPath;

    // Path validation state
    [ObservableProperty] private string? _modelLibraryPathValidation;
    [ObservableProperty] private string? _dataLibraryPathValidation;
    [ObservableProperty] private string? _exportPathValidation;
    [ObservableProperty] private string? _checkpointPathValidation;
    [ObservableProperty] private bool _isModelLibraryPathValid = true;
    [ObservableProperty] private bool _isDataLibraryPathValid = true;
    [ObservableProperty] private bool _isExportPathValid = true;
    [ObservableProperty] private bool _isCheckpointPathValid = true;

    // Detected Device Info
    [ObservableProperty] private bool _isDetectingDevice;
    [ObservableProperty] private string _detectedDeviceName = "Not detected";
    [ObservableProperty] private string _detectedDeviceMemory = "Unknown";
    [ObservableProperty] private string _detectedDeviceTemperature = "N/A";
    [ObservableProperty] private string _detectedDeviceStatus = "Unknown";
    [ObservableProperty] private bool _isGpuAvailable;
    [ObservableProperty] private bool _isCudaAvailable;
    [ObservableProperty] private string _deviceTestResult = "";

    public bool HasGpuDevice => IsGpuAvailable || _isAppleGpu;

    private bool _isAppleGpu;

    public ObservableCollection<string> ThemeOptions { get; } = new(ThemePalettes.ThemeNames);

    /// <summary>True when the theme is a palette, which brings its own accent color.</summary>
    public bool ThemeHasOwnAccent => ThemePalettes.Find(Theme) != null;

    /// <summary>What the accent color setting does with the current theme.</summary>
    public string AccentColorDescription => ThemePalettes.Find(Theme) is { } palette
        ? $"The {palette.Name} palette brings its own accent. Choose Default, Light or Dark to pick one."
        : "Color used for buttons, highlights and selection.";

    /// <summary>A few words about the current theme.</summary>
    public string ThemeDescription => ThemePalettes.Find(Theme) is { } palette
        ? palette.Description + "."
        : "Default follows your operating system's light or dark setting. The palettes below Dark set every color.";
    public ObservableCollection<string> AccentColorOptions { get; } = new() { "Blue", "Green", "Purple", "Orange", "Red" };
    public ObservableCollection<string> FontSizeOptions { get; } = new() { "Small", "Medium", "Large" };
    public ObservableCollection<string> DeviceOptions { get; } = new() { "Auto", "GPU", "CPU" };
    public ObservableCollection<string> SafetyModeOptions { get; } = new() { "Conservative", "Balanced", "Performance", "Unrestricted" };

    // Safety Mode Descriptions
    public string SafetyModeDescription => DefaultSafetyMode switch
    {
        "Conservative" => "Most protective mode. Lower temperature thresholds with aggressive throttling. Recommended for older GPUs, laptops, or extended training sessions. Prioritizes hardware longevity over performance.",
        "Balanced" => "Default mode balancing safety and performance. Standard temperature thresholds with moderate throttling. Suitable for most desktop GPUs under normal conditions.",
        "Performance" => "Higher performance with relaxed safety margins. Elevated temperature thresholds allowing more sustained workloads. Use only with well-cooled systems and good airflow.",
        "Unrestricted" => "⚠️ WARNING: Minimal safety restrictions. Only thermal shutdown protection remains active. Risk of thermal throttling, reduced GPU lifespan, or hardware damage. Use at your own risk.",
        _ => "Select a safety mode to see its description."
    };

    partial void OnDefaultSafetyModeChanged(string value) => OnPropertyChanged(nameof(SafetyModeDescription));

    // Rate Limiting Explanation
    public string RateLimitingExplanation => "Rate limiting controls the maximum speed of token generation during inference. " +
        "This helps prevent GPU overheating during extended generation sessions and ensures consistent performance. " +
        "Lower values reduce GPU stress but increase generation time. Higher values allow faster generation but may cause thermal throttling.";

    // About section
    public string AppVersion => ProductVersion.Display;
    public string AppName => "Prima Desktop";
    public string AppDescription => "Desktop application for training, fine-tuning, and running inference with Prima language models.";
    public string DotNetVersion => RuntimeInformation.FrameworkDescription;
    public string OsDescription => RuntimeInformation.OSDescription;
    public string SettingsPath => _database.DataPath;

    public SettingsViewModel(
        ISettingsRepository settingsRepository,
        IDialogService dialogService,
        IPrimaDatabase database,
        IGpuMonitorService gpuMonitorService,
        IAppearanceService? appearance = null,
        IUiDispatcher? dispatcher = null)
    {
        _dispatcher = dispatcher ?? ImmediateUiDispatcher.Instance;
        _appearance = appearance;
        _settingsRepository = settingsRepository;
        _dialogService = dialogService;
        _database = database;
        _gpuMonitorService = gpuMonitorService;
    }

    public override async void OnNavigatedTo()
    {
        await LoadSettings();
        RefreshGpuSupport();
        await DetectDevices();
    }

    [RelayCommand]
    private async Task LoadSettings()
    {
        _settings = await _settingsRepository.LoadAsync();

        Theme = _settings.Theme;
        AccentColor = _settings.AccentColor;
        FontSize = _settings.FontSize;

        // Use default paths if not set
        ModelLibraryPath = _settings.ModelLibraryPath ?? _database.DefaultModelPath;
        DataLibraryPath = _settings.DataLibraryPath ?? _database.DefaultDataPath;
        ExportPath = _settings.ExportPath;
        // "CUDA" was the label used by earlier versions; it now appears as the generic "GPU".
        DefaultDevice = string.Equals(_settings.DefaultDevice, "CUDA", StringComparison.OrdinalIgnoreCase)
            ? "GPU"
            : _settings.DefaultDevice;
        MinimumGpuMemoryMb = _settings.MinimumGpuMemoryMb;
        ForceCpu = _settings.ForceCpu;
        DefaultSafetyMode = _settings.DefaultSafetyMode;
        WarningTemperature = _settings.WarningTemperature;
        ThrottleTemperature = _settings.ThrottleTemperature;
        CriticalTemperature = _settings.CriticalTemperature;
        ShutdownTemperature = _settings.ShutdownTemperature;
        EnableEcoMode = _settings.EnableEcoMode;
        EnableThermalLogging = _settings.EnableThermalLogging;
        MaxTokensPerSecond = _settings.MaxTokensPerSecond;
        GenerationTimeoutSeconds = _settings.GenerationTimeoutSeconds;
        EnableRateLimiting = _settings.EnableRateLimiting;
        CheckpointIntervalMinutes = _settings.CheckpointIntervalMinutes;
        AutoCheckpointOnThermalPause = _settings.AutoCheckpointOnThermalPause;
        ResumeFromCheckpoint = _settings.ResumeFromCheckpoint;
        CheckpointPath = _settings.CheckpointPath;

        // Validate all paths after loading
        ValidatePath(ModelLibraryPath, "model library", v => { ModelLibraryPathValidation = v; IsModelLibraryPathValid = v == null; });
        ValidatePath(DataLibraryPath, "data library", v => { DataLibraryPathValidation = v; IsDataLibraryPathValid = v == null; });
        ValidatePath(ExportPath, "export", v => { ExportPathValidation = v; IsExportPathValid = v == null; });
        ValidatePath(CheckpointPath, "checkpoint", v => { CheckpointPathValidation = v; IsCheckpointPathValid = v == null; });
    }

    [RelayCommand]
    private async Task SaveSettings()
    {
        _settings = await _settingsRepository.UpdateAsync(ApplyTo);
        await _dialogService.ShowInfoAsync("Settings Saved", "Your settings have been saved.");
    }

    private void ApplyTo(AppSettings settings)
    {
        settings.Theme = Theme;
        settings.AccentColor = AccentColor;
        settings.FontSize = FontSize;
        settings.ModelLibraryPath = ModelLibraryPath;
        settings.DataLibraryPath = DataLibraryPath;
        settings.ExportPath = ExportPath;
        settings.DefaultDevice = DefaultDevice;
        settings.MinimumGpuMemoryMb = MinimumGpuMemoryMb;
        settings.ForceCpu = ForceCpu;
        settings.DefaultSafetyMode = DefaultSafetyMode;
        settings.WarningTemperature = WarningTemperature;
        settings.ThrottleTemperature = ThrottleTemperature;
        settings.CriticalTemperature = CriticalTemperature;
        settings.ShutdownTemperature = ShutdownTemperature;
        settings.EnableEcoMode = EnableEcoMode;
        settings.EnableThermalLogging = EnableThermalLogging;
        settings.MaxTokensPerSecond = MaxTokensPerSecond;
        settings.GenerationTimeoutSeconds = GenerationTimeoutSeconds;
        settings.EnableRateLimiting = EnableRateLimiting;
        settings.CheckpointIntervalMinutes = CheckpointIntervalMinutes;
        settings.AutoCheckpointOnThermalPause = AutoCheckpointOnThermalPause;
        settings.ResumeFromCheckpoint = ResumeFromCheckpoint;
        settings.CheckpointPath = CheckpointPath;
    }

    [RelayCommand]
    private async Task BrowseModelLibraryPath()
    {
        var path = await _dialogService.PickFolderAsync("Select Model Library Folder");
        if (path != null)
        {
            var oldPath = ModelLibraryPath;
            ValidatePath(path, "model library", v => { ModelLibraryPathValidation = v; IsModelLibraryPathValid = v == null; });

            if (IsModelLibraryPathValid)
            {
                ModelLibraryPath = path;
                await OfferDataMigrationAsync(oldPath, path, "models");
            }
        }
    }

    [RelayCommand]
    private async Task BrowseDataLibraryPath()
    {
        var path = await _dialogService.PickFolderAsync("Select Data Library Folder");
        if (path != null)
        {
            var oldPath = DataLibraryPath;
            ValidatePath(path, "data library", v => { DataLibraryPathValidation = v; IsDataLibraryPathValid = v == null; });

            if (IsDataLibraryPathValid)
            {
                DataLibraryPath = path;
                await OfferDataMigrationAsync(oldPath, path, "training data");
            }
        }
    }

    [RelayCommand]
    private async Task BrowseExportPath()
    {
        var path = await _dialogService.PickFolderAsync("Select Export Folder");
        if (path != null)
        {
            ValidatePath(path, "export", v => { ExportPathValidation = v; IsExportPathValid = v == null; });
            if (IsExportPathValid) ExportPath = path;
        }
    }

    [RelayCommand]
    private async Task BrowseCheckpointPath()
    {
        var path = await _dialogService.PickFolderAsync("Select Checkpoint Folder");
        if (path != null)
        {
            ValidatePath(path, "checkpoint", v => { CheckpointPathValidation = v; IsCheckpointPathValid = v == null; });
            if (IsCheckpointPathValid) CheckpointPath = path;
        }
    }

    [RelayCommand]
    private void ClearCheckpointPath()
    {
        CheckpointPath = null;
        CheckpointPathValidation = null;
        IsCheckpointPathValid = true;
    }

    [RelayCommand]
    private async Task ResetToDefaults()
    {
        var confirmed = await _dialogService.ShowConfirmAsync(
            "Reset Settings",
            "Are you sure you want to reset all settings to their default values?");

        if (confirmed)
        {
            _settings = AppSettings.CreateDefaults();
            await _settingsRepository.SaveAsync(_settings);
            await LoadSettings();
        }
    }

    [RelayCommand]
    private async Task ExportSettings()
    {
        var path = await _dialogService.PickSaveFileAsync(
            "Export Settings",
            $"prima_settings_{DateTime.Now:yyyyMMdd}.json",
            new[] { "JSON Files|*.json" });

        if (path != null)
        {
            try
            {
                var json = JsonSerializer.Serialize(_settings, new JsonSerializerOptions { WriteIndented = true });
                await File.WriteAllTextAsync(path, json);
                await _dialogService.ShowInfoAsync("Export Successful", $"Settings exported to:\n{path}");
            }
            catch (Exception ex)
            {
                await _dialogService.ShowErrorAsync("Export Failed", $"Failed to export settings: {ex.Message}");
            }
        }
    }

    [RelayCommand]
    private async Task ImportSettings()
    {
        var path = await _dialogService.PickOpenFileAsync(
            "Import Settings",
            new[] { "JSON Files|*.json" });

        if (path != null)
        {
            try
            {
                var json = await File.ReadAllTextAsync(path);
                var importedSettings = JsonSerializer.Deserialize<AppSettings>(json);

                if (importedSettings != null)
                {
                    var confirmed = await _dialogService.ShowConfirmAsync(
                        "Import Settings",
                        "This will replace your current settings. Continue?");

                    if (confirmed)
                    {
                        _settings = importedSettings;
                        await _settingsRepository.SaveAsync(_settings);
                        await LoadSettings();
                        await _dialogService.ShowInfoAsync("Import Successful", "Settings imported and applied.");
                    }
                }
            }
            catch (Exception ex)
            {
                await _dialogService.ShowErrorAsync("Import Failed", $"Failed to import settings: {ex.Message}");
            }
        }
    }

    [RelayCommand]
    private async Task OpenSettingsFolder()
    {
        try
        {
            var path = _database.DataPath;

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                Process.Start("explorer.exe", path);
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                Process.Start("open", path);
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                Process.Start("xdg-open", path);
            }
            else
            {
                await _dialogService.ShowInfoAsync("Settings Location", $"Your settings are stored at:\n{path}");
            }
        }
        catch (Exception ex)
        {
            await _dialogService.ShowErrorAsync("Error", $"Could not open settings folder: {ex.Message}");
        }
    }

    [RelayCommand]
    private void ValidateTemperatures()
    {
        // Ensure temperature ordering: Warning < Throttle < Critical < Shutdown
        if (ThrottleTemperature <= WarningTemperature)
            ThrottleTemperature = WarningTemperature + 5;
        if (CriticalTemperature <= ThrottleTemperature)
            CriticalTemperature = ThrottleTemperature + 5;
        if (ShutdownTemperature <= CriticalTemperature)
            ShutdownTemperature = CriticalTemperature + 5;
    }

    [RelayCommand]
    private async Task DetectDevices()
    {
        IsDetectingDevice = true;
        DeviceTestResult = "";

        try
        {
            await Task.Run(() =>
            {
                // Get metrics from GPU monitor
                var metrics = _gpuMonitorService.GetCurrentMetrics();

                IsGpuAvailable = _gpuMonitorService.IsGpuAvailable;
                _isAppleGpu = !IsGpuAvailable && Prima.Core.RngUtilities.IsMpsAvailable;
                IsCudaAvailable = IsGpuAvailable || _isAppleGpu; // "GPU acceleration available"

                if (IsGpuAvailable)
                {
                    DetectedDeviceName = metrics.DeviceName;
                    DetectedDeviceMemory = FormatBytes(metrics.MemoryTotalBytes);
                    DetectedDeviceTemperature = metrics.TemperatureCelsius > 0
                        ? $"{metrics.TemperatureCelsius}°C"
                        : "N/A";
                    DetectedDeviceStatus = metrics.Status switch
                    {
                        GpuStatus.Normal => "OK",
                        GpuStatus.Warning => "Warning (Hot)",
                        GpuStatus.Throttling => "Throttling",
                        GpuStatus.Critical => "Critical",
                        _ => "Unknown"
                    };
                }
                else if (_isAppleGpu)
                {
                    DetectedDeviceName = "Apple GPU (Metal)";
                    DetectedDeviceMemory = "Shared with system";
                    DetectedDeviceTemperature = "N/A";
                    DetectedDeviceStatus = "Metal";
                }
                else
                {
                    DetectedDeviceName = "No GPU detected";
                    DetectedDeviceMemory = "N/A";
                    DetectedDeviceTemperature = "N/A";
                    DetectedDeviceStatus = "CPU Only";
                }

                OnPropertyChanged(nameof(HasGpuDevice));
            });
        }
        catch (Exception ex)
        {
            DetectedDeviceName = "Error detecting device";
            DetectedDeviceStatus = ex.Message;
        }
        finally
        {
            IsDetectingDevice = false;
        }
    }

    [RelayCommand]
    private async Task TestDevice()
    {
        DeviceTestResult = "Testing...";

        try
        {
            await Task.Run(async () =>
            {
                // Simple device test - check if we can get metrics
                var sw = System.Diagnostics.Stopwatch.StartNew();

                if (_isAppleGpu)
                {
                    // Apple GPUs expose no metrics; run a small computation on Metal instead.
                    try
                    {
                        var mps = new TorchSharp.torch.Device(TorchSharp.DeviceType.MPS);
                        using var scope = TorchSharp.torch.NewDisposeScope();
                        using var a = TorchSharp.torch.ones(256, 256, device: mps);
                        using var product = a.matmul(a);
                        float corner = product[0, 0].cpu().item<float>();
                        sw.Stop();
                        DeviceTestResult = corner == 256f
                            ? $"✓ Apple GPU test passed (256×256 matrix multiply on Metal, {sw.ElapsedMilliseconds}ms)"
                            : $"⚠ Apple GPU returned an unexpected result ({corner})";
                    }
                    catch (Exception ex)
                    {
                        DeviceTestResult = $"✗ Apple GPU test failed: {ex.Message}";
                    }

                    return;
                }

                // Poll GPU metrics several times to test reliability
                bool allPassed = true;
                int successCount = 0;
                const int testIterations = 5;

                for (int i = 0; i < testIterations; i++)
                {
                    try
                    {
                        var metrics = _gpuMonitorService.GetCurrentMetrics();
                        if (metrics.Status != GpuStatus.Unavailable)
                        {
                            successCount++;
                        }
                        await Task.Delay(100);
                    }
                    catch
                    {
                        allPassed = false;
                    }
                }

                sw.Stop();

                if (!IsGpuAvailable && !_isAppleGpu)
                {
                    DeviceTestResult = "No GPU available. Using CPU for all operations.";
                }
                else if (allPassed && successCount == testIterations)
                {
                    DeviceTestResult = $"✓ GPU test passed ({successCount}/{testIterations} checks OK, {sw.ElapsedMilliseconds}ms)";
                }
                else
                {
                    DeviceTestResult = $"⚠ GPU test partially passed ({successCount}/{testIterations} checks OK)";
                }
            });
        }
        catch (Exception ex)
        {
            DeviceTestResult = $"✗ Test failed: {ex.Message}";
        }
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes == 0) return "N/A";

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

    /// <summary>
    /// Validates a path for existence and write permissions.
    /// </summary>
    private void ValidatePath(string? path, string pathType, Action<string?> setValidation)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            setValidation(null); // Empty is valid (will use defaults)
            return;
        }

        try
        {
            // Check if directory exists
            if (!Directory.Exists(path))
            {
                setValidation($"Directory does not exist. It will be created when needed.");
                return;
            }

            // Check write permissions by attempting to create a temp file
            var testFile = Path.Combine(path, $".prima_write_test_{Guid.NewGuid():N}");
            try
            {
                File.WriteAllText(testFile, "test");
                File.Delete(testFile);
                setValidation(null); // Valid - has write permission
            }
            catch (UnauthorizedAccessException)
            {
                setValidation($"No write permission for {pathType} path.");
            }
            catch (IOException ex)
            {
                setValidation($"Cannot write to {pathType} path: {ex.Message}");
            }
        }
        catch (Exception ex)
        {
            setValidation($"Invalid path: {ex.Message}");
        }
    }

    /// <summary>
    /// Offers to migrate data from old path to new path when library paths change.
    /// </summary>
    private async Task OfferDataMigrationAsync(string? oldPath, string? newPath, string dataType)
    {
        if (string.IsNullOrWhiteSpace(oldPath) || string.IsNullOrWhiteSpace(newPath))
            return;

        if (string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase))
            return;

        // Check if old path has any files to migrate
        if (!Directory.Exists(oldPath))
            return;

        var files = Directory.GetFiles(oldPath, "*", SearchOption.TopDirectoryOnly);
        var subdirs = Directory.GetDirectories(oldPath);

        if (files.Length == 0 && subdirs.Length == 0)
            return;

        var totalItems = files.Length + subdirs.Length;
        var confirm = await _dialogService.ShowConfirmAsync(
            "Migrate Data",
            $"The previous {dataType} folder contains {totalItems} item(s).\n\n" +
            $"Would you like to move the existing {dataType} to the new location?\n\n" +
            $"From: {oldPath}\n" +
            $"To: {newPath}");

        if (confirm)
        {
            try
            {
                // Ensure target directory exists
                if (!Directory.Exists(newPath))
                {
                    Directory.CreateDirectory(newPath);
                }

                int movedCount = 0;
                int errorCount = 0;

                // Move files
                foreach (var file in files)
                {
                    try
                    {
                        var fileName = Path.GetFileName(file);
                        var destPath = Path.Combine(newPath, fileName);

                        if (File.Exists(destPath))
                        {
                            // Skip if file already exists at destination
                            continue;
                        }

                        File.Move(file, destPath);
                        movedCount++;
                    }
                    catch
                    {
                        errorCount++;
                    }
                }

                // Move directories
                foreach (var dir in subdirs)
                {
                    try
                    {
                        var dirName = Path.GetFileName(dir);
                        var destPath = Path.Combine(newPath, dirName);

                        if (Directory.Exists(destPath))
                        {
                            // Skip if directory already exists at destination
                            continue;
                        }

                        Directory.Move(dir, destPath);
                        movedCount++;
                    }
                    catch
                    {
                        errorCount++;
                    }
                }

                if (errorCount > 0)
                {
                    await _dialogService.ShowInfoAsync(
                        "Migration Partial",
                        $"Moved {movedCount} items. {errorCount} items could not be moved.");
                }
                else
                {
                    await _dialogService.ShowInfoAsync(
                        "Migration Complete",
                        $"Successfully moved {movedCount} items to the new location.");
                }
            }
            catch (Exception ex)
            {
                await _dialogService.ShowErrorAsync(
                    "Migration Failed",
                    $"Failed to migrate {dataType}: {ex.Message}");
            }
        }
    }
}
