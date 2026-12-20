namespace Prima.Core
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Exit codes for thermal-related training termination.
    /// </summary>
    public static class ThermalExitCodes
    {
        /// <summary>Exit code for thermal emergency shutdown.</summary>
        public const int ThermalShutdown = 75;
    }

    /// <summary>
    /// Manages GPU safety during training operations.
    /// Provides thermal monitoring, throttling, checkpointing, and cooldown.
    /// </summary>
    /// <remarks>
    /// Legacy, NVIDIA-only helper kept for API compatibility. Prima's training, fine-tuning and generation loops
    /// use <see cref="SafetyGovernor"/> (vendor-neutral telemetry + <see cref="SafetyPolicy"/>) instead.
    /// </remarks>
    public sealed class TrainingSafetyManager : IDisposable
    {
        private readonly ModelConfiguration _configuration;
        private readonly SafetySettings _safetySettings;
        private readonly GpuMonitor _gpuMonitor;
        private readonly ThermalThrottleController _throttleController;
        private readonly ThermalLogger? _thermalLogger;
        private readonly Action<string>? _statusCallback;
        private readonly string? _checkpointDirectory;

        private readonly Stopwatch _lastCheckpointTime = new();
        private readonly ThermalStatistics _epochStats = new();
        private bool _disposed;
        private int _currentEpoch;
        private int _currentBatch;

        /// <summary>
        /// Gets whether GPU monitoring is supported.
        /// </summary>
        public bool IsMonitoringSupported => _gpuMonitor.IsSupported;

        /// <summary>
        /// Gets the current thermal state.
        /// </summary>
        public ThermalState CurrentThermalState => _throttleController.CurrentState;

        /// <summary>
        /// Gets the thermal statistics.
        /// </summary>
        public ThermalStatistics Statistics => _thermalLogger?.Statistics ?? new ThermalStatistics();

        /// <summary>
        /// Gets the safety settings being used.
        /// </summary>
        public SafetySettings SafetySettings => _safetySettings;

        /// <summary>
        /// Event raised when a checkpoint should be saved.
        /// </summary>
        public event EventHandler<CheckpointEventArgs>? CheckpointRequested;

        /// <summary>
        /// Event raised when training should be aborted.
        /// </summary>
        public event EventHandler<string>? AbortRequested;

        /// <summary>
        /// Initializes a new instance of the TrainingSafetyManager.
        /// </summary>
        /// <param name="configuration">The model configuration.</param>
        /// <param name="statusCallback">Optional callback for status messages.</param>
        public TrainingSafetyManager(
            ModelConfiguration configuration,
            Action<string>? statusCallback = null)
        {
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _safetySettings = configuration.BuildSafetySettings();
            _statusCallback = statusCallback;
            _checkpointDirectory = configuration.CheckpointDirectory;

            _gpuMonitor = new GpuMonitor();

            // Create thermal logger if path is specified
            if (!string.IsNullOrEmpty(configuration.ThermalLogPath))
            {
                _thermalLogger = new ThermalLogger(configuration.ThermalLogPath, statusCallback);
            }

            _throttleController = new ThermalThrottleController(
                _gpuMonitor,
                _safetySettings,
                _thermalLogger,
                statusCallback);

            _lastCheckpointTime.Start();
        }

        /// <summary>
        /// Checks temperature and returns whether training should continue.
        /// Call this before each batch.
        /// </summary>
        /// <param name="epoch">Current epoch number.</param>
        /// <param name="batch">Current batch number.</param>
        /// <returns>True if training should continue, false if it should abort.</returns>
        public async Task<bool> CheckBeforeBatchAsync(int epoch, int batch, CancellationToken cancellationToken = default)
        {
            _currentEpoch = epoch;
            _currentBatch = batch;

            if (!_safetySettings.ThermalProtectionEnabled || !_gpuMonitor.IsSupported)
            {
                return true;
            }

            var result = _throttleController.CheckTemperature(epoch, batch);

            // Record metrics
            if (result.Metrics.HasValue)
            {
                _epochStats.RecordTemperature(result.Metrics.Value.TemperatureCelsius);
                _epochStats.RecordPower(result.Metrics.Value.PowerDrawWatts);
            }

            switch (result.State)
            {
                case ThermalState.Shutdown:
                    _statusCallback?.Invoke(result.Message);
                    RequestCheckpoint(true, "Emergency thermal shutdown");
                    AbortRequested?.Invoke(this, result.Message);
                    return false;

                case ThermalState.Critical:
                    _statusCallback?.Invoke(result.Message);
                    RequestCheckpoint(true, "Critical temperature");

                    // Wait for cooldown
                    bool cooledDown = await _throttleController.WaitForCooldownAsync(cancellationToken);
                    if (!cooledDown)
                    {
                        return false;
                    }
                    break;

                case ThermalState.Throttling:
                    // Apply throttle delay
                    if (result.RecommendedDelayMs > 0)
                    {
                        await Task.Delay(result.RecommendedDelayMs, cancellationToken);
                    }
                    break;

                case ThermalState.Warning:
                    // Just log, no action needed
                    break;

                case ThermalState.Normal:
                    // All good
                    break;
            }

            // Check for time-based checkpoint
            CheckTimeBasedCheckpoint();

            return true;
        }

        /// <summary>
        /// Called at the end of each batch for any post-batch processing.
        /// </summary>
        public void AfterBatch(int epoch, int batch)
        {
            // Run GC periodically if configured
            if (_safetySettings.GcBetweenEpochs && batch % 100 == 0)
            {
                // Hint to GC but don't force full collection mid-training
            }
        }

        /// <summary>
        /// Called at the end of each epoch for cooldown and GC.
        /// </summary>
        public async Task AfterEpochAsync(int epoch, CancellationToken cancellationToken = default)
        {
            // Log epoch stats
            _thermalLogger?.WriteEpochSummary(epoch, _epochStats);

            // Reset epoch stats
            _epochStats.Reset();

            // Run GC between epochs if configured
            if (_safetySettings.GcBetweenEpochs)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            // Epoch cooldown
            if (_safetySettings.EpochCooldownSeconds > 0)
            {
                await _throttleController.EpochCooldownAsync(epoch, cancellationToken);
            }
        }

        /// <summary>
        /// Called when training completes successfully.
        /// </summary>
        public void OnTrainingComplete()
        {
            _thermalLogger?.WriteFinalSummary();
        }

        /// <summary>
        /// Updates checkpoint metadata with thermal statistics.
        /// </summary>
        /// <param name="metadata">The checkpoint metadata to update.</param>
        public void UpdateCheckpointMetadata(TrainingCheckpointMetadata metadata)
        {
            var currentMetrics = _gpuMonitor.QueryMetrics();
            metadata.UpdateFromThermalStats(
                _thermalLogger?.Statistics,
                currentMetrics?.TemperatureCelsius,
                isThermalCheckpoint: false,
                thermalState: _throttleController.CurrentState.ToString());
        }

        /// <summary>
        /// Gets a default checkpoint filename for thermal checkpoints.
        /// </summary>
        public string GetThermalCheckpointPath(string modelName, int epoch, int batch, bool isEmergency)
        {
            string directory = _checkpointDirectory ?? ".";
            string suffix = isEmergency ? "_emergency" : "_thermal";
            string filename = $"{modelName}_checkpoint_epoch{epoch}_batch{batch}{suffix}.bin";
            return Path.Combine(directory, filename);
        }

        private void CheckTimeBasedCheckpoint()
        {
            if (_safetySettings.CheckpointIntervalMinutes <= 0)
            {
                return;
            }

            double minutes = _lastCheckpointTime.Elapsed.TotalMinutes;
            if (minutes >= _safetySettings.CheckpointIntervalMinutes)
            {
                RequestCheckpoint(false, "Time-based checkpoint");
                _lastCheckpointTime.Restart();
            }
        }

        private void RequestCheckpoint(bool isThermal, string reason)
        {
            CheckpointRequested?.Invoke(this, new CheckpointEventArgs(
                _currentEpoch,
                _currentBatch,
                isThermal,
                reason,
                _throttleController.CurrentState,
                _gpuMonitor.QueryMetrics()));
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
            _throttleController.Dispose();
            _thermalLogger?.Dispose();
            _gpuMonitor.Dispose();
        }
    }

    /// <summary>
    /// Event arguments for checkpoint requests.
    /// </summary>
    public class CheckpointEventArgs : EventArgs
    {
        /// <summary>Gets the current epoch.</summary>
        public int Epoch { get; }
        /// <summary>Gets the current batch.</summary>
        public int Batch { get; }
        /// <summary>Gets whether this is a thermal-triggered checkpoint.</summary>
        public bool IsThermalCheckpoint { get; }
        /// <summary>Gets the reason for the checkpoint.</summary>
        public string Reason { get; }
        /// <summary>Gets the thermal state at checkpoint time.</summary>
        public ThermalState ThermalState { get; }
        /// <summary>Gets the GPU metrics at checkpoint time.</summary>
        public GpuMetrics? Metrics { get; }

        /// <summary>
        /// Creates checkpoint event args.
        /// </summary>
        public CheckpointEventArgs(
            int epoch,
            int batch,
            bool isThermalCheckpoint,
            string reason,
            ThermalState thermalState,
            GpuMetrics? metrics)
        {
            Epoch = epoch;
            Batch = batch;
            IsThermalCheckpoint = isThermalCheckpoint;
            Reason = reason;
            ThermalState = thermalState;
            Metrics = metrics;
        }
    }
}
