namespace Prima.Core
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Current thermal state of the GPU.
    /// </summary>
    public enum ThermalState
    {
        /// <summary>Temperature is normal, no action needed.</summary>
        Normal,
        /// <summary>Temperature is at warning level.</summary>
        Warning,
        /// <summary>Temperature is at throttle level, reducing load.</summary>
        Throttling,
        /// <summary>Temperature is critical, training paused.</summary>
        Critical,
        /// <summary>Temperature is at shutdown level, aborting.</summary>
        Shutdown
    }

    /// <summary>
    /// Result of a thermal check indicating required actions.
    /// </summary>
    public readonly struct ThermalCheckResult
    {
        /// <summary>Gets the thermal state.</summary>
        public ThermalState State { get; }
        /// <summary>Gets the current GPU metrics.</summary>
        public GpuMetrics? Metrics { get; }
        /// <summary>Gets the recommended delay in milliseconds.</summary>
        public int RecommendedDelayMs { get; }
        /// <summary>Gets whether a checkpoint should be saved.</summary>
        public bool ShouldSaveCheckpoint { get; }
        /// <summary>Gets whether training should be aborted.</summary>
        public bool ShouldAbort { get; }
        /// <summary>Gets a status message for the user.</summary>
        public string Message { get; }

        /// <summary>
        /// Creates a new thermal check result.
        /// </summary>
        public ThermalCheckResult(
            ThermalState state,
            GpuMetrics? metrics,
            int recommendedDelayMs,
            bool shouldSaveCheckpoint,
            bool shouldAbort,
            string message)
        {
            State = state;
            Metrics = metrics;
            RecommendedDelayMs = recommendedDelayMs;
            ShouldSaveCheckpoint = shouldSaveCheckpoint;
            ShouldAbort = shouldAbort;
            Message = message;
        }

        /// <summary>
        /// Creates a normal result indicating no thermal issues.
        /// </summary>
        public static ThermalCheckResult CreateNormal(GpuMetrics? metrics = null)
        {
            return new ThermalCheckResult(ThermalState.Normal, metrics, 0, false, false, string.Empty);
        }
    }

    /// <summary>
    /// Controls thermal throttling, cooldown, and emergency shutdown behavior.
    /// </summary>
    /// <remarks>
    /// Legacy, NVIDIA-only helper kept for API compatibility. Prima's training, fine-tuning and generation loops
    /// use <see cref="SafetyGovernor"/> (vendor-neutral telemetry + <see cref="SafetyPolicy"/>) instead.
    /// </remarks>
    public sealed class ThermalThrottleController : IDisposable
    {
        private readonly GpuMonitor _gpuMonitor;
        private readonly SafetySettings _settings;
        private readonly ThermalLogger? _logger;
        private readonly Action<string>? _statusCallback;

        private ThermalState _currentState = ThermalState.Normal;
        private DateTime _lastStateChange = DateTime.UtcNow;
        private bool _disposed;

        /// <summary>
        /// Gets the current thermal state.
        /// </summary>
        public ThermalState CurrentState => _currentState;

        /// <summary>
        /// Gets the GPU monitor being used.
        /// </summary>
        public GpuMonitor GpuMonitor => _gpuMonitor;

        /// <summary>
        /// Gets the safety settings being used.
        /// </summary>
        public SafetySettings Settings => _settings;

        /// <summary>
        /// Gets whether throttling is currently active.
        /// </summary>
        public bool IsThrottling => _currentState == ThermalState.Throttling || _currentState == ThermalState.Critical;

        /// <summary>
        /// Event raised when thermal state changes.
        /// </summary>
        public event EventHandler<ThermalState>? StateChanged;

        /// <summary>
        /// Initializes a new instance of the ThermalThrottleController.
        /// </summary>
        /// <param name="gpuMonitor">The GPU monitor to use.</param>
        /// <param name="settings">The safety settings.</param>
        /// <param name="logger">Optional thermal logger.</param>
        /// <param name="statusCallback">Optional callback for status messages.</param>
        public ThermalThrottleController(
            GpuMonitor gpuMonitor,
            SafetySettings settings,
            ThermalLogger? logger = null,
            Action<string>? statusCallback = null)
        {
            _gpuMonitor = gpuMonitor ?? throw new ArgumentNullException(nameof(gpuMonitor));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _logger = logger;
            _statusCallback = statusCallback;
        }

        /// <summary>
        /// Checks the current GPU temperature and returns the required action.
        /// </summary>
        /// <param name="epoch">Current epoch number for logging.</param>
        /// <param name="batch">Current batch number for logging.</param>
        /// <returns>A result indicating what action to take.</returns>
        public ThermalCheckResult CheckTemperature(int epoch = 0, int batch = 0)
        {
            if (!_settings.ThermalProtectionEnabled || !_gpuMonitor.IsSupported)
            {
                return ThermalCheckResult.CreateNormal();
            }

            var metrics = _gpuMonitor.QueryMetrics(forceRefresh: true);
            if (!metrics.HasValue)
            {
                return ThermalCheckResult.CreateNormal();
            }

            int temp = metrics.Value.TemperatureCelsius;
            var previousState = _currentState;

            // Determine new state based on temperature
            ThermalState newState;
            if (temp >= _settings.ShutdownTemperature)
            {
                newState = ThermalState.Shutdown;
            }
            else if (temp >= _settings.CriticalTemperature)
            {
                newState = ThermalState.Critical;
            }
            else if (temp >= _settings.ThrottleTemperature)
            {
                newState = ThermalState.Throttling;
            }
            else if (temp >= _settings.WarningTemperature)
            {
                newState = ThermalState.Warning;
            }
            else
            {
                // Only return to normal if we've cooled below the target
                newState = _currentState == ThermalState.Normal ||
                           temp <= _settings.CooldownTargetTemperature
                    ? ThermalState.Normal
                    : _currentState;
            }

            // Handle state transitions
            if (newState != previousState)
            {
                _currentState = newState;
                _lastStateChange = DateTime.UtcNow;
                StateChanged?.Invoke(this, newState);

                LogStateTransition(previousState, newState, metrics.Value, epoch, batch);
            }

            // Build result based on current state
            return _currentState switch
            {
                ThermalState.Shutdown => new ThermalCheckResult(
                    ThermalState.Shutdown,
                    metrics,
                    0,
                    shouldSaveCheckpoint: true,
                    shouldAbort: true,
                    $"EMERGENCY SHUTDOWN: GPU temperature {temp}°C exceeds shutdown threshold ({_settings.ShutdownTemperature}°C)"),

                ThermalState.Critical => new ThermalCheckResult(
                    ThermalState.Critical,
                    metrics,
                    CalculateThrottleDelay(temp),
                    shouldSaveCheckpoint: true,
                    shouldAbort: false,
                    $"CRITICAL: GPU temperature {temp}°C. Pausing until cooled below {_settings.CooldownTargetTemperature}°C"),

                ThermalState.Throttling => new ThermalCheckResult(
                    ThermalState.Throttling,
                    metrics,
                    CalculateThrottleDelay(temp),
                    shouldSaveCheckpoint: previousState != ThermalState.Throttling, // Save once when entering throttle
                    shouldAbort: false,
                    $"Thermal throttling: GPU at {temp}°C. Adding {CalculateThrottleDelay(temp)}ms delay"),

                ThermalState.Warning => new ThermalCheckResult(
                    ThermalState.Warning,
                    metrics,
                    0,
                    shouldSaveCheckpoint: false,
                    shouldAbort: false,
                    $"Warning: GPU temperature {temp}°C approaching throttle threshold ({_settings.ThrottleTemperature}°C)"),

                _ => ThermalCheckResult.CreateNormal(metrics)
            };
        }

        /// <summary>
        /// Waits for GPU to cool down below the cooldown target temperature.
        /// </summary>
        /// <param name="cancellationToken">Optional cancellation token.</param>
        /// <returns>True if cooled down successfully, false if cancelled or timeout.</returns>
        public async Task<bool> WaitForCooldownAsync(CancellationToken cancellationToken = default)
        {
            if (!_settings.ThermalProtectionEnabled || !_gpuMonitor.IsSupported)
            {
                return true;
            }

            const int pollIntervalMs = 5000; // Check every 5 seconds
            int maxWaitMs = 600000; // 10 minutes max wait
            int totalWaitMs = 0;

            _statusCallback?.Invoke($"Waiting for GPU to cool below {_settings.CooldownTargetTemperature}°C...");

            while (!cancellationToken.IsCancellationRequested && totalWaitMs < maxWaitMs)
            {
                var metrics = _gpuMonitor.QueryMetrics(forceRefresh: true);
                if (!metrics.HasValue)
                {
                    return true; // Can't query, assume it's fine
                }

                int temp = metrics.Value.TemperatureCelsius;
                if (temp <= _settings.CooldownTargetTemperature)
                {
                    _statusCallback?.Invoke($"GPU cooled to {temp}°C. Resuming...");
                    _currentState = ThermalState.Normal;
                    return true;
                }

                _statusCallback?.Invoke($"GPU temperature: {temp}°C (target: {_settings.CooldownTargetTemperature}°C). Waiting...");

                try
                {
                    await Task.Delay(pollIntervalMs, cancellationToken);
                    totalWaitMs += pollIntervalMs;
                }
                catch (OperationCanceledException)
                {
                    return false;
                }
            }

            return false;
        }

        /// <summary>
        /// Performs an epoch cooldown period.
        /// </summary>
        /// <param name="epoch">The epoch that just completed.</param>
        /// <param name="cancellationToken">Optional cancellation token.</param>
        public async Task EpochCooldownAsync(int epoch, CancellationToken cancellationToken = default)
        {
            if (_settings.EpochCooldownSeconds <= 0)
            {
                return;
            }

            var metrics = _gpuMonitor.QueryMetrics();
            int currentTemp = metrics?.TemperatureCelsius ?? 0;

            _statusCallback?.Invoke($"Epoch {epoch} complete. Cooling for {_settings.EpochCooldownSeconds}s (current temp: {currentTemp}°C)...");

            int remaining = _settings.EpochCooldownSeconds;
            while (remaining > 0 && !cancellationToken.IsCancellationRequested)
            {
                int sleepTime = Math.Min(10, remaining);
                try
                {
                    await Task.Delay(sleepTime * 1000, cancellationToken);
                    remaining -= sleepTime;

                    if (remaining > 0 && remaining % 10 == 0)
                    {
                        metrics = _gpuMonitor.QueryMetrics(forceRefresh: true);
                        currentTemp = metrics?.TemperatureCelsius ?? 0;
                        _statusCallback?.Invoke($"Cooldown: {remaining}s remaining (temp: {currentTemp}°C)");
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        /// <summary>
        /// Applies throttle delay based on current thermal state.
        /// </summary>
        public async Task ApplyThrottleDelayAsync(CancellationToken cancellationToken = default)
        {
            if (_currentState == ThermalState.Normal || _currentState == ThermalState.Warning)
            {
                return;
            }

            var metrics = _gpuMonitor.QueryMetrics();
            if (!metrics.HasValue)
            {
                return;
            }

            int delay = CalculateThrottleDelay(metrics.Value.TemperatureCelsius);
            if (delay > 0)
            {
                try
                {
                    await Task.Delay(delay, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    // Ignore cancellation during delay
                }
            }
        }

        /// <summary>
        /// Calculates the throttle delay based on temperature.
        /// Delay increases as temperature rises above throttle threshold.
        /// </summary>
        /// <param name="temperature">Current temperature in Celsius.</param>
        /// <returns>Recommended delay in milliseconds.</returns>
        public int CalculateThrottleDelay(int temperature)
        {
            if (temperature < _settings.ThrottleTemperature)
            {
                return 0;
            }

            // Scale delay with temperature: delay = base_delay * (current_temp - throttle_temp) / 5
            int tempOverThreshold = temperature - _settings.ThrottleTemperature;
            int scaleFactor = Math.Max(1, tempOverThreshold / 5);
            return _settings.ThrottleDelayMs * scaleFactor;
        }

        /// <summary>
        /// Validates configuration and returns warnings/errors.
        /// </summary>
        /// <param name="configuration">The model configuration to validate.</param>
        /// <returns>List of validation messages.</returns>
        public string[] ValidateConfiguration(ModelConfiguration configuration)
        {
            var issues = new System.Collections.Generic.List<string>();

            if (!_gpuMonitor.IsSupported)
            {
                issues.Add("GPU monitoring not available - thermal protection disabled");
                return issues.ToArray();
            }

            // Check batch size against max
            if (configuration.BatchSize > _settings.MaxBatchSize && !_settings.AllowMemoryOverflow)
            {
                issues.Add($"Batch size ({configuration.BatchSize}) exceeds max ({_settings.MaxBatchSize}). " +
                          $"Use --allow-memory-overflow to bypass or reduce batch size.");
            }

            // Check context size
            if (configuration.ContextSize > 512)
            {
                issues.Add($"Warning: Context size ({configuration.ContextSize}) > 512 may cause high memory usage");
            }

            if (configuration.ContextSize > 1024 && !_settings.AllowLargeContext)
            {
                issues.Add($"Context size ({configuration.ContextSize}) exceeds 1024. " +
                          $"Use --allow-large-context to enable.");
            }

            // Estimate memory usage
            var memoryUsage = _gpuMonitor.GetMemoryUsage();
            if (memoryUsage.HasValue)
            {
                long estimatedMb = GpuMonitor.EstimateMemoryUsageMb(
                    configuration.BatchSize,
                    configuration.ContextSize,
                    configuration.EmbeddingDimension,
                    configuration.NumberOfLayers);

                float utilizationPercent = (estimatedMb / (float)memoryUsage.Value.TotalMb) * 100;

                if (utilizationPercent > 95 && !_settings.AllowMemoryOverflow)
                {
                    issues.Add($"Estimated VRAM usage ({estimatedMb}MB / {memoryUsage.Value.TotalMb}MB = {utilizationPercent:F0}%) " +
                              $"exceeds 95%. Reduce batch size or use --allow-memory-overflow.");
                }
                else if (utilizationPercent > 80)
                {
                    issues.Add($"Warning: Estimated VRAM usage is {utilizationPercent:F0}%. Consider reducing batch size.");
                }
            }

            // Check current temperature
            var metrics = _gpuMonitor.QueryMetrics();
            if (metrics.HasValue && metrics.Value.TemperatureCelsius > 50)
            {
                issues.Add($"Warning: GPU is already warm ({metrics.Value.TemperatureCelsius}°C). " +
                          $"Consider allowing it to cool before starting.");
            }

            return issues.ToArray();
        }

        private void LogStateTransition(
            ThermalState previousState,
            ThermalState newState,
            GpuMetrics metrics,
            int epoch,
            int batch)
        {
            string message = $"State change: {previousState} -> {newState}";

            switch (newState)
            {
                case ThermalState.Warning:
                    _logger?.LogWarning(metrics, message, epoch, batch);
                    break;
                case ThermalState.Throttling:
                    _logger?.LogThrottleStart(metrics, message, epoch, batch);
                    break;
                case ThermalState.Critical:
                    _logger?.LogCritical(metrics, message, epoch, batch);
                    break;
                case ThermalState.Shutdown:
                    _logger?.LogShutdown(metrics, message, epoch, batch);
                    break;
                case ThermalState.Normal:
                    if (previousState == ThermalState.Throttling)
                    {
                        _logger?.LogThrottleEnd(metrics, message, epoch, batch);
                    }
                    else
                    {
                        _logger?.LogInfo(metrics, message, epoch, batch);
                    }
                    break;
            }
        }

        /// <summary>
        /// Disposes the controller.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
        }
    }
}
