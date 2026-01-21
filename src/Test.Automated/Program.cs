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
        string jsonlDataDirectory = Path.Combine(testDirectory, "jsonl_data");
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

        // Display initial hardware configuration
        DeviceManager.Initialize(DeviceManager.DevicePreference.Auto);
        Console.WriteLine("Hardware Configuration:");
        Console.WriteLine($"  Device: {DeviceManager.DeviceDescription}");
        Console.WriteLine($"  CUDA Available: {DeviceManager.IsCudaAvailable}");
        if (DeviceManager.IsCudaAvailable)
        {
            Console.WriteLine($"  CUDA Devices: {TorchSharp.torch.cuda.device_count()}");
        }
        Console.WriteLine();
        DeviceManager.Reset();  // Reset for subsequent tests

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

        // Test DeviceManager
        runner.RunStep("Test DeviceManager initialization (Auto)", () =>
        {
            DeviceManager.Reset();
            DeviceManager.Initialize(DeviceManager.DevicePreference.Auto);

            Console.WriteLine($"  CUDA Available: {DeviceManager.IsCudaAvailable}");
            Console.WriteLine($"  Current Device: {DeviceManager.DeviceDescription}");
            Console.WriteLine($"  Operating System: {DeviceManager.OperatingSystem}");

            if (DeviceManager.CurrentDevice == null)
            {
                throw new Exception("CurrentDevice should not be null");
            }

            Console.WriteLine($"  DeviceManager.Initialize(Auto) passed");
        });

        runner.RunStep("Test DeviceManager CPU mode", () =>
        {
            DeviceManager.Reset();
            DeviceManager.Initialize(DeviceManager.DevicePreference.Cpu);

            if (DeviceManager.CurrentDevice.type != TorchSharp.DeviceType.CPU)
            {
                throw new Exception("Device should be CPU when CPU preference is set");
            }

            Console.WriteLine($"  Device: {DeviceManager.DeviceDescription}");
            Console.WriteLine($"  DeviceManager.Initialize(Cpu) passed");
        });

        runner.RunStep("Test DeviceManager ToDevice", () =>
        {
            DeviceManager.Reset();
            DeviceManager.Initialize(DeviceManager.DevicePreference.Auto);

            using var tensor = TorchSharp.torch.zeros(10);
            using var movedTensor = DeviceManager.ToDevice(tensor);

            if (movedTensor.device.type != DeviceManager.CurrentDevice.type)
            {
                throw new Exception($"Tensor device ({movedTensor.device.type}) doesn't match CurrentDevice ({DeviceManager.CurrentDevice.type})");
            }

            Console.WriteLine($"  Tensor moved to: {movedTensor.device}");
            Console.WriteLine($"  DeviceManager.ToDevice passed");
        });

        runner.RunStep("Test DeviceManager CreateTensor", () =>
        {
            DeviceManager.Reset();
            DeviceManager.Initialize(DeviceManager.DevicePreference.Auto);

            long[] data = new long[] { 1, 2, 3, 4, 5 };
            using var tensor = DeviceManager.CreateTensor(data);

            if (tensor.device.type != DeviceManager.CurrentDevice.type)
            {
                throw new Exception($"Created tensor device ({tensor.device.type}) doesn't match CurrentDevice ({DeviceManager.CurrentDevice.type})");
            }

            Console.WriteLine($"  Tensor created on: {tensor.device}");
            Console.WriteLine($"  DeviceManager.CreateTensor passed");
        });

        // Run GPU Safety tests
        GpuSafetyTests.RunAll(runner);

        // Reset to auto for remaining tests
        DeviceManager.Reset();
        DeviceManager.Initialize(DeviceManager.DevicePreference.Auto);
        Console.WriteLine();
        Console.WriteLine($"Using device for model tests: {DeviceManager.DeviceDescription}");
        Console.WriteLine();

        // Create test directories
        Directory.CreateDirectory(testDirectory);
        Directory.CreateDirectory(trainingDataDirectory);
        Directory.CreateDirectory(fineTuningDataDirectory);
        Directory.CreateDirectory(jsonlDataDirectory);
        Directory.CreateDirectory(modelsDirectory);

        // Generate training data
        long trainingCharacters = 0;
        runner.RunStep("Generate synthetic training data", () =>
        {
            trainingCharacters = SyntheticDataGenerator.GenerateTrainingData(
                trainingDataDirectory,
                numberOfFiles: 3,
                sentencesPerFile: 500);

            Console.WriteLine($"  Generated 3 files");
            Console.WriteLine($"  Total characters: {trainingCharacters:N0}");

            string[] files = Directory.GetFiles(trainingDataDirectory, "*.txt");
            Console.WriteLine($"  Files created: {files.Length}");

            if (files.Length != 3)
            {
                throw new Exception($"Expected 3 files, got {files.Length}");
            }
        });

        // Generate fine-tuning data
        long fineTuningCharacters = 0;
        runner.RunStep("Generate synthetic fine-tuning data", () =>
        {
            fineTuningCharacters = SyntheticDataGenerator.GenerateFineTuningData(
                fineTuningDataDirectory,
                numberOfFiles: 2,
                paragraphsPerFile: 50);

            Console.WriteLine($"  Generated 2 files");
            Console.WriteLine($"  Total characters: {fineTuningCharacters:N0}");

            string[] files = Directory.GetFiles(fineTuningDataDirectory, "*.txt");
            Console.WriteLine($"  Files created: {files.Length}");

            if (files.Length != 2)
            {
                throw new Exception($"Expected 2 files, got {files.Length}");
            }
        });

        runner.RunStep("Generate JSONL training data", () =>
        {
            string jsonlPath = Path.Combine(jsonlDataDirectory, "sample.jsonl");
            string[] lines = new[]
            {
                "{\"id\":\"jsonl-001\",\"source\":\"synthetic\",\"split\":\"train\",\"text\":\"The river was quiet at dusk.\",\"metadata\":{\"author\":\"Mark Twain\"},\"features\":{\"language\":\"en\"}}",
                "{\"id\":\"jsonl-002\",\"source\":\"synthetic\",\"split\":\"train\",\"text\":\"A lantern swayed in the wind.\",\"metadata\":{\"author\":\"Mark Twain\"},\"features\":{\"language\":\"en\"},\"annotations\":{\"instruction\":\"Rewrite as a single sentence.\"}}",
                "{\"id\":\"jsonl-003\",\"source\":\"synthetic\",\"split\":\"val\",\"text\":\"The raft drifted downstream.\",\"metadata\":{\"author\":\"Mark Twain\"},\"features\":{\"language\":\"en\"}}"
            };

            File.WriteAllLines(jsonlPath, lines);

            if (!File.Exists(jsonlPath))
            {
                throw new Exception("JSONL file was not created");
            }

            Console.WriteLine($"  JSONL file created: {jsonlPath}");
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
                Epochs = 1,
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

            trainedModel.Train(dataLoader, message =>
            {
                Console.WriteLine($"  {message}");
            });
        });

        runner.RunStep("Train model from JSONL data", () =>
        {
            ModelConfiguration config = new ModelConfiguration
            {
                ModelName = "JsonlTestModel",
                EmbeddingDimension = 32,
                NumberOfHeads = 2,
                NumberOfLayers = 1,
                FeedForwardDimension = 64,
                ContextSize = 32,
                Epochs = 1,
                BatchSize = 4,
                LearningRate = 0.001f,
                DropoutRate = 0.1f
            };

            StructuredTrainingOptions options = new StructuredTrainingOptions
            {
                Split = "train",
                IncludeMetadata = true,
                IncludeFeatures = true,
                IncludeAnnotations = true
            };

            using (LanguageModel jsonlModel = new LanguageModel(config))
            {
                StructuredDataLoader jsonlLoader = new StructuredDataLoader(jsonlDataDirectory);
                jsonlModel.Train(jsonlLoader, options, message => Console.WriteLine($"  {message}"));
            }

            Console.WriteLine("  JSONL training test passed");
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

            metadata.Configuration.Epochs = 1;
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

                model.Train(dataLoader, message =>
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

        // Test tokenizers
        runner.RunStep("Test ByteTokenizer", () =>
        {
            ITokenizer tokenizer = new ByteTokenizer();
            TestTokenizer(tokenizer, "Hello, World!");
            Console.WriteLine($"  Vocabulary size: {tokenizer.VocabularySize}");
            Console.WriteLine($"  ByteTokenizer tests passed");
        });

        runner.RunStep("Test CharacterTokenizer", () =>
        {
            var tokenizer = CharacterTokenizer.CreateAscii();
            TestTokenizer(tokenizer, "Hello, World!");
            Console.WriteLine($"  Vocabulary size: {tokenizer.VocabularySize}");
            Console.WriteLine($"  CharacterTokenizer tests passed");
        });

        runner.RunStep("Test CharacterTokenizer from text", () =>
        {
            string corpus = "The quick brown fox jumps over the lazy dog.";
            var tokenizer = CharacterTokenizer.FromText(corpus);
            TestTokenizer(tokenizer, corpus);
            Console.WriteLine($"  Vocabulary size: {tokenizer.VocabularySize}");
            Console.WriteLine($"  CharacterTokenizer.FromText tests passed");
        });

        runner.RunStep("Test WordTokenizer", () =>
        {
            string corpus = "The cat sat on the mat. The dog ran in the park.";
            var tokenizer = WordTokenizer.FromText(corpus, maxVocabularySize: 100, minFrequency: 1);
            TestTokenizer(tokenizer, "The cat sat");
            Console.WriteLine($"  Vocabulary size: {tokenizer.VocabularySize}");
            Console.WriteLine($"  WordTokenizer tests passed");
        });

        runner.RunStep("Test BpeTokenizer training", () =>
        {
            string corpus = "hello world hello earth hello moon";
            var tokenizer = BpeTokenizer.Train(corpus, vocabSize: 50);
            TestTokenizer(tokenizer, "hello world");
            Console.WriteLine($"  Vocabulary size: {tokenizer.VocabularySize}");
            Console.WriteLine($"  BpeTokenizer training tests passed");
        });

        runner.RunStep("Test TokenizerFactory", () =>
        {
            // Test byte tokenizer creation
            var byteConfig = new ModelConfiguration { TokenizerType = TokenizerType.Byte };
            var byteTok = TokenizerFactory.Create(byteConfig);
            if (byteTok is not ByteTokenizer)
            {
                throw new Exception("Expected ByteTokenizer");
            }
            Console.WriteLine($"  TokenizerFactory.Create(Byte) passed");

            // Test character tokenizer creation
            var charConfig = new ModelConfiguration
            {
                TokenizerType = TokenizerType.Character,
                CharacterSet = "ascii"
            };
            var charTok = TokenizerFactory.Create(charConfig);
            if (charTok is not CharacterTokenizer)
            {
                throw new Exception("Expected CharacterTokenizer");
            }
            Console.WriteLine($"  TokenizerFactory.Create(Character) passed");

            Console.WriteLine($"  TokenizerFactory tests passed");
        });

        runner.RunStep("Test training batches include BOS/EOS", () =>
        {
            ITokenizer tokenizer = new ByteTokenizer();
            string text = "a";

            TextDataLoader loader = new TextDataLoader(trainingDataDirectory);
            var batch = loader.CreateTrainingBatches(text, tokenizer, contextSize: 2, batchSize: 1).First();

            long bos = tokenizer.BosToken;
            long eos = tokenizer.EosToken;
            long aToken = tokenizer.Encode("a")[0];

            if (batch.Inputs[0, 0] != bos)
            {
                throw new Exception("Expected BOS at the start of the first input sequence");
            }

            if (batch.Inputs[0, 1] != aToken)
            {
                throw new Exception("Expected tokenized 'a' after BOS in the input sequence");
            }

            if (batch.Targets[0, 0] != aToken)
            {
                throw new Exception("Expected tokenized 'a' at the start of the target sequence");
            }

            if (batch.Targets[0, 1] != eos)
            {
                throw new Exception("Expected EOS at the end of the target sequence");
            }

            Console.WriteLine("  BOS/EOS training batch coverage passed");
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

    private static void TestTokenizer(ITokenizer tokenizer, string text)
    {
        // Test encode/decode roundtrip
        long[] tokens = tokenizer.Encode(text);
        if (tokens.Length == 0)
        {
            throw new Exception("Encode returned empty tokens");
        }

        string decoded = tokenizer.Decode(tokens);
        Console.WriteLine($"  Input:    \"{text}\"");
        Console.WriteLine($"  Tokens:   {tokens.Length}");
        Console.WriteLine($"  Decoded:  \"{decoded}\"");

        // Test special tokens
        long[] withSpecial = tokenizer.EncodeWithSpecialTokens(text);
        if (withSpecial.Length != tokens.Length + 2)
        {
            throw new Exception("EncodeWithSpecialTokens should add 2 tokens");
        }

        if (withSpecial[0] != tokenizer.BosToken)
        {
            throw new Exception("First token should be BOS");
        }

        if (withSpecial[withSpecial.Length - 1] != tokenizer.EosToken)
        {
            throw new Exception("Last token should be EOS");
        }

        // Test DecodeToken for special tokens
        string padStr = tokenizer.DecodeToken(tokenizer.PadToken);
        string bosStr = tokenizer.DecodeToken(tokenizer.BosToken);
        string eosStr = tokenizer.DecodeToken(tokenizer.EosToken);

        if (!padStr.Contains("PAD"))
        {
            throw new Exception("PadToken should decode to <PAD>");
        }

        if (!bosStr.Contains("BOS"))
        {
            throw new Exception("BosToken should decode to <BOS>");
        }

        if (!eosStr.Contains("EOS"))
        {
            throw new Exception("EosToken should decode to <EOS>");
        }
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
