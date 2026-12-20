using Avalonia.Data.Converters;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Material.Icons;
using Prima.Desktop.Data;
using Prima.Desktop.Models;
using Prima.Desktop.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Prima.Desktop.ViewModels;

/// <summary>
/// Represents an item in the conversion queue with display information.
/// </summary>
public partial class ConversionQueueItem : ObservableObject
{
    public Guid Id { get; set; } = Guid.NewGuid();
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _sourcePath = string.Empty;
    [ObservableProperty] private string _targetPath = string.Empty;
    [ObservableProperty] private string _sourceFormat = string.Empty;
    [ObservableProperty] private string _targetFormat = string.Empty;
    [ObservableProperty] private string? _quantization;
    [ObservableProperty] private int? _onnxOpset;
    [ObservableProperty] private string? _onnxOptimization;
    [ObservableProperty] private bool _addToLibrary = true;
    [ObservableProperty] private string _status = "Pending";
    [ObservableProperty] private float _progress;
    [ObservableProperty] private string _statusMessage = "Waiting...";
    [ObservableProperty] private int _estimatedTimeSeconds;

    public bool IsPending => Status == "Pending";
    public bool IsProcessing => Status == "Processing";
    public bool IsCompleted => Status == "Completed";
    public bool IsFailed => Status == "Failed";

    public MaterialIconKind StatusIcon => Status switch
    {
        "Pending" => MaterialIconKind.Clock,
        "Processing" => MaterialIconKind.Sync,
        "Completed" => MaterialIconKind.CheckCircle,
        "Failed" => MaterialIconKind.AlertCircle,
        _ => MaterialIconKind.HelpCircle
    };

    partial void OnStatusChanged(string value)
    {
        OnPropertyChanged(nameof(IsPending));
        OnPropertyChanged(nameof(IsProcessing));
        OnPropertyChanged(nameof(IsCompleted));
        OnPropertyChanged(nameof(IsFailed));
        OnPropertyChanged(nameof(StatusIcon));
    }
}

/// <summary>
/// Converter for queue item status to icon (for use in XAML MultiBinding).
/// </summary>
public class QueueStatusIconConverter : IMultiValueConverter
{
    public static readonly QueueStatusIconConverter Instance = new();

    public object? Convert(IList<object?> values, Type targetType, object? parameter, System.Globalization.CultureInfo culture)
    {
        if (values.Count < 1 || values[0] is not string status)
            return MaterialIconKind.HelpCircle;

        return status switch
        {
            "Pending" => MaterialIconKind.Clock,
            "Processing" => MaterialIconKind.Sync,
            "Completed" => MaterialIconKind.CheckCircle,
            "Failed" => MaterialIconKind.AlertCircle,
            _ => MaterialIconKind.HelpCircle
        };
    }
}

public partial class ConversionViewModel : WorkspaceViewModel
{
    private readonly IConversionService _conversionService;
    private readonly IDialogService _dialogService;
    private readonly IModelRepository _modelRepository;
    private readonly IConversionJobRepository _conversionJobRepository;
    private readonly INotificationService _notificationService;
    private CancellationTokenSource? _queueCts;
    private string? _lastCompletedOutputPath;

    public override string Title => "Model Conversion";
    public override MaterialIconKind Icon => MaterialIconKind.SwapHorizontal;
    public override string NavigationKey => "conversion";

    // Source
    [ObservableProperty] private string _sourceFormat = "PrimaBinary";
    [ObservableProperty] private string? _sourcePath;
    [ObservableProperty] private string _sourceInfo = "No file selected";
    [ObservableProperty] private long _sourceSize;

    // Target
    [ObservableProperty] private string _targetFormat = "GGUF";
    [ObservableProperty] private string? _targetPath;
    [ObservableProperty] private string _quantization = "Q4_0";
    [ObservableProperty] private int _onnxOpset = 14;
    [ObservableProperty] private string _onnxOptimization = "Basic";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstimatedOutputSizeDisplay))]
    private long _estimatedOutputSize;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EstimatedTimeDisplay))]
    private int _estimatedTimeSeconds;
    [ObservableProperty] private bool _addToLibrary = true;

    // Completion notification state
    [ObservableProperty] private bool _showCompletionActions;

    public string EstimatedOutputSizeDisplay => EstimatedOutputSize > 0 ? FormatSize(EstimatedOutputSize) : "Unknown";
    public string EstimatedTimeDisplay => EstimatedTimeSeconds > 0 ? FormatTime(EstimatedTimeSeconds) : "Unknown";

    public bool IsGgufTarget => TargetFormat == "GGUF";
    public bool IsOnnxTarget => TargetFormat == "ONNX";

    // Progress (single conversion)
    [ObservableProperty] private bool _isConverting;
    [ObservableProperty] private float _progress;
    [ObservableProperty] private string _progressText = string.Empty;

    // Queue state
    [ObservableProperty] private bool _isQueueProcessing;
    [ObservableProperty] private bool _isQueuePaused;
    [ObservableProperty] private int _queueCompletedCount;
    [ObservableProperty] private ConversionQueueItem? _currentQueueItem;

    // Model library integration
    [ObservableProperty] private ModelEntry? _selectedLibraryModel;

    public ObservableCollection<string> SourceFormats { get; } = new() { "PrimaBinary", "GGUF", "ONNX" };
    public ObservableCollection<string> TargetFormats { get; } = new() { "PrimaBinary", "GGUF", "ONNX" };
    public ObservableCollection<string> Quantizations { get; } = new() { "F32", "F16", "Q8_0", "Q4_0" };
    public ObservableCollection<string> OnnxOptimizations { get; } = new() { "None", "Basic", "Extended", "All" };
    public ObservableCollection<ConversionQueueItem> ConversionQueue { get; } = new();
    public ObservableCollection<ConversionJob> ConversionHistory { get; } = new();
    public ObservableCollection<ModelEntry> FilteredModels { get; } = new();

    public bool HasQueueItems => ConversionQueue.Count > 0;
    public bool HasPendingItems => ConversionQueue.Any(q => q.IsPending);
    public string QueueProgressText => $"{QueueCompletedCount}/{ConversionQueue.Count} complete";
    public bool HasConversionHistory => ConversionHistory.Count > 0;

    public ConversionViewModel(
        IConversionService conversionService,
        IDialogService dialogService,
        IModelRepository modelRepository,
        IConversionJobRepository conversionJobRepository,
        INotificationService notificationService)
    {
        _conversionService = conversionService;
        _dialogService = dialogService;
        _modelRepository = modelRepository;
        _conversionJobRepository = conversionJobRepository;
        _notificationService = notificationService;

        _conversionService.ProgressUpdated += OnProgressUpdated;
        _conversionService.ConversionCompleted += OnConversionCompleted;

        ConversionQueue.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasQueueItems));
            OnPropertyChanged(nameof(HasPendingItems));
            OnPropertyChanged(nameof(QueueProgressText));
        };
    }

    public override async void OnNavigatedTo()
    {
        await LoadFilteredModelsAsync();
        await LoadConversionHistoryAsync();
    }

    /// <summary>
    /// Load models filtered by the selected source format.
    /// </summary>
    private async Task LoadFilteredModelsAsync()
    {
        FilteredModels.Clear();

        var format = SourceFormat switch
        {
            "PrimaBinary" => ModelFormat.PrimaBinary,
            "GGUF" => ModelFormat.GGUF,
            "ONNX" => ModelFormat.ONNX,
            _ => (ModelFormat?)null
        };

        if (format.HasValue)
        {
            await foreach (var model in _modelRepository.GetByFormatAsync(format.Value))
            {
                // Only add models with valid, readable files
                if (!string.IsNullOrEmpty(model.FilePath) && File.Exists(model.FilePath))
                {
                    FilteredModels.Add(model);
                }
            }
        }
    }

    /// <summary>
    /// Load conversion history from the repository.
    /// </summary>
    private async Task LoadConversionHistoryAsync()
    {
        ConversionHistory.Clear();

        await foreach (var job in _conversionJobRepository.GetRecentJobsAsync(50))
        {
            ConversionHistory.Add(job);
        }

        OnPropertyChanged(nameof(HasConversionHistory));
    }

    partial void OnSourceFormatChanged(string value)
    {
        // Reload filtered models when source format changes
        _ = LoadFilteredModelsAsync();
    }

    partial void OnSelectedLibraryModelChanged(ModelEntry? value)
    {
        if (value != null)
        {
            SelectSourceModel(value);
        }
    }

    private void SelectSourceModel(ModelEntry model)
    {
        if (string.IsNullOrEmpty(model.FilePath) || !File.Exists(model.FilePath))
        {
            return;
        }

        SourcePath = model.FilePath;
        var info = new FileInfo(model.FilePath);
        SourceSize = info.Length;
        SourceInfo = $"{model.Name} ({FormatSize(info.Length)})";
        UpdateEstimatedSize();
        AutoGenerateTargetPath();
    }

    /// <summary>
    /// Uses a model handed over by the Model Library's Export / convert action as the source.
    /// </summary>
    public override void ApplyNavigationParameter(object parameter)
    {
        if (parameter is ModelEntry model && model.Format == ModelFormat.PrimaBinary)
        {
            SourceFormat = "PrimaBinary";
            SelectSourceModel(model);
        }
    }

    [RelayCommand]
    private async Task BrowseSource()
    {
        var filter = SourceFormat switch
        {
            "PrimaBinary" => "Prima Binary|*.bin",
            "GGUF" => "GGUF Files|*.gguf",
            "ONNX" => "ONNX Files|*.onnx",
            _ => "All Files|*.*"
        };

        var path = await _dialogService.PickOpenFileAsync("Select Source Model", new[] { filter });
        if (path != null)
        {
            SourcePath = path;
            var info = new FileInfo(path);
            SourceSize = info.Length;
            SourceInfo = $"{info.Name} ({FormatSize(info.Length)})";
            UpdateEstimatedSize();
            AutoGenerateTargetPath();
        }
    }

    [RelayCommand]
    private async Task BrowseTarget()
    {
        var extension = TargetFormat switch
        {
            "PrimaBinary" => ".bin",
            "GGUF" => ".gguf",
            "ONNX" => ".onnx",
            _ => ".bin"
        };

        var defaultName = SourcePath != null
            ? Path.GetFileNameWithoutExtension(SourcePath) + extension
            : $"converted{extension}";

        var path = await _dialogService.PickSaveFileAsync("Save Converted Model", defaultName);
        if (path != null)
        {
            TargetPath = path;
        }
    }

    [RelayCommand(CanExecute = nameof(CanConvert))]
    private async Task ConvertNow()
    {
        if (string.IsNullOrEmpty(SourcePath) || string.IsNullOrEmpty(TargetPath))
        {
            await _dialogService.ShowErrorAsync("Validation Error", "Please select source and target paths.");
            return;
        }

        // Validate source file readability
        if (!File.Exists(SourcePath))
        {
            await _dialogService.ShowErrorAsync("File Not Found",
                $"The source file does not exist:\n{SourcePath}");
            return;
        }

        try
        {
            // Check if file is readable
            using (var fs = File.Open(SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                // Just open and close to verify readability
            }
        }
        catch (Exception ex)
        {
            await _dialogService.ShowErrorAsync("Cannot Read File",
                $"The source file cannot be read:\n{ex.Message}");
            return;
        }

        if (!_conversionService.IsConversionSupported(
            Enum.Parse<ConversionFormat>(SourceFormat),
            Enum.Parse<ConversionFormat>(TargetFormat)))
        {
            await _dialogService.ShowErrorAsync("Not Supported",
                $"Conversion from {SourceFormat} to {TargetFormat} is not currently supported.");
            return;
        }

        IsConverting = true;
        Progress = 0;

        var config = new ConversionConfiguration(
            SourcePath: SourcePath,
            SourceFormat: Enum.Parse<ConversionFormat>(SourceFormat),
            OutputPath: TargetPath,
            TargetFormat: Enum.Parse<ConversionFormat>(TargetFormat),
            GgufQuantization: TargetFormat == "GGUF" ? Enum.Parse<GgufQuantization>(Quantization) : null,
            OnnxOpsetVersion: TargetFormat == "ONNX" ? OnnxOpset : null,
            OnnxOptimization: TargetFormat == "ONNX" ? Enum.Parse<OnnxOptimizationLevel>(OnnxOptimization) : null,
            AddToLibrary: AddToLibrary
        );

        await _conversionService.ConvertAsync(config);
    }

    private bool CanConvert() => !IsConverting && !string.IsNullOrEmpty(SourcePath);

    [RelayCommand]
    private void CancelConversion()
    {
        _conversionService.CancelConversion();
    }

    private void OnProgressUpdated(float progress, string message)
    {
        Progress = progress * 100;
        ProgressText = message;

        // Also update current queue item if processing queue
        if (CurrentQueueItem != null)
        {
            CurrentQueueItem.Progress = progress * 100;
            CurrentQueueItem.StatusMessage = message;
        }
    }

    private async void OnConversionCompleted(ConversionResult result)
    {
        IsConverting = false;
        Progress = 0;
        ProgressText = string.Empty;

        if (result.Success)
        {
            _lastCompletedOutputPath = result.OutputPath;
            ShowCompletionActions = true;

            _notificationService.ShowSuccess("Conversion Complete",
                $"Output: {FormatSize(result.OutputSizeBytes ?? 0)} ({result.Duration.TotalSeconds:F1}s)");

            // Show dialog with options
            var choice = await _dialogService.ShowChoiceAsync(
                "Conversion Complete",
                $"Model saved to:\n{result.OutputPath}\n\nSize: {FormatSize(result.OutputSizeBytes ?? 0)}\nTime: {result.Duration.TotalSeconds:F1} seconds",
                new[] { "Open File", "Show in Folder", "OK" });

            if (choice == 0)
            {
                await OpenCompletedFile();
            }
            else if (choice == 1)
            {
                await ShowInFolder();
            }

            ShowCompletionActions = false;
        }
        else if (!string.IsNullOrEmpty(result.ErrorMessage))
        {
            await _dialogService.ShowErrorAsync("Conversion Failed", result.ErrorMessage);
        }
    }

    [RelayCommand]
    private async Task OpenCompletedFile()
    {
        if (string.IsNullOrEmpty(_lastCompletedOutputPath) || !File.Exists(_lastCompletedOutputPath))
        {
            await _dialogService.ShowWarningAsync("File Not Found", "The converted file could not be found.");
            return;
        }

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = _lastCompletedOutputPath,
                UseShellExecute = true
            };
            Process.Start(startInfo);
        }
        catch (Exception ex)
        {
            await _dialogService.ShowErrorAsync("Error", $"Could not open file:\n{ex.Message}");
        }
    }

    [RelayCommand]
    private async Task ShowInFolder()
    {
        if (string.IsNullOrEmpty(_lastCompletedOutputPath) || !File.Exists(_lastCompletedOutputPath))
        {
            await _dialogService.ShowWarningAsync("File Not Found", "The converted file could not be found.");
            return;
        }

        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                Process.Start("explorer.exe", $"/select,\"{_lastCompletedOutputPath}\"");
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                Process.Start("open", $"-R \"{_lastCompletedOutputPath}\"");
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                var dir = Path.GetDirectoryName(_lastCompletedOutputPath);
                if (dir != null)
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "xdg-open",
                        Arguments = $"\"{dir}\"",
                        UseShellExecute = false
                    });
                }
            }
        }
        catch (Exception ex)
        {
            await _dialogService.ShowErrorAsync("Error", $"Could not open folder:\n{ex.Message}");
        }
    }

    private void UpdateEstimatedSize()
    {
        if (string.IsNullOrEmpty(SourcePath)) return;

        var quantization = TargetFormat == "GGUF"
            ? Enum.Parse<GgufQuantization>(Quantization)
            : (GgufQuantization?)null;

        var targetFormat = Enum.Parse<ConversionFormat>(TargetFormat);

        EstimatedOutputSize = _conversionService.EstimateOutputSize(
            SourcePath,
            targetFormat,
            quantization);

        EstimatedTimeSeconds = _conversionService.EstimateConversionTime(
            SourcePath,
            targetFormat,
            quantization);
    }

    private static string FormatTime(int seconds)
    {
        if (seconds < 60)
            return $"~{seconds} seconds";
        else if (seconds < 3600)
            return $"~{seconds / 60} minute(s)";
        else
            return $"~{seconds / 3600} hour(s)";
    }

    private void AutoGenerateTargetPath()
    {
        if (string.IsNullOrEmpty(SourcePath)) return;

        var dir = Path.GetDirectoryName(SourcePath);
        var name = Path.GetFileNameWithoutExtension(SourcePath);
        var ext = TargetFormat switch
        {
            "PrimaBinary" => ".bin",
            "GGUF" => ".gguf",
            "ONNX" => ".onnx",
            _ => ".bin"
        };

        TargetPath = Path.Combine(dir ?? "", name + ext);
    }

    private static string FormatSize(long bytes)
    {
        string[] suffixes = { "B", "KB", "MB", "GB" };
        int i = 0;
        double size = bytes;
        while (size >= 1024 && i < suffixes.Length - 1)
        {
            size /= 1024;
            i++;
        }
        return $"{size:F2} {suffixes[i]}";
    }

    partial void OnTargetFormatChanged(string value)
    {
        UpdateEstimatedSize();
        AutoGenerateTargetPath();
        OnPropertyChanged(nameof(IsGgufTarget));
        OnPropertyChanged(nameof(IsOnnxTarget));
    }

    partial void OnQuantizationChanged(string value)
    {
        UpdateEstimatedSize();
    }

    #region Queue Commands

    [RelayCommand(CanExecute = nameof(CanAddToQueue))]
    private void AddToQueue()
    {
        if (string.IsNullOrEmpty(SourcePath) || string.IsNullOrEmpty(TargetPath))
            return;

        var quantization = TargetFormat == "GGUF"
            ? Enum.Parse<GgufQuantization>(Quantization)
            : (GgufQuantization?)null;

        var estimatedTime = _conversionService.EstimateConversionTime(
            SourcePath,
            Enum.Parse<ConversionFormat>(TargetFormat),
            quantization);

        var item = new ConversionQueueItem
        {
            Name = $"{Path.GetFileNameWithoutExtension(SourcePath)} -> {TargetFormat}",
            SourcePath = SourcePath,
            TargetPath = TargetPath,
            SourceFormat = SourceFormat,
            TargetFormat = TargetFormat,
            Quantization = TargetFormat == "GGUF" ? Quantization : null,
            OnnxOpset = TargetFormat == "ONNX" ? OnnxOpset : null,
            OnnxOptimization = TargetFormat == "ONNX" ? OnnxOptimization : null,
            AddToLibrary = AddToLibrary,
            EstimatedTimeSeconds = estimatedTime,
            StatusMessage = $"Waiting... (est. {FormatTime(estimatedTime)})"
        };

        ConversionQueue.Add(item);

        _notificationService.ShowInfo("Added to Queue", $"Added to queue: {Path.GetFileNameWithoutExtension(SourcePath)}");

        // Clear form for next entry
        SourcePath = null;
        TargetPath = null;
        SourceInfo = "No file selected";
        SourceSize = 0;
    }

    private bool CanAddToQueue() => !string.IsNullOrEmpty(SourcePath) && !string.IsNullOrEmpty(TargetPath);

    [RelayCommand(CanExecute = nameof(CanStartQueue))]
    private async Task StartQueue()
    {
        if (!HasPendingItems) return;

        IsQueueProcessing = true;
        IsQueuePaused = false;
        QueueCompletedCount = ConversionQueue.Count(q => q.IsCompleted);
        _queueCts = new CancellationTokenSource();

        try
        {
            foreach (var item in ConversionQueue.Where(q => q.IsPending).ToList())
            {
                if (_queueCts.Token.IsCancellationRequested || IsQueuePaused)
                    break;

                CurrentQueueItem = item;
                item.Status = "Processing";
                item.StatusMessage = "Converting...";
                item.Progress = 0;

                var config = new ConversionConfiguration(
                    SourcePath: item.SourcePath,
                    SourceFormat: Enum.Parse<ConversionFormat>(item.SourceFormat),
                    OutputPath: item.TargetPath,
                    TargetFormat: Enum.Parse<ConversionFormat>(item.TargetFormat),
                    GgufQuantization: item.Quantization != null ? Enum.Parse<GgufQuantization>(item.Quantization) : null,
                    OnnxOpsetVersion: item.OnnxOpset,
                    OnnxOptimization: item.OnnxOptimization != null ? Enum.Parse<OnnxOptimizationLevel>(item.OnnxOptimization) : null,
                    AddToLibrary: item.AddToLibrary
                );

                var result = await _conversionService.ConvertAsync(config, _queueCts.Token);

                if (result.Success)
                {
                    item.Status = "Completed";
                    item.StatusMessage = $"Done ({FormatSize(result.OutputSizeBytes ?? 0)})";
                    item.Progress = 100;
                    QueueCompletedCount++;

                    // Log to repository
                    var jobId = await _conversionJobRepository.CreateJobAsync(
                        item.SourcePath, item.TargetPath, item.SourceFormat, item.TargetFormat);
                    await _conversionJobRepository.CompleteJobAsync(jobId, result.OutputSizeBytes ?? 0);
                }
                else
                {
                    item.Status = "Failed";
                    item.StatusMessage = result.ErrorMessage ?? "Unknown error";

                    var jobId = await _conversionJobRepository.CreateJobAsync(
                        item.SourcePath, item.TargetPath, item.SourceFormat, item.TargetFormat);
                    await _conversionJobRepository.FailJobAsync(jobId, result.ErrorMessage ?? "Unknown error");
                }

                OnPropertyChanged(nameof(QueueProgressText));
                OnPropertyChanged(nameof(HasPendingItems));
            }
        }
        finally
        {
            IsQueueProcessing = false;
            CurrentQueueItem = null;
            _queueCts?.Dispose();
            _queueCts = null;

            // Show queue completion notification
            var completed = ConversionQueue.Count(q => q.IsCompleted);
            var failed = ConversionQueue.Count(q => q.Status == "Failed");
            var pending = ConversionQueue.Count(q => q.IsPending);

            if (pending == 0 && (completed > 0 || failed > 0))
            {
                if (failed == 0)
                {
                    _notificationService.ShowSuccess("Queue Complete", $"{completed} model(s) converted successfully.");
                }
                else
                {
                    _notificationService.ShowWarning("Queue Finished", $"{completed} succeeded, {failed} failed.");
                }
            }
        }
    }

    private bool CanStartQueue() => HasPendingItems && !IsQueueProcessing;

    [RelayCommand(CanExecute = nameof(CanPauseQueue))]
    private void PauseQueue()
    {
        IsQueuePaused = true;
    }

    private bool CanPauseQueue() => IsQueueProcessing && !IsQueuePaused;

    [RelayCommand(CanExecute = nameof(CanResumeQueue))]
    private async Task ResumeQueue()
    {
        IsQueuePaused = false;
        await StartQueue();
    }

    private bool CanResumeQueue() => IsQueuePaused && HasPendingItems;

    [RelayCommand(CanExecute = nameof(CanClearQueue))]
    private async Task ClearQueue()
    {
        if (IsQueueProcessing)
        {
            var confirm = await _dialogService.ShowConfirmAsync(
                "Clear Queue",
                "A conversion is in progress. Stop it and clear the queue?");
            if (!confirm) return;
            _queueCts?.Cancel();
        }

        ConversionQueue.Clear();
        QueueCompletedCount = 0;
        OnPropertyChanged(nameof(QueueProgressText));
    }

    private bool CanClearQueue() => HasQueueItems;

    [RelayCommand]
    private void RemoveQueueItem(ConversionQueueItem item)
    {
        if (item.IsProcessing) return; // Can't remove active item
        ConversionQueue.Remove(item);
        OnPropertyChanged(nameof(QueueProgressText));
    }

    [RelayCommand]
    private void MoveQueueItemUp(ConversionQueueItem item)
    {
        var index = ConversionQueue.IndexOf(item);
        if (index > 0 && item.IsPending)
        {
            ConversionQueue.Move(index, index - 1);
        }
    }

    [RelayCommand]
    private void MoveQueueItemDown(ConversionQueueItem item)
    {
        var index = ConversionQueue.IndexOf(item);
        if (index < ConversionQueue.Count - 1 && item.IsPending)
        {
            ConversionQueue.Move(index, index + 1);
        }
    }

    #endregion

    protected override void OnDispose()
    {
        _conversionService.ProgressUpdated -= OnProgressUpdated;
        _conversionService.ConversionCompleted -= OnConversionCompleted;
        _queueCts?.Cancel();
        _queueCts?.Dispose();
    }
}
