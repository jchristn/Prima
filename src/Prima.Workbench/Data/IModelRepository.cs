using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Prima.Workbench.Data;

/// <summary>
/// Model format types.
/// </summary>
public enum ModelFormat
{
    PrimaBinary,
    GGUF,
    ONNX
}

/// <summary>
/// Model status.
/// </summary>
public enum ModelStatus
{
    Ready,
    Missing,
    Error
}

/// <summary>
/// Represents a model entry in the library.
/// </summary>
public class ModelEntry
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public ModelFormat Format { get; set; }
    public ModelStatus Status { get; set; }
    public long FileSize { get; set; }
    public string? Architecture { get; set; }
    public string? TokenizerType { get; set; }
    public float? TrainingLoss { get; set; }
    public string? Description { get; set; }
    public Guid? BaseModelId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>
    /// User-defined tags/labels for organizing models.
    /// </summary>
    public List<string> Tags { get; set; } = new();
}

/// <summary>
/// Repository for model library operations.
/// </summary>
public interface IModelRepository
{
    /// <summary>
    /// Get all models.
    /// </summary>
    IAsyncEnumerable<ModelEntry> GetAllAsync();

    /// <summary>
    /// Get a model by ID.
    /// </summary>
    Task<ModelEntry?> GetByIdAsync(Guid id);

    /// <summary>
    /// Get models by format.
    /// </summary>
    IAsyncEnumerable<ModelEntry> GetByFormatAsync(ModelFormat format);

    /// <summary>
    /// Search models by name.
    /// </summary>
    IAsyncEnumerable<ModelEntry> SearchAsync(string? nameFilter = null, ModelFormat? formatFilter = null);

    /// <summary>
    /// Create a new model entry.
    /// </summary>
    Task<ModelEntry> CreateAsync(ModelEntry model);

    /// <summary>
    /// Update a model entry.
    /// </summary>
    Task<ModelEntry> UpdateAsync(ModelEntry model);

    /// <summary>
    /// Delete a model entry.
    /// </summary>
    Task DeleteAsync(Guid id);

    /// <summary>
    /// Create a lineage edge from base model to fine-tuned model.
    /// </summary>
    Task CreateLineageEdgeAsync(Guid fineTunedModelId, Guid baseModelId);

    /// <summary>
    /// Get models derived from a base model.
    /// </summary>
    IAsyncEnumerable<ModelEntry> GetDerivedModelsAsync(Guid baseModelId);

    /// <summary>
    /// Add a tag to a model.
    /// </summary>
    Task AddTagAsync(Guid modelId, string tag);

    /// <summary>
    /// Remove a tag from a model.
    /// </summary>
    Task RemoveTagAsync(Guid modelId, string tag);

    /// <summary>
    /// Get all unique tags in use.
    /// </summary>
    Task<List<string>> GetAllTagsAsync();

    /// <summary>
    /// Search models by tag.
    /// </summary>
    IAsyncEnumerable<ModelEntry> GetByTagAsync(string tag);
}
