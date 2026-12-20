using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Material.Icons;
using Prima.Core;
using GpuMetrics = Prima.Desktop.Models.GpuMetrics;
using Prima.Desktop.Data;
using Prima.Desktop.Models;
using Prima.Desktop.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Prima.Desktop.ViewModels;

public class ConversationEntry
{
    public string Prompt { get; set; } = string.Empty;
    public string Response { get; set; } = string.Empty;
    public DateTime Timestamp { get; set; } = DateTime.Now;
    public int TokenCount { get; set; }
    public float TokensPerSecond { get; set; }
}

public class PromptTemplate
{
    public string Name { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
}

public partial class InferenceViewModel : WorkspaceViewModel
{
    private readonly IInferenceService _inferenceService;
    private readonly IDialogService _dialogService;
    private readonly IModelRepository _modelRepository;
    private readonly IGpuMonitorService _gpuMonitorService;
    private readonly ISettingsRepository _settingsRepository;
    private CancellationTokenSource? _generationCts;
    private DispatcherTimer? _timeoutTimer;
    private DateTime _generationStartTime;

    public override string Title => "Inference";
    public override MaterialIconKind Icon => MaterialIconKind.Chat;
    public override string NavigationKey => "inference";

    // Model Selection
    [ObservableProperty] private string? _selectedModelPath;
    [ObservableProperty] private string _modelInfo = "No model loaded";
    [ObservableProperty] private bool _isModelLoaded;
    [ObservableProperty] private bool _isLoadingModel;

    // Model Architecture Details (from metadata)
    [ObservableProperty] private bool _showModelDetails;
    [ObservableProperty] private string _modelFileName = "";
    [ObservableProperty] private string _modelFileSize = "";
    [ObservableProperty] private string _modelArchitecture = "";
    [ObservableProperty] private string _modelTokenizer = "";
    [ObservableProperty] private string _modelContextSize = "";
    [ObservableProperty] private string _modelParameters = "";
    [ObservableProperty] private string _modelTrainedOn = "";
    public bool HasModelMetadata => !string.IsNullOrEmpty(ModelArchitecture);

    // Generation Settings
    [ObservableProperty] private int _maxLength = 200;
    [ObservableProperty] private float _temperature = 0.8f;
    [ObservableProperty] private bool _streamTokens = true;
    [ObservableProperty] private bool _includeSpecialTokens;

    // Advanced Generation Settings
    [ObservableProperty] private int _topK = 50;
    [ObservableProperty] private float _topP = 0.9f;
    [ObservableProperty] private float _repetitionPenalty = 1.0f;
    [ObservableProperty] private bool _useAdvancedSettings;

    // Input/Output
    [ObservableProperty] private string _prompt = string.Empty;
    private string _output = string.Empty;
    public string Output
    {
        get => _output;
        set
        {
            if (SetProperty(ref _output, value))
            {
                OnPropertyChanged(nameof(DisplayOutput));
            }
        }
    }

    [ObservableProperty] private bool _isGenerating;
    [ObservableProperty] private int _tokenCount;
    [ObservableProperty] private float _tokensPerSecond;

    // Cursor animation
    private bool _showCursor;
    private DispatcherTimer? _cursorTimer;
    private const string CursorChar = "▌";

    public string DisplayOutput => IsGenerating && _showCursor ? _output + CursorChar : _output;

    public bool HasTokensPerSecond => TokensPerSecond > 0;
    public string GenerateButtonText => IsGenerating ? "Generating..." : "Generate";

    // Input character count
    public int PromptCharacterCount => Prompt?.Length ?? 0;
    public int PromptWordCount => string.IsNullOrWhiteSpace(Prompt) ? 0 : Prompt.Split(new[] { ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length;

    partial void OnPromptChanged(string value)
    {
        OnPropertyChanged(nameof(PromptCharacterCount));
        OnPropertyChanged(nameof(PromptWordCount));
    }

    // Conversation History
    public ObservableCollection<ConversationEntry> ConversationHistory { get; } = new();
    [ObservableProperty] private ConversationEntry? _selectedConversation;
    private int _promptHistoryIndex = -1;
    private readonly List<string> _promptHistory = new();

    // Prompt Templates
    public ObservableCollection<PromptTemplate> PromptTemplates { get; } = new()
    {
        new PromptTemplate { Name = "Continue writing...", Content = "Continue the following text:\n\n" },
        new PromptTemplate { Name = "Explain this:", Content = "Explain the following in simple terms:\n\n" },
        new PromptTemplate { Name = "Summarize:", Content = "Summarize the following text:\n\n" },
        new PromptTemplate { Name = "Translate:", Content = "Translate the following to English:\n\n" },
        new PromptTemplate { Name = "Question:", Content = "Answer the following question:\n\n" },
        new PromptTemplate { Name = "Story starter:", Content = "Once upon a time, " },
        new PromptTemplate { Name = "Technical doc:", Content = "Write documentation for the following:\n\n" },
        new PromptTemplate { Name = "Code comment:", Content = "Add comments to explain the following code:\n\n" }
    };
    [ObservableProperty] private PromptTemplate? _selectedTemplate;

    partial void OnSelectedTemplateChanged(PromptTemplate? value)
    {
        if (value != null)
        {
            Prompt = value.Content;
        }
    }

    // Temperature Presets
    public string[] TemperaturePresets { get; } = ["Creative", "Balanced", "Precise"];
    [ObservableProperty] private string _selectedTemperaturePreset = "Balanced";

    partial void OnSelectedTemperaturePresetChanged(string value)
    {
        Temperature = value switch
        {
            "Creative" => 1.0f,
            "Balanced" => 0.7f,
            "Precise" => 0.3f,
            _ => 0.7f
        };
    }

    // GPU Status
    [ObservableProperty] private int _gpuTemperature;
    [ObservableProperty] private string _gpuStatus = "Unknown";
    [ObservableProperty] private bool _isThrottling;
    [ObservableProperty] private bool _showThermalWarning;

    // Rate Limiting & Timeout Status
    [ObservableProperty] private int _maxTokensPerSecond = 100;
    [ObservableProperty] private int _generationTimeoutSeconds = 300;
    [ObservableProperty] private bool _enableRateLimiting = true;
    [ObservableProperty] private int _timeoutRemaining;
    [ObservableProperty] private bool _isNearRateLimit;
    [ObservableProperty] private string _rateLimitStatus = "";
    [ObservableProperty] private string _timeoutStatus = "";

    public bool ShowRateLimitWarning => EnableRateLimiting && IsNearRateLimit;
    public bool ShowTimeoutWarning => IsGenerating && TimeoutRemaining > 0 && TimeoutRemaining <= 30;
    public float RateLimitPercentage => EnableRateLimiting && MaxTokensPerSecond > 0
        ? Math.Min(100, (TokensPerSecond / MaxTokensPerSecond) * 100)
        : 0;

    public InferenceViewModel(
        IInferenceService inferenceService,
        IDialogService dialogService,
        IModelRepository modelRepository,
        IGpuMonitorService gpuMonitorService,
        ISettingsRepository settingsRepository)
    {
        _inferenceService = inferenceService;
        _dialogService = dialogService;
        _modelRepository = modelRepository;
        _gpuMonitorService = gpuMonitorService;
        _settingsRepository = settingsRepository;

        _inferenceService.TokenGenerated += OnTokenGenerated;
        _inferenceService.GenerationCompleted += OnGenerationCompleted;
        _gpuMonitorService.MetricsUpdated += OnGpuMetricsUpdated;

        // Load settings on construction
        _ = LoadSettingsAsync();
    }

    private async Task LoadSettingsAsync()
    {
        try
        {
            var settings = await _settingsRepository.LoadAsync();
            MaxTokensPerSecond = settings.MaxTokensPerSecond;
            GenerationTimeoutSeconds = settings.GenerationTimeoutSeconds;
            EnableRateLimiting = settings.EnableRateLimiting;
            UpdateRateLimitStatus();
        }
        catch
        {
            // Use defaults if settings fail to load
        }
    }

    private void UpdateRateLimitStatus()
    {
        if (EnableRateLimiting)
        {
            RateLimitStatus = $"{TokensPerSecond:F1} / {MaxTokensPerSecond} t/s";
            IsNearRateLimit = TokensPerSecond > MaxTokensPerSecond * 0.8f;
        }
        else
        {
            RateLimitStatus = $"{TokensPerSecond:F1} t/s (unlimited)";
            IsNearRateLimit = false;
        }
        OnPropertyChanged(nameof(ShowRateLimitWarning));
        OnPropertyChanged(nameof(RateLimitPercentage));
    }

    private void UpdateTimeoutStatus()
    {
        if (!IsGenerating)
        {
            TimeoutStatus = "";
            TimeoutRemaining = GenerationTimeoutSeconds;
            OnPropertyChanged(nameof(ShowTimeoutWarning));
            return;
        }

        var elapsed = DateTime.Now - _generationStartTime;
        var remaining = GenerationTimeoutSeconds - (int)elapsed.TotalSeconds;
        TimeoutRemaining = Math.Max(0, remaining);

        if (remaining <= 0)
        {
            TimeoutStatus = "Timeout!";
            // Auto-stop on timeout
            StopGeneration();
        }
        else if (remaining <= 30)
        {
            TimeoutStatus = $"Timeout: {remaining}s (warning)";
        }
        else
        {
            var mins = remaining / 60;
            var secs = remaining % 60;
            TimeoutStatus = $"Timeout: {mins}:{secs:D2}";
        }
        OnPropertyChanged(nameof(ShowTimeoutWarning));
    }

    [RelayCommand]
    private async Task BrowseModel()
    {
        var path = await _dialogService.PickOpenFileAsync(
            "Select Model",
            new[] { "Prima Binary|*.bin", "All Files|*.*" });

        if (path != null)
        {
            await LoadModel(path);
        }
    }

    /// <summary>
    /// Loads a model handed over by another screen (Model Library's Chat, or "Try it in Inference" after training).
    /// </summary>
    public override void ApplyNavigationParameter(object parameter)
    {
        string? path = parameter switch
        {
            ModelEntry model => model.FilePath,
            string text => text,
            _ => null,
        };

        if (!string.IsNullOrWhiteSpace(path) && !IsGenerating && !IsLoadingModel)
        {
            _ = LoadModel(path);
        }
    }

    [RelayCommand]
    private async Task LoadModel(string path)
    {
        try
        {
            IsLoadingModel = true;
            SelectedModelPath = path;

            await _inferenceService.LoadModelAsync(path);

            IsModelLoaded = true;
            ModelInfo = $"Loaded: {System.IO.Path.GetFileName(path)}";

            // Load model metadata for details display
            LoadModelMetadata(path);
        }
        catch (Exception ex)
        {
            await _dialogService.ShowErrorAsync("Load Error", $"Failed to load model: {ex.Message}");
            IsModelLoaded = false;
            ModelInfo = "No model loaded";
            ClearModelDetails();
        }
        finally
        {
            IsLoadingModel = false;
        }
    }

    private void LoadModelMetadata(string modelPath)
    {
        ClearModelDetails();

        try
        {
            var fileInfo = new FileInfo(modelPath);
            ModelFileName = fileInfo.Name;
            ModelFileSize = FormatFileSize(fileInfo.Length);

            // Read the companion .json metadata written by training (Prima.Core's ModelSerializer format)
            var metadataPath = Path.ChangeExtension(modelPath, ".json");
            if (File.Exists(metadataPath))
            {
                var metadata = ModelSerializer.LoadMetadata(metadataPath);
                var config = metadata.Configuration;

                ModelArchitecture = $"{Plural(config.NumberOfLayers, "layer")} · {Plural(config.NumberOfHeads, "head")} · {config.EmbeddingDimension} embedding";
                ModelTokenizer = $"{FormatTokenizerName(metadata.TokenizerType)} · {config.VocabularySize:N0} tokens";
                ModelContextSize = $"{config.ContextSize} tokens";

                long paramCount = EstimateParameterCount(config);
                ModelParameters = paramCount >= 1_000_000
                    ? $"{paramCount / 1_000_000.0:F1}M"
                    : $"{paramCount / 1_000.0:F1}K";

                // The metadata does not record the training data, so the "Trained on" row stays hidden.
                ModelTrainedOn = "";
            }
        }
        catch
        {
            // Metadata loading is optional
        }

        OnPropertyChanged(nameof(HasModelMetadata));
    }

    private static string Plural(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

    private static string FormatTokenizerName(TokenizerType type) => type switch
    {
        TokenizerType.Bpe => "BPE",
        _ => type.ToString(),
    };

    /// <summary>
    /// Counts the weights in Prima's transformer for a configuration (embeddings, blocks, final norm, output projection).
    /// </summary>
    private static long EstimateParameterCount(ModelConfiguration c)
    {
        long e = c.EmbeddingDimension, f = c.FeedForwardDimension, v = c.VocabularySize, ctx = c.ContextSize;
        long perLayer = 4 * (e * e + e)          // query, key, value and output projections
                        + (e * f + f) + (f * e + e) // feed-forward
                        + 4 * e;                    // two layer norms
        return v * e + ctx * e + c.NumberOfLayers * perLayer + 2 * e + e * v;
    }

    private void ClearModelDetails()
    {
        ModelFileName = "";
        ModelFileSize = "";
        ModelArchitecture = "";
        ModelTokenizer = "";
        ModelContextSize = "";
        ModelParameters = "";
        ModelTrainedOn = "";
        ShowModelDetails = false;
        OnPropertyChanged(nameof(HasModelMetadata));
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
    private void ToggleModelDetails()
    {
        ShowModelDetails = !ShowModelDetails;
    }

    [RelayCommand]
    private void UnloadModel()
    {
        _inferenceService.UnloadModel();
        IsModelLoaded = false;
        SelectedModelPath = null;
        ModelInfo = "No model loaded";
        ClearModelDetails();
    }

    [RelayCommand(CanExecute = nameof(CanGenerate))]
    private async Task Generate()
    {
        if (string.IsNullOrWhiteSpace(Prompt))
        {
            await _dialogService.ShowWarningAsync("Empty Prompt", "Please enter a prompt.");
            return;
        }

        IsGenerating = true;
        Output = string.Empty;
        TokenCount = 0;
        TokensPerSecond = 0;
        _generationStartTime = DateTime.Now;

        // Start timeout timer
        StartTimeoutTimer();
        UpdateTimeoutStatus();

        var config = new InferenceConfiguration(
            MaxLength: MaxLength,
            Temperature: Temperature,
            Stream: StreamTokens,
            IncludeSpecialTokens: IncludeSpecialTokens,
            TopK: TopK,
            TopP: TopP,
            RepetitionPenalty: RepetitionPenalty,
            MaxTokensPerSecond: EnableRateLimiting ? MaxTokensPerSecond : 0,
            GenerationTimeoutSeconds: GenerationTimeoutSeconds
        );

        _generationCts = new CancellationTokenSource();

        try
        {
            if (StreamTokens)
            {
                await foreach (var token in _inferenceService.GenerateStreamingAsync(Prompt, config, _generationCts.Token))
                {
                    // Tokens are added via event handler
                }
            }
            else
            {
                Output = await _inferenceService.GenerateAsync(Prompt, config, _generationCts.Token);
            }
        }
        catch (OperationCanceledException)
        {
            // Generation was stopped
        }
        finally
        {
            StopTimeoutTimer();
            IsGenerating = false;
        }
    }

    private void StartTimeoutTimer()
    {
        _timeoutTimer?.Stop();
        _timeoutTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _timeoutTimer.Tick += (_, _) => UpdateTimeoutStatus();
        _timeoutTimer.Start();
    }

    private void StopTimeoutTimer()
    {
        _timeoutTimer?.Stop();
        _timeoutTimer = null;
        TimeoutStatus = "";
    }

    private bool CanGenerate() => IsModelLoaded && !IsGenerating;

    [RelayCommand]
    private void StopGeneration()
    {
        _inferenceService.StopGeneration();
    }

    [RelayCommand]
    private void ClearOutput()
    {
        Prompt = string.Empty;
        Output = string.Empty;
        TokenCount = 0;
    }

    [RelayCommand]
    private async Task CopyOutput()
    {
        if (string.IsNullOrEmpty(Output))
        {
            return;
        }

        var window = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        var clipboard = window != null ? TopLevel.GetTopLevel(window)?.Clipboard : null;
        if (clipboard == null)
        {
            await _dialogService.ShowErrorAsync("Copy", "The clipboard is not available.");
            return;
        }

        await clipboard.SetTextAsync(Output);
        await _dialogService.ShowInfoAsync("Copied", "Output copied to clipboard.");
    }

    [RelayCommand]
    private void NewConversation()
    {
        ConversationHistory.Clear();
        Prompt = string.Empty;
        Output = string.Empty;
        TokenCount = 0;
        TokensPerSecond = 0;
        _promptHistoryIndex = -1;
    }

    [RelayCommand]
    private async Task SaveConversation()
    {
        if (ConversationHistory.Count == 0)
        {
            await _dialogService.ShowWarningAsync("No Conversation", "There is no conversation to save.");
            return;
        }

        var path = await _dialogService.PickSaveFileAsync(
            "Save Conversation",
            $"conversation_{DateTime.Now:yyyyMMdd_HHmmss}.json",
            new[] { "JSON Files|*.json" });

        if (path != null)
        {
            try
            {
                var json = JsonSerializer.Serialize(ConversationHistory, new JsonSerializerOptions { WriteIndented = true });
                await File.WriteAllTextAsync(path, json);
                await _dialogService.ShowInfoAsync("Saved", "Conversation saved successfully.");
            }
            catch (Exception ex)
            {
                await _dialogService.ShowErrorAsync("Save Error", $"Failed to save conversation: {ex.Message}");
            }
        }
    }

    [RelayCommand]
    private async Task LoadConversation()
    {
        var path = await _dialogService.PickOpenFileAsync(
            "Load Conversation",
            new[] { "JSON Files|*.json" });

        if (path != null)
        {
            try
            {
                var json = await File.ReadAllTextAsync(path);
                var history = JsonSerializer.Deserialize<List<ConversationEntry>>(json);
                if (history != null)
                {
                    ConversationHistory.Clear();
                    foreach (var entry in history)
                    {
                        ConversationHistory.Add(entry);
                    }
                    await _dialogService.ShowInfoAsync("Loaded", $"Loaded {history.Count} conversation entries.");
                }
            }
            catch (Exception ex)
            {
                await _dialogService.ShowErrorAsync("Load Error", $"Failed to load conversation: {ex.Message}");
            }
        }
    }

    [RelayCommand]
    private void PreviousPrompt()
    {
        if (_promptHistory.Count == 0) return;

        if (_promptHistoryIndex < _promptHistory.Count - 1)
        {
            _promptHistoryIndex++;
            Prompt = _promptHistory[_promptHistory.Count - 1 - _promptHistoryIndex];
        }
    }

    [RelayCommand]
    private void NextPrompt()
    {
        if (_promptHistory.Count == 0) return;

        if (_promptHistoryIndex > 0)
        {
            _promptHistoryIndex--;
            Prompt = _promptHistory[_promptHistory.Count - 1 - _promptHistoryIndex];
        }
        else if (_promptHistoryIndex == 0)
        {
            _promptHistoryIndex = -1;
            Prompt = string.Empty;
        }
    }

    [RelayCommand]
    private void UseSelectedConversation()
    {
        if (SelectedConversation != null)
        {
            Prompt = SelectedConversation.Prompt;
            Output = SelectedConversation.Response;
        }
    }

    [RelayCommand]
    private async Task SaveOutput()
    {
        if (string.IsNullOrEmpty(Output))
        {
            await _dialogService.ShowWarningAsync("No Output", "There is no output to save.");
            return;
        }

        var path = await _dialogService.PickSaveFileAsync(
            "Save Output",
            $"output_{DateTime.Now:yyyyMMdd_HHmmss}.txt",
            new[] { "Text Files|*.txt", "All Files|*.*" });

        if (path != null)
        {
            try
            {
                await File.WriteAllTextAsync(path, Output);
                await _dialogService.ShowInfoAsync("Saved", "Output saved successfully.");
            }
            catch (Exception ex)
            {
                await _dialogService.ShowErrorAsync("Save Error", $"Failed to save output: {ex.Message}");
            }
        }
    }

    private void OnTokenGenerated(string token)
    {
        Output += token;
        TokenCount++;
    }

    private void OnGenerationCompleted(string fullOutput, int tokenCount, float tokensPerSecond)
    {
        TokenCount = tokenCount;
        TokensPerSecond = tokensPerSecond;
        OnPropertyChanged(nameof(HasTokensPerSecond));
        UpdateRateLimitStatus();

        // Add to conversation history
        var entry = new ConversationEntry
        {
            Prompt = Prompt,
            Response = Output,
            Timestamp = DateTime.Now,
            TokenCount = tokenCount,
            TokensPerSecond = tokensPerSecond
        };
        ConversationHistory.Add(entry);

        // Add to prompt history for navigation
        if (!string.IsNullOrWhiteSpace(Prompt) && !_promptHistory.Contains(Prompt))
        {
            _promptHistory.Add(Prompt);
            if (_promptHistory.Count > 50) _promptHistory.RemoveAt(0); // Keep last 50 prompts
        }
        _promptHistoryIndex = -1;
    }

    partial void OnIsGeneratingChanged(bool value)
    {
        OnPropertyChanged(nameof(GenerateButtonText));
        if (value)
        {
            StartCursorBlink();
        }
        else
        {
            StopCursorBlink();
        }
    }

    private void StartCursorBlink()
    {
        _showCursor = true;
        _cursorTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(530)
        };
        _cursorTimer.Tick += (_, _) =>
        {
            _showCursor = !_showCursor;
            OnPropertyChanged(nameof(DisplayOutput));
        };
        _cursorTimer.Start();
        OnPropertyChanged(nameof(DisplayOutput));
    }

    private void StopCursorBlink()
    {
        _cursorTimer?.Stop();
        _cursorTimer = null;
        _showCursor = false;
        OnPropertyChanged(nameof(DisplayOutput));
    }

    private void OnGpuMetricsUpdated(GpuMetrics metrics)
    {
        GpuTemperature = metrics.TemperatureCelsius;
        GpuStatus = metrics.Status.ToString();
        IsThrottling = metrics.Status == Models.GpuStatus.Throttling;
        ShowThermalWarning = metrics.Status == Models.GpuStatus.Warning ||
                             metrics.Status == Models.GpuStatus.Throttling ||
                             metrics.Status == Models.GpuStatus.Critical;
    }

    protected override void OnDispose()
    {
        _inferenceService.TokenGenerated -= OnTokenGenerated;
        _inferenceService.GenerationCompleted -= OnGenerationCompleted;
        _gpuMonitorService.MetricsUpdated -= OnGpuMetricsUpdated;
        StopCursorBlink();
        _generationCts?.Dispose();
    }
}
