using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Prima.Desktop.Services;

/// <summary>
/// Configuration for inference generation.
/// </summary>
public record InferenceConfiguration(
    int MaxLength = 200,
    float Temperature = 0.8f,
    bool Stream = true,
    bool IncludeSpecialTokens = false
);

/// <summary>
/// Service for running model inference.
/// </summary>
public interface IInferenceService
{
    /// <summary>
    /// Whether a model is currently loaded.
    /// </summary>
    bool IsModelLoaded { get; }

    /// <summary>
    /// Path of the currently loaded model.
    /// </summary>
    string? LoadedModelPath { get; }

    /// <summary>
    /// Whether generation is currently in progress.
    /// </summary>
    bool IsGenerating { get; }

    /// <summary>
    /// Event raised for each token during streaming generation.
    /// </summary>
    event Action<string>? TokenGenerated;

    /// <summary>
    /// Event raised when generation completes.
    /// </summary>
    event Action<string, int, float>? GenerationCompleted;

    /// <summary>
    /// Load a model for inference.
    /// </summary>
    Task LoadModelAsync(string modelPath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Unload the current model.
    /// </summary>
    void UnloadModel();

    /// <summary>
    /// Generate text from a prompt.
    /// </summary>
    Task<string> GenerateAsync(string prompt, InferenceConfiguration config, CancellationToken cancellationToken = default);

    /// <summary>
    /// Generate text with streaming output.
    /// </summary>
    IAsyncEnumerable<string> GenerateStreamingAsync(string prompt, InferenceConfiguration config, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stop the current generation.
    /// </summary>
    void StopGeneration();
}
