namespace Prima.Inference
{
    using System;
    using System.IO;
    using System.Linq;
    using Prima.Core;

    /// <summary>
    /// Console application for running inference on trained transformer language models.
    /// </summary>
    public class Program
    {
        /// <summary>
        /// Entry point for the inference application.
        /// </summary>
        /// <param name="args">Command line arguments.</param>
        public static int Main(string[] args)
        {
            Console.WriteLine("Prima Transformer Inference");
            Console.WriteLine("===========================");
            Console.WriteLine();

            // Check for --device-info flag first
            if (args.Contains("--device-info", StringComparer.OrdinalIgnoreCase))
            {
                return ShowDeviceInfo(args);
            }

            if (args.Length < 2)
            {
                PrintUsage();
                return 1;
            }

            string modelPath = args[0];
            string prompt = args[1];

            int maxLength = 100;
            float temperature = 1.0f;
            DeviceManager.DevicePreference devicePreference = DeviceManager.DevicePreference.Auto;
            int maxTokensPerSecond = 0;
            int generationTimeoutSeconds = 300;
            int thermalCheckInterval = 100;
            bool disableThermalProtection = false;

            // Parse optional parameters
            for (int i = 2; i < args.Length; i++)
            {
                string arg = args[i];

                if (arg.StartsWith("--length="))
                {
                    string value = arg.Substring("--length=".Length);
                    if (int.TryParse(value, out int parsedLength))
                    {
                        maxLength = parsedLength;
                    }
                }
                else if (arg.StartsWith("--temperature="))
                {
                    string value = arg.Substring("--temperature=".Length);
                    if (float.TryParse(value, out float parsedTemp))
                    {
                        temperature = parsedTemp;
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
                // Inference safety flags
                else if (arg.StartsWith("--max-tokens-per-second="))
                {
                    if (int.TryParse(arg.Substring("--max-tokens-per-second=".Length), out int rate))
                        maxTokensPerSecond = rate;
                }
                else if (arg.StartsWith("--generation-timeout="))
                {
                    if (int.TryParse(arg.Substring("--generation-timeout=".Length), out int timeout))
                        generationTimeoutSeconds = timeout;
                }
                else if (arg.StartsWith("--thermal-check-interval="))
                {
                    if (int.TryParse(arg.Substring("--thermal-check-interval=".Length), out int interval))
                        thermalCheckInterval = interval;
                }
                else if (arg.Equals("--disable-thermal-protection", StringComparison.OrdinalIgnoreCase))
                {
                    disableThermalProtection = true;
                }
            }

            Console.WriteLine($"Model: {modelPath}");
            Console.WriteLine($"Max Length: {maxLength}");
            Console.WriteLine($"Temperature: {temperature}");
            Console.WriteLine();

            // Initialize and display device information
            DeviceManager.Initialize(devicePreference);
            Console.WriteLine("Hardware:");
            Console.WriteLine($"  Device: {DeviceManager.DeviceDescription}");
            Console.WriteLine($"  CUDA Available: {DeviceManager.IsCudaAvailable}");
            Console.WriteLine();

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

                // Apply device preference and safety settings
                metadata.Configuration.DevicePreference = devicePreference;
                metadata.Configuration.MaxTokensPerSecond = maxTokensPerSecond;
                metadata.Configuration.GenerationTimeoutSeconds = generationTimeoutSeconds;
                metadata.Configuration.InferenceThermalCheckInterval = thermalCheckInterval;
                metadata.Configuration.DisableThermalProtection = disableThermalProtection;

                Console.WriteLine($"Model: {metadata.Configuration.ModelName}");
                Console.WriteLine($"Architecture: {metadata.Architecture}");
                Console.WriteLine($"Context Size: {metadata.Configuration.ContextSize}");
                Console.WriteLine($"Layers: {metadata.Configuration.NumberOfLayers}");
                Console.WriteLine($"Heads: {metadata.Configuration.NumberOfHeads}");
                Console.WriteLine();

                using (LanguageModel model = ModelSerializer.CreateModelFromMetadata(metadata))
                {
                    Console.WriteLine("Loading trained model...");
                    Console.WriteLine($"Device: {DeviceManager.DeviceDescription}");
                    model.Load(modelPath);

                    Console.WriteLine();
                    Console.WriteLine("Prompt:");
                    Console.WriteLine(prompt);
                    Console.WriteLine();

                    Console.WriteLine("Generating...");
                    Console.WriteLine();

                    string result = model.Generate(prompt, maxLength, temperature);

                    Console.WriteLine("Output:");
                    Console.WriteLine("-------");
                    Console.WriteLine(result);
                    Console.WriteLine("-------");
                    Console.WriteLine();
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

        private static void PrintUsage()
        {
            Console.WriteLine("Usage: Prima.Inference <model-path> <prompt> [options]");
            Console.WriteLine();
            Console.WriteLine("Arguments:");
            Console.WriteLine("  model-path  Path to the trained model file (.bin)");
            Console.WriteLine("  prompt      The input prompt to send to the model");
            Console.WriteLine();
            Console.WriteLine("Options:");
            Console.WriteLine("  --length=N       Maximum number of tokens to generate (default: 100)");
            Console.WriteLine("  --temperature=F  Sampling temperature (default: 1.0)");
            Console.WriteLine("                   Higher = more random, Lower = more deterministic");
            Console.WriteLine("  --device=TYPE    Device type: auto, cuda, cpu (default: auto)");
            Console.WriteLine("  --device-info    Display hardware/device information and exit");
            Console.WriteLine();
            Console.WriteLine("GPU Safety:");
            Console.WriteLine("  --max-tokens-per-second=N    Rate limit token generation (0=unlimited)");
            Console.WriteLine("  --generation-timeout=N       Timeout in seconds (default: 300)");
            Console.WriteLine("  --thermal-check-interval=N   Tokens between thermal checks (default: 100)");
            Console.WriteLine("  --disable-thermal-protection Disable GPU thermal monitoring");
            Console.WriteLine();
            Console.WriteLine("Example:");
            Console.WriteLine("  Prima.Inference ./models/mygpt.bin \"Once upon a time\" --length=200");
            Console.WriteLine("  Prima.Inference ./models/mygpt.bin \"Hello\" --max-tokens-per-second=50");
            Console.WriteLine("  Prima.Inference --device-info");
            Console.WriteLine();
            Console.WriteLine("Notes:");
            Console.WriteLine("  - A metadata JSON file must exist alongside the model");
            Console.WriteLine("  - Enclose prompts with spaces in quotes");
            Console.WriteLine("  - Temperature of 0.7-0.9 often gives good creative results");
            Console.WriteLine("  - Temperature < 0.5 is more focused but repetitive");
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
                Console.WriteLine($"Inference will use: {DeviceManager.DeviceDescription}");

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
