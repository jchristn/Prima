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
            bool acceptRisk = false;

            // Safety setting overrides
            SafetyMode? safetyMode = null;
            int? gpuWarningTemp = null;
            int? gpuThrottleTemp = null;
            int? gpuCriticalTemp = null;
            int? gpuShutdownTemp = null;
            bool disableThermalProtection = false;
            int? throttleDelayMs = null;
            int? epochCooldownSeconds = null;
            int? checkpointIntervalMinutes = null;
            string? checkpointDirectory = null;
            bool ecoMode = false;
            int powerLimitWatts = 0;
            bool allowMemoryOverflow = false;
            bool allowLargeContext = false;
            bool gcBetweenEpochs = true;
            string? thermalLogPath = null;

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
                // GPU Safety flags
                else if (arg.StartsWith("--safety-mode="))
                {
                    string value = arg.Substring("--safety-mode=".Length).ToLower();
                    safetyMode = value switch
                    {
                        "conservative" => SafetyMode.Conservative,
                        "balanced" => SafetyMode.Balanced,
                        "performance" => SafetyMode.Performance,
                        "unrestricted" => SafetyMode.Unrestricted,
                        _ => throw new ArgumentException($"Unknown safety mode: {value}")
                    };
                }
                else if (arg.StartsWith("--gpu-warning-temp="))
                {
                    if (int.TryParse(arg.Substring("--gpu-warning-temp=".Length), out int temp))
                        gpuWarningTemp = temp;
                }
                else if (arg.StartsWith("--gpu-throttle-temp="))
                {
                    if (int.TryParse(arg.Substring("--gpu-throttle-temp=".Length), out int temp))
                        gpuThrottleTemp = temp;
                }
                else if (arg.StartsWith("--gpu-critical-temp="))
                {
                    if (int.TryParse(arg.Substring("--gpu-critical-temp=".Length), out int temp))
                        gpuCriticalTemp = temp;
                }
                else if (arg.StartsWith("--gpu-shutdown-temp="))
                {
                    if (int.TryParse(arg.Substring("--gpu-shutdown-temp=".Length), out int temp))
                        gpuShutdownTemp = temp;
                }
                else if (arg.Equals("--disable-thermal-protection", StringComparison.OrdinalIgnoreCase))
                {
                    disableThermalProtection = true;
                }
                else if (arg.StartsWith("--throttle-delay-ms="))
                {
                    if (int.TryParse(arg.Substring("--throttle-delay-ms=".Length), out int delay))
                        throttleDelayMs = delay;
                }
                else if (arg.StartsWith("--epoch-cooldown-seconds="))
                {
                    if (int.TryParse(arg.Substring("--epoch-cooldown-seconds=".Length), out int cooldown))
                        epochCooldownSeconds = cooldown;
                }
                else if (arg.StartsWith("--checkpoint-interval-minutes="))
                {
                    if (int.TryParse(arg.Substring("--checkpoint-interval-minutes=".Length), out int interval))
                        checkpointIntervalMinutes = interval;
                }
                else if (arg.StartsWith("--checkpoint-dir="))
                {
                    checkpointDirectory = arg.Substring("--checkpoint-dir=".Length);
                }
                else if (arg.Equals("--eco-mode", StringComparison.OrdinalIgnoreCase))
                {
                    ecoMode = true;
                }
                else if (arg.StartsWith("--power-limit-watts="))
                {
                    if (int.TryParse(arg.Substring("--power-limit-watts=".Length), out int limit))
                        powerLimitWatts = limit;
                }
                else if (arg.Equals("--allow-memory-overflow", StringComparison.OrdinalIgnoreCase))
                {
                    allowMemoryOverflow = true;
                }
                else if (arg.Equals("--allow-large-context", StringComparison.OrdinalIgnoreCase))
                {
                    allowLargeContext = true;
                }
                else if (arg.Equals("--no-gc-between-epochs", StringComparison.OrdinalIgnoreCase))
                {
                    gcBetweenEpochs = false;
                }
                else if (arg.StartsWith("--thermal-log="))
                {
                    thermalLogPath = arg.Substring("--thermal-log=".Length);
                }
                else if (arg.Equals("--i-accept-the-risk", StringComparison.OrdinalIgnoreCase))
                {
                    acceptRisk = true;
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

                // Apply safety settings
                if (safetyMode.HasValue)
                    metadata.Configuration.SafetyMode = safetyMode.Value;
                if (gpuWarningTemp.HasValue)
                    metadata.Configuration.GpuWarningTemperature = gpuWarningTemp;
                if (gpuThrottleTemp.HasValue)
                    metadata.Configuration.GpuThrottleTemperature = gpuThrottleTemp;
                if (gpuCriticalTemp.HasValue)
                    metadata.Configuration.GpuCriticalTemperature = gpuCriticalTemp;
                if (gpuShutdownTemp.HasValue)
                    metadata.Configuration.GpuShutdownTemperature = gpuShutdownTemp;
                metadata.Configuration.DisableThermalProtection = disableThermalProtection;
                if (throttleDelayMs.HasValue)
                    metadata.Configuration.ThrottleDelayMs = throttleDelayMs;
                if (epochCooldownSeconds.HasValue)
                    metadata.Configuration.EpochCooldownSeconds = epochCooldownSeconds;
                if (checkpointIntervalMinutes.HasValue)
                    metadata.Configuration.CheckpointIntervalMinutes = checkpointIntervalMinutes;
                if (checkpointDirectory != null)
                    metadata.Configuration.CheckpointDirectory = checkpointDirectory;
                metadata.Configuration.EcoMode = ecoMode;
                metadata.Configuration.PowerLimitWatts = powerLimitWatts;
                metadata.Configuration.AllowMemoryOverflow = allowMemoryOverflow;
                metadata.Configuration.AllowLargeContext = allowLargeContext;
                metadata.Configuration.GcBetweenEpochs = gcBetweenEpochs;
                if (thermalLogPath != null)
                    metadata.Configuration.ThermalLogPath = thermalLogPath;

                // Validate unrestricted mode
                if (metadata.Configuration.SafetyMode == SafetyMode.Unrestricted && !acceptRisk)
                {
                    Console.WriteLine("Error: Unrestricted safety mode requires --i-accept-the-risk flag.");
                    return 1;
                }

                // Display safety settings
                SafetySettings safetySettings = metadata.Configuration.BuildSafetySettings();
                Console.WriteLine();
                Console.WriteLine("Safety:");
                Console.WriteLine($"  {safetySettings}");

                using (GpuMonitor gpuMonitor = new GpuMonitor())
                {
                    if (gpuMonitor.IsSupported)
                    {
                        var metrics = gpuMonitor.QueryMetrics();
                        if (metrics.HasValue)
                        {
                            Console.WriteLine($"  Current GPU: {metrics.Value.TemperatureCelsius}°C | {metrics.Value.PowerDrawWatts:F0}W");
                        }
                    }
                }
                Console.WriteLine();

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
            Console.WriteLine("GPU Safety:");
            Console.WriteLine("  --safety-mode=MODE     Safety profile: conservative, balanced, performance, unrestricted");
            Console.WriteLine("  --gpu-warning-temp=N   Temperature (C) for warnings");
            Console.WriteLine("  --gpu-throttle-temp=N  Temperature (C) to start throttling");
            Console.WriteLine("  --gpu-critical-temp=N  Temperature (C) to pause training");
            Console.WriteLine("  --gpu-shutdown-temp=N  Temperature (C) for emergency shutdown");
            Console.WriteLine("  --disable-thermal-protection  Disable all thermal monitoring");
            Console.WriteLine("  --throttle-delay-ms=N  Delay (ms) between batches when throttling");
            Console.WriteLine("  --epoch-cooldown-seconds=N  Cooldown period between epochs");
            Console.WriteLine("  --checkpoint-interval-minutes=N  Auto-checkpoint interval (0=disabled)");
            Console.WriteLine("  --checkpoint-dir=PATH  Directory for automatic checkpoints");
            Console.WriteLine("  --eco-mode             Enable eco mode (70% power, lower temps)");
            Console.WriteLine("  --thermal-log=PATH     Path for thermal event log file");
            Console.WriteLine("  --i-accept-the-risk    Required for unrestricted mode");
            Console.WriteLine();
            Console.WriteLine("Example:");
            Console.WriteLine("  Prima.FineTuning ./models/base.bin ./finetune-data ./models/finetuned.bin");
            Console.WriteLine("  Prima.FineTuning ./models/base.bin ./data ./models/ft.bin --safety-mode=conservative");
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
