namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Threading.Tasks;

    using Prima.Core;
    using Prima.Workbench.Models;
    using Prima.Workbench.Services;
    using Touchstone.Core;

    /// <summary>
    /// Shared descriptors verifying that the desktop app passes its safety settings and generation limits to Prima.Core.
    /// </summary>
    public static class PrimaDesktopSafetySuites
    {
        private const string SuiteId = "Desktop.Safety";

        /// <summary>
        /// Creates the desktop safety wiring suite.
        /// </summary>
        /// <returns>Desktop safety wiring suite descriptor.</returns>
        public static TestSuiteDescriptor DesktopSafetySuite()
        {
            return new TestSuiteDescriptor(
                suiteId: SuiteId,
                displayName: "Desktop Safety Wiring",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: SuiteId,
                        caseId: "RunModeOverridesDefault",
                        displayName: "The run's safety mode overrides the app default",
                        executeAsync: ct =>
                        {
                            ModelConfiguration target = new ModelConfiguration();
                            AppSettings settings = new AppSettings { DefaultSafetyMode = "Balanced" };
                            TrainingService.ApplySafetySettings(target, CreateRun("Conservative", true), settings);
                            TestAssertion.Equal(SafetyMode.Conservative, target.SafetyMode, "Run mode should win.");
                            TestAssertion.False(target.DisableThermalProtection, "Thermal protection should stay on.");

                            TrainingService.ApplySafetySettings(target, CreateRun(null, true), new AppSettings { DefaultSafetyMode = "Performance" });
                            TestAssertion.Equal(SafetyMode.Performance, target.SafetyMode, "App default should apply when the run has no mode.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: SuiteId,
                        caseId: "ThermalToggleAndUnrestricted",
                        displayName: "Unchecking thermal protection or choosing Unrestricted disables thermal protection",
                        executeAsync: ct =>
                        {
                            ModelConfiguration target = new ModelConfiguration();
                            TrainingService.ApplySafetySettings(target, CreateRun("Balanced", false), new AppSettings());
                            TestAssertion.True(target.DisableThermalProtection, "Unchecked box should disable thermal protection.");

                            target = new ModelConfiguration();
                            TrainingService.ApplySafetySettings(target, CreateRun("Unrestricted", true), new AppSettings());
                            TestAssertion.True(target.DisableThermalProtection, "Unrestricted should disable thermal protection.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: SuiteId,
                        caseId: "CustomLimitsAndPaths",
                        displayName: "Customized temperature limits, checkpoint folder, eco mode and thermal log are applied",
                        executeAsync: ct =>
                        {
                            string checkpointRoot = Path.Combine(Path.GetTempPath(), "prima-checkpoints-test");
                            AppSettings settings = new AppSettings
                            {
                                ThrottleTemperature = 78,
                                ShutdownTemperature = 95,
                                CheckpointIntervalMinutes = 5,
                                CheckpointPath = checkpointRoot,
                                EnableEcoMode = true,
                                EnableThermalLogging = true
                            };

                            ModelConfiguration target = new ModelConfiguration();
                            TrainingConfiguration run = CreateRun("Balanced", true);
                            TrainingService.ApplySafetySettings(target, run, settings);

                            TestAssertion.Equal<int?>(78, target.GpuThrottleTemperature, "Customized throttle limit should apply.");
                            TestAssertion.Equal<int?>(95, target.GpuShutdownTemperature, "Customized shutdown limit should apply.");
                            TestAssertion.Equal<int?>(null, target.GpuWarningTemperature, "Untouched limits should keep the mode preset.");
                            TestAssertion.Equal<int?>(5, target.CheckpointIntervalMinutes, "Checkpoint interval should apply.");
                            TestAssertion.True(target.EcoMode, "Eco mode should apply.");
                            TestAssertion.Equal(Path.Combine(checkpointRoot, "model"), target.CheckpointDirectory, "Checkpoint folder should come from Settings.");
                            TestAssertion.True(target.ThermalLogPath != null && target.ThermalLogPath.EndsWith("model-thermal.log", StringComparison.Ordinal), "Thermal log should sit next to the output.");

                            SafetySettings effective = target.BuildSafetySettings();
                            TestAssertion.Equal(68, effective.ThrottleTemperature, "Governor settings should carry the customized limit, lowered 10 degrees by eco mode.");

                            target = new ModelConfiguration();
                            TrainingService.ApplySafetySettings(target, run, new AppSettings { EnableThermalLogging = false });
                            TestAssertion.Equal<string?>(null, target.ThermalLogPath, "No thermal log when logging is off.");
                            TestAssertion.True(target.CheckpointDirectory!.EndsWith("model-checkpoints", StringComparison.Ordinal), "Default checkpoint folder sits next to the output.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: SuiteId,
                        caseId: "InferenceRateCapEnforced",
                        displayName: "InferenceService enforces the Inference screen's tokens-per-second cap",
                        executeAsync: async ct =>
                        {
                            DeviceManager.Reset();
                            using TestPathScope scope = new TestPathScope("prima_desktop_ratecap");
                            string modelPath = Path.Combine(scope.PathValue, "model.bin");
                            using (LanguageModel model = new LanguageModel(PrimaTrainingSuites.CreateTinyConfiguration("RateCapModel")))
                            {
                                model.Initialize();
                                model.Save(modelPath);
                                ModelSerializer.SaveMetadata(model, Path.ChangeExtension(modelPath, ".json"));
                            }

                            InferenceService service = new InferenceService();
                            await service.LoadModelAsync(modelPath, ct).ConfigureAwait(false);
                            try
                            {
                                InferenceConfiguration config = new InferenceConfiguration(MaxLength: 12, Temperature: 1.0f, Stream: true, MaxTokensPerSecond: 20, GenerationTimeoutSeconds: 30);
                                Stopwatch stopwatch = Stopwatch.StartNew();
                                int count = 0;
                                await foreach (string _ in service.GenerateStreamingAsync("ab", config, ct).ConfigureAwait(false))
                                {
                                    count++;
                                }

                                stopwatch.Stop();
                                if (count >= 4)
                                {
                                    double minimumSeconds = (count - 1) / 20.0 * 0.8;
                                    TestAssertion.True(stopwatch.Elapsed.TotalSeconds >= minimumSeconds, $"{count} tokens in {stopwatch.Elapsed.TotalSeconds:F2}s exceeds the 20 tok/s cap.");
                                }
                            }
                            finally
                            {
                                service.UnloadModel();
                            }
                        })
                });
        }

        private static TrainingConfiguration CreateRun(string? safetyMode, bool thermalProtection)
        {
            return new TrainingConfiguration(
                ModelName: "model",
                DataPath: Path.GetTempPath(),
                OutputPath: Path.Combine(Path.GetTempPath(), "prima-safety-test", "model.bin"),
                Epochs: 1,
                BatchSize: 4,
                LearningRate: 0.001f,
                Layers: 1,
                Heads: 2,
                EmbeddingDim: 16,
                FeedForwardDim: 32,
                ContextLength: 16,
                Dropout: 0f,
                TokenizerType: "Byte",
                VocabularyPath: null,
                UseGpu: false,
                AddToLibrary: false,
                SafetyMode: safetyMode,
                ThermalProtectionEnabled: thermalProtection);
        }
    }
}
