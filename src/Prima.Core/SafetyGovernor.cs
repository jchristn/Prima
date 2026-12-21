namespace Prima.Core
{
    using System;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Threading;

    /// <summary>
    /// Time source and sleeper used by <see cref="SafetyGovernor"/>; replaceable so tests run instantly.
    /// </summary>
    public interface ISafetyClock
    {
        /// <summary>Gets a monotonic elapsed time.</summary>
        TimeSpan Elapsed { get; }

        /// <summary>Waits for the given time. Returns false if cancelled.</summary>
        bool Delay(TimeSpan duration, CancellationToken cancellationToken);
    }

    /// <summary>
    /// Real clock: a stopwatch plus cancellable waits.
    /// </summary>
    public sealed class SystemSafetyClock : ISafetyClock
    {
        private readonly Stopwatch _stopwatch = Stopwatch.StartNew();

        /// <inheritdoc />
        public TimeSpan Elapsed => _stopwatch.Elapsed;

        /// <inheritdoc />
        public bool Delay(TimeSpan duration, CancellationToken cancellationToken)
        {
            if (duration <= TimeSpan.Zero)
            {
                return !cancellationToken.IsCancellationRequested;
            }

            return !cancellationToken.WaitHandle.WaitOne(duration);
        }
    }

    /// <summary>
    /// Kinds of events raised by <see cref="SafetyGovernor"/>.
    /// </summary>
    public enum SafetyEventKind
    {
        /// <summary>Informational message.</summary>
        Info,

        /// <summary>The device crossed the warning threshold, or a safety setting could not be applied.</summary>
        Warning,

        /// <summary>Throttling started (a delay is added before each step).</summary>
        ThrottleStarted,

        /// <summary>Throttling ended.</summary>
        ThrottleEnded,

        /// <summary>The job paused at critical temperature.</summary>
        Paused,

        /// <summary>Still paused (periodic update while waiting).</summary>
        StillPaused,

        /// <summary>The job resumed after cooling.</summary>
        Resumed,

        /// <summary>The job is being stopped for safety (a checkpoint is saved first where possible).</summary>
        Stopping,

        /// <summary>A checkpoint was saved.</summary>
        CheckpointSaved,

        /// <summary>A checkpoint could not be saved.</summary>
        CheckpointFailed,

        /// <summary>An epoch cooldown started.</summary>
        CooldownStarted,

        /// <summary>An epoch cooldown finished.</summary>
        CooldownEnded,

        /// <summary>A power limit was applied or restored.</summary>
        PowerLimit,

        /// <summary>Generation is being rate limited.</summary>
        RateLimited,

        /// <summary>Generation hit its timeout.</summary>
        GenerationTimeout
    }

    /// <summary>
    /// A safety event, suitable for display ("Throttling: GPU 86°C").
    /// </summary>
    public sealed class SafetyEventArgs : EventArgs
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SafetyEventArgs"/> class.
        /// </summary>
        public SafetyEventArgs(SafetyEventKind kind, string message, HardwareTelemetrySnapshot? snapshot, int epoch, long step, string? path = null)
        {
            Kind = kind;
            Message = message;
            Snapshot = snapshot;
            Epoch = epoch;
            Step = step;
            Path = path;
            TimestampUtc = DateTime.UtcNow;
        }

        /// <summary>Gets the event kind.</summary>
        public SafetyEventKind Kind { get; }

        /// <summary>Gets the display message.</summary>
        public string Message { get; }

        /// <summary>Gets the reading that triggered the event, if any.</summary>
        public HardwareTelemetrySnapshot? Snapshot { get; }

        /// <summary>Gets the epoch (1-based; 0 outside training).</summary>
        public int Epoch { get; }

        /// <summary>Gets the global step (batch for training, token for generation).</summary>
        public long Step { get; }

        /// <summary>Gets a related file or directory (e.g. the checkpoint path).</summary>
        public string? Path { get; }

        /// <summary>Gets when the event happened (UTC).</summary>
        public DateTime TimestampUtc { get; }

        /// <summary>Gets whether the event deserves attention (warning, throttle, pause, stop, failure).</summary>
        public bool IsAlert => Kind == SafetyEventKind.Warning || Kind == SafetyEventKind.ThrottleStarted || Kind == SafetyEventKind.Paused
            || Kind == SafetyEventKind.StillPaused || Kind == SafetyEventKind.Stopping || Kind == SafetyEventKind.CheckpointFailed
            || Kind == SafetyEventKind.GenerationTimeout;

        /// <inheritdoc />
        public override string ToString() => Message;
    }

    /// <summary>
    /// Where a training job is when it asks the governor for permission to run the next step.
    /// </summary>
    public readonly struct SafetyStepContext
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="SafetyStepContext"/> struct.
        /// </summary>
        public SafetyStepContext(int epoch, int totalEpochs, long step)
        {
            Epoch = epoch;
            TotalEpochs = totalEpochs;
            Step = step;
        }

        /// <summary>Gets the epoch (1-based).</summary>
        public int Epoch { get; }

        /// <summary>Gets the total number of epochs.</summary>
        public int TotalEpochs { get; }

        /// <summary>Gets the global step (batches completed so far in the run).</summary>
        public long Step { get; }
    }

    /// <summary>
    /// The governor's answer to a step check.
    /// </summary>
    public sealed class SafetyCheckResult
    {
        internal static readonly SafetyCheckResult Proceed = new SafetyCheckResult();

        /// <summary>Gets whether the job must stop (after saving a checkpoint, for training).</summary>
        public bool Stop { get; internal set; }

        /// <summary>Gets why the job must stop.</summary>
        public string? StopReason { get; internal set; }

        /// <summary>Gets whether a checkpoint is due before this step.</summary>
        public bool CheckpointDue { get; internal set; }

        /// <summary>
        /// Gets whether the governor is about to pause and wants the checkpoint first
        /// (<see cref="SafetySettings.CheckpointOnPause"/>). Save it, then call
        /// <see cref="SafetyGovernor.CheckStep"/> again before running the step; that call does the waiting.
        /// </summary>
        public bool PausePending { get; internal set; }

        /// <summary>Gets the thermal state after the check.</summary>
        public ThermalState State { get; internal set; }
    }

    /// <summary>
    /// Counters collected by a governor.
    /// </summary>
    public sealed class SafetyStatistics
    {
        /// <summary>Gets the number of readings taken.</summary>
        public int Samples { get; internal set; }

        /// <summary>Gets how many times throttling started.</summary>
        public int ThrottleEvents { get; internal set; }

        /// <summary>Gets the total time spent in throttle delays.</summary>
        public TimeSpan ThrottleTime { get; internal set; }

        /// <summary>Gets how many times the job paused.</summary>
        public int Pauses { get; internal set; }

        /// <summary>Gets the total time spent paused.</summary>
        public TimeSpan PauseTime { get; internal set; }

        /// <summary>Gets the total time spent in epoch cooldowns.</summary>
        public TimeSpan CooldownTime { get; internal set; }

        /// <summary>Gets the total time spent waiting for the tokens-per-second cap.</summary>
        public TimeSpan RateLimitTime { get; internal set; }

        /// <summary>Gets the number of checkpoints saved.</summary>
        public int Checkpoints { get; internal set; }

        /// <summary>Gets the peak temperature seen, if any.</summary>
        public double? PeakTemperatureCelsius { get; internal set; }
    }

    /// <summary>
    /// Options for <see cref="SafetyGovernor"/>.
    /// </summary>
    public sealed class SafetyGovernorOptions
    {
        /// <summary>Gets or sets the minimum time between readings during training (default 2 s).</summary>
        public TimeSpan SampleInterval { get; set; } = TimeSpan.FromSeconds(2);

        /// <summary>Gets or sets how often readings are taken while paused or cooling down (default 5 s).</summary>
        public TimeSpan PausePollInterval { get; set; } = TimeSpan.FromSeconds(5);

        /// <summary>Gets or sets how often a "still paused" event is raised (default 30 s).</summary>
        public TimeSpan PauseReportInterval { get; set; } = TimeSpan.FromSeconds(30);

        /// <summary>Gets or sets a file that receives a thermal event log (appended).</summary>
        public string? ThermalLogPath { get; set; }

        /// <summary>Gets or sets the directory for automatic checkpoints (null disables periodic checkpoints).</summary>
        public string? CheckpointDirectory { get; set; }

        /// <summary>Gets or sets how many periodic checkpoints to keep (older ones are deleted; default 3).</summary>
        public int CheckpointsToKeep { get; set; } = 3;

        /// <summary>Gets or sets the clock (tests use a fake one).</summary>
        public ISafetyClock? Clock { get; set; }

        /// <summary>Gets or sets whether to apply <see cref="SafetySettings.PowerLimitWatts"/> / eco mode power caps (default true).</summary>
        public bool ApplyPowerLimit { get; set; } = true;
    }

    /// <summary>
    /// The single integration point for hardware safety. Training, fine-tuning and inference call it once per
    /// step (batch or token); it samples telemetry at the configured interval (so checks are cheap), asks
    /// <see cref="SafetyPolicy"/> what to do, and then throttles, pauses until cooled, or tells the caller to
    /// checkpoint and stop. It also handles periodic checkpoints, epoch cooldowns, the thermal log, power limits,
    /// the inference tokens-per-second cap and the generation timeout. Every action raises <see cref="SafetyEvent"/>.
    /// </summary>
    public sealed class SafetyGovernor : IDisposable
    {
        private readonly SafetySettings _settings;
        private readonly IHardwareTelemetryProvider _provider;
        private readonly bool _ownsProvider;
        private readonly SafetyGovernorOptions _options;
        private readonly ISafetyClock _clock;
        private readonly SafetyPolicy _policy;
        private readonly object _logLock = new object();
        private StreamWriter? _log;

        private TimeSpan? _lastSample;
        private TimeSpan _lastCheckpoint;
        private TimeSpan _lastLoggedSample = TimeSpan.MinValue;
        private SafetyPolicyDecision? _decision;
        private ThermalState _reportedState = ThermalState.Normal;
        private bool _started;
        private PowerLimitResult? _appliedPowerLimit;
        private bool _disposed;
        private bool _missingCheckpointDirectoryReported;
        private bool _pauseCheckpointRequested;

        // Generation state.
        private TimeSpan _generationStart;
        private int _tokensGenerated;
        private bool _rateLimitReported;

        /// <summary>
        /// Initializes a new instance of the <see cref="SafetyGovernor"/> class.
        /// </summary>
        /// <param name="settings">Safety settings (thresholds, delays, limits).</param>
        /// <param name="provider">Telemetry source; use <see cref="NullTelemetryProvider"/> when none is available.</param>
        /// <param name="options">Optional behavior options.</param>
        /// <param name="ownsProvider">Whether disposing the governor disposes the provider.</param>
        public SafetyGovernor(SafetySettings settings, IHardwareTelemetryProvider? provider = null, SafetyGovernorOptions? options = null, bool ownsProvider = false)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _provider = provider ?? NullTelemetryProvider.Instance;
            _ownsProvider = ownsProvider;
            _options = options ?? new SafetyGovernorOptions();
            _clock = _options.Clock ?? new SystemSafetyClock();
            _policy = new SafetyPolicy(_settings);
            _lastCheckpoint = _clock.Elapsed;

            if (!string.IsNullOrWhiteSpace(_options.ThermalLogPath))
            {
                string? directory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_options.ThermalLogPath));
                if (!string.IsNullOrEmpty(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                _log = new StreamWriter(_options.ThermalLogPath, append: true, new UTF8Encoding(false)) { AutoFlush = true };
                WriteLog("START", $"telemetry={_provider.Name} mode={_settings.Mode.ToString().ToLowerInvariant()} " +
                    $"limits warn/throttle/pause/stop={_settings.WarningTemperature}/{_settings.ThrottleTemperature}/{_settings.CriticalTemperature}/{_settings.ShutdownTemperature}°C " +
                    $"(CPU +{_settings.CpuTemperatureOffset}°C) cooldown-target={_settings.CooldownTargetTemperature}°C", null, 0, 0);
            }
        }

        /// <summary>Raised for every safety action (throttle, pause, resume, checkpoint, stop, warnings...).</summary>
        public event EventHandler<SafetyEventArgs>? SafetyEvent;

        /// <summary>Gets the settings in use.</summary>
        public SafetySettings Settings => _settings;

        /// <summary>Gets the telemetry provider.</summary>
        public IHardwareTelemetryProvider Provider => _provider;

        /// <summary>Gets the policy.</summary>
        public SafetyPolicy Policy => _policy;

        /// <summary>Gets the options.</summary>
        public SafetyGovernorOptions Options => _options;

        /// <summary>Gets the checkpoint directory, if periodic/safety checkpoints are enabled.</summary>
        public string? CheckpointDirectory => _options.CheckpointDirectory;

        /// <summary>Gets the most recent reading.</summary>
        public HardwareTelemetrySnapshot? LastSnapshot { get; private set; }

        /// <summary>Gets the current thermal state.</summary>
        public ThermalState State => _decision?.State ?? ThermalState.Normal;

        /// <summary>Gets statistics collected so far.</summary>
        public SafetyStatistics Statistics { get; } = new SafetyStatistics();

        /// <summary>Gets the reason the last job was stopped, if it was.</summary>
        public string? StopReason { get; private set; }

        /// <summary>Gets whether the last job was stopped for thermal reasons (shutdown temperature or pause timeout).</summary>
        public bool ThermalStop { get; private set; }

        /// <summary>
        /// Creates a governor for a model configuration: settings from <see cref="ModelConfiguration.BuildSafetySettings"/>,
        /// the best telemetry provider for the current device (CPU or GPU), and the configured thermal log and
        /// checkpoint directory.
        /// </summary>
        /// <param name="configuration">The model configuration.</param>
        /// <param name="options">Optional options; unset paths are taken from the configuration.</param>
        /// <param name="useConfiguredPaths">When false, the configuration's thermal log and checkpoint directory are ignored.</param>
        public static SafetyGovernor CreateForConfiguration(ModelConfiguration configuration, SafetyGovernorOptions? options = null, bool useConfiguredPaths = true)
        {
            if (configuration == null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            SafetySettings settings = configuration.BuildSafetySettings();
            options ??= new SafetyGovernorOptions();
            if (useConfiguredPaths)
            {
                options.ThermalLogPath ??= configuration.ThermalLogPath;
                options.CheckpointDirectory ??= configuration.CheckpointDirectory;
            }

            if (!settings.ThermalProtectionEnabled)
            {
                return new SafetyGovernor(settings, NullTelemetryProvider.Instance, options);
            }

            bool gpuRun = DeviceManager.CurrentDevice.type == TorchSharp.DeviceType.CUDA;
            IHardwareTelemetryProvider? shared = HardwareTelemetry.GetShared(gpuRun);
            return shared != null
                ? new SafetyGovernor(settings, shared, options, ownsProvider: false)
                : new SafetyGovernor(settings, HardwareTelemetry.CreateDefault(gpuRun), options, ownsProvider: true);
        }

        // ----- Training ---------------------------------------------------------------------

        /// <summary>
        /// Call before each training step. Samples telemetry when the sample interval has elapsed, applies
        /// throttle delays, blocks while paused (until cooled, cancelled, or <see cref="SafetySettings.MaxPauseMinutes"/>),
        /// and reports whether a periodic checkpoint is due or the job must checkpoint and stop.
        /// </summary>
        public SafetyCheckResult CheckStep(SafetyStepContext context, CancellationToken cancellationToken = default)
        {
            EnsureStarted(context.Epoch, context.Step);

            if (_settings.ThermalProtectionEnabled && _provider.IsAvailable && IsSampleDue())
            {
                Sample(context.Epoch, context.Step);
            }

            if (_decision?.Action == SafetyAction.Pause)
            {
                if (_settings.CheckpointOnPause && !_pauseCheckpointRequested && !string.IsNullOrWhiteSpace(_options.CheckpointDirectory))
                {
                    _pauseCheckpointRequested = true;
                    ReportTransition(_decision, context.Epoch, context.Step, "batch");
                    return new SafetyCheckResult { CheckpointDue = true, PausePending = true, State = State };
                }
            }
            else
            {
                _pauseCheckpointRequested = false;
            }

            SafetyCheckResult result = ApplyThermalDecision(context.Epoch, context.Step, cancellationToken, "batch");
            if (result.Stop)
            {
                return result;
            }

            if (_settings.CheckpointIntervalMinutes > 0 && _clock.Elapsed - _lastCheckpoint >= TimeSpan.FromMinutes(_settings.CheckpointIntervalMinutes))
            {
                _lastCheckpoint = _clock.Elapsed;
                if (string.IsNullOrWhiteSpace(_options.CheckpointDirectory))
                {
                    if (!_missingCheckpointDirectoryReported)
                    {
                        _missingCheckpointDirectoryReported = true;
                        Raise(SafetyEventKind.Info, $"Periodic checkpoint skipped: no checkpoint directory configured", LastSnapshot, context.Epoch, context.Step);
                    }
                }
                else
                {
                    return new SafetyCheckResult { CheckpointDue = true, State = State };
                }
            }

            return result;
        }

        /// <summary>
        /// Call after each epoch: runs garbage collection (if enabled) and, between epochs, the epoch cooldown.
        /// The cooldown lasts up to <see cref="SafetySettings.EpochCooldownSeconds"/> and ends early once a reading
        /// shows the device at or below the cooldown target (or nominal thermal pressure). Without telemetry the
        /// full time is waited. Returns false if cancelled.
        /// </summary>
        public bool CompleteEpoch(int epoch, int totalEpochs, CancellationToken cancellationToken = default)
        {
            if (_settings.GcBetweenEpochs)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            WriteLog("EPOCH", $"epoch {epoch}/{totalEpochs} complete; throttle events {Statistics.ThrottleEvents}, pauses {Statistics.Pauses}" +
                (Statistics.PeakTemperatureCelsius.HasValue ? $", peak {Statistics.PeakTemperatureCelsius.Value:0}°C" : string.Empty), LastSnapshot, epoch, 0);

            if (epoch >= totalEpochs || _settings.EpochCooldownSeconds <= 0 || !_settings.ThermalProtectionEnabled)
            {
                return !cancellationToken.IsCancellationRequested;
            }

            TimeSpan budget = TimeSpan.FromSeconds(_settings.EpochCooldownSeconds);
            HardwareTelemetrySnapshot? snapshot = _provider.IsAvailable ? Sample(epoch, 0) : null;
            if (_policy.IsCool(snapshot))
            {
                return !cancellationToken.IsCancellationRequested;
            }

            TimeSpan start = _clock.Elapsed;
            string reading = snapshot != null ? snapshot.Describe() : "no thermal reading";
            Raise(SafetyEventKind.CooldownStarted, $"Cooling down for up to {Seconds(budget)} before epoch {epoch + 1} ({reading})", snapshot, epoch, 0);

            bool completed = true;
            while (true)
            {
                TimeSpan remaining = budget - (_clock.Elapsed - start);
                if (remaining <= TimeSpan.Zero)
                {
                    break;
                }

                TimeSpan wait = snapshot != null && _provider.IsAvailable && remaining > _options.PausePollInterval ? _options.PausePollInterval : remaining;
                if (!_clock.Delay(wait, cancellationToken))
                {
                    completed = false;
                    break;
                }

                if (_provider.IsAvailable)
                {
                    snapshot = Sample(epoch, 0);
                    if (_policy.IsCool(snapshot))
                    {
                        break;
                    }
                }
            }

            TimeSpan spent = _clock.Elapsed - start;
            Statistics.CooldownTime += spent;
            Raise(SafetyEventKind.CooldownEnded, $"Cooldown finished after {Seconds(spent)}" + (snapshot != null ? $" ({snapshot.Describe()})" : string.Empty), snapshot, epoch, 0);
            return completed && !cancellationToken.IsCancellationRequested;
        }

        /// <summary>Records that a checkpoint was saved (raises <see cref="SafetyEventKind.CheckpointSaved"/>).</summary>
        public void ReportCheckpoint(string path, string reason, int epoch, long step)
        {
            Statistics.Checkpoints++;
            Raise(SafetyEventKind.CheckpointSaved, $"Checkpoint saved ({reason}): {path}", LastSnapshot, epoch, step, path);
        }

        /// <summary>Records that a checkpoint could not be saved.</summary>
        public void ReportCheckpointFailed(string reason, int epoch, long step)
        {
            Raise(SafetyEventKind.CheckpointFailed, $"Checkpoint failed: {reason}", LastSnapshot, epoch, step);
        }

        // ----- Generation -------------------------------------------------------------------

        /// <summary>Call when a generation starts: resets the timeout and rate limit.</summary>
        public void BeginGeneration()
        {
            EnsureStarted(0, 0, applyPowerLimit: false);
            _generationStart = _clock.Elapsed;
            _tokensGenerated = 0;
            _rateLimitReported = false;
            StopReason = null;
            ThermalStop = false;
        }

        /// <summary>
        /// Call before generating each token (<paramref name="tokensGenerated"/> = tokens produced so far). Enforces the
        /// generation timeout, checks temperature every <see cref="SafetySettings.InferenceThermalCheckInterval"/> tokens
        /// (throttle, pause until cooled, or stop), and paces output to <see cref="SafetySettings.MaxTokensPerSecond"/>.
        /// </summary>
        public SafetyCheckResult CheckToken(int tokensGenerated, CancellationToken cancellationToken = default)
        {
            _tokensGenerated = tokensGenerated;
            TimeSpan elapsed = _clock.Elapsed - _generationStart;

            if (_settings.GenerationTimeoutSeconds > 0 && elapsed >= TimeSpan.FromSeconds(_settings.GenerationTimeoutSeconds))
            {
                string reason = $"generation timeout after {_settings.GenerationTimeoutSeconds}s ({tokensGenerated} tokens)";
                StopReason = reason;
                Raise(SafetyEventKind.GenerationTimeout, $"Generation stopped: {reason}", LastSnapshot, 0, tokensGenerated);
                return new SafetyCheckResult { Stop = true, StopReason = reason, State = State };
            }

            int interval = _settings.InferenceThermalCheckInterval;
            if (_settings.ThermalProtectionEnabled && _provider.IsAvailable && interval > 0 && tokensGenerated % interval == 0)
            {
                Sample(0, tokensGenerated);
            }

            SafetyCheckResult result = ApplyThermalDecision(0, tokensGenerated, cancellationToken, "token");
            if (result.Stop)
            {
                return result;
            }

            if (_settings.MaxTokensPerSecond > 0 && tokensGenerated > 0)
            {
                TimeSpan due = TimeSpan.FromSeconds(tokensGenerated / (double)_settings.MaxTokensPerSecond);
                TimeSpan now = _clock.Elapsed - _generationStart;
                if (due > now)
                {
                    if (!_rateLimitReported)
                    {
                        _rateLimitReported = true;
                        Raise(SafetyEventKind.RateLimited, $"Generation capped at {_settings.MaxTokensPerSecond} tokens/s", LastSnapshot, 0, tokensGenerated);
                    }

                    TimeSpan wait = due - now;
                    Statistics.RateLimitTime += wait;
                    _clock.Delay(wait, cancellationToken);
                }
            }

            return result;
        }

        /// <summary>Call when a generation ends.</summary>
        public void EndGeneration()
        {
            TimeSpan elapsed = _clock.Elapsed - _generationStart;
            if (_tokensGenerated > 0)
            {
                WriteLog("GENERATE", $"{_tokensGenerated} tokens in {elapsed.TotalSeconds:0.00}s", LastSnapshot, 0, _tokensGenerated);
            }
        }

        // ----- Shared -----------------------------------------------------------------------

        /// <summary>Takes a reading now (regardless of the sample interval) and evaluates it.</summary>
        public HardwareTelemetrySnapshot? Sample(int epoch = 0, long step = 0)
        {
            _lastSample = _clock.Elapsed;
            HardwareTelemetrySnapshot? snapshot = null;
            try
            {
                snapshot = _provider.Read();
            }
            catch
            {
                snapshot = null;
            }

            Statistics.Samples++;
            if (snapshot?.TemperatureCelsius != null)
            {
                double t = snapshot.TemperatureCelsius.Value;
                if (!Statistics.PeakTemperatureCelsius.HasValue || t > Statistics.PeakTemperatureCelsius.Value)
                {
                    Statistics.PeakTemperatureCelsius = t;
                }
            }

            LastSnapshot = snapshot ?? LastSnapshot;
            _decision = _policy.Evaluate(snapshot);

            if (_log != null && snapshot != null && (_lastLoggedSample == TimeSpan.MinValue || _clock.Elapsed - _lastLoggedSample >= TimeSpan.FromSeconds(60)))
            {
                _lastLoggedSample = _clock.Elapsed;
                WriteLog("SAMPLE", snapshot.ToString(), snapshot, epoch, step);
            }

            return snapshot;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_appliedPowerLimit != null && _appliedPowerLimit.Success && _appliedPowerLimit.PreviousWatts.HasValue && _provider is IPowerLimitController controller)
            {
                PowerLimitResult restore = controller.TrySetPowerLimit(_appliedPowerLimit.PreviousWatts.Value);
                Raise(restore.Success ? SafetyEventKind.PowerLimit : SafetyEventKind.Warning,
                    restore.Success ? $"GPU power limit restored to {_appliedPowerLimit.PreviousWatts.Value} W" : $"Could not restore GPU power limit: {restore.Message}",
                    LastSnapshot, 0, 0);
            }

            lock (_logLock)
            {
                if (_log != null)
                {
                    _log.WriteLine(Line("END", $"samples {Statistics.Samples}, throttle events {Statistics.ThrottleEvents} ({Seconds(Statistics.ThrottleTime)}), " +
                        $"pauses {Statistics.Pauses} ({Seconds(Statistics.PauseTime)}), cooldown {Seconds(Statistics.CooldownTime)}, checkpoints {Statistics.Checkpoints}" +
                        (Statistics.PeakTemperatureCelsius.HasValue ? $", peak {Statistics.PeakTemperatureCelsius.Value:0}°C" : string.Empty), null, 0, 0));
                    _log.Dispose();
                    _log = null;
                }
            }

            if (_ownsProvider)
            {
                _provider.Dispose();
            }
        }

        private bool IsSampleDue()
        {
            return !_lastSample.HasValue || _clock.Elapsed - _lastSample.Value >= _options.SampleInterval;
        }

        private void EnsureStarted(int epoch, long step, bool applyPowerLimit = true)
        {
            if (_started)
            {
                return;
            }

            _started = true;
            _lastCheckpoint = _clock.Elapsed;
            if (applyPowerLimit && _options.ApplyPowerLimit)
            {
                ApplyPowerLimit(epoch, step);
            }
        }

        private void ApplyPowerLimit(int epoch, long step)
        {
            int requested = _settings.PowerLimitWatts;
            bool eco = _settings.EcoMode && requested <= 0;
            if (requested <= 0 && !_settings.EcoMode)
            {
                return;
            }

            IPowerLimitController? controller = _provider as IPowerLimitController;
            bool supported = controller != null && (_provider is not CompositeTelemetryProvider composite || composite.Primary is IPowerLimitController);
            if (!supported)
            {
                string device = _provider.IsAvailable ? _provider.Name : "this device";
                Raise(eco ? SafetyEventKind.Info : SafetyEventKind.Warning,
                    eco
                        ? $"Eco mode: no software power cap on {device}; using the lower eco temperature limits only"
                        : $"--power-limit-watts={requested} ignored: power limits need an NVIDIA GPU with nvidia-smi ({device} has none)",
                    LastSnapshot, epoch, step);
                return;
            }

            if (eco)
            {
                int? defaultLimit = controller!.GetDefaultPowerLimitWatts();
                if (!defaultLimit.HasValue || defaultLimit.Value <= 0)
                {
                    Raise(SafetyEventKind.Info, "Eco mode: could not read the GPU's default power limit; using the lower eco temperature limits only", LastSnapshot, epoch, step);
                    return;
                }

                requested = (int)Math.Round(defaultLimit.Value * 0.7);
            }

            PowerLimitResult result = controller!.TrySetPowerLimit(requested);
            if (result.Success)
            {
                _appliedPowerLimit = result;
                Raise(SafetyEventKind.PowerLimit, $"GPU power limit set to {requested} W" + (eco ? " (eco mode, 70% of default)" : string.Empty)
                    + (result.PreviousWatts.HasValue ? $"; will restore {result.PreviousWatts.Value} W afterwards" : string.Empty), LastSnapshot, epoch, step);
            }
            else
            {
                Raise(SafetyEventKind.Warning, $"Could not set GPU power limit to {requested} W: {result.Message}. Continuing with temperature limits only", LastSnapshot, epoch, step);
            }
        }

        private SafetyCheckResult ApplyThermalDecision(int epoch, long step, CancellationToken cancellationToken, string unit)
        {
            SafetyPolicyDecision? decision = _decision;
            if (decision == null)
            {
                return SafetyCheckResult.Proceed;
            }

            ReportTransition(decision, epoch, step, unit);

            switch (decision.Action)
            {
                case SafetyAction.CheckpointAndStop:
                    return Stop($"{decision.Reason}", epoch, step);

                case SafetyAction.Pause:
                    return Pause(epoch, step, cancellationToken, unit);

                case SafetyAction.Throttle:
                    if (decision.ThrottleDelayMs > 0)
                    {
                        TimeSpan delay = TimeSpan.FromMilliseconds(decision.ThrottleDelayMs);
                        Statistics.ThrottleTime += delay;
                        _clock.Delay(delay, cancellationToken);
                    }

                    return new SafetyCheckResult { State = decision.State };

                default:
                    return new SafetyCheckResult { State = decision.State };
            }
        }

        private SafetyCheckResult Pause(int epoch, long step, CancellationToken cancellationToken, string unit)
        {
            TimeSpan start = _clock.Elapsed;
            TimeSpan lastReport = start;
            TimeSpan maxPause = _settings.MaxPauseMinutes > 0 ? TimeSpan.FromMinutes(_settings.MaxPauseMinutes) : TimeSpan.MaxValue;

            while (true)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    Statistics.PauseTime += _clock.Elapsed - start;
                    return new SafetyCheckResult { State = State };
                }

                if (_clock.Elapsed - start >= maxPause)
                {
                    Statistics.PauseTime += _clock.Elapsed - start;
                    string reading = LastSnapshot != null ? LastSnapshot.Describe() : "no reading";
                    return Stop($"still too hot after pausing {_settings.MaxPauseMinutes} min ({reading})", epoch, step);
                }

                if (!_clock.Delay(_options.PausePollInterval, cancellationToken))
                {
                    continue;
                }

                Sample(epoch, step);
                SafetyPolicyDecision decision = _decision!;
                if (decision.Action == SafetyAction.CheckpointAndStop)
                {
                    Statistics.PauseTime += _clock.Elapsed - start;
                    ReportTransition(decision, epoch, step, unit);
                    return Stop(decision.Reason, epoch, step);
                }

                if (decision.Action != SafetyAction.Pause)
                {
                    TimeSpan paused = _clock.Elapsed - start;
                    Statistics.PauseTime += paused;
                    _reportedState = decision.State;
                    Raise(SafetyEventKind.Resumed, $"Resumed after {Seconds(paused)}: {decision.Snapshot?.Describe() ?? decision.Reason}", decision.Snapshot, epoch, step);
                    if (decision.State == ThermalState.Throttling)
                    {
                        Statistics.ThrottleEvents++;
                        Raise(SafetyEventKind.ThrottleStarted, $"Throttling: {decision.Reason} (+{decision.ThrottleDelayMs} ms per {unit})", decision.Snapshot, epoch, step);
                    }

                    return new SafetyCheckResult { State = decision.State };
                }

                if (_clock.Elapsed - lastReport >= _options.PauseReportInterval)
                {
                    lastReport = _clock.Elapsed;
                    Raise(SafetyEventKind.StillPaused, $"Still paused ({Seconds(_clock.Elapsed - start)}): {decision.Reason}", decision.Snapshot, epoch, step);
                }
            }
        }

        private SafetyCheckResult Stop(string reason, int epoch, long step)
        {
            StopReason = reason;
            ThermalStop = true;
            Raise(SafetyEventKind.Stopping, $"Stopping for safety: {reason}", LastSnapshot, epoch, step);
            return new SafetyCheckResult { Stop = true, StopReason = reason, State = ThermalState.Shutdown };
        }

        private void ReportTransition(SafetyPolicyDecision decision, int epoch, long step, string unit)
        {
            ThermalState previous = _reportedState;
            ThermalState current = decision.State;
            if (current == previous)
            {
                return;
            }

            _reportedState = current;
            switch (current)
            {
                case ThermalState.Warning:
                    if (previous == ThermalState.Normal)
                    {
                        Raise(SafetyEventKind.Warning, $"Warm: {decision.Reason}", decision.Snapshot, epoch, step);
                    }
                    else if (previous == ThermalState.Throttling)
                    {
                        Raise(SafetyEventKind.ThrottleEnded, $"Throttling ended: {decision.Snapshot?.Describe() ?? decision.Reason}", decision.Snapshot, epoch, step);
                    }

                    break;
                case ThermalState.Throttling:
                    if (previous < ThermalState.Throttling)
                    {
                        Statistics.ThrottleEvents++;
                        Raise(SafetyEventKind.ThrottleStarted, $"Throttling: {decision.Reason} (+{decision.ThrottleDelayMs} ms per {unit})", decision.Snapshot, epoch, step);
                    }

                    break;
                case ThermalState.Critical:
                    Statistics.Pauses++;
                    Raise(SafetyEventKind.Paused, $"Paused: {decision.Reason}", decision.Snapshot, epoch, step);
                    break;
                case ThermalState.Normal:
                    if (previous == ThermalState.Throttling)
                    {
                        Raise(SafetyEventKind.ThrottleEnded, $"Throttling ended: {decision.Snapshot?.Describe() ?? decision.Reason}", decision.Snapshot, epoch, step);
                    }

                    break;
            }
        }

        private void Raise(SafetyEventKind kind, string message, HardwareTelemetrySnapshot? snapshot, int epoch, long step, string? path = null)
        {
            WriteLog(kind.ToString().ToUpperInvariant(), message, snapshot, epoch, step);
            SafetyEventArgs args = new SafetyEventArgs(kind, message, snapshot, epoch, step, path);
            try
            {
                SafetyEvent?.Invoke(this, args);
            }
            catch
            {
                // A display handler must never break training.
            }
        }

        private void WriteLog(string tag, string message, HardwareTelemetrySnapshot? snapshot, int epoch, long step)
        {
            lock (_logLock)
            {
                _log?.WriteLine(Line(tag, message, snapshot, epoch, step));
            }
        }

        private static string Line(string tag, string message, HardwareTelemetrySnapshot? snapshot, int epoch, long step)
        {
            StringBuilder line = new StringBuilder();
            line.Append(DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append("Z ");
            line.Append('[').Append(tag).Append("] ");
            if (epoch > 0 || step > 0)
            {
                line.Append("E").Append(epoch.ToString(CultureInfo.InvariantCulture)).Append(" S").Append(step.ToString(CultureInfo.InvariantCulture)).Append(' ');
            }

            line.Append(message);
            if (snapshot?.PowerWatts != null && tag != "SAMPLE")
            {
                line.Append(" | ").Append(snapshot.PowerWatts.Value.ToString("0", CultureInfo.InvariantCulture)).Append(" W");
            }

            return line.ToString();
        }

        private static string Seconds(TimeSpan span)
        {
            return span.TotalSeconds < 10
                ? span.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture) + "s"
                : span.TotalSeconds < 120
                    ? span.TotalSeconds.ToString("0", CultureInfo.InvariantCulture) + "s"
                    : $"{(int)span.TotalMinutes}m{span.Seconds:00}s";
        }
    }
}
