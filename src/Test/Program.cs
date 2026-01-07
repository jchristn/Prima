namespace Test
{
    using System;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using GetSomeInput;
    using Prima.Core;

    class Program
    {
    static bool _runForever = true;
    static bool _debug = false;
    static LanguageModel? _model = null;
    static string? _modelPath = null;
    static ModelConfiguration _configuration = new ModelConfiguration();

    static Task Main(string[] args)
    {
        return MainAsync(args, CancellationToken.None);
    }

    static async Task MainAsync(string[] args, CancellationToken token = default)
    {
        Console.CancelKeyPress += (sender, e) =>
        {
            // Don't cancel - let the process terminate
            Console.WriteLine();
            Cleanup();
            Environment.Exit(0);
        };

        Console.WriteLine("Prima Interactive Test Console");
        Console.WriteLine("==============================");
        Console.WriteLine();

        // Initialize and display device information
        DeviceManager.Initialize(_configuration.DevicePreference);
        Console.WriteLine("Hardware Configuration:");
        Console.WriteLine($"  Device: {DeviceManager.DeviceDescription}");
        Console.WriteLine($"  CUDA Available: {DeviceManager.IsCudaAvailable}");
        if (DeviceManager.IsCudaAvailable)
        {
            Console.WriteLine($"  CUDA Devices: {TorchSharp.torch.cuda.device_count()}");
        }
        Console.WriteLine();
        Console.WriteLine("Type '?' for help, 'q' to quit.");
        Console.WriteLine();

        while (_runForever)
        {
            Console.Write("Command [? for help]: ");
            string? userInput = Console.ReadLine();

            if (!_runForever) break;
            if (string.IsNullOrWhiteSpace(userInput)) continue;

            try
            {
                if (userInput.Equals("?")) Menu();
                else if (userInput.Equals("q")) _runForever = false;
                else if (userInput.Equals("cls")) Console.Clear();
                else if (userInput.Equals("debug")) ToggleDebug();
                else if (userInput.Equals("config")) ShowConfiguration();
                else if (userInput.StartsWith("config ")) SetConfiguration(userInput.Substring(7));
                else if (userInput.Equals("train")) await TrainModel(token);
                else if (userInput.Equals("finetune")) await FineTuneModel(token);
                else if (userInput.Equals("load")) LoadModel();
                else if (userInput.Equals("save")) SaveModel();
                else if (userInput.Equals("prompt")) await SendPrompt(token);
                else if (userInput.StartsWith("prompt ")) await SendPromptDirect(userInput.Substring(7), token);
                else if (userInput.Equals("generate")) await GenerateText(token);
                else if (userInput.Equals("status")) ShowStatus();
                else if (userInput.Equals("reset")) ResetModel();
                else if (userInput.Equals("gendata")) GenerateTrainingData();
                else if (userInput.Equals("genfinetune")) GenerateFineTuningData();
                else if (userInput.Equals("tokenize")) TestTokenization();
                else if (userInput.Equals("vocab")) ShowVocabulary();
                else if (userInput.Equals("device")) SelectDevice();
                else if (userInput.Equals("deviceinfo")) ShowDeviceInfo();
                else Console.WriteLine("Unknown command. Type '?' for help.");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error: {ex.Message}");
                if (_debug)
                {
                    Console.WriteLine(ex.StackTrace);
                }
            }
        }

        // Cleanup on exit
        Cleanup();
    }

    static void Menu()
    {
        Console.WriteLine();
        Console.WriteLine("Available commands:");
        Console.WriteLine("  ?                    Help, this menu");
        Console.WriteLine("  q                    Quit");
        Console.WriteLine("  cls                  Clear the screen");
        Console.WriteLine("  debug                Toggle debug mode (current: " + _debug + ")");
        Console.WriteLine();
        Console.WriteLine("Configuration:");
        Console.WriteLine("  config               Show current model configuration");
        Console.WriteLine("  config <key>=<value> Set a configuration value");
        Console.WriteLine("                       Keys: name, epochs, context, embedding, heads,");
        Console.WriteLine("                             layers, ff-dim, batch, learning-rate, dropout,");
        Console.WriteLine("                             tokenizer");
        Console.WriteLine();
        Console.WriteLine("Model Operations:");
        Console.WriteLine("  status               Show model status");
        Console.WriteLine("  train                Train a new model from text files");
        Console.WriteLine("  finetune             Fine-tune the loaded model with additional data");
        Console.WriteLine("  load                 Load a saved model from disk");
        Console.WriteLine("  save                 Save the current model to disk");
        Console.WriteLine("  reset                Reset/dispose the current model");
        Console.WriteLine();
        Console.WriteLine("Inference:");
        Console.WriteLine("  prompt               Enter a prompt interactively");
        Console.WriteLine("  prompt <text>        Send a prompt directly");
        Console.WriteLine("  generate             Generate text with options (length, temperature)");
        Console.WriteLine();
        Console.WriteLine("Test Data Generation:");
        Console.WriteLine("  gendata              Generate sample training data to a directory");
        Console.WriteLine("  genfinetune          Generate sample fine-tuning data to a directory");
        Console.WriteLine();
        Console.WriteLine("Tokenization:");
        Console.WriteLine("  tokenize             Test tokenization with current tokenizer");
        Console.WriteLine("  vocab                Show tokenizer vocabulary info");
        Console.WriteLine();
        Console.WriteLine("Device Management:");
        Console.WriteLine("  device               Select device (CPU/GPU)");
        Console.WriteLine("  deviceinfo           Show current device information");
        Console.WriteLine();
    }

    static void ToggleDebug()
    {
        _debug = !_debug;
        Console.WriteLine($"Debug mode: {_debug}");
    }

    static void ShowConfiguration()
    {
        Console.WriteLine();
        Console.WriteLine("Current Model Configuration:");
        Console.WriteLine($"  Name:              {_configuration.ModelName}");
        Console.WriteLine($"  Epochs:            {_configuration.Epochs}");
        Console.WriteLine($"  Context Size:      {_configuration.ContextSize}");
        Console.WriteLine($"  Embedding Dim:     {_configuration.EmbeddingDimension}");
        Console.WriteLine($"  Number of Heads:   {_configuration.NumberOfHeads}");
        Console.WriteLine($"  Number of Layers:  {_configuration.NumberOfLayers}");
        Console.WriteLine($"  Feed-Forward Dim:  {_configuration.FeedForwardDimension}");
        Console.WriteLine($"  Batch Size:        {_configuration.BatchSize}");
        Console.WriteLine($"  Learning Rate:     {_configuration.LearningRate}");
        Console.WriteLine($"  Dropout Rate:      {_configuration.DropoutRate}");
        Console.WriteLine($"  Tokenizer:         {_configuration.TokenizerType}");
        Console.WriteLine($"  Device Preference: {_configuration.DevicePreference}");
        Console.WriteLine();
    }

    static void SetConfiguration(string input)
    {
        string[] parts = input.Split('=', 2);
        if (parts.Length != 2)
        {
            Console.WriteLine("Usage: config <key>=<value>");
            return;
        }

        string key = parts[0].Trim().ToLower();
        string value = parts[1].Trim();

        switch (key)
        {
            case "name":
                _configuration.ModelName = value;
                Console.WriteLine($"Model name set to: {value}");
                break;
            case "epochs":
                if (int.TryParse(value, out int epochs))
                {
                    _configuration.Epochs = epochs;
                    Console.WriteLine($"Epochs set to: {epochs}");
                }
                else Console.WriteLine("Invalid integer value for epochs.");
                break;
            case "context":
                if (int.TryParse(value, out int context))
                {
                    _configuration.ContextSize = context;
                    Console.WriteLine($"Context size set to: {context}");
                }
                else Console.WriteLine("Invalid integer value for context.");
                break;
            case "embedding":
                if (int.TryParse(value, out int embedding))
                {
                    _configuration.EmbeddingDimension = embedding;
                    Console.WriteLine($"Embedding dimension set to: {embedding}");
                }
                else Console.WriteLine("Invalid integer value for embedding.");
                break;
            case "heads":
                if (int.TryParse(value, out int heads))
                {
                    _configuration.NumberOfHeads = heads;
                    Console.WriteLine($"Number of heads set to: {heads}");
                }
                else Console.WriteLine("Invalid integer value for heads.");
                break;
            case "layers":
                if (int.TryParse(value, out int layers))
                {
                    _configuration.NumberOfLayers = layers;
                    Console.WriteLine($"Number of layers set to: {layers}");
                }
                else Console.WriteLine("Invalid integer value for layers.");
                break;
            case "ff-dim":
                if (int.TryParse(value, out int ffDim))
                {
                    _configuration.FeedForwardDimension = ffDim;
                    Console.WriteLine($"Feed-forward dimension set to: {ffDim}");
                }
                else Console.WriteLine("Invalid integer value for ff-dim.");
                break;
            case "batch":
                if (int.TryParse(value, out int batch))
                {
                    _configuration.BatchSize = batch;
                    Console.WriteLine($"Batch size set to: {batch}");
                }
                else Console.WriteLine("Invalid integer value for batch.");
                break;
            case "learning-rate":
                if (float.TryParse(value, out float lr))
                {
                    _configuration.LearningRate = lr;
                    Console.WriteLine($"Learning rate set to: {lr}");
                }
                else Console.WriteLine("Invalid float value for learning-rate.");
                break;
            case "dropout":
                if (float.TryParse(value, out float dropout))
                {
                    _configuration.DropoutRate = dropout;
                    Console.WriteLine($"Dropout rate set to: {dropout}");
                }
                else Console.WriteLine("Invalid float value for dropout.");
                break;
            case "tokenizer":
                if (Enum.TryParse<TokenizerType>(value, true, out var tokType))
                {
                    _configuration.TokenizerType = tokType;
                    Console.WriteLine($"Tokenizer type set to: {tokType}");
                }
                else
                {
                    Console.WriteLine("Invalid tokenizer type. Options: Byte, Character, Word, Bpe");
                }
                break;
            case "device":
                if (Enum.TryParse<DeviceManager.DevicePreference>(value, true, out var devPref))
                {
                    _configuration.DevicePreference = devPref;
                    Console.WriteLine($"Device preference set to: {devPref}");
                }
                else
                {
                    Console.WriteLine("Invalid device preference. Options: Auto, Cuda, Cpu");
                }
                break;
            default:
                Console.WriteLine($"Unknown configuration key: {key}");
                Console.WriteLine("Valid keys: name, epochs, context, embedding, heads, layers, ff-dim, batch, learning-rate, dropout, tokenizer, device");
                break;
        }
    }

    static void ShowStatus()
    {
        Console.WriteLine();
        Console.WriteLine("Model Status:");
        Console.WriteLine($"  Model Loaded:      {(_model != null ? "Yes" : "No")}");
        Console.WriteLine($"  Model Initialized: {(_model?.IsInitialized ?? false ? "Yes" : "No")}");
        Console.WriteLine($"  Model Path:        {(_modelPath ?? "(none)")}");
        if (_model != null)
        {
            Console.WriteLine($"  Model Name:        {_model.Configuration.ModelName}");
            Console.WriteLine($"  Vocabulary Size:   {_model.Configuration.VocabularySize}");
        }
        Console.WriteLine();
    }

    static async Task TrainModel(CancellationToken token)
    {
        string? dataDirectory = Inputty.GetString("Training data directory:", null, true);
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            Console.WriteLine("Operation cancelled.");
            return;
        }

        if (!Directory.Exists(dataDirectory))
        {
            Console.WriteLine($"Directory not found: {dataDirectory}");
            return;
        }

        bool useJsonl = Inputty.GetBoolean("Use JSONL files?", false);
        StructuredTrainingOptions? structuredOptions = null;
        if (useJsonl)
        {
            structuredOptions = GetStructuredTrainingOptions();
        }

        // Get output model path
        string defaultModelPath = $"./models/{_configuration.ModelName}.bin";
        string? outputPath = Inputty.GetString("Output model path:", defaultModelPath, true);
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            outputPath = defaultModelPath;
        }
        outputPath = outputPath.Replace('\\', '/');

        // Ensure output directory exists
        string? outputDir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(outputDir) && !Directory.Exists(outputDir))
        {
            Console.WriteLine($"Creating directory: {outputDir}");
            Directory.CreateDirectory(outputDir);
        }

        // Get training parameters
        int epochs = Inputty.GetInteger("Number of epochs:", _configuration.Epochs, true, true);
        _configuration.Epochs = epochs;

        float learningRate = (float)Inputty.GetDouble("Learning rate:", _configuration.LearningRate, true, true);
        _configuration.LearningRate = learningRate;

        // Dispose existing model if any
        _model?.Dispose();
        _model = null;
        _modelPath = null;

        Console.WriteLine();
        Console.WriteLine($"Starting training with {epochs} epochs at learning rate {learningRate}...");
        Console.WriteLine();

        _model = new LanguageModel(_configuration);
        if (useJsonl)
        {
            StructuredDataLoader dataLoader = new StructuredDataLoader(dataDirectory);
            _model.Train(dataLoader, structuredOptions!, message => Console.WriteLine(message));
        }
        else
        {
            TextDataLoader dataLoader = new TextDataLoader(dataDirectory);
            _model.Train(dataLoader, message => Console.WriteLine(message));
        }

        Console.WriteLine();
        Console.WriteLine("Saving model...");
        _model.Save(outputPath);
        Console.WriteLine($"Model saved to: {outputPath}");

        string metadataPath = Path.ChangeExtension(outputPath, ".json");
        ModelSerializer.SaveMetadata(_model, metadataPath);
        Console.WriteLine($"Metadata saved to: {metadataPath}");

        _modelPath = outputPath;
        Console.WriteLine();
        Console.WriteLine("Training complete.");

        await Task.CompletedTask;
    }

    static async Task FineTuneModel(CancellationToken token)
    {
        if (_model == null)
        {
            Console.WriteLine("No model loaded. Use 'load' or 'train' first.");
            return;
        }

        string? dataDirectory = Inputty.GetString("Fine-tuning data directory:", null, true);
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            Console.WriteLine("Operation cancelled.");
            return;
        }

        if (!Directory.Exists(dataDirectory))
        {
            Console.WriteLine($"Directory not found: {dataDirectory}");
            return;
        }

        bool useJsonl = Inputty.GetBoolean("Use JSONL files?", false);
        StructuredTrainingOptions? structuredOptions = null;
        if (useJsonl)
        {
            structuredOptions = GetStructuredTrainingOptions();
        }

        // Get fine-tuning parameters (use lower defaults than training)
        int defaultEpochs = Math.Max(1, _model.Configuration.Epochs / 2); // Default to fewer epochs for fine-tuning
        int epochs = Inputty.GetInteger("Number of epochs:", defaultEpochs, true, true);

        float defaultLearningRate = _model.Configuration.LearningRate * 0.1f; // Default to 10x lower learning rate
        float learningRate = (float)Inputty.GetDouble("Learning rate:", defaultLearningRate, true, true);

        // Update configuration for fine-tuning
        _model.Configuration.Epochs = epochs;
        _model.Configuration.LearningRate = learningRate;

        Console.WriteLine();
        Console.WriteLine($"Starting fine-tuning with {epochs} epochs at learning rate {learningRate}...");
        Console.WriteLine();

        if (useJsonl)
        {
            StructuredDataLoader dataLoader = new StructuredDataLoader(dataDirectory);
            _model.Train(dataLoader, structuredOptions!, message => Console.WriteLine(message));
        }
        else
        {
            TextDataLoader dataLoader = new TextDataLoader(dataDirectory);
            _model.Train(dataLoader, message => Console.WriteLine(message));
        }

        Console.WriteLine();
        Console.WriteLine("Fine-tuning complete. Use 'save' to save the model.");

        await Task.CompletedTask;
    }

    static void LoadModel()
    {
        string? modelPath = Inputty.GetString("Model file path (.bin):", null, true);
        if (string.IsNullOrWhiteSpace(modelPath))
        {
            Console.WriteLine("Operation cancelled.");
            return;
        }

        if (!File.Exists(modelPath))
        {
            Console.WriteLine($"Model file not found: {modelPath}");
            return;
        }

        string metadataPath = Path.ChangeExtension(modelPath, ".json");
        if (!File.Exists(metadataPath))
        {
            Console.WriteLine($"Metadata file not found: {metadataPath}");
            return;
        }

        // Dispose existing model if any
        _model?.Dispose();
        _model = null;

        Console.WriteLine("Loading model metadata...");
        ModelMetadata metadata = ModelSerializer.LoadMetadata(metadataPath);

        Console.WriteLine($"  Model Name: {metadata.Configuration.ModelName}");
        Console.WriteLine($"  Architecture: {metadata.Architecture}");
        Console.WriteLine($"  Layers: {metadata.Configuration.NumberOfLayers}");
        Console.WriteLine($"  Heads: {metadata.Configuration.NumberOfHeads}");

        _model = ModelSerializer.CreateModelFromMetadata(metadata);
        _configuration = metadata.Configuration;

        Console.WriteLine("Loading model weights...");
        _model.Load(modelPath);

        _modelPath = modelPath;
        Console.WriteLine("Model loaded successfully.");
    }

    static void SaveModel()
    {
        if (_model == null)
        {
            Console.WriteLine("No model to save. Train or load a model first.");
            return;
        }

        string? defaultPath = _modelPath ?? $"./{_configuration.ModelName}.bin";
        string? savePath = Inputty.GetString("Save path:", defaultPath, true);
        if (string.IsNullOrWhiteSpace(savePath))
        {
            savePath = defaultPath;
        }

        Console.WriteLine("Saving model...");
        _model.Save(savePath);
        Console.WriteLine($"Model saved to: {savePath}");

        string metadataPath = Path.ChangeExtension(savePath, ".json");
        ModelSerializer.SaveMetadata(_model, metadataPath);
        Console.WriteLine($"Metadata saved to: {metadataPath}");

        _modelPath = savePath;
    }

    static async Task SendPrompt(CancellationToken token)
    {
        if (_model == null || !_model.IsInitialized)
        {
            Console.WriteLine("No model loaded or model not initialized. Use 'load' or 'train' first.");
            return;
        }

        string? prompt = Inputty.GetString("Enter prompt:", null, true);
        if (string.IsNullOrWhiteSpace(prompt))
        {
            Console.WriteLine("Operation cancelled.");
            return;
        }

        await SendPromptDirect(prompt, token);
    }

    static async Task SendPromptDirect(string prompt, CancellationToken token)
    {
        if (_model == null || !_model.IsInitialized)
        {
            Console.WriteLine("No model loaded or model not initialized. Use 'load' or 'train' first.");
            return;
        }

        Console.WriteLine();
        Console.Write(prompt);

        // Use streaming generation
        _model.GenerateWithCallback(prompt, s => Console.Write(s), maxLength: 1024, temperature: 0.8f);

        Console.WriteLine();
        Console.WriteLine();

        await Task.CompletedTask;
    }

    static async Task GenerateText(CancellationToken token)
    {
        if (_model == null || !_model.IsInitialized)
        {
            Console.WriteLine("No model loaded or model not initialized. Use 'load' or 'train' first.");
            return;
        }

        string? prompt = Inputty.GetString("Enter prompt:", null, true);
        if (string.IsNullOrWhiteSpace(prompt))
        {
            Console.WriteLine("Operation cancelled.");
            return;
        }

        int maxLength = Inputty.GetInteger("Max tokens:", 1024, true, true);
        float temperature = (float)Inputty.GetDouble("Temperature:", 0.8, true, true);
        bool streaming = Inputty.GetBoolean("Stream output?", false);

        Console.WriteLine();

        if (streaming)
        {
            Console.Write(prompt);
            _model.GenerateWithCallback(prompt, s => Console.Write(s), maxLength, temperature);
            Console.WriteLine();
        }
        else
        {
            Console.WriteLine($"Generating up to {maxLength} tokens at temperature {temperature}...");
            string result = _model.Generate(prompt, maxLength, temperature);
            Console.WriteLine();
            Console.WriteLine("Response:");
            Console.WriteLine("=========");
            Console.WriteLine(result);
            Console.WriteLine("=========");
        }

        Console.WriteLine();

        await Task.CompletedTask;
    }

    static void ResetModel()
    {
        if (_model == null)
        {
            Console.WriteLine("No model loaded.");
            return;
        }

        _model.Dispose();
        _model = null;
        _modelPath = null;
        _configuration = new ModelConfiguration();
        Console.WriteLine("Model reset. Configuration returned to defaults.");
    }

    static void Cleanup()
    {
        Console.WriteLine();
        Console.WriteLine("Cleaning up...");
        _model?.Dispose();
        Console.WriteLine("Goodbye!");
    }

    static void GenerateTrainingData()
    {
        string? directory = Inputty.GetString("Output directory for training data:", null, true);
        if (string.IsNullOrWhiteSpace(directory))
        {
            Console.WriteLine("Operation cancelled.");
            return;
        }

        if (!Directory.Exists(directory))
        {
            Console.WriteLine($"Creating directory: {directory}");
            Directory.CreateDirectory(directory);
        }

        Console.WriteLine("Generating sample training data...");

        // Generate multiple text files with varied content for training
        (string filename, string content)[] trainingFiles = new[]
        {
            ("stories.txt", GenerateStoryContent()),
            ("facts.txt", GenerateFactsContent()),
            ("dialogues.txt", GenerateDialogueContent()),
            ("descriptions.txt", GenerateDescriptionContent())
        };

        foreach (var (filename, content) in trainingFiles)
        {
            string filePath = Path.Combine(directory, filename);
            File.WriteAllText(filePath, content);
            Console.WriteLine($"  Created: {filePath} ({content.Length:N0} characters)");
        }

        Console.WriteLine();
        Console.WriteLine($"Training data generated in: {directory}");
        Console.WriteLine("Use 'train' command and specify this directory to train a model.");
    }

    static void GenerateFineTuningData()
    {
        string? directory = Inputty.GetString("Output directory for fine-tuning data:", null, true);
        if (string.IsNullOrWhiteSpace(directory))
        {
            Console.WriteLine("Operation cancelled.");
            return;
        }

        if (!Directory.Exists(directory))
        {
            Console.WriteLine($"Creating directory: {directory}");
            Directory.CreateDirectory(directory);
        }

        Console.WriteLine("Generating sample fine-tuning data...");

        // Generate fine-tuning data (typically more focused/specialized content)
        (string filename, string content)[] fineTuneFiles = new[]
        {
            ("technical.txt", GenerateTechnicalContent()),
            ("qa_pairs.txt", GenerateQAContent())
        };

        foreach (var (filename, content) in fineTuneFiles)
        {
            string filePath = Path.Combine(directory, filename);
            File.WriteAllText(filePath, content);
            Console.WriteLine($"  Created: {filePath} ({content.Length:N0} characters)");
        }

        Console.WriteLine();
        Console.WriteLine($"Fine-tuning data generated in: {directory}");
        Console.WriteLine("Use 'finetune' command and specify this directory to fine-tune a model.");
    }

    static string GenerateStoryContent()
    {
        return @"Once upon a time in a small village, there lived a young inventor named Clara. She spent her days tinkering with gears and springs, dreaming of creating something that would change the world.

One morning, Clara discovered a mysterious blueprint hidden in her grandmother's attic. The drawing showed a machine unlike anything she had ever seen. It had wings made of copper and a heart of crystal.

She worked day and night, gathering materials from the forest and the old clocktower. The villagers thought she was mad, but Clara knew better. She could feel the machine calling to her.

When the machine was finally complete, it hummed with energy. Clara climbed aboard and pressed the ignition. The copper wings began to flutter, lifting her into the sky above the village.

From high above, Clara could see the entire kingdom spread out below her. Mountains in the distance, rivers winding through valleys, and cities she had only read about in books.

The villagers looked up in wonder as Clara soared overhead. They cheered and waved, realizing that their quiet neighbor had achieved something extraordinary.

Clara traveled far and wide in her flying machine. She visited distant lands, met fascinating people, and learned that the world was far bigger and more wonderful than she had ever imagined.

Years later, Clara returned to her village. She built a school where she taught others to dream big and build their own inventions. The village became known throughout the land as a place of innovation and wonder.

And so, the young inventor who once tinkered alone in her workshop had sparked a revolution of creativity that would last for generations to come.

In another corner of the world, a fisherman named Marcus cast his nets into the deep blue sea. He had been fishing these waters for forty years, just like his father and grandfather before him.

The sea was calm that morning, reflecting the golden sunrise like a mirror. Marcus hummed an old sailor's song as he worked, the familiar melody carrying across the waves.

Suddenly, his net grew heavy. Much heavier than any catch he had ever pulled in before. Marcus strained against the ropes, his weathered hands gripping tightly.

What emerged from the depths was not a fish, but a chest encrusted with barnacles and seaweed. Marcus's heart raced as he dragged it aboard his small boat.

Inside the chest were ancient coins, jeweled necklaces, and a map drawn on yellowed parchment. The map showed an island that Marcus had never seen on any chart.

He showed the map to the village elder, who grew pale at the sight of it. This was the legendary Island of Echoes, lost to the world for five hundred years.

Marcus gathered a crew of brave sailors and set out to find the island. They sailed for weeks, following the cryptic directions on the ancient map.

They faced storms and sea monsters, mutiny and doubt. But Marcus never wavered, his eyes fixed on the horizon where he knew the island waited.

At last, they found it. The Island of Echoes rose from the mist like a dream made real. Its shores sparkled with gems, and strange birds sang melodies that seemed to tell stories.

What Marcus found on that island would change him forever. But that is a tale for another time.

The forest of Elderwood had stood for a thousand years. Its trees grew so tall that their tops disappeared into the clouds. No one knew what lived at the very heart of the forest.

A young girl named Lily was determined to find out. She packed a small bag with bread and cheese, kissed her mother goodbye, and walked into the shadows of the ancient trees.

The further she went, the stranger the forest became. Flowers glowed with soft blue light. Mushrooms whispered secrets to each other. Small creatures with too many eyes watched from the undergrowth.

Lily was not afraid. Her grandmother had told her stories about Elderwood, stories of magic and wonder. She knew that the forest would protect those who respected it.

After three days of walking, Lily reached the heart of the forest. There, in a clearing bathed in silver moonlight, stood a tree unlike any other.

The tree was made entirely of crystal, its branches reaching up like frozen lightning. At its base sat an ancient creature, half stag and half man, with antlers that held stars.

The creature spoke to Lily in a voice like wind through leaves. It told her the secrets of the forest, the old magic that kept the world in balance.

Lily stayed with the creature for a year and a day, learning everything it had to teach. When she finally returned home, she was no longer just a girl.

She had become the new guardian of Elderwood, chosen to protect the forest and its magic for generations to come.

";
    }

    static string GenerateFactsContent()
    {
        return @"The human brain contains approximately 86 billion neurons. Each neuron can form thousands of connections with other neurons, creating an incredibly complex network.

Water covers about 71 percent of Earth's surface. The oceans hold approximately 96.5 percent of all Earth's water. Only about 2.5 percent of Earth's water is freshwater.

Light travels at a speed of approximately 299,792 kilometers per second in a vacuum. This means light from the Sun takes about 8 minutes and 20 seconds to reach Earth.

The Great Wall of China stretches over 21,000 kilometers. It was built over many centuries by various Chinese dynasties to protect against invasions from the north.

Honey never spoils. Archaeologists have found 3,000-year-old honey in Egyptian tombs that was still perfectly edible. Honey's low moisture content and acidic pH prevent bacteria growth.

The Amazon rainforest produces about 20 percent of the world's oxygen. It is home to an estimated 10 percent of all species on Earth.

A single bolt of lightning can reach temperatures of about 30,000 Kelvin, which is approximately five times hotter than the surface of the Sun.

The deepest point in the ocean is the Challenger Deep in the Mariana Trench, reaching approximately 10,935 meters below sea level.

Octopuses have three hearts and blue blood. Two hearts pump blood to the gills, while the third pumps it to the rest of the body.

The human skeleton is made up of 206 bones in adults. Babies are born with approximately 270 bones, many of which fuse together as they grow.

Mount Everest grows approximately 4 millimeters taller each year due to geological forces pushing the Himalayas upward.

A day on Venus is longer than its year. Venus takes 243 Earth days to rotate on its axis but only 225 Earth days to orbit the Sun.

The shortest war in history lasted 38 to 45 minutes. It occurred between Britain and Zanzibar on August 27, 1896.

Butterflies taste with their feet. They have taste receptors on their feet that help them identify plants for laying eggs.

The Eiffel Tower can grow up to 15 centimeters taller during summer. Heat causes the iron structure to expand.

Bananas are berries, but strawberries are not. Botanically, a berry develops from a single ovary and contains seeds embedded in the flesh.

The inventor of the Pringles can is buried in one. Fredric Baur's ashes were placed in a Pringles can after his death in 2008.

Cows have best friends and become stressed when separated from them. Studies show they have complex social relationships.

The fingerprints of koalas are so similar to humans that they have occasionally confused crime scene investigators.

A group of flamingos is called a flamboyance. They stand on one leg to conserve body heat.

";
    }

    static string GenerateDialogueContent()
    {
        return @"Doctor: Good morning. How are you feeling today?
Patient: Much better, thank you. The pain has subsided significantly.
Doctor: That's excellent news. The treatment seems to be working well.
Patient: When do you think I'll be able to return to work?
Doctor: Let's discuss that after we review your latest test results.

Teacher: Can anyone tell me what causes the seasons?
Student: Is it because Earth gets closer to the Sun in summer?
Teacher: That's a common misconception. Earth's distance from the Sun actually varies very little.
Student: Then what causes it?
Teacher: It's the tilt of Earth's axis. When the Northern Hemisphere is tilted toward the Sun, we experience summer.

Chef: The secret to a perfect risotto is patience.
Apprentice: How long should I stir it?
Chef: Until the rice releases its starch and becomes creamy. Usually about 18 to 20 minutes.
Apprentice: Should I add the stock all at once?
Chef: Never. Add it gradually, one ladle at a time. Let each addition absorb before adding more.

Detective: Where were you on the night of the incident?
Witness: I was at home, watching television.
Detective: Did you see or hear anything unusual?
Witness: Now that you mention it, I did hear a car speeding away around midnight.
Detective: Can you describe the sound of the engine?
Witness: It was loud, like a sports car. Very distinctive.

Astronaut: Houston, we have visual confirmation of the landing site.
Mission Control: Copy that. Begin preparation for descent.
Astronaut: Systems check complete. All green across the board.
Mission Control: You are go for landing. Good luck up there.
Astronaut: Beginning descent sequence now.

Parent: How was school today?
Child: We learned about dinosaurs! Did you know some of them had feathers?
Parent: I did! Scientists have discovered that many dinosaurs were covered in feathers.
Child: I want to be a paleontologist when I grow up.
Parent: That sounds like a wonderful career. You'd get to discover ancient creatures.

Mechanic: I found the problem with your car.
Customer: What was it?
Mechanic: Your timing belt was worn out. It could have snapped at any moment.
Customer: That sounds serious. How much will it cost to fix?
Mechanic: Parts and labor will run about three hundred dollars.
Customer: Can you have it done by Friday?
Mechanic: Absolutely. I'll call you when it's ready.

Librarian: Are you looking for anything in particular today?
Visitor: I'm researching the history of this town for a school project.
Librarian: We have an excellent local history section. Follow me.
Visitor: Do you have any old photographs or maps?
Librarian: Yes, we have archives dating back to the 1800s. You'll need to handle them carefully.

Guide: Welcome to the ancient temple. This structure is over two thousand years old.
Tourist: How did they build something so massive without modern technology?
Guide: They used simple machines like ramps, levers, and pulleys. It took thousands of workers many decades.
Tourist: What was this temple used for?
Guide: It was dedicated to the sun god and served as both a religious center and astronomical observatory.

";
    }

    static string GenerateDescriptionContent()
    {
        return @"The old lighthouse stood at the edge of the rocky cliff, its white paint peeling from years of exposure to salt spray and harsh winds. The tower rose thirty meters into the sky, crowned by a glass enclosure that once held a powerful beacon. Rust streaked down from the iron railings that circled the observation deck. Wild roses grew at its base, their red blooms a stark contrast to the weathered structure. The wooden door hung slightly ajar, creaking with each gust of wind.

The mountain valley stretched out in a tapestry of greens and golds. Pine forests climbed the lower slopes, their dark needles creating patches of deep shadow. Above the tree line, alpine meadows burst with wildflowers in summer, their colors shifting with the seasons. A crystal-clear stream wound through the valley floor, its water so pure you could see every pebble on the bottom. In the distance, snow-capped peaks pierced the clouds, their summits gleaming white against the blue sky.

The ancient library housed thousands of leather-bound volumes on shelves that reached from floor to ceiling. Rolling ladders on brass tracks allowed access to the highest shelves. Dust motes floated in beams of light that streamed through tall arched windows. The smell of old paper and wood polish permeated every corner. Heavy oak tables with green-shaded reading lamps occupied the center of the room, their surfaces worn smooth by generations of scholars.

The bustling marketplace filled three city blocks with vendors selling everything from fresh produce to handcrafted jewelry. Colorful awnings provided shade from the midday sun. The air was thick with the aroma of spices, roasting meat, and fresh bread. Merchants called out their wares in a dozen different languages. Shoppers navigated the narrow aisles between stalls, their arms laden with purchases.

The abandoned factory stood silent, its brick walls stained with decades of industrial grime. Broken windows gaped like empty eye sockets. Conveyor belts sat frozen in place, still loaded with half-finished products. Nature had begun reclaiming the space, with vines creeping through cracks and small trees growing from the collapsed roof. Despite the decay, hints of the building's former grandeur remained in the ornate ironwork and decorative brickwork.

The coral reef teemed with life beneath the turquoise waves. Schools of brightly colored fish darted between coral formations in shades of purple, orange, and pink. Sea anemones waved their tentacles in the gentle current. A sea turtle glided past, ancient and serene. Shafts of sunlight penetrated the water, creating shifting patterns on the sandy bottom.

The medieval castle crowned the hilltop, its stone walls and towers dominating the landscape for miles around. A moat, now dry and overgrown with grass, encircled the outer walls. The main gate, with its iron portcullis, stood open for tourists. Inside, a cobblestone courtyard led to the great hall, where faded tapestries still hung on the walls and suits of armor stood guard at every doorway.

The desert stretched to the horizon, an ocean of golden sand interrupted only by occasional rocky outcrops. The midday heat created shimmering mirages that looked like distant lakes. No plants grew here except for a few hardy shrubs clustered around rare water sources. At night, the temperature plummeted, and the sky blazed with more stars than seemed possible.

";
    }

    static string GenerateTechnicalContent()
    {
        return @"Neural networks are computational systems inspired by biological neural networks in the human brain. They consist of interconnected nodes called neurons organized in layers. The input layer receives data, hidden layers process information, and the output layer produces results.

Backpropagation is the fundamental algorithm for training neural networks. It calculates the gradient of the loss function with respect to each weight by propagating errors backward through the network. This gradient information is then used to update the weights.

Gradient descent is an optimization algorithm used to minimize the loss function. It iteratively adjusts parameters in the direction of steepest descent. Variants include stochastic gradient descent, mini-batch gradient descent, and momentum-based methods.

Attention mechanisms allow neural networks to focus on relevant parts of the input when producing output. Self-attention, used in transformers, enables each position in a sequence to attend to all other positions, capturing dependencies regardless of distance.

Transformers are a neural network architecture that relies entirely on attention mechanisms. They process input sequences in parallel rather than sequentially, enabling more efficient training. The original transformer consists of an encoder and decoder, each containing multiple layers of self-attention and feed-forward networks.

Tokenization is the process of breaking text into smaller units called tokens. These can be words, subwords, or characters. Subword tokenization methods like byte-pair encoding balance vocabulary size with the ability to handle unknown words.

Embeddings are dense vector representations of discrete objects like words or tokens. They capture semantic relationships in continuous space, where similar items are located near each other. Pre-trained embeddings like Word2Vec and GloVe have been widely used in natural language processing.

Loss functions measure the difference between predicted outputs and true labels. Cross-entropy loss is commonly used for classification tasks. Mean squared error is typical for regression. The choice of loss function affects how the model learns.

Regularization techniques prevent overfitting by adding constraints to the learning process. Dropout randomly sets a fraction of activations to zero during training. L1 and L2 regularization add penalty terms to the loss function based on weight magnitudes.

Learning rate determines the step size during optimization. Too high a learning rate causes instability, while too low leads to slow convergence. Learning rate schedulers adjust this value during training, often decreasing it over time.

Batch normalization normalizes the inputs to each layer, reducing internal covariate shift. It allows higher learning rates and provides some regularization. Layer normalization is an alternative that normalizes across features rather than batch samples.

Activation functions introduce non-linearity into neural networks. ReLU (Rectified Linear Unit) outputs zero for negative inputs and the input value for positive inputs. Variants include Leaky ReLU, ELU, and GELU, each with different properties.

";
    }

    static string GenerateQAContent()
    {
        return @"Question: What is machine learning?
Answer: Machine learning is a subset of artificial intelligence that enables systems to learn and improve from experience without being explicitly programmed. It focuses on developing algorithms that can access data and use it to learn for themselves.

Question: How does a neural network learn?
Answer: A neural network learns through a process called training. During training, the network is presented with input data and corresponding correct outputs. It adjusts its internal weights to minimize the difference between its predictions and the actual outputs, using algorithms like backpropagation.

Question: What is the difference between supervised and unsupervised learning?
Answer: Supervised learning uses labeled data where the correct answers are known, training the model to predict outputs for new inputs. Unsupervised learning works with unlabeled data, finding patterns and structures without predetermined correct answers.

Question: What is overfitting?
Answer: Overfitting occurs when a model learns the training data too well, including its noise and random fluctuations. This results in excellent performance on training data but poor generalization to new, unseen data.

Question: How can overfitting be prevented?
Answer: Overfitting can be prevented through techniques like regularization, dropout, early stopping, data augmentation, and cross-validation. Using more training data and simpler models also helps reduce overfitting.

Question: What is a transformer model?
Answer: A transformer is a neural network architecture that uses self-attention mechanisms to process sequential data. Unlike recurrent networks, transformers can process all positions in parallel, making them more efficient for training on large datasets.

Question: What is transfer learning?
Answer: Transfer learning involves taking a model trained on one task and adapting it for a different but related task. This approach leverages knowledge gained from the original task, often requiring less data and training time for the new task.

Question: What is the role of the learning rate?
Answer: The learning rate controls how much the model's weights are adjusted with each update during training. A higher learning rate means larger updates, while a lower rate means smaller, more cautious adjustments.

Question: What is gradient descent?
Answer: Gradient descent is an optimization algorithm that iteratively adjusts model parameters to minimize a loss function. It calculates the gradient of the loss with respect to each parameter and moves in the direction that reduces the loss.

Question: What is an embedding?
Answer: An embedding is a dense vector representation of discrete data like words or categories. It maps items to continuous vector space where similar items are located near each other, capturing semantic relationships.

Question: What is attention in neural networks?
Answer: Attention is a mechanism that allows models to focus on relevant parts of the input when producing output. It assigns different weights to different input elements, enabling the model to prioritize important information.

Question: What is fine-tuning?
Answer: Fine-tuning is the process of taking a pre-trained model and training it further on a specific task or dataset. It adjusts the model's weights to specialize in the new domain while retaining knowledge from pre-training.

";
        }

    static void TestTokenization()
    {
        string? text = Inputty.GetString("Enter text to tokenize:", null, true);
        if (string.IsNullOrWhiteSpace(text))
        {
            Console.WriteLine("Operation cancelled.");
            return;
        }

        ITokenizer tokenizer = _model?.Tokenizer ?? TokenizerFactory.Create(_configuration);

        Console.WriteLine();
        Console.WriteLine($"Tokenizer: {tokenizer.Type}");
        Console.WriteLine($"Vocabulary size: {tokenizer.VocabularySize}");
        Console.WriteLine();

        long[] tokens = tokenizer.Encode(text);
        Console.WriteLine($"Input: \"{text}\"");
        Console.WriteLine($"Token count: {tokens.Length}");
        Console.WriteLine();

        Console.WriteLine("Tokens:");
        for (int i = 0; i < tokens.Length; i++)
        {
            string decoded = tokenizer.DecodeToken(tokens[i]);
            Console.WriteLine($"  [{i}] ID={tokens[i],-5} -> \"{decoded}\"");
        }
        Console.WriteLine();

        string reconstructed = tokenizer.Decode(tokens);
        Console.WriteLine($"Reconstructed: \"{reconstructed}\"");
        Console.WriteLine($"Match: {text == reconstructed}");
        Console.WriteLine();
    }

    static void ShowVocabulary()
    {
        ITokenizer tokenizer = _model?.Tokenizer ?? TokenizerFactory.Create(_configuration);

        Console.WriteLine();
        Console.WriteLine($"Tokenizer: {tokenizer.Type}");
        Console.WriteLine($"Vocabulary size: {tokenizer.VocabularySize}");
        Console.WriteLine();

        Console.WriteLine("Special tokens:");
        Console.WriteLine($"  PAD: {tokenizer.PadToken}");
        Console.WriteLine($"  BOS: {tokenizer.BosToken}");
        Console.WriteLine($"  EOS: {tokenizer.EosToken}");
        Console.WriteLine();

        if (tokenizer is CharacterTokenizer charTok)
        {
            string vocab = charTok.GetVocabulary();
            Console.WriteLine($"Character vocabulary ({vocab.Length} chars):");
            Console.WriteLine($"  {vocab}");
        }
        else if (tokenizer is WordTokenizer wordTok)
        {
            var vocab = wordTok.GetVocabularyList();
            Console.WriteLine($"Word vocabulary (first 50 of {vocab.Count}):");
            for (int i = 0; i < Math.Min(50, vocab.Count); i++)
            {
                Console.WriteLine($"  [{i + 4}] {vocab[i]}");
            }
        }
        else if (tokenizer is BpeTokenizer bpeTok)
        {
            var vocab = bpeTok.GetVocabularyList();
            Console.WriteLine($"BPE vocabulary (first 50 of {vocab.Count}):");
            for (int i = 0; i < Math.Min(50, vocab.Count); i++)
            {
                Console.WriteLine($"  [{i}] {vocab[i]}");
            }
        }
        else
        {
            Console.WriteLine("Byte tokenizer: 256 byte values + 3 special tokens");
        }

        Console.WriteLine();
    }

    static void SelectDevice()
    {
        Console.WriteLine();
        Console.WriteLine("Select device:");
        Console.WriteLine("  1. Auto (GPU if available, fallback to CPU)");
        Console.WriteLine("  2. CUDA (GPU required)");
        Console.WriteLine("  3. CPU");
        Console.WriteLine();
        Console.Write("Choice [1]: ");

        string? choice = Console.ReadLine();
        var pref = choice switch
        {
            "2" => DeviceManager.DevicePreference.Cuda,
            "3" => DeviceManager.DevicePreference.Cpu,
            _ => DeviceManager.DevicePreference.Auto
        };

        _configuration.DevicePreference = pref;

        // Reset and reinitialize device manager
        DeviceManager.Reset();
        try
        {
            DeviceManager.Initialize(pref);
            Console.WriteLine();
            Console.WriteLine($"Device set to: {DeviceManager.DeviceDescription}");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error initializing device: {ex.Message}");
            Console.WriteLine("Falling back to CPU...");
            DeviceManager.Reset();
            DeviceManager.Initialize(DeviceManager.DevicePreference.Cpu);
            Console.WriteLine($"Device set to: {DeviceManager.DeviceDescription}");
        }
        Console.WriteLine();
    }

    static void ShowDeviceInfo()
    {
        Console.WriteLine();
        DeviceManager.PrintDeviceInfo();
        Console.WriteLine();
    }

    static StructuredTrainingOptions GetStructuredTrainingOptions()
    {
        string? split = Inputty.GetString("JSONL split (train/val/test, empty for all):", "train", true);
        if (string.IsNullOrWhiteSpace(split))
        {
            split = null;
        }

        bool includeMetadata = Inputty.GetBoolean("Include metadata?", true);
        bool includeFeatures = Inputty.GetBoolean("Include features?", false);
        bool includeAnnotations = Inputty.GetBoolean("Include annotations?", false);

        return new StructuredTrainingOptions
        {
            Split = split,
            IncludeMetadata = includeMetadata,
            IncludeFeatures = includeFeatures,
            IncludeAnnotations = includeAnnotations
        };
    }
    }
}
