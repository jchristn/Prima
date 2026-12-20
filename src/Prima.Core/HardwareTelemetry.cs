namespace Prima.Core
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Runtime.InteropServices;

    /// <summary>
    /// The kind of device a telemetry reading describes.
    /// </summary>
    public enum HardwareDeviceKind
    {
        /// <summary>Unknown device.</summary>
        Unknown,

        /// <summary>A CPU package (training or inference on the CPU).</summary>
        Cpu,

        /// <summary>An NVIDIA GPU.</summary>
        NvidiaGpu,

        /// <summary>An AMD GPU.</summary>
        AmdGpu,

        /// <summary>An Apple silicon system-on-chip (CPU and GPU share one thermal envelope).</summary>
        AppleSoc,

        /// <summary>The whole system (e.g. ACPI thermal zones).</summary>
        System
    }

    /// <summary>
    /// Operating-system thermal pressure, for platforms that report pressure rather than temperature.
    /// Mirrors macOS NSProcessInfo.thermalState (nominal, fair, serious, critical).
    /// </summary>
    public enum ThermalPressureLevel
    {
        /// <summary>No pressure information.</summary>
        Unknown,

        /// <summary>No thermal pressure.</summary>
        Nominal,

        /// <summary>Slightly elevated; the OS may start reducing background work.</summary>
        Fair,

        /// <summary>High; the OS is reducing performance.</summary>
        Serious,

        /// <summary>Critical; the OS is heavily throttling to protect the hardware.</summary>
        Critical
    }

    /// <summary>
    /// A vendor-neutral, normalized hardware reading. Every measurement is optional because providers differ
    /// in what they can report (e.g. macOS reports thermal pressure but not temperature without root).
    /// </summary>
    public sealed class HardwareTelemetrySnapshot
    {
        /// <summary>Gets or sets the provider that produced the reading (e.g. "nvidia-smi").</summary>
        public string Source { get; set; } = string.Empty;

        /// <summary>Gets or sets the device kind.</summary>
        public HardwareDeviceKind DeviceKind { get; set; } = HardwareDeviceKind.Unknown;

        /// <summary>Gets or sets the device name, when known.</summary>
        public string? DeviceName { get; set; }

        /// <summary>Gets or sets the temperature in degrees Celsius.</summary>
        public double? TemperatureCelsius { get; set; }

        /// <summary>Gets or sets the power draw in watts.</summary>
        public double? PowerWatts { get; set; }

        /// <summary>Gets or sets the device utilization percentage (0-100).</summary>
        public double? UtilizationPercent { get; set; }

        /// <summary>Gets or sets the used device memory in megabytes.</summary>
        public long? MemoryUsedMb { get; set; }

        /// <summary>Gets or sets the total device memory in megabytes.</summary>
        public long? MemoryTotalMb { get; set; }

        /// <summary>Gets or sets the operating-system thermal pressure level.</summary>
        public ThermalPressureLevel ThermalPressure { get; set; } = ThermalPressureLevel.Unknown;

        /// <summary>Gets or sets when the reading was taken (UTC).</summary>
        public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;

        /// <summary>Gets whether the snapshot has a temperature.</summary>
        public bool HasTemperature => TemperatureCelsius.HasValue;

        /// <summary>Gets whether the snapshot has anything the safety policy can act on.</summary>
        public bool HasThermalSignal => TemperatureCelsius.HasValue || ThermalPressure != ThermalPressureLevel.Unknown;

        /// <summary>Short label for the device, e.g. "GPU", "CPU" or "SoC".</summary>
        public string DeviceLabel => DeviceKind switch
        {
            HardwareDeviceKind.NvidiaGpu => "GPU",
            HardwareDeviceKind.AmdGpu => "GPU",
            HardwareDeviceKind.Cpu => "CPU",
            HardwareDeviceKind.AppleSoc => "SoC",
            HardwareDeviceKind.System => "System",
            _ => "Device"
        };

        /// <summary>
        /// Human-readable summary of the thermal signal, e.g. "GPU 86°C" or "SoC thermal pressure serious".
        /// </summary>
        public string Describe()
        {
            if (TemperatureCelsius.HasValue)
            {
                string text = $"{DeviceLabel} {TemperatureCelsius.Value.ToString("0", CultureInfo.InvariantCulture)}°C";
                if (ThermalPressure != ThermalPressureLevel.Unknown && ThermalPressure != ThermalPressureLevel.Nominal)
                {
                    text += $", thermal pressure {ThermalPressure.ToString().ToLowerInvariant()}";
                }

                return text;
            }

            if (ThermalPressure != ThermalPressureLevel.Unknown)
            {
                return $"{DeviceLabel} thermal pressure {ThermalPressure.ToString().ToLowerInvariant()}";
            }

            return $"{DeviceLabel} (no thermal reading)";
        }

        /// <summary>Returns a copy of this snapshot.</summary>
        public HardwareTelemetrySnapshot Clone()
        {
            return (HardwareTelemetrySnapshot)MemberwiseClone();
        }

        /// <inheritdoc />
        public override string ToString()
        {
            List<string> parts = new List<string> { Describe() };
            if (PowerWatts.HasValue)
            {
                parts.Add($"{PowerWatts.Value.ToString("0", CultureInfo.InvariantCulture)} W");
            }

            if (UtilizationPercent.HasValue)
            {
                parts.Add($"{UtilizationPercent.Value.ToString("0", CultureInfo.InvariantCulture)}% busy");
            }

            if (MemoryUsedMb.HasValue && MemoryTotalMb.HasValue)
            {
                parts.Add($"{MemoryUsedMb.Value:N0}/{MemoryTotalMb.Value:N0} MB");
            }

            return string.Join(" | ", parts) + $" [{Source}]";
        }
    }

    /// <summary>
    /// A source of hardware telemetry. Implementations must be cheap to call repeatedly, never throw from
    /// <see cref="Read"/>, and return null when no reading is available.
    /// </summary>
    public interface IHardwareTelemetryProvider : IDisposable
    {
        /// <summary>Gets a short provider name, e.g. "nvidia-smi" or "macOS thermal state".</summary>
        string Name { get; }

        /// <summary>Gets the kind of device this provider reports on.</summary>
        HardwareDeviceKind DeviceKind { get; }

        /// <summary>Gets whether the provider can produce readings on this system.</summary>
        bool IsAvailable { get; }

        /// <summary>Takes a reading, or returns null if none is available.</summary>
        HardwareTelemetrySnapshot? Read();
    }

    /// <summary>
    /// Result of an attempt to change a device power limit.
    /// </summary>
    public sealed class PowerLimitResult
    {
        /// <summary>Gets or sets whether the limit was applied.</summary>
        public bool Success { get; set; }

        /// <summary>Gets or sets the limit that was requested, in watts.</summary>
        public int RequestedWatts { get; set; }

        /// <summary>Gets or sets the limit in effect before the change, in watts, if known.</summary>
        public int? PreviousWatts { get; set; }

        /// <summary>Gets or sets a human-readable explanation.</summary>
        public string Message { get; set; } = string.Empty;
    }

    /// <summary>
    /// Implemented by telemetry providers whose device supports software power limits.
    /// </summary>
    public interface IPowerLimitController
    {
        /// <summary>Gets the device's default power limit in watts, if known.</summary>
        int? GetDefaultPowerLimitWatts();

        /// <summary>Attempts to set the device power limit. Usually needs administrator rights.</summary>
        PowerLimitResult TrySetPowerLimit(int watts);
    }

    /// <summary>
    /// Creates telemetry providers for the current machine.
    /// </summary>
    public static class HardwareTelemetry
    {
        /// <summary>
        /// Environment variable that replaces real telemetry with a scripted sequence (testing and demos).
        /// See <see cref="ScriptedTelemetryProvider.Parse(string)"/> for the format.
        /// </summary>
        public const string FakeTelemetryEnvironmentVariable = "PRIMA_FAKE_TELEMETRY";

        /// <summary>
        /// Creates the best available provider for a run on the given device.
        /// GPU runs read the GPU (NVIDIA, then AMD) and fall back to system sensors; CPU runs read
        /// CPU/system sensors (macOS thermal state, Linux hwmon/thermal zones, Windows thermal zones).
        /// Returns a <see cref="NullTelemetryProvider"/> when nothing is available.
        /// </summary>
        /// <param name="gpuRun">True when the model runs on a GPU.</param>
        public static IHardwareTelemetryProvider CreateDefault(bool gpuRun)
        {
            string? script = Environment.GetEnvironmentVariable(FakeTelemetryEnvironmentVariable);
            if (!string.IsNullOrWhiteSpace(script))
            {
                return ScriptedTelemetryProvider.Parse(script, gpuRun ? HardwareDeviceKind.NvidiaGpu : HardwareDeviceKind.Cpu);
            }

            List<IHardwareTelemetryProvider> candidates = new List<IHardwareTelemetryProvider>();
            if (gpuRun)
            {
                candidates.Add(new NvidiaTelemetryProvider());
                candidates.Add(new AmdTelemetryProvider());
            }

            candidates.AddRange(CreateSystemProviders());
            return new CompositeTelemetryProvider(candidates);
        }

        private static readonly object SharedLock = new object();
        private static IHardwareTelemetryProvider? _sharedGpu;
        private static IHardwareTelemetryProvider? _sharedCpu;

        /// <summary>
        /// Gets a process-wide provider for the given device (detection runs once). Callers must not dispose it.
        /// Returns null when <see cref="FakeTelemetryEnvironmentVariable"/> is set, because scripted telemetry
        /// must start from the beginning for each run; use <see cref="CreateDefault(bool)"/> in that case.
        /// </summary>
        /// <param name="gpuRun">True when the model runs on a GPU.</param>
        public static IHardwareTelemetryProvider? GetShared(bool gpuRun)
        {
            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(FakeTelemetryEnvironmentVariable)))
            {
                return null;
            }

            lock (SharedLock)
            {
                if (gpuRun)
                {
                    return _sharedGpu ??= CreateDefault(true);
                }

                return _sharedCpu ??= CreateDefault(false);
            }
        }

        /// <summary>
        /// Creates every provider type for diagnostics (e.g. --device-info); unavailable ones report IsAvailable = false.
        /// </summary>
        public static IReadOnlyList<IHardwareTelemetryProvider> CreateAll()
        {
            List<IHardwareTelemetryProvider> all = new List<IHardwareTelemetryProvider>
            {
                new NvidiaTelemetryProvider(),
                new AmdTelemetryProvider(),
            };
            all.AddRange(CreateSystemProviders());
            return all;
        }

        private static IEnumerable<IHardwareTelemetryProvider> CreateSystemProviders()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                yield return new MacOsTelemetryProvider();
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                yield return new LinuxThermalTelemetryProvider();
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                yield return new WindowsThermalTelemetryProvider();
            }
        }
    }
}
