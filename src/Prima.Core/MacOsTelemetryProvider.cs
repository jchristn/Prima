namespace Prima.Core
{
    using System;
    using System.Globalization;
    using System.Runtime.InteropServices;
    using System.Text.RegularExpressions;

    /// <summary>
    /// macOS thermal pressure without root: NSProcessInfo.thermalState (via the Objective-C runtime), falling back
    /// to <c>pmset -g therm</c>. macOS does not expose die temperatures to unprivileged processes (powermetrics needs
    /// sudo), so this provider reports a <see cref="ThermalPressureLevel"/> and no temperature.
    /// </summary>
    public sealed class MacOsTelemetryProvider : IHardwareTelemetryProvider
    {
        private const string ObjcLibrary = "/usr/lib/libobjc.A.dylib";
        private const string FoundationPath = "/System/Library/Frameworks/Foundation.framework/Foundation";

        private static readonly Regex SpeedLimit = new Regex(@"CPU_Speed_Limit\s*=\s*(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex WarningLevel = new Regex(@"(?:thermal|performance) warning level\s*(?:=|:)\s*(\d+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private readonly bool _isMac;
        private readonly bool _objcAvailable;
        private readonly string? _deviceName;
        private readonly bool _appleSilicon;

        /// <summary>
        /// Initializes a new instance of the <see cref="MacOsTelemetryProvider"/> class.
        /// </summary>
        public MacOsTelemetryProvider()
        {
            _isMac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
            if (!_isMac)
            {
                return;
            }

            _appleSilicon = RuntimeInformation.ProcessArchitecture == Architecture.Arm64;
            _objcAvailable = ReadThermalStateViaObjc().HasValue;
            var brand = CommandRunner.Run("sysctl", "-n machdep.cpu.brand_string", 3000);
            if (brand != null && brand.Value.ExitCode == 0 && !string.IsNullOrWhiteSpace(brand.Value.Output))
            {
                _deviceName = brand.Value.Output.Trim();
            }
        }

        /// <inheritdoc />
        public string Name => _objcAvailable ? "macOS thermal state" : "pmset";

        /// <inheritdoc />
        public HardwareDeviceKind DeviceKind => _appleSilicon ? HardwareDeviceKind.AppleSoc : HardwareDeviceKind.Cpu;

        /// <inheritdoc />
        public bool IsAvailable => _isMac;

        /// <inheritdoc />
        public HardwareTelemetrySnapshot? Read()
        {
            if (!_isMac)
            {
                return null;
            }

            ThermalPressureLevel level = ThermalPressureLevel.Unknown;
            if (_objcAvailable)
            {
                level = ReadThermalStateViaObjc() ?? ThermalPressureLevel.Unknown;
            }

            if (level == ThermalPressureLevel.Unknown)
            {
                var result = CommandRunner.Run("pmset", "-g therm", 3000);
                if (result != null && result.Value.ExitCode == 0)
                {
                    level = ParsePmsetTherm(result.Value.Output);
                }
            }

            if (level == ThermalPressureLevel.Unknown)
            {
                return null;
            }

            return new HardwareTelemetrySnapshot
            {
                Source = Name,
                DeviceKind = DeviceKind,
                DeviceName = _deviceName,
                ThermalPressure = level
            };
        }

        /// <summary>
        /// Maps <c>pmset -g therm</c> output to a pressure level. "No thermal warning level has been recorded"
        /// means nominal; a CPU speed limit below 100% or a non-zero warning level means pressure.
        /// </summary>
        public static ThermalPressureLevel ParsePmsetTherm(string output)
        {
            if (string.IsNullOrWhiteSpace(output))
            {
                return ThermalPressureLevel.Unknown;
            }

            ThermalPressureLevel level = ThermalPressureLevel.Unknown;
            if (output.IndexOf("No thermal warning level has been recorded", StringComparison.OrdinalIgnoreCase) >= 0 ||
                output.IndexOf("No performance warning level has been recorded", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                level = ThermalPressureLevel.Nominal;
            }

            Match speed = SpeedLimit.Match(output);
            if (speed.Success && int.TryParse(speed.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int limit))
            {
                level = Max(level, limit >= 100 ? ThermalPressureLevel.Nominal
                    : limit >= 80 ? ThermalPressureLevel.Fair
                    : limit >= 50 ? ThermalPressureLevel.Serious
                    : ThermalPressureLevel.Critical);
            }

            foreach (Match warning in WarningLevel.Matches(output))
            {
                if (int.TryParse(warning.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
                {
                    level = Max(level, value <= 0 ? ThermalPressureLevel.Nominal
                        : value == 1 ? ThermalPressureLevel.Fair
                        : value == 2 ? ThermalPressureLevel.Serious
                        : ThermalPressureLevel.Critical);
                }
            }

            return level;
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }

        private static ThermalPressureLevel Max(ThermalPressureLevel a, ThermalPressureLevel b) => (int)a >= (int)b ? a : b;

        private static ThermalPressureLevel? ReadThermalStateViaObjc()
        {
            try
            {
                NativeLibrary.TryLoad(FoundationPath, out _);
                IntPtr processInfoClass = objc_getClass("NSProcessInfo");
                if (processInfoClass == IntPtr.Zero)
                {
                    return null;
                }

                IntPtr processInfo = objc_msgSend_IntPtr(processInfoClass, sel_registerName("processInfo"));
                if (processInfo == IntPtr.Zero)
                {
                    return null;
                }

                IntPtr thermalStateSelector = sel_registerName("thermalState");
                if (!respondsToSelector(processInfo, thermalStateSelector))
                {
                    return null;
                }

                long state = objc_msgSend_Long(processInfo, thermalStateSelector);
                return state switch
                {
                    0 => ThermalPressureLevel.Nominal,
                    1 => ThermalPressureLevel.Fair,
                    2 => ThermalPressureLevel.Serious,
                    3 => ThermalPressureLevel.Critical,
                    _ => (ThermalPressureLevel?)null
                };
            }
            catch (Exception ex) when (ex is DllNotFoundException || ex is EntryPointNotFoundException || ex is MarshalDirectiveException)
            {
                return null;
            }
        }

        private static bool respondsToSelector(IntPtr instance, IntPtr selector)
        {
            return objc_msgSend_Bool(instance, sel_registerName("respondsToSelector:"), selector);
        }

        [DllImport(ObjcLibrary, CharSet = CharSet.Ansi)]
        private static extern IntPtr objc_getClass(string name);

        [DllImport(ObjcLibrary, CharSet = CharSet.Ansi)]
        private static extern IntPtr sel_registerName(string name);

        [DllImport(ObjcLibrary, EntryPoint = "objc_msgSend")]
        private static extern IntPtr objc_msgSend_IntPtr(IntPtr receiver, IntPtr selector);

        [DllImport(ObjcLibrary, EntryPoint = "objc_msgSend")]
        private static extern long objc_msgSend_Long(IntPtr receiver, IntPtr selector);

        [DllImport(ObjcLibrary, EntryPoint = "objc_msgSend")]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool objc_msgSend_Bool(IntPtr receiver, IntPtr selector, IntPtr argument);
    }
}
