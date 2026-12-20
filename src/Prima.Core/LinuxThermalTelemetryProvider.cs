namespace Prima.Core
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;

    /// <summary>
    /// Linux CPU temperature from sysfs, no root needed: hwmon drivers (coretemp, k10temp, zenpower, cpu_thermal, ...)
    /// first, then <c>/sys/class/thermal/thermal_zone*</c>. Reports the hottest CPU sensor.
    /// </summary>
    public sealed class LinuxThermalTelemetryProvider : IHardwareTelemetryProvider
    {
        private static readonly string[] CpuHwmonDrivers =
        {
            "coretemp", "k10temp", "zenpower", "cpu_thermal", "soc_thermal", "cpu-thermal", "apple_smc", "thinkpad", "acpitz"
        };

        private static readonly string[] CpuZoneTypes =
        {
            "x86_pkg_temp", "cpu", "soc", "tcpu", "acpitz", "coretemp"
        };

        private readonly string _sysRoot;
        private readonly List<string> _sensorFiles;
        private readonly string _sourceDescription;

        /// <summary>
        /// Initializes a new instance of the <see cref="LinuxThermalTelemetryProvider"/> class.
        /// </summary>
        /// <param name="sysRoot">Root of the sysfs tree (tests pass a fake tree); defaults to <c>/sys</c>.</param>
        public LinuxThermalTelemetryProvider(string sysRoot = "/sys")
        {
            _sysRoot = sysRoot;
            (_sensorFiles, _sourceDescription) = Discover();
        }

        /// <inheritdoc />
        public string Name => "linux " + _sourceDescription;

        /// <inheritdoc />
        public HardwareDeviceKind DeviceKind => HardwareDeviceKind.Cpu;

        /// <inheritdoc />
        public bool IsAvailable => _sensorFiles.Count > 0;

        /// <inheritdoc />
        public HardwareTelemetrySnapshot? Read()
        {
            double? hottest = null;
            foreach (string file in _sensorFiles)
            {
                double? value = ReadMilliCelsius(file);
                if (value.HasValue && value.Value > -50 && value.Value < 150 && (!hottest.HasValue || value.Value > hottest.Value))
                {
                    hottest = value;
                }
            }

            if (!hottest.HasValue)
            {
                return null;
            }

            return new HardwareTelemetrySnapshot
            {
                Source = Name,
                DeviceKind = HardwareDeviceKind.Cpu,
                DeviceName = "CPU",
                TemperatureCelsius = Math.Round(hottest.Value, 1, MidpointRounding.AwayFromZero)
            };
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }

        private (List<string> Files, string Description) Discover()
        {
            List<string> files = new List<string>();
            try
            {
                string hwmonRoot = Path.Combine(_sysRoot, "class", "hwmon");
                if (Directory.Exists(hwmonRoot))
                {
                    foreach (string driver in CpuHwmonDrivers)
                    {
                        foreach (string hwmon in Directory.GetDirectories(hwmonRoot).OrderBy(d => d, StringComparer.Ordinal))
                        {
                            string name = ReadText(Path.Combine(hwmon, "name"));
                            if (!string.Equals(name, driver, StringComparison.OrdinalIgnoreCase))
                            {
                                continue;
                            }

                            files.AddRange(Directory.GetFiles(hwmon, "temp*_input").OrderBy(f => f, StringComparer.Ordinal));
                        }

                        if (files.Count > 0)
                        {
                            return (files, "hwmon/" + driver);
                        }
                    }
                }

                string thermalRoot = Path.Combine(_sysRoot, "class", "thermal");
                if (Directory.Exists(thermalRoot))
                {
                    foreach (string zoneType in CpuZoneTypes)
                    {
                        foreach (string zone in Directory.GetDirectories(thermalRoot, "thermal_zone*").OrderBy(d => d, StringComparer.Ordinal))
                        {
                            string type = ReadText(Path.Combine(zone, "type"));
                            string temp = Path.Combine(zone, "temp");
                            if (type.StartsWith(zoneType, StringComparison.OrdinalIgnoreCase) && File.Exists(temp))
                            {
                                files.Add(temp);
                            }
                        }

                        if (files.Count > 0)
                        {
                            return (files, "thermal_zone/" + zoneType);
                        }
                    }

                    // Last resort: any thermal zone that reads a plausible value.
                    foreach (string zone in Directory.GetDirectories(thermalRoot, "thermal_zone*").OrderBy(d => d, StringComparer.Ordinal))
                    {
                        string temp = Path.Combine(zone, "temp");
                        if (ReadMilliCelsius(temp).HasValue)
                        {
                            files.Add(temp);
                        }
                    }

                    if (files.Count > 0)
                    {
                        return (files, "thermal_zone");
                    }
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Sensors are optional.
            }

            return (files, "sysfs");
        }

        private static string ReadText(string path)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllText(path).Trim() : string.Empty;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return string.Empty;
            }
        }

        private static double? ReadMilliCelsius(string path)
        {
            string text = ReadText(path);
            if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long milli))
            {
                return milli / 1000.0;
            }

            return null;
        }
    }
}
