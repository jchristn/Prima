using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Prima.Workbench.Data;

/// <summary>
/// Represents a training run in history.
/// </summary>
public class TrainingRun
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = "training";
    public string Status { get; set; } = "in_progress";
    public DateTime StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public TimeSpan? Duration { get; set; }
    public float? FinalLoss { get; set; }
    public List<float> LossHistory { get; set; } = new();
    public string? ErrorMessage { get; set; }
    public object? Configuration { get; set; }

    /// <summary>
    /// The dataset used for this training run.
    /// </summary>
    public Guid? DatasetId { get; set; }

    /// <summary>
    /// The model produced by this training run.
    /// </summary>
    public Guid? OutputModelId { get; set; }
}

/// <summary>
/// Repository for training run history.
/// </summary>
public interface ITrainingRunRepository
{
    IAsyncEnumerable<TrainingRun> GetAllAsync();
    IAsyncEnumerable<TrainingRun> GetRecentAsync(int count = 10);
    Task<TrainingRun?> GetByIdAsync(Guid id);
    Task<Guid> CreateRunAsync(string name, string type, object? configuration = null);
    Task UpdateLossHistoryAsync(Guid id, float loss);
    Task CompleteRunAsync(Guid id, float finalLoss);
    Task FailRunAsync(Guid id, string errorMessage);

    /// <summary>
    /// Link a training run to its source dataset.
    /// </summary>
    Task LinkToDatasetAsync(Guid runId, Guid datasetId);

    /// <summary>
    /// Link a training run to the model it produced.
    /// </summary>
    Task LinkToOutputModelAsync(Guid runId, Guid modelId);

    /// <summary>
    /// Get training runs that used a specific dataset.
    /// </summary>
    IAsyncEnumerable<TrainingRun> GetRunsForDatasetAsync(Guid datasetId);

    /// <summary>
    /// Get training runs that produced a specific model.
    /// </summary>
    IAsyncEnumerable<TrainingRun> GetRunsForModelAsync(Guid modelId);
}
