namespace Prima.Core
{
    using System;

    /// <summary>
    /// What the safety policy asks the running job to do.
    /// </summary>
    public enum SafetyAction
    {
        /// <summary>Carry on.</summary>
        Continue,

        /// <summary>Carry on, but the device is warm.</summary>
        Warn,

        /// <summary>Insert a delay before each step to shed heat.</summary>
        Throttle,

        /// <summary>Stop working until the device cools (with hysteresis).</summary>
        Pause,

        /// <summary>Save a checkpoint and stop the job.</summary>
        CheckpointAndStop
    }

    /// <summary>
    /// The policy's verdict for one telemetry reading.
    /// </summary>
    public sealed class SafetyPolicyDecision
    {
        /// <summary>Gets or sets the action to take.</summary>
        public SafetyAction Action { get; set; }

        /// <summary>Gets or sets the resulting thermal state.</summary>
        public ThermalState State { get; set; }

        /// <summary>Gets or sets the delay per step, in milliseconds, when throttling.</summary>
        public int ThrottleDelayMs { get; set; }

        /// <summary>Gets or sets a short human-readable reason, e.g. "GPU 86°C ≥ throttle 80°C".</summary>
        public string Reason { get; set; } = string.Empty;

        /// <summary>Gets or sets the reading the decision was based on.</summary>
        public HardwareTelemetrySnapshot? Snapshot { get; set; }
    }

    /// <summary>
    /// Maps a vendor-neutral telemetry reading plus <see cref="SafetySettings"/> to an action. Temperature and
    /// OS thermal pressure are evaluated independently and the more severe result wins, so platforms that only
    /// report pressure (macOS) are still protected. The policy is stateful to provide hysteresis:
    /// a pause ends only at or below <see cref="SafetySettings.CooldownTargetTemperature"/> (or when pressure
    /// drops to fair), and throttling ends only <see cref="SafetySettings.ThrottleHysteresis"/> degrees below the
    /// throttle threshold.
    /// </summary>
    public sealed class SafetyPolicy
    {
        private readonly SafetySettings _settings;
        private ThermalState _temperatureState = ThermalState.Normal;
        private ThermalState _pressureState = ThermalState.Normal;

        /// <summary>
        /// Initializes a new instance of the <see cref="SafetyPolicy"/> class.
        /// </summary>
        /// <param name="settings">The safety settings.</param>
        public SafetyPolicy(SafetySettings settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        /// <summary>Gets the settings in use.</summary>
        public SafetySettings Settings => _settings;

        /// <summary>Gets the current combined thermal state.</summary>
        public ThermalState State => Max(_temperatureState, _pressureState);

        /// <summary>Resets hysteresis state.</summary>
        public void Reset()
        {
            _temperatureState = ThermalState.Normal;
            _pressureState = ThermalState.Normal;
        }

        /// <summary>
        /// Gets the thresholds that apply to a reading from the given device: the configured (GPU) thresholds,
        /// shifted by <see cref="SafetySettings.CpuTemperatureOffset"/> for CPU sensors.
        /// </summary>
        public (int Warning, int Throttle, int Critical, int Shutdown, int CooldownTarget) ThresholdsFor(HardwareDeviceKind kind)
        {
            int offset = kind == HardwareDeviceKind.Cpu || kind == HardwareDeviceKind.System ? _settings.CpuTemperatureOffset : 0;
            return (
                _settings.WarningTemperature + offset,
                _settings.ThrottleTemperature + offset,
                _settings.CriticalTemperature + offset,
                _settings.ShutdownTemperature + offset,
                _settings.CooldownTargetTemperature + offset);
        }

        /// <summary>
        /// Whether a reading counts as "cool" (used to end epoch cooldowns early): at or below the cooldown target,
        /// or nominal/fair thermal pressure when no temperature is available (the same level at which a pause ends).
        /// </summary>
        public bool IsCool(HardwareTelemetrySnapshot? snapshot)
        {
            if (snapshot == null)
            {
                return false;
            }

            if (snapshot.TemperatureCelsius.HasValue)
            {
                return snapshot.TemperatureCelsius.Value <= ThresholdsFor(snapshot.DeviceKind).CooldownTarget
                    && snapshot.ThermalPressure <= ThermalPressureLevel.Fair;
            }

            return snapshot.ThermalPressure == ThermalPressureLevel.Nominal || snapshot.ThermalPressure == ThermalPressureLevel.Fair;
        }

        /// <summary>
        /// Evaluates a reading. A null reading (or one with no thermal signal) yields <see cref="SafetyAction.Continue"/>.
        /// </summary>
        public SafetyPolicyDecision Evaluate(HardwareTelemetrySnapshot? snapshot)
        {
            if (!_settings.ThermalProtectionEnabled)
            {
                Reset();
                return new SafetyPolicyDecision { Action = SafetyAction.Continue, State = ThermalState.Normal, Reason = "thermal protection disabled", Snapshot = snapshot };
            }

            if (snapshot == null || !snapshot.HasThermalSignal)
            {
                // No reading: nothing to act on. A pause cannot be held without readings, so it ends.
                Reset();
                return new SafetyPolicyDecision { Action = SafetyAction.Continue, State = ThermalState.Normal, Reason = "no thermal reading", Snapshot = snapshot };
            }

            string temperatureReason = string.Empty;
            int temperatureDelay = 0;
            if (snapshot.TemperatureCelsius.HasValue)
            {
                _temperatureState = EvaluateTemperature(snapshot, out temperatureReason, out temperatureDelay);
            }
            else
            {
                _temperatureState = ThermalState.Normal;
            }

            string pressureReason = string.Empty;
            _pressureState = snapshot.ThermalPressure == ThermalPressureLevel.Unknown
                ? ThermalState.Normal
                : EvaluatePressure(snapshot, out pressureReason);

            bool temperatureWins = _temperatureState >= _pressureState;
            ThermalState state = temperatureWins ? _temperatureState : _pressureState;
            string reason = temperatureWins ? temperatureReason : pressureReason;
            int delay = state == ThermalState.Throttling
                ? (temperatureWins ? temperatureDelay : Math.Max(1, _settings.ThrottleDelayMs) * 2)
                : 0;

            return new SafetyPolicyDecision
            {
                State = state,
                Action = state switch
                {
                    ThermalState.Shutdown => SafetyAction.CheckpointAndStop,
                    ThermalState.Critical => SafetyAction.Pause,
                    ThermalState.Throttling => SafetyAction.Throttle,
                    ThermalState.Warning => SafetyAction.Warn,
                    _ => SafetyAction.Continue
                },
                ThrottleDelayMs = delay,
                Reason = string.IsNullOrEmpty(reason) ? snapshot.Describe() : reason,
                Snapshot = snapshot
            };
        }

        /// <summary>
        /// Delay for a temperature above the throttle threshold: the configured delay, scaled up by one step
        /// for every 5°C over the threshold.
        /// </summary>
        public int CalculateThrottleDelay(double temperature, HardwareDeviceKind kind)
        {
            int throttle = ThresholdsFor(kind).Throttle;
            if (temperature < throttle)
            {
                return 0;
            }

            int over = (int)(temperature - throttle);
            return Math.Max(0, _settings.ThrottleDelayMs) * Math.Max(1, (over / 5) + 1);
        }

        private ThermalState EvaluateTemperature(HardwareTelemetrySnapshot snapshot, out string reason, out int delay)
        {
            double t = snapshot.TemperatureCelsius!.Value;
            var limits = ThresholdsFor(snapshot.DeviceKind);
            string reading = snapshot.Describe();
            delay = 0;

            if (t >= limits.Shutdown)
            {
                reason = $"{reading} ≥ shutdown limit {limits.Shutdown}°C";
                return ThermalState.Shutdown;
            }

            if (_temperatureState == ThermalState.Critical && t > limits.CooldownTarget)
            {
                reason = $"{reading}, waiting for ≤{limits.CooldownTarget}°C";
                return ThermalState.Critical;
            }

            if (t >= limits.Critical)
            {
                reason = $"{reading} ≥ pause limit {limits.Critical}°C";
                return ThermalState.Critical;
            }

            bool stillThrottling = _temperatureState >= ThermalState.Throttling && t > limits.Throttle - Math.Max(0, _settings.ThrottleHysteresis);
            if (t >= limits.Throttle || stillThrottling)
            {
                delay = Math.Max(CalculateThrottleDelay(t, snapshot.DeviceKind), Math.Max(0, _settings.ThrottleDelayMs));
                reason = $"{reading} ≥ throttle limit {limits.Throttle}°C";
                return ThermalState.Throttling;
            }

            if (t >= limits.Warning)
            {
                reason = $"{reading} ≥ warning limit {limits.Warning}°C";
                return ThermalState.Warning;
            }

            reason = reading;
            return ThermalState.Normal;
        }

        private ThermalState EvaluatePressure(HardwareTelemetrySnapshot snapshot, out string reason)
        {
            string level = snapshot.ThermalPressure.ToString().ToLowerInvariant();
            reason = $"{snapshot.DeviceLabel} thermal pressure {level}";
            if (_pressureState == ThermalState.Critical && snapshot.ThermalPressure >= ThermalPressureLevel.Serious)
            {
                reason += ", waiting for fair or better";
                return ThermalState.Critical;
            }

            return snapshot.ThermalPressure switch
            {
                ThermalPressureLevel.Critical => ThermalState.Critical,
                ThermalPressureLevel.Serious => ThermalState.Throttling,
                ThermalPressureLevel.Fair => ThermalState.Warning,
                _ => ThermalState.Normal
            };
        }

        private static ThermalState Max(ThermalState a, ThermalState b) => a >= b ? a : b;
    }
}
