namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Reflection;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;
    using Prima.Tui;
    using Prima.Tui.Dialogs;
    using Prima.Tui.Hosting;
    using Prima.Tui.Shell;
    using Prima.Tui.Text;
    using Touchstone.Core;
    using TUIKit.Terminal;

    /// <summary>
    /// The terminal app: its texts, command line, window, keys and dialogs.
    /// </summary>
    public static class PrimaTuiSuites
    {
        private const string _Text = "Tui.Text";
        private const string _Shell = "Tui.Shell";

        /// <summary>
        /// Creates the suite for texts and the command line.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor TextSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: _Text,
                displayName: "Terminal App Texts and Command Line",
                cases: new List<TestCaseDescriptor>
                {
                    TuiCase.Plain(_Text, "EveryKeyExists", "Every text key in the source has an English text", () =>
                    {
                        IReadOnlyDictionary<string, string> catalog = Catalog();
                        HashSet<string> notTexts = new HashSet<string> { "models.list", "data.list", "convert.list", "tools.tokens", "tui.log" };
                        List<string> missing = SourceKeys().Where(key => !catalog.ContainsKey(key) && !notTexts.Contains(key)).ToList();
                        TestAssertion.True(missing.Count == 0, "Missing: " + string.Join(", ", missing));
                    }),

                    TuiCase.Plain(_Text, "NoKeyIsUnused", "Every English text is used", () =>
                    {
                        HashSet<string> used = SourceKeys();
                        foreach (NavEntry entry in ShellView.Entries)
                        {
                            used.Add("screen." + entry.Key);
                        }

                        List<string> unused = Catalog().Keys
                            .Where(key => !used.Contains(key)
                                && !(key.EndsWith(".help", StringComparison.Ordinal) && used.Contains(key.Substring(0, key.Length - 5)))
                                && !(key.StartsWith("welcome.", StringComparison.Ordinal) && used.Contains(key.Replace(".text", string.Empty, StringComparison.Ordinal))))
                            .ToList();
                        TestAssertion.True(unused.Count == 0, "Unused: " + string.Join(", ", unused));
                    }),

                    TuiCase.Plain(_Text, "TextsAreClean", "Texts have no long dashes, stray spaces or broken placeholders", () =>
                    {
                        foreach (KeyValuePair<string, string> pair in Catalog())
                        {
                            TestAssertion.False(pair.Value.Contains('\u2014') || pair.Value.Contains('\u2013'), pair.Key + " contains a long dash.");
                            TestAssertion.True(pair.Value.Length > 0 && pair.Value.Trim().Length == pair.Value.Length, pair.Key + " is empty or has spaces around it.");
                            _ = string.Format(System.Globalization.CultureInfo.InvariantCulture, pair.Value, 1, 2, 3, 4);
                        }
                    }),

                    TuiCase.Plain(_Text, "UnknownKeyShowsKey", "A missing text shows its key and is remembered", () =>
                    {
                        Localizer text = new Localizer("de-CH");
                        TestAssertion.Equal("Home", text["screen.home"], "An unknown language falls back to English.");
                        TestAssertion.Equal("no.such.key", text["no.such.key"], "The key stands in for the text.");
                        TestAssertion.Contains("no.such.key", text.MissingKeys, "The key is remembered.");
                        TestAssertion.True(text.Find("no.such.key") == null, "Find returns nothing.");
                    }),

                    TuiCase.Plain(_Text, "PseudoKeepsNumbers", "The test language stretches texts and keeps placeholders", () =>
                    {
                        Localizer text = new Localizer(Localizer.PseudoLocale);
                        string value = text.Format("field.range", 1, 48);
                        TestAssertion.True(value.StartsWith('[') && value.EndsWith(']') && value.Contains("1") && value.Contains("48"), "Unexpected: " + value);
                    }),

                    TuiCase.Plain(_Text, "ControlCharactersRemoved", "Escape sequences in names and output cannot reach the terminal", () =>
                    {
                        string clean = SafeText.OneLine("evil\u001b[31m\u001b]0;title\u0007 name\r\nnext\u009b1m");
                        TestAssertion.False(clean.Any(char.IsControl), "Control characters remained.");
                        TestAssertion.True(clean.Contains("name") && clean.Contains("next"), "The text itself stays: " + clean);
                    }),

                    TuiCase.Plain(_Text, "LongWordsWrap", "Wrapping never exceeds the width", () =>
                    {
                        foreach (string line in SafeText.Wrap("short " + new string('x', 95) + " 漢字漢字漢字漢字漢字漢字", 20))
                        {
                            TestAssertion.True(TUIKit.Unicode.TextFit.Width(line) <= 20, "Too wide: " + line);
                        }
                    }),

                    TuiCase.Plain(_Text, "SizesAndTimes", "Sizes and ages are short and readable", () =>
                    {
                        Localizer text = new Localizer();
                        TestAssertion.Equal("0 B", DisplayFormat.Bytes(text, 0), "Nothing.");
                        TestAssertion.Equal("1.5 KB", DisplayFormat.Bytes(text, 1536), "Kilobytes.");
                        TestAssertion.Equal("2 GB", DisplayFormat.Bytes(text, 2L << 30), "Gigabytes.");
                        TestAssertion.Equal("just now", DisplayFormat.Ago(text, DateTime.UtcNow), "Now.");
                        TestAssertion.Equal("5 min ago", DisplayFormat.Ago(text, DateTime.Now.AddMinutes(-5.1)), "Local time.");
                        TestAssertion.Equal("3 d ago", DisplayFormat.Ago(text, DateTime.UtcNow.AddDays(-3.1)), "Days.");
                    }),

                    TuiCase.Plain(_Text, "OptionsAreRead", "Options accept both spellings of a value and any case", () =>
                    {
                        TuiOptions options = CommandLine.Parse(new string[] { "--screen", "Fine-Tuning", "--theme=dark", "--no-splash", "--ascii", "--data-dir=" + Path.GetTempPath() }, new Localizer(), out string? problem);
                        TestAssertion.True(problem == null, "No problem expected: " + problem);
                        TestAssertion.Equal("finetuning", options.Screen, "Screen.");
                        TestAssertion.Equal("Dark", options.Theme, "Theme.");
                        TestAssertion.True(options.Ascii && !options.ShowSplash && options.DataPath != null, "Flags and folder.");
                    }),

                    TuiCase.Plain(_Text, "PaletteThemes", "The color palettes work in the terminal too, from Settings or the command line", () =>
                    {
                        TuiOptions options = CommandLine.Parse(new string[] { "--theme", "midnight" }, new Localizer(), out string? problem);
                        TestAssertion.True(problem == null, "A palette is a theme: " + problem);
                        TestAssertion.Equal("Midnight", options.Theme, "Its name as listed.");
                        foreach (Prima.Workbench.Models.ThemePalette palette in Prima.Workbench.Models.ThemePalettes.All)
                        {
                            TestAssertion.Equal(palette.Name.ToLowerInvariant(), Prima.Tui.Theming.ThemeFactory.Create(palette.Name, "Red", false).Name, palette.Name + " is built from the palette, not the accent.");
                        }
                    }),

                    TuiCase.Plain(_Text, "WrongOptionsAreExplained", "A wrong option names itself and what is possible", () =>
                    {
                        Problem("--bogus", "--bogus");
                        Problem("extra", "extra");
                        Problem("training", "--screen", "nowhere");
                        Problem("Light", "--theme", "pink");
                        Problem("en", "--lang", "xx");
                        Problem("--theme", "--theme");
                    }),

                    TuiCase.Plain(_Text, "HelpNamesEverything", "The help lists every option and screen in 80 columns", () =>
                    {
                        string help = CommandLine.Help(new Localizer());
                        foreach (string expected in new string[] { "--screen", "--data-dir", "--theme", "--lang", "--no-splash", "--ascii", "--version", "--help" }.Concat(ShellView.Entries.Select(entry => entry.Key)))
                        {
                            TestAssertion.True(help.Contains(expected, StringComparison.Ordinal), "The help lacks " + expected);
                        }

                        // The default data folder depends on the user name, so its length is not ours to limit.
                        List<string> wide = help.Split('\n').Where(line => line.TrimEnd().Length > 80 && !line.Contains(Prima.Workbench.Hosting.WorkbenchHost.DefaultDataPath, StringComparison.Ordinal)).ToList();
                        TestAssertion.True(wide.Count == 0, "Too wide: " + string.Join("|", wide));
                    }),

                    TuiCase.Folder(_Text, "CrashReportIsWritten", "A crash leaves a report in the data folder", (folder, token) =>
                    {
                        string? path = CrashReport.Write(folder, new InvalidOperationException("the reason"));
                        TestAssertion.True(path != null && path.StartsWith(folder, StringComparison.Ordinal) && File.ReadAllText(path).Contains("the reason"), "The report should hold the error.");
                    })
                });
        }

        /// <summary>
        /// Creates the suite for the window.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor ShellSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: _Shell,
                displayName: "Terminal App Window",
                cases: new List<TestCaseDescriptor>
                {
                    TuiCase.Plain(_Shell, "NewPathsStartOver", "A full path typed behind the suggested folder replaces it, on every system", () =>
                    {
                        TestAssertion.Equal("/", PathDialog.FindNewStart("/home/me//", false), "A slash.");
                        TestAssertion.Equal("~", PathDialog.FindNewStart("/home/me/~", false), "The home folder.");
                        TestAssertion.Equal("D:", PathDialog.FindNewStart("C:\\Users\\me\\D:", true), "A drive.");
                        TestAssertion.Equal("~", PathDialog.FindNewStart("C:\\Users\\me\\~", true), "The home folder on Windows.");
                        TestAssertion.Equal(null, PathDialog.FindNewStart("C:", true), "The first drive is the path itself.");
                        TestAssertion.Equal(null, PathDialog.FindNewStart("C:\\Users\\me\\D", true), "A folder name.");
                        TestAssertion.Equal(null, PathDialog.FindNewStart("/home/me/a:", false), "Colons are ordinary elsewhere.");
                        TestAssertion.Equal(null, PathDialog.FindNewStart("/home/me/a", false), "A name.");
                    }),

                    TuiCase.App(_Shell, "KeysOpenScreens", "Alt and a digit open each screen", (app, folder) =>
                    {
                        foreach (NavEntry entry in ShellView.Entries)
                        {
                            app.Press("alt+" + entry.Digit);
                            app.WaitUntil(() => app.Page.Key == entry.Key, "the screen " + entry.Key);
                            app.WaitUntil(() => app.Shows("› " + app.Page.Title), "the title of " + entry.Key);
                        }
                    }),

                    TuiCase.App(_Shell, "PaletteFindsScreens", "The command palette searches and opens", (app, folder) =>
                    {
                        app.Press("ctrl+k");
                        app.WaitForDialog<ListDialog>();
                        app.Type("sett");
                        app.Press("enter");
                        app.WaitUntil(() => app.Page.Key == "settings", "the settings");
                    }),

                    TuiCase.App(_Shell, "SidebarByKeyboard", "Escape leads to the menu, digits and arrows work there", (app, folder) =>
                    {
                        TestAssertion.False(app.Host.Shell.SidebarVisible, "The menu is hidden at 80 columns.");
                        app.Press("escape");
                        TestAssertion.True(app.Host.Shell.SidebarVisible && app.Host.Shell.SidebarFocused, "Escape opens the menu.");
                        app.Press("5");
                        app.WaitUntil(() => app.Page.Key == "models", "the models");
                        app.Press("escape", "down", "enter");
                        app.WaitUntil(() => app.Page.Key == "data", "the data library");
                        TestAssertion.False(app.Host.Shell.SidebarVisible, "The menu is hidden again.");
                    }),

                    TuiCase.App(_Shell, "MouseOpensScreens", "A click in the menu opens a screen", (app, folder) =>
                    {
                        string[] lines = app.Screen().Split('\n');
                        int row = Array.FindIndex(lines, line => line.Contains("7 Convert", StringComparison.Ordinal));
                        app.Backend.FeedClick(5, row);
                        app.WaitUntil(() => app.Page.Key == "conversion", "the conversion screen");
                    }, 120, 40),

                    TuiCase.App(_Shell, "TypingStaysText", "Keys such as ? and digits are text inside a field", (app, folder) =>
                    {
                        app.Open("models");
                        app.Focus("models.search");
                        app.Type("5?");
                        TestAssertion.True(app.Dialog == null && app.Page.Key == "models", "Nothing should open.");
                        TestAssertion.True(app.Shows("5?"), "The text should be in the field.");
                    }),

                    TuiCase.App(_Shell, "HelpListsKeys", "F1 lists the keys of the screen and the app", (app, folder) =>
                    {
                        app.Open("training");
                        app.Press("f1");
                        string help = app.WaitForDialog<TextDialog>().Text;
                        TestAssertion.True(help.Contains("F9", StringComparison.Ordinal) && help.Contains("Start training", StringComparison.Ordinal) && help.Contains("Ctrl+K", StringComparison.Ordinal), "Unexpected: " + help);
                        app.Press("escape");
                        TestAssertion.True(app.Dialog == null, "Escape closes it.");
                    }),

                    TuiCase.App(_Shell, "ResizeIsSafe", "The app follows the size of the terminal down to nothing", (app, folder) =>
                    {
                        foreach (NavEntry entry in ShellView.Entries)
                        {
                            app.Open(entry.Key);
                            foreach (int[] size in new int[][] { new int[] { 200, 60 }, new int[] { 60, 18 }, new int[] { 40, 10 }, new int[] { 10, 3 }, new int[] { 1, 1 }, new int[] { 80, 24 } })
                            {
                                app.Backend.Resize(size[0], size[1]);
                                app.Step();
                                app.Step();
                            }

                            TestAssertion.True(app.Shows("› " + app.Page.Title), entry.Key + " should be back.");
                        }

                        app.Backend.Resize(50, 12);
                        app.Step();
                        app.Step();
                        TestAssertion.True(app.Shows("60") && app.Shows("Make it larger"), "A small terminal says what is needed.");
                    }),

                    TuiCase.Folder(_Shell, "QuitKeysStop", "The real loop runs, and Ctrl+C ends it at once when nothing is in progress", (folder, token) =>
                    {
                        using HeadlessBackend backend = new HeadlessBackend(80, 24);
                        using TuiHost host = new TuiHost(backend, new TuiOptions { DataPath = folder, ShowSplash = false }, new Localizer());
                        Task run = host.RunAsync(token);
                        TestAssertion.True(SpinWait.SpinUntil(() => host.Shell.CurrentPage != null, 20000), "The app should load.");
                        backend.FeedKey("escape");
                        TestAssertion.False(run.Wait(300, token), "It should keep running.");
                        backend.FeedKey("ctrl+c");
                        TestAssertion.True(run.Wait(5000, token), "Ctrl+C should end it.");
                        TestAssertion.True(host.Failure == null, "No failure expected: " + host.Failure);
                    }),

                    TuiCase.Folder(_Shell, "SplashThenWelcome", "The start screen stays two seconds, then a new user sees the introduction once", (folder, token) =>
                    {
                        System.Diagnostics.Stopwatch watch = System.Diagnostics.Stopwatch.StartNew();
                        using (TuiDriver app = TuiDriver.Start(folder, token, configure: options => options.ShowSplash = true, welcome: true))
                        {
                            TestAssertion.True(app.Host.Shell.Splash != null && app.Shows("(c)2026 Joel Christner") && app.Shows("GitHub") && app.Shows("Discord") && app.Shows("Your own language models"), "The start screen lacks something:\n" + app.Screen());
                            app.WaitForDialog<MessageDialog>();
                            TestAssertion.True(watch.Elapsed >= TuiHost.SplashTime, "It should stay for two seconds.");
                            app.Press("enter", "enter");
                            app.WaitUntil(() => app.Shows("Get started"), "the last page");
                            app.Press("enter");
                            app.WaitUntil(() => app.Dialog == null, "the end of the introduction");
                            app.Settle(300);
                        }

                        using (TuiDriver again = TuiDriver.Start(folder, token, welcome: true))
                        {
                            again.Settle(200);
                            TestAssertion.True(again.Dialog == null, "The introduction is shown once.");
                        }
                    }),

                    TuiCase.Folder(_Shell, "OptionsApply", "Screen, theme, language and plain characters apply", (folder, token) =>
                    {
                        using TuiDriver app = TuiDriver.Start(folder, token, configure: options =>
                        {
                            options.Screen = "tools";
                            options.Theme = "Dark";
                            options.Locale = Localizer.PseudoLocale;
                            options.Ascii = true;
                        });
                        app.WaitUntil(() => app.Page.Key == "tools", "the tools screen");
                        string screen = app.Screen();
                        TestAssertion.False(screen.Any(character => character >= '\u2190' && character <= '\u28ff'), "Only plain characters expected:\n" + screen);
                        TestAssertion.True(screen.Contains("Šàmplé", StringComparison.Ordinal) || screen.Contains("Sàmplé", StringComparison.Ordinal), "The test language should show:\n" + screen);
                    }),

                    TuiCase.App(_Shell, "PathsAreTypedAndChosen", "The file dialog filters, completes and accepts a new path", (app, folder) =>
                    {
                        Directory.CreateDirectory(Path.Combine(folder, "my texts", "inner"));
                        app.Open("data");
                        app.Press("ctrl+o");
                        PathDialog dialog = app.WaitForDialog<PathDialog>();
                        app.Type(Path.Combine(folder, "my"));
                        TestAssertion.Equal(Path.Combine(folder, "my"), dialog.TypedPath, "A full path replaces the suggestion.");
                        app.Press("tab");
                        TestAssertion.True(dialog.TypedPath.StartsWith(Path.Combine(folder, "my texts"), StringComparison.Ordinal), "Tab completes: " + dialog.TypedPath);
                        app.Press("escape");
                        TestAssertion.True(app.Dialog == null, "Escape cancels.");
                    })
                });
        }

        private static void Problem(string expected, params string[] args)
        {
            CommandLine.Parse(args, new Localizer(), out string? problem);
            TestAssertion.True(problem != null && problem.Contains(expected, StringComparison.Ordinal), string.Join(" ", args) + " gave: " + problem);
        }

        private static IReadOnlyDictionary<string, string> Catalog()
        {
            return TestAssertion.NotNull(Localizer.ReadCatalog(Localizer.SourceLocale), "The English catalog should exist.");
        }

        private static HashSet<string> SourceKeys()
        {
            HashSet<string> keys = new HashSet<string>(StringComparer.Ordinal);
            Assembly assembly = typeof(PrimaTuiSuites).Assembly;
            foreach (string name in assembly.GetManifestResourceNames().Where(name => name.StartsWith("tui/", StringComparison.Ordinal)))
            {
                using StreamReader reader = new StreamReader(assembly.GetManifestResourceStream(name)!);
                foreach (Match match in Regex.Matches(reader.ReadToEnd(), "\"([a-z]+(?:\\.[a-z]+)+)\""))
                {
                    keys.Add(match.Groups[1].Value);
                }
            }

            TestAssertion.True(keys.Count > 300, "The source should have been read.");
            return keys;
        }
    }
}
