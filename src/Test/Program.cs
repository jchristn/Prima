namespace Test
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using GetSomeInput;
    using Prima.Cli;
    using Prima.Core;

    class Program
    {
    static bool _runForever = true;
    static bool _debug = false;
    static LanguageModel? _model = null;
    static string? _modelPath = null;
    static ModelConfiguration _configuration = new ModelConfiguration();

    // Command name, aliases, usage, description, grouped for the help menu.
    static readonly (string Group, string Usage, string Description)[] Commands =
    {
        ("General", "?", "Show this help (also: help, h)"),
        ("General", "q", "Quit (also: quit, exit)"),
        ("General", "cls", "Clear the screen (also: clear)"),
        ("General", "debug", "Toggle stack traces on errors"),
        ("Configuration", "config", "Show the model configuration used by 'train'"),
        ("Configuration", "config <key>=<value>", "Set a value, e.g. config epochs=5\nkeys: name, epochs, context, embedding, heads, layers, ff-dim, batch,\nlearning-rate, dropout, tokenizer, device"),
        ("Model", "status", "Show what is loaded"),
        ("Model", "train", "Train a new model from a folder of text files"),
        ("Model", "finetune", "Fine-tune the loaded model on more data"),
        ("Model", "load", "Load a saved model (.bin + .json)"),
        ("Model", "save", "Save the current model"),
        ("Model", "reset", "Unload the model and restore default configuration"),
        ("Generation", "prompt", "Enter a prompt and stream the continuation"),
        ("Generation", "prompt <text>", "Stream a continuation of <text>"),
        ("Generation", "generate", "Generate with custom length, temperature and streaming"),
        ("Sample data", "gendata", "Write sample training text files to a folder"),
        ("Sample data", "genfinetune", "Write sample fine-tuning text files to a folder"),
        ("Tokenizer", "tokenize", "Show how text is split into tokens"),
        ("Tokenizer", "vocab", "Show tokenizer vocabulary details"),
        ("Hardware", "device", "Choose auto, GPU or CPU"),
        ("Hardware", "deviceinfo", "Show hardware detection details"),
    };

    static readonly string[] CommandWords =
    {
        "?", "help", "h", "q", "quit", "exit", "cls", "clear", "debug", "config", "status", "train", "finetune",
        "load", "save", "reset", "prompt", "generate", "gendata", "genfinetune", "tokenize", "vocab", "device", "deviceinfo",
    };

    static Task Main(string[] args)
    {
        return MainAsync(args, CancellationToken.None);
    }

    static async Task MainAsync(string[] args, CancellationToken token = default)
    {
        Ui.Initialize(args);

        Console.CancelKeyPress += (sender, e) =>
        {
            // Don't cancel - let the process terminate
            Ui.ClearLive();
            Console.WriteLine();
            Cleanup();
            Environment.Exit(0);
        };

        Ui.Banner("Interactive Console", "train, fine-tune and prompt models step by step");

        // Initialize and display device information
        DeviceManager.Initialize(_configuration.DevicePreference);
        using (GpuMonitor monitor = new GpuMonitor())
        {
            PrimaCli.PrintHardware(monitor);
        }

        Ui.Line($"Type {Ui.Green("?")} for commands, {Ui.Green("q")} to quit.");
        Ui.Line();

        while (_runForever)
        {
            Console.Write($"{Ui.Accent("prima")}{Ui.Dim(">")} ");
            string? userInput = Console.ReadLine();

            if (userInput == null) break; // End of input (Ctrl-D / closed stdin)
            if (!_runForever) break;
            userInput = userInput.Trim();
            if (string.IsNullOrWhiteSpace(userInput)) continue;

            try
            {
                if (userInput.Equals("?") || userInput.Equals("help") || userInput.Equals("h")) Menu();
                else if (userInput.Equals("q") || userInput.Equals("quit") || userInput.Equals("exit")) _runForever = false;
                else if (userInput.Equals("cls") || userInput.Equals("clear")) Console.Clear();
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
                else UnknownCommand(userInput);
            }
            catch (Exception ex)
            {
                Ui.ClearLive();
                Ui.Error(ex.Message, _debug ? null : "Type 'debug' to show stack traces.");
                if (_debug)
                {
                    Console.Error.WriteLine(ex.StackTrace);
                }
            }
        }

        // Cleanup on exit
        Cleanup();
    }

    static void UnknownCommand(string input)
    {
        string word = input.Split(' ')[0];
        string? suggestion = CommandWords
            .Select(c => (Command: c, Score: Distance(word, c)))
            .Where(x => x.Score <= 2)
            .OrderBy(x => x.Score)
            .Select(x => x.Command)
            .FirstOrDefault();
        Ui.Error(
            $"Unknown command '{word}'.",
            suggestion != null ? $"Did you mean '{suggestion}'? Type ? for all commands." : "Type ? for all commands.");
    }

    static int Distance(string a, string b)
    {
        int[,] d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
        return d[a.Length, b.Length];
    }

    static void Menu()
    {
        int width = Commands.Max(c => c.Usage.Length);
        Ui.Line();
        foreach (IGrouping<string, (string Group, string Usage, string Description)> group in Commands.GroupBy(c => c.Group))
        {
            Ui.Section(group.Key);
            foreach ((string _, string usage, string description) in group)
            {
                string extra = usage == "debug" ? Ui.Dim($" [currently {(_debug ? "on" : "off")}]") : string.Empty;
                string[] lines = description.Split('\n');
                Ui.Line($"  {Ui.Green(usage.PadRight(width))}  {lines[0]}{extra}");
                foreach (string more in lines.Skip(1))
                {
                    Ui.Line($"  {new string(' ', width)}  {Ui.Dim(more)}");
                }
            }

            Ui.Line();
        }
    }

    static void ToggleDebug()
    {
        _debug = !_debug;
        Ui.Success($"Debug mode {(_debug ? "on" : "off")}");
    }

    static void ShowConfiguration()
    {
        Ui.Line();
        Ui.Block("Model configuration", new List<(string, string)>
        {
            ("Name", _configuration.ModelName),
            ("Epochs", _configuration.Epochs.ToString()),
            ("Context size", _configuration.ContextSize.ToString()),
            ("Embedding dim", _configuration.EmbeddingDimension.ToString()),
            ("Heads", _configuration.NumberOfHeads.ToString()),
            ("Layers", _configuration.NumberOfLayers.ToString()),
            ("Feed-forward dim", _configuration.FeedForwardDimension.ToString()),
            ("Batch size", _configuration.BatchSize.ToString()),
            ("Learning rate", _configuration.LearningRate.ToString()),
            ("Dropout rate", _configuration.DropoutRate.ToString()),
            ("Tokenizer", _configuration.TokenizerType.ToString()),
            ("Device", DevicePreferenceLabel(_configuration.DevicePreference)),
        });
    }

    static string DevicePreferenceLabel(DeviceManager.DevicePreference preference) => preference switch
    {
        DeviceManager.DevicePreference.Gpu => "GPU (required)",
        DeviceManager.DevicePreference.Cuda => "NVIDIA CUDA (required)",
        DeviceManager.DevicePreference.Mps => "Apple Metal (required)",
        DeviceManager.DevicePreference.Cpu => "CPU",
        _ => "Auto (GPU when available)",
    };

    static void Set(string label, object value) => Ui.Success($"{label} set to {value}");

    static void Invalid(string key, string expected) => Ui.Error($"Invalid value for {key}.", $"Expected {expected}.");

    static void SetConfiguration(string input)
    {
        string[] parts = input.Split('=', 2);
        if (parts.Length != 2)
        {
            Ui.Error("Missing '='.", "Usage: config <key>=<value>, e.g. config epochs=5");
            return;
        }

        string key = parts[0].Trim().ToLower();
        string value = parts[1].Trim();

        switch (key)
        {
            case "name":
                _configuration.ModelName = value;
                Set("Model name", value);
                break;
            case "epochs":
                if (int.TryParse(value, out int epochs)) { _configuration.Epochs = epochs; Set("Epochs", epochs); }
                else Invalid("epochs", "a whole number");
                break;
            case "context":
                if (int.TryParse(value, out int context)) { _configuration.ContextSize = context; Set("Context size", context); }
                else Invalid("context", "a whole number");
                break;
            case "embedding":
                if (int.TryParse(value, out int embedding)) { _configuration.EmbeddingDimension = embedding; Set("Embedding dimension", embedding); }
                else Invalid("embedding", "a whole number");
                break;
            case "heads":
                if (int.TryParse(value, out int heads)) { _configuration.NumberOfHeads = heads; Set("Number of heads", heads); }
                else Invalid("heads", "a whole number");
                break;
            case "layers":
                if (int.TryParse(value, out int layers)) { _configuration.NumberOfLayers = layers; Set("Number of layers", layers); }
                else Invalid("layers", "a whole number");
                break;
            case "ff-dim":
                if (int.TryParse(value, out int ffDim)) { _configuration.FeedForwardDimension = ffDim; Set("Feed-forward dimension", ffDim); }
                else Invalid("ff-dim", "a whole number");
                break;
            case "batch":
                if (int.TryParse(value, out int batch)) { _configuration.BatchSize = batch; Set("Batch size", batch); }
                else Invalid("batch", "a whole number");
                break;
            case "learning-rate":
                if (float.TryParse(value, out float lr)) { _configuration.LearningRate = lr; Set("Learning rate", lr); }
                else Invalid("learning-rate", "a number such as 0.001");
                break;
            case "dropout":
                if (float.TryParse(value, out float dropout)) { _configuration.DropoutRate = dropout; Set("Dropout rate", dropout); }
                else Invalid("dropout", "a number between 0 and 1");
                break;
            case "tokenizer":
                if (Enum.TryParse<TokenizerType>(value, true, out var tokType)) { _configuration.TokenizerType = tokType; Set("Tokenizer", tokType); }
                else Invalid("tokenizer", "one of Byte, Character, Word, Bpe");
                break;
            case "device":
                if (value.Equals("metal", StringComparison.OrdinalIgnoreCase)) value = "Mps";
                if (Enum.TryParse<DeviceManager.DevicePreference>(value, true, out var devPref))
                {
                    _configuration.DevicePreference = devPref;
                    Set("Device preference", DevicePreferenceLabel(devPref));
                }
                else Invalid("device", "one of Auto, Gpu (any GPU), Cuda, Mps (or Metal), Cpu");
                break;
            default:
                Ui.Error(
                    $"Unknown configuration key '{key}'.",
                    "Valid keys: name, epochs, context, embedding, heads, layers, ff-dim, batch, learning-rate, dropout, tokenizer, device");
                break;
        }
    }

    static void ShowStatus()
    {
        Ui.Line();
        List<(string, string)> rows = new List<(string, string)>
        {
            ("Model loaded", _model != null ? Ui.Green("yes") : Ui.Dim("no")),
            ("Initialized", _model?.IsInitialized ?? false ? Ui.Green("yes") : Ui.Dim("no")),
            ("Model path", _modelPath ?? Ui.Dim("(none)")),
        };
        if (_model != null)
        {
            rows.Add(("Model name", _model.Configuration.ModelName));
            rows.Add(("Vocabulary size", _model.Configuration.VocabularySize.ToString("N0")));
        }

        (string deviceName, string? reason) = PrimaCli.SplitDeviceDescription();
        rows.Add(("Device", deviceName + (reason != null ? Ui.Dim($"  ({reason})") : string.Empty)));
        Ui.Block("Status", rows);
    }

    static void RequireModel()
    {
        if (_model == null || !_model.IsInitialized)
        {
            throw new InvalidOperationException("No model loaded. Use 'load' or 'train' first.");
        }
    }

    /// <summary>Float to double without binary noise (0.001f shows as 0.001, not 0.0010000000474974513).</summary>
    static double Tidy(float value) => double.Parse(value.ToString("R", System.Globalization.CultureInfo.InvariantCulture), System.Globalization.CultureInfo.InvariantCulture);

    static void Cancelled() => Ui.Line(Ui.Dim("Cancelled."));

    static TrainingProgress RunTraining(LanguageModel model, string dataDirectory, StructuredTrainingOptions? structuredOptions)
    {
        TrainingProgress progress = new TrainingProgress(model.Configuration.BatchSize, model.Configuration.ContextSize, model.Configuration.Epochs, null, null);
        try
        {
            if (structuredOptions != null)
            {
                model.Train(new StructuredDataLoader(dataDirectory), structuredOptions, progress.Handle);
            }
            else
            {
                model.Train(new TextDataLoader(dataDirectory), progress.Handle);
            }
        }
        finally
        {
            progress.Finish();
        }

        Ui.Line();
        Ui.Success($"Done in {Ui.Duration(progress.Elapsed)}");
        return progress;
    }

    static async Task TrainModel(CancellationToken token)
    {
        string? dataDirectory = Inputty.GetString("Training data directory:", null, true);
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            Cancelled();
            return;
        }

        if (!Directory.Exists(dataDirectory))
        {
            Ui.Error($"Directory not found: {dataDirectory}", "Use 'gendata' to create sample training data.");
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
            Ui.Step($"Creating directory {outputDir}");
            Directory.CreateDirectory(outputDir);
        }

        // Get training parameters
        int epochs = Inputty.GetInteger("Number of epochs:", _configuration.Epochs, true, true);
        _configuration.Epochs = epochs;

        float learningRate = (float)Inputty.GetDouble("Learning rate:", Tidy(_configuration.LearningRate), true, true);
        _configuration.LearningRate = learningRate;

        // Dispose existing model if any
        _model?.Dispose();
        _model = null;
        _modelPath = null;

        Ui.Line();
        Ui.Section($"Training {_configuration.ModelName}");
        Ui.KeyValues(new List<(string, string)>
        {
            ("Shape", PrimaCli.ModelShape(_configuration)),
            ("Training", $"{epochs} epoch{(epochs == 1 ? string.Empty : "s")} {Ui.Dot} learning rate {learningRate:G} {Ui.Dot} batch {_configuration.BatchSize}"),
        });

        _model = new LanguageModel(_configuration);
        TrainingProgress progress = RunTraining(_model, dataDirectory, structuredOptions);

        _model.Save(outputPath);
        string metadataPath = Path.ChangeExtension(outputPath, ".json");
        ModelSerializer.SaveMetadata(_model, metadataPath);
        _modelPath = outputPath;

        Ui.KeyValues(new List<(string, string)>
        {
            ("Loss", PrimaCli.LossSummary(progress.EpochLosses)),
            ("Model", PrimaCli.FileWithSize(outputPath)),
            ("Metadata", metadataPath),
        });
        Ui.Line();

        await Task.CompletedTask;
    }

    static async Task FineTuneModel(CancellationToken token)
    {
        if (_model == null)
        {
            Ui.Error("No model loaded.", "Use 'load' or 'train' first.");
            return;
        }

        string? dataDirectory = Inputty.GetString("Fine-tuning data directory:", null, true);
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            Cancelled();
            return;
        }

        if (!Directory.Exists(dataDirectory))
        {
            Ui.Error($"Directory not found: {dataDirectory}", "Use 'genfinetune' to create sample fine-tuning data.");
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
        float learningRate = (float)Inputty.GetDouble("Learning rate:", Tidy(defaultLearningRate), true, true);

        // Update configuration for fine-tuning
        _model.Configuration.Epochs = epochs;
        _model.Configuration.LearningRate = learningRate;

        Ui.Line();
        Ui.Section($"Fine-tuning {_model.Configuration.ModelName}");
        Ui.KeyValues(new List<(string, string)>
        {
            ("Training", $"{epochs} epoch{(epochs == 1 ? string.Empty : "s")} {Ui.Dot} learning rate {learningRate:G}"),
        });

        TrainingProgress progress = RunTraining(_model, dataDirectory, structuredOptions);
        Ui.KeyValues(new List<(string, string)> { ("Loss", PrimaCli.LossSummary(progress.EpochLosses)) });
        Ui.Line(Ui.Dim("Use 'save' to write the fine-tuned model to disk."));
        Ui.Line();

        await Task.CompletedTask;
    }

    static void LoadModel()
    {
        string? modelPath = Inputty.GetString("Model file path (.bin):", null, true);
        if (string.IsNullOrWhiteSpace(modelPath))
        {
            Cancelled();
            return;
        }

        if (!File.Exists(modelPath))
        {
            Ui.Error($"Model file not found: {modelPath}", "Use 'train' to create one, or check the path.");
            return;
        }

        string metadataPath = Path.ChangeExtension(modelPath, ".json");
        if (!File.Exists(metadataPath))
        {
            Ui.Error($"Model metadata not found: {metadataPath}", "Prima saves <name>.json next to <name>.bin; both are needed.");
            return;
        }

        // Dispose existing model if any
        _model?.Dispose();
        _model = null;

        ModelMetadata metadata = ModelSerializer.LoadMetadata(metadataPath);

        _model = ModelSerializer.CreateModelFromMetadata(metadata);
        _configuration = metadata.Configuration;
        _model.Load(modelPath);
        _modelPath = modelPath;

        Ui.Success("Model loaded");
        Ui.KeyValues(new List<(string, string)>
        {
            ("Name", $"{metadata.Configuration.ModelName} {Ui.Dim("(" + metadata.Architecture + ")")}"),
            ("Shape", PrimaCli.ModelShape(metadata.Configuration)),
            ("File", PrimaCli.FileWithSize(modelPath)),
        });
        Ui.Line();
    }

    static void SaveModel()
    {
        if (_model == null)
        {
            Ui.Error("No model to save.", "Use 'train' or 'load' first.");
            return;
        }

        string? defaultPath = _modelPath ?? $"./{_configuration.ModelName}.bin";
        string? savePath = Inputty.GetString("Save path:", defaultPath, true);
        if (string.IsNullOrWhiteSpace(savePath))
        {
            savePath = defaultPath;
        }

        _model.Save(savePath);
        string metadataPath = Path.ChangeExtension(savePath, ".json");
        ModelSerializer.SaveMetadata(_model, metadataPath);
        _modelPath = savePath;

        Ui.Success("Model saved");
        Ui.KeyValues(new List<(string, string)>
        {
            ("Model", PrimaCli.FileWithSize(savePath)),
            ("Metadata", metadataPath),
        });
        Ui.Line();
    }

    static async Task SendPrompt(CancellationToken token)
    {
        RequireModel();

        string? prompt = Inputty.GetString("Enter prompt:", null, true);
        if (string.IsNullOrWhiteSpace(prompt))
        {
            Cancelled();
            return;
        }

        await SendPromptDirect(prompt, token);
    }

    static async Task SendPromptDirect(string prompt, CancellationToken token)
    {
        RequireModel();

        Console.WriteLine();
        Console.Write(Ui.Dim(prompt));

        // Use streaming generation
        _model!.GenerateWithCallback(prompt, s => Console.Write(s), maxLength: 1024, temperature: 0.8f);

        Console.WriteLine();
        Console.WriteLine();

        await Task.CompletedTask;
    }

    static async Task GenerateText(CancellationToken token)
    {
        RequireModel();

        string? prompt = Inputty.GetString("Enter prompt:", null, true);
        if (string.IsNullOrWhiteSpace(prompt))
        {
            Cancelled();
            return;
        }

        int maxLength = Inputty.GetInteger("Max tokens:", 1024, true, true);
        float temperature = (float)Inputty.GetDouble("Temperature:", 0.8, true, true);
        bool streaming = Inputty.GetBoolean("Stream output?", false);

        Console.WriteLine();

        if (streaming)
        {
            Console.Write(Ui.Dim(prompt));
            _model!.GenerateWithCallback(prompt, s => Console.Write(s), maxLength, temperature);
            Console.WriteLine();
        }
        else
        {
            Ui.Live($"{Ui.Dim(Ui.Arrow)} Generating up to {maxLength} tokens at temperature {temperature}");
            string result = _model!.Generate(prompt, maxLength, temperature);
            Ui.ClearLive();
            Ui.Section("Response");
            Ui.Line(result.StartsWith(prompt, StringComparison.Ordinal) ? Ui.Dim(prompt) + result.Substring(prompt.Length) : result);
        }

        Console.WriteLine();

        await Task.CompletedTask;
    }

    static void ResetModel()
    {
        if (_model == null)
        {
            Ui.Line(Ui.Dim("No model loaded; nothing to reset."));
            return;
        }

        _model.Dispose();
        _model = null;
        _modelPath = null;
        _configuration = new ModelConfiguration();
        Ui.Success("Model unloaded; configuration restored to defaults");
    }

    static void Cleanup()
    {
        _model?.Dispose();
        Ui.Line(Ui.Dim("Goodbye!"));
    }

    static void WriteSampleFiles(string prompt, IReadOnlyDictionary<string, string> files, string nextCommand)
    {
        string? directory = Inputty.GetString(prompt, null, true);
        if (string.IsNullOrWhiteSpace(directory))
        {
            Cancelled();
            return;
        }

        if (!Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        foreach ((string filename, string content) in files)
        {
            string filePath = Path.Combine(directory, filename);
            File.WriteAllText(filePath, content);
            Ui.Line($"  {Ui.Green(Ui.Check)} {filePath} {Ui.Dim($"({content.Length:N0} characters)")}");
        }

        Ui.Line();
        Ui.Line($"Next: run {Ui.Green(nextCommand)} and enter {Ui.Bold(directory)} as the data directory.");
        Ui.Line();
    }

    static void GenerateTrainingData()
    {
        WriteSampleFiles(
            "Output directory for training data:",
            SampleData.TrainingFiles,
            "train");
    }

    static void GenerateFineTuningData()
    {
        WriteSampleFiles(
            "Output directory for fine-tuning data:",
            SampleData.FineTuningFiles,
            "finetune");
    }

    static void TestTokenization()
    {
        string? text = Inputty.GetString("Enter text to tokenize:", null, true);
        if (string.IsNullOrWhiteSpace(text))
        {
            Cancelled();
            return;
        }

        ITokenizer tokenizer = _model?.Tokenizer ?? TokenizerFactory.Create(_configuration);
        long[] tokens = tokenizer.Encode(text);
        string reconstructed = tokenizer.Decode(tokens);

        Ui.Line();
        Ui.KeyValues(new List<(string, string)>
        {
            ("Tokenizer", $"{tokenizer.Type} {Ui.Dot} {tokenizer.VocabularySize:N0} tokens"),
            ("Input", $"\"{text}\""),
            ("Token count", tokens.Length.ToString("N0")),
        });
        Ui.Line();

        Ui.Section("Tokens");
        int indexWidth = (tokens.Length - 1).ToString().Length;
        int idWidth = tokens.Length == 0 ? 1 : tokens.Max(t => t.ToString().Length);
        for (int i = 0; i < tokens.Length; i++)
        {
            string decoded = tokenizer.DecodeToken(tokens[i]).Replace("\n", "\\n").Replace("\r", "\\r").Replace("\t", "\\t");
            Ui.Line($"  {Ui.Dim("[" + i.ToString().PadLeft(indexWidth) + "]")} {tokens[i].ToString().PadLeft(idWidth)} {Ui.Dim(Ui.Arrow)} \"{decoded}\"");
        }

        Ui.Line();
        bool match = text == reconstructed;
        Ui.KeyValues(new List<(string, string)>
        {
            ("Reconstructed", $"\"{reconstructed}\""),
            ("Round trip", match ? Ui.Green(Ui.Check + " exact match") : Ui.Yellow("differs from input")),
        });
        Ui.Line();
    }

    static void ShowVocabulary()
    {
        ITokenizer tokenizer = _model?.Tokenizer ?? TokenizerFactory.Create(_configuration);

        Ui.Line();
        Ui.Block("Tokenizer", new List<(string, string)>
        {
            ("Type", tokenizer.Type.ToString()),
            ("Vocabulary size", tokenizer.VocabularySize.ToString("N0")),
            ("Special tokens", $"PAD {tokenizer.PadToken} {Ui.Dot} BOS {tokenizer.BosToken} {Ui.Dot} EOS {tokenizer.EosToken}"),
        });

        if (tokenizer is CharacterTokenizer charTok)
        {
            string vocab = charTok.GetVocabulary();
            Ui.Section($"Character vocabulary ({vocab.Length} chars)");
            Ui.Line($"  {vocab}");
        }
        else if (tokenizer is WordTokenizer wordTok)
        {
            var vocab = wordTok.GetVocabularyList();
            Ui.Section($"Word vocabulary (first {Math.Min(50, vocab.Count)} of {vocab.Count:N0})");
            for (int i = 0; i < Math.Min(50, vocab.Count); i++)
            {
                Ui.Line($"  {Ui.Dim($"[{i + 4}]")} {vocab[i]}");
            }
        }
        else if (tokenizer is BpeTokenizer bpeTok)
        {
            var vocab = bpeTok.GetVocabularyList();
            Ui.Section($"BPE vocabulary (first {Math.Min(50, vocab.Count)} of {vocab.Count:N0})");
            for (int i = 0; i < Math.Min(50, vocab.Count); i++)
            {
                Ui.Line($"  {Ui.Dim($"[{i}]")} {vocab[i]}");
            }
        }
        else
        {
            Ui.Line(Ui.Dim("  Byte tokenizer: 256 byte values + 3 special tokens"));
        }

        Ui.Line();
    }

    static void SelectDevice()
    {
        Ui.Line();
        Ui.Section("Select device");
        Ui.Line($"  {Ui.Green("1")}  Auto {Ui.Dim("(use a GPU when available: NVIDIA CUDA, then Apple Metal; otherwise the CPU)")}");
        Ui.Line($"  {Ui.Green("2")}  GPU {Ui.Dim("(fail if no supported GPU is found)")}");
        Ui.Line($"  {Ui.Green("3")}  CPU");
        Ui.Line();
        Console.Write($"Choice {Ui.Dim("[1]")}: ");

        string? choice = Console.ReadLine();
        var pref = choice?.Trim() switch
        {
            "2" => DeviceManager.DevicePreference.Gpu,
            "3" => DeviceManager.DevicePreference.Cpu,
            _ => DeviceManager.DevicePreference.Auto
        };

        _configuration.DevicePreference = pref;

        // Reset and reinitialize device manager
        DeviceManager.Reset();
        try
        {
            DeviceManager.Initialize(pref);
            Ui.Success($"Device set to {PrimaCli.SplitDeviceDescription().Name}");
        }
        catch (Exception ex)
        {
            Ui.Warning($"Could not initialize the GPU: {ex.Message}", "Falling back to the CPU.");
            DeviceManager.Reset();
            DeviceManager.Initialize(DeviceManager.DevicePreference.Cpu);
            Ui.Success($"Device set to {DeviceManager.DeviceDescription}");
        }
        Ui.Line();
    }

    static void ShowDeviceInfo()
    {
        Ui.Line();
        using (GpuMonitor monitor = new GpuMonitor())
        {
            PrimaCli.PrintHardware(monitor, detailed: true);
        }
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
