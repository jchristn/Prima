using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Material.Icons;
using Prima.Core;
using Prima.Desktop.Data;
using Prima.Desktop.Services;
using SkiaSharp;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Prima.Desktop.ViewModels;

public partial class FineTuningViewModel : WorkspaceViewModel
{
    private readonly ITrainingService _trainingService;
    private readonly IDialogService _dialogService;
    private readonly IModelRepository _modelRepository;
    private readonly IDatasetRepository _datasetRepository;
    private readonly IGpuMonitorService _gpuMonitorService;
    private readonly INavigationService _navigationService;
    private ModelMetadata? _loadedMetadata;

    public override string Title => "Fine-Tuning";
    public override MaterialIconKind Icon => MaterialIconKind.Tune;
    public override string NavigationKey => "finetuning";

    // Base Model
    [ObservableProperty] private string? _baseModelPath;
    [ObservableProperty] private string _baseModelInfo = "No model selected";
    [ObservableProperty] private bool _isBaseModelLoaded;

    // Base Model Metadata Display
    [ObservableProperty] private string _baseModelName = "";
    [ObservableProperty] private string _baseModelArchitecture = "";
    [ObservableProperty] private string _baseModelTokenizer = "";
    [ObservableProperty] private string _baseModelContextSize = "";
    [ObservableProperty] private string _baseModelFileSize = "";

    // Model Library Integration
    public ObservableCollection<ModelEntry> AvailableModels { get; } = new();
    [ObservableProperty] private ModelEntry? _selectedLibraryModel;

    // Fine-Tuning Configuration
    [ObservableProperty] private int _epochs = 5;
    [ObservableProperty] private float _learningRate = 0.0001f;
    [ObservableProperty] private int _batchSize = 16;
    [ObservableProperty] private bool _useRecommendedSettings = true;

    // Data Compatibility Warning
    [ObservableProperty] private string? _dataCompatibilityWarning;
    public bool HasDataCompatibilityWarning => !string.IsNullOrEmpty(DataCompatibilityWarning);

    // Data Source
    [ObservableProperty] private string? _selectedDataPath;
    [ObservableProperty] private int _fileCount;
    [ObservableProperty] private long _totalSize;
    [ObservableProperty] private string _dataFormat = "PlainText";

    // Data Library Integration
    public ObservableCollection<DatasetEntry> AvailableDatasets { get; } = new();
    [ObservableProperty] private DatasetEntry? _selectedDataset;

    // Output
    [ObservableProperty] private string? _outputPath;
    [ObservableProperty] private bool _createNewModel = true;
    [ObservableProperty] private bool _addToLibrary = true;

    // Training Progress
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowConfiguration))]
    private bool _isTraining;

    [ObservableProperty] private bool _isPaused;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowConfiguration))]
    private bool _trainingComplete;

    [ObservableProperty] private string? _completedModelPath;
    [ObservableProperty] private float _finalLoss;
    [ObservableProperty] private string _completionDuration = "";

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

    public ISeries[] LossChartSeries { get; }

    public Axis[] LossChartXAxes { get; } =
    [
        new Axis
        {
            Name = "Batch",
            NamePaint = new SolidColorPaint(SKColors.Gray),
            LabelsPaint = new SolidColorPaint(SKColors.Gray),
            MinLimit = 0
        }
    ];

    public Axis[] LossChartYAxes { get; } =
    [
        new Axis
        {
            Name = "Loss",
            NamePaint = new SolidColorPaint(SKColors.Gray),
            LabelsPaint = new SolidColorPaint(SKColors.Gray),
            MinLimit = 0
        }
    ];

    public FineTuningViewModel(
        ITrainingService trainingService,
        IDialogService dialogService,
        IModelRepository modelRepository,
        IDatasetRepository datasetRepository,
        IGpuMonitorService gpuMonitorService,
        INavigationService navigationService)
    {
        _trainingService = trainingService;
        _dialogService = dialogService;
        _modelRepository = modelRepository;
        _datasetRepository = datasetRepository;
        _gpuMonitorService = gpuMonitorService;
        _navigationService = navigationService;

        // Initialize loss chart series
        LossChartSeries =
        [
            new LineSeries<ObservablePoint>
            {
                Values = _lossPoints,
                Fill = null,
                Stroke = new SolidColorPaint(SKColors.MediumPurple, 2),
                GeometrySize = 4,
                GeometryStroke = new SolidColorPaint(SKColors.MediumPurple, 2),
                LineSmoothness = 0.3
            }
        ];

        _trainingService.ProgressUpdated += OnProgressUpdated;
        _trainingService.TrainingCompleted += OnTrainingCompleted;
    }

    public override async void OnNavigatedTo()
    {
        await LoadAvailableModelsAsync();
        await LoadAvailableDatasetsAsync();
    }

    private async Task LoadAvailableModelsAsync()
    {
        AvailableModels.Clear();
        await foreach (var model in _modelRepository.GetByFormatAsync(ModelFormat.PrimaBinary))
        {
            AvailableModels.Add(model);
        }
    }

    private async Task LoadAvailableDatasetsAsync()
    {
        AvailableDatasets.Clear();
        await foreach (var dataset in _datasetRepository.GetAllAsync())
        {
            AvailableDatasets.Add(dataset);
        }
    }

    partial void OnSelectedLibraryModelChanged(ModelEntry? value)
    {
        if (value != null)
        {
            BaseModelPath = value.FilePath;
            LoadModelMetadata(value.FilePath);
            ValidateDataCompatibility();
        }
    }

    partial void OnSelectedDatasetChanged(DatasetEntry? value)
    {
        if (value != null)
        {
            SelectedDataPath = value.Path;
            DataFormat = value.Format.ToString();
            FileCount = value.FileCount;
            TotalSize = value.TotalSize;
        }
        ValidateDataCompatibility();
    }

    /// <summary>
    /// Validates that the selected dataset is compatible with the base model's tokenizer.
    /// </summary>
    private void ValidateDataCompatibility()
    {
        DataCompatibilityWarning = null;

        if (_loadedMetadata == null || SelectedDataset == null)
        {
            OnPropertyChanged(nameof(HasDataCompatibilityWarning));
            return;
        }

        var tokenizerType = _loadedMetadata.TokenizerType.ToString();

        // Check for potential compatibility issues
        var warnings = new List<string>();

        // Byte tokenizer works with everything
        if (tokenizerType != "Byte")
        {
            // Character tokenizer may have issues with JSONL that has unicode
            if (tokenizerType == "Character" && SelectedDataset.Format == DatasetFormat.JSONL)
            {
                warnings.Add("Character tokenizer may produce different results with JSONL format data.");
            }

            // Word tokenizer needs consistent vocabulary
            if (tokenizerType == "Word")
            {
                warnings.Add("Word tokenizer requires vocabulary consistency. Ensure fine-tuning data uses similar vocabulary to original training.");
            }

            // BPE tokenizer is generally compatible but warn about domain shift
            if (tokenizerType == "BPE")
            {
                warnings.Add("BPE tokenizer was trained on original data. Fine-tuning data from a different domain may have suboptimal tokenization.");
            }
        }

        if (warnings.Count > 0)
        {
            DataCompatibilityWarning = string.Join(" ", warnings);
        }

        OnPropertyChanged(nameof(HasDataCompatibilityWarning));
    }

    partial void OnUseRecommendedSettingsChanged(bool value)
    {
        if (value)
        {
            Epochs = 5;
            LearningRate = 0.0001f;
            BatchSize = 16;
        }
    }

    [RelayCommand]
    private async Task BrowseBaseModel()
    {
        var path = await _dialogService.PickOpenFileAsync(
            "Select Base Model",
            new[] { "Prima Binary|*.bin" });

        if (path != null)
        {
            BaseModelPath = path;
            LoadModelMetadata(path);
        }
    }

    private void LoadModelMetadata(string modelPath)
    {
        try
        {
            // Get metadata file path (same name as model but .json)
            var metadataPath = Path.ChangeExtension(modelPath, ".json");

            if (File.Exists(metadataPath))
            {
                _loadedMetadata = ModelSerializer.LoadMetadata(metadataPath);
                var config = _loadedMetadata.Configuration;

                BaseModelName = config.ModelName;
                BaseModelArchitecture = $"{config.NumberOfLayers} layers, {config.NumberOfHeads} heads, {config.EmbeddingDimension} embedding, {config.FeedForwardDimension} FF";
                BaseModelTokenizer = $"{_loadedMetadata.TokenizerType} ({config.VocabularySize} tokens)";
                BaseModelContextSize = $"{config.ContextSize} tokens";
                BaseModelInfo = $"Model: {config.ModelName}";
                IsBaseModelLoaded = true;
            }
            else
            {
                // No metadata file found - use basic info from filename
                BaseModelName = Path.GetFileNameWithoutExtension(modelPath);
                BaseModelArchitecture = "(metadata not available)";
                BaseModelTokenizer = "(metadata not available)";
                BaseModelContextSize = "(metadata not available)";
                BaseModelInfo = $"Loaded: {BaseModelName} (no metadata file)";
                IsBaseModelLoaded = true;
                _loadedMetadata = null;
            }

            // Get file size
            var fileInfo = new FileInfo(modelPath);
            BaseModelFileSize = FormatFileSize(fileInfo.Length);
        }
        catch (Exception ex)
        {
            BaseModelInfo = $"Error loading model: {ex.Message}";
            IsBaseModelLoaded = false;
            _loadedMetadata = null;
        }
    }

    private static string FormatFileSize(long bytes)
    {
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

    [RelayCommand]
    private async Task BrowseDataFolder()
    {
        var path = await _dialogService.PickFolderAsync("Select Fine-Tuning Data");
        if (path != null)
        {
            SelectedDataPath = path;
            AnalyzeDataFolder(path);
        }
    }

    [RelayCommand]
    private async Task BrowseOutputPath()
    {
        var path = await _dialogService.PickSaveFileAsync(
            "Save Fine-Tuned Model",
            $"{System.IO.Path.GetFileNameWithoutExtension(BaseModelPath)}_finetuned.bin",
            new[] { "Prima Binary|*.bin" });

        if (path != null)
        {
            OutputPath = path;
        }
    }

    [RelayCommand(CanExecute = nameof(CanStartFineTuning))]
    private async Task StartFineTuning()
    {
        if (!IsBaseModelLoaded || string.IsNullOrEmpty(SelectedDataPath))
        {
            await _dialogService.ShowErrorAsync("Validation Error",
                "Please select a base model and data source.");
            return;
        }

        // Determine output path based on CreateNewModel option
        string effectiveOutputPath;
        if (CreateNewModel)
        {
            if (string.IsNullOrEmpty(OutputPath))
            {
                await _dialogService.ShowErrorAsync("Validation Error",
                    "Please select an output path for the new model.");
                return;
            }
            effectiveOutputPath = OutputPath;
        }
        else
        {
            // Overwrite mode - use base model path as output
            effectiveOutputPath = BaseModelPath!;

            // Confirm overwrite
            var confirmed = await _dialogService.ShowConfirmAsync(
                "Overwrite Base Model",
                $"This will overwrite the existing model at:\n{BaseModelPath}\n\nAre you sure you want to continue? The original model will be lost.");

            if (!confirmed)
            {
                return;
            }
        }

        IsTraining = true;
        IsPaused = false;
        LossHistory.Clear();
        _lossPoints.Clear();

        // Use loaded metadata if available, otherwise use defaults
        int layers = _loadedMetadata?.Configuration.NumberOfLayers ?? 6;
        int heads = _loadedMetadata?.Configuration.NumberOfHeads ?? 8;
        int embeddingDim = _loadedMetadata?.Configuration.EmbeddingDimension ?? 256;
        int ffDim = _loadedMetadata?.Configuration.FeedForwardDimension ?? 1024;
        int contextLength = _loadedMetadata?.Configuration.ContextSize ?? 512;
        string tokenizerType = _loadedMetadata?.TokenizerType.ToString() ?? "Byte";

        // For overwrite mode, don't create a new library entry (the model already exists in library)
        bool shouldAddToLibrary = CreateNewModel && AddToLibrary;

        var config = new TrainingConfiguration(
            ModelName: Path.GetFileNameWithoutExtension(effectiveOutputPath),
            DataPath: SelectedDataPath,
            OutputPath: effectiveOutputPath,
            Epochs: Epochs,
            BatchSize: BatchSize,
            LearningRate: LearningRate,
            Layers: layers,
            Heads: heads,
            EmbeddingDim: embeddingDim,
            FeedForwardDim: ffDim,
            ContextLength: contextLength,
            Dropout: 0.1f,
            TokenizerType: tokenizerType,
            VocabularyPath: null,
            UseGpu: _gpuMonitorService.IsGpuAvailable,
            AddToLibrary: shouldAddToLibrary,
            BaseModelPath: BaseModelPath // Pass base model for fine-tuning
        );

        await _trainingService.StartFineTuningAsync(config);
    }

    private bool CanStartFineTuning() => IsBaseModelLoaded && !IsTraining;

    [RelayCommand]
    private async Task StopFineTuning()
    {
        if (!IsTraining) return;

        var confirmed = await _dialogService.ShowConfirmAsync(
            "Stop Fine-Tuning",
            "Are you sure you want to stop fine-tuning? Progress will be lost.");

        if (confirmed)
        {
            _trainingService.CancelTraining();
        }
    }

    private void AnalyzeDataFolder(string path)
    {
        try
        {
            var files = System.IO.Directory.GetFiles(path, "*.*", System.IO.SearchOption.AllDirectories);
            FileCount = files.Length;
            TotalSize = 0;
            foreach (var file in files)
            {
                TotalSize += new System.IO.FileInfo(file).Length;
            }
        }
        catch
        {
            FileCount = 0;
            TotalSize = 0;
        }
    }

    private void OnProgressUpdated(TrainingProgress progress)
    {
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

        // Add point to chart (limit to last 200 points for performance)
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

        if (result.Success)
        {
            TrainingComplete = true;
            CompletedModelPath = result.ModelPath;
            FinalLoss = result.FinalLoss;
            CompletionDuration = result.Duration.ToString(@"hh\:mm\:ss");
        }
        else if (!string.IsNullOrEmpty(result.ErrorMessage))
        {
            _ = _dialogService.ShowErrorAsync("Fine-Tuning Failed", result.ErrorMessage);
        }
    }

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
    private void OpenInModelLibrary()
    {
        _navigationService.NavigateTo("models");
    }

    [RelayCommand]
    private void TestWithInference()
    {
        _navigationService.NavigateTo("inference");
    }

    [RelayCommand]
    private void FineTuneAnother()
    {
        TrainingComplete = false;
        CompletedModelPath = null;
        LossHistory.Clear();
        _lossPoints.Clear();
        // Reset base model selection
        BaseModelPath = null;
        BaseModelInfo = "No model selected";
        IsBaseModelLoaded = false;
        _loadedMetadata = null;
        SelectedLibraryModel = null;
    }

    protected override void OnDispose()
    {
        _trainingService.ProgressUpdated -= OnProgressUpdated;
        _trainingService.TrainingCompleted -= OnTrainingCompleted;
    }
}
