namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Runtime.InteropServices;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Threading.Tasks;

    using Prima.Core;
    using Touchstone.Core;

    /// <summary>
    /// Shared descriptors for the hardware safety governor, telemetry providers and batch-count reporting.
    /// </summary>
    public static class PrimaGovernorSuites
    {
        private static readonly Regex FinalProgress = new Regex(@"\|\s+(?<done>[\d,]+)/(?<total>[\d,]+)\s+\(100%\)", RegexOptions.Compiled);

        /// <summary>
        /// Creates the governor suite.
        /// </summary>
        /// <returns>Governor suite descriptor.</returns>
        public static TestSuiteDescriptor GovernorSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: "Governor",
                displayName: "Safety Governor",
                cases: new List<TestCaseDescriptor>
                {
                    Case("PolicyMapsTemperatureToActions", "SafetyPolicy maps temperatures to continue, warn, throttle, pause and stop", () =>
                    {
                        SafetyPolicy policy = new SafetyPolicy(SafetySettings.CreateBalanced());
                        TestAssertion.Equal(SafetyAction.Continue, policy.Evaluate(Gpu(70)).Action, "70°C should continue.");
                        TestAssertion.Equal(SafetyAction.Warn, policy.Evaluate(Gpu(76)).Action, "76°C should warn.");
                        SafetyPolicyDecision throttle = policy.Evaluate(Gpu(81));
                        TestAssertion.Equal(SafetyAction.Throttle, throttle.Action, "81°C should throttle.");
                        TestAssertion.Equal(100, throttle.ThrottleDelayMs, "Throttle delay should be the balanced 100 ms.");
                        TestAssertion.Equal(200, policy.CalculateThrottleDelay(85, HardwareDeviceKind.NvidiaGpu), "The delay grows one step per 5°C over the limit.");
                        policy.Reset();
                        TestAssertion.Equal(SafetyAction.Pause, policy.Evaluate(Gpu(86)).Action, "86°C should pause.");
                        TestAssertion.Equal(SafetyAction.CheckpointAndStop, policy.Evaluate(Gpu(91)).Action, "91°C should stop.");
                        policy.Reset();

                        // CPU sensors use the GPU thresholds + 10°C.
                        TestAssertion.Equal(SafetyAction.Continue, policy.Evaluate(Cpu(84)).Action, "CPU 84°C should continue.");
                        TestAssertion.Equal(SafetyAction.Throttle, policy.Evaluate(Cpu(91)).Action, "CPU 91°C should throttle.");
                        TestAssertion.Equal(SafetyAction.Continue, policy.Evaluate(null).Action, "No reading should continue.");
                    }),

                    Case("PolicyThermalPressureOnly", "SafetyPolicy acts on OS thermal pressure when no temperature is available", () =>
                    {
                        SafetyPolicy policy = new SafetyPolicy(SafetySettings.CreateBalanced());
                        TestAssertion.Equal(SafetyAction.Continue, policy.Evaluate(Pressure(ThermalPressureLevel.Nominal)).Action, "Nominal should continue.");
                        TestAssertion.Equal(SafetyAction.Warn, policy.Evaluate(Pressure(ThermalPressureLevel.Fair)).Action, "Fair should warn.");
                        SafetyPolicyDecision serious = policy.Evaluate(Pressure(ThermalPressureLevel.Serious));
                        TestAssertion.Equal(SafetyAction.Throttle, serious.Action, "Serious should throttle.");
                        TestAssertion.True(serious.ThrottleDelayMs > 0, "Serious pressure should add a delay.");
                        TestAssertion.Equal(SafetyAction.Pause, policy.Evaluate(Pressure(ThermalPressureLevel.Critical)).Action, "Critical should pause.");
                        TestAssertion.Equal(SafetyAction.Pause, policy.Evaluate(Pressure(ThermalPressureLevel.Serious)).Action, "Serious after critical should stay paused (hysteresis).");
                        TestAssertion.Equal(SafetyAction.Warn, policy.Evaluate(Pressure(ThermalPressureLevel.Fair)).Action, "Fair should end the pause.");
                    }),

                    Case("GovernorThrottlesWithHysteresis", "SafetyGovernor throttles each step and ends throttling below the hysteresis band", () =>
                    {
                        FakeClock clock = new FakeClock();
                        FakeTelemetryProvider provider = new FakeTelemetryProvider(HardwareDeviceKind.NvidiaGpu, 82, 82, 79, 76);
                        List<SafetyEventArgs> events = new List<SafetyEventArgs>();
                        using SafetyGovernor governor = CreateGovernor(SafetySettings.CreateBalanced(), provider, clock, events);

                        SafetyCheckResult first = governor.CheckStep(new SafetyStepContext(1, 1, 0));
                        TestAssertion.False(first.Stop, "Throttling must not stop.");
                        TestAssertion.Equal(ThermalState.Throttling, first.State, "82°C should throttle.");
                        TestAssertion.Equal(TimeSpan.FromMilliseconds(100), clock.TotalDelay, "One throttle delay of 100 ms should be applied.");
                        governor.CheckStep(new SafetyStepContext(1, 1, 1));
                        TestAssertion.Equal(TimeSpan.FromMilliseconds(200), clock.TotalDelay, "The delay applies on every throttled step.");
                        SafetyCheckResult third = governor.CheckStep(new SafetyStepContext(1, 1, 2));
                        TestAssertion.Equal(ThermalState.Throttling, third.State, "79°C is inside the 3°C hysteresis band and keeps throttling.");
                        SafetyCheckResult fourth = governor.CheckStep(new SafetyStepContext(1, 1, 3));
                        TestAssertion.Equal(ThermalState.Warning, fourth.State, "76°C ends throttling.");

                        TestAssertion.Equal(1, events.Count(e => e.Kind == SafetyEventKind.ThrottleStarted), "ThrottleStarted should be raised once.");
                        TestAssertion.Equal(1, events.Count(e => e.Kind == SafetyEventKind.ThrottleEnded), "ThrottleEnded should be raised once.");
                        TestAssertion.True(events.First(e => e.Kind == SafetyEventKind.ThrottleStarted).Message.Contains("GPU 82°C"), "Event message should name the reading.");
                        TestAssertion.Equal(1, governor.Statistics.ThrottleEvents, "Throttle statistics mismatch.");
                    }),

                    Case("GovernorSamplesAtInterval", "SafetyGovernor samples telemetry at the configured interval, not every step", () =>
                    {
                        FakeClock clock = new FakeClock();
                        FakeTelemetryProvider provider = new FakeTelemetryProvider(HardwareDeviceKind.NvidiaGpu, 60);
                        using SafetyGovernor governor = new SafetyGovernor(
                            SafetySettings.CreateBalanced(),
                            provider,
                            new SafetyGovernorOptions { Clock = clock, SampleInterval = TimeSpan.FromSeconds(2) });

                        for (int step = 0; step < 50; step++)
                        {
                            governor.CheckStep(new SafetyStepContext(1, 1, step));
                        }

                        TestAssertion.Equal(1, provider.ReadCount, "Steps within one interval should share a reading.");
                        clock.Advance(TimeSpan.FromSeconds(2));
                        governor.CheckStep(new SafetyStepContext(1, 1, 50));
                        TestAssertion.Equal(2, provider.ReadCount, "A new reading is taken once the interval elapses.");
                    }),

                    Case("GovernorPausesAndResumesWithHysteresis", "SafetyGovernor pauses at critical and resumes only at the cooldown target", () =>
                    {
                        FakeClock clock = new FakeClock();
                        FakeTelemetryProvider provider = new FakeTelemetryProvider(HardwareDeviceKind.NvidiaGpu, 86, 84, 75, 70);
                        List<SafetyEventArgs> events = new List<SafetyEventArgs>();
                        using SafetyGovernor governor = CreateGovernor(SafetySettings.CreateBalanced(), provider, clock, events);

                        SafetyCheckResult result = governor.CheckStep(new SafetyStepContext(1, 1, 0));

                        TestAssertion.False(result.Stop, "A pause that cools down should not stop.");
                        TestAssertion.Equal(4, provider.ReadCount, "The governor should poll until 70°C (84 and 75 are still above the 70°C target).");
                        TestAssertion.Equal(TimeSpan.FromSeconds(15), clock.TotalDelay, "Three 5-second polls should have elapsed.");
                        List<SafetyEventKind> kinds = events.Select(e => e.Kind).ToList();
                        TestAssertion.Equal(SafetyEventKind.Paused, kinds[0], "First event should be Paused.");
                        TestAssertion.Contains(SafetyEventKind.Resumed, kinds, "A Resumed event should follow.");
                        TestAssertion.Equal(1, governor.Statistics.Pauses, "Pause statistics mismatch.");
                        TestAssertion.Equal(TimeSpan.FromSeconds(15), governor.Statistics.PauseTime, "Pause time mismatch.");
                    }),

                    Case("GovernorStopsAfterMaximumPause", "SafetyGovernor checkpoints and stops when a pause lasts too long", () =>
                    {
                        FakeClock clock = new FakeClock();
                        FakeTelemetryProvider provider = new FakeTelemetryProvider(HardwareDeviceKind.NvidiaGpu, 87);
                        SafetySettings settings = SafetySettings.CreateBalanced();
                        settings.MaxPauseMinutes = 1;
                        List<SafetyEventArgs> events = new List<SafetyEventArgs>();
                        using SafetyGovernor governor = CreateGovernor(settings, provider, clock, events);

                        SafetyCheckResult result = governor.CheckStep(new SafetyStepContext(1, 1, 0));

                        TestAssertion.True(result.Stop, "A pause longer than MaxPauseMinutes should stop.");
                        TestAssertion.True(governor.ThermalStop, "The stop should be flagged as thermal.");
                        TestAssertion.Equal(TimeSpan.FromMinutes(1), clock.TotalDelay, "The governor should wait exactly the maximum pause.");
                        TestAssertion.Contains(SafetyEventKind.StillPaused, events.Select(e => e.Kind).ToList(), "Still-paused updates should be raised.");
                        TestAssertion.Equal(SafetyEventKind.Stopping, events.Last().Kind, "The last event should be Stopping.");
                    }),

                    Case("GovernorStopsAtShutdownTemperature", "SafetyGovernor asks for checkpoint-and-stop at the shutdown temperature", () =>
                    {
                        FakeClock clock = new FakeClock();
                        FakeTelemetryProvider provider = new FakeTelemetryProvider(HardwareDeviceKind.NvidiaGpu, 92);
                        List<SafetyEventArgs> events = new List<SafetyEventArgs>();
                        using SafetyGovernor governor = CreateGovernor(SafetySettings.CreateBalanced(), provider, clock, events);

                        SafetyCheckResult result = governor.CheckStep(new SafetyStepContext(2, 3, 41));

                        TestAssertion.True(result.Stop, "92°C should stop.");
                        TestAssertion.True(result.StopReason!.Contains("shutdown limit 90°C"), "Stop reason should name the limit.");
                        SafetyEventArgs stopping = events.Single(e => e.Kind == SafetyEventKind.Stopping);
                        TestAssertion.Equal(2, stopping.Epoch, "Event epoch mismatch.");
                        TestAssertion.Equal(41L, stopping.Step, "Event step mismatch.");
                    }),

                    Case("GovernorDisabledThermalProtectionIgnoresHeat", "SafetyGovernor takes no thermal action when protection is disabled", () =>
                    {
                        FakeClock clock = new FakeClock();
                        FakeTelemetryProvider provider = new FakeTelemetryProvider(HardwareDeviceKind.NvidiaGpu, 99);
                        SafetySettings settings = SafetySettings.CreateBalanced();
                        settings.ThermalProtectionEnabled = false;
                        using SafetyGovernor governor = CreateGovernor(settings, provider, clock, new List<SafetyEventArgs>());

                        TestAssertion.False(governor.CheckStep(new SafetyStepContext(1, 1, 0)).Stop, "Disabled protection should not stop.");
                        TestAssertion.Equal(0, provider.ReadCount, "Disabled protection should not read telemetry.");
                    }),

                    Case("GovernorPeriodicCheckpointDue", "SafetyGovernor reports periodic checkpoints at the configured interval", () =>
                    {
                        FakeClock clock = new FakeClock();
                        SafetySettings settings = SafetySettings.CreateBalanced();
                        settings.CheckpointIntervalMinutes = 1;
                        using SafetyGovernor governor = new SafetyGovernor(settings, NullTelemetryProvider.Instance, new SafetyGovernorOptions { Clock = clock, CheckpointDirectory = "unused" });

                        TestAssertion.False(governor.CheckStep(new SafetyStepContext(1, 1, 0)).CheckpointDue, "No checkpoint at the start.");
                        clock.Advance(TimeSpan.FromSeconds(59));
                        TestAssertion.False(governor.CheckStep(new SafetyStepContext(1, 1, 1)).CheckpointDue, "No checkpoint before the interval.");
                        clock.Advance(TimeSpan.FromSeconds(2));
                        TestAssertion.True(governor.CheckStep(new SafetyStepContext(1, 1, 2)).CheckpointDue, "Checkpoint due after the interval.");
                        TestAssertion.False(governor.CheckStep(new SafetyStepContext(1, 1, 3)).CheckpointDue, "The interval restarts after a checkpoint.");
                    }),

                    Case("GovernorEpochCooldown", "SafetyGovernor cools down between epochs, ending early once cool", () =>
                    {
                        SafetySettings settings = SafetySettings.CreateBalanced();
                        settings.EpochCooldownSeconds = 30;

                        // Hot at epoch end: poll every 5 s until at or below the 70°C target.
                        FakeClock hotClock = new FakeClock();
                        List<SafetyEventArgs> events = new List<SafetyEventArgs>();
                        using (SafetyGovernor hot = CreateGovernor(settings, new FakeTelemetryProvider(HardwareDeviceKind.NvidiaGpu, 82, 78, 73, 69), hotClock, events))
                        {
                            TestAssertion.True(hot.CompleteEpoch(1, 3), "Cooldown should complete.");
                            TestAssertion.Equal(TimeSpan.FromSeconds(15), hotClock.TotalDelay, "Cooldown should end when 69°C is read.");
                            TestAssertion.Contains(SafetyEventKind.CooldownStarted, events.Select(e => e.Kind).ToList(), "CooldownStarted expected.");
                            TestAssertion.Contains(SafetyEventKind.CooldownEnded, events.Select(e => e.Kind).ToList(), "CooldownEnded expected.");
                        }

                        // No telemetry: the full cooldown is waited.
                        FakeClock blindClock = new FakeClock();
                        using (SafetyGovernor blind = CreateGovernor(settings, NullTelemetryProvider.Instance, blindClock, new List<SafetyEventArgs>()))
                        {
                            blind.CompleteEpoch(1, 3);
                            TestAssertion.Equal(TimeSpan.FromSeconds(30), blindClock.TotalDelay, "Without telemetry the full cooldown applies.");
                        }

                        // Already cool, or the last epoch: no wait.
                        FakeClock coolClock = new FakeClock();
                        using (SafetyGovernor cool = CreateGovernor(settings, new FakeTelemetryProvider(HardwareDeviceKind.NvidiaGpu, 55), coolClock, new List<SafetyEventArgs>()))
                        {
                            cool.CompleteEpoch(1, 3);
                            cool.CompleteEpoch(3, 3);
                            TestAssertion.Equal(TimeSpan.Zero, coolClock.TotalDelay, "A cool device or the final epoch needs no cooldown.");
                        }

                        // Thermal pressure only (macOS): fair counts as cool.
                        FakeClock macClock = new FakeClock();
                        using (SafetyGovernor mac = CreateGovernor(settings, new FakeTelemetryProvider(Pressure(ThermalPressureLevel.Serious), Pressure(ThermalPressureLevel.Fair)), macClock, new List<SafetyEventArgs>()))
                        {
                            mac.CompleteEpoch(1, 2);
                            TestAssertion.Equal(TimeSpan.FromSeconds(5), macClock.TotalDelay, "Cooldown should end when pressure drops to fair.");
                        }
                    }),

                    Case("GovernorTokensPerSecondCap", "SafetyGovernor paces generation to the tokens-per-second cap", () =>
                    {
                        FakeClock clock = new FakeClock();
                        SafetySettings settings = SafetySettings.CreateBalanced();
                        settings.MaxTokensPerSecond = 10;
                        settings.GenerationTimeoutSeconds = 0;
                        List<SafetyEventArgs> events = new List<SafetyEventArgs>();
                        using SafetyGovernor governor = CreateGovernor(settings, NullTelemetryProvider.Instance, clock, events);

                        governor.BeginGeneration();
                        for (int token = 0; token <= 20; token++)
                        {
                            TestAssertion.False(governor.CheckToken(token).Stop, "Rate limiting must not stop generation.");
                        }

                        TestAssertion.Equal(TimeSpan.FromSeconds(2), clock.Elapsed, "20 tokens at 10 tok/s should take 2 seconds.");
                        TestAssertion.Equal(1, events.Count(e => e.Kind == SafetyEventKind.RateLimited), "RateLimited should be raised once.");
                    }),

                    Case("GovernorGenerationTimeout", "SafetyGovernor stops generation at the timeout", () =>
                    {
                        FakeClock clock = new FakeClock();
                        SafetySettings settings = SafetySettings.CreateBalanced();
                        settings.MaxTokensPerSecond = 0;
                        settings.GenerationTimeoutSeconds = 3;
                        List<SafetyEventArgs> events = new List<SafetyEventArgs>();
                        using SafetyGovernor governor = CreateGovernor(settings, NullTelemetryProvider.Instance, clock, events);

                        governor.BeginGeneration();
                        int stoppedAt = -1;
                        for (int token = 0; token < 100; token++)
                        {
                            if (governor.CheckToken(token).Stop)
                            {
                                stoppedAt = token;
                                break;
                            }

                            clock.Advance(TimeSpan.FromSeconds(1));
                        }

                        TestAssertion.Equal(3, stoppedAt, "Generation should stop once 3 seconds have elapsed.");
                        TestAssertion.Contains(SafetyEventKind.GenerationTimeout, events.Select(e => e.Kind).ToList(), "GenerationTimeout expected.");
                        TestAssertion.False(governor.ThermalStop, "A timeout is not a thermal stop.");
                    }),

                    Case("GovernorGenerationThermalCheckInterval", "SafetyGovernor checks temperature every N generated tokens", () =>
                    {
                        FakeClock clock = new FakeClock();
                        SafetySettings settings = SafetySettings.CreateBalanced();
                        settings.InferenceThermalCheckInterval = 10;
                        settings.GenerationTimeoutSeconds = 0;
                        settings.MaxTokensPerSecond = 0;
                        FakeTelemetryProvider provider = new FakeTelemetryProvider(HardwareDeviceKind.NvidiaGpu, 60, 60, 95);
                        using SafetyGovernor governor = CreateGovernor(settings, provider, clock, new List<SafetyEventArgs>());

                        governor.BeginGeneration();
                        int stoppedAt = -1;
                        for (int token = 0; token < 100; token++)
                        {
                            if (governor.CheckToken(token).Stop)
                            {
                                stoppedAt = token;
                                break;
                            }
                        }

                        TestAssertion.Equal(20, stoppedAt, "Readings at tokens 0, 10 and 20; the third (95°C) stops.");
                        TestAssertion.Equal(3, provider.ReadCount, "Only every 10th token should read telemetry.");
                        TestAssertion.True(governor.ThermalStop, "Shutdown temperature is a thermal stop.");
                    }),

                    Case("GovernorWritesThermalLog", "SafetyGovernor appends events and readings to the thermal log", () =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_thermal_log");
                        string logPath = Path.Combine(scope.PathValue, "logs", "thermal.log");
                        FakeClock clock = new FakeClock();
                        using (SafetyGovernor governor = new SafetyGovernor(
                            SafetySettings.CreateBalanced(),
                            new FakeTelemetryProvider(HardwareDeviceKind.NvidiaGpu, 83),
                            new SafetyGovernorOptions { Clock = clock, SampleInterval = TimeSpan.Zero, ThermalLogPath = logPath }))
                        {
                            governor.CheckStep(new SafetyStepContext(1, 1, 0));
                        }

                        string log = File.ReadAllText(logPath);
                        TestAssertion.True(log.Contains("[START]"), "Log should have a start line.");
                        TestAssertion.True(log.Contains("[SAMPLE]") && log.Contains("GPU 83°C"), "Log should record readings.");
                        TestAssertion.True(log.Contains("[THROTTLESTARTED]"), "Log should record the throttle event.");
                        TestAssertion.True(log.Contains("[END]"), "Log should have a summary line.");
                    }),

                    Case("GovernorPowerLimit", "SafetyGovernor applies, restores or explains power limits", () =>
                    {
                        SafetySettings settings = SafetySettings.CreateBalanced();
                        settings.PowerLimitWatts = 200;

                        List<SafetyEventArgs> unsupported = new List<SafetyEventArgs>();
                        using (SafetyGovernor governor = CreateGovernor(settings, new FakeTelemetryProvider(HardwareDeviceKind.Cpu, 50), new FakeClock(), unsupported))
                        {
                            governor.CheckStep(new SafetyStepContext(1, 1, 0));
                        }

                        TestAssertion.True(unsupported.Any(e => e.Kind == SafetyEventKind.Warning && e.Message.Contains("--power-limit-watts=200 ignored")), "Unsupported devices should explain the ignored limit.");

                        FakePowerTelemetryProvider denied = new FakePowerTelemetryProvider(allow: false);
                        List<SafetyEventArgs> deniedEvents = new List<SafetyEventArgs>();
                        using (SafetyGovernor governor = CreateGovernor(settings, new CompositeTelemetryProvider(new IHardwareTelemetryProvider[] { denied }), new FakeClock(), deniedEvents))
                        {
                            governor.CheckStep(new SafetyStepContext(1, 1, 0));
                        }

                        TestAssertion.True(deniedEvents.Any(e => e.Kind == SafetyEventKind.Warning && e.Message.Contains("administrator")), "A permission failure should degrade to a warning.");

                        FakePowerTelemetryProvider allowed = new FakePowerTelemetryProvider(allow: true);
                        List<SafetyEventArgs> allowedEvents = new List<SafetyEventArgs>();
                        settings.PowerLimitWatts = 0;
                        settings.EcoMode = true;
                        using (SafetyGovernor governor = CreateGovernor(settings, new CompositeTelemetryProvider(new IHardwareTelemetryProvider[] { allowed }), new FakeClock(), allowedEvents))
                        {
                            governor.CheckStep(new SafetyStepContext(1, 1, 0));
                        }

                        TestAssertion.Equal(2, allowed.Requests.Count, "Eco mode should set the limit and restore it on dispose.");
                        TestAssertion.Equal(210, allowed.Requests[0], "Eco mode should cap at 70% of the 300 W default.");
                        TestAssertion.Equal(250, allowed.Requests[1], "The previous 250 W limit should be restored.");
                    }),

                    Case("TrainingThrottleEndToEnd", "LanguageModel training throttles through the governor and completes", () =>
                    {
                        DeviceManager.Reset();
                        using TestPathScope scope = new TestPathScope("prima_governor_throttle");
                        SyntheticDataGenerator.GenerateTrainingData(scope.PathValue, numberOfFiles: 1, sentencesPerFile: 10);

                        FakeClock clock = new FakeClock();
                        List<SafetyEventArgs> events = new List<SafetyEventArgs>();
                        using SafetyGovernor governor = CreateGovernor(SafetySettings.CreateBalanced(), new FakeTelemetryProvider(HardwareDeviceKind.NvidiaGpu, 60, 83), clock, events);
                        using LanguageModel model = new LanguageModel(PrimaTrainingSuites.CreateTinyConfiguration("ThrottleModel")) { SafetyGovernor = governor };

                        model.Train(new TextDataLoader(scope.PathValue), progressCallback: null, cancellationToken: CancellationToken.None, progressIntervalMs: 1000);

                        TestAssertion.True(model.SafetyStopReason == null, "Throttling should not stop training.");
                        TestAssertion.Contains(SafetyEventKind.ThrottleStarted, events.Select(e => e.Kind).ToList(), "Training should have throttled.");
                        TestAssertion.True(clock.TotalDelay > TimeSpan.Zero, "Throttle delays should have been applied between batches.");
                        DeviceManager.Reset();
                    }),

                    Case("TrainingCheckpointAndStopEndToEnd", "LanguageModel training saves a checkpoint and stops at the shutdown temperature", () =>
                    {
                        DeviceManager.Reset();
                        using TestPathScope scope = new TestPathScope("prima_governor_stop");
                        string data = Path.Combine(scope.PathValue, "data");
                        string checkpoints = Path.Combine(scope.PathValue, "checkpoints");
                        SyntheticDataGenerator.GenerateTrainingData(data, numberOfFiles: 1, sentencesPerFile: 10);

                        List<SafetyEventArgs> events = new List<SafetyEventArgs>();
                        using SafetyGovernor governor = new SafetyGovernor(
                            SafetySettings.CreateBalanced(),
                            new FakeTelemetryProvider(HardwareDeviceKind.NvidiaGpu, 60, 60, 95),
                            new SafetyGovernorOptions { Clock = new FakeClock(), SampleInterval = TimeSpan.Zero, CheckpointDirectory = checkpoints });
                        governor.SafetyEvent += (_, e) => events.Add(e);
                        ModelConfiguration configuration = PrimaTrainingSuites.CreateTinyConfiguration("StopModel");
                        configuration.Epochs = 3;
                        List<string> messages = new List<string>();
                        using LanguageModel model = new LanguageModel(configuration) { SafetyGovernor = governor };

                        model.Train(new TextDataLoader(data), messages.Add, CancellationToken.None, 1000);

                        TestAssertion.NotNull(model.SafetyStopReason, "Training should report the safety stop.");
                        string checkpoint = TestAssertion.NotNull(model.LastCheckpointPath, "A checkpoint should be saved before stopping.");
                        TestAssertion.True(checkpoint.EndsWith("StopModel-epoch1-step2-safety-stop", StringComparison.Ordinal), "Checkpoint should be taken at step 2: " + checkpoint);
                        TestAssertion.True(File.Exists(Path.Combine(checkpoint, "model.bin")), "Checkpoint should contain weights.");
                        TestAssertion.True(File.Exists(Path.Combine(checkpoint, "model.json")), "Checkpoint should contain loadable metadata.");
                        TestAssertion.True(File.Exists(Path.Combine(checkpoint, "checkpoint.json")), "Checkpoint should contain checkpoint metadata.");
                        TrainingCheckpoint loaded = TrainingCheckpoint.Load(checkpoint);
                        TestAssertion.True(loaded.Metadata.IsThermalCheckpoint, "Checkpoint should be flagged as thermal.");
                        TestAssertion.Equal(95, loaded.Metadata.LastGpuTemperature ?? 0, "Checkpoint should record the temperature.");
                        TestAssertion.True(messages.Any(m => m.StartsWith("Training stopped for safety", StringComparison.Ordinal)), "Progress should report the stop.");
                        TestAssertion.False(messages.Contains("Training complete."), "Training should not report completion.");
                        List<SafetyEventKind> kinds = events.Select(e => e.Kind).ToList();
                        TestAssertion.True(kinds.IndexOf(SafetyEventKind.Stopping) < kinds.IndexOf(SafetyEventKind.CheckpointSaved), "Stopping should precede CheckpointSaved.");

                        // The checkpoint loads like any model.
                        using LanguageModel restored = ModelSerializer.CreateModelFromMetadata(ModelSerializer.LoadMetadata(Path.Combine(checkpoint, "model.json")));
                        restored.AutomaticSafety = false;
                        restored.Load(Path.Combine(checkpoint, "model.bin"));
                        TestAssertion.True(!string.IsNullOrEmpty(restored.Generate("The ", maxLength: 3, temperature: 0.8f)), "Restored checkpoint should generate.");
                        DeviceManager.Reset();
                    }),

                    Case("TrainingPeriodicCheckpointsArePruned", "LanguageModel training writes periodic checkpoints and keeps the newest", () =>
                    {
                        DeviceManager.Reset();
                        using TestPathScope scope = new TestPathScope("prima_governor_periodic");
                        string data = Path.Combine(scope.PathValue, "data");
                        string checkpoints = Path.Combine(scope.PathValue, "checkpoints");
                        SyntheticDataGenerator.GenerateTrainingData(data, numberOfFiles: 1, sentencesPerFile: 10);

                        SafetySettings settings = SafetySettings.CreateBalanced();
                        settings.CheckpointIntervalMinutes = 1;
                        FakeClock clock = new FakeClock { AdvancePerRead = TimeSpan.FromSeconds(10) };
                        using SafetyGovernor governor = new SafetyGovernor(
                            settings,
                            NullTelemetryProvider.Instance,
                            new SafetyGovernorOptions { Clock = clock, CheckpointDirectory = checkpoints, CheckpointsToKeep = 2 });
                        int saved = 0;
                        List<string> eventLog = new List<string>();
                        governor.SafetyEvent += (_, e) =>
                        {
                            saved += e.Kind == SafetyEventKind.CheckpointSaved ? 1 : 0;
                            eventLog.Add(e.Kind + ": " + e.Message);
                        };
                        using LanguageModel model = new LanguageModel(PrimaTrainingSuites.CreateTinyConfiguration("PeriodicModel")) { SafetyGovernor = governor };

                        model.Train(new TextDataLoader(data), null, CancellationToken.None, 1000);

                        TestAssertion.True(saved >= 3, $"Several periodic checkpoints should be saved (saved {saved}; events: {string.Join(" / ", eventLog)}).");
                        TestAssertion.Equal(2, Directory.GetDirectories(checkpoints, "*-periodic").Length, "Only the two newest periodic checkpoints should remain.");
                        TestAssertion.True(model.SafetyStopReason == null, "Periodic checkpoints should not stop training.");
                        DeviceManager.Reset();
                    }),

                    Case("CpuRunWithNullProviderProceeds", "CPU training and generation with no telemetry proceed normally", () =>
                    {
                        DeviceManager.Reset();
                        using TestPathScope scope = new TestPathScope("prima_governor_null");
                        SyntheticDataGenerator.GenerateTrainingData(scope.PathValue, numberOfFiles: 1, sentencesPerFile: 10);

                        SafetySettings settings = SafetySettings.CreateBalanced();
                        settings.EpochCooldownSeconds = 0;
                        List<SafetyEventArgs> events = new List<SafetyEventArgs>();
                        using SafetyGovernor governor = CreateGovernor(settings, NullTelemetryProvider.Instance, new FakeClock(), events);
                        ModelConfiguration configuration = PrimaTrainingSuites.CreateTinyConfiguration("NullProviderModel");
                        configuration.Epochs = 2;
                        List<string> messages = new List<string>();
                        using LanguageModel model = new LanguageModel(configuration) { SafetyGovernor = governor };

                        model.Train(new TextDataLoader(scope.PathValue), messages.Add, CancellationToken.None, 1000);
                        string output = model.Generate("The ", maxLength: 5, temperature: 0.8f);

                        TestAssertion.True(messages.Contains("Training complete."), "Training should complete.");
                        TestAssertion.True(model.SafetyStopReason == null, "No safety stop expected.");
                        TestAssertion.True(model.LastGenerationStopReason == null, "Generation should run to completion.");
                        TestAssertion.True(output.StartsWith("The ", StringComparison.Ordinal), "Generation should return the prompt and continuation.");
                        TestAssertion.Equal(0, events.Count(e => e.IsAlert), "No safety alerts expected without telemetry.");
                        DeviceManager.Reset();
                    }),

                    Case("GenerationHonorsRateCapAndTimeout", "LanguageModel generation applies the tokens-per-second cap and the timeout", () =>
                    {
                        DeviceManager.Reset();
                        ModelConfiguration configuration = PrimaTrainingSuites.CreateTinyConfiguration("GenerationSafetyModel");
                        using LanguageModel model = new LanguageModel(configuration);
                        model.Initialize();

                        SafetySettings capped = SafetySettings.CreateBalanced();
                        capped.MaxTokensPerSecond = 5;
                        capped.GenerationTimeoutSeconds = 0;
                        FakeClock clock = new FakeClock();
                        using (SafetyGovernor governor = CreateGovernor(capped, NullTelemetryProvider.Instance, clock, new List<SafetyEventArgs>()))
                        {
                            model.SafetyGovernor = governor;
                            int tokens = model.GenerateStreaming("The ", maxLength: 10, temperature: 0.8f).Count();
                            TestAssertion.True(clock.Elapsed >= TimeSpan.FromSeconds((tokens - 1) / 5.0), $"{tokens} tokens at 5 tok/s should be paced (elapsed {clock.Elapsed}).");
                        }

                        SafetySettings timed = SafetySettings.CreateBalanced();
                        timed.MaxTokensPerSecond = 0;
                        timed.GenerationTimeoutSeconds = 2;
                        FakeClock slowClock = new FakeClock { AdvancePerRead = TimeSpan.FromMilliseconds(500) };
                        using (SafetyGovernor governor = CreateGovernor(timed, NullTelemetryProvider.Instance, slowClock, new List<SafetyEventArgs>()))
                        {
                            model.SafetyGovernor = governor;
                            List<string> pieces = new List<string>();
                            model.GenerateWithCallback("The ", pieces.Add, maxLength: 200, temperature: 0.8f);
                            TestAssertion.True(pieces.Count < 200, "The timeout should stop generation early.");
                            TestAssertion.True(model.LastGenerationStopReason != null && model.LastGenerationStopReason.Contains("timeout"), "Stop reason should mention the timeout.");
                        }

                        model.SafetyGovernor = null;
                        DeviceManager.Reset();
                    }),

                    Case("ScriptedTelemetryParsesScripts", "ScriptedTelemetryProvider parses temperature and pressure scripts", () =>
                    {
                        ScriptedTelemetryProvider provider = ScriptedTelemetryProvider.Parse("60x2, serious, none, 95");
                        TestAssertion.Equal(60.0, provider.Read()!.TemperatureCelsius ?? 0, "First reading.");
                        TestAssertion.Equal(60.0, provider.Read()!.TemperatureCelsius ?? 0, "Repeated reading.");
                        TestAssertion.Equal(ThermalPressureLevel.Serious, provider.Read()!.ThermalPressure, "Pressure reading.");
                        TestAssertion.True(provider.Read() == null, "'none' means no reading.");
                        TestAssertion.Equal(95.0, provider.Read()!.TemperatureCelsius ?? 0, "Last reading.");
                        TestAssertion.Equal(95.0, provider.Read()!.TemperatureCelsius ?? 0, "The last reading repeats.");
                        TestAssertion.Throws<FormatException>(() => ScriptedTelemetryProvider.Parse("hot"), "Unknown entries should be rejected.");
                    }),

                    Case("CompositeTelemetryMergesPressure", "CompositeTelemetryProvider uses the first available provider and merges pressure", () =>
                    {
                        using CompositeTelemetryProvider composite = new CompositeTelemetryProvider(new IHardwareTelemetryProvider[]
                        {
                            NullTelemetryProvider.Instance,
                            new FakeTelemetryProvider(HardwareDeviceKind.NvidiaGpu, 70),
                            new FakeTelemetryProvider(Pressure(ThermalPressureLevel.Serious)),
                        });

                        HardwareTelemetrySnapshot reading = TestAssertion.NotNull(composite.Read(), "Composite should read.");
                        TestAssertion.Equal(HardwareDeviceKind.NvidiaGpu, composite.DeviceKind, "Primary should be the first available provider.");
                        TestAssertion.Equal(70.0, reading.TemperatureCelsius ?? 0, "Temperature from the primary.");
                        TestAssertion.Equal(ThermalPressureLevel.Serious, reading.ThermalPressure, "Pressure merged from the secondary.");

                        using CompositeTelemetryProvider empty = new CompositeTelemetryProvider(new IHardwareTelemetryProvider[] { NullTelemetryProvider.Instance });
                        TestAssertion.False(empty.IsAvailable, "Nothing available.");
                        TestAssertion.True(empty.Read() == null, "No reading.");
                    }),

                    Case("VendorParsersNormalizeReadings", "AMD, macOS and Windows telemetry parsers normalize readings", () =>
                    {
                        HardwareTelemetrySnapshot amd = TestAssertion.NotNull(AmdTelemetryProvider.ParseAmdSmiJson(
                            "[{\"gpu\":0,\"usage\":{\"gfx_activity\":{\"value\":97,\"unit\":\"%\"}},\"power\":{\"socket_power\":{\"value\":212,\"unit\":\"W\"}},\"temperature\":{\"edge\":{\"value\":71,\"unit\":\"C\"},\"hotspot\":{\"value\":88,\"unit\":\"C\"}},\"mem_usage\":{\"total_vram\":{\"value\":24560,\"unit\":\"MB\"},\"used_vram\":{\"value\":8000,\"unit\":\"MB\"}}}]"),
                            "amd-smi JSON should parse.");
                        TestAssertion.Equal(71.0, amd.TemperatureCelsius ?? 0, "amd-smi edge temperature.");
                        TestAssertion.Equal(212.0, amd.PowerWatts ?? 0, "amd-smi power.");
                        TestAssertion.Equal(97.0, amd.UtilizationPercent ?? 0, "amd-smi utilization.");
                        TestAssertion.Equal(24560L, amd.MemoryTotalMb ?? 0, "amd-smi VRAM.");

                        HardwareTelemetrySnapshot rocm = TestAssertion.NotNull(AmdTelemetryProvider.ParseRocmSmiJson(
                            "{\"card0\": {\"Temperature (Sensor edge) (C)\": \"45.0\", \"Temperature (Sensor junction) (C)\": \"50.0\", \"Average Graphics Package Power (W)\": \"35.0\", \"GPU use (%)\": \"12\", \"VRAM Total Memory (B)\": \"17163091968\", \"VRAM Total Used Memory (B)\": \"1073741824\"}}"),
                            "rocm-smi JSON should parse.");
                        TestAssertion.Equal(45.0, rocm.TemperatureCelsius ?? 0, "rocm-smi edge temperature.");
                        TestAssertion.Equal(35.0, rocm.PowerWatts ?? 0, "rocm-smi power.");
                        TestAssertion.Equal(1024L, rocm.MemoryUsedMb ?? 0, "rocm-smi VRAM used.");
                        TestAssertion.True(AmdTelemetryProvider.ParseAmdSmiJson("not json") == null, "Invalid JSON yields no reading.");

                        TestAssertion.Equal(ThermalPressureLevel.Nominal, MacOsTelemetryProvider.ParsePmsetTherm("Note: No thermal warning level has been recorded\nNote: No performance warning level has been recorded\n"), "pmset nominal.");
                        TestAssertion.Equal(ThermalPressureLevel.Serious, MacOsTelemetryProvider.ParsePmsetTherm("CPU_Scheduler_Limit \t= 100\nCPU_Available_CPUs \t= 8\nCPU_Speed_Limit \t= 60\n"), "pmset speed limit 60%.");
                        TestAssertion.Equal(ThermalPressureLevel.Unknown, MacOsTelemetryProvider.ParsePmsetTherm(string.Empty), "pmset empty.");

                        double? windows = WindowsThermalTelemetryProvider.ParseTypeperfCsv(
                            "\r\n\"(PDH-CSV 4.0)\",\"\\\\PC\\Thermal Zone Information(\\_TZ.TZ00)\\Temperature\",\"\\\\PC\\Thermal Zone Information(\\_TZ.TZ01)\\Temperature\"\r\n\"12/20/2026 10:00:00.000\",\"301\",\"335\"\r\nThe command completed successfully.\r\n");
                        TestAssertion.Equal(61.9, windows ?? 0, "typeperf hottest zone in Celsius.");
                    }),

                    Case("LinuxThermalProviderReadsSysfs", "LinuxThermalTelemetryProvider reads hwmon and thermal zones from sysfs", () =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_fake_sysfs");
                        string hwmon = Path.Combine(scope.PathValue, "class", "hwmon", "hwmon2");
                        Directory.CreateDirectory(hwmon);
                        File.WriteAllText(Path.Combine(hwmon, "name"), "k10temp\n");
                        File.WriteAllText(Path.Combine(hwmon, "temp1_input"), "61500\n");
                        File.WriteAllText(Path.Combine(hwmon, "temp2_input"), "67250\n");
                        string other = Path.Combine(scope.PathValue, "class", "hwmon", "hwmon0");
                        Directory.CreateDirectory(other);
                        File.WriteAllText(Path.Combine(other, "name"), "nvme\n");
                        File.WriteAllText(Path.Combine(other, "temp1_input"), "99000\n");

                        using LinuxThermalTelemetryProvider provider = new LinuxThermalTelemetryProvider(scope.PathValue);
                        TestAssertion.True(provider.IsAvailable, "k10temp should be found.");
                        HardwareTelemetrySnapshot reading = TestAssertion.NotNull(provider.Read(), "Reading expected.");
                        TestAssertion.Equal(67.3, reading.TemperatureCelsius ?? 0, "Hottest CPU sensor, ignoring the NVMe drive.");
                        TestAssertion.Equal(HardwareDeviceKind.Cpu, reading.DeviceKind, "CPU device kind.");

                        using TestPathScope zones = new TestPathScope("prima_fake_zones");
                        string zone = Path.Combine(zones.PathValue, "class", "thermal", "thermal_zone0");
                        Directory.CreateDirectory(zone);
                        File.WriteAllText(Path.Combine(zone, "type"), "x86_pkg_temp\n");
                        File.WriteAllText(Path.Combine(zone, "temp"), "55000\n");
                        using LinuxThermalTelemetryProvider zoneProvider = new LinuxThermalTelemetryProvider(zones.PathValue);
                        TestAssertion.Equal(55.0, zoneProvider.Read()?.TemperatureCelsius ?? 0, "Thermal zone fallback.");

                        using TestPathScope empty = new TestPathScope("prima_fake_empty");
                        TestAssertion.False(new LinuxThermalTelemetryProvider(empty.PathValue).IsAvailable, "No sensors, not available.");
                    }),

                    Case("MacOsProviderReportsThermalPressure", "MacOsTelemetryProvider reports thermal pressure on macOS without root", () =>
                    {
                        using MacOsTelemetryProvider provider = new MacOsTelemetryProvider();
                        if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
                        {
                            TestAssertion.False(provider.IsAvailable, "Only available on macOS.");
                            return;
                        }

                        TestAssertion.True(provider.IsAvailable, "Available on macOS.");
                        HardwareTelemetrySnapshot reading = TestAssertion.NotNull(provider.Read(), "macOS should report thermal pressure.");
                        TestAssertion.True(reading.ThermalPressure != ThermalPressureLevel.Unknown, "Pressure level expected.");
                        TestAssertion.False(reading.HasTemperature, "No temperature without root.");
                    }),

                    Case("TextBatchCountsMatchBatchesRun", "TextDataLoader batch counts match the batches created in both modes", () =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_batch_counts");
                        TextDataLoader loader = new TextDataLoader(scope.PathValue);
                        ByteTokenizer tokenizer = new ByteTokenizer();
                        string text = string.Concat(Enumerable.Repeat("The quick brown fox jumps over the lazy dog. ", 20));

                        int sequences = loader.GetSequenceCount(text, tokenizer, contextSize: 16);
                        int tokens = tokenizer.EncodeWithSpecialTokens(text).Length;
                        TestAssertion.Equal(tokens - 16, sequences, "Non-streaming mode has one sequence per token offset.");
                        int batches = loader.CreateTrainingBatches(text, tokenizer, 16, 8).Count();
                        TestAssertion.Equal(batches, loader.GetBatchCount(text, tokenizer, 16, 8, streaming: false), "Non-streaming batch count.");
                        TestAssertion.Equal((sequences + 7) / 8, batches, "Batches cover every sequence.");

                        int streamingBatches = loader.CreateStreamingTrainingBatches(text, tokenizer, 16, 8, 4).Count();
                        TestAssertion.Equal(streamingBatches, loader.GetBatchCount(text, tokenizer, 16, 8, streaming: true, overlap: 4), "Streaming batch count.");
                        TestAssertion.True(streamingBatches < batches, "Streaming makes far fewer batches.");
                        TestAssertion.Equal(0, loader.GetSequenceCount("short", tokenizer, 16), "Too-short text yields no sequences.");
                        TestAssertion.Equal(0, TextDataLoader.CountBatches(0, 8), "No sequences, no batches.");
                    }),

                    Case("TrainingReportsExactBatchTotals", "Training progress totals equal batches run for text, streaming, JSONL and fine-tuning", () =>
                    {
                        DeviceManager.Reset();
                        using TestPathScope scope = new TestPathScope("prima_progress_totals");
                        string text = Path.Combine(scope.PathValue, "text");
                        string jsonl = Path.Combine(scope.PathValue, "jsonl");
                        SyntheticDataGenerator.GenerateTrainingData(text, numberOfFiles: 2, sentencesPerFile: 8);
                        SyntheticDataGenerator.GenerateJsonlData(jsonl);

                        ModelConfiguration configuration = PrimaTrainingSuites.CreateTinyConfiguration("TotalsModel");
                        configuration.BatchSize = 8;
                        using LanguageModel model = new LanguageModel(configuration) { AutomaticSafety = false };

                        List<string> textLines = AssertTotals(model, (m, report) => m.Train(new TextDataLoader(text), report, CancellationToken.None, 1000), "text", expectedUnits: 2);

                        TextDataLoader textLoader = new TextDataLoader(text);
                        int expectedFirst = textLoader.GetBatchCount(File.ReadAllText(textLoader.GetTextFiles()[0].FullName), model.Tokenizer, 16, 8, streaming: false);
                        Match first = FinalProgress.Match(textLines[0]);
                        TestAssertion.Equal(expectedFirst, ParseInt(first.Groups["total"].Value), "Reported total should equal GetBatchCount.");

                        configuration.UseStreamingBatches = true;
                        configuration.SlidingWindowOverlap = 4;
                        AssertTotals(model, (m, report) => m.Train(new TextDataLoader(text), report, CancellationToken.None, 1000), "streaming", expectedUnits: 2);
                        configuration.UseStreamingBatches = false;
                        configuration.SlidingWindowOverlap = 0;

                        ModelConfiguration jsonlConfiguration = PrimaTrainingSuites.CreateTinyConfiguration("TotalsJsonlModel");
                        jsonlConfiguration.ContextSize = 8;
                        jsonlConfiguration.BatchSize = 8;
                        using LanguageModel jsonlModel = new LanguageModel(jsonlConfiguration) { AutomaticSafety = false };
                        StructuredTrainingOptions options = new StructuredTrainingOptions { Split = "train" };
                        AssertTotals(jsonlModel, (m, report) => m.Train(new StructuredDataLoader(jsonl), options, report, CancellationToken.None, 1000), "jsonl", expectedUnits: 2);

                        // Fine-tuning: continue training a saved model on text (the same Train path on a loaded model).
                        string modelPath = Path.Combine(scope.PathValue, "base.bin");
                        jsonlModel.Save(modelPath);
                        ModelSerializer.SaveMetadata(jsonlModel, Path.ChangeExtension(modelPath, ".json"));
                        using LanguageModel fineTune = ModelSerializer.CreateModelFromMetadata(ModelSerializer.LoadMetadata(Path.ChangeExtension(modelPath, ".json")));
                        fineTune.AutomaticSafety = false;
                        fineTune.Load(modelPath);
                        AssertTotals(fineTune, (m, report) => m.Train(new TextDataLoader(text), report, CancellationToken.None, 1000), "fine-tuning", expectedUnits: 2);
                        DeviceManager.Reset();
                    }),
                });
        }

        private static List<string> AssertTotals(LanguageModel model, Action<LanguageModel, Action<string>> train, string label, int expectedUnits)
        {
            List<string> lines = new List<string>();
            object sync = new object();
            train(model, line =>
            {
                lock (sync)
                {
                    lines.Add(line);
                }
            });

            List<string> finals = lines.Where(l => l.StartsWith("\r", StringComparison.Ordinal) && l.EndsWith("\n", StringComparison.Ordinal)).ToList();
            TestAssertion.Equal(expectedUnits, finals.Count, $"{label}: one completed progress line per file/record.");
            foreach (string line in finals)
            {
                Match match = FinalProgress.Match(line);
                TestAssertion.True(match.Success, $"{label}: unexpected progress line '{line.Trim()}'.");
                TestAssertion.Equal(ParseInt(match.Groups["total"].Value), ParseInt(match.Groups["done"].Value), $"{label}: batches run should equal the reported total.");
            }

            return finals;
        }

        private static int ParseInt(string value) => int.Parse(value.Replace(",", string.Empty), NumberStyles.Integer, CultureInfo.InvariantCulture);

        private static TestCaseDescriptor Case(string caseId, string displayName, Action body)
        {
            return new TestCaseDescriptor(
                suiteId: "Governor",
                caseId: caseId,
                displayName: displayName,
                executeAsync: ct =>
                {
                    ct.ThrowIfCancellationRequested();
                    body();
                    return Task.CompletedTask;
                });
        }

        private static SafetyGovernor CreateGovernor(SafetySettings settings, IHardwareTelemetryProvider provider, FakeClock clock, List<SafetyEventArgs> events)
        {
            SafetyGovernor governor = new SafetyGovernor(
                settings,
                provider,
                new SafetyGovernorOptions { Clock = clock, SampleInterval = TimeSpan.Zero });
            governor.SafetyEvent += (_, e) => events.Add(e);
            return governor;
        }

        private static HardwareTelemetrySnapshot Gpu(double celsius) => new HardwareTelemetrySnapshot { Source = "test", DeviceKind = HardwareDeviceKind.NvidiaGpu, TemperatureCelsius = celsius };

        private static HardwareTelemetrySnapshot Cpu(double celsius) => new HardwareTelemetrySnapshot { Source = "test", DeviceKind = HardwareDeviceKind.Cpu, TemperatureCelsius = celsius };

        private static HardwareTelemetrySnapshot Pressure(ThermalPressureLevel level) => new HardwareTelemetrySnapshot { Source = "test", DeviceKind = HardwareDeviceKind.AppleSoc, ThermalPressure = level };

        /// <summary>Virtual clock: delays advance time instantly and are recorded.</summary>
        internal sealed class FakeClock : ISafetyClock
        {
            private TimeSpan _now;

            public TimeSpan TotalDelay { get; private set; }

            public TimeSpan AdvancePerRead { get; set; }

            public TimeSpan Elapsed
            {
                get
                {
                    _now += AdvancePerRead;
                    return _now;
                }
            }

            public void Advance(TimeSpan amount) => _now += amount;

            public bool Delay(TimeSpan duration, CancellationToken cancellationToken)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return false;
                }

                if (duration > TimeSpan.Zero)
                {
                    _now += duration;
                    TotalDelay += duration;
                }

                return true;
            }
        }

        /// <summary>Telemetry provider that replays scripted readings (the last one repeats).</summary>
        internal sealed class FakeTelemetryProvider : IHardwareTelemetryProvider
        {
            private readonly List<HardwareTelemetrySnapshot> _readings;

            public FakeTelemetryProvider(HardwareDeviceKind kind, params double[] temperatures)
                : this(temperatures.Select(t => new HardwareTelemetrySnapshot { Source = "fake", DeviceKind = kind, TemperatureCelsius = t }).ToArray())
            {
            }

            public FakeTelemetryProvider(params HardwareTelemetrySnapshot[] readings)
            {
                _readings = readings.ToList();
                DeviceKind = _readings.Count > 0 ? _readings[0].DeviceKind : HardwareDeviceKind.Unknown;
            }

            public int ReadCount { get; private set; }

            public string Name => "fake";

            public HardwareDeviceKind DeviceKind { get; }

            public bool IsAvailable => _readings.Count > 0;

            public HardwareTelemetrySnapshot? Read()
            {
                HardwareTelemetrySnapshot reading = _readings[Math.Min(ReadCount, _readings.Count - 1)];
                ReadCount++;
                return reading.Clone();
            }

            public void Dispose()
            {
            }
        }

        /// <summary>GPU-like provider with a scripted power-limit controller.</summary>
        private sealed class FakePowerTelemetryProvider : IHardwareTelemetryProvider, IPowerLimitController
        {
            private readonly bool _allow;

            public FakePowerTelemetryProvider(bool allow)
            {
                _allow = allow;
            }

            public List<int> Requests { get; } = new List<int>();

            public string Name => "fake-gpu";

            public HardwareDeviceKind DeviceKind => HardwareDeviceKind.NvidiaGpu;

            public bool IsAvailable => true;

            public HardwareTelemetrySnapshot? Read() => new HardwareTelemetrySnapshot { Source = Name, DeviceKind = DeviceKind, TemperatureCelsius = 50 };

            public int? GetDefaultPowerLimitWatts() => 300;

            public PowerLimitResult TrySetPowerLimit(int watts)
            {
                Requests.Add(watts);
                return _allow
                    ? new PowerLimitResult { Success = true, RequestedWatts = watts, PreviousWatts = 250, Message = "ok" }
                    : new PowerLimitResult { Success = false, RequestedWatts = watts, Message = "setting the GPU power limit needs administrator rights" };
            }

            public void Dispose()
            {
            }
        }
    }
}
