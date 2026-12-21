namespace Prima.Core
{
    /// <summary>
    /// Configuration settings for creating and training a transformer language model.
    /// </summary>
    public class ModelConfiguration
    {
        /// <summary>
        /// Gets or sets the name of the model.
        /// </summary>
        public string ModelName { get; set; } = "PrimaGPT";

        /// <summary>
        /// Gets or sets the size of the vocabulary (number of unique tokens).
        /// </summary>
        public int VocabularySize { get; set; } = 256;

        /// <summary>
        /// Gets or sets the embedding dimension size.
        /// </summary>
        public int EmbeddingDimension { get; set; } = 128;

        /// <summary>
        /// Gets or sets the number of attention heads.
        /// </summary>
        public int NumberOfHeads { get; set; } = 4;

        /// <summary>
        /// Gets or sets the number of transformer layers.
        /// </summary>
        public int NumberOfLayers { get; set; } = 4;

        /// <summary>
        /// Gets or sets the feed-forward hidden dimension.
        /// </summary>
        public int FeedForwardDimension { get; set; } = 512;

        /// <summary>
        /// Gets or sets the context window size (maximum sequence length).
        /// </summary>
        public int ContextSize { get; set; } = 128;

        /// <summary>
        /// Gets or sets the dropout rate for regularization.
        /// </summary>
        public float DropoutRate { get; set; } = 0.1f;

        /// <summary>
        /// Gets or sets the number of training epochs.
        /// </summary>
        public int Epochs { get; set; } = 10;

        /// <summary>
        /// Gets or sets the learning rate for training.
        /// </summary>
        public float LearningRate { get; set; } = 0.001f;

        /// <summary>
        /// Gets or sets the batch size for training.
        /// </summary>
        public int BatchSize { get; set; } = 32;

        /// <summary>
        /// Gets or sets whether to use streaming batches with a sliding window.
        /// </summary>
        public bool UseStreamingBatches { get; set; } = false;

        /// <summary>
        /// Gets or sets the overlap between consecutive sliding windows.
        /// Must be less than ContextSize.
        /// </summary>
        public int SlidingWindowOverlap { get; set; } = 0;

        /// <summary>
        /// Gets or sets the tokenizer type to use.
        /// </summary>
        public TokenizerType TokenizerType { get; set; } = TokenizerType.Byte;

        /// <summary>
        /// Gets or sets the path to tokenizer vocabulary file (for Word/BPE).
        /// </summary>
        public string? TokenizerVocabularyPath { get; set; }

        /// <summary>
        /// Gets or sets the path to tokenizer merges file (for BPE).
        /// </summary>
        public string? TokenizerMergesPath { get; set; }

        /// <summary>
        /// Gets or sets the character set for character tokenizer.
        /// Options: "ascii", "extended", "custom", or a string of characters.
        /// </summary>
        public string? CharacterSet { get; set; }

        /// <summary>
        /// Gets or sets the device preference for training/inference.
        /// Default: Auto (use GPU if available, fallback to CPU).
        /// </summary>
        public DeviceManager.DevicePreference DevicePreference { get; set; }
            = DeviceManager.DevicePreference.Auto;

        /// <summary>
        /// Gets or sets the minimum GPU memory required in MB.
        /// If GPU has less memory, falls back to CPU.
        /// Default: 512MB.
        /// </summary>
        public int MinimumGpuMemoryMb { get; set; } = 512;

        // ========== GPU Safety Settings ==========

        /// <summary>
        /// Gets or sets the safety mode for thermal protection.
        /// Default: Balanced.
        /// </summary>
        public SafetyMode SafetyMode { get; set; } = SafetyMode.Balanced;

        /// <summary>
        /// Gets or sets the GPU warning temperature in Celsius.
        /// When reached, warnings are logged.
        /// Default: 75 (or mode default).
        /// </summary>
        public int? GpuWarningTemperature { get; set; }

        /// <summary>
        /// Gets or sets the GPU throttle temperature in Celsius.
        /// When reached, batch processing slows down.
        /// Default: 80 (or mode default).
        /// </summary>
        public int? GpuThrottleTemperature { get; set; }

        /// <summary>
        /// Gets or sets the GPU critical temperature in Celsius.
        /// When reached, training pauses until cooled.
        /// Default: 85 (or mode default).
        /// </summary>
        public int? GpuCriticalTemperature { get; set; }

        /// <summary>
        /// Gets or sets the GPU shutdown temperature in Celsius.
        /// When reached, training aborts with emergency checkpoint.
        /// Default: 90 (or mode default).
        /// </summary>
        public int? GpuShutdownTemperature { get; set; }

        /// <summary>
        /// Gets or sets whether thermal protection is disabled.
        /// Default: false (protection enabled).
        /// </summary>
        public bool DisableThermalProtection { get; set; } = false;

        /// <summary>
        /// Gets or sets the delay in milliseconds between batches when throttling.
        /// Default: 100 (or mode default).
        /// </summary>
        public int? ThrottleDelayMs { get; set; }

        /// <summary>
        /// Gets or sets the cooldown period in seconds between epochs.
        /// Default: 30 (or mode default).
        /// </summary>
        public int? EpochCooldownSeconds { get; set; }

        /// <summary>
        /// Gets or sets the checkpoint interval in minutes.
        /// 0 = disabled.
        /// Default: 15 (or mode default).
        /// </summary>
        public int? CheckpointIntervalMinutes { get; set; }

        /// <summary>
        /// Gets or sets whether to save a checkpoint when training pauses because the device is too hot.
        /// Default: false.
        /// </summary>
        public bool CheckpointOnPause { get; set; } = false;

        /// <summary>
        /// Gets or sets whether eco mode is enabled (70% power, lower temps).
        /// Default: false.
        /// </summary>
        public bool EcoMode { get; set; } = false;

        /// <summary>
        /// Gets or sets the power limit in watts.
        /// 0 = GPU default TDP.
        /// </summary>
        public int PowerLimitWatts { get; set; } = 0;

        /// <summary>
        /// Gets or sets whether to allow memory overflow (bypass validation).
        /// Default: false.
        /// </summary>
        public bool AllowMemoryOverflow { get; set; } = false;

        /// <summary>
        /// Gets or sets whether to allow large context sizes (>1024).
        /// Default: false.
        /// </summary>
        public bool AllowLargeContext { get; set; } = false;

        /// <summary>
        /// Gets or sets whether to run garbage collection between epochs.
        /// Default: true, except that performance and unrestricted modes always skip it.
        /// </summary>
        public bool GcBetweenEpochs { get; set; } = true;

        /// <summary>
        /// Gets or sets the maximum tokens per second for inference rate limiting.
        /// 0 = unlimited.
        /// </summary>
        public int MaxTokensPerSecond { get; set; } = 0;

        /// <summary>
        /// Gets or sets the generation timeout in seconds.
        /// 0 = unlimited.
        /// </summary>
        public int GenerationTimeoutSeconds { get; set; } = 300;

        /// <summary>
        /// Gets or sets the thermal check interval during inference (tokens between checks).
        /// </summary>
        public int InferenceThermalCheckInterval { get; set; } = 100;

        /// <summary>
        /// Gets or sets the path for thermal log file.
        /// Null = no thermal logging to file.
        /// </summary>
        public string? ThermalLogPath { get; set; }

        /// <summary>
        /// Gets or sets the checkpoint directory for automatic checkpoints.
        /// </summary>
        public string? CheckpointDirectory { get; set; }

        /// <summary>
        /// Builds SafetySettings from this configuration.
        /// Individual settings override mode defaults.
        /// </summary>
        public SafetySettings BuildSafetySettings()
        {
            var settings = SafetySettings.FromMode(SafetyMode);

            // Apply individual overrides
            if (GpuWarningTemperature.HasValue)
                settings.WarningTemperature = GpuWarningTemperature.Value;
            if (GpuThrottleTemperature.HasValue)
                settings.ThrottleTemperature = GpuThrottleTemperature.Value;
            if (GpuCriticalTemperature.HasValue)
                settings.CriticalTemperature = GpuCriticalTemperature.Value;
            if (GpuShutdownTemperature.HasValue)
                settings.ShutdownTemperature = GpuShutdownTemperature.Value;
            if (ThrottleDelayMs.HasValue)
                settings.ThrottleDelayMs = ThrottleDelayMs.Value;
            if (EpochCooldownSeconds.HasValue)
                settings.EpochCooldownSeconds = EpochCooldownSeconds.Value;
            if (CheckpointIntervalMinutes.HasValue)
                settings.CheckpointIntervalMinutes = CheckpointIntervalMinutes.Value;

            // These switches only add to what the mode already chose; their defaults must not undo it
            // (unrestricted turns protection off, performance and unrestricted skip the collection between epochs).
            settings.ThermalProtectionEnabled &= !DisableThermalProtection;
            settings.AllowMemoryOverflow |= AllowMemoryOverflow;
            settings.AllowLargeContext |= AllowLargeContext;
            settings.GcBetweenEpochs &= GcBetweenEpochs;
            settings.CheckpointOnPause = CheckpointOnPause;
            settings.PowerLimitWatts = PowerLimitWatts;
            settings.MaxTokensPerSecond = MaxTokensPerSecond;
            settings.GenerationTimeoutSeconds = GenerationTimeoutSeconds;
            settings.InferenceThermalCheckInterval = InferenceThermalCheckInterval;

            if (EcoMode)
            {
                settings.ApplyEcoMode();
            }

            return settings;
        }
    }
}
