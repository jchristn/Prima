using Prima.Core;
using Prima.Workbench.Data;
using Prima.Workbench.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace Prima.Workbench.Services;

public class InferenceService : IInferenceService, IDisposable
{
    private CancellationTokenSource? _generationCts;
    private LanguageModel? _model;
    private readonly object _modelLock = new();
    private readonly ISettingsRepository? _settingsRepository;

    public bool IsModelLoaded { get; private set; }
    public string? LoadedModelPath { get; private set; }
    public bool IsGenerating { get; private set; }

    public event Action<string>? TokenGenerated;
    public event Action<string, int, float>? GenerationCompleted;

    public InferenceService()
        : this(null)
    {
    }

    public InferenceService(ISettingsRepository? settingsRepository)
    {
        _settingsRepository = settingsRepository;
    }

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
        var settings = await _settingsRepository.TryLoadAsync();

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
                    ComputeDevice.Apply(metadata.Configuration, settings);
                    _model = ModelSerializer.CreateModelFromMetadata(metadata);
                }
                else
                {
                    // Create model with default configuration if no metadata
                    var config = new ModelConfiguration();
                    ComputeDevice.Apply(config, settings);
                    _model = new LanguageModel(config);
                }

                _model.Load(modelPath);
            }
        }, cancellationToken);

        LoadedModelPath = modelPath;
        IsModelLoaded = true;
    }

    /// <summary>Releases the loaded model, when the application closes.</summary>
    public void Dispose()
    {
        UnloadModel();
        GC.SuppressFinalize(this);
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

        // Generate on a worker thread and hand tokens back through a channel, so the caller (usually the UI thread)
        // never runs the model itself and streamed text appears as it is produced.
        var channel = Channel.CreateUnbounded<string>(new UnboundedChannelOptions { SingleReader = true, SingleWriter = true });
        var generationToken = _generationCts.Token;
        var producer = Task.Run(() =>
        {
            try
            {
                ApplyGenerationLimits(config);
                var tokens = config.Stream ? GenerateTokensStreaming(prompt, config) : GenerateTokensBatch(prompt, config);
                foreach (var token in tokens)
                {
                    if (generationToken.IsCancellationRequested)
                        break;
                    channel.Writer.TryWrite(token);
                }
                channel.Writer.TryComplete();
            }
            catch (Exception ex)
            {
                channel.Writer.TryComplete(ex);
            }
        });

        try
        {
            await foreach (var token in channel.Reader.ReadAllAsync(CancellationToken.None))
            {
                if (generationToken.IsCancellationRequested)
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
            _generationCts?.Cancel();
            try { await producer.ConfigureAwait(false); } catch { /* surfaced through the channel */ }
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

            // One item per generated token (its text may be empty, e.g. the first byte of a multi-byte character)
            foreach (var token in _model.GenerateTokens(prompt, CreateGenerationOptions(config)))
            {
                if (_generationCts?.Token.IsCancellationRequested == true)
                    yield break;

                yield return token.Text;
            }
        }
    }

    /// <summary>
    /// Maps the Inference screen's settings to Prima.Core sampling options.
    /// </summary>
    /// <summary>
    /// Applies the Inference screen's rate cap and timeout; the model's safety governor enforces them per token.
    /// </summary>
    private void ApplyGenerationLimits(InferenceConfiguration config)
    {
        lock (_modelLock)
        {
            if (_model == null)
            {
                return;
            }

            _model.Configuration.MaxTokensPerSecond = Math.Max(0, config.MaxTokensPerSecond);
            _model.Configuration.GenerationTimeoutSeconds = Math.Max(0, config.GenerationTimeoutSeconds);
        }
    }

    internal static GenerationOptions CreateGenerationOptions(InferenceConfiguration config)
    {
        return new GenerationOptions
        {
            MaxNewTokens = Math.Max(0, config.MaxLength),
            Temperature = Math.Max(0f, config.Temperature),
            TopK = Math.Max(0, config.TopK),
            TopP = config.TopP > 0f && config.TopP <= 1f ? config.TopP : 1.0f,
            RepetitionPenalty = config.RepetitionPenalty > 0f ? config.RepetitionPenalty : 1.0f,
            IncludeSpecialTokens = config.IncludeSpecialTokens,
        };
    }

    private IEnumerable<string> GenerateTokensBatch(string prompt, InferenceConfiguration config)
    {
        lock (_modelLock)
        {
            if (_model == null)
            {
                yield break;
            }

            // Generate everything first, then hand back one item per token so token counts stay accurate
            var tokens = new List<string>();
            foreach (var token in _model.GenerateTokens(prompt, CreateGenerationOptions(config)))
            {
                if (_generationCts?.Token.IsCancellationRequested == true)
                    break;

                tokens.Add(token.Text);
            }

            foreach (var text in tokens)
            {
                yield return text;
            }
        }
    }

    public void StopGeneration()
    {
        _generationCts?.Cancel();
    }
}
