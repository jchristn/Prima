namespace Prima.Core
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.Linq;
    using System.Threading.Tasks;

    /// <summary>
    /// Runs short-lived helper commands (nvidia-smi, rocm-smi, pmset, ...) with a timeout. Never throws.
    /// </summary>
    internal static class CommandRunner
    {
        public static (int ExitCode, string Output, string Error)? Run(string fileName, string arguments, int timeoutMs = 5000)
        {
            try
            {
                using Process process = new Process();
                process.StartInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };

                process.Start();
                Task<string> output = process.StandardOutput.ReadToEndAsync();
                Task<string> error = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(timeoutMs))
                {
                    try
                    {
                        process.Kill(entireProcessTree: true);
                    }
                    catch
                    {
                        // Already exited.
                    }

                    return null;
                }

                return (process.ExitCode, output.Result, error.Result);
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Provider used when nothing can be measured. Safety features that do not need telemetry
    /// (checkpoints, rate limits, timeouts) still work; thermal actions never trigger.
    /// </summary>
    public sealed class NullTelemetryProvider : IHardwareTelemetryProvider
    {
        /// <summary>Gets a shared instance.</summary>
        public static NullTelemetryProvider Instance { get; } = new NullTelemetryProvider();

        /// <inheritdoc />
        public string Name => "none";

        /// <inheritdoc />
        public HardwareDeviceKind DeviceKind => HardwareDeviceKind.Unknown;

        /// <inheritdoc />
        public bool IsAvailable => false;

        /// <inheritdoc />
        public HardwareTelemetrySnapshot? Read() => null;

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }

    /// <summary>
    /// Combines providers: the first available one is primary; if it has no thermal-pressure level,
    /// another available provider's pressure is merged in. Reports nothing if none is available.
    /// </summary>
    public sealed class CompositeTelemetryProvider : IHardwareTelemetryProvider, IPowerLimitController
    {
        private readonly List<IHardwareTelemetryProvider> _all;
        private readonly List<IHardwareTelemetryProvider> _available;

        /// <summary>
        /// Initializes a new instance of the <see cref="CompositeTelemetryProvider"/> class.
        /// </summary>
        /// <param name="providers">Candidate providers in priority order.</param>
        public CompositeTelemetryProvider(IEnumerable<IHardwareTelemetryProvider> providers)
        {
            _all = (providers ?? throw new ArgumentNullException(nameof(providers))).ToList();
            _available = _all.Where(p => p.IsAvailable).ToList();
        }

        /// <summary>Gets the providers that are available, in priority order.</summary>
        public IReadOnlyList<IHardwareTelemetryProvider> AvailableProviders => _available;

        /// <summary>Gets the primary provider, if any.</summary>
        public IHardwareTelemetryProvider? Primary => _available.Count > 0 ? _available[0] : null;

        /// <inheritdoc />
        public string Name => _available.Count == 0 ? "none" : string.Join(" + ", _available.Select(p => p.Name));

        /// <inheritdoc />
        public HardwareDeviceKind DeviceKind => Primary?.DeviceKind ?? HardwareDeviceKind.Unknown;

        /// <inheritdoc />
        public bool IsAvailable => _available.Count > 0;

        /// <inheritdoc />
        public HardwareTelemetrySnapshot? Read()
        {
            HardwareTelemetrySnapshot? primary = null;
            foreach (IHardwareTelemetryProvider provider in _available)
            {
                HardwareTelemetrySnapshot? snapshot = SafeRead(provider);
                if (snapshot == null)
                {
                    continue;
                }

                if (primary == null)
                {
                    primary = snapshot;
                    if (primary.ThermalPressure != ThermalPressureLevel.Unknown)
                    {
                        break;
                    }

                    continue;
                }

                if (snapshot.ThermalPressure != ThermalPressureLevel.Unknown)
                {
                    primary.ThermalPressure = snapshot.ThermalPressure;
                    break;
                }
            }

            return primary;
        }

        /// <inheritdoc />
        public int? GetDefaultPowerLimitWatts()
        {
            return (Primary as IPowerLimitController)?.GetDefaultPowerLimitWatts();
        }

        /// <inheritdoc />
        public PowerLimitResult TrySetPowerLimit(int watts)
        {
            if (Primary is IPowerLimitController controller)
            {
                return controller.TrySetPowerLimit(watts);
            }

            return new PowerLimitResult
            {
                Success = false,
                RequestedWatts = watts,
                Message = $"power limits are not supported by {(Primary?.Name ?? "this device")}"
            };
        }

        /// <inheritdoc />
        public void Dispose()
        {
            foreach (IHardwareTelemetryProvider provider in _all)
            {
                provider.Dispose();
            }
        }

        private static HardwareTelemetrySnapshot? SafeRead(IHardwareTelemetryProvider provider)
        {
            try
            {
                return provider.Read();
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Replays a scripted sequence of readings; the last reading repeats forever. Used by tests and by the
    /// <c>PRIMA_FAKE_TELEMETRY</c> environment variable to demonstrate safety behavior end to end.
    /// </summary>
    public sealed class ScriptedTelemetryProvider : IHardwareTelemetryProvider
    {
        private readonly List<HardwareTelemetrySnapshot?> _readings;
        private readonly object _lock = new object();
        private int _index;

        /// <summary>
        /// Initializes a new instance of the <see cref="ScriptedTelemetryProvider"/> class.
        /// </summary>
        /// <param name="readings">Readings in order; null entries mean "no reading".</param>
        /// <param name="deviceKind">Device kind reported.</param>
        public ScriptedTelemetryProvider(IEnumerable<HardwareTelemetrySnapshot?> readings, HardwareDeviceKind deviceKind = HardwareDeviceKind.NvidiaGpu)
        {
            _readings = (readings ?? throw new ArgumentNullException(nameof(readings))).ToList();
            DeviceKind = deviceKind;
        }

        /// <summary>
        /// Creates a provider that reports the given temperatures in order.
        /// </summary>
        public static ScriptedTelemetryProvider FromTemperatures(HardwareDeviceKind deviceKind, params double[] temperatures)
        {
            return new ScriptedTelemetryProvider(
                temperatures.Select(t => (HardwareTelemetrySnapshot?)new HardwareTelemetrySnapshot
                {
                    Source = "scripted",
                    DeviceKind = deviceKind,
                    TemperatureCelsius = t
                }),
                deviceKind);
        }

        /// <summary>
        /// Parses a script: comma-separated readings, each a temperature (<c>86</c>), a thermal-pressure level
        /// (<c>nominal</c>, <c>fair</c>, <c>serious</c>, <c>critical</c>) or <c>none</c>, optionally repeated
        /// with <c>xN</c>. Example: <c>60x5,86x3,95</c>.
        /// </summary>
        public static ScriptedTelemetryProvider Parse(string script, HardwareDeviceKind deviceKind = HardwareDeviceKind.NvidiaGpu)
        {
            List<HardwareTelemetrySnapshot?> readings = new List<HardwareTelemetrySnapshot?>();
            foreach (string raw in (script ?? string.Empty).Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string entry = raw.Trim().ToLowerInvariant();
                int repeat = 1;
                int x = entry.LastIndexOf('x');
                if (x > 0 && int.TryParse(entry.Substring(x + 1), NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) && count > 0)
                {
                    repeat = count;
                    entry = entry.Substring(0, x);
                }

                HardwareTelemetrySnapshot? reading;
                if (entry == "none" || entry == "null")
                {
                    reading = null;
                }
                else if (Enum.TryParse(entry, ignoreCase: true, out ThermalPressureLevel level) && !double.TryParse(entry, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                {
                    reading = new HardwareTelemetrySnapshot { Source = "scripted", DeviceKind = deviceKind, ThermalPressure = level };
                }
                else if (double.TryParse(entry.TrimEnd('c'), NumberStyles.Float, CultureInfo.InvariantCulture, out double temperature))
                {
                    reading = new HardwareTelemetrySnapshot { Source = "scripted", DeviceKind = deviceKind, TemperatureCelsius = temperature };
                }
                else
                {
                    throw new FormatException($"Unrecognized telemetry script entry '{raw.Trim()}'. Use temperatures (86), pressure levels (serious) or 'none', optionally with xN.");
                }

                for (int i = 0; i < repeat; i++)
                {
                    readings.Add(reading);
                }
            }

            return new ScriptedTelemetryProvider(readings, deviceKind);
        }

        /// <summary>Gets how many readings have been taken.</summary>
        public int ReadCount { get; private set; }

        /// <inheritdoc />
        public string Name => "scripted";

        /// <inheritdoc />
        public HardwareDeviceKind DeviceKind { get; }

        /// <inheritdoc />
        public bool IsAvailable => _readings.Count > 0;

        /// <inheritdoc />
        public HardwareTelemetrySnapshot? Read()
        {
            lock (_lock)
            {
                if (_readings.Count == 0)
                {
                    return null;
                }

                HardwareTelemetrySnapshot? reading = _readings[Math.Min(_index, _readings.Count - 1)];
                _index++;
                ReadCount++;
                if (reading == null)
                {
                    return null;
                }

                HardwareTelemetrySnapshot copy = reading.Clone();
                copy.TimestampUtc = DateTime.UtcNow;
                return copy;
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}
