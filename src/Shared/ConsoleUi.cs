namespace Prima.Cli
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Reflection;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Text.RegularExpressions;

    /// <summary>
    /// Process exit codes shared by every Prima command-line tool.
    /// </summary>
    internal static class ExitCodes
    {
        /// <summary>Completed successfully.</summary>
        public const int Success = 0;

        /// <summary>The operation started but failed (training, loading, generation error).</summary>
        public const int Failure = 1;

        /// <summary>Invalid command line: missing or unknown arguments, bad values.</summary>
        public const int Usage = 2;

        /// <summary>An input file or directory (model, metadata, data) does not exist or is empty.</summary>
        public const int NotFound = 3;

        /// <summary>The requested device could not be initialized (e.g. --device=gpu with no usable GPU).</summary>
        public const int Device = 4;

        /// <summary>A safety check refused to start the run.</summary>
        public const int Safety = 5;

        /// <summary>The hardware safety governor stopped the run (shutdown temperature or too long paused); a checkpoint and the partial model were saved.</summary>
        public const int SafetyStop = Prima.Core.ThermalExitCodes.ThermalShutdown;

        /// <summary>Cancelled with Ctrl-C (128 + SIGINT).</summary>
        public const int Cancelled = 130;

        /// <summary>Lines suitable for the "Exit codes" help section.</summary>
        public static readonly (string Code, string Meaning)[] Descriptions =
        {
            ("0", "success"),
            ("1", "run failed (training, loading or generation error)"),
            ("2", "usage error (unknown option, missing argument, bad value)"),
            ("3", "input not found (model, metadata or data directory)"),
            ("4", "device unavailable (e.g. --device=gpu with no usable GPU)"),
            ("5", "refused by a safety check"),
            ("75", "stopped by the hardware safety governor (too hot); checkpoint and partial model saved"),
            ("130", "cancelled with Ctrl-C"),
        };
    }

    /// <summary>
    /// A command-line error carrying an exit code and an optional actionable hint.
    /// </summary>
    internal sealed class CliException : Exception
    {
        public CliException(int exitCode, string message, string? hint = null)
            : base(message)
        {
            ExitCode = exitCode;
            Hint = hint;
        }

        public int ExitCode { get; }

        public string? Hint { get; }
    }

    /// <summary>
    /// Terminal output helpers: color that degrades gracefully, aligned sections, a single live status line.
    /// Color is disabled when NO_COLOR is set, --no-color is passed, TERM=dumb, or the stream is redirected.
    /// FORCE_COLOR=1 forces color on.
    /// </summary>
    internal static class Ui
    {
        private static readonly object Sync = new object();
        private static readonly Regex AnsiPattern = new Regex("\u001b\\[[0-9;]*[A-Za-z]", RegexOptions.Compiled);
        private static int _liveLength;
        private static bool _initialized;

        /// <summary>Whether ANSI styling is written to stdout.</summary>
        public static bool ColorOut { get; private set; }

        /// <summary>Whether ANSI styling is written to stderr.</summary>
        public static bool ColorErr { get; private set; }

        /// <summary>Whether stdout is an interactive terminal (live progress lines are allowed).</summary>
        public static bool Interactive { get; private set; }

        /// <summary>Whether Unicode glyphs can be printed.</summary>
        public static bool Unicode { get; private set; }

        /// <summary>When true, only essential results and errors are printed.</summary>
        public static bool Quiet { get; set; }

        public static string Check => Unicode ? "✓" : "+";

        public static string Cross => Unicode ? "✗" : "x";

        public static string WarnGlyph => Unicode ? "!" : "!";

        public static string Dot => Unicode ? "·" : "-";

        public static string Arrow => Unicode ? "→" : "->";

        public static string Down => Unicode ? "▼" : "v";

        public static string Up => Unicode ? "▲" : "^";

        /// <summary>
        /// Detects terminal capabilities. Call once, before any output.
        /// </summary>
        public static void Initialize(string[] args)
        {
            if (_initialized)
            {
                return;
            }

            _initialized = true;

            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

            bool noColorFlag = args.Any(a => a.Equals("--no-color", StringComparison.OrdinalIgnoreCase));
            string? noColorEnv = Environment.GetEnvironmentVariable("NO_COLOR");
            string? forceColorEnv = Environment.GetEnvironmentVariable("FORCE_COLOR");
            string? term = Environment.GetEnvironmentVariable("TERM");

            bool forceColor = !string.IsNullOrEmpty(forceColorEnv) && forceColorEnv != "0" && forceColorEnv != "false";
            bool colorAllowed = !noColorFlag
                && string.IsNullOrEmpty(noColorEnv)
                && !string.Equals(term, "dumb", StringComparison.OrdinalIgnoreCase);

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                if (!Console.IsOutputRedirected || !Console.IsErrorRedirected)
                {
                    try
                    {
                        Console.OutputEncoding = new UTF8Encoding(false);
                    }
                    catch
                    {
                        // Leave the console encoding unchanged.
                    }
                }

                if (colorAllowed && !WindowsConsole.TryEnableVirtualTerminal())
                {
                    colorAllowed = forceColor;
                }
            }

            Interactive = !Console.IsOutputRedirected && !string.Equals(term, "dumb", StringComparison.OrdinalIgnoreCase);
            ColorOut = (colorAllowed && !Console.IsOutputRedirected) || (forceColor && !noColorFlag && string.IsNullOrEmpty(noColorEnv));
            ColorErr = (colorAllowed && !Console.IsErrorRedirected) || (forceColor && !noColorFlag && string.IsNullOrEmpty(noColorEnv));

            string encodingName = Console.OutputEncoding.WebName;
            Unicode = encodingName.Equals("utf-8", StringComparison.OrdinalIgnoreCase)
                || encodingName.StartsWith("utf-16", StringComparison.OrdinalIgnoreCase);
        }

        // ----- Styling -----------------------------------------------------------------

        public static string Bold(string text) => Sgr("1", text, ColorOut);

        public static string Dim(string text) => Sgr("2", text, ColorOut);

        public static string Red(string text) => Sgr("31", text, ColorOut);

        public static string Green(string text) => Sgr("32", text, ColorOut);

        public static string Yellow(string text) => Sgr("33", text, ColorOut);

        public static string Blue(string text) => Sgr("34", text, ColorOut);

        public static string Magenta(string text) => Sgr("35", text, ColorOut);

        public static string Cyan(string text) => Sgr("36", text, ColorOut);

        public static string Accent(string text) => Sgr("1;36", text, ColorOut);

        private static string Sgr(string code, string text, bool enabled)
        {
            if (!enabled || string.IsNullOrEmpty(text))
            {
                return text;
            }

            return "\u001b[" + code + "m" + text + "\u001b[0m";
        }

        /// <summary>Length of the text as displayed (ANSI escapes removed).</summary>
        public static int VisibleLength(string text) => AnsiPattern.Replace(text, string.Empty).Length;

        public static string StripAnsi(string text) => AnsiPattern.Replace(text, string.Empty);

        /// <summary>Terminal width, or a sensible default when unknown.</summary>
        public static int Width
        {
            get
            {
                try
                {
                    int width = Console.IsOutputRedirected ? 0 : Console.WindowWidth;
                    return width >= 40 ? width : 100;
                }
                catch
                {
                    return 100;
                }
            }
        }

        // ----- Output ------------------------------------------------------------------

        /// <summary>Writes a line to stdout (suppressed in quiet mode).</summary>
        public static void Line(string text = "")
        {
            if (Quiet)
            {
                return;
            }

            lock (Sync)
            {
                ClearLiveUnlocked();
                Console.Out.WriteLine(text);
            }
        }

        /// <summary>Writes a line to stdout even in quiet mode (essential results).</summary>
        public static void Result(string text)
        {
            lock (Sync)
            {
                ClearLiveUnlocked();
                Console.Out.WriteLine(text);
            }
        }

        /// <summary>Writes raw text to stdout without a newline (suppressed in quiet mode).</summary>
        public static void Write(string text)
        {
            if (Quiet)
            {
                return;
            }

            lock (Sync)
            {
                ClearLiveUnlocked();
                Console.Out.Write(text);
            }
        }

        /// <summary>The one-line tool header shown at the top of every command.</summary>
        public static void Banner(string tool, string tagline)
        {
            if (Quiet)
            {
                return;
            }

            string version = Versions.Tool;
            Line($"{Accent("Prima")} {Bold(tool)} {Dim("v" + version)}  {Dim(Dot)}  {Dim(tagline)}");
            Line();
        }

        /// <summary>A bold section heading.</summary>
        public static void Section(string title)
        {
            Line(Bold(title));
        }

        /// <summary>Aligned "key   value" rows, indented under a section heading.</summary>
        public static void KeyValues(IEnumerable<(string Key, string Value)> rows, int indent = 2)
        {
            List<(string Key, string Value)> list = rows.Where(r => r.Value != null).ToList();
            if (list.Count == 0)
            {
                return;
            }

            int keyWidth = list.Max(r => r.Key.Length);
            string pad = new string(' ', indent);
            foreach ((string key, string value) in list)
            {
                Line($"{pad}{Dim(key.PadRight(keyWidth))}   {value}");
            }
        }

        /// <summary>Section heading followed by aligned rows and a blank line.</summary>
        public static void Block(string title, IEnumerable<(string Key, string Value)> rows)
        {
            Section(title);
            KeyValues(rows);
            Line();
        }

        public static void Success(string message) => Line($"{Green(Check)} {Bold(message)}");

        public static void Step(string message) => Line($"{Dim(Arrow)} {message}");

        /// <summary>Warning to stderr (shown even in quiet mode).</summary>
        public static void Warning(string message, string? hint = null)
        {
            lock (Sync)
            {
                ClearLiveUnlocked();
                Console.Error.WriteLine($"{SgrErr("1;33", "warning:")} {message}");
                if (!string.IsNullOrEmpty(hint))
                {
                    Console.Error.WriteLine($"  {SgrErr("2", "hint:")} {hint}");
                }
            }
        }

        /// <summary>Error to stderr with an optional actionable hint.</summary>
        public static void Error(string message, string? hint = null)
        {
            lock (Sync)
            {
                ClearLiveUnlocked();
                Console.Error.WriteLine($"{SgrErr("1;31", "error:")} {message}");
                if (!string.IsNullOrEmpty(hint))
                {
                    Console.Error.WriteLine($"  {SgrErr("2", "hint:")} {hint}");
                }
            }
        }

        private static string SgrErr(string code, string text) => Sgr(code, text, ColorErr);

        /// <summary>
        /// Replaces the current live status line (interactive terminals only; ignored otherwise).
        /// </summary>
        public static void Live(string text)
        {
            if (Quiet || !Interactive)
            {
                return;
            }

            lock (Sync)
            {
                int max = Width - 1;
                if (VisibleLength(text) > max)
                {
                    text = Truncate(text, max);
                }

                int visible = VisibleLength(text);
                Console.Out.Write("\r" + text);
                if (visible < _liveLength)
                {
                    Console.Out.Write(new string(' ', _liveLength - visible));
                    Console.Out.Write("\r" + text);
                }

                _liveLength = visible;
                Console.Out.Flush();
            }
        }

        /// <summary>Erases the live status line, if one is showing.</summary>
        public static void ClearLive()
        {
            lock (Sync)
            {
                ClearLiveUnlocked();
            }
        }

        private static void ClearLiveUnlocked()
        {
            if (_liveLength <= 0)
            {
                return;
            }

            Console.Out.Write("\r" + new string(' ', _liveLength) + "\r");
            _liveLength = 0;
        }

        private static string Truncate(string styled, int max)
        {
            // Styles are dropped when a line must be cut; correctness beats color here.
            string plain = StripAnsi(styled);
            if (plain.Length <= max)
            {
                return styled;
            }

            return plain.Substring(0, Math.Max(0, max - 1)) + (Unicode ? "…" : ".");
        }

        // ----- Formatting --------------------------------------------------------------

        public static string Duration(TimeSpan elapsed)
        {
            if (elapsed.TotalHours >= 1)
            {
                return $"{(int)elapsed.TotalHours}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
            }

            return $"{elapsed.Minutes}:{elapsed.Seconds:00}";
        }

        public static string Bytes(long bytes)
        {
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double value = bytes;
            int unit = 0;
            while (value >= 1024 && unit < units.Length - 1)
            {
                value /= 1024;
                unit++;
            }

            return unit == 0 ? $"{bytes} B" : $"{value:0.#} {units[unit]}";
        }

        public static string Count(double value)
        {
            if (value >= 1_000_000)
            {
                return $"{value / 1_000_000:0.#}M";
            }

            if (value >= 10_000)
            {
                return $"{value / 1000:0}k";
            }

            if (value >= 1000)
            {
                return $"{value / 1000:0.#}k";
            }

            return $"{value:0}";
        }

        public static string YesNo(bool value) => value ? "yes" : "no";

        /// <summary>A horizontal progress bar of the given width.</summary>
        public static string Bar(double fraction, int width)
        {
            fraction = Math.Clamp(fraction, 0, 1);
            int filled = (int)Math.Round(fraction * width);
            string done = Unicode ? new string('━', filled) : new string('#', filled);
            string rest = Unicode ? new string('─', width - filled) : new string('-', width - filled);
            return Cyan(done) + Dim(rest);
        }
    }

    /// <summary>
    /// Version strings for --version and the banner.
    /// </summary>
    internal static class Versions
    {
        public static string Tool => Clean(Assembly.GetEntryAssembly());

        public static string Core => Clean(typeof(Prima.Core.LanguageModel).Assembly);

        public static string TorchSharp => Clean(typeof(global::TorchSharp.torch).Assembly);

        public static string Runtime => RuntimeInformation.FrameworkDescription;

        private static string Clean(Assembly? assembly)
        {
            if (assembly == null)
            {
                return "0.0.0";
            }

            string? informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            string version = informational ?? assembly.GetName().Version?.ToString(3) ?? "0.0.0";
            int plus = version.IndexOf('+');
            return plus > 0 ? version.Substring(0, plus) : version;
        }
    }

    internal static class WindowsConsole
    {
        private const int StdOutputHandle = -11;
        private const int StdErrorHandle = -12;
        private const uint EnableVirtualTerminalProcessing = 0x0004;

        public static bool TryEnableVirtualTerminal()
        {
            try
            {
                bool outOk = Enable(StdOutputHandle);
                bool errOk = Enable(StdErrorHandle);
                return outOk || errOk;
            }
            catch
            {
                return false;
            }
        }

        private static bool Enable(int handleId)
        {
            IntPtr handle = GetStdHandle(handleId);
            if (handle == IntPtr.Zero || handle == new IntPtr(-1))
            {
                return false;
            }

            if (!GetConsoleMode(handle, out uint mode))
            {
                return false;
            }

            if ((mode & EnableVirtualTerminalProcessing) != 0)
            {
                return true;
            }

            return SetConsoleMode(handle, mode | EnableVirtualTerminalProcessing);
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetStdHandle(int nStdHandle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetConsoleMode(IntPtr hConsoleHandle, uint dwMode);
    }
}
