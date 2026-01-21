using Prima.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Prima.Desktop.Services;

public class InferenceService : IInferenceService
{
    private CancellationTokenSource? _generationCts;
    private LanguageModel? _model;
    private readonly object _modelLock = new();

    public bool IsModelLoaded { get; private set; }
    public string? LoadedModelPath { get; private set; }
    public bool IsGenerating { get; private set; }

    public event Action<string>? TokenGenerated;
    public event Action<string, int, float>? GenerationCompleted;

    public async Task LoadModelAsync(string modelPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(modelPath))
        {
            throw new ArgumentNullException(nameof(modelPath));
        }

        if (!File.Exists(modelPath))
        {
            throw new FileNotFoundException($"Model file not found: {modelPath}");
        }

        // If same model is already loaded, skip
        if (IsModelLoaded && LoadedModelPath == modelPath)
        {
            return;
        }

        // Unload current model if loaded
        UnloadModel();

        await Task.Run(() =>
        {
            // Look for metadata file
            var metadataPath = Path.ChangeExtension(modelPath, ".json");

            lock (_modelLock)
            {
                if (File.Exists(metadataPath))
                {
                    // Load model from metadata
                    var metadata = ModelSerializer.LoadMetadata(metadataPath);
                    _model = ModelSerializer.CreateModelFromMetadata(metadata);
                }
                else
                {
                    // Create model with default configuration if no metadata
                    var config = new ModelConfiguration
                    {
                        DevicePreference = DeviceManager.DevicePreference.Auto
                    };
                    _model = new LanguageModel(config);
                }

                _model.Load(modelPath);
            }
        }, cancellationToken);

        LoadedModelPath = modelPath;
        IsModelLoaded = true;
    }

    public void UnloadModel()
    {
        lock (_modelLock)
        {
            _model?.Dispose();
            _model = null;
        }

        LoadedModelPath = null;
        IsModelLoaded = false;
    }

    public async Task<string> GenerateAsync(string prompt, InferenceConfiguration config, CancellationToken cancellationToken = default)
    {
        var tokens = new List<string>();
        await foreach (var token in GenerateStreamingAsync(prompt, config, cancellationToken))
        {
            tokens.Add(token);
        }
        return string.Join("", tokens);
    }

    public async IAsyncEnumerable<string> GenerateStreamingAsync(
        string prompt,
        InferenceConfiguration config,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (!IsModelLoaded || _model == null)
        {
            throw new InvalidOperationException("No model is loaded");
        }

        IsGenerating = true;
        _generationCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var startTime = DateTime.UtcNow;
        var output = new StringBuilder();
        int tokenCount = 0;

        try
        {
            // Use Prima.Core's streaming generation
            var streamingTokens = config.Stream
                ? await Task.Run(() => GenerateTokensStreaming(prompt, config), _generationCts.Token)
                : await Task.Run(() => GenerateTokensBatch(prompt, config), _generationCts.Token);

            foreach (var token in streamingTokens)
            {
                if (_generationCts.Token.IsCancellationRequested)
                    break;

                if (tokenCount >= config.MaxLength)
                    break;

                output.Append(token);
                tokenCount++;

                TokenGenerated?.Invoke(token);
                yield return token;
            }
        }
        finally
        {
            IsGenerating = false;
            var elapsed = DateTime.UtcNow - startTime;
            var tokensPerSecond = elapsed.TotalSeconds > 0 ? tokenCount / (float)elapsed.TotalSeconds : 0;
            GenerationCompleted?.Invoke(output.ToString(), tokenCount, tokensPerSecond);
            _generationCts?.Dispose();
            _generationCts = null;
        }
    }

    private IEnumerable<string> GenerateTokensStreaming(string prompt, InferenceConfiguration config)
    {
        lock (_modelLock)
        {
            if (_model == null)
            {
                yield break;
            }

            foreach (var token in _model.GenerateStreaming(prompt, config.MaxLength, config.Temperature))
            {
                if (_generationCts?.Token.IsCancellationRequested == true)
                    yield break;

                yield return token;
            }
        }
    }

    private IEnumerable<string> GenerateTokensBatch(string prompt, InferenceConfiguration config)
    {
        lock (_modelLock)
        {
            if (_model == null)
            {
                yield break;
            }

            var result = _model.Generate(prompt, config.MaxLength, config.Temperature);

            // Return the generated text (after the prompt) as a single "token"
            // For non-streaming mode, we return the whole result at once
            if (result.Length > prompt.Length)
            {
                yield return result.Substring(prompt.Length);
            }
        }
    }

    public void StopGeneration()
    {
        _generationCts?.Cancel();
    }
}
