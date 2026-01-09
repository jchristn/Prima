namespace Prima.Training
{
    using System;
    using System.IO;
    using System.Linq;
    using Prima.Core;

    /// <summary>
    /// Console application for training transformer language models.
    /// </summary>
    public class Program
    {
        /// <summary>
        /// Entry point for the training application.
        /// </summary>
        /// <param name="args">Command line arguments.</param>
        public static int Main(string[] args)
        {
            Console.WriteLine("Prima Transformer Training");
            Console.WriteLine("==========================");
            Console.WriteLine();

            // Check for --device-info flag first
            if (args.Contains("--device-info", StringComparer.OrdinalIgnoreCase))
            {
                return ShowDeviceInfo(args);
            }

            if (args.Length < 3)
            {
                PrintUsage();
                return 1;
            }

            string modelName = args[0];
            string inputDirectory = args[1];
            string outputPath = args[2];

            ModelConfiguration configuration = new ModelConfiguration
            {
                ModelName = modelName
            };

            bool useJsonl = false;
            string? jsonlSplit = "train";
            bool includeMetadata = true;
            bool includeFeatures = false;
            bool includeAnnotations = false;
            int progressIntervalMs = 1000;

            // Parse optional parameters
            for (int i = 3; i < args.Length; i++)
            {
                string arg = args[i];

                if (arg.StartsWith("--epochs="))
                {
                    string value = arg.Substring("--epochs=".Length);
                    if (int.TryParse(value, out int epochs))
                    {
                        configuration.Epochs = epochs;
                    }
                }
                else if (arg.StartsWith("--context="))
                {
                    string value = arg.Substring("--context=".Length);
                    if (int.TryParse(value, out int contextSize))
                    {
                        configuration.ContextSize = contextSize;
                    }
                }
                else if (arg.StartsWith("--embedding="))
                {
                    string value = arg.Substring("--embedding=".Length);
                    if (int.TryParse(value, out int embeddingDim))
                    {
                        configuration.EmbeddingDimension = embeddingDim;
                    }
                }
                else if (arg.StartsWith("--heads="))
                {
                    string value = arg.Substring("--heads=".Length);
                    if (int.TryParse(value, out int heads))
                    {
                        configuration.NumberOfHeads = heads;
                    }
                }
                else if (arg.StartsWith("--layers="))
                {
                    string value = arg.Substring("--layers=".Length);
                    if (int.TryParse(value, out int layers))
                    {
                        configuration.NumberOfLayers = layers;
                    }
                }
                else if (arg.StartsWith("--ff-dim="))
                {
                    string value = arg.Substring("--ff-dim=".Length);
                    if (int.TryParse(value, out int ffDim))
                    {
                        configuration.FeedForwardDimension = ffDim;
                    }
                }
                else if (arg.StartsWith("--batch="))
                {
                    string value = arg.Substring("--batch=".Length);
                    if (int.TryParse(value, out int batchSize))
                    {
                        configuration.BatchSize = batchSize;
                    }
                }
                else if (arg.StartsWith("--learning-rate="))
                {
                    string value = arg.Substring("--learning-rate=".Length);
                    if (float.TryParse(value, out float learningRate))
                    {
                        configuration.LearningRate = learningRate;
                    }
                }
                else if (arg.StartsWith("--dropout="))
                {
                    string value = arg.Substring("--dropout=".Length);
                    if (float.TryParse(value, out float dropout))
                    {
                        configuration.DropoutRate = dropout;
                    }
                }
                else if (arg.StartsWith("--tokenizer="))
                {
                    string value = arg.Substring("--tokenizer=".Length).ToLower();
                    configuration.TokenizerType = value switch
                    {
                        "byte" => TokenizerType.Byte,
                        "character" or "char" => TokenizerType.Character,
                        "word" => TokenizerType.Word,
                        "bpe" => TokenizerType.Bpe,
                        _ => throw new ArgumentException($"Unknown tokenizer: {value}")
                    };
                }
                else if (arg.StartsWith("--vocab="))
                {
                    configuration.TokenizerVocabularyPath = arg.Substring("--vocab=".Length);
                }
                else if (arg.StartsWith("--merges="))
                {
                    configuration.TokenizerMergesPath = arg.Substring("--merges=".Length);
                }
                else if (arg.StartsWith("--charset="))
                {
                    configuration.CharacterSet = arg.Substring("--charset=".Length);
                }
                else if (arg.StartsWith("--device="))
                {
                    string value = arg.Substring("--device=".Length).ToLower();
                    configuration.DevicePreference = value switch
                    {
                        "cuda" or "gpu" => DeviceManager.DevicePreference.Cuda,
                        "cpu" => DeviceManager.DevicePreference.Cpu,
                        "auto" => DeviceManager.DevicePreference.Auto,
                        _ => throw new ArgumentException($"Unknown device: {value}. Use auto, cuda, or cpu.")
                    };
                }
                else if (arg.Equals("--streaming", StringComparison.OrdinalIgnoreCase))
                {
                    configuration.UseStreamingBatches = true;
                }
                else if (arg.StartsWith("--overlap="))
                {
                    string value = arg.Substring("--overlap=".Length);
                    if (int.TryParse(value, out int overlap))
                    {
                        configuration.SlidingWindowOverlap = overlap;
                    }
                }
                else if (arg.Equals("--jsonl", StringComparison.OrdinalIgnoreCase))
                {
                    useJsonl = true;
                }
                else if (arg.StartsWith("--jsonl-split="))
                {
                    jsonlSplit = arg.Substring("--jsonl-split=".Length);
                }
                else if (arg.Equals("--jsonl-no-metadata", StringComparison.OrdinalIgnoreCase))
                {
                    includeMetadata = false;
                }
                else if (arg.Equals("--jsonl-features", StringComparison.OrdinalIgnoreCase))
                {
                    includeFeatures = true;
                }
                else if (arg.Equals("--jsonl-annotations", StringComparison.OrdinalIgnoreCase))
                {
                    includeAnnotations = true;
                }
                else if (arg.StartsWith("--progress-interval-ms="))
                {
                    string value = arg.Substring("--progress-interval-ms=".Length);
                    if (int.TryParse(value, out int parsedInterval))
                    {
                        progressIntervalMs = parsedInterval;
                    }
                }
                else if (arg.StartsWith("--progress-ms="))
                {
                    string value = arg.Substring("--progress-ms=".Length);
                    if (int.TryParse(value, out int parsedInterval))
                    {
                        progressIntervalMs = parsedInterval;
                    }
                }
            }

            Console.WriteLine($"Model Name: {configuration.ModelName}");
            Console.WriteLine($"Input Directory: {inputDirectory}");
            Console.WriteLine($"Output Path: {outputPath}");
            Console.WriteLine();

            // Initialize and display device information
            DeviceManager.Initialize(configuration.DevicePreference);
            Console.WriteLine("Hardware:");
            Console.WriteLine($"  Device: {DeviceManager.DeviceDescription}");
            Console.WriteLine($"  CUDA Available: {DeviceManager.IsCudaAvailable}");
            Console.WriteLine();

            ProgressWriter progressWriter = new ProgressWriter();
            System.Threading.CancellationTokenSource cancelSource = new System.Threading.CancellationTokenSource();
            Console.CancelKeyPress += (_, e) =>
            {
                if (cancelSource.IsCancellationRequested)
                {
                    progressWriter.Write("Second Ctrl-C received. Exiting immediately.");
                    Environment.Exit(1);
                }

                e.Cancel = true;
                progressWriter.Write("Cancellation requested. Stopping after the current batch...");
                cancelSource.Cancel();
            };

            try
            {
                using (LanguageModel model = new LanguageModel(configuration))
                {
                    if (useJsonl)
                    {
                        StructuredDataLoader dataLoader = new StructuredDataLoader(inputDirectory);
                        StructuredTrainingOptions options = new StructuredTrainingOptions
                        {
                            Split = jsonlSplit,
                            IncludeMetadata = includeMetadata,
                            IncludeFeatures = includeFeatures,
                            IncludeAnnotations = includeAnnotations
                        };

                        model.Train(
                            dataLoader,
                            options,
                            progressWriter.Write,
                            cancelSource.Token,
                            progressIntervalMs: progressIntervalMs);
                    }
                    else
                    {
                        TextDataLoader dataLoader = new TextDataLoader(inputDirectory);
                        model.Train(
                            dataLoader,
                            progressWriter.Write,
                            cancelSource.Token,
                            progressIntervalMs: progressIntervalMs);
                    }

                    Console.WriteLine();
                    Console.WriteLine("Saving model...");

                    string modelPath = outputPath;
                    string metadataPath = Path.ChangeExtension(outputPath, ".json");

                    model.Save(modelPath);
                    Console.WriteLine($"Model saved to: {modelPath}");

                    ModelSerializer.SaveMetadata(model, metadataPath);
                    Console.WriteLine($"Metadata saved to: {metadataPath}");

                    Console.WriteLine();
                    Console.WriteLine("Training complete!");

                    // Generate a sample
                    Console.WriteLine();
                    Console.WriteLine("Sample generation:");
                    string sample = model.Generate("The ", maxLength: 50, temperature: 0.8f);
                    Console.WriteLine(sample);
                }

                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine();
                Console.WriteLine($"Error: {ex.Message}");
                return 1;
            }
        }

        private sealed class ProgressWriter
        {
            private int _lastInlineLength;

            public void Write(string message)
            {
                if (message == null)
                {
                    return;
                }

                if (message.StartsWith("\r", StringComparison.Ordinal))
                {
                    WriteInline(message.Substring(1));
                    return;
                }

                if (_lastInlineLength > 0)
                {
                    Console.WriteLine();
                    _lastInlineLength = 0;
                }

                Console.WriteLine(message);
            }

            private void WriteInline(string content)
            {
                bool endsWithNewline = content.EndsWith("\n", StringComparison.Ordinal);
                if (endsWithNewline)
                {
                    content = content.Substring(0, content.Length - 1);
                }

                if (content.Length < _lastInlineLength)
                {
                    content = content.PadRight(_lastInlineLength);
                }

                Console.Write("\r");
                Console.Write(content);
                _lastInlineLength = content.Length;

                if (endsWithNewline)
                {
                    Console.WriteLine();
                    _lastInlineLength = 0;
                }
            }
        }

        private static void PrintUsage()
        {
            Console.WriteLine("Usage: Prima.Training <model-name> <input-directory> <output-path> [options]");
            Console.WriteLine();
            Console.WriteLine("Arguments:");
            Console.WriteLine("  model-name       Name for the trained model");
            Console.WriteLine("  input-directory  Directory containing text files for training");
            Console.WriteLine("  output-path      Path for the output model file (.bin)");
            Console.WriteLine();
            Console.WriteLine("Options:");
            Console.WriteLine("  --epochs=N         Number of training epochs (default: 10)");
            Console.WriteLine("  --context=N        Context window size (default: 128)");
            Console.WriteLine("  --embedding=N      Embedding dimension (default: 128)");
            Console.WriteLine("  --heads=N          Number of attention heads (default: 4)");
            Console.WriteLine("  --layers=N         Number of transformer layers (default: 4)");
            Console.WriteLine("  --ff-dim=N         Feed-forward dimension (default: 512)");
            Console.WriteLine("  --batch=N          Batch size (default: 32)");
            Console.WriteLine("  --learning-rate=F  Learning rate (default: 0.001)");
            Console.WriteLine("  --dropout=F        Dropout rate (default: 0.1)");
            Console.WriteLine();
            Console.WriteLine("Tokenization:");
            Console.WriteLine("  --tokenizer=TYPE   Tokenizer type: byte, character, word, bpe (default: byte)");
            Console.WriteLine("  --vocab=PATH       Vocabulary file path (for word/bpe tokenizers)");
            Console.WriteLine("  --merges=PATH      Merges file path (for bpe tokenizer)");
            Console.WriteLine("  --charset=SET      Character set: ascii, extended, or characters (for character tokenizer)");
            Console.WriteLine();
            Console.WriteLine("Batching:");
            Console.WriteLine("  --streaming        Use streaming batches with a sliding window");
            Console.WriteLine("  --overlap=N        Sliding window overlap (default: 0)");
            Console.WriteLine();
            Console.WriteLine("JSONL:");
            Console.WriteLine("  --jsonl            Treat input-directory as JSONL files");
            Console.WriteLine("  --jsonl-split=S    Split filter (default: train, use empty for all)");
            Console.WriteLine("  --jsonl-no-metadata  Do not inject metadata lines");
            Console.WriteLine("  --jsonl-features     Inject feature lines");
            Console.WriteLine("  --jsonl-annotations  Inject annotation lines");
            Console.WriteLine();
            Console.WriteLine("Progress:");
            Console.WriteLine("  --progress-interval-ms=N  Progress update interval in milliseconds (default: 1000)");
            Console.WriteLine("  --progress-ms=N           Alias for --progress-interval-ms");
            Console.WriteLine();
            Console.WriteLine("Device Selection:");
            Console.WriteLine("  --device=TYPE      Device type: auto, cuda, cpu (default: auto)");
            Console.WriteLine("                     auto = Use GPU if available, fallback to CPU");
            Console.WriteLine("                     cuda = Force GPU (fails if unavailable)");
            Console.WriteLine("                     cpu  = Force CPU only");
            Console.WriteLine("  --device-info      Display hardware/device information and exit");
            Console.WriteLine();
            Console.WriteLine("Example:");
            Console.WriteLine("  Prima.Training MyGPT ./data ./models/mygpt.bin --epochs=20 --layers=6");
            Console.WriteLine("  Prima.Training MyGPT ./data ./models/mygpt.bin --tokenizer=character --charset=ascii");
            Console.WriteLine("  Prima.Training --device-info");
        }

        private static int ShowDeviceInfo(string[] args)
        {
            // Parse device preference if provided
            var devicePreference = DeviceManager.DevicePreference.Auto;
            foreach (string arg in args)
            {
                if (arg.StartsWith("--device=", StringComparison.OrdinalIgnoreCase))
                {
                    string value = arg.Substring("--device=".Length).ToLower();
                    devicePreference = value switch
                    {
                        "cuda" or "gpu" => DeviceManager.DevicePreference.Cuda,
                        "cpu" => DeviceManager.DevicePreference.Cpu,
                        _ => DeviceManager.DevicePreference.Auto
                    };
                }
            }

            try
            {
                DeviceManager.Initialize(devicePreference);

                Console.WriteLine("Hardware Configuration:");
                Console.WriteLine("=======================");
                DeviceManager.PrintDeviceInfo();
                Console.WriteLine();
                Console.WriteLine($"Training will use: {DeviceManager.DeviceDescription}");

                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error initializing device: {ex.Message}");
                return 1;
            }
        }
    }
}
