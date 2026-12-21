using Avalonia.Threading;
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
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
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
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartFineTuningCommand))]
    private bool _isBaseModelLoaded;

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

    /// <summary>The data the model will learn from, and the JSONL options.</summary>
    public TrainingDataSelectionViewModel Data { get; } = new();

    // True while OutputPath holds the automatic "<base>_finetuned.bin" name (not one the user picked)
    private bool _outputPathIsAutomatic = true;

    partial void OnSelectedDataPathChanged(string? value)
    {
        _ = AnalyzeSelectedDataAsync(value);
    }

    private async Task AnalyzeSelectedDataAsync(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            Data.Clear();
        }
        else
        {
            await Data.AnalyzeAsync(path);
        }

        ValidateDataCompatibility();
    }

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
    [NotifyCanExecuteChangedFor(nameof(StartFineTuningCommand))]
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

    /// <summary>
    /// Accepts a base model (Model Library's Fine-tune button) or a dataset (Data Library) from another screen.
    /// </summary>
    public override void ApplyNavigationParameter(object parameter)
    {
        if (IsTraining)
        {
            return;
        }

        if (TrainingComplete)
        {
            FineTuneAnother();
        }

        switch (parameter)
        {
            case ModelEntry model:
                SelectedLibraryModel = AvailableModels.FirstOrDefault(m => m.Id == model.Id);
                if (SelectedLibraryModel == null)
                {
                    SelectBaseModel(model.FilePath);
                }

                break;
            case DatasetEntry dataset:
                SelectedDataset = AvailableDatasets.FirstOrDefault(d => d.Id == dataset.Id);
                SelectedDataPath = dataset.Path;
                break;
            case string path when path.EndsWith(".bin", StringComparison.OrdinalIgnoreCase):
                SelectedLibraryModel = null;
                SelectBaseModel(path);
                break;
            case string path:
                SelectedDataset = null;
                SelectedDataPath = path;
                break;
        }
    }

    private async Task LoadAvailableModelsAsync()
    {
        AvailableModels.Clear();
        await foreach (var model in _modelRepository.GetByFormatAsync(ModelFormat.PrimaBinary))
        {
            AvailableModels.Add(model);
        }

        // Keep the picker in step with a base model chosen elsewhere
        if (SelectedLibraryModel == null && !string.IsNullOrEmpty(BaseModelPath))
        {
            var match = AvailableModels.FirstOrDefault(m => string.Equals(m.FilePath, BaseModelPath, StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                SelectedLibraryModel = match;
            }
        }
    }

    private async Task LoadAvailableDatasetsAsync()
    {
        AvailableDatasets.Clear();
        await foreach (var dataset in _datasetRepository.GetAllAsync())
        {
            AvailableDatasets.Add(dataset);
        }

        if (SelectedDataset == null && !string.IsNullOrEmpty(SelectedDataPath))
        {
            var match = AvailableDatasets.FirstOrDefault(d => string.Equals(d.Path, SelectedDataPath, StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                SelectedDataset = match;
            }
        }
    }

    private void SelectBaseModel(string path)
    {
        BaseModelPath = path;
        LoadModelMetadata(path);
        ValidateDataCompatibility();

        if (_outputPathIsAutomatic || string.IsNullOrEmpty(OutputPath))
        {
            OutputPath = Path.Combine(
                Path.GetDirectoryName(path) ?? string.Empty,
                $"{Path.GetFileNameWithoutExtension(path)}_finetuned.bin");
            _outputPathIsAutomatic = true;
        }
    }

    partial void OnSelectedLibraryModelChanged(ModelEntry? value)
    {
        if (value != null)
        {
            SelectBaseModel(value.FilePath);
        }
    }

    partial void OnSelectedDatasetChanged(DatasetEntry? value)
    {
        if (value != null)
        {
            SelectedDataPath = value.Path;
        }
    }

    /// <summary>
    /// Validates that the selected dataset is compatible with the base model's tokenizer.
    /// </summary>
    private void ValidateDataCompatibility()
    {
        DataCompatibilityWarning = null;

        if (_loadedMetadata == null || !Data.HasData)
        {
            OnPropertyChanged(nameof(HasDataCompatibilityWarning));
            return;
        }

        // The base model's tokenizer (and its vocabulary) is reused as-is; Byte handles any text.
        var warnings = new List<string>();
        switch (_loadedMetadata.TokenizerType)
        {
            case TokenizerType.Character:
                warnings.Add("This model uses a Character tokenizer learned from its original data: characters it has never seen become unknown tokens.");
                break;
            case TokenizerType.Word:
                warnings.Add("This model uses a Word tokenizer learned from its original data: words outside that vocabulary become unknown tokens, so use text with similar vocabulary.");
                break;
            case TokenizerType.Bpe:
                warnings.Add("This model's BPE tokenizer was learned from its original data. Text from a very different domain still works but splits into more, smaller pieces.");
                break;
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
            SelectedLibraryModel = null;
            SelectBaseModel(path);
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
                BaseModelArchitecture = $"{Plural(config.NumberOfLayers, "layer")}, {Plural(config.NumberOfHeads, "head")}, {config.EmbeddingDimension} embedding, {config.FeedForwardDimension} FF";
                string tokenizerName = _loadedMetadata.TokenizerType == TokenizerType.Bpe ? "BPE" : _loadedMetadata.TokenizerType.ToString();
                BaseModelTokenizer = $"{tokenizerName} ({config.VocabularySize:N0} tokens)";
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

    private static string Plural(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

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
            SelectedDataset = null;
            SelectedDataPath = path;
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
            _outputPathIsAutomatic = false;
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

        if (Data.IsAnalyzing || Data.Path != SelectedDataPath)
        {
            await Data.AnalyzeAsync(SelectedDataPath);
        }

        var dataProblem = Data.ValidateForTraining();
        if (dataProblem != null)
        {
            await _dialogService.ShowErrorAsync("Fine-Tuning Data", dataProblem);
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
            UseGpu: true, // The preferred device from Settings
            AddToLibrary: shouldAddToLibrary,
            BaseModelPath: BaseModelPath, // Pass base model for fine-tuning
            JsonlOptions: Data.BuildJsonlOptions()
        );

        if (await _trainingService.FindInterruptedRunAsync(config) is { } checkpoint)
        {
            var metadata = checkpoint.Metadata;
            int choice = await _dialogService.ShowChoiceAsync(
                "Continue the Interrupted Run?",
                $"Fine-tuning of \"{metadata.ModelName}\" with these settings stopped in epoch {metadata.Epoch} of {metadata.TotalEpochs} " +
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
            }
            else
            {
                checkpoint.Dismiss(); // Do not ask about this run again
            }
        }

        var result = await _trainingService.StartFineTuningAsync(config);

        // The service reports most outcomes through TrainingCompleted; make sure the form never stays stuck.
        if (IsTraining)
        {
            OnTrainingCompleted(result);
        }
    }

    private bool CanStartFineTuning() => IsBaseModelLoaded && !IsTraining;

    [RelayCommand]
    private async Task StopFineTuning()
    {
        if (!IsTraining) return;

        var confirmed = await _dialogService.ShowConfirmAsync(
            "Stop Fine-Tuning",
            "Stop fine-tuning? A checkpoint is saved so that you can continue later by starting fine-tuning again with the same settings and data.");

        if (confirmed)
        {
            _trainingService.CancelTraining();
        }
    }

    private void OnProgressUpdated(TrainingProgress progress)
    {
        // Progress arrives on the training thread; update bound state on the UI thread.
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => OnProgressUpdated(progress));
            return;
        }

        // Training shares the service; ignore runs this screen did not start.
        if (!IsTraining)
        {
            return;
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
        if (!Dispatcher.UIThread.CheckAccess())
        {
            Dispatcher.UIThread.Post(() => OnTrainingCompleted(result));
            return;
        }

        if (!IsTraining)
        {
            return;
        }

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
        _navigationService.NavigateTo("inference", CompletedModelPath);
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
        OutputPath = null;
        _outputPathIsAutomatic = true;
    }

    protected override void OnDispose()
    {
        _trainingService.ProgressUpdated -= OnProgressUpdated;
        _trainingService.TrainingCompleted -= OnTrainingCompleted;
    }
}
