namespace Prima.Core
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.Runtime.InteropServices;
    using System.Threading;

    /// <summary>
    /// GPU metrics from nvidia-smi query.
    /// </summary>
    public readonly struct GpuMetrics
    {
        /// <summary>
        /// Gets the GPU temperature in Celsius.
        /// </summary>
        public int TemperatureCelsius { get; }

        /// <summary>
        /// Gets the power draw in watts.
        /// </summary>
        public float PowerDrawWatts { get; }

        /// <summary>
        /// Gets the GPU utilization percentage (0-100).
        /// </summary>
        public int UtilizationPercent { get; }

        /// <summary>
        /// Gets the used VRAM in megabytes.
        /// </summary>
        public int MemoryUsedMb { get; }

        /// <summary>
        /// Gets the total VRAM in megabytes.
        /// </summary>
        public int MemoryTotalMb { get; }

        /// <summary>
        /// Gets the timestamp when these metrics were captured.
        /// </summary>
        public DateTime Timestamp { get; }

        /// <summary>
        /// Gets the VRAM utilization percentage (0-100).
        /// </summary>
        public float MemoryUtilizationPercent =>
            MemoryTotalMb > 0 ? (MemoryUsedMb / (float)MemoryTotalMb) * 100f : 0f;

        /// <summary>
        /// Initializes a new instance of the GpuMetrics struct.
        /// </summary>
        public GpuMetrics(
            int temperatureCelsius,
            float powerDrawWatts,
            int utilizationPercent,
            int memoryUsedMb,
            int memoryTotalMb)
        {
            TemperatureCelsius = temperatureCelsius;
            PowerDrawWatts = powerDrawWatts;
            UtilizationPercent = utilizationPercent;
            MemoryUsedMb = memoryUsedMb;
            MemoryTotalMb = memoryTotalMb;
            Timestamp = DateTime.UtcNow;
        }

        /// <summary>
        /// Returns a string representation of the GPU metrics.
        /// </summary>
        public override string ToString()
        {
            return $"Temp: {TemperatureCelsius}°C | Power: {PowerDrawWatts:F1}W | " +
                   $"Util: {UtilizationPercent}% | VRAM: {MemoryUsedMb}/{MemoryTotalMb} MB ({MemoryUtilizationPercent:F1}%)";
        }
    }

    /// <summary>
    /// Monitors GPU temperature, power, and memory using nvidia-smi.
    /// Thread-safe with configurable polling interval and caching.
    /// </summary>
    public sealed class GpuMonitor : IDisposable
    {
        private static readonly TimeSpan DefaultQueryTimeout = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan DefaultPollingInterval = TimeSpan.FromSeconds(1);

        private readonly int _gpuIndex;
        private readonly TimeSpan _queryTimeout;
        private readonly object _lock = new();
        private readonly bool _isSupported;

        private Timer? _pollingTimer;
        private GpuMetrics? _cachedMetrics;
        private DateTime _lastQueryTime = DateTime.MinValue;
        private TimeSpan _pollingInterval;
        private bool _disposed;
        private string? _deviceName;

        /// <summary>
        /// Gets whether GPU monitoring is supported on this system.
        /// </summary>
        public bool IsSupported => _isSupported;

        /// <summary>
        /// Gets the GPU index being monitored.
        /// </summary>
        public int GpuIndex => _gpuIndex;

        /// <summary>
        /// Gets the GPU device name (e.g., "NVIDIA GeForce RTX 4090").
        /// </summary>
        public string DeviceName
        {
            get
            {
                if (_deviceName == null && _isSupported)
                {
                    _deviceName = QueryDeviceName();
                }
                return _deviceName ?? "Unknown GPU";
            }
        }

        /// <summary>
        /// Gets or sets the polling interval for automatic metric updates.
        /// </summary>
        public TimeSpan PollingInterval
        {
            get => _pollingInterval;
            set
            {
                _pollingInterval = value;
                if (_pollingTimer != null)
                {
                    _pollingTimer.Change(_pollingInterval, _pollingInterval);
                }
            }
        }

        /// <summary>
        /// Gets the most recent GPU metrics from cache or query.
        /// </summary>
        public GpuMetrics? CurrentMetrics
        {
            get
            {
                lock (_lock)
                {
                    return _cachedMetrics;
                }
            }
        }

        /// <summary>
        /// Event raised when new metrics are available from polling.
        /// </summary>
        public event EventHandler<GpuMetrics>? MetricsUpdated;

        /// <summary>
        /// Initializes a new instance of the GpuMonitor class.
        /// </summary>
        /// <param name="gpuIndex">The GPU index to monitor (default: 0).</param>
        /// <param name="pollingInterval">Optional polling interval (default: 1 second).</param>
        /// <param name="queryTimeout">Optional timeout for nvidia-smi queries (default: 5 seconds).</param>
        public GpuMonitor(
            int gpuIndex = 0,
            TimeSpan? pollingInterval = null,
            TimeSpan? queryTimeout = null)
        {
            _gpuIndex = gpuIndex;
            _pollingInterval = pollingInterval ?? DefaultPollingInterval;
            _queryTimeout = queryTimeout ?? DefaultQueryTimeout;

            // Check if monitoring is supported (NVIDIA GPU on Windows/Linux)
            _isSupported = CheckNvidiaSmiAvailable();
        }

        /// <summary>
        /// Starts automatic polling for GPU metrics.
        /// </summary>
        public void StartPolling()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(GpuMonitor));
            }

            if (!_isSupported)
            {
                return;
            }

            lock (_lock)
            {
                if (_pollingTimer != null)
                {
                    return;
                }

                _pollingTimer = new Timer(
                    _ => PollMetrics(),
                    null,
                    TimeSpan.Zero,
                    _pollingInterval);
            }
        }

        /// <summary>
        /// Stops automatic polling for GPU metrics.
        /// </summary>
        public void StopPolling()
        {
            lock (_lock)
            {
                _pollingTimer?.Dispose();
                _pollingTimer = null;
            }
        }

        /// <summary>
        /// Queries current GPU metrics. Uses cache if within polling interval.
        /// </summary>
        /// <param name="forceRefresh">If true, bypasses cache and queries immediately.</param>
        /// <returns>GPU metrics or null if query failed.</returns>
        public GpuMetrics? QueryMetrics(bool forceRefresh = false)
        {
            if (!_isSupported)
            {
                return null;
            }

            lock (_lock)
            {
                if (!forceRefresh &&
                    _cachedMetrics.HasValue &&
                    DateTime.UtcNow - _lastQueryTime < _pollingInterval)
                {
                    return _cachedMetrics;
                }
            }

            return QueryMetricsInternal();
        }

        /// <summary>
        /// Gets the current GPU temperature in Celsius.
        /// </summary>
        /// <returns>Temperature in Celsius or null if unavailable.</returns>
        public int? GetTemperature()
        {
            return QueryMetrics()?.TemperatureCelsius;
        }

        /// <summary>
        /// Gets the current GPU power draw in watts.
        /// </summary>
        /// <returns>Power draw in watts or null if unavailable.</returns>
        public float? GetPowerDraw()
        {
            return QueryMetrics()?.PowerDrawWatts;
        }

        /// <summary>
        /// Gets the current GPU memory usage.
        /// </summary>
        /// <returns>Tuple of (used MB, total MB) or null if unavailable.</returns>
        public (int UsedMb, int TotalMb)? GetMemoryUsage()
        {
            var metrics = QueryMetrics();
            if (metrics.HasValue)
            {
                return (metrics.Value.MemoryUsedMb, metrics.Value.MemoryTotalMb);
            }
            return null;
        }

        /// <summary>
        /// Estimates memory requirements for a training configuration.
        /// </summary>
        /// <param name="batchSize">Batch size.</param>
        /// <param name="contextSize">Context window size.</param>
        /// <param name="embeddingDim">Embedding dimension.</param>
        /// <param name="numLayers">Number of transformer layers.</param>
        /// <returns>Estimated memory usage in megabytes.</returns>
        public static long EstimateMemoryUsageMb(
            int batchSize,
            int contextSize,
            int embeddingDim,
            int numLayers)
        {
            // Rough estimation: batch * context * embedding * layers * 4 bytes * 3 (for gradients and optimizer states)
            // This is a conservative estimate; actual usage may be lower or higher
            long bytesPerElement = 4; // float32
            long activationMemory = (long)batchSize * contextSize * embeddingDim * numLayers * bytesPerElement;
            long gradientMemory = activationMemory;
            long optimizerMemory = activationMemory * 2; // AdamW stores m and v

            // Add model parameters (weights)
            long parameterMemory = (long)embeddingDim * embeddingDim * numLayers * 4 * bytesPerElement;

            long totalBytes = activationMemory + gradientMemory + optimizerMemory + parameterMemory;
            return totalBytes / (1024 * 1024);
        }

        private bool CheckNvidiaSmiAvailable()
        {
            // macOS doesn't support CUDA
            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                return false;
            }

            try
            {
                using var process = new Process();
                process.StartInfo = new ProcessStartInfo
                {
                    FileName = "nvidia-smi",
                    Arguments = "--version",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                process.Start();
                return process.WaitForExit((int)_queryTimeout.TotalMilliseconds) && process.ExitCode == 0;
            }
            catch
            {
                return false;
            }
        }

        private string? QueryDeviceName()
        {
            try
            {
                using var process = new Process();
                process.StartInfo = new ProcessStartInfo
                {
                    FileName = "nvidia-smi",
                    Arguments = $"--query-gpu=name --format=csv,noheader -i {_gpuIndex}",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                process.Start();

                if (!process.WaitForExit((int)_queryTimeout.TotalMilliseconds))
                {
                    try { process.Kill(); } catch { }
                    return null;
                }

                var output = process.StandardOutput.ReadToEnd().Trim();
                return string.IsNullOrWhiteSpace(output) ? null : output;
            }
            catch
            {
                return null;
            }
        }

        private void PollMetrics()
        {
            if (_disposed)
            {
                return;
            }

            var metrics = QueryMetricsInternal();
            if (metrics.HasValue)
            {
                MetricsUpdated?.Invoke(this, metrics.Value);
            }
        }

        private GpuMetrics? QueryMetricsInternal()
        {
            try
            {
                using var process = new Process();
                process.StartInfo = new ProcessStartInfo
                {
                    FileName = "nvidia-smi",
                    Arguments = $"--query-gpu=temperature.gpu,power.draw,utilization.gpu,memory.used,memory.total " +
                               $"--format=csv,noheader,nounits -i {_gpuIndex}",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                process.Start();

                string output = string.Empty;
                var outputTask = System.Threading.Tasks.Task.Run(() => process.StandardOutput.ReadToEnd());

                if (!process.WaitForExit((int)_queryTimeout.TotalMilliseconds))
                {
                    try
                    {
                        process.Kill();
                    }
                    catch
                    {
                        // Process may have already exited
                    }
                    return null;
                }

                output = outputTask.Result;

                if (process.ExitCode != 0 || string.IsNullOrWhiteSpace(output))
                {
                    return null;
                }

                // Parse: "75, 180.50, 95, 4096, 8192"
                var parts = output.Split(',');
                if (parts.Length < 5)
                {
                    return null;
                }

                if (!int.TryParse(parts[0].Trim(), out int temperature))
                {
                    return null;
                }

                // Power draw might have "[Not Supported]" on some GPUs
                float powerDraw = 0f;
                string powerStr = parts[1].Trim();
                if (!powerStr.Contains("Not Supported", StringComparison.OrdinalIgnoreCase))
                {
                    float.TryParse(powerStr, NumberStyles.Float, CultureInfo.InvariantCulture, out powerDraw);
                }

                // Utilization might have % symbol or [Not Supported]
                int utilization = 0;
                string utilStr = parts[2].Trim().TrimEnd('%');
                if (!utilStr.Contains("Not Supported", StringComparison.OrdinalIgnoreCase))
                {
                    int.TryParse(utilStr, out utilization);
                }

                if (!int.TryParse(parts[3].Trim(), out int memoryUsed))
                {
                    return null;
                }

                if (!int.TryParse(parts[4].Trim(), out int memoryTotal))
                {
                    return null;
                }

                var metrics = new GpuMetrics(temperature, powerDraw, utilization, memoryUsed, memoryTotal);

                lock (_lock)
                {
                    _cachedMetrics = metrics;
                    _lastQueryTime = DateTime.UtcNow;
                }

                return metrics;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// Disposes the GpuMonitor and stops polling.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            StopPolling();
        }
    }
}
