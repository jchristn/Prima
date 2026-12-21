namespace Prima.FineTuning
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using Prima.Cli;
    using Prima.Core;

    /// <summary>
    /// Console application for fine-tuning existing transformer language models.
    /// </summary>
    public class Program
    {
        private const string Tool = "Prima.FineTuning";

        /// <summary>
        /// Entry point for the fine-tuning application.
        /// </summary>
        /// <param name="args">Command line arguments.</param>
        public static int Main(string[] args)
        {
            return PrimaCli.Run(args, BuildSpec(), Execute);
        }

        private static CliSpec BuildSpec()
        {
            CliSpec spec = new CliSpec(Tool, "Fine-Tuning", "continue training an existing Prima model on new text");
            spec.UsageLines.Add($"{Tool} <model-path> <input-dir> <output-path> [options]");
            spec.UsageLines.Add($"{Tool} --device-info [--device=<type>]");
            spec.Positionals.Add(("model-path", "Base model to start from (.bin, with its .json metadata beside it)"));
            spec.Positionals.Add(("input-dir", "Folder of .txt and .md files to fine-tune on (or .jsonl with --jsonl), or a single file"));
            spec.Positionals.Add(("output-path", "Where to write the fine-tuned model (.bin); the base model is not modified"));

            PrimaCli.AddTrainingLoopOptions(spec, "5", "16", "0.0001");
            PrimaCli.AddResumeOption(spec);
            PrimaCli.AddJsonlOptions(spec);
            spec.AddCommonOptions("fine-tuning");
            PrimaCli.AddTrainingSafetyOptions(spec);

            spec.Examples.Add(("Fine-tune with the defaults (5 epochs, learning rate 0.0001)", $"{Tool} ./models/base.bin ./finetune-data ./models/finetuned.bin"));
            spec.Examples.Add(("One quick epoch on the CPU", $"{Tool} ./models/base.bin ./finetune-data ./models/ft.bin --epochs=1 --device=cpu"));
            spec.Examples.Add(("Gentle on a consumer GPU", $"{Tool} ./models/base.bin ./data ./models/ft.bin --safety-mode=conservative"));
            spec.Notes.Add("The model shape and tokenizer come from the base model's metadata; only training settings can change.");
            spec.Notes.Add("A low learning rate preserves what the base model already learned; lower --batch if memory runs out.");
            spec.Notes.Add("Options accept --name=value or --name value. Press Ctrl-C once to stop and save (continue later with --resume), twice to quit.");
            return spec;
        }

        private static int Execute(ParsedArgs args)
        {
            args.RequirePositionals();
            string modelPath = args.Positionals[0];
            string inputDirectory = args.Positionals[1];
            string outputPath = args.Positionals[2];
            bool useJsonl = args.Has("--jsonl");

            int epochs = args.GetInt("--epochs", 1) ?? 5;
            float learningRate = args.GetFloat("--learning-rate", 0, exclusiveMin: true) ?? 0.0001f;
            int batchSize = args.GetInt("--batch", 1) ?? 16;
            int overlap = args.GetInt("--overlap", 0) ?? 0;
            int progressIntervalMs = args.GetInt("--progress-interval-ms", 0) ?? 1000;
            DeviceManager.DevicePreference devicePreference = PrimaCli.ParseDevice(args);
            bool acceptRisk = args.Has("--i-accept-the-risk");

            PrimaCli.Banner();

            string metadataPath = PrimaCli.RequireModelFiles(modelPath, "model-path");
            TrainingDataSource data = PrimaCli.FindTrainingData(inputDirectory, useJsonl, out string dataDescription);
            StructuredTrainingOptions jsonlOptions = PrimaCli.BuildJsonlOptions(args);

            if (Path.GetFullPath(modelPath) == Path.GetFullPath(outputPath))
            {
                Ui.Warning("<output-path> is the same file as <model-path>; the base model will be overwritten.");
            }

            ModelMetadata metadata = ModelSerializer.LoadMetadata(metadataPath);
            ModelConfiguration configuration = metadata.Configuration;

            // Training settings always come from this command line (as in earlier versions).
            configuration.Epochs = epochs;
            configuration.LearningRate = learningRate;
            configuration.BatchSize = batchSize;
            configuration.DevicePreference = devicePreference;
            configuration.UseStreamingBatches = args.Has("--streaming");
            configuration.SlidingWindowOverlap = overlap;

            // These switches are reset to their defaults rather than inherited from the base model's metadata.
            configuration.DisableThermalProtection = false;
            configuration.EcoMode = false;
            configuration.PowerLimitWatts = 0;
            configuration.AllowMemoryOverflow = false;
            configuration.AllowLargeContext = false;
            configuration.GcBetweenEpochs = true;
            configuration.CheckpointDirectory = null;
            configuration.CheckpointOnPause = false;
            configuration.ThermalLogPath = null;
            PrimaCli.ApplyTrainingSafetyOptions(args, configuration);
            PrimaCli.RequireRiskAcceptance(configuration, acceptRisk);

            Ui.Block("Run", new List<(string, string)>
            {
                ("Base model", PrimaCli.FileWithSize(modelPath)),
                ("Data", dataDescription),
                ("Output", outputPath + Ui.Dim($"  (+ {Path.GetFileName(Path.ChangeExtension(outputPath, ".json"))})")),
            });

            TrainingCheckpoint? checkpoint = PrimaCli.FindCheckpoint(args, configuration, outputPath);
            PrimaCli.InitializeDevice(devicePreference);
            using GpuMonitor monitor = new GpuMonitor();
            PrimaCli.PrintHardware(monitor);

            Ui.Block("Model", new List<(string, string)>
            {
                ("Name", Ui.Bold(configuration.ModelName) + Ui.Dim($"  ({metadata.Architecture})")),
                ("Shape", PrimaCli.ModelShape(configuration)),
                ("Tokenizer", $"{configuration.TokenizerType.ToString().ToLowerInvariant()} {Ui.Dot} {configuration.VocabularySize:N0} tokens"),
                ("Training", $"{epochs} epoch{(epochs == 1 ? string.Empty : "s")} {Ui.Dot} batch {batchSize} {Ui.Dot} learning rate {learningRate:G}"
                    + (configuration.UseStreamingBatches ? $" {Ui.Dot} streaming (overlap {overlap})" : string.Empty)),
            });

            SafetySettings safetySettings = configuration.BuildSafetySettings();
            using SafetyGovernor governor = PrimaCli.CreateSafetyGovernor(configuration, outputPath);
            PrimaCli.PrintAndValidateSafety(configuration, safetySettings, monitor, acceptRisk, governor);

            PrimaCli.EnsureOutputDirectory(outputPath);
            System.Threading.CancellationTokenSource cancel = PrimaCli.InstallCancelHandler("stopping after the current batch, then saving");

            using LanguageModel model = ModelSerializer.CreateModelFromMetadata(metadata);
            Ui.Step("Loading base model weights");
            model.Load(modelPath);
            if (checkpoint != null)
            {
                PrimaCli.RequireResumable(checkpoint, model, () => useJsonl
                    ? TrainingDataFingerprint.Compute(data.CreateStructuredLoader(), jsonlOptions)
                    : TrainingDataFingerprint.Compute(data.CreateTextLoader()));
            }

            model.SafetyGovernor = governor;

            TrainingProgress progress = new TrainingProgress(batchSize, configuration.ContextSize, epochs, monitor, safetySettings);
            progress.Governor = governor;
            Ui.Line();
            Ui.Section("Fine-tuning");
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
            string outputMetadataPath = Path.ChangeExtension(outputPath, ".json");
            model.Save(outputPath);
            ModelSerializer.SaveMetadata(model, outputMetadataPath);

            bool safetyStopped = model.SafetyStopReason != null;

            // Skip the sample when the safety governor stopped the run: the device needs to cool, not work.
            string? sample = safetyStopped ? null : model.Generate("The ", maxLength: 50, temperature: 0.8f);

            Ui.Line();
            if (safetyStopped)
            {
                Ui.Line($"{Ui.Red(Ui.Cross)} {Ui.Bold("Fine-tuning stopped for safety")} {Ui.Dim("after " + Ui.Duration(progress.Elapsed) + "; partial model saved")}");
                Ui.Line($"  {Ui.Dim("reason")} {model.SafetyStopReason}");
            }
            else if (cancelled)
            {
                Ui.Line($"{Ui.Yellow(Ui.WarnGlyph)} {Ui.Bold("Fine-tuning cancelled")} {Ui.Dim("after " + Ui.Duration(progress.Elapsed) + "; partial model saved")}");
            }
            else
            {
                Ui.Success($"Fine-tuning complete in {Ui.Duration(progress.Elapsed)}");
            }

            List<(string, string)> summary = new List<(string, string)>
            {
                ("Model", PrimaCli.FileWithSize(outputPath)),
                ("Metadata", outputMetadataPath),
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
            if (Ui.Quiet)
            {
                Ui.Result(outputPath);
            }

            return safetyStopped ? ExitCodes.SafetyStop : cancelled ? ExitCodes.Cancelled : ExitCodes.Success;
        }
    }
}
