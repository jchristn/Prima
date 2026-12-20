using Prima.Core;
using Prima.Desktop.Data;
using Prima.Desktop.Models;
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Prima.Desktop.Services;

public class TrainingService : ITrainingService
{
    private readonly IModelRepository _modelRepository;
    private readonly IDatasetRepository _datasetRepository;
    private readonly ITrainingRunRepository _trainingRunRepository;
    private readonly IGpuMonitorService _gpuMonitorService;
    private readonly ISettingsRepository? _settingsRepository;
    private CancellationTokenSource? _cancellationTokenSource;
    private bool _isPaused;
    private LanguageModel? _currentModel;

    // Track loss history updates - don't write on every batch to avoid excessive I/O
    private const int LossHistoryUpdateInterval = 10; // Update every N batches
    private int _batchesSinceLastLossUpdate;
    private Guid _currentRunId;

    public bool IsTraining { get; private set; }

    public event Action<TrainingProgress>? ProgressUpdated;
    public event Action<TrainingResult>? TrainingCompleted;
    public event Action<SafetyEventArgs>? SafetyEventRaised;

    public TrainingService(
        IModelRepository modelRepository,
        IDatasetRepository datasetRepository,
        ITrainingRunRepository trainingRunRepository,
        IGpuMonitorService gpuMonitorService)
        : this(modelRepository, datasetRepository, trainingRunRepository, gpuMonitorService, null)
    {
    }

    public TrainingService(
        IModelRepository modelRepository,
        IDatasetRepository datasetRepository,
        ITrainingRunRepository trainingRunRepository,
        IGpuMonitorService gpuMonitorService,
        ISettingsRepository? settingsRepository)
    {
        _modelRepository = modelRepository;
        _datasetRepository = datasetRepository;
        _trainingRunRepository = trainingRunRepository;
        _gpuMonitorService = gpuMonitorService;
        _settingsRepository = settingsRepository;
    }

    public async Task<TrainingResult> StartTrainingAsync(TrainingConfiguration config, CancellationToken cancellationToken = default)
    {
        if (IsTraining)
        {
            return new TrainingResult(false, null, 0, TimeSpan.Zero, "Training is already in progress");
        }

        IsTraining = true;
        _isPaused = false;
        _cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var startTime = DateTime.UtcNow;
        _currentRunId = await _trainingRunRepository.CreateRunAsync(
            name: $"Training {config.ModelName}",
            type: "training",
            configuration: config
        );
        _batchesSinceLastLossUpdate = 0;

        // Set current training run ID for thermal event association
        _gpuMonitorService.CurrentTrainingRunId = _currentRunId;

        // Link training run to dataset if found in library
        var datasetId = await FindDatasetIdForPathAsync(config.DataPath);
        if (datasetId.HasValue)
        {
            await _trainingRunRepository.LinkToDatasetAsync(_currentRunId, datasetId.Value);
        }

        try
        {
            // Create Prima.Core configuration from Desktop configuration
            var modelConfig = CreateModelConfiguration(config);

            // Find the training files (a folder's .txt/.md/.jsonl files, or a single file)
            var dataSource = DiscoverTrainingData(config.DataPath);
            var jsonlOptions = config.JsonlOptions ?? new StructuredTrainingOptions();
            ValidateTrainingData(dataSource, jsonlOptions);

            // Character, Word and BPE learn their vocabulary from the training data unless a vocabulary file is given;
            // the tokenizer is saved in the model's .json metadata so Inference and Fine-Tuning reuse it.
            var tokenizer = await Task.Run(() => TokenizerBuilder.CreateForTraining(
                modelConfig,
                () => dataSource.EnumerateTrainingTexts(jsonlOptions),
                new TokenizerBuildOptions { VocabularySize = config.TokenizerVocabularySize }), _cancellationTokenSource.Token);

            // Create model
            _currentModel = new LanguageModel(modelConfig, tokenizer);
            _currentModel.Initialize();
            using var safetyGovernor = AttachSafetyGovernor(_currentModel, config, await LoadSettingsAsync());

            // Track progress
            var stopwatch = Stopwatch.StartNew();
            float currentLoss = 0f;
            float totalLoss = 0f;
            int totalBatches = 0;
            int currentEpoch = 0;
            int currentBatch = 0;
            int batchesInEpoch = 0;

            // Train with progress callback
            await Task.Run(() =>
            {
                TrainOnData(
                    _currentModel,
                    dataSource,
                    jsonlOptions,
                    progressMessage =>
                    {
                        if (_cancellationTokenSource?.Token.IsCancellationRequested == true)
                            return;

                        // Parse progress message from Prima.Core
                        // Format: "Epoch X/Y" or progress with loss info
                        ParseProgressMessage(progressMessage, ref currentEpoch, ref currentBatch, ref batchesInEpoch, ref currentLoss);

                        if (currentLoss > 0)
                        {
                            totalLoss += currentLoss;
                            totalBatches++;

                            // Periodically update loss history in repository
                            _batchesSinceLastLossUpdate++;
                            if (_batchesSinceLastLossUpdate >= LossHistoryUpdateInterval)
                            {
                                _batchesSinceLastLossUpdate = 0;
                                _ = _trainingRunRepository.UpdateLossHistoryAsync(_currentRunId, currentLoss);
                            }
                        }

                        var elapsed = stopwatch.Elapsed;
                        var progress = new TrainingProgress(
                            CurrentEpoch: currentEpoch,
                            TotalEpochs: config.Epochs,
                            CurrentBatch: currentBatch,
                            TotalBatches: Math.Max(batchesInEpoch, 1),
                            Loss: currentLoss,
                            RunningAverageLoss: totalBatches > 0 ? totalLoss / totalBatches : currentLoss,
                            TokensPerSecond: totalBatches > 0 ? totalBatches * config.BatchSize * config.ContextLength / (float)elapsed.TotalSeconds : 0,
                            Elapsed: elapsed,
                            EstimatedRemaining: EstimateRemaining(currentEpoch, config.Epochs, currentBatch, batchesInEpoch, elapsed)
                        );

                        ProgressUpdated?.Invoke(progress);

                        // Handle pause
                        while (_isPaused && !_cancellationTokenSource!.Token.IsCancellationRequested)
                        {
                            Thread.Sleep(100);
                        }
                    },
                    _cancellationTokenSource.Token
                );
            }, _cancellationTokenSource.Token);

            _cancellationTokenSource.Token.ThrowIfCancellationRequested();
            EnsureTrainingRan(totalBatches, _currentModel.Configuration.ContextSize);

            // Save the model
            var outputDir = Path.GetDirectoryName(config.OutputPath);
            if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }

            _currentModel.Save(config.OutputPath);

            // Save metadata using the model's serializer
            var metadataPath = Path.ChangeExtension(config.OutputPath, ".json");
            ModelSerializer.SaveMetadata(_currentModel, metadataPath);

            if (_currentModel.SafetyStopReason != null)
            {
                return await CompleteSafetyStopAsync(_currentModel, config, startTime);
            }

            var finalLoss = totalBatches > 0 ? totalLoss / totalBatches : currentLoss;
            var duration = DateTime.UtcNow - startTime;
            var result = new TrainingResult(true, config.OutputPath, finalLoss, duration, null);

            await _trainingRunRepository.CompleteRunAsync(_currentRunId, finalLoss);

            if (config.AddToLibrary)
            {
                var newModel = await _modelRepository.CreateAsync(new ModelEntry
                {
                    Name = config.ModelName,
                    FilePath = config.OutputPath,
                    Format = ModelFormat.PrimaBinary,
                    Status = ModelStatus.Ready,
                    TrainingLoss = finalLoss,
                    Architecture = $"{config.Layers}L/{config.Heads}H/{config.EmbeddingDim}E",
                    TokenizerType = config.TokenizerType,
                    FileSize = new FileInfo(config.OutputPath).Length
                });

                // Link training run to the produced model
                await _trainingRunRepository.LinkToOutputModelAsync(_currentRunId, newModel.Id);
            }

            TrainingCompleted?.Invoke(result);
            return result;
        }
        catch (OperationCanceledException)
        {
            var duration = DateTime.UtcNow - startTime;
            var result = new TrainingResult(false, null, 0, duration, "Training was cancelled");
            await _trainingRunRepository.FailRunAsync(_currentRunId, "Cancelled by user");
            TrainingCompleted?.Invoke(result);
            return result;
        }
        catch (Exception ex)
        {
            var duration = DateTime.UtcNow - startTime;
            var result = new TrainingResult(false, null, 0, duration, ex.Message);
            await _trainingRunRepository.FailRunAsync(_currentRunId, ex.Message);
            TrainingCompleted?.Invoke(result);
            return result;
        }
        finally
        {
            IsTraining = false;
            _gpuMonitorService.CurrentTrainingRunId = null; // Clear thermal event association
            _currentModel?.Dispose();
            _currentModel = null;
            _cancellationTokenSource?.Dispose();
            _cancellationTokenSource = null;
        }
    }

    /// <summary>
    /// Finds the training files at a folder or file path, using the same rules as the training engine.
    /// </summary>
    private static TrainingDataSource DiscoverTrainingData(string dataPath)
    {
        var source = TrainingDataSource.Discover(dataPath);
        if (source.Kind == TrainingDataKind.None)
        {
            throw new InvalidOperationException(source.IsSingleFile
                ? $"{Path.GetFileName(dataPath)} can't be used for training. Use a .txt, .md or .jsonl file."
                : $"No .txt, .md or .jsonl files directly inside {dataPath}. Subfolders are not searched.");
        }

        return source;
    }

    private static void ValidateTrainingData(TrainingDataSource source, StructuredTrainingOptions jsonlOptions)
    {
        if (source.Kind == TrainingDataKind.Jsonl &&
            source.CreateStructuredLoader().GetRecordCount(jsonlOptions.Split) == 0)
        {
            throw new InvalidOperationException(jsonlOptions.Split == null
                ? "The JSONL files contain no records."
                : $"No JSONL records have split \"{jsonlOptions.Split}\". Choose another option under JSONL options.");
        }
    }

    /// <summary>
    /// Runs training over text files or JSONL records, whichever the data source holds.
    /// </summary>
    private static void TrainOnData(
        LanguageModel model,
        TrainingDataSource source,
        StructuredTrainingOptions jsonlOptions,
        Action<string> progressCallback,
        CancellationToken cancellationToken)
    {
        if (source.Kind == TrainingDataKind.Jsonl)
        {
            model.Train(source.CreateStructuredLoader(), jsonlOptions, progressCallback, cancellationToken);
        }
        else
        {
            model.Train(source.CreateTextLoader(), progressCallback, cancellationToken);
        }
    }

    private static void EnsureTrainingRan(int batchesReported, int contextSize)
    {
        if (batchesReported == 0)
        {
            throw new InvalidOperationException(
                $"Nothing was trained: every file or record is shorter than the context length ({contextSize} tokens). " +
                "Lower the context length, or use longer texts.");
        }
    }

    private static ModelConfiguration CreateModelConfiguration(TrainingConfiguration config)
    {
        var tokenizerType = config.TokenizerType?.ToLowerInvariant() switch
        {
            "byte" => TokenizerType.Byte,
            "character" => TokenizerType.Character,
            "word" => TokenizerType.Word,
            "bpe" => TokenizerType.Bpe,
            _ => TokenizerType.Byte
        };

        return new ModelConfiguration
        {
            ModelName = config.ModelName,
            NumberOfLayers = config.Layers,
            NumberOfHeads = config.Heads,
            EmbeddingDimension = config.EmbeddingDim,
            FeedForwardDimension = config.FeedForwardDim,
            ContextSize = config.ContextLength,
            DropoutRate = config.Dropout,
            Epochs = config.Epochs,
            BatchSize = config.BatchSize,
            LearningRate = config.LearningRate,
            TokenizerType = tokenizerType,
            TokenizerVocabularyPath = config.VocabularyPath,
            DevicePreference = config.UseGpu
                ? DeviceManager.DevicePreference.Auto
                : DeviceManager.DevicePreference.Cpu
        };
    }

    private static void ParseProgressMessage(string message, ref int epoch, ref int batch, ref int totalBatches, ref float loss)
    {
        // Parse epoch: "Epoch X/Y"
        var epochMatch = Regex.Match(message, @"Epoch\s+(\d+)/(\d+)");
        if (epochMatch.Success)
        {
            epoch = int.Parse(epochMatch.Groups[1].Value);
        }

        // Parse batch progress: "X/Y (Z%)"
        var batchMatch = Regex.Match(message, @"(\d[\d,]*)/(\d[\d,]*)\s*\(");
        if (batchMatch.Success)
        {
            batch = int.Parse(batchMatch.Groups[1].Value.Replace(",", ""), CultureInfo.InvariantCulture);
            totalBatches = int.Parse(batchMatch.Groups[2].Value.Replace(",", ""), CultureInfo.InvariantCulture);
        }

        // Parse loss: "loss: X.XXXX"
        var lossMatch = Regex.Match(message, @"loss:\s*([0-9.]+)");
        if (lossMatch.Success && float.TryParse(lossMatch.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedLoss))
        {
            loss = parsedLoss;
        }
    }

    private static TimeSpan? EstimateRemaining(int currentEpoch, int totalEpochs, int currentBatch, int totalBatches, TimeSpan elapsed)
    {
        if (currentEpoch <= 0 || totalEpochs <= 0 || elapsed.TotalSeconds < 1)
            return null;

        // Calculate total progress
        var completedBatches = (currentEpoch - 1) * totalBatches + currentBatch;
        var totalTotalBatches = totalEpochs * Math.Max(totalBatches, 1);

        if (completedBatches <= 0)
            return null;

        var progress = (double)completedBatches / totalTotalBatches;
        if (progress <= 0 || progress >= 1)
            return null;

        var totalEstimated = TimeSpan.FromSeconds(elapsed.TotalSeconds / progress);
        return totalEstimated - elapsed;
    }

    public async Task<TrainingResult> StartFineTuningAsync(TrainingConfiguration config, CancellationToken cancellationToken = default)
    {
        if (IsTraining)
        {
            return new TrainingResult(false, null, 0, TimeSpan.Zero, "Training is already in progress");
        }

        if (string.IsNullOrEmpty(config.BaseModelPath) || !File.Exists(config.BaseModelPath))
        {
            return new TrainingResult(false, null, 0, TimeSpan.Zero, "Base model path is required for fine-tuning");
        }

        IsTraining = true;
        _isPaused = false;
        _cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var startTime = DateTime.UtcNow;
        _currentRunId = await _trainingRunRepository.CreateRunAsync(
            name: $"Fine-tuning {config.ModelName}",
            type: "finetuning",
            configuration: config
        );
        _batchesSinceLastLossUpdate = 0;

        // Set current training run ID for thermal event association
        _gpuMonitorService.CurrentTrainingRunId = _currentRunId;

        // Link training run to dataset if found in library
        var datasetId = await FindDatasetIdForPathAsync(config.DataPath);
        if (datasetId.HasValue)
        {
            await _trainingRunRepository.LinkToDatasetAsync(_currentRunId, datasetId.Value);
        }

        try
        {
            // Find the fine-tuning files (a folder's .txt/.md/.jsonl files, or a single file)
            var dataSource = DiscoverTrainingData(config.DataPath);
            var jsonlOptions = config.JsonlOptions ?? new StructuredTrainingOptions();
            ValidateTrainingData(dataSource, jsonlOptions);

            // Load base model metadata to create matching configuration
            var metadataPath = Path.ChangeExtension(config.BaseModelPath, ".json");
            ModelMetadata? baseMetadata = null;

            if (File.Exists(metadataPath))
            {
                baseMetadata = ModelSerializer.LoadMetadata(metadataPath);

                // Respect the device chosen for this run rather than the one the base model was trained on
                baseMetadata.Configuration.DevicePreference = config.UseGpu
                    ? DeviceManager.DevicePreference.Auto
                    : DeviceManager.DevicePreference.Cpu;
            }

            // Create model configuration from base model or config
            var modelConfig = new ModelConfiguration
            {
                ModelName = config.ModelName,
                NumberOfLayers = baseMetadata?.Configuration.NumberOfLayers ?? config.Layers,
                NumberOfHeads = baseMetadata?.Configuration.NumberOfHeads ?? config.Heads,
                EmbeddingDimension = baseMetadata?.Configuration.EmbeddingDimension ?? config.EmbeddingDim,
                FeedForwardDimension = baseMetadata?.Configuration.FeedForwardDimension ?? config.FeedForwardDim,
                ContextSize = baseMetadata?.Configuration.ContextSize ?? config.ContextLength,
                VocabularySize = baseMetadata?.Configuration.VocabularySize ?? 259,
                DropoutRate = config.Dropout,
                Epochs = config.Epochs,
                BatchSize = config.BatchSize,
                LearningRate = config.LearningRate,
                TokenizerType = baseMetadata?.TokenizerType ?? TokenizerType.Byte,
                DevicePreference = config.UseGpu
                    ? DeviceManager.DevicePreference.Auto
                    : DeviceManager.DevicePreference.Cpu
            };

            // Create model with same architecture
            _currentModel = baseMetadata != null
                ? ModelSerializer.CreateModelFromMetadata(baseMetadata)
                : new LanguageModel(modelConfig);

            _currentModel.Initialize();

            // Load weights from base model
            _currentModel.Load(config.BaseModelPath);
            using var safetyGovernor = AttachSafetyGovernor(_currentModel, config, await LoadSettingsAsync());

            // Update configuration for new training parameters
            _currentModel.Configuration.Epochs = config.Epochs;
            _currentModel.Configuration.BatchSize = config.BatchSize;
            _currentModel.Configuration.LearningRate = config.LearningRate;
            _currentModel.Configuration.ModelName = config.ModelName;

            // Track progress
            var stopwatch = Stopwatch.StartNew();
            float currentLoss = 0f;
            float totalLoss = 0f;
            int totalBatches = 0;
            int currentEpoch = 0;
            int currentBatch = 0;
            int batchesInEpoch = 0;

            // Train with progress callback
            await Task.Run(() =>
            {
                TrainOnData(
                    _currentModel,
                    dataSource,
                    jsonlOptions,
                    progressMessage =>
                    {
                        if (_cancellationTokenSource?.Token.IsCancellationRequested == true)
                            return;

                        ParseProgressMessage(progressMessage, ref currentEpoch, ref currentBatch, ref batchesInEpoch, ref currentLoss);

                        if (currentLoss > 0)
                        {
                            totalLoss += currentLoss;
                            totalBatches++;

                            // Periodically update loss history in repository
                            _batchesSinceLastLossUpdate++;
                            if (_batchesSinceLastLossUpdate >= LossHistoryUpdateInterval)
                            {
                                _batchesSinceLastLossUpdate = 0;
                                _ = _trainingRunRepository.UpdateLossHistoryAsync(_currentRunId, currentLoss);
                            }
                        }

                        var elapsed = stopwatch.Elapsed;
                        var progress = new TrainingProgress(
                            CurrentEpoch: currentEpoch,
                            TotalEpochs: config.Epochs,
                            CurrentBatch: currentBatch,
                            TotalBatches: Math.Max(batchesInEpoch, 1),
                            Loss: currentLoss,
                            RunningAverageLoss: totalBatches > 0 ? totalLoss / totalBatches : currentLoss,
                            TokensPerSecond: totalBatches > 0 ? totalBatches * config.BatchSize * (baseMetadata?.Configuration.ContextSize ?? config.ContextLength) / (float)elapsed.TotalSeconds : 0,
                            Elapsed: elapsed,
                            EstimatedRemaining: EstimateRemaining(currentEpoch, config.Epochs, currentBatch, batchesInEpoch, elapsed)
                        );

                        ProgressUpdated?.Invoke(progress);

                        // Handle pause
                        while (_isPaused && !_cancellationTokenSource!.Token.IsCancellationRequested)
                        {
                            Thread.Sleep(100);
                        }
                    },
                    _cancellationTokenSource.Token
                );
            }, _cancellationTokenSource.Token);

            _cancellationTokenSource.Token.ThrowIfCancellationRequested();
            EnsureTrainingRan(totalBatches, _currentModel.Configuration.ContextSize);

            // Save the model
            var outputDir = Path.GetDirectoryName(config.OutputPath);
            if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }

            _currentModel.Save(config.OutputPath);

            // Save metadata
            var outputMetadataPath = Path.ChangeExtension(config.OutputPath, ".json");
            ModelSerializer.SaveMetadata(_currentModel, outputMetadataPath);

            if (_currentModel.SafetyStopReason != null)
            {
                return await CompleteSafetyStopAsync(_currentModel, config, startTime);
            }

            var finalLoss = totalBatches > 0 ? totalLoss / totalBatches : currentLoss;
            var duration = DateTime.UtcNow - startTime;
            var result = new TrainingResult(true, config.OutputPath, finalLoss, duration, null);

            await _trainingRunRepository.CompleteRunAsync(_currentRunId, finalLoss);

            if (config.AddToLibrary)
            {
                // Find base model ID for lineage tracking
                Guid? baseModelId = null;
                await foreach (var model in _modelRepository.SearchAsync())
                {
                    if (model.FilePath == config.BaseModelPath)
                    {
                        baseModelId = model.Id;
                        break;
                    }
                }

                var newModel = await _modelRepository.CreateAsync(new ModelEntry
                {
                    Name = config.ModelName,
                    FilePath = config.OutputPath,
                    Format = ModelFormat.PrimaBinary,
                    Status = ModelStatus.Ready,
                    TrainingLoss = finalLoss,
                    Architecture = $"{modelConfig.NumberOfLayers}L/{modelConfig.NumberOfHeads}H/{modelConfig.EmbeddingDimension}E",
                    TokenizerType = modelConfig.TokenizerType.ToString(),
                    FileSize = new FileInfo(config.OutputPath).Length,
                    BaseModelId = baseModelId
                });

                // Create lineage edge if base model is in library
                if (baseModelId.HasValue)
                {
                    await _modelRepository.CreateLineageEdgeAsync(newModel.Id, baseModelId.Value);
                }

                // Link training run to the produced model
                await _trainingRunRepository.LinkToOutputModelAsync(_currentRunId, newModel.Id);
            }

            TrainingCompleted?.Invoke(result);
            return result;
        }
        catch (OperationCanceledException)
        {
            var duration = DateTime.UtcNow - startTime;
            var result = new TrainingResult(false, null, 0, duration, "Fine-tuning was cancelled");
            await _trainingRunRepository.FailRunAsync(_currentRunId, "Cancelled by user");
            TrainingCompleted?.Invoke(result);
            return result;
        }
        catch (Exception ex)
        {
            var duration = DateTime.UtcNow - startTime;
            var result = new TrainingResult(false, null, 0, duration, ex.Message);
            await _trainingRunRepository.FailRunAsync(_currentRunId, ex.Message);
            TrainingCompleted?.Invoke(result);
            return result;
        }
        finally
        {
            IsTraining = false;
            _gpuMonitorService.CurrentTrainingRunId = null; // Clear thermal event association
            _currentModel?.Dispose();
            _currentModel = null;
            _cancellationTokenSource?.Dispose();
            _cancellationTokenSource = null;
        }
    }

    public void PauseTraining()
    {
        _isPaused = true;
    }

    public void ResumeTraining()
    {
        _isPaused = false;
    }

    public void CancelTraining()
    {
        _cancellationTokenSource?.Cancel();
    }

    /// <summary>
    /// Attaches the shared Prima.Core safety governor (throttle, pause until cooled, periodic checkpoints,
    /// checkpoint-and-stop) to the model and forwards its events to <see cref="SafetyEventRaised"/>.
    /// Checkpoints go to "&lt;output&gt;-checkpoints" beside the output model.
    /// </summary>
    private async Task<AppSettings?> LoadSettingsAsync()
    {
        if (_settingsRepository == null)
        {
            return null;
        }

        try
        {
            return await _settingsRepository.LoadAsync();
        }
        catch
        {
            return null; // Fall back to the safety mode's defaults
        }
    }

    /// <summary>
    /// Applies the run's safety choices and the app's safety settings to the model configuration, then attaches a governor.
    /// </summary>
    public static void ApplySafetySettings(ModelConfiguration target, TrainingConfiguration config, AppSettings? settings)
    {
        var defaults = new AppSettings();
        string modeName = config.SafetyMode ?? settings?.DefaultSafetyMode ?? "Balanced";
        target.SafetyMode = Enum.TryParse<SafetyMode>(modeName, ignoreCase: true, out var mode) ? mode : SafetyMode.Balanced;
        target.DisableThermalProtection = !config.ThermalProtectionEnabled || target.SafetyMode == SafetyMode.Unrestricted;

        // Always derive paths from this run's output (a fine-tuning base model's metadata may name its own directory).
        var fullOutput = Path.GetFullPath(config.OutputPath);
        string outputDir = Path.GetDirectoryName(fullOutput) ?? ".";
        string outputName = Path.GetFileNameWithoutExtension(fullOutput);
        target.CheckpointDirectory = string.IsNullOrWhiteSpace(settings?.CheckpointPath)
            ? Path.Combine(outputDir, outputName + "-checkpoints")
            : Path.Combine(settings!.CheckpointPath!, outputName);
        target.ThermalLogPath = settings?.EnableThermalLogging == true
            ? Path.Combine(outputDir, outputName + "-thermal.log")
            : null;

        if (settings == null)
        {
            return;
        }

        // Temperature limits edited in Settings override the mode's presets; untouched defaults leave the preset alone.
        if (settings.WarningTemperature != defaults.WarningTemperature) target.GpuWarningTemperature = settings.WarningTemperature;
        if (settings.ThrottleTemperature != defaults.ThrottleTemperature) target.GpuThrottleTemperature = settings.ThrottleTemperature;
        if (settings.CriticalTemperature != defaults.CriticalTemperature) target.GpuCriticalTemperature = settings.CriticalTemperature;
        if (settings.ShutdownTemperature != defaults.ShutdownTemperature) target.GpuShutdownTemperature = settings.ShutdownTemperature;
        if (settings.CheckpointIntervalMinutes != defaults.CheckpointIntervalMinutes) target.CheckpointIntervalMinutes = settings.CheckpointIntervalMinutes;
        target.EcoMode = settings.EnableEcoMode;
    }

    private SafetyGovernor AttachSafetyGovernor(LanguageModel model, TrainingConfiguration config, AppSettings? settings)
    {
        ApplySafetySettings(model.Configuration, config, settings);

        var governor = SafetyGovernor.CreateForConfiguration(model.Configuration);
        governor.SafetyEvent += (_, e) => SafetyEventRaised?.Invoke(e);
        model.SafetyGovernor = governor;
        return governor;
    }

    /// <summary>
    /// Records a run that the safety governor stopped (the partial model has already been saved).
    /// </summary>
    private async Task<TrainingResult> CompleteSafetyStopAsync(LanguageModel model, TrainingConfiguration config, DateTime startTime)
    {
        var message = $"Stopped for safety: {model.SafetyStopReason}. Partial model saved to {config.OutputPath}"
            + (model.LastCheckpointPath != null ? $"; checkpoint at {model.LastCheckpointPath}" : string.Empty);
        var result = new TrainingResult(false, config.OutputPath, 0, DateTime.UtcNow - startTime, message);
        await _trainingRunRepository.FailRunAsync(_currentRunId, message);
        TrainingCompleted?.Invoke(result);
        return result;
    }

    /// <summary>
    /// Find the dataset ID for a given path by searching the dataset library.
    /// </summary>
    private async Task<Guid?> FindDatasetIdForPathAsync(string dataPath)
    {
        // Normalize path for comparison
        var normalizedPath = Path.GetFullPath(dataPath);

        await foreach (var dataset in _datasetRepository.SearchAsync())
        {
            var datasetPath = Path.GetFullPath(dataset.Path);
            if (string.Equals(datasetPath, normalizedPath, StringComparison.OrdinalIgnoreCase))
            {
                return dataset.Id;
            }
        }
        return null;
    }
}
