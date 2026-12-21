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
