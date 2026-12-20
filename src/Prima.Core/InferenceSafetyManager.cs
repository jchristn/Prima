namespace Prima.Core
{
    using System;
    using System.Diagnostics;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Manages GPU safety during inference/generation operations.
    /// Provides thermal monitoring, rate limiting, and timeout handling.
    /// </summary>
    /// <remarks>
    /// Legacy, NVIDIA-only helper kept for API compatibility. Prima's training, fine-tuning and generation loops
    /// use <see cref="SafetyGovernor"/> (vendor-neutral telemetry + <see cref="SafetyPolicy"/>) instead.
    /// </remarks>
    public sealed class InferenceSafetyManager : IDisposable
    {
        private readonly ModelConfiguration _configuration;
        private readonly GpuMonitor _gpuMonitor;
        private readonly Action<string>? _statusCallback;

        private readonly Stopwatch _generationStopwatch = new();
        private readonly Stopwatch _rateLimitStopwatch = new();
        private int _tokensGenerated;
        private int _tokensThisSecond;
        private bool _disposed;

        /// <summary>
        /// Gets whether GPU monitoring is supported.
        /// </summary>
        public bool IsMonitoringSupported => _gpuMonitor.IsSupported;

        /// <summary>
        /// Gets the number of tokens generated in the current session.
        /// </summary>
        public int TokensGenerated => _tokensGenerated;

        /// <summary>
        /// Initializes a new instance of the InferenceSafetyManager.
        /// </summary>
        /// <param name="configuration">The model configuration.</param>
        /// <param name="statusCallback">Optional callback for status messages.</param>
        public InferenceSafetyManager(
            ModelConfiguration configuration,
            Action<string>? statusCallback = null)
        {
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _statusCallback = statusCallback;
            _gpuMonitor = new GpuMonitor();
        }

        /// <summary>
        /// Starts a new generation session.
        /// </summary>
        public void StartGeneration()
        {
            _generationStopwatch.Restart();
            _rateLimitStopwatch.Restart();
            _tokensGenerated = 0;
            _tokensThisSecond = 0;
        }

        /// <summary>
        /// Checks safety conditions before generating the next token.
        /// </summary>
        /// <param name="cancellationToken">Cancellation token.</param>
        /// <returns>True if generation should continue, false to stop.</returns>
        public async Task<bool> CheckBeforeTokenAsync(CancellationToken cancellationToken = default)
        {
            // Check generation timeout
            if (_configuration.GenerationTimeoutSeconds > 0 &&
                _generationStopwatch.Elapsed.TotalSeconds >= _configuration.GenerationTimeoutSeconds)
            {
                _statusCallback?.Invoke($"Generation timeout after {_configuration.GenerationTimeoutSeconds}s");
                return false;
            }

            // Check thermal conditions periodically
            if (!_configuration.DisableThermalProtection &&
                _configuration.InferenceThermalCheckInterval > 0 &&
                _tokensGenerated > 0 &&
                _tokensGenerated % _configuration.InferenceThermalCheckInterval == 0)
            {
                if (!await CheckThermalConditionsAsync(cancellationToken))
                {
                    return false;
                }
            }

            // Apply rate limiting
            await ApplyRateLimitingAsync(cancellationToken);

            return !cancellationToken.IsCancellationRequested;
        }

        /// <summary>
        /// Called after each token is generated.
        /// </summary>
        public void AfterToken()
        {
            _tokensGenerated++;
            _tokensThisSecond++;
        }

        /// <summary>
        /// Ends the generation session.
        /// </summary>
        public void EndGeneration()
        {
            _generationStopwatch.Stop();
        }

        /// <summary>
        /// Gets generation statistics.
        /// </summary>
        public (int tokensGenerated, double elapsedSeconds, double tokensPerSecond) GetStatistics()
        {
            double elapsed = _generationStopwatch.Elapsed.TotalSeconds;
            double tokensPerSecond = elapsed > 0 ? _tokensGenerated / elapsed : 0;
            return (_tokensGenerated, elapsed, tokensPerSecond);
        }

        private async Task<bool> CheckThermalConditionsAsync(CancellationToken cancellationToken)
        {
            if (!_gpuMonitor.IsSupported)
            {
                return true;
            }

            var metrics = _gpuMonitor.QueryMetrics(forceRefresh: true);
            if (!metrics.HasValue)
            {
                return true;
            }

            var settings = _configuration.BuildSafetySettings();

            // Check for critical temperature
            if (metrics.Value.TemperatureCelsius >= settings.CriticalTemperature)
            {
                _statusCallback?.Invoke($"GPU temperature critical ({metrics.Value.TemperatureCelsius}°C). Pausing generation...");

                // Wait for cooldown
                while (!cancellationToken.IsCancellationRequested)
                {
                    await Task.Delay(5000, cancellationToken);

                    metrics = _gpuMonitor.QueryMetrics(forceRefresh: true);
                    if (!metrics.HasValue || metrics.Value.TemperatureCelsius <= settings.CooldownTargetTemperature)
                    {
                        _statusCallback?.Invoke($"GPU cooled to {metrics?.TemperatureCelsius ?? 0}°C. Resuming...");
                        return true;
                    }

                    _statusCallback?.Invoke($"GPU temperature: {metrics.Value.TemperatureCelsius}°C (target: {settings.CooldownTargetTemperature}°C)");
                }

                return false;
            }

            // Check for shutdown temperature
            if (metrics.Value.TemperatureCelsius >= settings.ShutdownTemperature)
            {
                _statusCallback?.Invoke($"GPU temperature emergency ({metrics.Value.TemperatureCelsius}°C). Stopping generation.");
                return false;
            }

            // Check for throttle temperature - add small delay
            if (metrics.Value.TemperatureCelsius >= settings.ThrottleTemperature)
            {
                int delay = settings.ThrottleDelayMs;
                await Task.Delay(delay, cancellationToken);
            }

            return true;
        }

        private async Task ApplyRateLimitingAsync(CancellationToken cancellationToken)
        {
            if (_configuration.MaxTokensPerSecond <= 0)
            {
                return;
            }

            // Reset counter each second
            if (_rateLimitStopwatch.Elapsed.TotalSeconds >= 1.0)
            {
                _rateLimitStopwatch.Restart();
                _tokensThisSecond = 0;
            }

            // If we've exceeded the rate, wait until the next second
            if (_tokensThisSecond >= _configuration.MaxTokensPerSecond)
            {
                int waitMs = (int)(1000 - _rateLimitStopwatch.ElapsedMilliseconds);
                if (waitMs > 0)
                {
                    await Task.Delay(waitMs, cancellationToken);
                }
                _rateLimitStopwatch.Restart();
                _tokensThisSecond = 0;
            }
        }

        /// <summary>
        /// Disposes the safety manager.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _gpuMonitor.Dispose();
        }
    }
}
