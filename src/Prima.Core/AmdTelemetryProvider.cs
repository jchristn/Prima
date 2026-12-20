namespace Prima.Core
{
    using System;
    using System.Globalization;
    using System.Runtime.InteropServices;
    using System.Text.Json;

    /// <summary>
    /// AMD GPU telemetry via <c>amd-smi</c> (ROCm 6+) or, failing that, <c>rocm-smi</c>. Reads temperature,
    /// power, utilization and VRAM. Both tools are optional; the provider is unavailable when neither is installed.
    /// </summary>
    public sealed class AmdTelemetryProvider : IHardwareTelemetryProvider
    {
        private readonly int _gpuIndex;
        private readonly string? _tool;

        /// <summary>
        /// Initializes a new instance of the <see cref="AmdTelemetryProvider"/> class.
        /// </summary>
        /// <param name="gpuIndex">GPU index to read.</param>
        public AmdTelemetryProvider(int gpuIndex = 0)
        {
            _gpuIndex = gpuIndex;
            if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                return;
            }

            if (Probe("amd-smi", "version"))
            {
                _tool = "amd-smi";
            }
            else if (Probe("rocm-smi", "--version"))
            {
                _tool = "rocm-smi";
            }
        }

        /// <inheritdoc />
        public string Name => _tool ?? "amd-smi";

        /// <inheritdoc />
        public HardwareDeviceKind DeviceKind => HardwareDeviceKind.AmdGpu;

        /// <inheritdoc />
        public bool IsAvailable => _tool != null;

        /// <inheritdoc />
        public HardwareTelemetrySnapshot? Read()
        {
            if (_tool == "amd-smi")
            {
                var result = CommandRunner.Run("amd-smi", $"metric -g {_gpuIndex} --json");
                return result != null && result.Value.ExitCode == 0 ? ParseAmdSmiJson(result.Value.Output) : null;
            }

            if (_tool == "rocm-smi")
            {
                var result = CommandRunner.Run("rocm-smi", $"-d {_gpuIndex} --showtemp --showpower --showuse --showmeminfo vram --json");
                return result != null && result.Value.ExitCode == 0 ? ParseRocmSmiJson(result.Value.Output) : null;
            }

            return null;
        }

        /// <summary>
        /// Parses <c>amd-smi metric --json</c> output (an array of per-GPU objects, or a single object).
        /// Values may be plain numbers or <c>{"value": n, "unit": "C"}</c> objects depending on the version.
        /// </summary>
        public static HardwareTelemetrySnapshot? ParseAmdSmiJson(string json)
        {
            try
            {
                using JsonDocument document = JsonDocument.Parse(json);
                JsonElement gpu = document.RootElement;
                if (gpu.ValueKind == JsonValueKind.Array)
                {
                    if (gpu.GetArrayLength() == 0)
                    {
                        return null;
                    }

                    gpu = gpu[0];
                }

                if (gpu.ValueKind != JsonValueKind.Object)
                {
                    return null;
                }

                HardwareTelemetrySnapshot snapshot = new HardwareTelemetrySnapshot { Source = "amd-smi", DeviceKind = HardwareDeviceKind.AmdGpu };
                if (gpu.TryGetProperty("temperature", out JsonElement temperature))
                {
                    snapshot.TemperatureCelsius = Number(temperature, "edge") ?? Number(temperature, "hotspot") ?? Number(temperature, "junction");
                }

                if (gpu.TryGetProperty("power", out JsonElement power))
                {
                    snapshot.PowerWatts = Number(power, "socket_power") ?? Number(power, "average_socket_power") ?? Number(power, "current_socket_power");
                }

                if (gpu.TryGetProperty("usage", out JsonElement usage))
                {
                    snapshot.UtilizationPercent = Number(usage, "gfx_activity") ?? Number(usage, "gfx_usage");
                }

                JsonElement memory;
                if (gpu.TryGetProperty("mem_usage", out memory) || gpu.TryGetProperty("memory_usage", out memory))
                {
                    double? total = Number(memory, "total_vram");
                    double? used = Number(memory, "used_vram");
                    snapshot.MemoryTotalMb = total.HasValue ? (long)total.Value : null;
                    snapshot.MemoryUsedMb = used.HasValue ? (long)used.Value : null;
                }

                return snapshot.TemperatureCelsius.HasValue || snapshot.PowerWatts.HasValue ? snapshot : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>
        /// Parses <c>rocm-smi --json</c> output: <c>{"card0": {"Temperature (Sensor edge) (C)": "45.0", ...}}</c>.
        /// </summary>
        public static HardwareTelemetrySnapshot? ParseRocmSmiJson(string json)
        {
            try
            {
                using JsonDocument document = JsonDocument.Parse(json);
                foreach (JsonProperty card in document.RootElement.EnumerateObject())
                {
                    if (!card.Name.StartsWith("card", StringComparison.OrdinalIgnoreCase) || card.Value.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    HardwareTelemetrySnapshot snapshot = new HardwareTelemetrySnapshot { Source = "rocm-smi", DeviceKind = HardwareDeviceKind.AmdGpu };
                    double? anyTemperature = null;
                    double? vramTotal = null;
                    double? vramUsed = null;
                    foreach (JsonProperty field in card.Value.EnumerateObject())
                    {
                        double? value = Parse(field.Value);
                        if (!value.HasValue)
                        {
                            continue;
                        }

                        string key = field.Name;
                        if (key.StartsWith("Temperature", StringComparison.OrdinalIgnoreCase))
                        {
                            if (key.IndexOf("edge", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                snapshot.TemperatureCelsius = value;
                            }
                            else
                            {
                                anyTemperature ??= value;
                            }
                        }
                        else if (key.IndexOf("Power", StringComparison.OrdinalIgnoreCase) >= 0 && key.IndexOf("(W)", StringComparison.Ordinal) >= 0)
                        {
                            snapshot.PowerWatts ??= value;
                        }
                        else if (key.StartsWith("GPU use", StringComparison.OrdinalIgnoreCase))
                        {
                            snapshot.UtilizationPercent = value;
                        }
                        else if (key.IndexOf("VRAM Total Used Memory", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            vramUsed = value;
                        }
                        else if (key.IndexOf("VRAM Total Memory", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            vramTotal = value;
                        }
                    }

                    snapshot.TemperatureCelsius ??= anyTemperature;
                    if (vramTotal.HasValue)
                    {
                        snapshot.MemoryTotalMb = (long)(vramTotal.Value / (1024 * 1024));
                    }

                    if (vramUsed.HasValue)
                    {
                        snapshot.MemoryUsedMb = (long)(vramUsed.Value / (1024 * 1024));
                    }

                    return snapshot.TemperatureCelsius.HasValue || snapshot.PowerWatts.HasValue ? snapshot : null;
                }

                return null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }

        private static bool Probe(string tool, string arguments)
        {
            var result = CommandRunner.Run(tool, arguments, 5000);
            return result != null && result.Value.ExitCode == 0;
        }

        private static double? Number(JsonElement parent, string name)
        {
            if (parent.ValueKind != JsonValueKind.Object || !parent.TryGetProperty(name, out JsonElement element))
            {
                return null;
            }

            if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty("value", out JsonElement value))
            {
                return Parse(value);
            }

            return Parse(element);
        }

        private static double? Parse(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Number)
            {
                return element.GetDouble();
            }

            if (element.ValueKind == JsonValueKind.String)
            {
                string text = element.GetString() ?? string.Empty;
                int end = 0;
                while (end < text.Length && (char.IsDigit(text[end]) || text[end] == '.' || text[end] == '-'))
                {
                    end++;
                }

                if (end > 0 && double.TryParse(text.Substring(0, end), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed))
                {
                    return parsed;
                }
            }

            return null;
        }
    }
}
