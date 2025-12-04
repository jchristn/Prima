namespace Prima.Inference
{
    using System;
    using System.IO;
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

            if (args.Length < 2)
            {
                PrintUsage();
                return 1;
            }

            string modelPath = args[0];
            string prompt = args[1];

            int maxLength = 100;
            float temperature = 1.0f;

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
            }

            Console.WriteLine($"Model: {modelPath}");
            Console.WriteLine($"Max Length: {maxLength}");
            Console.WriteLine($"Temperature: {temperature}");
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

                Console.WriteLine($"Model: {metadata.Configuration.ModelName}");
                Console.WriteLine($"Architecture: {metadata.Architecture}");
                Console.WriteLine($"Context Size: {metadata.Configuration.ContextSize}");
                Console.WriteLine($"Layers: {metadata.Configuration.NumberOfLayers}");
                Console.WriteLine($"Heads: {metadata.Configuration.NumberOfHeads}");
                Console.WriteLine();

                using (LanguageModel model = ModelSerializer.CreateModelFromMetadata(metadata))
                {
                    Console.WriteLine("Loading trained model...");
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
            Console.WriteLine();
            Console.WriteLine("Example:");
            Console.WriteLine("  Prima.Inference ./models/mygpt.bin \"Once upon a time\" --length=200");
            Console.WriteLine();
            Console.WriteLine("Notes:");
            Console.WriteLine("  - A metadata JSON file must exist alongside the model");
            Console.WriteLine("  - Enclose prompts with spaces in quotes");
            Console.WriteLine("  - Temperature of 0.7-0.9 often gives good creative results");
            Console.WriteLine("  - Temperature < 0.5 is more focused but repetitive");
        }
    }
}
