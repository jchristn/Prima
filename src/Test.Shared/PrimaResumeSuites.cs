namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using Prima.Core;
    using TorchSharp;
    using Touchstone.Core;

    /// <summary>
    /// Shared descriptors for checkpoints and resuming interrupted training.
    /// </summary>
    public static class PrimaResumeSuites
    {
        private const string SuiteId = "Resume";

        /// <summary>
        /// Creates the resume suite.
        /// </summary>
        /// <returns>Resume suite descriptor.</returns>
        public static TestSuiteDescriptor ResumeSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: SuiteId,
                displayName: "Checkpoints and Resuming",
                cases: new List<TestCaseDescriptor>
                {
                    Case("ResumeMatchesUninterruptedText", "A cancelled run resumed on the CPU ends with the same weights as one that never stopped", () => OnCpu(() =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_resume_text");
                        string data = WriteTexts(scope);
                        RunInterrupted(
                            scope,
                            cancelAtBatch: new[] { 3, 11 },
                            (model, report, token) => model.Train(new TextDataLoader(data), report, token));
                    })),

                    Case("ResumeMatchesUninterruptedJsonl", "Resuming works for JSONL data and streaming batches", () => OnCpu(() =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_resume_jsonl");
                        string data = Path.Combine(scope.PathValue, "data");
                        Directory.CreateDirectory(data);
                        File.WriteAllLines(Path.Combine(data, "records.jsonl"), Enumerable.Range(0, 4).Select(i =>
                            $"{{\"id\":\"r{i}\",\"text\":\"Record number {i} talks about resuming training runs, again and again and again.\"}}"));
                        StructuredTrainingOptions options = new StructuredTrainingOptions { Split = null };
                        RunInterrupted(
                            scope,
                            cancelAtBatch: new[] { 4 },
                            (model, report, token) => model.Train(new StructuredDataLoader(data), options, report, token),
                            streaming: true);
                    })),

                    Case("FinishedRunIsNotOffered", "Finishing a run marks its checkpoints as done", () => OnCpu(() =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_resume_finished");
                        string data = WriteTexts(scope);
                        string checkpoints = Path.Combine(scope.PathValue, "checkpoints");
                        TrainUntil(CreateConfiguration(checkpoints), 3, data).Dispose();
                        TrainingCheckpoint checkpoint = TestAssertion.NotNull(TrainingCheckpoint.FindLatest(checkpoints), "The cancelled run should be resumable.");
                        TestAssertion.True(TrainingCheckpoint.FindLatest(checkpoints, "SomeOtherModel") == null, "Another model's checkpoints are not offered.");

                        using LanguageModel resumed = new LanguageModel(CreateConfiguration(checkpoints)) { ResumeFromCheckpoint = checkpoint.Directory };
                        resumed.Train(new TextDataLoader(data));
                        TestAssertion.True(TrainingCheckpoint.FindLatest(checkpoints) == null, "A finished run has nothing to resume.");
                        TestAssertion.True(File.Exists(checkpoint.ModelPath), "Its checkpoints are kept.");
                    })),

                    Case("ResumeRejectsMismatch", "Resuming with other settings or data is refused with a reason", () => OnCpu(() =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_resume_mismatch");
                        string data = WriteTexts(scope);
                        string checkpoints = Path.Combine(scope.PathValue, "checkpoints");
                        TrainUntil(CreateConfiguration(checkpoints), 3, data).Dispose();
                        TrainingCheckpoint checkpoint = TestAssertion.NotNull(TrainingCheckpoint.FindLatest(checkpoints), "A checkpoint is expected.");

                        ModelConfiguration other = CreateConfiguration(checkpoints);
                        TestAssertion.True(checkpoint.DescribeConflict(other, new ByteTokenizer()) == null, "The same settings fit.");
                        other.Epochs = 9;
                        other.LearningRate = 0.5f;
                        TestAssertion.True(checkpoint.DescribeConflict(other) == null, "Epochs and learning rate may change.");
                        other.NumberOfLayers = 2;
                        TestAssertion.True(checkpoint.DescribeConflict(other)!.Contains("layers", StringComparison.Ordinal), "A different shape is named.");
                        TestAssertion.NotNull(checkpoint.DescribeConflict(CreateConfiguration(checkpoints), CharacterTokenizer.CreateAscii()), "A different vocabulary is refused.");

                        File.AppendAllText(Path.Combine(data, "a.txt"), "edited");
                        using LanguageModel model = new LanguageModel(CreateConfiguration(checkpoints)) { ResumeFromCheckpoint = checkpoint.Directory };
                        string message = string.Empty;
                        try
                        {
                            model.Train(new TextDataLoader(data));
                        }
                        catch (InvalidOperationException ex)
                        {
                            message = ex.Message;
                        }

                        TestAssertion.True(message.Contains("data has changed", StringComparison.Ordinal), "Edited data should be refused with the reason: " + message);
                    })),

                    Case("PruningKeepsNewestNotHighestStep", "Pruning removes the oldest checkpoints even if they reached a higher step", () => OnCpu(() =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_resume_prune");
                        string data = WriteTexts(scope);
                        string checkpoints = Path.Combine(scope.PathValue, "checkpoints");
                        ModelConfiguration configuration = CreateConfiguration(checkpoints);
                        TrainUntil(configuration, 12, data, keep: 1).Dispose();
                        LanguageModel second = TrainUntil(CreateConfiguration(checkpoints), 2, data, keep: 1);
                        string newest = TestAssertion.NotNull(second.LastCheckpointPath, "The second run should save a checkpoint.");
                        second.Dispose();
                        TestAssertion.Equal(newest, Directory.GetDirectories(checkpoints).Single(), "Only the newest checkpoint should remain.");
                    })),

                    Case("CheckpointBeforeThermalPause", "A checkpoint is saved before pausing for heat when asked for", () => OnCpu(() =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_resume_pause");
                        string data = WriteTexts(scope);
                        foreach (bool enabled in new[] { true, false })
                        {
                            ModelConfiguration configuration = CreateConfiguration(Path.Combine(scope.PathValue, "checkpoints-" + enabled));
                            configuration.CheckpointOnPause = enabled;
                            List<SafetyEventKind> events = new List<SafetyEventKind>();
                            using SafetyGovernor governor = new SafetyGovernor(
                                configuration.BuildSafetySettings(),
                                new PrimaGovernorSuites.FakeTelemetryProvider(HardwareDeviceKind.NvidiaGpu, 60, 60, 87, 87, 60),
                                new SafetyGovernorOptions { Clock = new PrimaGovernorSuites.FakeClock(), SampleInterval = TimeSpan.Zero, CheckpointDirectory = configuration.CheckpointDirectory });
                            governor.SafetyEvent += (_, e) => events.Add(e.Kind);
                            using LanguageModel model = new LanguageModel(configuration) { SafetyGovernor = governor };
                            model.Train(new TextDataLoader(data));

                            TestAssertion.Contains(SafetyEventKind.Resumed, events, "The run should pause and resume.");
                            TestAssertion.Equal(1, events.Count(k => k == SafetyEventKind.Paused), "One pause is expected.");
                            TestAssertion.Equal(enabled ? 1 : 0, events.Count(k => k == SafetyEventKind.CheckpointSaved), "Checkpoint count mismatch.");
                            if (enabled)
                            {
                                TestAssertion.True(events.IndexOf(SafetyEventKind.CheckpointSaved) < events.IndexOf(SafetyEventKind.Resumed), "The checkpoint comes before the wait ends.");
                            }
                        }
                    })),
                });
        }

        private static TestCaseDescriptor Case(string caseId, string displayName, Action test)
        {
            return new TestCaseDescriptor(
                suiteId: SuiteId,
                caseId: caseId,
                displayName: displayName,
                executeAsync: ct =>
                {
                    ct.ThrowIfCancellationRequested();
                    test();
                    return Task.CompletedTask;
                });
        }

        private static void OnCpu(Action test)
        {
            DeviceManager.Reset();
            try
            {
                test();
            }
            finally
            {
                DeviceManager.Reset();
            }
        }

        private static string WriteTexts(TestPathScope scope)
        {
            string data = Path.Combine(scope.PathValue, "data");
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "a.txt"), "The quick brown fox jumps over the lazy dog, twice.");
            File.WriteAllText(Path.Combine(data, "b.txt"), "Pack my box with five dozen liquor jugs. How vexingly quick daft zebras jump!");
            return data;
        }

        private static ModelConfiguration CreateConfiguration(string? checkpoints)
        {
            ModelConfiguration configuration = PrimaTrainingSuites.CreateTinyConfiguration("ResumeModel");
            configuration.Epochs = 3;
            configuration.DropoutRate = 0.2f; // Exercises the random state.
            configuration.EpochCooldownSeconds = 0;
            configuration.DisableThermalProtection = false;
            configuration.CheckpointDirectory = checkpoints;
            configuration.CheckpointIntervalMinutes = 0;
            return configuration;
        }

        private static SafetyGovernor CreateGovernor(ModelConfiguration configuration, Action onStep, int keep = 3)
        {
            // Telemetry is read before every batch, which makes it a convenient per-batch hook.
            return new SafetyGovernor(
                configuration.BuildSafetySettings(),
                new CallbackTelemetryProvider(onStep),
                new SafetyGovernorOptions { SampleInterval = TimeSpan.Zero, CheckpointDirectory = configuration.CheckpointDirectory, CheckpointsToKeep = keep });
        }

        private static LanguageModel TrainUntil(ModelConfiguration configuration, int batch, string data, int keep = 3)
        {
            using CancellationTokenSource cancel = new CancellationTokenSource();
            int batches = 0;
            SafetyGovernor governor = CreateGovernor(configuration, () =>
            {
                if (++batches > batch)
                {
                    cancel.Cancel();
                }
            }, keep);
            LanguageModel model = new LanguageModel(configuration) { SafetyGovernor = governor };
            model.Train(new TextDataLoader(data), null, cancel.Token);
            return model;
        }

        private static void RunInterrupted(TestPathScope scope, int[] cancelAtBatch, Action<LanguageModel, Action<string>, CancellationToken> train, bool streaming = false)
        {
            List<string> expectedLosses = new List<string>();
            RngUtilities.SeedAll(7);
            ModelConfiguration plain = CreateConfiguration(null);
            plain.UseStreamingBatches = streaming;
            using LanguageModel expected = new LanguageModel(plain);
            train(expected, m => Collect(m, expectedLosses), CancellationToken.None);

            string checkpoints = Path.Combine(scope.PathValue, "checkpoints");
            List<string> losses = new List<string>();
            RngUtilities.SeedAll(7);
            LanguageModel? current = null;
            for (int run = 0; run <= cancelAtBatch.Length; run++)
            {
                ModelConfiguration configuration = CreateConfiguration(checkpoints);
                configuration.UseStreamingBatches = streaming;
                string? resume = run == 0 ? null : TestAssertion.NotNull(TrainingCheckpoint.FindLatest(checkpoints, "ResumeModel"), "Cancelling should save a checkpoint.").Directory;
                using CancellationTokenSource cancel = new CancellationTokenSource();
                int batches = 0;
                int stopAfter = run < cancelAtBatch.Length ? cancelAtBatch[run] : int.MaxValue;
                using SafetyGovernor governor = CreateGovernor(configuration, () =>
                {
                    if (++batches > stopAfter)
                    {
                        cancel.Cancel();
                    }
                });
                current?.Dispose();
                if (run > 0)
                {
                    RngUtilities.SeedAll(1000 + run); // The checkpoint, not the process, must supply the random state.
                }

                current = new LanguageModel(configuration) { SafetyGovernor = governor, ResumeFromCheckpoint = resume };
                train(current, m => Collect(m, losses), cancel.Token);
            }

            using LanguageModel actual = current!;
            foreach ((string name, TorchSharp.Modules.Parameter weight) in expected.GetTransformerModel().named_parameters())
            {
                using torch.Tensor other = actual.GetTransformerModel().get_parameter(name)!;
                TestAssertion.True(weight.Equals(other), $"Weights differ after resuming: {name}");
            }

            TestAssertion.Equal(string.Join("|", expectedLosses), string.Join("|", losses), "Epoch losses should cover whole epochs.");
        }

        private static void Collect(string message, List<string> losses)
        {
            if (message.Contains("Average Loss", StringComparison.Ordinal))
            {
                losses.Add(message);
            }
        }

        private sealed class CallbackTelemetryProvider : IHardwareTelemetryProvider
        {
            private readonly Action _onRead;

            public CallbackTelemetryProvider(Action onRead)
            {
                _onRead = onRead;
            }

            public string Name => "callback";

            public HardwareDeviceKind DeviceKind => HardwareDeviceKind.NvidiaGpu;

            public bool IsAvailable => true;

            public HardwareTelemetrySnapshot? Read()
            {
                _onRead();
                return null;
            }

            public void Dispose()
            {
            }
        }
    }
}
