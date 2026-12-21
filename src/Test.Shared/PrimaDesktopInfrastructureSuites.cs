namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;

    using Avalonia.Input;
    using Prima.Desktop.Services;
    using Prima.Workbench.Services;
    using Prima.Workbench.Utilities;
    using Touchstone.Core;

    /// <summary>
    /// Shared descriptors for desktop services and utility helpers.
    /// </summary>
    public static class PrimaDesktopInfrastructureSuites
    {
        /// <summary>
        /// Creates the desktop infrastructure suite.
        /// </summary>
        /// <returns>Desktop infrastructure suite descriptor.</returns>
        public static TestSuiteDescriptor InfrastructureSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: "Desktop.Infrastructure",
                displayName: "Desktop Infrastructure",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: "Desktop.Infrastructure",
                        caseId: "NotificationServicePublishesInfo",
                        displayName: "NotificationService publishes info notifications",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            NotificationService service = new NotificationService();
                            Notification? captured = null;
                            bool clicked = false;
                            service.NotificationShown += notification => captured = notification;

                            service.ShowInfo("Title", "Message", () => clicked = true);
                            Notification notification = TestAssertion.NotNull(captured, "Notification should be published.");
                            notification.OnClick?.Invoke();

                            TestAssertion.Equal("Title", notification.Title, "Notification title mismatch.");
                            TestAssertion.Equal("Message", notification.Message, "Notification message mismatch.");
                            TestAssertion.Equal(NotificationSeverity.Info, notification.Severity, "Notification severity mismatch.");
                            TestAssertion.Equal(TimeSpan.FromSeconds(5), notification.Duration.GetValueOrDefault(), "Info duration mismatch.");
                            TestAssertion.True(clicked, "Notification click callback should be preserved.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Infrastructure",
                        caseId: "NotificationServicePublishesError",
                        displayName: "NotificationService publishes error notifications with longer duration",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            NotificationService service = new NotificationService();
                            Notification? captured = null;
                            service.NotificationShown += notification => captured = notification;

                            service.ShowError("Error", "Failure");
                            Notification notification = TestAssertion.NotNull(captured, "Error notification should be published.");

                            TestAssertion.Equal(NotificationSeverity.Error, notification.Severity, "Error severity mismatch.");
                            TestAssertion.Equal(TimeSpan.FromSeconds(10), notification.Duration.GetValueOrDefault(), "Error duration mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Infrastructure",
                        caseId: "KeyboardShortcutRegistry",
                        displayName: "KeyboardShortcutService registers and unregisters shortcuts",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            KeyboardShortcutService service = new KeyboardShortcutService();
                            bool invoked = false;
                            KeyGesture gesture = new KeyGesture(Key.S, KeyModifiers.Control | KeyModifiers.Shift);

                            service.Register(gesture, "SaveAs", () => invoked = true);
                            IReadOnlyDictionary<string, KeyGesture> shortcuts = service.GetShortcuts();

                            TestAssertion.True(shortcuts.ContainsKey("SaveAs"), "Registered shortcut should be listed.");
                            TestAssertion.Equal("Ctrl+Shift+S", service.GetShortcutText("SaveAs"), "Formatted shortcut text mismatch.");
                            TestAssertion.False(invoked, "Registering a shortcut should not invoke the action.");

                            service.Unregister("SaveAs");
                            TestAssertion.True(service.GetShortcutText("SaveAs") == null, "Unregistered shortcut should not have text.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Infrastructure",
                        caseId: "ChartOptimizerReturnsOriginalWhenUnderLimit",
                        displayName: "ChartOptimizer returns original data when under the limit",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            double[] values = new double[] { 1, 2, 3 };
                            IReadOnlyList<double> result = ChartOptimizer.Downsample(values, maxPoints: 5);

                            TestAssertion.Equal(3, result.Count, "Under-limit data should keep its count.");
                            TestAssertion.Equal(1d, result[0], "First value mismatch.");
                            TestAssertion.Equal(3d, result[2], "Last value mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Infrastructure",
                        caseId: "ChartOptimizerDownsamplesAndKeepsEndpoints",
                        displayName: "ChartOptimizer downsamples and keeps endpoints",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            List<double> values = new List<double>();
                            for (int index = 0; index < 100; index++)
                            {
                                values.Add(index);
                            }

                            IReadOnlyList<double> result = ChartOptimizer.Downsample(values, maxPoints: 10);

                            TestAssertion.Equal(10, result.Count, "Downsampled count mismatch.");
                            TestAssertion.Equal(0d, result[0], "Downsample should preserve first value.");
                            TestAssertion.Equal(99d, result[result.Count - 1], "Downsample should preserve last value.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Infrastructure",
                        caseId: "ChartOptimizerHandlesSmallMaximum",
                        displayName: "ChartOptimizer handles small maximum point counts",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            List<double> values = new List<double> { 1, 2, 3, 4 };
                            IReadOnlyList<double> result = ChartOptimizer.Downsample(values, maxPoints: 2);

                            TestAssertion.Equal(2, result.Count, "Small maximum should take requested number of values.");
                            TestAssertion.Equal(1d, result[0], "First retained value mismatch.");
                            TestAssertion.Equal(2d, result[1], "Second retained value mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Infrastructure",
                        caseId: "ChartOptimizerSlidingWindow",
                        displayName: "ChartOptimizer returns the newest values in sliding windows",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            List<int> values = new List<int> { 1, 2, 3, 4, 5 };
                            IReadOnlyList<int> window = ChartOptimizer.SlidingWindow(values, 3);
                            IReadOnlyList<int> empty = ChartOptimizer.SlidingWindow<int>(null!, 3);

                            TestAssertion.Equal(3, window.Count, "Sliding window count mismatch.");
                            TestAssertion.Equal(3, window[0], "Sliding window first value mismatch.");
                            TestAssertion.Equal(5, window[2], "Sliding window last value mismatch.");
                            TestAssertion.Equal(0, empty.Count, "Null sliding-window input should return an empty list.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Infrastructure",
                        caseId: "ChartOptimizerOptimizeForRealTime",
                        displayName: "ChartOptimizer combines sliding window and downsampling",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            List<double> values = new List<double>();
                            for (int index = 0; index < 50; index++)
                            {
                                values.Add(index);
                            }

                            IReadOnlyList<double> result = ChartOptimizer.OptimizeForRealTime(
                                values,
                                windowSize: 20,
                                maxDisplayPoints: 5,
                                xSelector: value => value,
                                ySelector: value => value);

                            TestAssertion.Equal(5, result.Count, "Optimized point count mismatch.");
                            TestAssertion.Equal(49d, result[result.Count - 1], "Optimized result should preserve newest value.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Infrastructure",
                        caseId: "ChartOptimizerUpdateIntervalClamps",
                        displayName: "ChartOptimizer update interval clamps to configured bounds",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();

                            TestAssertion.Equal(1000, ChartOptimizer.CalculateUpdateInterval(0), "Zero data rate should use max interval.");
                            TestAssertion.Equal(50, ChartOptimizer.CalculateUpdateInterval(1000), "High data rate should clamp to min interval.");
                            TestAssertion.Equal(500, ChartOptimizer.CalculateUpdateInterval(2), "Moderate data rate interval mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Infrastructure",
                        caseId: "DebounceHelperCoalescesCalls",
                        displayName: "DebounceHelper executes only the latest pending call",
                        executeAsync: async ct =>
                        {
                            int count = 0;
                            using DebounceHelper helper = new DebounceHelper();

                            Task first = helper.DebounceAsync(() =>
                            {
                                count++;
                                return Task.CompletedTask;
                            }, delayMs: 100);
                            await Task.Delay(20, ct).ConfigureAwait(false);
                            Task second = helper.DebounceAsync(() =>
                            {
                                count++;
                                return Task.CompletedTask;
                            }, delayMs: 40);

                            await Task.WhenAll(first, second).ConfigureAwait(false);

                            TestAssertion.Equal(1, count, "Debounce should execute only the latest call.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Infrastructure",
                        caseId: "DebounceHelperCancelSuppressesPendingAction",
                        displayName: "DebounceHelper cancel suppresses pending actions",
                        executeAsync: async ct =>
                        {
                            int count = 0;
                            using DebounceHelper helper = new DebounceHelper();

                            Task pending = helper.DebounceAsync(() =>
                            {
                                count++;
                                return Task.CompletedTask;
                            }, delayMs: 100);

                            await Task.Delay(20, ct).ConfigureAwait(false);
                            helper.Cancel();
                            await pending.ConfigureAwait(false);

                            TestAssertion.Equal(0, count, "Cancel should suppress the pending debounced action.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Infrastructure",
                        caseId: "ThrottleHelperBlocksUntilReset",
                        displayName: "ThrottleHelper blocks repeated calls until reset",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            int count = 0;
                            ThrottleHelper helper = new ThrottleHelper();

                            bool first = helper.TryExecute(() => count++, minIntervalMs: 1000);
                            bool second = helper.TryExecute(() => count++, minIntervalMs: 1000);
                            helper.Reset();
                            bool third = helper.TryExecute(() => count++, minIntervalMs: 1000);

                            TestAssertion.True(first, "First throttle call should execute.");
                            TestAssertion.False(second, "Immediate second throttle call should be blocked.");
                            TestAssertion.True(third, "Throttle reset should allow execution.");
                            TestAssertion.Equal(2, count, "Throttle action count mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Desktop.Infrastructure",
                        caseId: "ThrottleHelperAsyncBlocksRepeatedCalls",
                        displayName: "ThrottleHelper async path blocks repeated calls",
                        executeAsync: async ct =>
                        {
                            int count = 0;
                            ThrottleHelper helper = new ThrottleHelper();

                            bool first = await helper.TryExecuteAsync(() =>
                            {
                                count++;
                                return Task.CompletedTask;
                            }, minIntervalMs: 1000).ConfigureAwait(false);
                            bool second = await helper.TryExecuteAsync(() =>
                            {
                                count++;
                                return Task.CompletedTask;
                            }, minIntervalMs: 1000).ConfigureAwait(false);

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.True(first, "First async throttle call should execute.");
                            TestAssertion.False(second, "Immediate second async throttle call should be blocked.");
                            TestAssertion.Equal(1, count, "Async throttle action count mismatch.");
                        })
                });
        }
    }
}
