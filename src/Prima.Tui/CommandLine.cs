namespace Prima.Tui
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Reflection;
    using System.Text;
    using Prima.Tui.Shell;
    using Prima.Tui.Text;
    using Prima.Workbench.Hosting;

    /// <summary>
    /// Reads the command line.
    /// </summary>
    public static class CommandLine
    {
        /// <summary>
        /// The version of this build.
        /// </summary>
        public static string Version
        {
            get
            {
                string version = typeof(CommandLine).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";
                int plus = version.IndexOf('+', StringComparison.Ordinal);
                return plus < 0 ? version : version.Substring(0, plus);
            }
        }

        /// <summary>
        /// Reads the arguments.
        /// </summary>
        /// <param name="args">The arguments.</param>
        /// <param name="text">The text catalog for problems.</param>
        /// <param name="problem">What is wrong with them, or null.</param>
        /// <returns>The options.</returns>
        public static TuiOptions Parse(IReadOnlyList<string> args, Localizer text, out string? problem)
        {
            ArgumentNullException.ThrowIfNull(args);
            ArgumentNullException.ThrowIfNull(text);

            TuiOptions options = new TuiOptions();
            problem = null;
            for (int i = 0; i < args.Count && problem == null; i++)
            {
                string name = args[i];
                string? value = null;
                int equals = name.IndexOf('=', StringComparison.Ordinal);
                if (name.StartsWith("--", StringComparison.Ordinal) && equals > 0)
                {
                    value = name.Substring(equals + 1);
                    name = name.Substring(0, equals);
                }

                switch (name)
                {
                    case "--help":
                    case "-h":
                    case "-?":
                        options.ShowHelp = true;
                        break;
                    case "--version":
                    case "-v":
                        options.ShowVersion = true;
                        break;
                    case "--no-splash":
                        options.ShowSplash = false;
                        break;
                    case "--ascii":
                        options.Ascii = true;
                        break;
                    case "--screen":
                    case "--data-dir":
                    case "--theme":
                    case "--lang":
                        if (value == null && i + 1 < args.Count)
                        {
                            value = args[++i];
                        }

                        problem = string.IsNullOrWhiteSpace(value) ? text.Format("cli.missing", name) : Apply(options, name, value, text);
                        break;
                    default:
                        problem = text.Format(name.StartsWith('-') ? "cli.unknown" : "cli.argument", name);
                        break;
                }
            }

            return options;
        }

        /// <summary>
        /// The help text.
        /// </summary>
        /// <param name="text">The text catalog.</param>
        /// <returns>The text.</returns>
        public static string Help(Localizer text)
        {
            ArgumentNullException.ThrowIfNull(text);
            StringBuilder help = new StringBuilder();
            void Option(string name, string description)
            {
                help.Append("  ").Append(name.PadRight(18)).AppendLine(description);
            }

            help.Append("Prima ").AppendLine(Version);
            help.AppendLine(text["splash.tagline"]).AppendLine();
            help.AppendLine(text["cli.usage"]).AppendLine("  prima [options]").AppendLine("  prima gpu [status | install | remove]   " + text["cli.gpu"]).AppendLine();
            help.AppendLine(text["cli.options"]);
            Option("--screen NAME", text["cli.screen"]);
            Option(string.Empty, string.Join(", ", ScreenNames.Take(5)) + ",");
            Option(string.Empty, string.Join(", ", ScreenNames.Skip(5)));
            Option("--data-dir PATH", text["cli.data"]);
            Option(string.Empty, WorkbenchHost.DefaultDataPath);
            Option("--theme NAME", text["cli.theme"]);
            Option("--lang CODE", text.Format("cli.lang", string.Join(", ", Localizer.AvailableLocales)));
            Option("--no-splash", text["cli.nosplash"]);
            Option("--ascii", text["cli.ascii"]);
            Option("--version, -v", text["cli.version"]);
            Option("--help, -h", text["cli.help"]);
            help.AppendLine().AppendLine(text["cli.keys"]);
            return help.ToString();
        }

        private static IReadOnlyList<string> ScreenNames
        {
            get { return ShellView.Entries.Select(entry => entry.Key).ToList(); }
        }

        private static string? Apply(TuiOptions options, string name, string value, Localizer text)
        {
            switch (name)
            {
                case "--screen":
                    options.Screen = ScreenNames.FirstOrDefault(screen => string.Equals(screen, value.Replace("-", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase));
                    return options.Screen == null ? text.Format("cli.badscreen", value, string.Join(", ", ScreenNames)) : null;
                case "--theme":
                    IReadOnlyList<string> themes = Prima.Workbench.Models.ThemePalettes.ThemeNames;
                    options.Theme = themes.FirstOrDefault(theme => string.Equals(theme, value, StringComparison.OrdinalIgnoreCase));
                    return options.Theme == null ? text.Format("cli.badtheme", value, string.Join(", ", themes)) : null;
                case "--lang":
                    if (!string.Equals(value, Localizer.PseudoLocale, StringComparison.OrdinalIgnoreCase)
                        && !Localizer.AvailableLocales.Contains(value.Split('-')[0], StringComparer.OrdinalIgnoreCase))
                    {
                        return text.Format("cli.badlang", value, string.Join(", ", Localizer.AvailableLocales));
                    }

                    options.Locale = value;
                    return null;
                default:
                    try
                    {
                        options.DataPath = Path.GetFullPath(value);
                    }
                    catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
                    {
                        return ex.Message;
                    }

                    return File.Exists(options.DataPath) ? text.Format("cli.notfolder", value) : null;
            }
        }
    }
}
