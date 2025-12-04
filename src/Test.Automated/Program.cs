namespace Test.Automated
{
    using System;
    using System.IO;
    using System.Linq;
    using Prima.Core;

    /// <summary>
    /// Automated test suite for Prima transformer models.
    /// </summary>
    public class Program
    {
    /// <summary>
    /// Entry point for the automated test suite.
    /// </summary>
    /// <param name="args">Command line arguments. Use --skip-cleanup to preserve test artifacts.</param>
    public static int Main(string[] args)
    {
        bool skipCleanup = args.Contains("--skip-cleanup", StringComparer.OrdinalIgnoreCase);

        // Determine the executable directory and set up paths relative to it
        string executableDirectory = AppContext.BaseDirectory;
        string testDirectory = Path.Combine(executableDirectory, "TestData");
        string trainingDataDirectory = Path.Combine(testDirectory, "training_data");
        string fineTuningDataDirectory = Path.Combine(testDirectory, "finetune_data");
        string modelsDirectory = Path.Combine(testDirectory, "models");
        string baseModelPath = Path.Combine(modelsDirectory, "base_model.bin");
        string fineTunedModelPath = Path.Combine(modelsDirectory, "finetuned_model.bin");

        Console.WriteLine("Prima Automated Test Suite");
        Console.WriteLine("==========================");
        Console.WriteLine();
        Console.WriteLine($"Test Directory: {testDirectory}");
        Console.WriteLine($"Skip Cleanup: {skipCleanup}");
        Console.WriteLine($"Started: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        Console.WriteLine();

        // Check if TestData directory exists and contains files
        if (Directory.Exists(testDirectory))
        {
            string[] existingFiles = Directory.GetFiles(testDirectory, "*", SearchOption.AllDirectories);

            if (existingFiles.Length > 0)
            {
                Console.WriteLine($"TestData directory exists and contains {existingFiles.Length} file(s).");
                Console.WriteLine("Do you want to delete the existing files and continue? (Y/N): ");

                ConsoleKeyInfo response = Console.ReadKey();
                Console.WriteLine();
                Console.WriteLine();

                if (response.Key != ConsoleKey.Y)
                {
                    Console.WriteLine("Exiting. TestData directory was not modified.");
                    return 1;
                }

                Console.WriteLine("Deleting existing TestData directory...");
                Directory.Delete(testDirectory, true);
                Console.WriteLine("Deleted.");
                Console.WriteLine();
            }
        }

        TestRunner runner = new TestRunner();

        // Create test directories
        runner.RunStep("Create test directories", () =>
        {
            Directory.CreateDirectory(testDirectory);
            Directory.CreateDirectory(trainingDataDirectory);
            Directory.CreateDirectory(fineTuningDataDirectory);
            Directory.CreateDirectory(modelsDirectory);

            Console.WriteLine($"  Created test directories");
        });

        // Generate training data
        long trainingCharacters = 0;
        runner.RunStep("Generate synthetic training data", () =>
        {
            trainingCharacters = SyntheticDataGenerator.GenerateTrainingData(
                trainingDataDirectory,
                numberOfFiles: 10,
                sentencesPerFile: 500);

            Console.WriteLine($"  Generated 10 files");
            Console.WriteLine($"  Total characters: {trainingCharacters:N0}");

            string[] files = Directory.GetFiles(trainingDataDirectory, "*.txt");
            Console.WriteLine($"  Files created: {files.Length}");

            if (files.Length != 10)
            {
                throw new Exception($"Expected 10 files, got {files.Length}");
            }
        });

        // Generate fine-tuning data
        long fineTuningCharacters = 0;
        runner.RunStep("Generate synthetic fine-tuning data", () =>
        {
            fineTuningCharacters = SyntheticDataGenerator.GenerateFineTuningData(
                fineTuningDataDirectory,
                numberOfFiles: 5,
                paragraphsPerFile: 50);

            Console.WriteLine($"  Generated 5 files");
            Console.WriteLine($"  Total characters: {fineTuningCharacters:N0}");

            string[] files = Directory.GetFiles(fineTuningDataDirectory, "*.txt");
            Console.WriteLine($"  Files created: {files.Length}");

            if (files.Length != 5)
            {
                throw new Exception($"Expected 5 files, got {files.Length}");
            }
        });

        // Train a new model
        LanguageModel? trainedModel = null;
        runner.RunStep("Train new transformer model", () =>
        {
            ModelConfiguration config = new ModelConfiguration
            {
                ModelName = "TestModel",
                EmbeddingDimension = 64,
                NumberOfHeads = 2,
                NumberOfLayers = 2,
                FeedForwardDimension = 128,
                ContextSize = 64,
                Epochs = 3,
                BatchSize = 16,
                LearningRate = 0.001f,
                DropoutRate = 0.1f
            };

            Console.WriteLine($"  Model: {config.ModelName}");
            Console.WriteLine($"  Layers: {config.NumberOfLayers}, Heads: {config.NumberOfHeads}");
            Console.WriteLine($"  Embedding: {config.EmbeddingDimension}, FF: {config.FeedForwardDimension}");
            Console.WriteLine($"  Context: {config.ContextSize}, Epochs: {config.Epochs}");
            Console.WriteLine();

            trainedModel = new LanguageModel(config);
            TextDataLoader dataLoader = new TextDataLoader(trainingDataDirectory);
            string text = dataLoader.LoadAllText();

            Console.WriteLine($"  Loaded {text.Length:N0} characters of training data");
            Console.WriteLine();

            trainedModel.Train(dataLoader, text, message =>
            {
                Console.WriteLine($"  {message}");
            });
        });

        // Save the trained model
        runner.RunStep("Save trained model", () =>
        {
            if (trainedModel == null)
            {
                throw new Exception("No trained model available");
            }

            trainedModel.Save(baseModelPath);
            ModelSerializer.SaveMetadata(trainedModel, Path.ChangeExtension(baseModelPath, ".json"));

            Console.WriteLine($"  Model saved to: {baseModelPath}");
            Console.WriteLine($"  Metadata saved to: {Path.ChangeExtension(baseModelPath, ".json")}");

            if (!File.Exists(baseModelPath))
            {
                throw new Exception("Model file was not created");
            }

            FileInfo modelFile = new FileInfo(baseModelPath);
            Console.WriteLine($"  Model file size: {modelFile.Length:N0} bytes");
        });

        // Run inference tests
        string[] testPrompts = SyntheticDataGenerator.GenerateTestPrompts();

        runner.RunStep("Run inference tests (10 prompts)", () =>
        {
            if (trainedModel == null)
            {
                throw new Exception("No trained model available");
            }

            Console.WriteLine();

            for (int i = 0; i < testPrompts.Length; i++)
            {
                string prompt = testPrompts[i];
                string output = trainedModel.Generate(prompt, maxLength: 30, temperature: 0.8f);

                Console.WriteLine($"  Prompt {i + 1}: \"{prompt}\"");
                Console.WriteLine($"  Output:   \"{TruncateString(output, 60)}\"");
                Console.WriteLine();

                if (string.IsNullOrEmpty(output))
                {
                    throw new Exception($"Empty output for prompt: {prompt}");
                }

                if (output.Length < prompt.Length)
                {
                    throw new Exception($"Output shorter than prompt for: {prompt}");
                }
            }

            Console.WriteLine($"  All {testPrompts.Length} inference tests completed");
        });

        // Test model loading
        runner.RunStep("Test model loading from disk", () =>
        {
            ModelMetadata metadata = ModelSerializer.LoadMetadata(
                Path.ChangeExtension(baseModelPath, ".json"));

            Console.WriteLine($"  Loaded metadata for: {metadata.Configuration.ModelName}");
            Console.WriteLine($"  Architecture: {metadata.Architecture}");

            using (LanguageModel loadedModel = ModelSerializer.CreateModelFromMetadata(metadata))
            {
                loadedModel.Load(baseModelPath);

                string testOutput = loadedModel.Generate("The cat ", maxLength: 20, temperature: 0.8f);
                Console.WriteLine($"  Test generation: \"{TruncateString(testOutput, 50)}\"");

                if (string.IsNullOrEmpty(testOutput))
                {
                    throw new Exception("Loaded model produced empty output");
                }
            }

            Console.WriteLine($"  Model loaded and verified successfully");
        });

        // Dispose the original trained model
        runner.RunStep("Dispose training model", () =>
        {
            if (trainedModel != null)
            {
                trainedModel.Dispose();
                trainedModel = null;
                Console.WriteLine($"  Model disposed");
            }
        });

        // Fine-tune the model
        runner.RunStep("Fine-tune model on new data", () =>
        {
            ModelMetadata metadata = ModelSerializer.LoadMetadata(
                Path.ChangeExtension(baseModelPath, ".json"));

            metadata.Configuration.Epochs = 2;
            metadata.Configuration.LearningRate = 0.0001f;
            metadata.Configuration.BatchSize = 8;

            Console.WriteLine($"  Fine-tuning epochs: {metadata.Configuration.Epochs}");
            Console.WriteLine($"  Learning rate: {metadata.Configuration.LearningRate}");
            Console.WriteLine();

            using (LanguageModel model = ModelSerializer.CreateModelFromMetadata(metadata))
            {
                model.Load(baseModelPath);
                Console.WriteLine($"  Loaded base model");

                TextDataLoader dataLoader = new TextDataLoader(fineTuningDataDirectory);
                string text = dataLoader.LoadAllText();
                Console.WriteLine($"  Loaded {text.Length:N0} characters of fine-tuning data");
                Console.WriteLine();

                model.Train(dataLoader, text, message =>
                {
                    Console.WriteLine($"  {message}");
                });

                model.Save(fineTunedModelPath);
                ModelSerializer.SaveMetadata(model, Path.ChangeExtension(fineTunedModelPath, ".json"));

                Console.WriteLine();
                Console.WriteLine($"  Fine-tuned model saved to: {fineTunedModelPath}");
            }

            if (!File.Exists(fineTunedModelPath))
            {
                throw new Exception("Fine-tuned model file was not created");
            }
        });

        // Test fine-tuned model inference
        runner.RunStep("Test fine-tuned model inference", () =>
        {
            ModelMetadata metadata = ModelSerializer.LoadMetadata(
                Path.ChangeExtension(fineTunedModelPath, ".json"));

            using (LanguageModel model = ModelSerializer.CreateModelFromMetadata(metadata))
            {
                model.Load(fineTunedModelPath);

                Console.WriteLine($"  Loaded fine-tuned model");
                Console.WriteLine();

                string[] storyPrompts = new string[]
                {
                    "Once upon a time ",
                    "Long ago ",
                    "There once was "
                };

                foreach (string prompt in storyPrompts)
                {
                    string output = model.Generate(prompt, maxLength: 40, temperature: 0.8f);
                    Console.WriteLine($"  Prompt: \"{prompt}\"");
                    Console.WriteLine($"  Output: \"{TruncateString(output, 70)}\"");
                    Console.WriteLine();

                    if (string.IsNullOrEmpty(output))
                    {
                        throw new Exception($"Empty output for prompt: {prompt}");
                    }
                }

                Console.WriteLine($"  Fine-tuned model inference verified");
            }
        });

        // Compare model file sizes
        runner.RunStep("Compare model artifacts", () =>
        {
            FileInfo baseModel = new FileInfo(baseModelPath);
            FileInfo fineTunedModel = new FileInfo(fineTunedModelPath);

            Console.WriteLine($"  Base model size:       {baseModel.Length:N0} bytes");
            Console.WriteLine($"  Fine-tuned model size: {fineTunedModel.Length:N0} bytes");

            string[] baseFiles = Directory.GetFiles(modelsDirectory, "base_model.*");
            string[] fineTunedFiles = Directory.GetFiles(modelsDirectory, "finetuned_model.*");

            Console.WriteLine($"  Base model files:      {baseFiles.Length}");
            Console.WriteLine($"  Fine-tuned files:      {fineTunedFiles.Length}");

            if (baseFiles.Length < 2)
            {
                throw new Exception("Missing base model files (expected .bin and .json)");
            }

            if (fineTunedFiles.Length < 2)
            {
                throw new Exception("Missing fine-tuned model files (expected .bin and .json)");
            }
        });

        // Clean up test artifacts (skip if --skip-cleanup flag is set)
        if (skipCleanup)
        {
            Console.WriteLine();
            Console.WriteLine("[SKIP] Clean up test artifacts (--skip-cleanup flag set)");
            Console.WriteLine($"       Artifacts preserved at: {testDirectory}");
            Console.WriteLine();
            Console.WriteLine("       Models:");
            Console.WriteLine($"         Base model:       {baseModelPath}");
            Console.WriteLine($"         Fine-tuned model: {fineTunedModelPath}");
        }
        else
        {
            runner.RunStep("Clean up test artifacts", () =>
            {
                if (Directory.Exists(testDirectory))
                {
                    Directory.Delete(testDirectory, true);
                    Console.WriteLine($"  Deleted test directory: {testDirectory}");
                }
            });
        }

        // Print summary
        runner.PrintSummary();

        Console.WriteLine();
        Console.WriteLine($"Completed: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");

        return runner.FailedCount == 0 ? 0 : 1;
    }

    private static string TruncateString(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        value = value.Replace("\n", " ").Replace("\r", "");

        if (value.Length <= maxLength)
        {
            return value;
        }

        return value.Substring(0, maxLength - 3) + "...";
        }
    }
}
