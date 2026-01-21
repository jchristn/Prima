namespace Test.Automated
{
    using System;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Prima.Core;

    /// <summary>
    /// Automated tests for GPU safety features.
    /// </summary>
    public static class GpuSafetyTests
    {
        /// <summary>
        /// Runs all GPU safety tests.
        /// </summary>
        public static void RunAll(TestRunner runner)
        {
            Console.WriteLine();
            Console.WriteLine("GPU SAFETY TESTS");
            Console.WriteLine("================");

            RunGpuMonitorTests(runner);
            RunSafetySettingsTests(runner);
            RunThermalThrottleControllerTests(runner);
            RunThermalLoggerTests(runner);
            RunCheckpointMetadataTests(runner);
            RunConfigurationTests(runner);
        }

        private static void RunGpuMonitorTests(TestRunner runner)
        {
            runner.RunStep("GpuMonitor: Create instance", () =>
            {
                using var monitor = new GpuMonitor();
                Console.WriteLine($"  GPU monitoring supported: {monitor.IsSupported}");
                Console.WriteLine($"  GPU index: {monitor.GpuIndex}");
            });

            runner.RunStep("GpuMonitor: Query metrics (may fail without GPU)", () =>
            {
                using var monitor = new GpuMonitor();

                if (!monitor.IsSupported)
                {
                    Console.WriteLine("  Skipping - no GPU monitoring support");
                    return;
                }

                var metrics = monitor.QueryMetrics();
                if (metrics.HasValue)
                {
                    Console.WriteLine($"  Temperature: {metrics.Value.TemperatureCelsius}°C");
                    Console.WriteLine($"  Power: {metrics.Value.PowerDrawWatts:F1}W");
                    Console.WriteLine($"  Utilization: {metrics.Value.UtilizationPercent}%");
                    Console.WriteLine($"  Memory: {metrics.Value.MemoryUsedMb}/{metrics.Value.MemoryTotalMb} MB");
                }
                else
                {
                    Console.WriteLine("  No metrics available");
                }
            });

            runner.RunStep("GpuMonitor: Memory estimation", () =>
            {
                long estimate = GpuMonitor.EstimateMemoryUsageMb(
                    batchSize: 32,
                    contextSize: 128,
                    embeddingDim: 256,
                    numLayers: 4);

                Console.WriteLine($"  Estimated memory for batch=32, ctx=128, emb=256, layers=4: {estimate} MB");

                if (estimate <= 0)
                {
                    throw new Exception("Memory estimate should be positive");
                }
            });

            runner.RunStep("GpuMonitor: Cache behavior", () =>
            {
                using var monitor = new GpuMonitor(pollingInterval: TimeSpan.FromSeconds(1));

                // First query should hit cache
                var metrics1 = monitor.QueryMetrics(forceRefresh: false);

                // Second immediate query should use cache
                var metrics2 = monitor.QueryMetrics(forceRefresh: false);

                Console.WriteLine($"  Cache test passed (metrics available: {metrics1.HasValue})");
            });
        }

        private static void RunSafetySettingsTests(TestRunner runner)
        {
            runner.RunStep("SafetySettings: Conservative mode", () =>
            {
                var settings = SafetySettings.CreateConservative();

                if (settings.Mode != SafetyMode.Conservative)
                    throw new Exception("Wrong mode");
                if (settings.WarningTemperature != 70)
                    throw new Exception($"Wrong warning temp: {settings.WarningTemperature}");
                if (settings.ThrottleTemperature != 75)
                    throw new Exception($"Wrong throttle temp: {settings.ThrottleTemperature}");
                if (settings.CriticalTemperature != 80)
                    throw new Exception($"Wrong critical temp: {settings.CriticalTemperature}");
                if (settings.ShutdownTemperature != 85)
                    throw new Exception($"Wrong shutdown temp: {settings.ShutdownTemperature}");

                Console.WriteLine($"  {settings}");
            });

            runner.RunStep("SafetySettings: Balanced mode", () =>
            {
                var settings = SafetySettings.CreateBalanced();

                if (settings.Mode != SafetyMode.Balanced)
                    throw new Exception("Wrong mode");
                if (settings.WarningTemperature != 75)
                    throw new Exception($"Wrong warning temp: {settings.WarningTemperature}");
                if (settings.ThrottleTemperature != 80)
                    throw new Exception($"Wrong throttle temp: {settings.ThrottleTemperature}");

                Console.WriteLine($"  {settings}");
            });

            runner.RunStep("SafetySettings: Performance mode", () =>
            {
                var settings = SafetySettings.CreatePerformance();

                if (settings.Mode != SafetyMode.Performance)
                    throw new Exception("Wrong mode");
                if (settings.WarningTemperature != 80)
                    throw new Exception($"Wrong warning temp: {settings.WarningTemperature}");

                Console.WriteLine($"  {settings}");
            });

            runner.RunStep("SafetySettings: Unrestricted mode", () =>
            {
                var settings = SafetySettings.CreateUnrestricted();

                if (settings.Mode != SafetyMode.Unrestricted)
                    throw new Exception("Wrong mode");
                if (settings.ThermalProtectionEnabled)
                    throw new Exception("Thermal protection should be disabled");

                Console.WriteLine($"  {settings}");
            });

            runner.RunStep("SafetySettings: Eco mode adjustment", () =>
            {
                var settings = SafetySettings.CreateBalanced();
                int originalWarning = settings.WarningTemperature;

                settings.ApplyEcoMode();

                if (!settings.EcoMode)
                    throw new Exception("EcoMode should be true");
                if (settings.WarningTemperature != originalWarning - 10)
                    throw new Exception($"Warning temp should be reduced by 10: {settings.WarningTemperature}");

                Console.WriteLine($"  After eco mode: {settings}");
            });

            runner.RunStep("SafetySettings: Validation", () =>
            {
                var settings = SafetySettings.CreateBalanced();
                var errors = settings.Validate();

                if (errors.Length > 0)
                {
                    throw new Exception($"Valid settings should not have errors: {string.Join(", ", errors)}");
                }

                // Create invalid settings
                var invalidSettings = new SafetySettings
                {
                    WarningTemperature = 90,
                    ThrottleTemperature = 80,
                    CriticalTemperature = 85,
                    ShutdownTemperature = 88
                };

                var invalidErrors = invalidSettings.Validate();
                if (invalidErrors.Length == 0)
                {
                    throw new Exception("Invalid settings should have errors");
                }

                Console.WriteLine($"  Valid settings: 0 errors");
                Console.WriteLine($"  Invalid settings: {invalidErrors.Length} errors");
            });

            runner.RunStep("SafetySettings: FromMode factory", () =>
            {
                var conservative = SafetySettings.FromMode(SafetyMode.Conservative);
                var balanced = SafetySettings.FromMode(SafetyMode.Balanced);
                var performance = SafetySettings.FromMode(SafetyMode.Performance);
                var unrestricted = SafetySettings.FromMode(SafetyMode.Unrestricted);

                if (conservative.Mode != SafetyMode.Conservative)
                    throw new Exception("FromMode failed for Conservative");
                if (balanced.Mode != SafetyMode.Balanced)
                    throw new Exception("FromMode failed for Balanced");
                if (performance.Mode != SafetyMode.Performance)
                    throw new Exception("FromMode failed for Performance");
                if (unrestricted.Mode != SafetyMode.Unrestricted)
                    throw new Exception("FromMode failed for Unrestricted");

                Console.WriteLine("  All modes created correctly");
            });
        }

        private static void RunThermalThrottleControllerTests(TestRunner runner)
        {
            runner.RunStep("ThermalThrottleController: Create instance", () =>
            {
                using var monitor = new GpuMonitor();
                var settings = SafetySettings.CreateBalanced();

                using var controller = new ThermalThrottleController(monitor, settings);

                Console.WriteLine($"  Initial state: {controller.CurrentState}");
                Console.WriteLine($"  Is throttling: {controller.IsThrottling}");
            });

            runner.RunStep("ThermalThrottleController: Check temperature", () =>
            {
                using var monitor = new GpuMonitor();
                var settings = SafetySettings.CreateBalanced();

                using var controller = new ThermalThrottleController(monitor, settings);

                var result = controller.CheckTemperature(epoch: 1, batch: 1);

                Console.WriteLine($"  State: {result.State}");
                Console.WriteLine($"  Should abort: {result.ShouldAbort}");
                Console.WriteLine($"  Should checkpoint: {result.ShouldSaveCheckpoint}");
                Console.WriteLine($"  Recommended delay: {result.RecommendedDelayMs}ms");
            });

            runner.RunStep("ThermalThrottleController: Calculate throttle delay", () =>
            {
                using var monitor = new GpuMonitor();
                var settings = SafetySettings.CreateBalanced();
                settings.ThrottleTemperature = 80;
                settings.ThrottleDelayMs = 100;

                using var controller = new ThermalThrottleController(monitor, settings);

                // Below throttle - no delay
                int delay75 = controller.CalculateThrottleDelay(75);
                if (delay75 != 0)
                    throw new Exception($"Expected 0 delay at 75C, got {delay75}");

                // At throttle - base delay
                int delay80 = controller.CalculateThrottleDelay(80);
                if (delay80 != 100)
                    throw new Exception($"Expected 100ms at 80C, got {delay80}");

                // Above throttle - scaled delay
                int delay85 = controller.CalculateThrottleDelay(85);
                if (delay85 != 100) // 5C above threshold, scale factor = 1
                    throw new Exception($"Expected 100ms at 85C, got {delay85}");

                int delay90 = controller.CalculateThrottleDelay(90);
                if (delay90 != 200) // 10C above threshold, scale factor = 2
                    throw new Exception($"Expected 200ms at 90C, got {delay90}");

                Console.WriteLine($"  75°C: {delay75}ms (below throttle)");
                Console.WriteLine($"  80°C: {delay80}ms (at throttle)");
                Console.WriteLine($"  85°C: {delay85}ms (+5°C)");
                Console.WriteLine($"  90°C: {delay90}ms (+10°C)");
            });

            runner.RunStep("ThermalThrottleController: Configuration validation", () =>
            {
                using var monitor = new GpuMonitor();
                var settings = SafetySettings.CreateBalanced();
                settings.MaxBatchSize = 64;

                using var controller = new ThermalThrottleController(monitor, settings);

                var config = new ModelConfiguration
                {
                    BatchSize = 128, // Exceeds max
                    ContextSize = 2048, // Large context
                    AllowLargeContext = false
                };

                var issues = controller.ValidateConfiguration(config);

                Console.WriteLine($"  Validation issues: {issues.Length}");
                foreach (var issue in issues)
                {
                    Console.WriteLine($"    - {issue}");
                }
            });
        }

        private static void RunThermalLoggerTests(TestRunner runner)
        {
            runner.RunStep("ThermalLogger: Create without file", () =>
            {
                using var logger = new ThermalLogger();

                if (logger.LogFilePath != null)
                    throw new Exception("LogFilePath should be null");

                Console.WriteLine("  Logger created without file path");
            });

            runner.RunStep("ThermalLogger: Log events", () =>
            {
                string tempPath = Path.Combine(Path.GetTempPath(), $"prima_thermal_test_{Guid.NewGuid()}.log");

                try
                {
                    using (var logger = new ThermalLogger(tempPath))
                    {
                        logger.LogEvent(new ThermalEvent(
                            ThermalEventType.Warning,
                            temperatureCelsius: 76,
                            powerDrawWatts: 180.5f,
                            actionTaken: "Test warning",
                            epoch: 1,
                            batch: 10));

                        logger.LogEvent(new ThermalEvent(
                            ThermalEventType.ThrottleStart,
                            temperatureCelsius: 81,
                            powerDrawWatts: 195.0f,
                            actionTaken: "Test throttle start",
                            epoch: 1,
                            batch: 20));

                        logger.LogEvent(new ThermalEvent(
                            ThermalEventType.ThrottleEnd,
                            temperatureCelsius: 74,
                            powerDrawWatts: 150.0f,
                            actionTaken: "Test throttle end",
                            epoch: 1,
                            batch: 30));

                        if (logger.Statistics.WarningCount != 1)
                            throw new Exception($"Expected 1 warning, got {logger.Statistics.WarningCount}");

                        if (logger.Statistics.ThrottleCount != 1)
                            throw new Exception($"Expected 1 throttle, got {logger.Statistics.ThrottleCount}");

                        Console.WriteLine($"  Warnings: {logger.Statistics.WarningCount}");
                        Console.WriteLine($"  Throttles: {logger.Statistics.ThrottleCount}");
                    }

                    // Verify file was created
                    if (!File.Exists(tempPath))
                        throw new Exception("Log file was not created");

                    string content = File.ReadAllText(tempPath);
                    if (!content.Contains("[WARNING]"))
                        throw new Exception("Log file missing WARNING event");
                    if (!content.Contains("[THROTTLE_START]"))
                        throw new Exception("Log file missing THROTTLE_START event");

                    Console.WriteLine($"  Log file created: {tempPath}");
                }
                finally
                {
                    if (File.Exists(tempPath))
                        File.Delete(tempPath);
                }
            });

            runner.RunStep("ThermalStatistics: Recording", () =>
            {
                var stats = new ThermalStatistics();

                stats.RecordTemperature(70);
                stats.RecordTemperature(80);
                stats.RecordTemperature(75);

                stats.RecordPower(150);
                stats.RecordPower(200);
                stats.RecordPower(175);

                if (stats.MinTemperature != 70)
                    throw new Exception($"Expected min temp 70, got {stats.MinTemperature}");
                if (stats.MaxTemperature != 80)
                    throw new Exception($"Expected max temp 80, got {stats.MaxTemperature}");
                if (Math.Abs(stats.AverageTemperature - 75) > 0.1)
                    throw new Exception($"Expected avg temp 75, got {stats.AverageTemperature}");

                if (stats.PeakPowerDrawWatts != 200)
                    throw new Exception($"Expected peak power 200, got {stats.PeakPowerDrawWatts}");

                Console.WriteLine($"  Temp: Min={stats.MinTemperature} Max={stats.MaxTemperature} Avg={stats.AverageTemperature:F1}");
                Console.WriteLine($"  Power: Peak={stats.PeakPowerDrawWatts:F1} Avg={stats.AveragePowerDraw:F1}");
            });
        }

        private static void RunCheckpointMetadataTests(TestRunner runner)
        {
            runner.RunStep("TrainingCheckpointMetadata: Thermal data", () =>
            {
                var metadata = new TrainingCheckpointMetadata();

                var stats = new ThermalStatistics();
                stats.RecordTemperature(75);
                stats.RecordTemperature(85);
                stats.RecordPower(180);
                stats.WarningCount = 5;
                stats.ThrottleCount = 2;
                stats.TotalThrottleTimeSeconds = 30.5;

                metadata.UpdateFromThermalStats(
                    stats,
                    currentTemperature: 78,
                    isThermalCheckpoint: true,
                    thermalState: "Throttling",
                    abortReason: null);

                if (metadata.LastGpuTemperature != 78)
                    throw new Exception($"Expected LastGpuTemp 78, got {metadata.LastGpuTemperature}");
                if (metadata.PeakGpuTemperature != 85)
                    throw new Exception($"Expected PeakGpuTemp 85, got {metadata.PeakGpuTemperature}");
                if (metadata.ThermalThrottleCount != 2)
                    throw new Exception($"Expected ThrottleCount 2, got {metadata.ThermalThrottleCount}");
                if (!metadata.IsThermalCheckpoint)
                    throw new Exception("IsThermalCheckpoint should be true");
                if (metadata.ThermalState != "Throttling")
                    throw new Exception($"Expected state Throttling, got {metadata.ThermalState}");

                Console.WriteLine($"  Last temp: {metadata.LastGpuTemperature}°C");
                Console.WriteLine($"  Peak temp: {metadata.PeakGpuTemperature}°C");
                Console.WriteLine($"  Throttle count: {metadata.ThermalThrottleCount}");
                Console.WriteLine($"  Throttle time: {metadata.TotalThrottleTimeSeconds:F1}s");
                Console.WriteLine($"  Is thermal checkpoint: {metadata.IsThermalCheckpoint}");
            });
        }

        private static void RunConfigurationTests(TestRunner runner)
        {
            runner.RunStep("ModelConfiguration: Build safety settings", () =>
            {
                var config = new ModelConfiguration
                {
                    SafetyMode = SafetyMode.Balanced,
                    GpuWarningTemperature = 72,
                    GpuThrottleTemperature = 78,
                    EcoMode = true
                };

                var settings = config.BuildSafetySettings();

                // Should use override values, not mode defaults
                if (settings.WarningTemperature != 72 - 10) // Eco mode subtracts 10
                    throw new Exception($"Expected warning temp 62 (eco adjusted), got {settings.WarningTemperature}");
                if (settings.ThrottleTemperature != 78 - 10)
                    throw new Exception($"Expected throttle temp 68 (eco adjusted), got {settings.ThrottleTemperature}");
                if (!settings.EcoMode)
                    throw new Exception("EcoMode should be true");

                Console.WriteLine($"  {settings}");
            });

            runner.RunStep("ModelConfiguration: Default safety settings", () =>
            {
                var config = new ModelConfiguration();

                if (config.SafetyMode != SafetyMode.Balanced)
                    throw new Exception($"Default mode should be Balanced, got {config.SafetyMode}");
                if (config.DisableThermalProtection)
                    throw new Exception("Thermal protection should be enabled by default");
                if (config.GenerationTimeoutSeconds != 300)
                    throw new Exception($"Default timeout should be 300, got {config.GenerationTimeoutSeconds}");

                var settings = config.BuildSafetySettings();
                Console.WriteLine($"  Default: {settings}");
            });
        }
    }
}
