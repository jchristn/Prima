namespace Prima.Core
{
    using System;

    /// <summary>
    /// Pre-configured safety profiles for GPU protection during training and inference.
    /// </summary>
    public enum SafetyMode
    {
        /// <summary>
        /// Aggressive throttling, frequent checkpoints, lower temperature thresholds.
        /// Recommended for consumer GPUs and laptops.
        /// </summary>
        Conservative,

        /// <summary>
        /// Default settings suitable for most hardware.
        /// Provides a balance between performance and protection.
        /// </summary>
        Balanced,

        /// <summary>
        /// Relaxed limits for datacenter GPUs with proper cooling.
        /// Higher temperature thresholds, less frequent checkpoints.
        /// </summary>
        Performance,

        /// <summary>
        /// All safeguards disabled. Use only if you understand the risks.
        /// Requires explicit opt-in via --i-accept-the-risk flag.
        /// </summary>
        Unrestricted
    }

    /// <summary>
    /// Safety settings derived from a SafetyMode or custom configuration.
    /// </summary>
    public class SafetySettings
    {
        /// <summary>
        /// Gets or sets the safety mode.
        /// </summary>
        public SafetyMode Mode { get; set; } = SafetyMode.Balanced;

        /// <summary>
        /// Gets or sets the temperature at which to log warnings (Celsius).
        /// </summary>
        public int WarningTemperature { get; set; } = 75;

        /// <summary>
        /// Gets or sets the temperature at which to start throttling (Celsius).
        /// </summary>
        public int ThrottleTemperature { get; set; } = 80;

        /// <summary>
        /// Gets or sets the temperature at which to pause training (Celsius).
        /// </summary>
        public int CriticalTemperature { get; set; } = 85;

        /// <summary>
        /// Gets or sets the temperature at which to emergency shutdown (Celsius).
        /// </summary>
        public int ShutdownTemperature { get; set; } = 90;

        /// <summary>
        /// Gets or sets the target temperature to cool to after critical threshold.
        /// </summary>
        public int CooldownTargetTemperature { get; set; } = 70;

        /// <summary>
        /// Gets or sets the delay in milliseconds between batches when throttling.
        /// </summary>
        public int ThrottleDelayMs { get; set; } = 100;

        /// <summary>
        /// Gets or sets the cooldown period in seconds between epochs.
        /// </summary>
        public int EpochCooldownSeconds { get; set; } = 30;

        /// <summary>
        /// Gets or sets the checkpoint interval in minutes.
        /// </summary>
        public int CheckpointIntervalMinutes { get; set; } = 15;

        /// <summary>
        /// Gets or sets whether training saves a checkpoint before it pauses at the critical temperature.
        /// </summary>
        public bool CheckpointOnPause { get; set; } = false;

        /// <summary>
        /// Gets or sets the maximum batch size allowed.
        /// </summary>
        public int MaxBatchSize { get; set; } = 128;

        /// <summary>
        /// Gets or sets the power limit in watts (0 = GPU default TDP).
        /// </summary>
        public int PowerLimitWatts { get; set; } = 0;

        /// <summary>
        /// Gets or sets whether eco mode is enabled (70% power limit).
        /// </summary>
        public bool EcoMode { get; set; } = false;

        /// <summary>
        /// Gets or sets whether thermal protection is enabled.
        /// </summary>
        public bool ThermalProtectionEnabled { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to allow memory overflow (bypass validation).
        /// </summary>
        public bool AllowMemoryOverflow { get; set; } = false;

        /// <summary>
        /// Gets or sets whether to allow large context sizes (>1024).
        /// </summary>
        public bool AllowLargeContext { get; set; } = false;

        /// <summary>
        /// Gets or sets whether to run GC between epochs.
        /// </summary>
        public bool GcBetweenEpochs { get; set; } = true;

        /// <summary>
        /// Gets or sets the CUDA sync frequency (batches between syncs, 0 = every batch).
        /// </summary>
        public int SyncFrequency { get; set; } = 0;

        /// <summary>
        /// Gets or sets the maximum tokens per second for inference (0 = unlimited).
        /// </summary>
        public int MaxTokensPerSecond { get; set; } = 0;

        /// <summary>
        /// Gets or sets the generation timeout in seconds (0 = unlimited).
        /// </summary>
        public int GenerationTimeoutSeconds { get; set; } = 300;

        /// <summary>
        /// Gets or sets the thermal check interval during inference (tokens between checks).
        /// </summary>
        public int InferenceThermalCheckInterval { get; set; } = 100;

        /// <summary>
        /// Gets or sets the inference batch size (separate from training batch).
        /// </summary>
        public int InferenceBatchSize { get; set; } = 8;

        /// <summary>
        /// Gets or sets how many degrees Celsius are added to every temperature threshold when the reading comes
        /// from a CPU sensor. CPUs are designed to run hotter than GPUs (most throttle themselves near 100°C), so
        /// the GPU thresholds shifted by this offset are used for CPU runs.
        /// </summary>
        public int CpuTemperatureOffset { get; set; } = 10;

        /// <summary>
        /// Gets or sets how many degrees below the throttle temperature the device must cool before throttling ends
        /// (hysteresis, so the run does not flap in and out of throttling).
        /// </summary>
        public int ThrottleHysteresis { get; set; } = 3;

        /// <summary>
        /// Gets or sets the longest a run stays paused at critical temperature before it saves a checkpoint and
        /// stops (0 = wait indefinitely).
        /// </summary>
        public int MaxPauseMinutes { get; set; } = 10;

        /// <summary>
        /// Creates default settings for the specified safety mode.
        /// </summary>
        /// <param name="mode">The safety mode.</param>
        /// <returns>Safety settings configured for the mode.</returns>
        public static SafetySettings FromMode(SafetyMode mode)
        {
            return mode switch
            {
                SafetyMode.Conservative => CreateConservative(),
                SafetyMode.Balanced => CreateBalanced(),
                SafetyMode.Performance => CreatePerformance(),
                SafetyMode.Unrestricted => CreateUnrestricted(),
                _ => CreateBalanced()
            };
        }

        /// <summary>
        /// Creates Conservative mode settings.
        /// Recommended for consumer GPUs.
        /// </summary>
        public static SafetySettings CreateConservative()
        {
            return new SafetySettings
            {
                Mode = SafetyMode.Conservative,
                WarningTemperature = 70,
                ThrottleTemperature = 75,
                CriticalTemperature = 80,
                ShutdownTemperature = 85,
                CooldownTargetTemperature = 65,
                ThrottleDelayMs = 150,
                EpochCooldownSeconds = 60,
                CheckpointIntervalMinutes = 10,
                MaxBatchSize = 64,
                GcBetweenEpochs = true,
                MaxTokensPerSecond = 50,
                GenerationTimeoutSeconds = 180,
                InferenceThermalCheckInterval = 50
            };
        }

        /// <summary>
        /// Creates Balanced mode settings (default).
        /// </summary>
        public static SafetySettings CreateBalanced()
        {
            return new SafetySettings
            {
                Mode = SafetyMode.Balanced,
                WarningTemperature = 75,
                ThrottleTemperature = 80,
                CriticalTemperature = 85,
                ShutdownTemperature = 90,
                CooldownTargetTemperature = 70,
                ThrottleDelayMs = 100,
                EpochCooldownSeconds = 30,
                CheckpointIntervalMinutes = 15,
                MaxBatchSize = 128,
                GcBetweenEpochs = true,
                MaxTokensPerSecond = 100,
                GenerationTimeoutSeconds = 300,
                InferenceThermalCheckInterval = 100
            };
        }

        /// <summary>
        /// Creates Performance mode settings.
        /// For datacenter/workstation GPUs with proper cooling.
        /// </summary>
        public static SafetySettings CreatePerformance()
        {
            return new SafetySettings
            {
                Mode = SafetyMode.Performance,
                WarningTemperature = 80,
                ThrottleTemperature = 85,
                CriticalTemperature = 88,
                ShutdownTemperature = 92,
                CooldownTargetTemperature = 75,
                ThrottleDelayMs = 50,
                EpochCooldownSeconds = 10,
                CheckpointIntervalMinutes = 30,
                MaxBatchSize = 256,
                GcBetweenEpochs = false,
                MaxTokensPerSecond = 0, // Unlimited
                GenerationTimeoutSeconds = 600,
                InferenceThermalCheckInterval = 200
            };
        }

        /// <summary>
        /// Creates Unrestricted mode settings.
        /// All safeguards disabled - use at your own risk.
        /// </summary>
        public static SafetySettings CreateUnrestricted()
        {
            return new SafetySettings
            {
                Mode = SafetyMode.Unrestricted,
                ThermalProtectionEnabled = false,
                WarningTemperature = 100,
                ThrottleTemperature = 100,
                CriticalTemperature = 100,
                ShutdownTemperature = 100,
                CooldownTargetTemperature = 100,
                ThrottleDelayMs = 0,
                EpochCooldownSeconds = 0,
                CheckpointIntervalMinutes = 0,
                MaxBatchSize = int.MaxValue,
                AllowMemoryOverflow = true,
                AllowLargeContext = true,
                GcBetweenEpochs = false,
                MaxTokensPerSecond = 0,
                GenerationTimeoutSeconds = 0,
                InferenceThermalCheckInterval = 0
            };
        }

        /// <summary>
        /// Applies eco mode adjustments to the settings.
        /// Lowers all thermal thresholds by 10C and sets 70% power target.
        /// </summary>
        public void ApplyEcoMode()
        {
            if (EcoMode)
            {
                return; // Already applied
            }

            EcoMode = true;
            WarningTemperature = Math.Max(50, WarningTemperature - 10);
            ThrottleTemperature = Math.Max(55, ThrottleTemperature - 10);
            CriticalTemperature = Math.Max(60, CriticalTemperature - 10);
            ShutdownTemperature = Math.Max(65, ShutdownTemperature - 10);
            CooldownTargetTemperature = Math.Max(45, CooldownTargetTemperature - 10);
        }

        /// <summary>
        /// Validates the settings and returns any issues.
        /// </summary>
        /// <returns>List of validation errors, empty if valid.</returns>
        public string[] Validate()
        {
            var errors = new System.Collections.Generic.List<string>();

            if (WarningTemperature >= ThrottleTemperature)
            {
                errors.Add($"Warning temperature ({WarningTemperature}°C) must be less than throttle temperature ({ThrottleTemperature}°C)");
            }

            if (ThrottleTemperature >= CriticalTemperature)
            {
                errors.Add($"Throttle temperature ({ThrottleTemperature}°C) must be less than critical temperature ({CriticalTemperature}°C)");
            }

            if (CriticalTemperature >= ShutdownTemperature)
            {
                errors.Add($"Critical temperature ({CriticalTemperature}°C) must be less than shutdown temperature ({ShutdownTemperature}°C)");
            }

            if (CooldownTargetTemperature >= ThrottleTemperature)
            {
                errors.Add($"Cooldown target ({CooldownTargetTemperature}°C) must be less than throttle temperature ({ThrottleTemperature}°C)");
            }

            if (MaxBatchSize <= 0)
            {
                errors.Add("Max batch size must be greater than 0");
            }

            if (ThrottleDelayMs < 0)
            {
                errors.Add("Throttle delay cannot be negative");
            }

            return errors.ToArray();
        }

        /// <summary>
        /// Returns a summary of the safety settings.
        /// </summary>
        public override string ToString()
        {
            if (!ThermalProtectionEnabled)
            {
                return $"Safety Mode: {Mode} (THERMAL PROTECTION DISABLED)";
            }

            return $"Safety Mode: {Mode} | " +
                   $"Temps: W:{WarningTemperature}°C T:{ThrottleTemperature}°C C:{CriticalTemperature}°C S:{ShutdownTemperature}°C | " +
                   $"Epoch cooldown: {EpochCooldownSeconds}s | " +
                   $"Max batch: {MaxBatchSize}" +
                   (EcoMode ? " | ECO MODE" : "");
        }
    }
}
