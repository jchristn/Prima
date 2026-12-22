namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.Collections.ObjectModel;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Prima.Tui.Hosting;
    using Prima.Workbench.Data;
    using Prima.Workbench.Models;
    using Prima.Workbench.Services;
    using Prima.Workbench.Utilities;
    using Prima.Workbench.ViewModels;
    using Touchstone.Core;
    using TUIKit;
    using TUIKit.Hosting;
    using TUIKit.Terminal;

    /// <summary>
    /// The library that the desktop app and the terminal app share, including both running at once.
    /// </summary>
    public static class PrimaWorkbenchSuites
    {
        private const string _SuiteId = "Workbench";

        /// <summary>
        /// Creates the suite.
        /// </summary>
        /// <returns>The suite.</returns>
        public static TestSuiteDescriptor WorkbenchSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: _SuiteId,
                displayName: "Shared Workbench Library",
                cases: new List<TestCaseDescriptor>
                {
                    TuiCase.Plain(_SuiteId, "NoWindowLibrary", "The shared library and the terminal app do not need the desktop toolkit", () =>
                    {
                        foreach (System.Reflection.Assembly assembly in new System.Reflection.Assembly[] { typeof(ViewModelBase).Assembly, typeof(TuiHost).Assembly })
                        {
                            List<string> unwanted = assembly.GetReferencedAssemblies().Select(name => name.Name!).Where(name => name.StartsWith("Avalonia", StringComparison.Ordinal) || name == "Prima.Desktop").ToList();
                            TestAssertion.True(unwanted.Count == 0, assembly.GetName().Name + " refers to " + string.Join(", ", unwanted));
                        }
                    }),

                    TuiCase.Plain(_SuiteId, "ProgressFollowsTheLoss", "Training progress counts batches, not messages, and tells the loss while a file is still running", () =>
                    {
                        TrainingProgressTracker tracker = new TrainingProgressTracker(2, 10, 100);
                        tracker.Read("Epoch 1/2");
                        TestAssertion.False(tracker.Read("\r  [1/2] a.txt | 9 bytes | 9 seq | 0/1,000 (0%) | file 0:00 | run 0:00"), "Nothing is trained yet.");
                        TestAssertion.True(tracker.Read("\r  [1/2] a.txt | 9 bytes | 9 seq | 500/1,000 (50%) | loss: 4.0000 | file 0:01 | run 0:01"), "A new loss.");
                        TestAssertion.Equal(4f, tracker.Loss, "The loss in the first half.");
                        TestAssertion.Equal(0.125, tracker.Fraction, "Half of the first of two files, in the first of two epochs.");
                        TestAssertion.Equal(500000f, tracker.Describe(TimeSpan.FromSeconds(1), true).TokensPerSecond, "Tokens per second.");
                        TestAssertion.Equal(TimeSpan.FromSeconds(7), tracker.Describe(TimeSpan.FromSeconds(1), true).EstimatedRemaining, "Time remaining.");
                        TestAssertion.True(tracker.Read("\r  [1/2] a.txt | 9 bytes | 9 seq | 900/1,000 (90%) | loss: 2.0000 | file 0:02 | run 0:02"), "A newer loss.");
                        TestAssertion.False(tracker.Read("\r  [1/2] a.txt | 9 bytes | 9 seq | 1,000/1,000 (100%) | loss: 3.1000 | file 0:02 | run 0:02\n"), "A file average is no new loss.");
                        TestAssertion.Equal(2f, tracker.Loss, "The newest loss stays.");
                        TestAssertion.True(tracker.Read("\r  [2/2] b.txt | 9 bytes | 9 seq | 10/10 (100%) | loss: 1.5000 | file 0:00 | run 0:02\n"), "A short file has only its average.");
                        TestAssertion.Equal(1010L, tracker.BatchesTrained, "All batches.");
                        tracker.Read("  Epoch 1 complete - Average Loss: 2.9000");
                        TestAssertion.Equal(2.9f, tracker.LastEpochLoss, "The epoch's average.");
                        TestAssertion.Equal(0.5, tracker.Fraction, "One of two epochs.");
                    }),

                    TuiCase.Plain(_SuiteId, "ProgressNamesTheFile", "Training progress tells which file is being trained on, and its place in the run", () =>
                    {
                        TrainingProgressTracker tracker = new TrainingProgressTracker(1, 10, 100);
                        tracker.Read("Epoch 1/1");
                        tracker.Read("\r  [1/3] alice in wonderland.txt | 9 bytes | 9 seq | 5/10 (50%) | loss: 4.0000 | file 0:01 | run 0:01");
                        TestAssertion.Equal("alice in wonderland.txt", tracker.CurrentFile, "The first file, spaces and all.");
                        tracker.Read("  [2/3] short.txt - skipped (too short)");
                        tracker.Read("\r  [3/3] notes.md | 9 bytes | 9 seq | 1/10 (10%) | loss: 3.0000 | file 0:00 | run 0:02");
                        TrainingProgress progress = tracker.Describe(TimeSpan.FromSeconds(2), true);
                        TestAssertion.Equal("notes.md", progress.CurrentFile, "The file now.");
                        TestAssertion.Equal(3, progress.FileNumber, "Its number.");
                        TestAssertion.Equal(3, progress.FileCount, "The files in the run.");
                        TestAssertion.Equal("notes.md (3 of 3)", TrainingViewModel.DescribeFile(progress), "What the screens show.");
                        TestAssertion.Equal("record 1", TrainingViewModel.DescribeFile(progress with { CurrentFile = "record 1", FileCount = 1 }), "One file needs no count.");
                        TestAssertion.Equal(string.Empty, TrainingViewModel.DescribeFile(progress with { CurrentFile = string.Empty }), "Nothing before the first file.");
                    }),

                    TuiCase.Plain(_SuiteId, "PalettesAreReadable", "Every color palette has a unique name and keeps text, captions, accents and buttons readable", () =>
                    {
                        TestAssertion.True(ThemePalettes.All.Count >= 12, "At least 12 palettes, not " + ThemePalettes.All.Count);
                        TestAssertion.Equal(ThemePalettes.ThemeNames.Count, ThemePalettes.ThemeNames.Distinct(StringComparer.OrdinalIgnoreCase).Count(), "Theme names are unique.");
                        TestAssertion.True(ThemePalettes.All.Any(palette => palette.IsDark) && ThemePalettes.All.Any(palette => !palette.IsDark), "Light and dark palettes.");
                        foreach (ThemePalette palette in ThemePalettes.All)
                        {
                            foreach (int back in new int[] { palette.Background, palette.Surface })
                            {
                                TestAssertion.True(Contrast(palette.Text, back) >= 7, palette.Name + ": body text");
                                TestAssertion.True(Contrast(palette.MutedText, back) >= 4.5, palette.Name + ": captions");
                                TestAssertion.True(Contrast(palette.AccentText, back) >= 4.5, palette.Name + ": accent text");
                            }

                            TestAssertion.True(Contrast(0xFFFFFF, palette.AccentFill) >= 4.5, palette.Name + ": white on the accent button");
                            TestAssertion.True(ReferenceEquals(palette, ThemePalettes.Find(palette.Name.ToUpperInvariant())), palette.Name + ": found by name");
                        }

                        TestAssertion.True(ThemePalettes.Find("Dark") == null && ThemePalettes.Find(null) == null, "Basic themes are not palettes.");
                        TestAssertion.Equal("#0F6E66", ThemePalette.ToHex(ThemePalette.Mix(0x0F6E66, 0xFFFFFF, 0)), "Mixing nothing keeps the color.");
                        TestAssertion.Equal("#FFFFFF", ThemePalette.ToHex(ThemePalette.Mix(0x0F6E66, 0xFFFFFF, 1)), "Mixing all of it gives the other color.");
                    }),

                    TuiCase.Plain(_SuiteId, "PaletteSettings", "Choosing a palette lists it under Settings and lets it bring its own accent", () =>
                    {
                        SettingsViewModel vm = new SettingsViewModel(new SettingsRepository(new PrimaDatabaseStub(Path.GetTempPath())), null!, null!, null!);
                        TestAssertion.True(ThemePalettes.All.All(palette => vm.ThemeOptions.Contains(palette.Name)), "Every palette is offered.");
                        TestAssertion.False(vm.ThemeHasOwnAccent, "Default lets the accent be chosen.");
                        vm.Theme = "Midnight";
                        TestAssertion.True(vm.ThemeHasOwnAccent, "A palette has its own accent.");
                        TestAssertion.True(vm.AccentColorDescription.Contains("Midnight", StringComparison.Ordinal), "The accent setting says why it is off.");
                        TestAssertion.True(vm.ThemeDescription.StartsWith("Deep navy", StringComparison.Ordinal), "The palette is described.");
                    }),

                    TuiCase.Plain(_SuiteId, "ProgressAfterResuming", "A resumed run counts only the batches that it trains itself", () =>
                    {
                        TrainingProgressTracker tracker = new TrainingProgressTracker(4, 1, 1);
                        tracker.Read("Epoch 3/4");
                        tracker.Read("\r  [1/1] a.txt | 9 seq | 80/100 (80%) | file 0:00 | run 0:00");
                        TestAssertion.Equal(0L, tracker.BatchesTrained, "The skipped batches do not count.");
                        tracker.Read("\r  [1/1] a.txt | 9 seq | 90/100 (90%) | loss: 1.0000 | file 0:01 | run 0:01");
                        TestAssertion.Equal(10L, tracker.BatchesTrained, "The trained ones do.");
                        double seconds = tracker.Describe(TimeSpan.FromSeconds(10), true).EstimatedRemaining!.Value.TotalSeconds;
                        TestAssertion.True(Math.Abs(seconds - 110) < 0.1, "110 batches are left at 1 per second, not " + seconds);
                    }),

                    Async("SettingsSavedOnExit", "Closing waits for settings that are still being written", async folder =>
                    {
                        SettingsRepository repository = new SettingsRepository(new PrimaDatabaseStub(folder));
                        List<Task> pending = new List<Task>();
                        for (int i = 1; i <= 20; i++)
                        {
                            int minutes = i;
                            pending.Add(repository.UpdateAsync(settings => settings.CheckpointIntervalMinutes = minutes));
                        }

                        repository.Dispose();
                        AppSettings result = await new SettingsRepository(new PrimaDatabaseStub(folder)).LoadAsync();
                        TestAssertion.Equal(20, result.CheckpointIntervalMinutes, "The last change should be in the file.");
                        await Task.WhenAll(pending);
                    }),

                    Async("SettingsOfBothAppsStay", "Two apps that change different settings keep both changes", async folder =>
                    {
                        SettingsRepository first = new SettingsRepository(new PrimaDatabaseStub(folder));
                        SettingsRepository second = new SettingsRepository(new PrimaDatabaseStub(folder));
                        await first.UpdateAsync(settings => settings.CheckpointIntervalMinutes = 33);
                        await second.UpdateAsync(settings => settings.LastWorkspace = "models");
                        await first.UpdateAsync(settings => settings.ForceCpu = true);

                        AppSettings result = await new SettingsRepository(new PrimaDatabaseStub(folder)).LoadAsync();
                        TestAssertion.Equal(33, result.CheckpointIntervalMinutes, "The first change.");
                        TestAssertion.Equal("models", result.LastWorkspace, "The other app's change.");
                        TestAssertion.True(result.ForceCpu, "The last change.");
                    }),

                    Async("ListsNoticeOtherApps", "A list that another app has written is read again", async folder =>
                    {
                        string path = Path.Combine(folder, "list.json");
                        JsonListStore<string> first = new JsonListStore<string>(path);
                        JsonListStore<string> second = new JsonListStore<string>(path);
                        await first.SaveAsync(new List<string> { "one" });
                        List<string> seen = await second.LoadAsync(new List<string>());
                        TestAssertion.Equal(1, seen.Count, "The first list.");
                        TestAssertion.True(ReferenceEquals(seen, await second.LoadAsync(seen)), "An unchanged file is not read again.");

                        await first.SaveAsync(new List<string> { "one", "two" });
                        TestAssertion.Equal(2, (await second.LoadAsync(seen)).Count, "The changed list.");
                    }),

                    TuiCase.App(_SuiteId, "OneVersion", "Every part of Prima shows the same version", (app, folder) =>
                    {
                        string shown = Prima.Workbench.Utilities.ProductVersion.Display;
                        TestAssertion.Equal(shown, "v" + Prima.Tui.CommandLine.Version, "The terminal app.");
                        TestAssertion.Equal(shown, ((HomeViewModel)app.Host.Shell.Pages["home"].ViewModel).AppVersion, "The Home screen.");
                        TestAssertion.Equal(shown, ((SettingsViewModel)app.Host.Shell.Pages["settings"].ViewModel).AppVersion, "The Settings screen.");
                        TestAssertion.Equal(shown, "v" + typeof(Prima.Core.LanguageModel).Assembly.GetName().Version!.ToString(3), "The library.");
                    }),

                    Async("LoadsAtOnceAgree", "Screens that load a list at the same moment all get it", async folder =>
                    {
                        string file = Path.Combine(folder, "numbers.json");
                        await new JsonListStore<int>(file).SaveAsync(Enumerable.Range(0, 50000).ToList());
                        JsonListStore<int> store = new JsonListStore<int>(file);
                        List<int> before = new List<int>();
                        List<int>[] loaded = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => store.LoadAsync(before))));
                        TestAssertion.True(loaded.All(list => list.Count == 50000 && ReferenceEquals(list, loaded[0])), "Every load should return the same, full list.");
                    }),

                    TuiCase.App(_SuiteId, "ButtonsFollowTheForm", "Commands say when they can be used, so that the desktop buttons are enabled", (app, folder) =>
                    {
                        ConversionViewModel conversion = (ConversionViewModel)app.Host.Shell.Pages["conversion"].ViewModel;
                        InferenceViewModel inference = (InferenceViewModel)app.Host.Shell.Pages["inference"].ViewModel;
                        bool convert = conversion.ConvertNowCommand.CanExecute(null);
                        bool queue = conversion.AddToQueueCommand.CanExecute(null);
                        bool generate = inference.GenerateCommand.CanExecute(null);
                        TestAssertion.True(!convert && !queue && !generate, "Nothing is chosen yet.");

                        // A button only asks again when the command raises this event.
                        conversion.ConvertNowCommand.CanExecuteChanged += (sender, e) => convert = conversion.ConvertNowCommand.CanExecute(null);
                        conversion.AddToQueueCommand.CanExecuteChanged += (sender, e) => queue = conversion.AddToQueueCommand.CanExecute(null);
                        inference.GenerateCommand.CanExecuteChanged += (sender, e) => generate = inference.GenerateCommand.CanExecute(null);
                        app.Host.Ui.Loop.Post(_ =>
                        {
                            conversion.SourcePath = Path.Combine(folder, "model.bin");
                            conversion.TargetPath = Path.Combine(folder, "model.gguf");
                            inference.IsModelLoaded = true;
                        }, null);
                        app.WaitUntil(() => convert && queue && generate, "the three buttons");
                    }),

                    TuiCase.App(_SuiteId, "OverlappingLoadsDoNotRepeat", "Loading a list twice at the same time shows each entry once", (app, folder) =>
                    {
                        ObservableCollection<int> list = new ObservableCollection<int>();
                        List<Task> loads = new List<Task>();
                        app.Host.Ui.Loop.Post(_ => loads.Add(list.ReplaceWithAsync(SlowNumbers())), null);
                        app.Host.Ui.Loop.Post(_ => loads.Add(list.ReplaceWithAsync(SlowNumbers())), null);
                        app.WaitUntil(() => loads.Count == 2 && loads.All(load => load.IsCompleted), "both loads");
                        TestAssertion.True(list.SequenceEqual(new int[] { 1, 2, 3 }), "Unexpected: " + string.Join(", ", list));
                    }),

                    TuiCase.App(_SuiteId, "EveryFilterWorks", "Each entry of the library filters can be chosen", (app, folder) =>
                    {
                        ModelLibraryViewModel models = (ModelLibraryViewModel)app.Host.Shell.Pages["models"].ViewModel;
                        foreach (string status in models.StatusOptions)
                        {
                            TestAssertion.True(status == "All" || Enum.TryParse(status, out ModelStatus _), status + " is not a status of a model.");
                            app.Host.Ui.Loop.Post(_ => models.SelectedStatus = status, null);
                            app.Settle(30);
                        }

                        foreach (string format in models.FormatOptions)
                        {
                            TestAssertion.True(format == "All" || Enum.TryParse(format, out ModelFormat _), format + " is not a format of a model.");
                        }

                        DataLibraryViewModel data = (DataLibraryViewModel)app.Host.Shell.Pages["data"].ViewModel;
                        foreach (string format in data.FormatOptions)
                        {
                            TestAssertion.True(format == "All" || Enum.TryParse(format, out DatasetFormat _), format + " is not a format of a dataset.");
                        }
                    }),

                    Async("WorkEndsAfterTheLoop", "Work that waits for a loop that has ended still finishes, in order", async folder =>
                    {
                        using HeadlessBackend backend = new HeadlessBackend(80, 24);
                        using TuiApplication app = new TuiApplication(backend);
                        List<int> order = new List<int>();
                        TaskCompletionSource done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                        LoopSynchronizationContext loop = new LoopSynchronizationContext(app, error => done.TrySetException(error));
                        loop.Post(_ => order.Add(1), null);
                        loop.Post(_ => order.Add(2), null);
                        loop.Close();
                        loop.Post(_ => order.Add(3), null);
                        loop.Post(_ => done.TrySetResult(), null);
                        await done.Task.WaitAsync(TimeSpan.FromSeconds(10));
                        TestAssertion.True(order.SequenceEqual(new int[] { 1, 2, 3 }), "Unexpected: " + string.Join(", ", order));
                    })
                });
        }

        private static TestCaseDescriptor Async(string caseId, string displayName, Func<string, Task> test)
        {
            return new TestCaseDescriptor(
                suiteId: _SuiteId,
                caseId: caseId,
                displayName: displayName,
                executeAsync: async token =>
                {
                    token.ThrowIfCancellationRequested();
                    using TestPathScope scope = new TestPathScope("prima workbench");
                    await test(scope.PathValue).ConfigureAwait(false);
                });
        }

        private static double Contrast(int first, int second)
        {
            double Luminance(int rgb)
            {
                double Channel(int value)
                {
                    double c = value / 255.0;
                    return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
                }

                return (0.2126 * Channel((rgb >> 16) & 0xFF)) + (0.7152 * Channel((rgb >> 8) & 0xFF)) + (0.0722 * Channel(rgb & 0xFF));
            }

            double a = Luminance(first);
            double b = Luminance(second);
            return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
        }

        private static async IAsyncEnumerable<int> SlowNumbers()
        {
            for (int i = 1; i <= 3; i++)
            {
                await Task.Delay(10).ConfigureAwait(false);
                yield return i;
            }
        }
    }
}
