namespace Prima.Training
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using Prima.Cli;
    using Prima.Core;

    /// <summary>
    /// Console application for training transformer language models.
    /// </summary>
    public class Program
    {
        private const string Tool = "Prima.Training";

        /// <summary>
        /// Entry point for the training application.
        /// </summary>
        /// <param name="args">Command line arguments.</param>
        public static int Main(string[] args)
        {
            return PrimaCli.Run(args, BuildSpec(), Execute);
        }

        private static CliSpec BuildSpec()
        {
            ModelConfiguration d = new ModelConfiguration();
            CliSpec spec = new CliSpec(Tool, "Training", "train a small GPT-style language model from your text files");
            spec.UsageLines.Add($"{Tool} <model-name> <input-dir> <output-path> [options]");
            spec.UsageLines.Add($"{Tool} --device-info [--device=<type>]");
            spec.Positionals.Add(("model-name", "Name stored with the model, e.g. MyGPT"));
            spec.Positionals.Add(("input-dir", "Folder of .txt and .md files to learn from (or .jsonl with --jsonl), or a single file"));
            spec.Positionals.Add(("output-path", "Where to write the model, e.g. ./models/mygpt.bin (metadata goes to .json beside it)"));

            spec.Add(Groups.Model, "--context|--context-size", "n", "Tokens the model sees at once", d.ContextSize.ToString());
            spec.Add(Groups.Model, "--embedding|--embedding-dim", "n", "Embedding width; must be divisible by --heads", d.EmbeddingDimension.ToString());
            spec.Add(Groups.Model, "--heads", "n", "Attention heads per layer", d.NumberOfHeads.ToString());
            spec.Add(Groups.Model, "--layers", "n", "Transformer layers", d.NumberOfLayers.ToString());
            spec.Add(Groups.Model, "--ff-dim", "n", "Feed-forward width", d.FeedForwardDimension.ToString());
            spec.Add(Groups.Model, "--dropout", "f", "Dropout rate, 0 to 1", "0.1");

            spec.Add(Groups.Tokenizer, "--tokenizer", "type", "How text is split into tokens: byte, character (alias char), word or bpe", "byte", new[] { "byte", "character", "char", "word", "bpe" });
            spec.Add(Groups.Tokenizer, "--vocab", "path", "Vocabulary file (word and bpe); without it the vocabulary is learned from the training data");
            spec.Add(Groups.Tokenizer, "--merges", "path", "Merges file (bpe); goes with --vocab");
            spec.Add(Groups.Tokenizer, "--charset", "set", "Character tokenizer set: ascii, extended, or a literal list of characters; without it the characters are learned from the training data");
            spec.Add(Groups.Tokenizer, "--vocab-size", "n", "Largest vocabulary to learn (word and bpe)", $"{TokenizerBuildOptions.DefaultWordVocabularySize} word, {TokenizerBuildOptions.DefaultBpeVocabularySize} bpe");

            PrimaCli.AddTrainingLoopOptions(spec, d.Epochs.ToString(), d.BatchSize.ToString(), "0.001");
            PrimaCli.AddResumeOption(spec);
            PrimaCli.AddJsonlOptions(spec);
            spec.AddCommonOptions("training");
            PrimaCli.AddTrainingSafetyOptions(spec);

            spec.Examples.Add(("Train a small model for 20 epochs", $"{Tool} MyGPT ./data ./models/mygpt.bin --epochs=20 --layers=6"));
            spec.Examples.Add(("Quick test run on the CPU with a tiny model", $"{Tool} Tiny ./data ./models/tiny.bin --epochs=1 --layers=2 --embedding=64 --context=64 --device=cpu"));
            spec.Examples.Add(("Gentle on a consumer GPU", $"{Tool} MyGPT ./data ./models/mygpt.bin --safety-mode=conservative --eco-mode"));
            spec.Notes.Add("Options accept --name=value or --name value. Press Ctrl-C once to stop and save (continue later with --resume), twice to quit.");
            return spec;
        }

        private static IEnumerable<string> ReadTexts(TrainingDataSource data, bool useJsonl, StructuredTrainingOptions jsonlOptions)
        {
            if (useJsonl)
            {
                StructuredDataLoader loader = data.CreateStructuredLoader();
                return loader.EnumerateRecords(jsonlOptions.Split).Select(record => loader.BuildTrainingText(record, jsonlOptions));
            }

            return data.CreateTextLoader().EnumerateFiles().Select(file => file.Content);
        }

        private static int Execute(ParsedArgs args)
        {
            args.RequirePositionals();
            string modelName = args.Positionals[0];
            string inputDirectory = args.Positionals[1];
            string outputPath = args.Positionals[2];
            bool useJsonl = args.Has("--jsonl");

            ModelConfiguration configuration = new ModelConfiguration { ModelName = modelName };
            configuration.Epochs = args.GetInt("--epochs", 1) ?? configuration.Epochs;
            configuration.ContextSize = args.GetInt("--context", 1) ?? configuration.ContextSize;
            configuration.EmbeddingDimension = args.GetInt("--embedding", 1) ?? configuration.EmbeddingDimension;
            configuration.NumberOfHeads = args.GetInt("--heads", 1) ?? configuration.NumberOfHeads;
            configuration.NumberOfLayers = args.GetInt("--layers", 1) ?? configuration.NumberOfLayers;
            configuration.FeedForwardDimension = args.GetInt("--ff-dim", 1) ?? configuration.FeedForwardDimension;
            configuration.BatchSize = args.GetInt("--batch", 1) ?? configuration.BatchSize;
            configuration.LearningRate = args.GetFloat("--learning-rate", 0, exclusiveMin: true) ?? configuration.LearningRate;
            configuration.DropoutRate = args.GetFloat("--dropout", 0, 1) ?? configuration.DropoutRate;
            configuration.TokenizerVocabularyPath = args.Get("--vocab") ?? configuration.TokenizerVocabularyPath;
            configuration.TokenizerMergesPath = args.Get("--merges") ?? configuration.TokenizerMergesPath;
            configuration.CharacterSet = args.Get("--charset") ?? configuration.CharacterSet;
            configuration.DevicePreference = PrimaCli.ParseDevice(args);
            configuration.UseStreamingBatches = args.Has("--streaming");
            configuration.SlidingWindowOverlap = args.GetInt("--overlap", 0) ?? configuration.SlidingWindowOverlap;
            if (args.Has("--tokenizer"))
            {
                configuration.TokenizerType = args.GetChoice("--tokenizer", "byte") switch
                {
                    "character" or "char" => TokenizerType.Character,
                    "word" => TokenizerType.Word,
                    "bpe" => TokenizerType.Bpe,
                    _ => TokenizerType.Byte,
                };
            }

            PrimaCli.ApplyTrainingSafetyOptions(args, configuration);
            int progressIntervalMs = args.GetInt("--progress-interval-ms", 0) ?? 1000;
            bool acceptRisk = args.Has("--i-accept-the-risk");

            if (configuration.EmbeddingDimension % configuration.NumberOfHeads != 0)
            {
                throw new CliException(
                    ExitCodes.Usage,
                    $"--embedding ({configuration.EmbeddingDimension}) must be divisible by --heads ({configuration.NumberOfHeads}).",
                    "For example --embedding=128 --heads=4, or --embedding=96 --heads=6.");
            }

            int vocabularySize = args.GetInt("--vocab-size", 5) ?? 0;
            bool hasMerges = !string.IsNullOrEmpty(configuration.TokenizerMergesPath);
            if (configuration.TokenizerType == TokenizerType.Bpe && hasMerges == string.IsNullOrEmpty(configuration.TokenizerVocabularyPath))
            {
                throw new CliException(
                    ExitCodes.Usage,
                    $"--tokenizer=bpe needs both --vocab and --merges; only {(hasMerges ? "--merges" : "--vocab")} was given.",
                    "Leave both out to learn the vocabulary from the training data.");
            }

            PrimaCli.RequireRiskAcceptance(configuration, acceptRisk);
            PrimaCli.Banner();
            TrainingDataSource data = PrimaCli.FindTrainingData(inputDirectory, useJsonl, out string dataDescription);
            StructuredTrainingOptions jsonlOptions = PrimaCli.BuildJsonlOptions(args);

            Ui.Block("Run", new List<(string, string)>
            {
                ("Model name", Ui.Bold(configuration.ModelName)),
                ("Data", dataDescription),
                ("Output", outputPath + Ui.Dim($"  (+ {Path.GetFileName(Path.ChangeExtension(outputPath, ".json"))})")),
            });

            PrimaCli.InitializeDevice(configuration.DevicePreference);
            using GpuMonitor monitor = new GpuMonitor();
            PrimaCli.PrintHardware(monitor);

            if (TokenizerBuilder.WillBuildFromData(configuration))
            {
                Ui.Step($"Learning the {configuration.TokenizerType.ToString().ToLowerInvariant()} vocabulary from the training data");
            }

            ITokenizer tokenizer = TokenizerBuilder.CreateForTraining(
                configuration,
                () => ReadTexts(data, useJsonl, jsonlOptions),
                new TokenizerBuildOptions { VocabularySize = vocabularySize });
            using LanguageModel model = new LanguageModel(configuration, tokenizer);
            TrainingCheckpoint? checkpoint = PrimaCli.FindCheckpoint(args, configuration, outputPath);
            if (checkpoint != null)
            {
                PrimaCli.RequireResumable(checkpoint, model, () => useJsonl
                    ? TrainingDataFingerprint.Compute(data.CreateStructuredLoader(), jsonlOptions)
                    : TrainingDataFingerprint.Compute(data.CreateTextLoader()));
            }

            Ui.Block("Model", new List<(string, string)>
            {
                ("Shape", PrimaCli.ModelShape(configuration)),
                ("Tokenizer", $"{configuration.TokenizerType.ToString().ToLowerInvariant()} {Ui.Dot} {configuration.VocabularySize:N0} tokens"),
                ("Training", $"{configuration.Epochs} epoch{(configuration.Epochs == 1 ? string.Empty : "s")} {Ui.Dot} batch {configuration.BatchSize} {Ui.Dot} learning rate {configuration.LearningRate:G} {Ui.Dot} dropout {configuration.DropoutRate:G}"
                    + (configuration.UseStreamingBatches ? $" {Ui.Dot} streaming (overlap {configuration.SlidingWindowOverlap})" : string.Empty)),
            });

            SafetySettings safetySettings = configuration.BuildSafetySettings();
            using SafetyGovernor governor = PrimaCli.CreateSafetyGovernor(configuration, outputPath);
            PrimaCli.PrintAndValidateSafety(configuration, safetySettings, monitor, acceptRisk, governor);

            PrimaCli.EnsureOutputDirectory(outputPath);
            System.Threading.CancellationTokenSource cancel = PrimaCli.InstallCancelHandler("stopping after the current batch, then saving");

            model.SafetyGovernor = governor;

            TrainingProgress progress = new TrainingProgress(configuration.BatchSize, configuration.ContextSize, configuration.Epochs, monitor, safetySettings);
            progress.Governor = governor;
            Ui.Section("Training");
            try
            {
                if (useJsonl)
                {
                    model.Train(data.CreateStructuredLoader(), jsonlOptions, progress.Handle, cancel.Token, progressIntervalMs: progressIntervalMs);
                }
                else
                {
                    model.Train(data.CreateTextLoader(), progress.Handle, cancel.Token, progressIntervalMs: progressIntervalMs);
                }
            }
            finally
            {
                progress.Finish();
            }

            bool cancelled = progress.Cancelled || cancel.IsCancellationRequested;
            string metadataPath = Path.ChangeExtension(outputPath, ".json");
            model.Save(outputPath);
            ModelSerializer.SaveMetadata(model, metadataPath);

            bool safetyStopped = model.SafetyStopReason != null;

            // Skip the sample when the safety governor stopped the run: the device needs to cool, not work.
            string? sample = safetyStopped ? null : model.Generate("The ", maxLength: 50, temperature: 0.8f);

            Ui.Line();
            if (safetyStopped)
            {
                Ui.Line($"{Ui.Red(Ui.Cross)} {Ui.Bold("Training stopped for safety")} {Ui.Dim("after " + Ui.Duration(progress.Elapsed) + "; partial model saved")}");
                Ui.Line($"  {Ui.Dim("reason")} {model.SafetyStopReason}");
            }
            else if (cancelled)
            {
                Ui.Line($"{Ui.Yellow(Ui.WarnGlyph)} {Ui.Bold("Training cancelled")} {Ui.Dim("after " + Ui.Duration(progress.Elapsed) + "; partial model saved")}");
            }
            else
            {
                Ui.Success($"Training complete in {Ui.Duration(progress.Elapsed)}");
            }

            List<(string, string)> summary = new List<(string, string)>
            {
                ("Model", PrimaCli.FileWithSize(outputPath)),
                ("Metadata", metadataPath),
                ("Loss", PrimaCli.LossSummary(progress.EpochLosses)),
            };
            if (model.LastCheckpointPath != null)
            {
                summary.Add(("Checkpoint", model.LastCheckpointPath));
            }

            if (sample != null)
            {
                summary.Add(("Sample", Ui.Dim("\"") + PrimaCli.OneLine(sample) + Ui.Dim("\"")));
            }

            Ui.KeyValues(summary);
            Ui.Line();
            Ui.Section("Next steps");
            if ((cancelled || safetyStopped) && model.LastCheckpointPath != null)
            {
                Ui.Line($"  {Ui.Cyan("Repeat the same command with --resume")} {Ui.Dim("to continue this run")}");
            }

            Ui.Line($"  {Ui.Cyan($"Prima.Inference {PrimaCli.Quote(outputPath)} \"Once upon a time\"")}");
            Ui.Line($"  {Ui.Cyan($"Prima.FineTuning {PrimaCli.Quote(outputPath)} ./more-data {PrimaCli.Quote(Path.ChangeExtension(outputPath, null) + "-ft.bin")}")}");
            if (Ui.Quiet)
            {
                Ui.Result(outputPath);
            }

            return safetyStopped ? ExitCodes.SafetyStop : cancelled ? ExitCodes.Cancelled : ExitCodes.Success;
        }
    }
}
