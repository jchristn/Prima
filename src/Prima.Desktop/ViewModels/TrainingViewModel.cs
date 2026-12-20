using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Material.Icons;
using Prima.Desktop.Data;
using Prima.Desktop.Models;
using Prima.Desktop.Services;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Prima.Desktop.ViewModels;

public partial class TrainingViewModel : WorkspaceViewModel
{
    private readonly ITrainingService _trainingService;
    private readonly IDialogService _dialogService;
    private readonly IDatasetRepository _datasetRepository;
    private readonly IModelRepository _modelRepository;
    private readonly IGpuMonitorService _gpuMonitorService;
    private readonly INavigationService _navigationService;
    private CancellationTokenSource? _trainingCts;

    public override string Title => "Training";
    public override MaterialIconKind Icon => MaterialIconKind.School;
    public override string NavigationKey => "training";

    // Validation
    [ObservableProperty] private string? _modelNameError;
    [ObservableProperty] private string? _dataPathError;
    [ObservableProperty] private string? _outputPathError;

    public bool HasModelNameError => !string.IsNullOrEmpty(ModelNameError);
    public bool HasDataPathError => !string.IsNullOrEmpty(DataPathError);
    public bool HasOutputPathError => !string.IsNullOrEmpty(OutputPathError);

    public bool IsFormValid => !HasModelNameError && !HasDataPathError && !HasOutputPathError
                               && !string.IsNullOrWhiteSpace(ModelName)
                               && !string.IsNullOrWhiteSpace(SelectedDataPath)
                               && !string.IsNullOrWhiteSpace(OutputPath);

    private void ValidateModelName()
    {
        if (string.IsNullOrWhiteSpace(ModelName))
        {
            ModelNameError = "Model name is required";
        }
        else if (!Regex.IsMatch(ModelName, @"^[a-zA-Z0-9_-]+$"))
        {
            ModelNameError = "Model name can only contain letters, numbers, underscores, and hyphens";
        }
        else if (ModelName.Length > 64)
        {
            ModelNameError = "Model name must be 64 characters or less";
        }
        else
        {
            ModelNameError = null;
        }
        OnPropertyChanged(nameof(HasModelNameError));
        OnPropertyChanged(nameof(IsFormValid));
    }

    private void ValidateDataPath()
    {
        if (string.IsNullOrWhiteSpace(SelectedDataPath))
        {
            DataPathError = "Training data is required";
        }
        else if (!System.IO.Directory.Exists(SelectedDataPath))
        {
            DataPathError = "Selected folder does not exist";
        }
        else
        {
            DataPathError = null;
        }
        OnPropertyChanged(nameof(HasDataPathError));
        OnPropertyChanged(nameof(IsFormValid));
    }

    private void ValidateOutputPath()
    {
        if (string.IsNullOrWhiteSpace(OutputPath))
        {
            OutputPathError = "Output path is required";
        }
        else
        {
            var dir = System.IO.Path.GetDirectoryName(OutputPath);
            if (!string.IsNullOrEmpty(dir) && !System.IO.Directory.Exists(dir))
            {
                OutputPathError = "Output directory does not exist";
            }
            else
            {
                OutputPathError = null;
            }
        }
        OnPropertyChanged(nameof(HasOutputPathError));
        OnPropertyChanged(nameof(IsFormValid));
    }

    // Model Configuration
    [ObservableProperty] private string _modelName = "MyModel";
    [ObservableProperty] private bool _autoGenerateOutputPath = true;

    partial void OnModelNameChanged(string value)
    {
        ValidateModelName();
        if (AutoGenerateOutputPath && !string.IsNullOrWhiteSpace(value))
        {
            AutoGenerateOutput();
        }
    }

    /// <summary>
    /// Auto-generates the output path based on model name and timestamp.
    /// </summary>
    private void AutoGenerateOutput()
    {
        if (string.IsNullOrWhiteSpace(ModelName))
            return;

        // Use the default models directory
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var modelsDir = Path.Combine(appData, "Prima", "Models");

        // Create directory if it doesn't exist
        Directory.CreateDirectory(modelsDir);

        // Generate filename: ModelName_YYYYMMDD_HHmmss.bin
        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var safeName = Regex.Replace(ModelName, @"[^a-zA-Z0-9_-]", "_");
        var fileName = $"{safeName}_{timestamp}.bin";

        OutputPath = Path.Combine(modelsDir, fileName);
    }

    [RelayCommand]
    private void RegenerateOutputPath()
    {
        AutoGenerateOutput();
    }
    [ObservableProperty] private int _layers = 6;
    [ObservableProperty] private int _heads = 8;
    [ObservableProperty] private int _embeddingDim = 256;
    [ObservableProperty] private int _feedForwardDim = 1024;
    [ObservableProperty] private int _contextLength = 512;

    // Training Configuration
    [ObservableProperty] private int _epochs = 10;
    [ObservableProperty] private float _learningRate = 0.001f;
    [ObservableProperty] private int _batchSize = 32;
    [ObservableProperty] private float _dropout = 0.1f;

    // Tokenization Configuration
    [ObservableProperty] private string _tokenizerType = "Byte";
    [ObservableProperty] private string? _vocabularyPath;
    [ObservableProperty] private string _vocabularySizeDisplay = "259";

    private int _vocabularySize = 259;
    public int VocabularySize
    {
        get => _vocabularySize;
        set
        {
            if (SetProperty(ref _vocabularySize, value))
            {
                VocabularySizeDisplay = value > 0 ? value.ToString() : "(auto)";
            }
        }
    }

    // Device & Safety Configuration
    [ObservableProperty] private string _deviceType = "Auto";
    [ObservableProperty] private string _safetyMode = "Balanced";
    [ObservableProperty] private bool _thermalProtectionEnabled = true;

    // Device Info Display
    [ObservableProperty] private string _currentDeviceName = "Detecting...";
    [ObservableProperty] private string _currentDeviceMemory = "";
    [ObservableProperty] private string _currentDeviceStatus = "";
    [ObservableProperty] private bool _hasGpuAvailable;

    // Output Options
    [ObservableProperty] private bool _saveMetadataJson = true;

    // Available Options
    public string[] TokenizerTypes { get; } = ["Byte", "Character", "Word", "BPE"];
    public string[] DeviceTypes { get; } = ["Auto", "GPU", "CPU"];
    public string[] SafetyModes { get; } = ["Conservative", "Balanced", "Performance", "Unrestricted"];

    // Preset Configurations
    public string[] ModelPresets { get; } = ["Custom", "Small (Fast)", "Medium (Balanced)", "Large (Quality)"];
    [ObservableProperty] private string _selectedPreset = "Custom";

    partial void OnSelectedPresetChanged(string value)
    {
        ApplyPreset(value);
    }

    private void ApplyPreset(string preset)
    {
        switch (preset)
        {
            case "Small (Fast)":
                Layers = 4;
                Heads = 4;
                EmbeddingDim = 128;
                FeedForwardDim = 512;
                ContextLength = 256;
                Epochs = 5;
                BatchSize = 64;
                LearningRate = 0.001f;
                break;
            case "Medium (Balanced)":
                Layers = 6;
                Heads = 8;
                EmbeddingDim = 256;
                FeedForwardDim = 1024;
                ContextLength = 512;
                Epochs = 10;
                BatchSize = 32;
                LearningRate = 0.001f;
                break;
            case "Large (Quality)":
                Layers = 12;
                Heads = 8;
                EmbeddingDim = 512;
                FeedForwardDim = 2048;
                ContextLength = 1024;
                Epochs = 20;
                BatchSize = 16;
                LearningRate = 0.0005f;
                break;
        }
    }

    partial void OnTokenizerTypeChanged(string value)
    {
        VocabularySize = value switch
        {
            "Byte" => 259,
            "Character" => 0, // Will be determined from data
            "Word" => 0, // Will be determined from vocabulary file
            "BPE" => 8000, // Default BPE vocabulary size
            _ => 259
        };
    }

    // Data Source
    [ObservableProperty] private string? _selectedDataPath;

    partial void OnSelectedDataPathChanged(string? value) => ValidateDataPath();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsJsonlFormat))]
    private string _dataFormat = "PlainText";

    [ObservableProperty] private int _fileCount;
    [ObservableProperty] private long _totalSize;

    // JSONL-Specific Options
    public bool IsJsonlFormat => DataFormat == "JSONL";

    [ObservableProperty] private string _jsonlTextField = "text";
    [ObservableProperty] private bool _jsonlShuffleRecords = true;
    [ObservableProperty] private bool _jsonlValidateRecords = true;

    public string[] CommonJsonlFields { get; } = ["text", "content", "input", "output", "prompt", "completion", "message"];

    // Data Preview
    [ObservableProperty] private bool _isPreviewExpanded;
    [ObservableProperty] private string _dataPreviewContent = "";
    [ObservableProperty] private bool _hasDataPreview;
    private const int PreviewLineCount = 20;
    private const int PreviewMaxCharsPerLine = 200;

    // Data Library Integration
    public ObservableCollection<DatasetEntry> AvailableDatasets { get; } = new();
    [ObservableProperty] private DatasetEntry? _selectedDataset;

    partial void OnSelectedDatasetChanged(DatasetEntry? value)
    {
        if (value != null)
        {
            SelectedDataPath = value.Path;
            DataFormat = value.Format.ToString();
            FileCount = value.FileCount;
            TotalSize = value.TotalSize;
        }
    }

    // Model Library Integration (for output selection)
    public ObservableCollection<ModelEntry> AvailableModels { get; } = new();
    [ObservableProperty] private ModelEntry? _selectedOutputModel;
    [ObservableProperty] private bool _overwriteExistingModel;

    partial void OnSelectedOutputModelChanged(ModelEntry? value)
    {
        if (value != null)
        {
            OutputPath = value.FilePath;
            AutoGenerateOutputPath = false;
            OverwriteExistingModel = true;
        }
        else
        {
            OverwriteExistingModel = false;
        }
    }

    private async Task LoadAvailableModelsAsync()
    {
        AvailableModels.Clear();
        await foreach (var model in _modelRepository.GetByFormatAsync(ModelFormat.PrimaBinary))
        {
            AvailableModels.Add(model);
        }
    }

    // Output
    [ObservableProperty] private string? _outputPath;

    partial void OnOutputPathChanged(string? value) => ValidateOutputPath();

    [ObservableProperty] private bool _addToLibrary = true;

    // Training Progress
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowConfiguration))]
    private bool _isTraining;

    [ObservableProperty] private bool _isPaused;
    [ObservableProperty] private bool _isThermalPaused;
    [ObservableProperty] private bool _showThermalWarning;
    [ObservableProperty] private string _thermalWarningMessage = "";
    [ObservableProperty] private int _currentGpuTemperature;
    [ObservableProperty] private GpuStatus _currentGpuStatus = GpuStatus.Normal;

    public bool HasThermalIssue => ShowThermalWarning || IsThermalPaused;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowConfiguration))]
    private bool _trainingComplete;

    [ObservableProperty] private string? _completedModelPath;
    [ObservableProperty] private float _finalLoss;
    [ObservableProperty] private string _completionDuration = "";

    // Computed property for visibility
    public bool ShowConfiguration => !IsTraining && !TrainingComplete;
    [ObservableProperty] private int _currentEpoch;
    [ObservableProperty] private int _currentBatch;
    [ObservableProperty] private int _totalBatches = 100;
    [ObservableProperty] private float _currentLoss;
    [ObservableProperty] private float _averageLoss;
    [ObservableProperty] private float _tokensPerSecond;
    [ObservableProperty] private string _elapsedTime = "00:00:00";
    [ObservableProperty] private string _estimatedRemaining = "--:--:--";
    [ObservableProperty] private double _epochProgress;
    [ObservableProperty] private double _batchProgress;

    // Loss History for Chart
    private readonly ObservableCollection<ObservablePoint> _lossPoints = new();
    public ObservableCollection<float> LossHistory { get; } = new();

    // Training Log
    [ObservableProperty] private bool _isLogExpanded;
    public ObservableCollection<string> TrainingLogMessages { get; } = new();
    private const int MaxLogMessages = 200;

    private void AddLogMessage(string message)
    {
        var timestamp = DateTime.Now.ToString("HH:mm:ss");
        TrainingLogMessages.Add($"[{timestamp}] {message}");
        if (TrainingLogMessages.Count > MaxLogMessages)
        {
            TrainingLogMessages.RemoveAt(0);
        }
    }

    [RelayCommand]
    private void ToggleLogPanel()
    {
        IsLogExpanded = !IsLogExpanded;
    }

    [RelayCommand]
    private void ClearLog()
    {
        TrainingLogMessages.Clear();
    }

    public ISeries[] LossChartSeries { get; }

    public Axis[] LossChartXAxes { get; } = new[]
    {
        new Axis
        {
            Name = "Batch",
            NamePaint = new SolidColorPaint(SKColors.Gray),
            LabelsPaint = new SolidColorPaint(SKColors.Gray),
            MinLimit = 0
        }
    };

    public Axis[] LossChartYAxes { get; } = new[]
    {
        new Axis
        {
            Name = "Loss",
            NamePaint = new SolidColorPaint(SKColors.Gray),
            LabelsPaint = new SolidColorPaint(SKColors.Gray),
            MinLimit = 0
        }
    };

    public TrainingViewModel(
        ITrainingService trainingService,
        IDialogService dialogService,
        IDatasetRepository datasetRepository,
        IModelRepository modelRepository,
        IGpuMonitorService gpuMonitorService,
        INavigationService navigationService)
    {
        _trainingService = trainingService;
        _dialogService = dialogService;
        _datasetRepository = datasetRepository;
        _modelRepository = modelRepository;
        _gpuMonitorService = gpuMonitorService;
        _navigationService = navigationService;

        // Initialize loss chart series
        LossChartSeries = new ISeries[]
        {
            new LineSeries<ObservablePoint>
            {
                Values = _lossPoints,
                Fill = null,
                Stroke = new SolidColorPaint(SKColors.DodgerBlue, 2),
                GeometrySize = 4,
                GeometryStroke = new SolidColorPaint(SKColors.DodgerBlue, 2),
                LineSmoothness = 0.3
            }
        };

        _trainingService.ProgressUpdated += OnProgressUpdated;
        _trainingService.TrainingCompleted += OnTrainingCompleted;

        // GPU readings drive the temperature display; the shared Prima.Core safety governor (inside training)
        // throttles, pauses at critical temperature and resumes, and reports what it did through SafetyEventRaised.
        _gpuMonitorService.MetricsUpdated += OnGpuMetricsUpdated;
        _trainingService.SafetyEventRaised += OnSafetyEvent;
    }

    private void OnGpuMetricsUpdated(GpuMetrics metrics)
    {
        CurrentGpuTemperature = metrics.TemperatureCelsius;
        CurrentGpuStatus = metrics.Status;

        // Update warning visibility
        ShowThermalWarning = metrics.Status == GpuStatus.Warning ||
                             metrics.Status == GpuStatus.Throttling;

        if (ShowThermalWarning)
        {
            ThermalWarningMessage = metrics.Status == GpuStatus.Throttling
                ? $"GPU temperature {metrics.TemperatureCelsius}°C - Performance throttling active"
                : $"GPU temperature {metrics.TemperatureCelsius}°C - Approaching thermal limit";
        }

        OnPropertyChanged(nameof(HasThermalIssue));
    }

    private void OnSafetyEvent(Prima.Core.SafetyEventArgs e)
    {
        Avalonia.Threading.Dispatcher.UIThread.Post(() => HandleSafetyEvent(e));
    }

    private async void HandleSafetyEvent(Prima.Core.SafetyEventArgs e)
    {
        AddLogMessage(e.Message);
        string reading = e.Snapshot?.Describe() ?? "device too hot";

        switch (e.Kind)
        {
            case Prima.Core.SafetyEventKind.Paused:
                if (IsTraining && !IsThermalPaused)
                {
                    IsThermalPaused = true;
                    IsPaused = true;
                    ThermalWarningMessage = $"Training PAUSED - {reading}";
                    ShowThermalWarning = true;
                    OnPropertyChanged(nameof(HasThermalIssue));

                    await _dialogService.ShowWarningAsync(
                        "Thermal Safety",
                        $"Training has been automatically paused due to critical temperature ({reading}).\n\n" +
                        "Training will automatically resume when the temperature drops to a safe level.");
                }

                break;

            case Prima.Core.SafetyEventKind.Resumed:
                if (IsThermalPaused)
                {
                    IsThermalPaused = false;
                    IsPaused = false;
                    ShowThermalWarning = false;
                    ThermalWarningMessage = "";
                    OnPropertyChanged(nameof(HasThermalIssue));

                    await _dialogService.ShowInfoAsync(
                        "Thermal Recovery",
                        $"Temperature has dropped to a safe level ({reading}). Training has been resumed.");
                }

                break;

            case Prima.Core.SafetyEventKind.ThrottleStarted:
            case Prima.Core.SafetyEventKind.Stopping:
            case Prima.Core.SafetyEventKind.CheckpointFailed:
                ThermalWarningMessage = e.Message;
                ShowThermalWarning = true;
                OnPropertyChanged(nameof(HasThermalIssue));
                break;

            case Prima.Core.SafetyEventKind.ThrottleEnded:
                if (!IsThermalPaused)
                {
                    ShowThermalWarning = false;
                    ThermalWarningMessage = "";
                    OnPropertyChanged(nameof(HasThermalIssue));
                }

                break;
        }
    }

    public override async void OnNavigatedTo()
    {
        await LoadAvailableDatasetsAsync();
        await LoadAvailableModelsAsync();
        RefreshDeviceInfo();
    }

    [RelayCommand]
    private void RefreshDeviceInfo()
    {
        HasGpuAvailable = _gpuMonitorService.IsGpuAvailable;

        if (HasGpuAvailable)
        {
            var metrics = _gpuMonitorService.GetCurrentMetrics();
            CurrentDeviceName = metrics.DeviceName;
            CurrentDeviceMemory = FormatBytes(metrics.MemoryTotalBytes);
            CurrentDeviceStatus = metrics.Status == GpuStatus.Normal ? "Ready" : metrics.Status.ToString();
        }
        else
        {
            CurrentDeviceName = "CPU Only";
            CurrentDeviceMemory = "";
            CurrentDeviceStatus = "No compatible GPU detected — training will use the CPU";
        }
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1024L * 1024 * 1024)
            return $"{bytes / (1024.0 * 1024 * 1024):F1} GB";
        if (bytes >= 1024L * 1024)
            return $"{bytes / (1024.0 * 1024):F1} MB";
        return $"{bytes} bytes";
    }

    private async Task LoadAvailableDatasetsAsync()
    {
        AvailableDatasets.Clear();
        await foreach (var dataset in _datasetRepository.GetAllAsync())
        {
            AvailableDatasets.Add(dataset);
        }
    }

    [RelayCommand]
    private async Task BrowseDataFolder()
    {
        var path = await _dialogService.PickFolderAsync("Select Training Data Folder");
        if (path != null)
        {
            SelectedDataPath = path;
            await AnalyzeDataFolder(path);
        }
    }

    [RelayCommand]
    private async Task BrowseVocabularyFile()
    {
        var path = await _dialogService.PickOpenFileAsync(
            "Select Vocabulary File",
            new[] { "Vocabulary Files|*.txt;*.json", "All Files|*.*" });

        if (path != null)
        {
            VocabularyPath = path;
        }
    }

    [RelayCommand]
    private async Task BrowseOutputPath()
    {
        var path = await _dialogService.PickSaveFileAsync(
            "Save Model",
            $"{ModelName}.bin",
            new[] { "Prima Binary|*.bin" });

        if (path != null)
        {
            AutoGenerateOutputPath = false; // User manually selected, disable auto-generate
            OutputPath = path;
        }
    }

    [RelayCommand(CanExecute = nameof(CanStartTraining))]
    private async Task StartTraining()
    {
        if (string.IsNullOrEmpty(SelectedDataPath) || string.IsNullOrEmpty(OutputPath))
        {
            await _dialogService.ShowErrorAsync("Validation Error", "Please select data source and output path.");
            return;
        }

        IsTraining = true;
        IsPaused = false;
        LossHistory.Clear();
        _lossPoints.Clear();
        TrainingLogMessages.Clear();
        IsLogExpanded = true;

        AddLogMessage($"Starting training for model: {ModelName}");
        AddLogMessage($"Data source: {SelectedDataPath} ({FileCount} files, {DataFormat})");
        AddLogMessage($"Architecture: {Layers} layers, {Heads} heads, {EmbeddingDim} embed dim");
        AddLogMessage($"Training: {Epochs} epochs, batch size {BatchSize}, LR {LearningRate:F5}");

        var config = new TrainingConfiguration(
            ModelName: ModelName,
            DataPath: SelectedDataPath,
            OutputPath: OutputPath,
            Epochs: Epochs,
            BatchSize: BatchSize,
            LearningRate: LearningRate,
            Layers: Layers,
            Heads: Heads,
            EmbeddingDim: EmbeddingDim,
            FeedForwardDim: FeedForwardDim,
            ContextLength: ContextLength,
            Dropout: Dropout,
            TokenizerType: "Byte",
            VocabularyPath: null,
            UseGpu: _gpuMonitorService.IsGpuAvailable,
            AddToLibrary: AddToLibrary
        );

        _trainingCts = new CancellationTokenSource();
        await _trainingService.StartTrainingAsync(config, _trainingCts.Token);
    }

    private bool CanStartTraining() => !IsTraining;

    [RelayCommand]
    private void PauseTraining()
    {
        if (IsTraining && !IsPaused)
        {
            _trainingService.PauseTraining();
            IsPaused = true;
        }
    }

    [RelayCommand]
    private void ResumeTraining()
    {
        if (IsTraining && IsPaused)
        {
            _trainingService.ResumeTraining();
            IsPaused = false;
        }
    }

    [RelayCommand]
    private async Task StopTraining()
    {
        if (!IsTraining) return;

        var confirmed = await _dialogService.ShowConfirmAsync(
            "Stop Training",
            "Are you sure you want to stop training? Progress will be lost.");

        if (confirmed)
        {
            _trainingService.CancelTraining();
        }
    }

    private async Task AnalyzeDataFolder(string path)
    {
        try
        {
            var allFiles = System.IO.Directory.GetFiles(path, "*.*", System.IO.SearchOption.AllDirectories);

            // Detect format based on file extensions
            var jsonlFiles = allFiles.Where(f =>
                f.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)).ToArray();

            var textFiles = allFiles.Where(f =>
                f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ||
                f.EndsWith(".text", StringComparison.OrdinalIgnoreCase)).ToArray();

            // Determine format
            string[] targetFiles;
            if (jsonlFiles.Length > 0 && jsonlFiles.Length >= textFiles.Length)
            {
                DataFormat = "JSONL";
                FileCount = jsonlFiles.Length;
                TotalSize = jsonlFiles.Sum(f => new System.IO.FileInfo(f).Length);
                targetFiles = jsonlFiles;
            }
            else if (textFiles.Length > 0)
            {
                DataFormat = "PlainText";
                FileCount = textFiles.Length;
                TotalSize = textFiles.Sum(f => new System.IO.FileInfo(f).Length);
                targetFiles = textFiles;
            }
            else
            {
                // Fallback: count all files
                DataFormat = "PlainText";
                FileCount = allFiles.Length;
                TotalSize = allFiles.Sum(f => new System.IO.FileInfo(f).Length);
                targetFiles = allFiles;
            }

            // Load preview from the first file
            await LoadDataPreviewAsync(targetFiles);
        }
        catch
        {
            FileCount = 0;
            TotalSize = 0;
            DataFormat = "PlainText";
            DataPreviewContent = "";
            HasDataPreview = false;
        }
    }

    private async Task LoadDataPreviewAsync(string[] files)
    {
        if (files.Length == 0)
        {
            DataPreviewContent = "";
            HasDataPreview = false;
            return;
        }

        try
        {
            var previewBuilder = new System.Text.StringBuilder();
            int linesRemaining = PreviewLineCount;
            int filesShown = 0;
            const int maxFilesToPreview = 3;

            foreach (var file in files.Take(maxFilesToPreview))
            {
                if (linesRemaining <= 0) break;

                if (filesShown > 0)
                {
                    previewBuilder.AppendLine();
                    previewBuilder.AppendLine($"--- {System.IO.Path.GetFileName(file)} ---");
                }
                else
                {
                    previewBuilder.AppendLine($"--- {System.IO.Path.GetFileName(file)} ---");
                }

                using var reader = new System.IO.StreamReader(file);
                int linesFromThisFile = 0;
                int maxLinesPerFile = Math.Min(linesRemaining, 8);

                bool hasMoreLines = false;
                while (linesFromThisFile < maxLinesPerFile)
                {
                    string? line = await reader.ReadLineAsync();
                    if (line == null)
                    {
                        break;
                    }

                    // Truncate long lines
                    if (line.Length > PreviewMaxCharsPerLine)
                    {
                        line = line.Substring(0, PreviewMaxCharsPerLine) + "...";
                    }

                    previewBuilder.AppendLine(line);
                    linesFromThisFile++;
                    linesRemaining--;
                }

                if (linesFromThisFile == maxLinesPerFile)
                {
                    hasMoreLines = await reader.ReadLineAsync() != null;
                }

                if (hasMoreLines)
                {
                    previewBuilder.AppendLine("...");
                }

                filesShown++;
            }

            if (files.Length > maxFilesToPreview)
            {
                previewBuilder.AppendLine();
                previewBuilder.AppendLine($"... and {files.Length - maxFilesToPreview} more files");
            }

            DataPreviewContent = previewBuilder.ToString().TrimEnd();
            HasDataPreview = !string.IsNullOrWhiteSpace(DataPreviewContent);
        }
        catch
        {
            DataPreviewContent = "Unable to preview data.";
            HasDataPreview = true;
        }
    }

    [RelayCommand]
    private void ToggleDataPreview()
    {
        IsPreviewExpanded = !IsPreviewExpanded;
    }

    private int _lastLoggedEpoch;
    private int _lastLoggedBatch;

    private void OnProgressUpdated(TrainingProgress progress)
    {
        // Log epoch start
        if (progress.CurrentEpoch != _lastLoggedEpoch && progress.CurrentBatch == 1)
        {
            AddLogMessage($"Epoch {progress.CurrentEpoch}/{progress.TotalEpochs} started");
            _lastLoggedEpoch = progress.CurrentEpoch;
        }

        // Log every 25% of batches or epoch completion
        int quarter = progress.TotalBatches / 4;
        if (quarter > 0 && progress.CurrentBatch % quarter == 0 && progress.CurrentBatch != _lastLoggedBatch)
        {
            AddLogMessage($"Epoch {progress.CurrentEpoch} - Batch {progress.CurrentBatch}/{progress.TotalBatches} - Loss: {progress.Loss:F4}");
            _lastLoggedBatch = progress.CurrentBatch;
        }

        CurrentEpoch = progress.CurrentEpoch;
        CurrentBatch = progress.CurrentBatch;
        TotalBatches = progress.TotalBatches;
        CurrentLoss = progress.Loss;
        AverageLoss = progress.RunningAverageLoss;
        TokensPerSecond = progress.TokensPerSecond;
        ElapsedTime = progress.Elapsed.ToString(@"hh\:mm\:ss");
        EstimatedRemaining = progress.EstimatedRemaining?.ToString(@"hh\:mm\:ss") ?? "--:--:--";

        EpochProgress = (double)progress.CurrentEpoch / progress.TotalEpochs * 100;
        BatchProgress = (double)progress.CurrentBatch / progress.TotalBatches * 100;

        LossHistory.Add(progress.Loss);

        // Add point to chart (limit to last 100 points for performance)
        int batchNumber = (progress.CurrentEpoch - 1) * progress.TotalBatches + progress.CurrentBatch;
        _lossPoints.Add(new ObservablePoint(batchNumber, progress.Loss));
        if (_lossPoints.Count > 200)
        {
            _lossPoints.RemoveAt(0);
        }
    }

    private void OnTrainingCompleted(TrainingResult result)
    {
        IsTraining = false;
        IsPaused = false;
        _lastLoggedEpoch = 0;
        _lastLoggedBatch = 0;

        if (result.Success)
        {
            TrainingComplete = true;
            CompletedModelPath = result.ModelPath;
            FinalLoss = result.FinalLoss;
            CompletionDuration = result.Duration.ToString(@"hh\:mm\:ss");

            AddLogMessage("=== Training Complete ===");
            AddLogMessage($"Final loss: {result.FinalLoss:F4}");
            AddLogMessage($"Total duration: {CompletionDuration}");
            AddLogMessage($"Model saved to: {result.ModelPath}");
        }
        else if (!string.IsNullOrEmpty(result.ErrorMessage))
        {
            AddLogMessage($"ERROR: Training failed - {result.ErrorMessage}");
            _ = _dialogService.ShowErrorAsync("Training Failed", result.ErrorMessage);
        }
        else
        {
            AddLogMessage("Training was cancelled");
        }
    }

    [RelayCommand]
    private void OpenInModelLibrary()
    {
        _navigationService.NavigateTo("models");
    }

    [RelayCommand]
    private void TestWithInference()
    {
        // TODO: Pass the model path to InferenceViewModel
        _navigationService.NavigateTo("inference");
    }

    [RelayCommand]
    private void TrainAnother()
    {
        TrainingComplete = false;
        CompletedModelPath = null;
        LossHistory.Clear();
        _lossPoints.Clear();
    }

    [RelayCommand]
    private void OpenAdvancedSafetySettings()
    {
        // Navigate to settings page - safety section
        _navigationService.NavigateTo("settings");
    }

    protected override void OnDispose()
    {
        _trainingService.ProgressUpdated -= OnProgressUpdated;
        _trainingService.TrainingCompleted -= OnTrainingCompleted;
        _gpuMonitorService.MetricsUpdated -= OnGpuMetricsUpdated;
        _trainingService.SafetyEventRaised -= OnSafetyEvent;
        _trainingCts?.Dispose();
    }
}
