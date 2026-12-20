namespace Prima.Core
{
    using System;
    using System.Globalization;

    /// <summary>
    /// NVIDIA GPU telemetry via nvidia-smi (wraps <see cref="GpuMonitor"/>, so behavior matches earlier versions).
    /// Also supports power limits through <c>nvidia-smi -pl</c>, which normally needs administrator rights.
    /// </summary>
    public sealed class NvidiaTelemetryProvider : IHardwareTelemetryProvider, IPowerLimitController
    {
        private readonly GpuMonitor _monitor;
        private readonly bool _ownsMonitor;

        /// <summary>
        /// Initializes a new instance of the <see cref="NvidiaTelemetryProvider"/> class.
        /// </summary>
        /// <param name="gpuIndex">GPU index to read.</param>
        public NvidiaTelemetryProvider(int gpuIndex = 0)
            : this(new GpuMonitor(gpuIndex, pollingInterval: TimeSpan.Zero), ownsMonitor: true)
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="NvidiaTelemetryProvider"/> class around an existing monitor.
        /// </summary>
        /// <param name="monitor">The monitor to read.</param>
        /// <param name="ownsMonitor">Whether disposing the provider disposes the monitor.</param>
        public NvidiaTelemetryProvider(GpuMonitor monitor, bool ownsMonitor = false)
        {
            _monitor = monitor ?? throw new ArgumentNullException(nameof(monitor));
            _ownsMonitor = ownsMonitor;
        }

        /// <inheritdoc />
        public string Name => "nvidia-smi";

        /// <inheritdoc />
        public HardwareDeviceKind DeviceKind => HardwareDeviceKind.NvidiaGpu;

        /// <inheritdoc />
        public bool IsAvailable => _monitor.IsSupported;

        /// <inheritdoc />
        public HardwareTelemetrySnapshot? Read()
        {
            if (!_monitor.IsSupported)
            {
                return null;
            }

            GpuMetrics? metrics = _monitor.QueryMetrics(forceRefresh: true);
            if (!metrics.HasValue)
            {
                return null;
            }

            GpuMetrics m = metrics.Value;
            return new HardwareTelemetrySnapshot
            {
                Source = Name,
                DeviceKind = DeviceKind,
                DeviceName = _monitor.DeviceName,
                TemperatureCelsius = m.TemperatureCelsius,
                PowerWatts = m.PowerDrawWatts > 0 ? m.PowerDrawWatts : null,
                UtilizationPercent = m.UtilizationPercent,
                MemoryUsedMb = m.MemoryUsedMb,
                MemoryTotalMb = m.MemoryTotalMb,
                TimestampUtc = m.Timestamp
            };
        }

        /// <inheritdoc />
        public int? GetDefaultPowerLimitWatts()
        {
            var result = CommandRunner.Run("nvidia-smi", $"--query-gpu=power.default_limit --format=csv,noheader,nounits -i {_monitor.GpuIndex}");
            if (result == null || result.Value.ExitCode != 0)
            {
                return null;
            }

            return double.TryParse(result.Value.Output.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double watts)
                ? (int)Math.Round(watts)
                : null;
        }

        /// <inheritdoc />
        public PowerLimitResult TrySetPowerLimit(int watts)
        {
            int? previous = null;
            var current = CommandRunner.Run("nvidia-smi", $"--query-gpu=power.limit --format=csv,noheader,nounits -i {_monitor.GpuIndex}");
            if (current != null && current.Value.ExitCode == 0 &&
                double.TryParse(current.Value.Output.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double currentWatts))
            {
                previous = (int)Math.Round(currentWatts);
            }

            var result = CommandRunner.Run("nvidia-smi", $"-i {_monitor.GpuIndex} -pl {watts}");
            if (result == null)
            {
                return new PowerLimitResult { Success = false, RequestedWatts = watts, PreviousWatts = previous, Message = "nvidia-smi did not respond" };
            }

            string output = (result.Value.Output + " " + result.Value.Error).Trim();
            if (result.Value.ExitCode == 0)
            {
                return new PowerLimitResult { Success = true, RequestedWatts = watts, PreviousWatts = previous, Message = $"GPU power limit set to {watts} W" };
            }

            bool permission = output.IndexOf("permission", StringComparison.OrdinalIgnoreCase) >= 0
                || output.IndexOf("root", StringComparison.OrdinalIgnoreCase) >= 0
                || output.IndexOf("Insufficient", StringComparison.OrdinalIgnoreCase) >= 0;
            return new PowerLimitResult
            {
                Success = false,
                RequestedWatts = watts,
                PreviousWatts = previous,
                Message = permission
                    ? $"setting the GPU power limit needs administrator rights (run 'sudo nvidia-smi -pl {watts}' yourself, or run Prima as administrator)"
                    : $"nvidia-smi could not set the power limit: {FirstLine(output)}"
            };
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_ownsMonitor)
            {
                _monitor.Dispose();
            }
        }

        private static string FirstLine(string text)
        {
            int newline = text.IndexOf('\n');
            return (newline >= 0 ? text.Substring(0, newline) : text).Trim();
        }
    }
}
