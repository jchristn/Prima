namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading.Tasks;

    using Prima.Core;
    using Prima.Workbench.Data;
    using Prima.Workbench.Models;
    using Prima.Workbench.Services;
    using Prima.Workbench.ViewModels;
    using Touchstone.Core;

    /// <summary>
    /// Shared descriptors checking that settings and files do what they say: safety modes, device settings,
    /// tokenizer files and spacing, training file selection, conversions, and continuing a run in the desktop app.
    /// </summary>
    public static class PrimaSettingsSuites
    {
        private const string SuiteId = "Settings";

        /// <summary>
        /// Creates the settings suite.
        /// </summary>
        /// <returns>Settings suite descriptor.</returns>
        public static TestSuiteDescriptor SettingsSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: SuiteId,
                displayName: "Settings and Files Take Effect",
                cases: new List<TestCaseDescriptor>
                {
                    Case("SafetyModesKeepPresets", "Unrestricted and performance modes keep their own switches", () =>
                    {
                        SafetySettings unrestricted = new ModelConfiguration { SafetyMode = SafetyMode.Unrestricted }.BuildSafetySettings();
                        TestAssertion.False(unrestricted.ThermalProtectionEnabled, "Unrestricted should turn thermal protection off.");
                        TestAssertion.True(unrestricted.AllowMemoryOverflow && unrestricted.AllowLargeContext, "Unrestricted should allow large runs.");

                        TestAssertion.False(new ModelConfiguration { SafetyMode = SafetyMode.Performance }.BuildSafetySettings().GcBetweenEpochs, "Performance skips the collection between epochs.");

                        SafetySettings balanced = new ModelConfiguration { SafetyMode = SafetyMode.Balanced }.BuildSafetySettings();
                        TestAssertion.True(balanced.ThermalProtectionEnabled && balanced.GcBetweenEpochs, "Balanced keeps both on.");
                        TestAssertion.False(balanced.AllowMemoryOverflow || balanced.AllowLargeContext, "Balanced allows neither.");
                    }),

                    Case("AllowFlagsAreSeparate", "Allowing a large context does not also allow a large batch", () =>
                    {
                        SafetySettings settings = new ModelConfiguration { AllowLargeContext = true }.BuildSafetySettings();
                        TestAssertion.True(settings.AllowLargeContext, "The context size was allowed.");
                        TestAssertion.False(settings.AllowMemoryOverflow, "The batch size was not.");
                    }),

                    Case("OptOutsStayWithTheRun", "A model file does not carry disabled protection to the next run", () =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_optout");
                        ModelConfiguration configuration = PrimaTrainingSuites.CreateTinyConfiguration("optout");
                        configuration.SafetyMode = SafetyMode.Unrestricted;
                        configuration.DisableThermalProtection = true;
                        string path = Path.Combine(scope.PathValue, "model.json");
                        using (LanguageModel model = new LanguageModel(configuration))
                        {
                            ModelSerializer.SaveMetadata(model, path);
                        }

                        ModelConfiguration loaded = ModelSerializer.LoadMetadata(path).Configuration;
                        TestAssertion.Equal(SafetyMode.Balanced, loaded.SafetyMode, "Unrestricted should not be inherited.");
                        TestAssertion.False(loaded.DisableThermalProtection, "Disabled protection should not be inherited.");
                    }),

                    Case("BpeFilesRoundTrip", "Saved BPE files load back exactly, including spaces and line breaks", () =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_bpe_files");
                        string text = string.Concat(Enumerable.Repeat("the cat sat on the mat\n\tC:\\new \\s path\r\n", 6));
                        BpeTokenizer original = TokenizerBuilder.BuildBpe(new[] { text }, new TokenizerBuildOptions { VocabularySize = 200 });
                        string vocab = Path.Combine(scope.PathValue, "vocab.txt");
                        string merges = Path.Combine(scope.PathValue, "merges.txt");
                        original.Save(vocab, merges);
                        BpeTokenizer loaded = BpeTokenizer.FromFiles(vocab, merges);
                        TestAssertion.Equal(original.VocabularySize, loaded.VocabularySize, "Vocabulary size mismatch.");
                        TestAssertion.True(original.Encode(text).SequenceEqual(loaded.Encode(text)), "Token ids should match.");
                        TestAssertion.Equal(text, loaded.Decode(loaded.Encode(text)), "Text should survive.");

                        File.WriteAllLines(vocab, new[] { "<PAD>", "<BOS>", "<EOS>", "<UNK>", "a", "b", "ab" });
                        File.WriteAllLines(merges, new[] { "a b" });
                        TestAssertion.Equal("abab", BpeTokenizer.FromFiles(vocab, merges).Decode(BpeTokenizer.FromFiles(vocab, merges).Encode("abab")), "Plain files should still load.");
                    }),

                    Case("WordSpacing", "Decoded words are spaced like ordinary text, whole or streamed", () =>
                    {
                        foreach (string text in new[]
                        {
                            "hello, world. how are you? fine!",
                            "she said \"come here\" and left.",
                            "it's a well-known fact (see below): don't.",
                            "pi is 3.14, about 1,000 times; at 10:30 or so.",
                            "one, 2, 3.",
                            "the dogs' tails",
                        })
                        {
                            WordTokenizer tokenizer = TokenizerBuilder.BuildWord(new[] { text }, new TokenizerBuildOptions { MinWordFrequency = 1 });
                            long[] tokens = tokenizer.Encode(text);
                            TestAssertion.Equal(text, tokenizer.Decode(tokens), "Decoded text mismatch.");
                            for (int i = 1; i < tokens.Length; i++)
                            {
                                TestAssertion.True(text.StartsWith(tokenizer.Decode(tokens[..i]), StringComparison.Ordinal), "Later tokens must not change earlier text: " + text);
                            }
                        }
                    }),

                    Case("StreamedWordsHaveSpaces", "Streamed word-model output equals the text decoded at once", () =>
                    {
                        DeviceManager.Reset();
                        WordTokenizer tokenizer = TokenizerBuilder.BuildWord(new[] { "the dog ate the cat and ran home" }, new TokenizerBuildOptions { MinWordFrequency = 1 });
                        ModelConfiguration configuration = PrimaTrainingSuites.CreateTinyConfiguration("words");
                        configuration.TokenizerType = TokenizerType.Word;
                        using LanguageModel model = new LanguageModel(configuration, tokenizer);
                        model.Initialize();
                        string streamed = string.Concat(model.GenerateStreaming("the dog", 12, 1.0f));
                        string[] words = streamed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                        TestAssertion.True(words.All(w => tokenizer.Encode(w).Length == 1), "Words should be separated: " + streamed);
                        TestAssertion.True(streamed.Length == 0 || streamed[0] == ' ', "The first word should be separated from the prompt: " + streamed);
                        DeviceManager.Reset();
                    }),

                    Case("EmojiCharset", "A literal character set may contain emoji", () =>
                    {
                        ITokenizer tokenizer = TokenizerFactory.Create(new ModelConfiguration { TokenizerType = TokenizerType.Character, CharacterSet = "ab \U0001F600\U0001F680" });
                        TestAssertion.Equal("a \U0001F680b\U0001F600", tokenizer.Decode(tokenizer.Encode("a \U0001F680b\U0001F600")), "Emoji should round-trip.");
                    }),

                    Case("LoadersReadTheSameFilesInOrder", "The loaders read .txt, .md and .text files in name order", () =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_files");
                        foreach (string name in new[] { "c.txt", "a.md", "b.text", "skip.csv", "z.jsonl", "y.jsonl" })
                        {
                            File.WriteAllText(Path.Combine(scope.PathValue, name), $"{{\"id\":\"{name}\",\"text\":\"x\"}}");
                        }

                        TestAssertion.Equal("a.md,b.text,c.txt", string.Join(",", new TextDataLoader(scope.PathValue).GetTextFiles().Select(f => f.Name)), "Text files mismatch.");
                        TestAssertion.Equal("y.jsonl,z.jsonl", string.Join(",", new StructuredDataLoader(scope.PathValue).EnumerateRecords().Select(r => r.Id)), "JSONL files mismatch.");
                    }),

                    Case("DesktopDeviceSettings", "The desktop Compute device settings choose the device", () =>
                    {
                        TestAssertion.Equal(DeviceManager.DevicePreference.Auto, ComputeDevice.Choose(new AppSettings()), "Default is Auto.");
                        TestAssertion.Equal(DeviceManager.DevicePreference.Gpu, ComputeDevice.Choose(new AppSettings { DefaultDevice = "GPU" }, "Auto"), "Auto follows Settings.");
                        TestAssertion.Equal(DeviceManager.DevicePreference.Cpu, ComputeDevice.Choose(new AppSettings { DefaultDevice = "GPU" }, "CPU"), "The run's choice wins.");
                        TestAssertion.Equal(DeviceManager.DevicePreference.Cpu, ComputeDevice.Choose(new AppSettings { ForceCpu = true }, "GPU"), "Always use the CPU wins over everything.");

                        ModelConfiguration target = new ModelConfiguration();
                        DeviceManager.Reset();
                        ComputeDevice.Apply(target, new AppSettings { ForceCpu = true, MinimumGpuMemoryMb = 2048 });
                        TestAssertion.Equal(2048, target.MinimumGpuMemoryMb, "Minimum memory should be passed on.");
                        TestAssertion.False(DeviceManager.IsGpu, "The CPU should be in use.");
                        DeviceManager.Reset();
                    }),

                    Case("DeviceSwitchesOnlyWhenIdle", "The device can change only while no model is loaded", () =>
                    {
                        DeviceManager.Reset();
                        TestAssertion.True(DeviceManager.TrySwitch(DeviceManager.DevicePreference.Cpu), "First use.");
                        LanguageModel model = new LanguageModel(PrimaTrainingSuites.CreateTinyConfiguration("switch"));
                        model.Initialize();
                        TestAssertion.False(DeviceManager.TrySwitch(DeviceManager.DevicePreference.Auto), "A loaded model keeps its device.");
                        TestAssertion.False(DeviceManager.IsGpu, "The device must not have moved.");
                        model.Dispose();
                        TestAssertion.True(DeviceManager.TrySwitch(DeviceManager.DevicePreference.Auto), "It can switch once the model is gone.");
                        DeviceManager.Reset();
                    }),

                    Case("OnlyWorkingConversionsOffered", "Only conversions that work are offered", () =>
                    {
                        ConversionService service = new ConversionService(null!, null!);
                        foreach (ConversionFormat source in Enum.GetValues<ConversionFormat>())
                        {
                            foreach (ConversionFormat target in Enum.GetValues<ConversionFormat>())
                            {
                                bool expected = source == ConversionFormat.PrimaBinary && target != ConversionFormat.PrimaBinary;
                                TestAssertion.Equal(expected, service.IsConversionSupported(source, target), $"{source} to {target}");
                            }
                        }
                    }),

                    new TestCaseDescriptor(SuiteId, "ModelsUpdatedWhileListed", "Models can be updated while they are being listed, as when marking missing files", async ct =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_models_update");
                        ModelRepository repository = new ModelRepository(new PrimaDatabaseStub(scope.PathValue));
                        await repository.CreateAsync(new ModelEntry { Name = "one", Status = ModelStatus.Ready });
                        await repository.CreateAsync(new ModelEntry { Name = "two", Status = ModelStatus.Ready });
                        int updated = 0;
                        await foreach (ModelEntry model in repository.SearchAsync())
                        {
                            model.Status = ModelStatus.Missing;
                            await repository.UpdateAsync(model);
                            updated++;
                        }

                        TestAssertion.Equal(2, updated, "Every model should be listed.");
                    }),

                    new TestCaseDescriptor(SuiteId, "TrainingScreenNamesFile", "The Training screen names the output file automatically and reports the real GPU", ct =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_training_screen");
                        PrimaDatabaseStub database = new PrimaDatabaseStub(scope.PathValue);
                        using GpuMonitorService monitor = new GpuMonitorService(new SettingsRepository(database), new ThermalEventRepository(database));
                        TrainingRunRepository runs = new TrainingRunRepository(database);
                        ModelRepository models = new ModelRepository(database);
                        DatasetRepository datasets = new DatasetRepository(database, runs);
                        TrainingViewModel screen = new TrainingViewModel(new TrainingService(models, datasets, runs, monitor), null!, datasets, models, monitor, null!);

                        screen.OnNavigatedTo();
                        TestAssertion.True(screen.AutoGenerateOutputPath, "Automatic naming should be on by default.");
                        TestAssertion.True(IsAutomatic(screen.OutputPath), "The file should be named when the screen opens.");

                        ModelEntry existing = new ModelEntry { Name = "existing", FilePath = Path.Combine(scope.PathValue, "existing.bin") };
                        screen.SelectedOutputModel = existing;
                        TestAssertion.Equal(existing.FilePath, screen.OutputPath, "Replacing a model should use its file.");
                        screen.SelectedOutputModel = null;
                        TestAssertion.True(screen.AutoGenerateOutputPath && IsAutomatic(screen.OutputPath), "Clearing the choice should not leave the old model's file selected.");

                        screen.AutoGenerateOutputPath = false;
                        screen.OutputPath = existing.FilePath;
                        screen.AutoGenerateOutputPath = true;
                        TestAssertion.True(IsAutomatic(screen.OutputPath), "Ticking the box should name the file.");

                        screen.OutputPath = existing.FilePath;
                        screen.TrainAnotherCommand.Execute(null);
                        TestAssertion.True(IsAutomatic(screen.OutputPath), "Training another model should not reuse the last file.");

                        screen.RefreshDeviceInfoCommand.Execute(null);
                        TestAssertion.Equal(monitor.IsGpuAvailable || RngUtilities.IsMpsAvailable, screen.HasGpuAvailable, "Apple GPUs count as GPUs.");
                        return Task.CompletedTask;

                        static bool IsAutomatic(string? path) => Path.GetFileName(path)?.StartsWith("MyModel_", StringComparison.Ordinal) == true;
                    }),

                    new TestCaseDescriptor(SuiteId, "DesktopContinuesInterruptedRun", "The desktop app finds, continues and then forgets an interrupted run", async ct =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_desktop_resume");
                        DeviceManager.Reset();
                        string data = Path.Combine(scope.PathValue, "data");
                        Directory.CreateDirectory(data);
                        File.WriteAllText(Path.Combine(data, "a.md"), string.Concat(Enumerable.Repeat("Some training text to learn from. ", 40)));
                        PrimaDatabaseStub database = new PrimaDatabaseStub(scope.PathValue);
                        using GpuMonitorService monitor = new GpuMonitorService(new SettingsRepository(database), new ThermalEventRepository(database));
                        TrainingRunRepository runs = new TrainingRunRepository(database);
                        TrainingService service = new TrainingService(new ModelRepository(database), new DatasetRepository(database, runs), runs, monitor);
                        string? error = null;
                        service.TrainingCompleted += r => error = r.ErrorMessage;

                        TrainingConfiguration first = CreateRun(data, Path.Combine(scope.PathValue, "models", "run_1.bin"));
                        TestAssertion.True(await service.FindInterruptedRunAsync(first) == null, "Nothing to continue yet.");

                        int updates = 0;
                        Action<TrainingProgress> cancelLater = p =>
                        {
                            if (p.CurrentBatch >= 2 && ++updates == 1)
                            {
                                service.CancelTraining();
                            }
                        };
                        service.ProgressUpdated += cancelLater;
                        TrainingResult cancelled = await service.StartTrainingAsync(first);
                        service.ProgressUpdated -= cancelLater;
                        TestAssertion.False(cancelled.Success, "The first run should be cancelled.");
                        TestAssertion.True(cancelled.Cancelled, "A stop that was asked for is marked as one, so the screens do not call it a failure.");

                        TrainingConfiguration second = first with { OutputPath = Path.Combine(scope.PathValue, "models", "run_2.bin") };
                        TrainingCheckpoint checkpoint = TestAssertion.NotNull(await service.FindInterruptedRunAsync(second), "The cancelled run should be found. " + error);
                        TestAssertion.True(await service.FindInterruptedRunAsync(second with { Layers = 2 }) == null, "Other settings are a different run.");

                        TrainingResult finished = await service.StartTrainingAsync(second with { ResumeCheckpointPath = checkpoint.Directory });
                        TestAssertion.True(finished.Success, "The continued run should finish: " + finished.ErrorMessage);
                        TestAssertion.True(File.Exists(second.OutputPath), "The model should be saved.");
                        TestAssertion.True(await service.FindInterruptedRunAsync(second) == null, "A finished run is not offered again.");
                        DeviceManager.Reset();
                    }),
                });
        }

        private static TrainingConfiguration CreateRun(string data, string output)
        {
            return new TrainingConfiguration(
                ModelName: "DesktopRun",
                DataPath: data,
                OutputPath: output,
                Epochs: 3,
                BatchSize: 4,
                LearningRate: 0.001f,
                Layers: 1,
                Heads: 2,
                EmbeddingDim: 16,
                FeedForwardDim: 32,
                ContextLength: 16,
                Dropout: 0.1f,
                TokenizerType: "Character",
                VocabularyPath: null,
                UseGpu: false,
                AddToLibrary: false,
                SafetyMode: "Unrestricted");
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
    }
}
