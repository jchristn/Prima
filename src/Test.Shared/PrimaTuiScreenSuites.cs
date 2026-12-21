namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Reflection;
    using System.Text.Json;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Windows.Input;
    using Prima.Tui.Dialogs;
    using Prima.Tui.Pages;
    using Prima.Tui.Shell;
    using Prima.Workbench.Data;
    using Prima.Workbench.ViewModels;
    using Touchstone.Core;
    using TUIKit.Input;

    /// <summary>
    /// The screens of the terminal app: they offer what the desktop app offers, draw at every size and work end to end.
    /// </summary>
    public static class PrimaTuiScreenSuites
    {
        private const string _Screens = "Tui.Screens";
        private const string _Flows = "Tui.Flows";
        private const string _InputPattern = "<(?:\\w+:)?(?:TextBox|NumericUpDown|ComboBox|CheckBox|ToggleSwitch|Slider|ListBox|RadioButton|ToggleButton|CalendarDatePicker|DatePicker)\\b[^>]*?\\b(?:Text|Value|IsChecked|SelectedItem|SelectedDate)=\"\\{Binding (?:Data\\.)?(\\w+)";

        /// <summary>
        /// Creates the suite that looks at every screen.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor ScreenSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: _Screens,
                displayName: "Terminal App Screens",
                cases: new List<TestCaseDescriptor>
                {
                    TuiCase.App(_Screens, "OffersWhatDesktopOffers", "Every desktop command and input is on a terminal screen", (app, folder) =>
                    {
                        HashSet<string> covered = new HashSet<string>(app.Host.Shell.Pages.Values.SelectMany(page => page.Coverage), StringComparer.Ordinal);
                        Dictionary<string, string> exceptions = ReadExceptions();
                        HashSet<string> offered = new HashSet<string>(DesktopCommands().Concat(DesktopInputs()), StringComparer.Ordinal);
                        TestAssertion.True(offered.Count > 150, "The desktop app offers more than " + offered.Count + " things.");

                        List<string> missing = offered.Where(member => !covered.Contains(member) && !exceptions.ContainsKey(member)).OrderBy(member => member).ToList();
                        TestAssertion.True(missing.Count == 0, "Not in the terminal app: " + string.Join(", ", missing));

                        List<string> stale = exceptions.Keys.Where(member => !offered.Contains(member) || covered.Contains(member)).ToList();
                        TestAssertion.True(stale.Count == 0, "No longer an exception, remove from parity.json: " + string.Join(", ", stale));
                    }),

                    Drawing("DrawsSmall", "Every screen draws at 60 by 18", 60, 18, false, null),
                    Drawing("DrawsNormal", "Every screen draws at 80 by 24 with plain characters", 80, 24, true, "Light"),
                    Drawing("DrawsWide", "Every screen draws at 200 by 60", 200, 60, false, "Dark"),
                    Drawing("DrawsLongTexts", "Every screen draws with stretched texts", 80, 24, false, null, Prima.Tui.Text.Localizer.PseudoLocale),

                    TuiCase.App(_Screens, "TabReachesEverything", "Tab visits every field and comes back", (app, folder) =>
                    {
                        foreach (NavEntry entry in ShellView.Entries)
                        {
                            app.Open(entry.Key);
                            int count = app.Page.FocusableRows.Count;
                            HashSet<Row> visited = new HashSet<Row>();
                            for (int i = 0; i < count; i++)
                            {
                                Row? row = app.Page.FocusedRow;
                                TestAssertion.True(row != null, entry.Key + " should have a focus.");
                                visited.Add(row!);
                                app.Press("tab");
                            }

                            TestAssertion.Equal(count, visited.Count, entry.Key + ": Tab should visit every row.");
                        }
                    }),

                    TuiCase.App(_Screens, "NoKeyTwice", "No screen uses one key for two visible actions, or a key of the window", (app, folder) =>
                    {
                        HashSet<string> reserved = new HashSet<string>(new string[] { "ctrl+k", "ctrl+b", "ctrl+n", "ctrl+q", "ctrl+c", "f1", "escape", "tab" }.Select(chord => KeyChord.Parse(chord).ToString()));
                        foreach (Page page in app.Host.Shell.Pages.Values)
                        {
                            foreach (IGrouping<string, ScreenAction> group in page.Actions.Where(action => action.Chord.HasValue).GroupBy(action => action.Chord!.Value.ToString()))
                            {
                                TestAssertion.False(reserved.Contains(group.Key), page.Key + " uses " + group.Key);
                                TestAssertion.True(group.Count(action => action.IsVisible) <= 1, page.Key + " uses " + group.Key + " twice.");
                            }
                        }
                    }),

                    TuiCase.App(_Screens, "FieldsChangeSettings", "Fields write what is typed and keep to their range", (app, folder) =>
                    {
                        TrainingViewModel training = (TrainingViewModel)app.Host.Shell.Pages["training"].ViewModel;
                        app.Open("training");
                        app.Focus("training.epochs");
                        app.Press("right");
                        TestAssertion.Equal(11, training.Epochs, "The arrow adds one.");
                        app.Press("left", "left");
                        TestAssertion.Equal(9, training.Epochs, "And takes one away.");
                        app.Type("25");
                        app.Press("enter");
                        TestAssertion.Equal(25, training.Epochs, "A typed number replaces the value.");
                        app.Type("99999");
                        app.Press("enter");
                        TestAssertion.True(training.Epochs <= 1000, "Not above the range: " + training.Epochs);

                        app.Focus("training.name");
                        app.Press("ctrl+u");
                        app.Type("my model");
                        TestAssertion.True(training.ModelName.EndsWith("my model", StringComparison.Ordinal), "The name: " + training.ModelName);

                        bool before = training.AddToLibrary;
                        app.Focus("training.addtolibrary");
                        app.Press("space");
                        TestAssertion.Equal(!before, training.AddToLibrary, "Space switches.");
                    }),

                    TuiCase.Folder(_Screens, "HomeCountsTheLibrary", "Home counts the library from the start, before its screens were opened", (folder, token) =>
                    {
                        DatasetRepository datasets = new DatasetRepository(new PrimaDatabaseStub(folder), new TrainingRunRepository(new PrimaDatabaseStub(folder)));
                        datasets.CreateAsync(new DatasetEntry { Name = "one", Path = folder }).GetAwaiter().GetResult();
                        datasets.CreateAsync(new DatasetEntry { Name = "two", Path = Path.Combine(folder, "logs") }).GetAwaiter().GetResult();
                        using TuiDriver app = TuiDriver.Start(folder, token, 110, 40);
                        HomeViewModel home = (HomeViewModel)app.Page.ViewModel;
                        app.WaitUntil(() => home.DatasetCount == 2, "the number of datasets");
                        TestAssertion.True(app.Screen().Split('\n').Any(line => line.Contains("Data  ", StringComparison.Ordinal) && line.TrimEnd().EndsWith(" 2", StringComparison.Ordinal)), "It should be on the screen:\n" + app.Screen());
                    }),

                    TuiCase.Folder(_Screens, "SettingsAreSaved", "Settings are written with Ctrl+S and read by the next start", (folder, token) =>
                    {
                        string theme;
                        using (TuiDriver app = TuiDriver.Start(folder, token))
                        {
                            theme = SaveSettings(app, folder);
                        }

                        using TuiDriver again = TuiDriver.Start(folder, token);
                        again.Open("settings");
                        SettingsViewModel settings = (SettingsViewModel)again.Page.ViewModel;
                        again.WaitUntil(() => settings.CheckpointIntervalMinutes == 42 && settings.Theme == theme, "the saved settings");
                    })
                });
        }

        /// <summary>
        /// Creates the suite that works through the app like a user.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor FlowSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: _Flows,
                displayName: "Terminal App End to End",
                cases: new List<TestCaseDescriptor>
                {
                    TuiCase.App(_Flows, "SamplesToChatToExport", "Create data, train, generate, inspect, rename, export and remove", RunWholeFlow, 110, 40),

                    TuiCase.App(_Flows, "QuitWhileTraining", "Quitting during training asks, and then waits for the training to stop", (app, folder) =>
                    {
                        CreateSamples(app, folder);
                        TrainingViewModel training = PrepareTraining(app, 500);
                        app.Press("f9");
                        app.WaitUntil(() => training.IsTraining && training.CurrentBatch > 0, "the training", 60000);
                        app.Press("ctrl+q");
                        MessageDialog question = app.WaitForDialog<MessageDialog>();
                        TestAssertion.True(question.Message.Contains("checkpoint", StringComparison.Ordinal), "It says what happens: " + question.Message);
                        app.Press("escape");
                        TestAssertion.True(app.Dialog == null && training.IsTraining, "Escape keeps it running.");

                        app.Press("f7");
                        app.WaitUntil(() => training.IsPaused, "the pause");
                        app.Open("home");
                        TestAssertion.True(app.Shows("Paused"), "The other screens show the state.");
                        app.Open("training");
                        app.Press("f7");
                        app.WaitUntil(() => !training.IsPaused, "the training again");
                        app.Press("ctrl+q");
                        app.WaitForDialog<MessageDialog>();
                        app.Press("left", "enter");
                        app.WaitUntil(() => !training.IsTraining, "the end of the training");
                        TestAssertion.True(Directory.EnumerateFiles(folder, "*checkpoint*", SearchOption.AllDirectories).Any(), "A checkpoint should be there to continue from.");
                    }),

                    TuiCase.App(_Flows, "FailedActionsAreShown", "A wrong model file gives a message and not a crash", (app, folder) =>
                    {
                        string path = Path.Combine(folder, "broken.bin");
                        File.WriteAllText(path, "not a model");
                        app.Open("inference");
                        app.Run("inference.file");
                        app.WaitForDialog<PathDialog>();
                        app.Type(path);
                        app.Press("enter");
                        app.WaitForDialog<MessageDialog>();
                        app.Press("enter");
                        app.WaitUntil(() => app.Dialog == null, "the end of the message");
                    }),

                    TuiCase.App(_Flows, "TokenizerShowsTokens", "The tokenizer inspector lists tokens and the round trip", (app, folder) =>
                    {
                        app.Open("tools");
                        app.Focus("tools.input");
                        app.Press("enter");
                        ToolsViewModel tools = (ToolsViewModel)app.Page.ViewModel;
                        app.WaitUntil(() => tools.HasResult && app.Shows("exact match"), "the tokens");
                        TestAssertion.Equal(tools.TokenCount, tools.Tokens.Count, "One line per token.");
                    }, 100, 50)
                });
        }

        private static TestCaseDescriptor Drawing(string caseId, string displayName, int width, int height, bool ascii, string? theme, string locale = Prima.Tui.Text.Localizer.SourceLocale)
        {
            return TuiCase.Folder(_Screens, caseId, displayName, (folder, token) =>
            {
                using TuiDriver app = TuiDriver.Start(folder, token, width, height, options =>
                {
                    options.Ascii = ascii;
                    options.Theme = theme;
                    options.Locale = locale;
                });
                foreach (NavEntry entry in ShellView.Entries)
                {
                    app.Open(entry.Key);
                    string screen = app.Screen();
                    TestAssertion.True(screen.Split('\n').Count(line => line.Length > 0) > 6, entry.Key + " should show something:\n" + screen);
                    TestAssertion.False(Regex.IsMatch(screen, "\\b(?:screen|hint|action|column|training|settings)\\.[a-z]{3,}"), entry.Key + " shows a text key:\n" + screen);
                    if (ascii)
                    {
                        TestAssertion.False(screen.Any(character => character >= '\u2190' && character <= '\u28ff'), entry.Key + " should use plain characters:\n" + screen);
                    }

                    app.Press("end", "pageup", "pageup", "pageup");
                }

                TestAssertion.True(app.Host.Ui.Text.MissingKeys.Count == 0, "Missing: " + string.Join(", ", app.Host.Ui.Text.MissingKeys));
                TestAssertion.True(app.Host.Failure == null, "No failure expected: " + app.Host.Failure);
            });
        }

        private static string SaveSettings(TuiDriver app, string folder)
        {
            app.Open("settings");
            SettingsViewModel settings = (SettingsViewModel)app.Page.ViewModel;
            app.WaitUntil(() => !settings.IsDetectingDevice, "the device");
            app.Focus("settings.theme");
            app.Press("right");
            app.Focus("settings.interval");
            app.Type("42");
            app.Press("enter", "ctrl+s");
            app.WaitUntil(() => File.ReadAllText(Path.Combine(folder, "settings.json")).Contains("42", StringComparison.Ordinal), "the file");
            app.Settle(200);
            return settings.Theme;
        }

        private static void RunWholeFlow(TuiDriver app, string folder)
        {
            CreateSamples(app, folder);

            TrainingViewModel training = PrepareTraining(app, 1);
            app.Press("f9");
            app.WaitUntil(() => training.TrainingComplete, "the trained model", 120000);
            app.WaitUntil(() => app.Shows("Your model is saved"), "the result");
            string model = training.CompletedModelPath!;
            TestAssertion.True(model.StartsWith(folder, StringComparison.Ordinal) && File.Exists(model), "The model belongs in the data folder: " + model);

            app.Press("f9");
            app.WaitUntil(() => app.Page.Key == "inference", "the inference screen");
            InferenceViewModel inference = (InferenceViewModel)app.Page.ViewModel;
            app.WaitUntil(() => inference.IsModelLoaded, "the model");
            inference.MaxLength = 8;
            app.Focus("inference.prompt");
            app.Type("The sun");
            app.Press("f9");
            app.WaitUntil(() => !inference.IsGenerating && inference.TokenCount > 0, "the text");
            TestAssertion.Equal("The sun", inference.Prompt, "The prompt stays.");
            app.WaitUntil(() => inference.ConversationHistory.Count == 1, "the history");

            app.Open("models");
            ModelLibraryViewModel library = (ModelLibraryViewModel)app.Page.ViewModel;
            app.WaitUntil(() => library.Models.Count == 1, "the model in the library");
            app.Focus("models.list");
            app.Press("enter");
            app.WaitForDialog<ListDialog>();
            app.Type("details");
            app.Press("enter");
            app.WaitUntil(() => library.IsDetailsOpen, "the details");
            app.Press("escape");
            TestAssertion.False(library.IsDetailsOpen, "Escape closes the details.");

            app.Press("f2");
            app.WaitUntil(() => library.IsRenameDialogOpen, "the new name");
            app.Focus("models.newname");
            app.Type("-two");
            app.Press("enter");
            app.WaitUntil(() => !library.IsRenameDialogOpen && library.Models.Any(entry => entry.Name.EndsWith("-two", StringComparison.Ordinal)), "the renamed model");

            app.Focus("models.list");
            app.Run("models.convert");
            app.WaitUntil(() => app.Page.Key == "conversion", "the conversion screen");
            ConversionViewModel conversion = (ConversionViewModel)app.Page.ViewModel;
            string target = Path.Combine(folder, "exported.gguf");
            conversion.TargetFormat = "GGUF";
            conversion.TargetPath = target;
            app.Settle();
            app.Press("f9");
            app.WaitUntil(() => File.Exists(target) && !conversion.IsConverting, "the exported file", 60000);
            app.Settle(300);
            if (app.Dialog != null)
            {
                app.Press("escape");
            }

            app.Open("models");
            app.WaitUntil(() => library.Models.Count == 2, "the exported model beside the trained one");
            int before = library.Models.Count;
            app.Focus("models.list");
            app.Press("delete");
            app.WaitForDialog<MessageDialog>();
            app.Press("escape");
            app.Settle(200);
            TestAssertion.Equal(before, library.Models.Count, "Escape removes nothing.");
            app.Press("delete");
            app.WaitForDialog<MessageDialog>();
            app.Press("left", "enter");
            app.WaitUntil(() => library.Models.Count == before - 1, "the removed model");
        }

        private static void CreateSamples(TuiDriver app, string folder)
        {
            app.Open("tools");
            app.Run("tools.training");
            app.WaitForDialog<PathDialog>();
            app.Type(folder);
            app.Press("enter");
            app.WaitForDialog<MessageDialog>();
            app.Press("enter");

            app.Open("data");
            DataLibraryViewModel data = (DataLibraryViewModel)app.Page.ViewModel;
            app.WaitUntil(() => data.Datasets.Count == 1, "the sample data");
            app.Focus("data.list");
            app.Run("data.train");
            app.WaitUntil(() => app.Page.Key == "training", "the training screen");
            TrainingViewModel training = (TrainingViewModel)app.Page.ViewModel;
            app.WaitUntil(() => training.Data.HasData, "the chosen data");
        }

        private static TrainingViewModel PrepareTraining(TuiDriver app, int epochs)
        {
            TrainingViewModel training = (TrainingViewModel)app.Page.ViewModel;
            training.DeviceType = "CPU";
            training.Layers = 1;
            training.Heads = 2;
            training.EmbeddingDim = 64;
            training.FeedForwardDim = 64;
            training.ContextLength = 64;
            training.BatchSize = 32;
            training.Epochs = epochs;
            app.Settle();
            return training;
        }

        private static Dictionary<string, string> ReadExceptions()
        {
            using Stream stream = typeof(PrimaTuiScreenSuites).Assembly.GetManifestResourceStream("parity.json")!;
            return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
        }

        private static IEnumerable<string> DesktopCommands()
        {
            return typeof(ViewModelBase).Assembly.GetTypes()
                .Where(type => typeof(ViewModelBase).IsAssignableFrom(type) && !type.IsAbstract)
                .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(property => typeof(ICommand).IsAssignableFrom(property.PropertyType))
                    .Select(property => type.Name + "." + property.Name));
        }

        private static IEnumerable<string> DesktopInputs()
        {
            Dictionary<string, Type> types = new Dictionary<string, Type>
            {
                { "TrainingView", typeof(TrainingViewModel) },
                { "FineTuningView", typeof(FineTuningViewModel) },
                { "InferenceView", typeof(InferenceViewModel) },
                { "ModelLibraryView", typeof(ModelLibraryViewModel) },
                { "DataLibraryView", typeof(DataLibraryViewModel) },
                { "ConversionView", typeof(ConversionViewModel) },
                { "GpuMonitorView", typeof(GpuMonitorViewModel) },
                { "SettingsView", typeof(SettingsViewModel) },
                { "TrainingDataPanel", typeof(TrainingDataSelectionViewModel) }
            };
            foreach (KeyValuePair<string, Type> pair in types)
            {
                using StreamReader reader = new StreamReader(typeof(PrimaTuiScreenSuites).Assembly.GetManifestResourceStream("desktop/" + pair.Key + ".axaml")!);
                List<string> names = Regex.Matches(reader.ReadToEnd(), _InputPattern, RegexOptions.Singleline)
                    .Select(match => match.Groups[1].Value)
                    .Where(name => pair.Value.GetProperty(name)?.CanWrite == true)
                    .Distinct()
                    .ToList();
                TestAssertion.True(names.Count > 0 || pair.Key == "GpuMonitorView", pair.Key + " should have inputs.");
                foreach (string name in names)
                {
                    yield return pair.Value.Name + "." + name;
                }
            }
        }
    }
}
