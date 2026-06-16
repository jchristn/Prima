namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Security.Cryptography;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    using Prima.Core;
    using TorchSharp;
    using Touchstone.Core;
    using static TorchSharp.torch;

    /// <summary>
    /// Shared descriptors for core data loading, serialization, and safety edge cases.
    /// </summary>
    public static class PrimaCoreDataSuites
    {
        /// <summary>
        /// Creates the core data and edge-case suite.
        /// </summary>
        /// <returns>Core data suite descriptor.</returns>
        public static TestSuiteDescriptor DataSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: "Core.Data",
                displayName: "Core Data and Edge Cases",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "DatasetHasherHashesAndOrdersFiles",
                        displayName: "DatasetHasher hashes files in deterministic order",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_hash_order");
                            string betaPath = Path.Combine(scope.PathValue, "beta.txt");
                            string alphaPath = Path.Combine(scope.PathValue, "alpha.txt");
                            File.WriteAllText(betaPath, "beta");
                            File.WriteAllText(alphaPath, "alpha");

                            List<DatasetFileHash> hashes = DatasetHasher.HashFiles(new[]
                            {
                                new FileInfo(betaPath),
                                new FileInfo(alphaPath)
                            });

                            TestAssertion.Equal(2, hashes.Count, "Hasher should return one hash per file.");
                            TestAssertion.Equal(alphaPath, hashes[0].Path, "Hasher should sort paths deterministically.");
                            TestAssertion.Equal(ComputeSha256(alphaPath), hashes[0].Sha256, "SHA-256 hash mismatch.");
                            TestAssertion.Equal(new FileInfo(alphaPath).Length, hashes[0].SizeBytes, "File size mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "DatasetHasherRejectsNullInput",
                        displayName: "DatasetHasher rejects null input",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            TestAssertion.Throws<ArgumentNullException>(
                                () => DatasetHasher.HashFiles(null!),
                                "HashFiles should reject null file collections.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "TextDataLoaderRejectsMissingDirectory",
                        displayName: "TextDataLoader rejects a missing directory",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            string missingPath = Path.Combine(Path.GetTempPath(), "prima_missing_" + Guid.NewGuid().ToString("N"));
                            TestAssertion.Throws<DirectoryNotFoundException>(
                                () => _ = new TextDataLoader(missingPath),
                                "TextDataLoader should reject missing directories.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "TextDataLoaderRejectsEmptyDirectory",
                        displayName: "TextDataLoader rejects an empty text directory",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_empty_text");
                            TextDataLoader loader = new TextDataLoader(scope.PathValue);

                            TestAssertion.Throws<InvalidOperationException>(
                                () => loader.GetTextFiles(),
                                "GetTextFiles should fail when no text files exist.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "TextDataLoaderLoadFileRejectsMissingFile",
                        displayName: "TextDataLoader LoadFile rejects missing files",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_text_missing_file");
                            File.WriteAllText(Path.Combine(scope.PathValue, "seed.txt"), "seed");
                            TextDataLoader loader = new TextDataLoader(scope.PathValue);

                            TestAssertion.Throws<FileNotFoundException>(
                                () => loader.LoadFile(Path.Combine(scope.PathValue, "missing.txt")),
                                "LoadFile should reject missing files.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "TextDataLoaderEnumeratesFiles",
                        displayName: "TextDataLoader enumerates file contents",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_text_enumerate");
                            File.WriteAllText(Path.Combine(scope.PathValue, "a.txt"), "alpha");
                            File.WriteAllText(Path.Combine(scope.PathValue, "b.txt"), "beta");

                            TextDataLoader loader = new TextDataLoader(scope.PathValue);
                            List<string> contents = loader.EnumerateFiles()
                                .Select(item => item.Content)
                                .OrderBy(content => content, StringComparer.Ordinal)
                                .ToList();

                            TestAssertion.Equal(2, contents.Count, "Expected two enumerated files.");
                            TestAssertion.Equal("alpha", contents[0], "First enumerated content mismatch.");
                            TestAssertion.Equal("beta", contents[1], "Second enumerated content mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "TextDataLoaderStreamingBatches",
                        displayName: "TextDataLoader creates streaming batches with overlap",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_stream_batches");
                            File.WriteAllText(Path.Combine(scope.PathValue, "data.txt"), "abcdef");

                            TextDataLoader loader = new TextDataLoader(scope.PathValue);
                            ByteTokenizer tokenizer = new ByteTokenizer();
                            List<TrainingBatch> batches = loader.CreateStreamingTrainingBatches(
                                    "abcdef",
                                    tokenizer,
                                    contextSize: 3,
                                    batchSize: 2,
                                    overlap: 1)
                                .ToList();

                            int sequenceCount = loader.GetSequenceCount("abcdef", tokenizer, contextSize: 3, overlap: 1);

                            TestAssertion.Equal(3, sequenceCount, "Streaming sequence count mismatch.");
                            TestAssertion.Equal(2, batches.Count, "Streaming batch count mismatch.");
                            TestAssertion.Equal(2, batches[0].Inputs.GetLength(0), "First batch size mismatch.");
                            TestAssertion.Equal(3, batches[0].Inputs.GetLength(1), "Context size mismatch.");
                            TestAssertion.Equal(1, batches[1].Inputs.GetLength(0), "Final partial batch size mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "TextDataLoaderRejectsInvalidOverlap",
                        displayName: "TextDataLoader rejects invalid streaming overlap",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_stream_invalid");
                            File.WriteAllText(Path.Combine(scope.PathValue, "data.txt"), "abcdef");

                            TextDataLoader loader = new TextDataLoader(scope.PathValue);
                            ByteTokenizer tokenizer = new ByteTokenizer();

                            TestAssertion.Throws<ArgumentOutOfRangeException>(
                                () => loader.CreateStreamingTrainingBatches("abcdef", tokenizer, 3, 1, 3).ToList(),
                                "CreateStreamingTrainingBatches should reject overlap equal to context size.");
                            TestAssertion.Throws<ArgumentOutOfRangeException>(
                                () => loader.GetSequenceCount("abcdef", tokenizer, 3, -1),
                                "GetSequenceCount should reject negative overlap.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "StructuredDataLoaderFiltersSplits",
                        displayName: "StructuredDataLoader filters JSONL records by split",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_jsonl_filter");
                            string jsonlPath = Path.Combine(scope.PathValue, "records.jsonl");
                            File.WriteAllText(
                                jsonlPath,
                                "{\"id\":\"1\",\"split\":\"train\",\"text\":\"training row\"}" + Environment.NewLine +
                                "{\"id\":\"2\",\"split\":\"VAL\",\"text\":\"validation row\"}" + Environment.NewLine +
                                "{\"id\":\"3\",\"split\":\"test\",\"text\":\"test row\"}");

                            StructuredDataLoader loader = new StructuredDataLoader(scope.PathValue);
                            List<StructuredRecord> trainingRecords = loader.EnumerateRecords("TRAIN").ToList();

                            TestAssertion.Equal(3, loader.GetRecordCount(), "Total JSONL record count mismatch.");
                            TestAssertion.Equal(1, trainingRecords.Count, "Train split count mismatch.");
                            TestAssertion.Equal("training row", trainingRecords[0].Text, "Train split text mismatch.");
                            TestAssertion.Equal(1, loader.GetRecordCount("val"), "Validation split count mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "StructuredDataLoaderRejectsMissingJsonl",
                        displayName: "StructuredDataLoader rejects directories without JSONL files",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_no_jsonl");
                            File.WriteAllText(Path.Combine(scope.PathValue, "data.txt"), "plain text");
                            StructuredDataLoader loader = new StructuredDataLoader(scope.PathValue);

                            TestAssertion.Throws<InvalidOperationException>(
                                () => loader.EnumerateRecords().ToList(),
                                "EnumerateRecords should fail when no JSONL files exist.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "StructuredDataLoaderRejectsInvalidJson",
                        displayName: "StructuredDataLoader rejects invalid JSONL rows",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_bad_jsonl");
                            File.WriteAllText(Path.Combine(scope.PathValue, "records.jsonl"), "{not valid json}");
                            StructuredDataLoader loader = new StructuredDataLoader(scope.PathValue);

                            TestAssertion.Throws<JsonException>(
                                () => loader.EnumerateRecords().ToList(),
                                "Invalid JSONL rows should surface JsonException.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "StructuredDataLoaderRejectsMissingText",
                        displayName: "StructuredDataLoader rejects records without text",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_jsonl_missing_text");
                            File.WriteAllText(Path.Combine(scope.PathValue, "records.jsonl"), "{\"id\":\"1\",\"split\":\"train\"}");
                            StructuredDataLoader loader = new StructuredDataLoader(scope.PathValue);

                            TestAssertion.Throws<InvalidOperationException>(
                                () => loader.EnumerateRecords().ToList(),
                                "Records without text should be rejected.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "StructuredDataLoaderBuildTrainingText",
                        displayName: "StructuredDataLoader builds training text with conditioning tags",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_jsonl_text");
                            File.WriteAllText(Path.Combine(scope.PathValue, "records.jsonl"), "{\"text\":\"placeholder\"}");

                            StructuredDataLoader loader = new StructuredDataLoader(scope.PathValue);
                            StructuredRecord record = new StructuredRecord
                            {
                                Id = "row-1",
                                Source = "unit-test",
                                Text = "Hello world",
                                Metadata = new Dictionary<string, string> { ["domain"] = "docs" },
                                Features = new Dictionary<string, string> { ["lang"] = "en" },
                                Annotations = new Dictionary<string, string> { ["label"] = "accepted" }
                            };
                            StructuredTrainingOptions options = new StructuredTrainingOptions
                            {
                                IncludeMetadata = true,
                                IncludeFeatures = true,
                                IncludeAnnotations = true
                            };

                            string text = loader.BuildTrainingText(record, options);

                            TestAssertion.True(text.Contains("<META:id=row-1>", StringComparison.Ordinal), "Training text should include record id.");
                            TestAssertion.True(text.Contains("<META:source=unit-test>", StringComparison.Ordinal), "Training text should include source.");
                            TestAssertion.True(text.Contains("<META:domain=docs>", StringComparison.Ordinal), "Training text should include metadata.");
                            TestAssertion.True(text.Contains("<FEAT:lang=en>", StringComparison.Ordinal), "Training text should include features.");
                            TestAssertion.True(text.Contains("<ANN:label=accepted>", StringComparison.Ordinal), "Training text should include annotations.");
                            TestAssertion.True(text.EndsWith("Hello world", StringComparison.Ordinal), "Training text should end with record text.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "StructuredDataLoaderBuildTrainingTextRejectsNulls",
                        displayName: "StructuredDataLoader BuildTrainingText rejects null inputs",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_jsonl_nulls");
                            File.WriteAllText(Path.Combine(scope.PathValue, "records.jsonl"), "{\"text\":\"placeholder\"}");
                            StructuredDataLoader loader = new StructuredDataLoader(scope.PathValue);

                            TestAssertion.Throws<ArgumentNullException>(
                                () => loader.BuildTrainingText(null!, new StructuredTrainingOptions()),
                                "BuildTrainingText should reject null records.");
                            TestAssertion.Throws<ArgumentNullException>(
                                () => loader.BuildTrainingText(new StructuredRecord { Text = "text" }, null!),
                                "BuildTrainingText should reject null options.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "TokenizerFactoryRejectsMissingWordVocabulary",
                        displayName: "TokenizerFactory rejects missing Word vocabulary path",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            ModelConfiguration configuration = new ModelConfiguration
                            {
                                TokenizerType = TokenizerType.Word
                            };

                            TestAssertion.Throws<ArgumentException>(
                                () => TokenizerFactory.Create(configuration),
                                "Word tokenizer creation should require a vocabulary path.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "TokenizerFactoryRejectsMissingBpeFiles",
                        displayName: "TokenizerFactory rejects missing BPE files",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            ModelConfiguration configuration = new ModelConfiguration
                            {
                                TokenizerType = TokenizerType.Bpe
                            };

                            TestAssertion.Throws<ArgumentException>(
                                () => TokenizerFactory.Create(configuration),
                                "BPE tokenizer creation should require vocabulary and merges paths.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "TokenizerFactoryHandlesLegacyMetadata",
                        displayName: "TokenizerFactory creates byte tokenizer for legacy metadata",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            ModelMetadata metadata = new ModelMetadata
                            {
                                TokenizerType = TokenizerType.Word,
                                Tokenizer = null
                            };

                            ITokenizer tokenizer = TokenizerFactory.Create(metadata);
                            TestAssertion.True(tokenizer is ByteTokenizer, "Legacy metadata without tokenizer data should use ByteTokenizer.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "TokenizerFactoryRejectsUnknownTokenizerType",
                        displayName: "TokenizerFactory rejects unknown tokenizer types",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            ModelConfiguration configuration = new ModelConfiguration
                            {
                                TokenizerType = (TokenizerType)999
                            };

                            TestAssertion.Throws<ArgumentException>(
                                () => TokenizerFactory.Create(configuration),
                                "Unknown tokenizer type should be rejected.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "ModelSerializerRejectsInvalidInputs",
                        displayName: "ModelSerializer rejects invalid inputs",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using LanguageModel model = new LanguageModel(PrimaTrainingSuites.CreateTinyConfiguration("SerializerInputModel"));

                            TestAssertion.Throws<ArgumentNullException>(
                                () => ModelSerializer.SaveMetadata(null!, "metadata.json"),
                                "SaveMetadata should reject null models.");
                            TestAssertion.Throws<ArgumentNullException>(
                                () => ModelSerializer.SaveMetadata(model, null!),
                                "SaveMetadata should reject null metadata paths.");
                            TestAssertion.Throws<ArgumentNullException>(
                                () => ModelSerializer.LoadMetadata(null!),
                                "LoadMetadata should reject null metadata paths.");
                            TestAssertion.Throws<ArgumentNullException>(
                                () => ModelSerializer.CreateModelFromMetadata(null!),
                                "CreateModelFromMetadata should reject null metadata.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "ModelSerializerRejectsMissingMetadataFile",
                        displayName: "ModelSerializer rejects missing metadata files",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            string missingPath = Path.Combine(Path.GetTempPath(), "prima_missing_metadata_" + Guid.NewGuid().ToString("N") + ".json");

                            TestAssertion.Throws<FileNotFoundException>(
                                () => ModelSerializer.LoadMetadata(missingPath),
                                "LoadMetadata should reject missing files.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "ModelSerializerRejectsInvalidJson",
                        displayName: "ModelSerializer rejects invalid metadata JSON",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_bad_metadata");
                            string metadataPath = Path.Combine(scope.PathValue, "metadata.json");
                            File.WriteAllText(metadataPath, "{invalid json}");

                            TestAssertion.Throws<JsonException>(
                                () => ModelSerializer.LoadMetadata(metadataPath),
                                "Invalid metadata JSON should surface JsonException.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "InferenceSafetyManagerTracksAndCancels",
                        displayName: "InferenceSafetyManager tracks tokens and honors cancellation",
                        executeAsync: async ct =>
                        {
                            ModelConfiguration configuration = new ModelConfiguration
                            {
                                MaxTokensPerSecond = 0,
                                DisableThermalProtection = true,
                                GenerationTimeoutSeconds = 0
                            };

                            using InferenceSafetyManager manager = new InferenceSafetyManager(configuration);
                            manager.StartGeneration();
                            manager.AfterToken();
                            manager.AfterToken();

                            ValueTuple<int, double, double> statistics = manager.GetStatistics();
                            TestAssertion.Equal(2, manager.TokensGenerated, "Token counter mismatch.");
                            TestAssertion.Equal(2, statistics.Item1, "Statistics token count mismatch.");
                            TestAssertion.True(statistics.Item2 >= 0, "Elapsed seconds should be non-negative.");
                            TestAssertion.True(statistics.Item3 >= 0, "Tokens per second should be non-negative.");

                            using CancellationTokenSource cancellation = new CancellationTokenSource();
                            cancellation.Cancel();
                            bool shouldContinue = await manager.CheckBeforeTokenAsync(cancellation.Token).ConfigureAwait(false);

                            ct.ThrowIfCancellationRequested();
                            TestAssertion.False(shouldContinue, "Cancelled token should stop generation.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "TrainingSafetyManagerDisabledProtectionContinues",
                        displayName: "TrainingSafetyManager continues when thermal protection is disabled",
                        executeAsync: async ct =>
                        {
                            using TestPathScope scope = new TestPathScope("prima_training_safety");
                            ModelConfiguration configuration = PrimaTrainingSuites.CreateTinyConfiguration("SafetyDisabledModel");
                            configuration.DisableThermalProtection = true;
                            configuration.EpochCooldownSeconds = 0;
                            configuration.CheckpointIntervalMinutes = 0;
                            configuration.CheckpointDirectory = scope.PathValue;

                            using TrainingSafetyManager manager = new TrainingSafetyManager(configuration);
                            bool shouldContinue = await manager.CheckBeforeBatchAsync(2, 7, ct).ConfigureAwait(false);
                            string checkpointPath = manager.GetThermalCheckpointPath(configuration.ModelName, 2, 7, isEmergency: true);
                            TrainingCheckpointMetadata metadata = new TrainingCheckpointMetadata();
                            manager.UpdateCheckpointMetadata(metadata);
                            manager.AfterBatch(2, 7);
                            await manager.AfterEpochAsync(2, ct).ConfigureAwait(false);
                            manager.OnTrainingComplete();

                            TestAssertion.True(shouldContinue, "Disabled thermal protection should allow training to continue.");
                            TestAssertion.Equal(
                                Path.Combine(scope.PathValue, "SafetyDisabledModel_checkpoint_epoch2_batch7_emergency.bin"),
                                checkpointPath,
                                "Thermal checkpoint path mismatch.");
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Core.Data",
                        caseId: "RngUtilitiesRestoreCpuState",
                        displayName: "RngUtilities restores CPU RNG state",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            RngUtilities.SeedAll(1234);

                            using Tensor state = RngUtilities.CaptureCpuState();
                            using Tensor first = TorchSharp.torch.rand(new long[] { 4 });
                            RngUtilities.RestoreCpuState(state);
                            using Tensor second = TorchSharp.torch.rand(new long[] { 4 });

                            float[] firstValues = first.cpu().data<float>().ToArray();
                            float[] secondValues = second.cpu().data<float>().ToArray();

                            for (int index = 0; index < firstValues.Length; index++)
                            {
                                TestAssertion.True(
                                    Math.Abs(firstValues[index] - secondValues[index]) <= 1e-7f,
                                    "Restored RNG state should reproduce random values.");
                            }

                            return Task.CompletedTask;
                        })
                });
        }

        private static string ComputeSha256(string path)
        {
            using FileStream stream = File.OpenRead(path);
            using SHA256 sha = SHA256.Create();
            byte[] bytes = sha.ComputeHash(stream);
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }
    }
}
