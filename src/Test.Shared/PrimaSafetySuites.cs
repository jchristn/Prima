namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading.Tasks;

    using Prima.Core;
    using Touchstone.Core;

    /// <summary>
    /// Shared descriptors for GPU safety and thermal behavior.
    /// </summary>
    public static class PrimaSafetySuites
    {
        /// <summary>
        /// Creates the safety suite.
        /// </summary>
        /// <returns>Safety suite descriptor.</returns>
        public static TestSuiteDescriptor SafetySuite()
        {
            return new TestSuiteDescriptor(
                suiteId: "Safety",
                displayName: "GPU Safety",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "GpuMonitorCreate",
                        displayName: "GpuMonitor creates an instance",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using GpuMonitor monitor = new GpuMonitor();
                            TestAssertion.True(monitor.GpuIndex >= 0, "GPU index should be non-negative.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "GpuMonitorQueryMetrics",
                        displayName: "GpuMonitor queries metrics when supported",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using GpuMonitor monitor = new GpuMonitor();
                            GpuMetrics? metrics = monitor.QueryMetrics();

                            if (monitor.IsSupported && metrics.HasValue)
                            {
                                TestAssertion.True(metrics.Value.TemperatureCelsius >= 0, "GPU temperature should be non-negative.");
                                TestAssertion.True(metrics.Value.MemoryTotalMb >= 0, "GPU memory should be non-negative.");
                            }

                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "GpuMonitorMemoryEstimate",
                        displayName: "GpuMonitor estimates memory usage",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            long estimate = GpuMonitor.EstimateMemoryUsageMb(
                                batchSize: 32,
                                contextSize: 128,
                                embeddingDim: 256,
                                numLayers: 4);

                            TestAssertion.True(estimate > 0, "Estimated memory should be positive.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "GpuMonitorCache",
                        displayName: "GpuMonitor cache queries safely",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using GpuMonitor monitor = new GpuMonitor(pollingInterval: TimeSpan.FromSeconds(1));
                            monitor.QueryMetrics(forceRefresh: false);
                            monitor.QueryMetrics(forceRefresh: false);
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "SafetySettingsModes",
                        displayName: "SafetySettings mode factories use expected defaults",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();

                            SafetySettings conservative = SafetySettings.CreateConservative();
                            TestAssertion.Equal(SafetyMode.Conservative, conservative.Mode, "Conservative mode mismatch.");
                            TestAssertion.Equal(70, conservative.WarningTemperature, "Conservative warning temperature mismatch.");
                            TestAssertion.Equal(75, conservative.ThrottleTemperature, "Conservative throttle temperature mismatch.");
                            TestAssertion.Equal(80, conservative.CriticalTemperature, "Conservative critical temperature mismatch.");
                            TestAssertion.Equal(85, conservative.ShutdownTemperature, "Conservative shutdown temperature mismatch.");

                            SafetySettings balanced = SafetySettings.CreateBalanced();
                            TestAssertion.Equal(SafetyMode.Balanced, balanced.Mode, "Balanced mode mismatch.");
                            TestAssertion.Equal(75, balanced.WarningTemperature, "Balanced warning temperature mismatch.");
                            TestAssertion.Equal(80, balanced.ThrottleTemperature, "Balanced throttle temperature mismatch.");

                            SafetySettings performance = SafetySettings.CreatePerformance();
                            TestAssertion.Equal(SafetyMode.Performance, performance.Mode, "Performance mode mismatch.");
                            TestAssertion.Equal(80, performance.WarningTemperature, "Performance warning temperature mismatch.");

                            SafetySettings unrestricted = SafetySettings.CreateUnrestricted();
                            TestAssertion.Equal(SafetyMode.Unrestricted, unrestricted.Mode, "Unrestricted mode mismatch.");
                            TestAssertion.False(unrestricted.ThermalProtectionEnabled, "Unrestricted mode should disable thermal protection.");

                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "SafetySettingsEcoMode",
                        displayName: "SafetySettings eco mode lowers thresholds",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            SafetySettings settings = SafetySettings.CreateBalanced();
                            int originalWarning = settings.WarningTemperature;

                            settings.ApplyEcoMode();

                            TestAssertion.True(settings.EcoMode, "EcoMode should be enabled.");
                            TestAssertion.Equal(originalWarning - 10, settings.WarningTemperature, "Eco mode should lower warning threshold by 10.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "SafetySettingsValidation",
                        displayName: "SafetySettings validates threshold ordering",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();

                            SafetySettings validSettings = SafetySettings.CreateBalanced();
                            TestAssertion.Equal(0, validSettings.Validate().Length, "Balanced settings should validate.");

                            SafetySettings invalidSettings = new SafetySettings
                            {
                                WarningTemperature = 90,
                                ThrottleTemperature = 80,
                                CriticalTemperature = 85,
                                ShutdownTemperature = 88
                            };

                            TestAssertion.True(invalidSettings.Validate().Length > 0, "Invalid settings should report errors.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "SafetySettingsFromMode",
                        displayName: "SafetySettings FromMode returns requested mode",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            TestAssertion.Equal(SafetyMode.Conservative, SafetySettings.FromMode(SafetyMode.Conservative).Mode, "Conservative FromMode mismatch.");
                            TestAssertion.Equal(SafetyMode.Balanced, SafetySettings.FromMode(SafetyMode.Balanced).Mode, "Balanced FromMode mismatch.");
                            TestAssertion.Equal(SafetyMode.Performance, SafetySettings.FromMode(SafetyMode.Performance).Mode, "Performance FromMode mismatch.");
                            TestAssertion.Equal(SafetyMode.Unrestricted, SafetySettings.FromMode(SafetyMode.Unrestricted).Mode, "Unrestricted FromMode mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "ThermalThrottleControllerCreate",
                        displayName: "ThermalThrottleController creates with balanced settings",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using GpuMonitor monitor = new GpuMonitor();
                            SafetySettings settings = SafetySettings.CreateBalanced();
                            using ThermalThrottleController controller = new ThermalThrottleController(monitor, settings);

                            TestAssertion.Equal(ThermalState.Normal, controller.CurrentState, "Initial thermal state should be normal.");
                            TestAssertion.False(controller.IsThrottling, "Controller should not start throttling.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "ThermalThrottleControllerCheck",
                        displayName: "ThermalThrottleController checks temperature safely",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using GpuMonitor monitor = new GpuMonitor();
                            SafetySettings settings = SafetySettings.CreateBalanced();
                            using ThermalThrottleController controller = new ThermalThrottleController(monitor, settings);

                            ThermalCheckResult result = controller.CheckTemperature(epoch: 1, batch: 1);
                            TestAssertion.False(result.ShouldAbort && result.State == ThermalState.Normal, "Normal state should not abort.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "ThermalThrottleControllerDelay",
                        displayName: "ThermalThrottleController calculates throttle delay",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using GpuMonitor monitor = new GpuMonitor();
                            SafetySettings settings = SafetySettings.CreateBalanced();
                            settings.ThrottleTemperature = 80;
                            settings.ThrottleDelayMs = 100;

                            using ThermalThrottleController controller = new ThermalThrottleController(monitor, settings);

                            TestAssertion.Equal(0, controller.CalculateThrottleDelay(75), "Delay below threshold should be zero.");
                            TestAssertion.Equal(100, controller.CalculateThrottleDelay(80), "Delay at threshold should use base delay.");
                            TestAssertion.Equal(100, controller.CalculateThrottleDelay(85), "Delay 5C above threshold should use base delay.");
                            TestAssertion.Equal(200, controller.CalculateThrottleDelay(90), "Delay 10C above threshold should double.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "ThermalThrottleControllerConfigurationValidation",
                        displayName: "ThermalThrottleController validates model configuration",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using GpuMonitor monitor = new GpuMonitor();
                            SafetySettings settings = SafetySettings.CreateBalanced();
                            settings.MaxBatchSize = 64;

                            using ThermalThrottleController controller = new ThermalThrottleController(monitor, settings);
                            ModelConfiguration configuration = new ModelConfiguration
                            {
                                BatchSize = 128,
                                ContextSize = 2048,
                                AllowLargeContext = false
                            };

                            string[] issues = controller.ValidateConfiguration(configuration);
                            TestAssertion.True(issues.Length >= 1, "Large configuration should produce at least one validation message.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "ThermalLoggerCreate",
                        displayName: "ThermalLogger creates without a file path",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using ThermalLogger logger = new ThermalLogger();
                            TestAssertion.True(logger.LogFilePath == null, "Logger without path should expose null LogFilePath.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "ThermalLoggerLogEvents",
                        displayName: "ThermalLogger records events to file",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_thermal");
                            string logPath = Path.Combine(scope.PathValue, "thermal.log");

                            using (ThermalLogger logger = new ThermalLogger(logPath))
                            {
                                logger.LogEvent(new ThermalEvent(ThermalEventType.Warning, 76, 180.5f, "Test warning", 1, 10));
                                logger.LogEvent(new ThermalEvent(ThermalEventType.ThrottleStart, 81, 195.0f, "Test throttle start", 1, 20));
                                logger.LogEvent(new ThermalEvent(ThermalEventType.ThrottleEnd, 74, 150.0f, "Test throttle end", 1, 30));

                                TestAssertion.Equal(1, logger.Statistics.WarningCount, "Expected one warning.");
                                TestAssertion.Equal(1, logger.Statistics.ThrottleCount, "Expected one throttle.");
                            }

                            TestAssertion.True(File.Exists(logPath), "Thermal log file should be created.");
                            string content = File.ReadAllText(logPath);
                            TestAssertion.True(content.Contains("Warning", StringComparison.Ordinal), "Log file should contain warning event.");
                            TestAssertion.True(content.Contains("ThrottleStart", StringComparison.Ordinal), "Log file should contain throttle-start event.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "ThermalStatisticsRecord",
                        displayName: "ThermalStatistics records temperatures and power",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            ThermalStatistics statistics = new ThermalStatistics();

                            statistics.RecordTemperature(70);
                            statistics.RecordTemperature(80);
                            statistics.RecordTemperature(75);
                            statistics.RecordPower(150);
                            statistics.RecordPower(200);
                            statistics.RecordPower(175);

                            TestAssertion.Equal(70, statistics.MinTemperature, "Minimum temperature mismatch.");
                            TestAssertion.Equal(80, statistics.MaxTemperature, "Maximum temperature mismatch.");
                            TestAssertion.True(Math.Abs(statistics.AverageTemperature - 75) <= 0.1f, "Average temperature mismatch.");
                            TestAssertion.Equal(200f, statistics.PeakPowerDrawWatts, "Peak power mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "TrainingCheckpointMetadataThermalData",
                        displayName: "TrainingCheckpointMetadata stores thermal statistics",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            TrainingCheckpointMetadata metadata = new TrainingCheckpointMetadata();
                            ThermalStatistics statistics = new ThermalStatistics();
                            statistics.RecordTemperature(75);
                            statistics.RecordTemperature(85);
                            statistics.RecordPower(180);
                            statistics.WarningCount = 5;
                            statistics.ThrottleCount = 2;
                            statistics.TotalThrottleTimeSeconds = 30.5;

                            metadata.UpdateFromThermalStats(
                                statistics,
                                currentTemperature: 78,
                                isThermalCheckpoint: true,
                                thermalState: "Throttling",
                                abortReason: null);

                            TestAssertion.Equal(78, metadata.LastGpuTemperature.GetValueOrDefault(), "Last GPU temperature mismatch.");
                            TestAssertion.Equal(85, metadata.PeakGpuTemperature.GetValueOrDefault(), "Peak GPU temperature mismatch.");
                            TestAssertion.Equal(2, metadata.ThermalThrottleCount, "Throttle count mismatch.");
                            TestAssertion.True(metadata.IsThermalCheckpoint, "Checkpoint should be marked thermal.");
                            TestAssertion.Equal("Throttling", metadata.ThermalState, "Thermal state mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "ModelConfigurationBuildSafetySettings",
                        displayName: "ModelConfiguration builds safety settings with overrides",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            ModelConfiguration configuration = new ModelConfiguration
                            {
                                SafetyMode = SafetyMode.Balanced,
                                GpuWarningTemperature = 72,
                                GpuThrottleTemperature = 78,
                                EcoMode = true
                            };

                            SafetySettings settings = configuration.BuildSafetySettings();

                            TestAssertion.Equal(62, settings.WarningTemperature, "Eco-adjusted warning temperature mismatch.");
                            TestAssertion.Equal(68, settings.ThrottleTemperature, "Eco-adjusted throttle temperature mismatch.");
                            TestAssertion.True(settings.EcoMode, "EcoMode should be true.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Safety",
                        caseId: "ModelConfigurationDefaultSafetySettings",
                        displayName: "ModelConfiguration default safety settings are balanced",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            ModelConfiguration configuration = new ModelConfiguration();

                            TestAssertion.Equal(SafetyMode.Balanced, configuration.SafetyMode, "Default safety mode should be balanced.");
                            TestAssertion.False(configuration.DisableThermalProtection, "Thermal protection should be enabled by default.");
                            TestAssertion.Equal(300, configuration.GenerationTimeoutSeconds, "Default generation timeout mismatch.");

                            SafetySettings settings = configuration.BuildSafetySettings();
                            TestAssertion.Equal(SafetyMode.Balanced, settings.Mode, "Built default settings should be balanced.");
                            return Task.CompletedTask;
                        })
                });
        }
    }
}
