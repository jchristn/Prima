using Prima.Core;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Prima.Workbench.Services;

/// <summary>
/// Progress information for training operations.
/// </summary>
public record TrainingProgress(
    int CurrentEpoch,
    int TotalEpochs,
    int CurrentBatch,
    int TotalBatches,
    float Loss,
    float RunningAverageLoss,
    float TokensPerSecond,
    TimeSpan Elapsed,
    TimeSpan? EstimatedRemaining,
    double Fraction = 0,
    long BatchesTrained = 0,
    bool HasNewLoss = true,
    string CurrentFile = "",
    int FileNumber = 0,
    int FileCount = 0
);

/// <summary>
/// Configuration for a training session.
/// </summary>
/// <remarks>
/// <see cref="DataPath"/> may be a folder (its .txt, .md and .jsonl files are used, not subfolders) or a single file.
/// For Character, Word and BPE the vocabulary is learned from the training data unless a vocabulary file is given
/// (Word only); <see cref="TokenizerVocabularySize"/> caps (Word) or targets (BPE) its size, 0 meaning the default.
/// <see cref="JsonlOptions"/> applies when the data is JSONL; null uses the defaults (train split, metadata on).
/// </remarks>
public record TrainingConfiguration(
    string ModelName,
    string DataPath,
    string OutputPath,
    int Epochs,
    int BatchSize,
    float LearningRate,
    int Layers,
    int Heads,
    int EmbeddingDim,
    int FeedForwardDim,
    int ContextLength,
    float Dropout,
    string TokenizerType,
    string? VocabularyPath,
    bool UseGpu,
    bool AddToLibrary,
    string? BaseModelPath = null, // For fine-tuning
    int TokenizerVocabularySize = 0,
    StructuredTrainingOptions? JsonlOptions = null,
    string? SafetyMode = null, // Conservative / Balanced / Performance / Unrestricted; null uses the app default
    bool ThermalProtectionEnabled = true,
    string? Device = null, // GPU / CPU; null or Auto uses the preferred device from Settings
    string? ResumeCheckpointPath = null // Checkpoint folder to continue from
);

/// <summary>
/// Result of a training session.
/// </summary>
public record TrainingResult(
    bool Success,
    string? ModelPath,
    float FinalLoss,
    TimeSpan Duration,
    string? ErrorMessage,
    bool Cancelled = false
);

/// <summary>
/// Service for managing training operations.
/// </summary>
public interface ITrainingService
{
    /// <summary>
    /// Whether training is currently in progress.
    /// </summary>
    bool IsTraining { get; }

    /// <summary>
    /// Event raised when training progress updates.
    /// </summary>
    event Action<TrainingProgress>? ProgressUpdated;

    /// <summary>
    /// Event raised when training completes.
    /// </summary>
    event Action<TrainingResult>? TrainingCompleted;

    /// <summary>
    /// Event raised by the shared hardware safety governor (Prima.Core.SafetyGovernor): throttling, pause at
    /// critical temperature, resume, checkpoints and safety stops. Raised on the training thread.
    /// </summary>
    event Action<Prima.Core.SafetyEventArgs>? SafetyEventRaised;

    /// <summary>
    /// Start a training session.
    /// </summary>
    Task<TrainingResult> StartTrainingAsync(TrainingConfiguration config, CancellationToken cancellationToken = default);

    /// <summary>
    /// Start a fine-tuning session (training with a base model).
    /// </summary>
    Task<TrainingResult> StartFineTuningAsync(TrainingConfiguration config, CancellationToken cancellationToken = default);

    /// <summary>
    /// Find an interrupted run that this configuration would continue: same model name, model settings and data.
    /// Returns null if there is none, or if "Resume from checkpoints" is off in Settings.
    /// </summary>
    Task<TrainingCheckpoint?> FindInterruptedRunAsync(TrainingConfiguration config);

    /// <summary>
    /// Pause the current training session.
    /// </summary>
    void PauseTraining();

    /// <summary>
    /// Resume a paused training session.
    /// </summary>
    void ResumeTraining();

    /// <summary>
    /// Cancel the current training session.
    /// </summary>
    void CancelTraining();
}
