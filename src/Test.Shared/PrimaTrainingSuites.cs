namespace Test.Shared
{
    using System.Collections.Generic;
    using System.IO;
    using System.Threading.Tasks;

    using Prima.Core;
    using Touchstone.Core;

    /// <summary>
    /// Shared descriptors for training, serialization, and inference workflows.
    /// </summary>
    public static class PrimaTrainingSuites
    {
        /// <summary>
        /// Creates the training workflow suite.
        /// </summary>
        /// <returns>Training workflow suite descriptor.</returns>
        public static TestSuiteDescriptor TrainingWorkflowSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: "Training",
                displayName: "Training Workflows",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: "Training",
                        caseId: "GenerateSyntheticTrainingData",
                        displayName: "Synthetic training data generator creates text files",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_training_data");
                            long characters = SyntheticDataGenerator.GenerateTrainingData(scope.PathValue, numberOfFiles: 3, sentencesPerFile: 20);

                            TestAssertion.True(characters > 0, "Generated training data should contain characters.");
                            TestAssertion.Equal(3, Directory.GetFiles(scope.PathValue, "*.txt").Length, "Training data generator should create three files.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Training",
                        caseId: "GenerateSyntheticFineTuningData",
                        displayName: "Synthetic fine-tuning data generator creates text files",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_finetune_data");
                            long characters = SyntheticDataGenerator.GenerateFineTuningData(scope.PathValue, numberOfFiles: 2, paragraphsPerFile: 4);

                            TestAssertion.True(characters > 0, "Generated fine-tuning data should contain characters.");
                            TestAssertion.Equal(2, Directory.GetFiles(scope.PathValue, "*.txt").Length, "Fine-tuning generator should create two files.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Training",
                        caseId: "GenerateJsonlData",
                        displayName: "JSONL data generator creates records",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_jsonl_data");
                            SyntheticDataGenerator.GenerateJsonlData(scope.PathValue);

                            string jsonlPath = Path.Combine(scope.PathValue, "sample.jsonl");
                            TestAssertion.True(File.Exists(jsonlPath), "JSONL file should be created.");
                            TestAssertion.Equal(3, File.ReadAllLines(jsonlPath).Length, "JSONL generator should create three records.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Training",
                        caseId: "TrainSaveLoadGenerate",
                        displayName: "LanguageModel trains, saves, loads, and generates text",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            DeviceManager.Reset();

                            using TestPathScope scope = new TestPathScope("prima_train_model");
                            string trainingDirectory = Path.Combine(scope.PathValue, "training");
                            string modelPath = Path.Combine(scope.PathValue, "model.bin");
                            string metadataPath = Path.ChangeExtension(modelPath, ".json");
                            SyntheticDataGenerator.GenerateTrainingData(trainingDirectory, numberOfFiles: 1, sentencesPerFile: 30);

                            ModelConfiguration configuration = CreateTinyConfiguration("TrainingWorkflowModel");

                            using (LanguageModel model = new LanguageModel(configuration))
                            {
                                TextDataLoader loader = new TextDataLoader(trainingDirectory);
                                model.Train(loader, progressCallback: null, cancellationToken: ct, progressIntervalMs: 1000);
                                model.Save(modelPath);
                                ModelSerializer.SaveMetadata(model, metadataPath);

                                string output = model.Generate("The cat ", maxLength: 6, temperature: 0.8f);
                                TestAssertion.True(!string.IsNullOrEmpty(output), "Trained model should generate output.");
                            }

                            TestAssertion.True(File.Exists(modelPath), "Model file should be created.");
                            TestAssertion.True(File.Exists(metadataPath), "Metadata file should be created.");

                            ModelMetadata metadata = ModelSerializer.LoadMetadata(metadataPath);
                            using (LanguageModel loadedModel = ModelSerializer.CreateModelFromMetadata(metadata))
                            {
                                loadedModel.Load(modelPath);
                                string output = loadedModel.Generate("The cat ", maxLength: 6, temperature: 0.8f);
                                TestAssertion.True(!string.IsNullOrEmpty(output), "Loaded model should generate output.");
                            }

                            DeviceManager.Reset();
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Training",
                        caseId: "TrainStructuredJsonl",
                        displayName: "LanguageModel trains from JSONL structured records",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            DeviceManager.Reset();

                            using TestPathScope scope = new TestPathScope("prima_train_jsonl");
                            SyntheticDataGenerator.GenerateJsonlData(scope.PathValue);

                            ModelConfiguration configuration = CreateTinyConfiguration("JsonlWorkflowModel");
                            configuration.ContextSize = 8;
                            configuration.BatchSize = 2;

                            StructuredTrainingOptions options = new StructuredTrainingOptions
                            {
                                Split = "train",
                                IncludeMetadata = true,
                                IncludeFeatures = true,
                                IncludeAnnotations = true
                            };

                            using (LanguageModel model = new LanguageModel(configuration))
                            {
                                StructuredDataLoader loader = new StructuredDataLoader(scope.PathValue);
                                model.Train(loader, options, progressCallback: null, cancellationToken: ct, progressIntervalMs: 1000);
                                TestAssertion.True(model.IsInitialized, "JSONL-trained model should be initialized.");
                            }

                            DeviceManager.Reset();
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Training",
                        caseId: "FineTuneWorkflow",
                        displayName: "LanguageModel fine-tunes a saved base model",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            DeviceManager.Reset();

                            using TestPathScope scope = new TestPathScope("prima_finetune_model");
                            string trainingDirectory = Path.Combine(scope.PathValue, "training");
                            string fineTuningDirectory = Path.Combine(scope.PathValue, "finetune");
                            string baseModelPath = Path.Combine(scope.PathValue, "base_model.bin");
                            string fineTunedModelPath = Path.Combine(scope.PathValue, "finetuned_model.bin");

                            SyntheticDataGenerator.GenerateTrainingData(trainingDirectory, numberOfFiles: 1, sentencesPerFile: 20);
                            SyntheticDataGenerator.GenerateFineTuningData(fineTuningDirectory, numberOfFiles: 1, paragraphsPerFile: 3);

                            ModelConfiguration configuration = CreateTinyConfiguration("FineTuneWorkflowModel");

                            using (LanguageModel baseModel = new LanguageModel(configuration))
                            {
                                TextDataLoader loader = new TextDataLoader(trainingDirectory);
                                baseModel.Train(loader, progressCallback: null, cancellationToken: ct, progressIntervalMs: 1000);
                                baseModel.Save(baseModelPath);
                                ModelSerializer.SaveMetadata(baseModel, Path.ChangeExtension(baseModelPath, ".json"));
                            }

                            ModelMetadata metadata = ModelSerializer.LoadMetadata(Path.ChangeExtension(baseModelPath, ".json"));
                            metadata.Configuration.Epochs = 1;
                            metadata.Configuration.LearningRate = 0.0001f;
                            metadata.Configuration.BatchSize = 2;

                            using (LanguageModel fineTunedModel = ModelSerializer.CreateModelFromMetadata(metadata))
                            {
                                fineTunedModel.Load(baseModelPath);
                                TextDataLoader loader = new TextDataLoader(fineTuningDirectory);
                                fineTunedModel.Train(loader, progressCallback: null, cancellationToken: ct, progressIntervalMs: 1000);
                                fineTunedModel.Save(fineTunedModelPath);
                                ModelSerializer.SaveMetadata(fineTunedModel, Path.ChangeExtension(fineTunedModelPath, ".json"));
                            }

                            TestAssertion.True(File.Exists(fineTunedModelPath), "Fine-tuned model file should be created.");
                            TestAssertion.True(File.Exists(Path.ChangeExtension(fineTunedModelPath, ".json")), "Fine-tuned metadata file should be created.");

                            DeviceManager.Reset();
                            return Task.CompletedTask;
                        })
                });
        }

        internal static ModelConfiguration CreateTinyConfiguration(string modelName)
        {
            return new ModelConfiguration
            {
                ModelName = modelName,
                EmbeddingDimension = 16,
                NumberOfHeads = 2,
                NumberOfLayers = 1,
                FeedForwardDimension = 32,
                ContextSize = 16,
                Epochs = 1,
                BatchSize = 4,
                LearningRate = 0.001f,
                DropoutRate = 0.0f,
                DevicePreference = DeviceManager.DevicePreference.Cpu
            };
        }
    }
}
