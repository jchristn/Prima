using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Prima.Workbench.Services;

/// <summary>
/// Configuration for inference generation.
/// </summary>
/// <param name="MaxLength">Maximum number of new tokens.</param>
/// <param name="Temperature">Sampling temperature; 0 always picks the most likely token.</param>
/// <param name="Stream">Show text as it is generated.</param>
/// <param name="IncludeSpecialTokens">Show markers such as &lt;UNK&gt; and a final &lt;EOS&gt; in the output.</param>
/// <param name="TopK">Sample only from the K most likely tokens; 0 turns it off.</param>
/// <param name="TopP">Nucleus sampling threshold; 1 turns it off.</param>
/// <param name="RepetitionPenalty">Penalty for tokens already in the context; 1 means none.</param>
public record InferenceConfiguration(
    int MaxLength = 200,
    float Temperature = 0.8f,
    bool Stream = true,
    bool IncludeSpecialTokens = false,
    int TopK = 0,
    float TopP = 1.0f,
    float RepetitionPenalty = 1.0f,
    int MaxTokensPerSecond = 0,        // 0 = no rate cap
    int GenerationTimeoutSeconds = 300 // 0 = no timeout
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
