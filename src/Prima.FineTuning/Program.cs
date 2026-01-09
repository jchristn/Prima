namespace Prima.FineTuning
{
    using System;
    using System.IO;
    using System.Linq;
    using Prima.Core;

    /// <summary>
    /// Console application for fine-tuning existing transformer language models.
    /// </summary>
    public class Program
    {
        /// <summary>
        /// Entry point for the fine-tuning application.
        /// </summary>
        /// <param name="args">Command line arguments.</param>
        public static int Main(string[] args)
        {
            Console.WriteLine("Prima Transformer Fine-Tuning");
            Console.WriteLine("=============================");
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

            string modelPath = args[0];
            string inputDirectory = args[1];
            string outputPath = args[2];

            int epochs = 5;
            float learningRate = 0.0001f;
            int batchSize = 16;
            DeviceManager.DevicePreference devicePreference = DeviceManager.DevicePreference.Auto;
            bool useStreamingBatches = false;
            int slidingWindowOverlap = 0;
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
                    if (int.TryParse(value, out int parsedEpochs))
                    {
                        epochs = parsedEpochs;
                    }
                }
                else if (arg.StartsWith("--learning-rate="))
                {
                    string value = arg.Substring("--learning-rate=".Length);
                    if (float.TryParse(value, out float parsedRate))
                    {
                        learningRate = parsedRate;
                    }
                }
                else if (arg.StartsWith("--batch="))
                {
                    string value = arg.Substring("--batch=".Length);
                    if (int.TryParse(value, out int parsedBatch))
                    {
                        batchSize = parsedBatch;
                    }
                }
                else if (arg.StartsWith("--device="))
                {
                    string value = arg.Substring("--device=".Length).ToLower();
                    devicePreference = value switch
                    {
                        "cuda" or "gpu" => DeviceManager.DevicePreference.Cuda,
                        "cpu" => DeviceManager.DevicePreference.Cpu,
                        "auto" => DeviceManager.DevicePreference.Auto,
                        _ => throw new ArgumentException($"Unknown device: {value}. Use auto, cuda, or cpu.")
                    };
                }
                else if (arg.Equals("--streaming", StringComparison.OrdinalIgnoreCase))
                {
                    useStreamingBatches = true;
                }
                else if (arg.StartsWith("--overlap="))
                {
                    string value = arg.Substring("--overlap=".Length);
                    if (int.TryParse(value, out int overlap))
                    {
                        slidingWindowOverlap = overlap;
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

            Console.WriteLine($"Base Model: {modelPath}");
            Console.WriteLine($"Fine-Tuning Data: {inputDirectory}");
            Console.WriteLine($"Output Path: {outputPath}");
            Console.WriteLine($"Epochs: {epochs}");
            Console.WriteLine($"Learning Rate: {learningRate}");
            Console.WriteLine($"Batch Size: {batchSize}");
            Console.WriteLine();

            // Initialize and display device information
            DeviceManager.Initialize(devicePreference);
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
                string metadataPath = Path.ChangeExtension(modelPath, ".json");

                if (!File.Exists(modelPath))
                {
                    Console.WriteLine($"Error: Model file not found: {modelPath}");
                    return 1;
                }

                if (!File.Exists(metadataPath))
                {
                    Console.WriteLine($"Error: Metadata file not found: {metadataPath}");
                    return 1;
                }

                Console.WriteLine("Loading model metadata...");
                ModelMetadata metadata = ModelSerializer.LoadMetadata(metadataPath);

                // Override training parameters for fine-tuning
            metadata.Configuration.Epochs = epochs;
            metadata.Configuration.LearningRate = learningRate;
            metadata.Configuration.BatchSize = batchSize;
            metadata.Configuration.DevicePreference = devicePreference;
            metadata.Configuration.UseStreamingBatches = useStreamingBatches;
            metadata.Configuration.SlidingWindowOverlap = slidingWindowOverlap;

                Console.WriteLine($"Model: {metadata.Configuration.ModelName}");
                Console.WriteLine($"Architecture: {metadata.Architecture}");
                Console.WriteLine($"Context Size: {metadata.Configuration.ContextSize}");
                Console.WriteLine($"Layers: {metadata.Configuration.NumberOfLayers}");
                Console.WriteLine($"Heads: {metadata.Configuration.NumberOfHeads}");

                using (LanguageModel model = ModelSerializer.CreateModelFromMetadata(metadata))
                {
                    Console.WriteLine("Loading pre-trained weights...");
                    model.Load(modelPath);

                    Console.WriteLine();
                    Console.WriteLine("Fine-tuning model...");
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
                    Console.WriteLine("Saving fine-tuned model...");

                    string outputModelPath = outputPath;
                    string outputMetadataPath = Path.ChangeExtension(outputPath, ".json");

                    model.Save(outputModelPath);
                    Console.WriteLine($"Model saved to: {outputModelPath}");

                    ModelSerializer.SaveMetadata(model, outputMetadataPath);
                    Console.WriteLine($"Metadata saved to: {outputMetadataPath}");

                    Console.WriteLine();
                    Console.WriteLine("Fine-tuning complete!");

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
            Console.WriteLine("Usage: Prima.FineTuning <model-path> <input-directory> <output-path> [options]");
            Console.WriteLine();
            Console.WriteLine("Arguments:");
            Console.WriteLine("  model-path       Path to the base model file (.bin)");
            Console.WriteLine("  input-directory  Directory containing text files for fine-tuning");
            Console.WriteLine("  output-path      Path for the fine-tuned model file (.bin)");
            Console.WriteLine();
            Console.WriteLine("Options:");
            Console.WriteLine("  --epochs=N         Number of fine-tuning epochs (default: 5)");
            Console.WriteLine("  --learning-rate=F  Learning rate (default: 0.0001)");
            Console.WriteLine("  --batch=N          Batch size (default: 16)");
            Console.WriteLine("  --device=TYPE      Device type: auto, cuda, cpu (default: auto)");
            Console.WriteLine("  --streaming        Use streaming batches with a sliding window");
            Console.WriteLine("  --overlap=N        Sliding window overlap (default: 0)");
            Console.WriteLine("  --jsonl            Treat input-directory as JSONL files");
            Console.WriteLine("  --jsonl-split=S    Split filter (default: train, use empty for all)");
            Console.WriteLine("  --jsonl-no-metadata  Do not inject metadata lines");
            Console.WriteLine("  --jsonl-features     Inject feature lines");
            Console.WriteLine("  --jsonl-annotations  Inject annotation lines");
            Console.WriteLine("  --progress-interval-ms=N  Progress update interval in milliseconds (default: 1000)");
            Console.WriteLine("  --progress-ms=N           Alias for --progress-interval-ms");
            Console.WriteLine("  --device-info      Display hardware/device information and exit");
            Console.WriteLine();
            Console.WriteLine("Example:");
            Console.WriteLine("  Prima.FineTuning ./models/base.bin ./finetune-data ./models/finetuned.bin");
            Console.WriteLine("  Prima.FineTuning --device-info");
            Console.WriteLine();
            Console.WriteLine("Notes:");
            Console.WriteLine("  - A metadata JSON file must exist alongside the base model");
            Console.WriteLine("  - Fine-tuning uses a lower learning rate to preserve learned patterns");
            Console.WriteLine("  - Use smaller batch sizes to reduce memory usage");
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
                Console.WriteLine($"Fine-tuning will use: {DeviceManager.DeviceDescription}");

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
