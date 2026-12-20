namespace Prima.Cli
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;

    /// <summary>
    /// A command-line option. The first long name is canonical; the rest are aliases.
    /// </summary>
    internal sealed class CliOption
    {
        public CliOption(string group, string names, string? valueName, string description, string? defaultValue = null, string[]? choices = null)
        {
            Group = group;
            Names = names.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
            ValueName = valueName;
            Description = description;
            Default = defaultValue;
            Choices = choices;
        }

        public string Group { get; }

        public string[] Names { get; }

        /// <summary>Placeholder for the value (e.g. "n"), or null for a switch.</summary>
        public string? ValueName { get; }

        public string Description { get; }

        public string? Default { get; }

        /// <summary>Accepted values (case-insensitive), or null for free-form.</summary>
        public string[]? Choices { get; }

        public string Canonical => Names.First(n => n.StartsWith("--", StringComparison.Ordinal));

        public bool IsSwitch => ValueName == null;
    }

    /// <summary>
    /// The full command-line contract for one tool: used both to parse and to render --help.
    /// </summary>
    internal sealed class CliSpec
    {
        public CliSpec(string tool, string title, string tagline)
        {
            Tool = tool;
            Title = title;
            Tagline = tagline;
        }

        /// <summary>Executable name, e.g. "Prima.Training".</summary>
        public string Tool { get; }

        /// <summary>Short title for the banner, e.g. "Training".</summary>
        public string Title { get; }

        public string Tagline { get; }

        public List<string> UsageLines { get; } = new List<string>();

        public List<(string Name, string Description)> Positionals { get; } = new List<(string, string)>();

        public List<CliOption> Options { get; } = new List<CliOption>();

        public List<(string Description, string Command)> Examples { get; } = new List<(string, string)>();

        public List<string> Notes { get; } = new List<string>();

        public CliSpec Add(string group, string names, string? valueName, string description, string? defaultValue = null, string[]? choices = null)
        {
            Options.Add(new CliOption(group, names, valueName, description, defaultValue, choices));
            return this;
        }

        public CliOption? Find(string name)
        {
            return Options.FirstOrDefault(o => o.Names.Any(n => n.Equals(name, StringComparison.OrdinalIgnoreCase)));
        }

        /// <summary>Adds the options every Prima CLI shares (hardware + general).</summary>
        public CliSpec AddCommonOptions(string deviceInfoVerb)
        {
            Add(Groups.Hardware, "--device", "type", "Where to run: auto uses a GPU when one is usable (NVIDIA CUDA, then Apple Metal), else the CPU; gpu requires one; cuda or mps (alias metal) require that backend; cpu", "auto", new[] { "auto", "gpu", "cuda", "mps", "metal", "cpu" });
            Add(Groups.Hardware, "--device-info", null, $"Show detected hardware and the device {deviceInfoVerb} would use, then exit");
            Add(Groups.General, "-h|--help|-?", null, "Show this help and exit");
            Add(Groups.General, "-V|--version", null, "Show version information and exit");
            Add(Groups.General, "-q|--quiet", null, "Print only results and errors (for scripts)");
            Add(Groups.General, "-y|--yes", null, "Assume yes for confirmation prompts");
            Add(Groups.General, "--no-color", null, "Disable color (the NO_COLOR variable is also honored)");
            return this;
        }

        public ParsedArgs Parse(string[] args)
        {
            ParsedArgs parsed = new ParsedArgs(this);
            bool onlyPositionals = false;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];

                if (onlyPositionals)
                {
                    parsed.AddPositional(arg);
                    continue;
                }

                if (arg == "--")
                {
                    onlyPositionals = true;
                    continue;
                }

                bool looksLikeOption = arg.Length > 1 && arg[0] == '-';

                // Compatibility: older versions read positionals strictly by index, so a value such as a
                // prompt beginning with "-" still counts as a positional when it sits in a positional slot.
                bool inLegacyPositionalSlot = i == parsed.Positionals.Count && parsed.Positionals.Count < Positionals.Count;
                if (looksLikeOption && inLegacyPositionalSlot && !arg.StartsWith("--", StringComparison.Ordinal) && Find(SplitName(arg)) == null)
                {
                    looksLikeOption = false;
                }

                if (!looksLikeOption)
                {
                    parsed.AddPositional(arg);
                    continue;
                }

                string name = SplitName(arg);
                string? inlineValue = arg.Length > name.Length ? arg.Substring(name.Length + 1) : null;

                CliOption? option = Find(name);
                if (option == null)
                {
                    string? suggestion = Suggest(name);
                    throw new CliException(
                        ExitCodes.Usage,
                        $"Unknown option '{name}'.",
                        suggestion != null ? $"Did you mean '{suggestion}'? Run '{Tool} --help' for all options." : $"Run '{Tool} --help' for all options.");
                }

                if (option.IsSwitch)
                {
                    if (inlineValue != null)
                    {
                        throw new CliException(ExitCodes.Usage, $"Option '{option.Canonical}' does not take a value.", $"Use '{option.Canonical}' on its own.");
                    }

                    parsed.Set(option, string.Empty);
                    continue;
                }

                string? value = inlineValue;
                if (value == null)
                {
                    if (i + 1 >= args.Length)
                    {
                        throw new CliException(ExitCodes.Usage, $"Option '{option.Canonical}' needs a value.", $"Example: {option.Canonical}={ExampleValue(option)}");
                    }

                    value = args[++i];
                }

                if (option.Choices != null && !option.Choices.Any(c => c.Equals(value, StringComparison.OrdinalIgnoreCase)))
                {
                    throw new CliException(
                        ExitCodes.Usage,
                        $"Invalid value '{value}' for {option.Canonical}.",
                        $"Use one of: {string.Join(", ", option.Choices)}.");
                }

                parsed.Set(option, value);
            }

            return parsed;
        }

        private static string SplitName(string arg)
        {
            int eq = arg.IndexOf('=');
            return eq > 0 ? arg.Substring(0, eq) : arg;
        }

        private static string ExampleValue(CliOption option)
        {
            if (option.Choices != null)
            {
                return option.Choices[0];
            }

            return option.Default ?? "<" + option.ValueName + ">";
        }

        private string? Suggest(string name)
        {
            string target = name.TrimStart('-').ToLowerInvariant();
            string? best = null;
            int bestScore = int.MaxValue;
            foreach (CliOption option in Options)
            {
                foreach (string candidate in option.Names.Where(n => n.StartsWith("--", StringComparison.Ordinal)))
                {
                    string bare = candidate.Substring(2);
                    int score = Levenshtein(target, bare);
                    if (bare.StartsWith(target, StringComparison.Ordinal) || target.StartsWith(bare, StringComparison.Ordinal))
                    {
                        score = Math.Min(score, 1);
                    }

                    if (score < bestScore)
                    {
                        bestScore = score;
                        best = option.Canonical;
                    }
                }
            }

            return bestScore <= Math.Max(2, target.Length / 3) ? best : null;
        }

        private static int Levenshtein(string a, string b)
        {
            int[,] d = new int[a.Length + 1, b.Length + 1];
            for (int i = 0; i <= a.Length; i++)
            {
                d[i, 0] = i;
            }

            for (int j = 0; j <= b.Length; j++)
            {
                d[0, j] = j;
            }

            for (int i = 1; i <= a.Length; i++)
            {
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                }
            }

            return d[a.Length, b.Length];
        }

        // ----- Help --------------------------------------------------------------------

        /// <summary>Prints the short usage block (used when required arguments are missing).</summary>
        public void PrintShortUsage()
        {
            Console.Error.WriteLine("Usage:");
            foreach (string line in UsageLines)
            {
                Console.Error.WriteLine($"  {line}");
            }

            Console.Error.WriteLine();
            Console.Error.WriteLine($"Run '{Tool} --help' for options and examples.");
        }

        /// <summary>Prints the full help text to stdout.</summary>
        public void PrintHelp()
        {
            Ui.Line($"{Ui.Accent("Prima")} {Ui.Bold(Title)} {Ui.Dim("v" + Versions.Tool)}  {Ui.Dim(Ui.Dot)}  {Tagline}");
            Ui.Line();

            Ui.Section("Usage");
            foreach (string line in UsageLines)
            {
                Ui.Line($"  {line}");
            }

            Ui.Line();

            List<(string Label, string Description)> rows = new List<(string, string)>();
            foreach ((string pname, string pdesc) in Positionals)
            {
                rows.Add(($"<{pname}>", pdesc));
            }

            Dictionary<CliOption, string> labels = Options.ToDictionary(o => o, Label);
            int labelWidth = Math.Min(32, Math.Max(
                rows.Count > 0 ? rows.Max(r => r.Label.Length) : 0,
                labels.Values.Max(l => l.Length)));

            if (Positionals.Count > 0)
            {
                Ui.Section("Arguments");
                foreach ((string label, string description) in rows)
                {
                    PrintRow(label, description, labelWidth);
                }

                Ui.Line();
            }

            foreach (string group in Groups.Order)
            {
                List<CliOption> inGroup = Options.Where(o => o.Group == group).ToList();
                if (inGroup.Count == 0)
                {
                    continue;
                }

                Ui.Section(group);
                foreach (CliOption option in inGroup)
                {
                    string description = option.Description;
                    List<string> extras = new List<string>();
                    if (option.Choices != null && !description.Contains(option.Choices[0], StringComparison.OrdinalIgnoreCase))
                    {
                        extras.Add(string.Join("|", option.Choices));
                    }

                    if (option.Default != null)
                    {
                        extras.Add("default: " + option.Default);
                    }

                    string[] aliases = option.Names.Where(n => n.StartsWith("--", StringComparison.Ordinal) && n != option.Canonical).ToArray();
                    if (aliases.Length > 0)
                    {
                        extras.Add("alias: " + string.Join(", ", aliases));
                    }

                    if (extras.Count > 0)
                    {
                        description += " " + Ui.Dim(("[" + string.Join("; ", extras) + "]").Replace(' ', '\u00a0'));
                    }

                    PrintRow(labels[option], description, labelWidth);
                }

                Ui.Line();
            }

            if (Examples.Count > 0)
            {
                Ui.Section("Examples");
                foreach ((string description, string command) in Examples)
                {
                    Ui.Line($"  {Ui.Dim("# " + description)}");
                    Ui.Line($"  {Ui.Cyan(command)}");
                }

                Ui.Line();
            }

            if (Notes.Count > 0)
            {
                Ui.Section("Notes");
                foreach (string note in Notes)
                {
                    Ui.Line($"  {Ui.Dot} {note}");
                }

                Ui.Line();
            }

            Ui.Section("Exit codes");
            foreach ((string code, string meaning) in ExitCodes.Descriptions)
            {
                Ui.Line($"  {code.PadLeft(3)}  {meaning}");
            }
        }

        private static string Label(CliOption option)
        {
            string shorts = string.Join(", ", option.Names.Where(n => !n.StartsWith("--", StringComparison.Ordinal) && n != "-?"));
            string label = option.Canonical + (option.IsSwitch ? string.Empty : $"=<{option.ValueName}>");
            return shorts.Length > 0 ? shorts + ", " + label : "    " + label;
        }

        private static void PrintRow(string label, string description, int labelWidth)
        {
            string styledLabel = Ui.Green(label);
            int indent = 2 + labelWidth + 2;
            int available = Math.Max(30, Math.Min(Ui.Width, 120) - indent - 1);
            List<string> lines = Wrap(description, available);
            string pad = new string(' ', indent);

            if (label.Length > labelWidth)
            {
                Ui.Line($"  {styledLabel}");
                lines.ForEach(l => Ui.Line(pad + l));
                return;
            }

            Ui.Line($"  {styledLabel}{new string(' ', labelWidth - label.Length)}  {lines[0]}");
            foreach (string line in lines.Skip(1))
            {
                Ui.Line(pad + line);
            }
        }

        /// <summary>Word-wraps text that may contain ANSI styling, measuring visible width only.</summary>
        private static List<string> Wrap(string text, int width)
        {
            List<string> lines = new List<string>();
            string current = string.Empty;
            int currentLength = 0;
            foreach (string word in text.Split(' '))
            {
                int length = Ui.VisibleLength(word);
                if (currentLength > 0 && currentLength + 1 + length > width)
                {
                    lines.Add(current);
                    current = string.Empty;
                    currentLength = 0;
                }

                current += (currentLength > 0 ? " " : string.Empty) + word;
                currentLength += (currentLength > 0 ? 1 : 0) + length;
            }

            lines.Add(current);
            return lines.ConvertAll(l => l.Replace('\u00a0', ' '));
        }
    }

    /// <summary>Option group headings, in display order.</summary>
    internal static class Groups
    {
        public const string Model = "Model";
        public const string Tokenizer = "Tokenizer";
        public const string Generation = "Generation";
        public const string Training = "Training";
        public const string Data = "JSONL data";
        public const string Hardware = "Hardware";
        public const string Safety = "Safety";
        public const string General = "General";

        public static readonly string[] Order = { Model, Tokenizer, Generation, Training, Data, Hardware, Safety, General };
    }

    /// <summary>
    /// Parsed command line with typed, validated accessors.
    /// </summary>
    internal sealed class ParsedArgs
    {
        private readonly CliSpec _spec;
        private readonly Dictionary<string, string> _values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public ParsedArgs(CliSpec spec)
        {
            _spec = spec;
        }

        public List<string> Positionals { get; } = new List<string>();

        internal void AddPositional(string value) => Positionals.Add(value);

        internal void Set(CliOption option, string value) => _values[option.Canonical] = value;

        public bool Has(string canonical) => _values.ContainsKey(canonical);

        public string? Get(string canonical) => _values.TryGetValue(canonical, out string? value) ? value : null;

        public string GetChoice(string canonical, string fallback) => (Get(canonical) ?? fallback).ToLowerInvariant();

        public int? GetInt(string canonical, int min = int.MinValue, int max = int.MaxValue)
        {
            string? raw = Get(canonical);
            if (raw == null)
            {
                return null;
            }

            if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
            {
                throw new CliException(ExitCodes.Usage, $"{canonical} expects a whole number, got '{raw}'.", $"Example: {canonical}={Math.Max(min, 1)}");
            }

            if (value < min || value > max)
            {
                string range = max == int.MaxValue ? $"at least {min}" : $"between {min} and {max}";
                throw new CliException(ExitCodes.Usage, $"{canonical} must be {range}, got {value}.");
            }

            return value;
        }

        public float? GetFloat(string canonical, float min = float.MinValue, float max = float.MaxValue, bool exclusiveMin = false)
        {
            string? raw = Get(canonical);
            if (raw == null)
            {
                return null;
            }

            if (!float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float value) || float.IsNaN(value) || float.IsInfinity(value))
            {
                throw new CliException(ExitCodes.Usage, $"{canonical} expects a number, got '{raw}'.", "Use a decimal number such as 0.5 or 1e-3, with '.' as the decimal separator.");
            }

            if ((exclusiveMin ? value <= min : value < min) || value > max)
            {
                string lower = exclusiveMin ? $"greater than {min}" : $"at least {min}";
                string range = max == float.MaxValue ? lower : $"{lower} and at most {max}";
                throw new CliException(ExitCodes.Usage, $"{canonical} must be {range}, got {raw}.");
            }

            return value;
        }

        /// <summary>
        /// Ensures exactly the expected number of positionals were given.
        /// </summary>
        public void RequirePositionals(string? extraHint = null)
        {
            int expected = _spec.Positionals.Count;
            if (Positionals.Count > expected)
            {
                throw new CliException(
                    ExitCodes.Usage,
                    $"Unexpected argument '{Positionals[expected]}'.",
                    extraHint ?? $"{_spec.Tool} takes {expected} arguments. Run '{_spec.Tool} --help' for usage.");
            }

            if (Positionals.Count < expected)
            {
                string missing = string.Join(" ", _spec.Positionals.Skip(Positionals.Count).Select(p => $"<{p.Name}>"));
                throw new CliException(ExitCodes.Usage, $"Missing required argument{(expected - Positionals.Count > 1 ? "s" : string.Empty)}: {missing}.", $"Usage: {_spec.UsageLines[0]}");
            }
        }
    }
}
