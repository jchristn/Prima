using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Prima.Workbench.Data;
using Prima.Workbench.Models;
using Prima.Workbench.Services;
using Prima.Workbench.Utilities;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Prima.Workbench.ViewModels;

public partial class TrainingViewModel : WorkspaceViewModel
{
    private readonly ITrainingService _trainingService;
    private readonly IDialogService _dialogService;
    private readonly IDatasetRepository _datasetRepository;
    private readonly IModelRepository _modelRepository;
    private readonly IGpuMonitorService _gpuMonitorService;
    private readonly INavigationService _navigationService;
    private readonly IUiDispatcher _dispatcher;
    private readonly string _modelsFolder;
    private CancellationTokenSource? _trainingCts;

    public override string Title => "Training";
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
                               && Data.HasData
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
        else if (!System.IO.Directory.Exists(SelectedDataPath) && !System.IO.File.Exists(SelectedDataPath))
        {
            DataPathError = "The selected file or folder does not exist";
        }
        else
        {
            // Problems found while reading the data (no usable files, bad JSONL) are shown by the data panel.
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

    partial void OnAutoGenerateOutputPathChanged(bool value)
    {
        if (value)
        {
            SelectedOutputModel = null;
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

        // Create directory if it doesn't exist
        Directory.CreateDirectory(_modelsFolder);

        // Generate filename: ModelName_YYYYMMDD_HHmmss.bin
        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var safeName = Regex.Replace(ModelName, @"[^a-zA-Z0-9_-]", "_");
        var fileName = $"{safeName}_{timestamp}.bin";

        OutputPath = Path.Combine(_modelsFolder, fileName);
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
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWordTokenizer), nameof(IsVocabularySizeEditable), nameof(TokenizerHelpText), nameof(VocabularySizeHelpText))]
    private string _tokenizerType = "Byte";

    /// <summary>Optional ready-made word list (Word tokenizer only). Empty builds the vocabulary from the training data.</summary>
    [ObservableProperty] private string? _vocabularyPath;

    /// <summary>Shown for tokenizers whose vocabulary size is not chosen (Byte, Character).</summary>
    [ObservableProperty] private string _vocabularySizeDisplay = "259";

    /// <summary>Maximum (Word) or target (BPE) vocabulary size used when building the vocabulary from the data.</summary>
    [ObservableProperty] private int _vocabularySize = Prima.Core.TokenizerBuildOptions.DefaultBpeVocabularySize;

    public bool IsWordTokenizer => TokenizerType == "Word";
    public bool IsVocabularySizeEditable => TokenizerType is "Word" or "BPE";

    public string TokenizerHelpText => TokenizerType switch
    {
        "Character" => "Learns its characters from your data.",
        "Word" => "Learns its words from your data.",
        "BPE" => "Learns word pieces from your data.",
        _ => "Byte works for any text.",
    };

    public string VocabularySizeHelpText => TokenizerType switch
    {
        "Word" => "The most frequent words are kept.",
        "BPE" => "Stops early on small datasets.",
        "Character" => "Every character in your data.",
        _ => "Always 259.",
    };

    /// <summary>The data the model will learn from, and the JSONL options.</summary>
    public TrainingDataSelectionViewModel Data { get; } = new();

    // Device & Safety Configuration
    [ObservableProperty] private string _deviceType = "Auto";
    [ObservableProperty] private string _safetyMode = "Balanced";
    [ObservableProperty] private bool _thermalProtectionEnabled = true;

    // Device Info Display
    [ObservableProperty] private string _currentDeviceName = "Detecting...";
    [ObservableProperty] private string _currentDeviceMemory = "";
    [ObservableProperty] private string _currentDeviceStatus = "";
    [ObservableProperty] private bool _hasGpuAvailable;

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
        VocabularySizeDisplay = value switch
        {
            "Character" => "From your data",
            _ => "259",
        };

        if (value == "Word")
        {
            VocabularySize = Prima.Core.TokenizerBuildOptions.DefaultWordVocabularySize;
        }
        else if (value == "BPE")
        {
            VocabularySize = Prima.Core.TokenizerBuildOptions.DefaultBpeVocabularySize;
        }
    }

    // Data Source
    [ObservableProperty] private string? _selectedDataPath;

    partial void OnSelectedDataPathChanged(string? value)
    {
        ValidateDataPath();
        _ = AnalyzeSelectedDataAsync(value);
    }

    private async Task AnalyzeSelectedDataAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            Data.Clear();
            DataPreviewContent = "";
            HasDataPreview = false;
            return;
        }

        await Data.AnalyzeAsync(path);
        if (path != SelectedDataPath)
        {
            return;
        }

        ValidateDataPath();
        await LoadDataPreviewAsync(Data.TrainingFiles.ToArray());
    }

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
        }
    }

    // Model Library Integration (for output selection)
    public ObservableCollection<ModelEntry> AvailableModels { get; } = new();
    [ObservableProperty] private ModelEntry? _selectedOutputModel;
    [ObservableProperty] private bool _overwriteExistingModel;

    partial void OnSelectedOutputModelChanged(ModelEntry? oldValue, ModelEntry? newValue)
    {
        if (newValue != null)
        {
            OutputPath = newValue.FilePath;
            AutoGenerateOutputPath = false;
            OverwriteExistingModel = true;
        }
        else
        {
            OverwriteExistingModel = false;
            if (oldValue != null && OutputPath == oldValue.FilePath)
            {
                AutoGenerateOutputPath = true; // No longer replacing that model, so stop pointing at its file
            }
        }
    }

    private async Task LoadAvailableModelsAsync()
    {
        await AvailableModels.ReplaceWithAsync(_modelRepository.GetByFormatAsync(ModelFormat.PrimaBinary));
    }

    // Output
    [ObservableProperty] private string? _outputPath;

    partial void OnOutputPathChanged(string? value) => ValidateOutputPath();

    [ObservableProperty] private bool _addToLibrary = true;

    // Training Progress
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowConfiguration))]
    [NotifyCanExecuteChangedFor(nameof(StartTrainingCommand))]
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

    /// <summary>The file (or JSONL record) being trained on, with its place in the run, e.g. "notes.txt (2 of 5)".</summary>
    [ObservableProperty] private string _currentFileText = "";

    // Loss History for Chart
    /// <summary>The most recent points of the loss chart: overall batch number and loss.</summary>
    public ObservableCollection<LossPoint> LossPoints { get; } = new();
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

    public TrainingViewModel(
        ITrainingService trainingService,
        IDialogService dialogService,
        IDatasetRepository datasetRepository,
        IModelRepository modelRepository,
        IGpuMonitorService gpuMonitorService,
        INavigationService navigationService,
        IUiDispatcher? dispatcher = null,
        IPrimaDatabase? database = null)
    {
        _dispatcher = dispatcher ?? ImmediateUiDispatcher.Instance;
        _modelsFolder = database?.DefaultModelPath ?? Path.Combine(Hosting.WorkbenchHost.DefaultDataPath, "Models");
        _trainingService = trainingService;
        _dialogService = dialogService;
        _datasetRepository = datasetRepository;
        _modelRepository = modelRepository;
        _gpuMonitorService = gpuMonitorService;
        _navigationService = navigationService;

        _trainingService.ProgressUpdated += OnProgressUpdated;
        _trainingService.TrainingCompleted += OnTrainingCompleted;

        // GPU readings drive the temperature display; the shared Prima.Core safety governor (inside training)
        // throttles, pauses at critical temperature and resumes, and reports what it did through SafetyEventRaised.
        _gpuMonitorService.MetricsUpdated += OnGpuMetricsUpdated;
        _trainingService.SafetyEventRaised += OnSafetyEvent;
    }

    private void OnGpuMetricsUpdated(GpuMetrics metrics)
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.Post(() => OnGpuMetricsUpdated(metrics));
            return;
        }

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
        _dispatcher.Post(() => HandleSafetyEvent(e));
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
        if (AutoGenerateOutputPath && string.IsNullOrEmpty(OutputPath))
        {
            AutoGenerateOutput();
        }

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
        else if (Prima.Core.RngUtilities.IsMpsAvailable)
        {
            HasGpuAvailable = true;
            CurrentDeviceName = "Apple GPU (Metal)";
            CurrentDeviceMemory = "";
            CurrentDeviceStatus = "Ready · shares system memory";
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
        await AvailableDatasets.ReplaceWithAsync(_datasetRepository.GetAllAsync());

        // Keep the picker in step with data chosen elsewhere (for example the Data Library's Train button).
        if (SelectedDataset == null && !string.IsNullOrWhiteSpace(SelectedDataPath))
        {
            var match = AvailableDatasets.FirstOrDefault(d => PathsEqual(d.Path, SelectedDataPath));
            if (match != null)
            {
                SelectedDataset = match;
            }
        }
    }

    private static bool PathsEqual(string? a, string? b)
    {
        if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b))
        {
            return false;
        }

        try
        {
            return string.Equals(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
                StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Accepts a dataset (or a file/folder path) from another screen, such as the Data Library's Train button.
    /// </summary>
    public override void ApplyNavigationParameter(object parameter)
    {
        if (IsTraining)
        {
            return;
        }

        if (TrainingComplete)
        {
            TrainAnother();
        }

        switch (parameter)
        {
            case DatasetEntry dataset:
                SelectedDataset = AvailableDatasets.FirstOrDefault(d => d.Id == dataset.Id);
                SelectedDataPath = dataset.Path;
                break;
            case string path:
                SelectedDataset = null;
                SelectedDataPath = path;
                break;
        }
    }

    [RelayCommand]
    private async Task BrowseDataFolder()
    {
        var path = await _dialogService.PickFolderAsync("Select Training Data Folder");
        if (path != null)
        {
            SelectedDataset = null;
            SelectedDataPath = path;
        }
    }

    [RelayCommand]
    private async Task BrowseVocabularyFile()
    {
        var path = await _dialogService.PickOpenFileAsync(
            "Select Word List",
            new[] { "Text Files|*.txt", "All Files|*.*" });

        if (path != null)
        {
            VocabularyPath = path;
        }
    }

    [RelayCommand]
    private void ClearVocabularyFile()
    {
        VocabularyPath = null;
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

        if (Data.IsAnalyzing || Data.Path != SelectedDataPath)
        {
            await Data.AnalyzeAsync(SelectedDataPath);
        }

        var dataProblem = Data.ValidateForTraining();
        if (dataProblem != null)
        {
            await _dialogService.ShowErrorAsync("Training Data", dataProblem);
            return;
        }

        if (Heads <= 0 || EmbeddingDim % Heads != 0)
        {
            await _dialogService.ShowErrorAsync("Model Settings",
                $"The embedding size ({EmbeddingDim}) must divide evenly by the number of attention heads ({Heads}). For example 128 with 4 heads, or 256 with 8.");
            return;
        }

        if (IsWordTokenizer && !string.IsNullOrWhiteSpace(VocabularyPath) && !File.Exists(VocabularyPath))
        {
            await _dialogService.ShowErrorAsync("Tokenizer", $"The word list file was not found:\n{VocabularyPath}");
            return;
        }

        IsTraining = true;
        IsPaused = false;
        LossHistory.Clear();
        LossPoints.Clear();
        TrainingLogMessages.Clear();
        CurrentFileText = "";
        IsLogExpanded = true;

        AddLogMessage($"Starting training for model: {ModelName}");
        AddLogMessage($"Data source: {SelectedDataPath} ({Data.FileCount} files, {Data.FormatLabel})");
        if (Data.IsJsonl)
        {
            AddLogMessage($"JSONL: {Data.SelectedSplit?.Label}; {Data.RecordSummary}");
        }

        AddLogMessage($"Architecture: {Layers} layers, {Heads} heads, {EmbeddingDim} embed dim");
        AddLogMessage($"Tokenizer: {TokenizerType}" + (IsVocabularySizeEditable ? $" (vocabulary up to {VocabularySize:N0})" : string.Empty));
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
            TokenizerType: TokenizerType,
            VocabularyPath: IsWordTokenizer && !string.IsNullOrWhiteSpace(VocabularyPath) ? VocabularyPath : null,
            UseGpu: DeviceType != "CPU",
            AddToLibrary: AddToLibrary,
            TokenizerVocabularySize: IsVocabularySizeEditable ? VocabularySize : 0,
            JsonlOptions: Data.BuildJsonlOptions(),
            SafetyMode: SafetyMode,
            ThermalProtectionEnabled: ThermalProtectionEnabled,
            Device: DeviceType
        );

        if (await _trainingService.FindInterruptedRunAsync(config) is { } checkpoint)
        {
            var metadata = checkpoint.Metadata;
            int choice = await _dialogService.ShowChoiceAsync(
                "Continue the Interrupted Run?",
                $"Training of \"{metadata.ModelName}\" with these settings stopped in epoch {metadata.Epoch} of {metadata.TotalEpochs} " +
                $"(checkpoint from {metadata.CreatedUtc.ToLocalTime():g}). You can continue where it stopped, or start over.",
                ["Continue", "Start over"]);
            if (choice < 0)
            {
                IsTraining = false;
                return;
            }

            if (choice == 0)
            {
                config = config with { ResumeCheckpointPath = checkpoint.Directory };
                AddLogMessage($"Continuing from {checkpoint.Directory}");
            }
            else
            {
                checkpoint.Dismiss(); // Do not ask about this run again
            }
        }

        _trainingCts?.Dispose();
        _trainingCts = new CancellationTokenSource();
        var result = await _trainingService.StartTrainingAsync(config, _trainingCts.Token);

        // The service reports most outcomes through TrainingCompleted; make sure the form never stays stuck.
        if (IsTraining)
        {
            OnTrainingCompleted(result);
        }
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
            "Stop training? A checkpoint is saved so that you can continue later by starting training again with the same settings and data.");

        if (confirmed)
        {
            _trainingService.CancelTraining();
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

    /// <summary>
    /// Describes the file a progress report is about, e.g. "notes.txt (2 of 5)". Empty when it names none.
    /// </summary>
    /// <param name="progress">The progress report.</param>
    /// <returns>The description.</returns>
    public static string DescribeFile(TrainingProgress progress)
    {
        if (string.IsNullOrEmpty(progress.CurrentFile))
        {
            return "";
        }

        if (progress.FileCount <= 1)
        {
            return progress.CurrentFile;
        }

        return string.Format(System.Globalization.CultureInfo.CurrentCulture, "{0} ({1:N0} of {2:N0})", progress.CurrentFile, progress.FileNumber, progress.FileCount);
    }
    private int _lastLoggedBatch;

    private void OnProgressUpdated(TrainingProgress progress)
    {
        // Progress arrives on the training thread; update bound state on the UI thread.
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.Post(() => OnProgressUpdated(progress));
            return;
        }

        // Fine-tuning shares the training service; ignore runs this screen did not start.
        if (!IsTraining)
        {
            return;
        }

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

        EpochProgress = progress.Fraction * 100;
        BatchProgress = (double)progress.CurrentBatch / progress.TotalBatches * 100;
        CurrentFileText = DescribeFile(progress);

        if (progress.Loss <= 0 || !progress.HasNewLoss)
        {
            return; // Nothing new to draw
        }

        LossHistory.Add(progress.Loss);

        // The chart shows the whole run. When it has many points, every other older one goes.
        LossPoints.Add(new LossPoint(progress.BatchesTrained, progress.Loss));
        if (LossPoints.Count > 300)
        {
            for (int i = LossPoints.Count - 2; i > 0; i -= 2)
            {
                LossPoints.RemoveAt(i);
            }
        }
    }

    private void OnTrainingCompleted(TrainingResult result)
    {
        if (!_dispatcher.CheckAccess())
        {
            _dispatcher.Post(() => OnTrainingCompleted(result));
            return;
        }

        if (!IsTraining)
        {
            return;
        }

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
        else if (result.Cancelled)
        {
            // Stopping was asked for and confirmed, so it is no failure.
            AddLogMessage("Training was stopped");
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
        _navigationService.NavigateTo("inference", CompletedModelPath);
    }

    [RelayCommand]
    private void TrainAnother()
    {
        TrainingComplete = false;
        CompletedModelPath = null;
        LossHistory.Clear();
        LossPoints.Clear();

        if (AutoGenerateOutputPath)
        {
            AutoGenerateOutput(); // A new name, so the next run does not overwrite the model just trained
        }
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
