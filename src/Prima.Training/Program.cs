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
            bool acceptRisk = false;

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
                // GPU Safety flags
                else if (arg.StartsWith("--safety-mode="))
                {
                    string value = arg.Substring("--safety-mode=".Length).ToLower();
                    configuration.SafetyMode = value switch
                    {
                        "conservative" => SafetyMode.Conservative,
                        "balanced" => SafetyMode.Balanced,
                        "performance" => SafetyMode.Performance,
                        "unrestricted" => SafetyMode.Unrestricted,
                        _ => throw new ArgumentException($"Unknown safety mode: {value}. Use conservative, balanced, performance, or unrestricted.")
                    };
                }
                else if (arg.StartsWith("--gpu-warning-temp="))
                {
                    string value = arg.Substring("--gpu-warning-temp=".Length);
                    if (int.TryParse(value, out int temp))
                    {
                        configuration.GpuWarningTemperature = temp;
                    }
                }
                else if (arg.StartsWith("--gpu-throttle-temp="))
                {
                    string value = arg.Substring("--gpu-throttle-temp=".Length);
                    if (int.TryParse(value, out int temp))
                    {
                        configuration.GpuThrottleTemperature = temp;
                    }
                }
                else if (arg.StartsWith("--gpu-critical-temp="))
                {
                    string value = arg.Substring("--gpu-critical-temp=".Length);
                    if (int.TryParse(value, out int temp))
                    {
                        configuration.GpuCriticalTemperature = temp;
                    }
                }
                else if (arg.StartsWith("--gpu-shutdown-temp="))
                {
                    string value = arg.Substring("--gpu-shutdown-temp=".Length);
                    if (int.TryParse(value, out int temp))
                    {
                        configuration.GpuShutdownTemperature = temp;
                    }
                }
                else if (arg.Equals("--disable-thermal-protection", StringComparison.OrdinalIgnoreCase))
                {
                    configuration.DisableThermalProtection = true;
                }
                else if (arg.StartsWith("--throttle-delay-ms="))
                {
                    string value = arg.Substring("--throttle-delay-ms=".Length);
                    if (int.TryParse(value, out int delay))
                    {
                        configuration.ThrottleDelayMs = delay;
                    }
                }
                else if (arg.StartsWith("--epoch-cooldown-seconds="))
                {
                    string value = arg.Substring("--epoch-cooldown-seconds=".Length);
                    if (int.TryParse(value, out int cooldown))
                    {
                        configuration.EpochCooldownSeconds = cooldown;
                    }
                }
                else if (arg.StartsWith("--checkpoint-interval-minutes="))
                {
                    string value = arg.Substring("--checkpoint-interval-minutes=".Length);
                    if (int.TryParse(value, out int interval))
                    {
                        configuration.CheckpointIntervalMinutes = interval;
                    }
                }
                else if (arg.StartsWith("--checkpoint-dir="))
                {
                    configuration.CheckpointDirectory = arg.Substring("--checkpoint-dir=".Length);
                }
                else if (arg.Equals("--eco-mode", StringComparison.OrdinalIgnoreCase))
                {
                    configuration.EcoMode = true;
                }
                else if (arg.StartsWith("--power-limit-watts="))
                {
                    string value = arg.Substring("--power-limit-watts=".Length);
                    if (int.TryParse(value, out int limit))
                    {
                        configuration.PowerLimitWatts = limit;
                    }
                }
                else if (arg.Equals("--allow-memory-overflow", StringComparison.OrdinalIgnoreCase))
                {
                    configuration.AllowMemoryOverflow = true;
                }
                else if (arg.Equals("--allow-large-context", StringComparison.OrdinalIgnoreCase))
                {
                    configuration.AllowLargeContext = true;
                }
                else if (arg.Equals("--no-gc-between-epochs", StringComparison.OrdinalIgnoreCase))
                {
                    configuration.GcBetweenEpochs = false;
                }
                else if (arg.StartsWith("--thermal-log="))
                {
                    configuration.ThermalLogPath = arg.Substring("--thermal-log=".Length);
                }
                else if (arg.Equals("--i-accept-the-risk", StringComparison.OrdinalIgnoreCase))
                {
                    acceptRisk = true;
                }
                else if (arg.Equals("--yes", StringComparison.OrdinalIgnoreCase) ||
                         arg.Equals("-y", StringComparison.OrdinalIgnoreCase))
                {
                    // Skip confirmation prompts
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

            // Validate unrestricted mode requires risk acceptance
            if (configuration.SafetyMode == SafetyMode.Unrestricted && !acceptRisk)
            {
                Console.WriteLine("Error: Unrestricted safety mode requires --i-accept-the-risk flag.");
                Console.WriteLine("This mode disables all thermal protection. Use with extreme caution.");
                return 1;
            }

            // Build and display safety settings
            SafetySettings safetySettings = configuration.BuildSafetySettings();
            Console.WriteLine("Safety:");
            Console.WriteLine($"  {safetySettings}");

            // Validate configuration against safety settings
            using (GpuMonitor gpuMonitor = new GpuMonitor())
            {
                if (gpuMonitor.IsSupported)
                {
                    var metrics = gpuMonitor.QueryMetrics();
                    if (metrics.HasValue)
                    {
                        Console.WriteLine($"  Current GPU: {metrics.Value.TemperatureCelsius}°C | {metrics.Value.PowerDrawWatts:F0}W | VRAM: {metrics.Value.MemoryUsedMb}/{metrics.Value.MemoryTotalMb} MB");
                    }

                    using (ThermalThrottleController throttleController = new ThermalThrottleController(gpuMonitor, safetySettings))
                    {
                        string[] validationIssues = throttleController.ValidateConfiguration(configuration);
                        foreach (string issue in validationIssues)
                        {
                            if (issue.StartsWith("Warning:", StringComparison.OrdinalIgnoreCase))
                            {
                                Console.WriteLine($"  {issue}");
                            }
                            else
                            {
                                Console.WriteLine($"  Error: {issue}");
                                if (!configuration.AllowMemoryOverflow && !configuration.AllowLargeContext)
                                {
                                    return 1;
                                }
                            }
                        }
                    }
                }
                else
                {
                    Console.WriteLine("  GPU monitoring not available (thermal protection disabled)");
                }
            }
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
            Console.WriteLine("GPU Safety:");
            Console.WriteLine("  --safety-mode=MODE     Safety profile: conservative, balanced, performance, unrestricted");
            Console.WriteLine("                         conservative = Lower temps, frequent checkpoints (consumer GPUs)");
            Console.WriteLine("                         balanced     = Default settings for most hardware");
            Console.WriteLine("                         performance  = Higher temps, less checkpoints (datacenter GPUs)");
            Console.WriteLine("                         unrestricted = All safeguards disabled (requires --i-accept-the-risk)");
            Console.WriteLine("  --gpu-warning-temp=N   Temperature (C) for warnings (default: 75)");
            Console.WriteLine("  --gpu-throttle-temp=N  Temperature (C) to start throttling (default: 80)");
            Console.WriteLine("  --gpu-critical-temp=N  Temperature (C) to pause training (default: 85)");
            Console.WriteLine("  --gpu-shutdown-temp=N  Temperature (C) for emergency shutdown (default: 90)");
            Console.WriteLine("  --disable-thermal-protection  Disable all thermal monitoring");
            Console.WriteLine("  --throttle-delay-ms=N  Delay (ms) between batches when throttling (default: 100)");
            Console.WriteLine("  --epoch-cooldown-seconds=N  Cooldown period between epochs (default: 30)");
            Console.WriteLine("  --checkpoint-interval-minutes=N  Auto-checkpoint interval (default: 15, 0=disabled)");
            Console.WriteLine("  --checkpoint-dir=PATH  Directory for automatic checkpoints");
            Console.WriteLine("  --eco-mode             Enable eco mode (70% power, lower temps)");
            Console.WriteLine("  --power-limit-watts=N  Power limit in watts (0=GPU default)");
            Console.WriteLine("  --allow-memory-overflow  Bypass VRAM usage validation");
            Console.WriteLine("  --allow-large-context    Allow context sizes > 1024");
            Console.WriteLine("  --no-gc-between-epochs   Disable GC between epochs");
            Console.WriteLine("  --thermal-log=PATH     Path for thermal event log file");
            Console.WriteLine("  --i-accept-the-risk    Required for unrestricted mode");
            Console.WriteLine("  --yes, -y              Skip confirmation prompts");
            Console.WriteLine();
            Console.WriteLine("Example:");
            Console.WriteLine("  Prima.Training MyGPT ./data ./models/mygpt.bin --epochs=20 --layers=6");
            Console.WriteLine("  Prima.Training MyGPT ./data ./models/mygpt.bin --tokenizer=character --charset=ascii");
            Console.WriteLine("  Prima.Training MyGPT ./data ./models/mygpt.bin --safety-mode=conservative --eco-mode");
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
