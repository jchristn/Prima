namespace Prima.Core
{
    using System;
    using System.Globalization;
    using System.Runtime.InteropServices;

    /// <summary>
    /// Windows CPU/system temperature from the "Thermal Zone Information" performance counters (via <c>typeperf</c>,
    /// no administrator rights needed). Many desktops do not expose ACPI thermal zones; the provider is then unavailable.
    /// Counter names are English; localized Windows installations may not find them.
    /// </summary>
    public sealed class WindowsThermalTelemetryProvider : IHardwareTelemetryProvider
    {
        private const string Counter = "\"\\Thermal Zone Information(*)\\Temperature\"";
        private readonly bool _available;

        /// <summary>
        /// Initializes a new instance of the <see cref="WindowsThermalTelemetryProvider"/> class.
        /// </summary>
        public WindowsThermalTelemetryProvider()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                _available = Query() != null;
            }
        }

        /// <inheritdoc />
        public string Name => "windows thermal zones";

        /// <inheritdoc />
        public HardwareDeviceKind DeviceKind => HardwareDeviceKind.Cpu;

        /// <inheritdoc />
        public bool IsAvailable => _available;

        /// <inheritdoc />
        public HardwareTelemetrySnapshot? Read()
        {
            if (!_available)
            {
                return null;
            }

            double? celsius = Query();
            return celsius.HasValue
                ? new HardwareTelemetrySnapshot { Source = Name, DeviceKind = HardwareDeviceKind.Cpu, DeviceName = "CPU", TemperatureCelsius = celsius }
                : null;
        }

        /// <summary>
        /// Parses <c>typeperf -sc 1</c> CSV output (values in Kelvin) and returns the hottest zone in Celsius.
        /// </summary>
        public static double? ParseTypeperfCsv(string output)
        {
            if (string.IsNullOrWhiteSpace(output))
            {
                return null;
            }

            double? hottest = null;
            foreach (string rawLine in output.Split('\n'))
            {
                string line = rawLine.Trim();
                if (!line.StartsWith("\"", StringComparison.Ordinal) || line.StartsWith("\"(PDH-CSV", StringComparison.Ordinal))
                {
                    continue;
                }

                string[] fields = line.Split(',');
                for (int i = 1; i < fields.Length; i++)
                {
                    string field = fields[i].Trim().Trim('"');
                    if (double.TryParse(field, NumberStyles.Float, CultureInfo.InvariantCulture, out double kelvin) && kelvin > 200 && kelvin < 450)
                    {
                        double celsius = Math.Round(kelvin - 273.15, 1);
                        if (!hottest.HasValue || celsius > hottest.Value)
                        {
                            hottest = celsius;
                        }
                    }
                }
            }

            return hottest;
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }

        private static double? Query()
        {
            var result = CommandRunner.Run("typeperf", Counter + " -sc 1", 8000);
            return result != null && result.Value.ExitCode == 0 ? ParseTypeperfCsv(result.Value.Output) : null;
        }
    }
}
