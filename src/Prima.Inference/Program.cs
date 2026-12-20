namespace Prima.Inference
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Threading;
    using System.Threading.Tasks;
    using Prima.Cli;
    using Prima.Core;

    /// <summary>
    /// Console application for running inference on trained transformer language models.
    /// </summary>
    public class Program
    {
        private const string Tool = "Prima.Inference";

        /// <summary>
        /// Entry point for the inference application.
        /// </summary>
        /// <param name="args">Command line arguments.</param>
        public static int Main(string[] args)
        {
            return PrimaCli.Run(args, BuildSpec(), Execute);
        }

        private static CliSpec BuildSpec()
        {
            CliSpec spec = new CliSpec(Tool, "Inference", "generate text with a trained Prima model");
            spec.UsageLines.Add($"{Tool} <model-path> <prompt> [options]");
            spec.UsageLines.Add($"{Tool} --device-info [--device=<type>]");
            spec.Positionals.Add(("model-path", "Trained model (.bin, with its .json metadata beside it)"));
            spec.Positionals.Add(("prompt", "Text to continue; quote it if it contains spaces"));

            spec.Add(Groups.Generation, "--length|--max-tokens", "n", "Maximum number of tokens to generate", "100");
            spec.Add(Groups.Generation, "--temperature|--temp", "f", "Randomness: 0.7-0.9 is creative, below 0.5 is focused but repetitive", "1.0");
            spec.AddCommonOptions("inference");
            spec.Add(Groups.Safety, "--max-tokens-per-second", "n", "Pace generation to at most this many tokens per second; 0 is unlimited", "0");
            spec.Add(Groups.Safety, "--generation-timeout", "s", "Stop generating after this many seconds (output so far is kept)", "300");
            spec.Add(Groups.Safety, "--thermal-check-interval", "n", "Tokens between temperature checks (throttle, pause or stop like training)", "100");
            spec.Add(Groups.Safety, "--disable-thermal-protection", null, "Turn off temperature monitoring and thermal actions");

            spec.Examples.Add(("Continue a prompt", $"{Tool} ./models/mygpt.bin \"Once upon a time\" --length=200"));
            spec.Examples.Add(("More focused output", $"{Tool} ./models/mygpt.bin \"The weather today\" --temperature=0.6"));
            spec.Examples.Add(("Only the generated text, for scripts", $"{Tool} ./models/mygpt.bin \"Hello\" --quiet > out.txt"));
            spec.Notes.Add("Options accept --name=value or --name value.");
            return spec;
        }

        private static int Execute(ParsedArgs args)
        {
            args.RequirePositionals(
                "Prompts with spaces must be quoted, e.g. \"Once upon a time\". Run 'Prima.Inference --help' for usage.");
            string modelPath = args.Positionals[0];
            string prompt = args.Positionals[1];

            int maxLength = args.GetInt("--length", 1) ?? 100;
            float temperature = args.GetFloat("--temperature", 0, exclusiveMin: true) ?? 1.0f;
            int maxTokensPerSecond = args.GetInt("--max-tokens-per-second", 0) ?? 0;
            int generationTimeoutSeconds = args.GetInt("--generation-timeout", 1) ?? 300;
            int thermalCheckInterval = args.GetInt("--thermal-check-interval", 1) ?? 100;
            bool disableThermalProtection = args.Has("--disable-thermal-protection");
            DeviceManager.DevicePreference devicePreference = PrimaCli.ParseDevice(args);

            if (string.IsNullOrEmpty(prompt))
            {
                throw new CliException(ExitCodes.Usage, "The prompt is empty.", "Pass some text to continue, e.g. \"Once upon a time\".");
            }

            PrimaCli.Banner();
            string metadataPath = PrimaCli.RequireModelFiles(modelPath, "model-path");

            PrimaCli.InitializeDevice(devicePreference);
            using (GpuMonitor monitor = new GpuMonitor())
            {
                PrimaCli.PrintHardware(monitor);
            }

            ModelMetadata metadata = ModelSerializer.LoadMetadata(metadataPath);
            ModelConfiguration configuration = metadata.Configuration;
            configuration.DevicePreference = devicePreference;
            configuration.MaxTokensPerSecond = maxTokensPerSecond;
            configuration.GenerationTimeoutSeconds = generationTimeoutSeconds;
            configuration.InferenceThermalCheckInterval = thermalCheckInterval;
            configuration.DisableThermalProtection = disableThermalProtection;
            configuration.ThermalLogPath = null;
            configuration.CheckpointDirectory = null;

            Ui.Block("Model", new List<(string, string)>
            {
                ("File", PrimaCli.FileWithSize(modelPath)),
                ("Name", Ui.Bold(configuration.ModelName) + Ui.Dim($"  ({metadata.Architecture})")),
                ("Shape", PrimaCli.ModelShape(configuration)),
                ("Tokenizer", $"{configuration.TokenizerType.ToString().ToLowerInvariant()} {Ui.Dot} {configuration.VocabularySize:N0} tokens"),
                ("Generation", $"up to {maxLength} tokens {Ui.Dot} temperature {temperature:G}"
                    + (maxTokensPerSecond > 0 ? $" {Ui.Dot} max {maxTokensPerSecond} tok/s" : string.Empty)),
            });

            using LanguageModel model = ModelSerializer.CreateModelFromMetadata(metadata);
            model.Load(modelPath);

            using SafetyGovernor governor = PrimaCli.CreateSafetyGovernor(configuration, outputPath: null);
            model.SafetyGovernor = governor;
            System.Threading.CancellationTokenSource cancel = PrimaCli.InstallCancelHandler("stopping generation");

            Stopwatch stopwatch = Stopwatch.StartNew();
            string result = RunWithSpinner("Generating", () => model.Generate(prompt, maxLength, temperature, cancel.Token));
            stopwatch.Stop();

            string? stopReason = model.LastGenerationStopReason;
            bool safetyStop = stopReason != null && governor.ThermalStop;
            int exitCode = safetyStop ? ExitCodes.SafetyStop : stopReason == "cancelled" ? ExitCodes.Cancelled : ExitCodes.Success;

            if (Ui.Quiet)
            {
                Ui.Result(result);
                return exitCode;
            }

            int promptTokens = model.Tokenizer.Encode(prompt).Length;
            int generatedTokens = Math.Max(0, model.Tokenizer.Encode(result).Length - promptTokens);

            Ui.Section("Output");
            Ui.Line();
            string? continuation = result.StartsWith(prompt, StringComparison.Ordinal) ? result.Substring(prompt.Length) : null;
            if (continuation != null)
            {
                Ui.Line(Ui.Dim(prompt) + continuation);
            }
            else
            {
                Ui.Line(result);
            }

            Ui.Line();
            double seconds = Math.Max(0.001, stopwatch.Elapsed.TotalSeconds);
            string summary = $"Generated {generatedTokens} token{(generatedTokens == 1 ? string.Empty : "s")} in {(seconds < 10 ? seconds.ToString("0.00") : seconds.ToString("0.0"))}s {Ui.Dim($"({generatedTokens / seconds:0} tok/s)")}";
            if (stopReason != null)
            {
                Ui.Line($"{Ui.Yellow(Ui.WarnGlyph)} {Ui.Bold(summary)} {Ui.Dim($"stopped early: {stopReason}")}");
            }
            else
            {
                Ui.Success(summary);
            }

            return exitCode;
        }

        /// <summary>
        /// Runs work while showing a spinner on interactive terminals (nothing is drawn when redirected).
        /// </summary>
        private static T RunWithSpinner<T>(string label, Func<T> work)
        {
            if (!Ui.Interactive || Ui.Quiet)
            {
                return work();
            }

            string[] frames = Ui.Unicode
                ? new[] { "⠋", "⠙", "⠹", "⠸", "⠼", "⠴", "⠦", "⠧", "⠇", "⠏" }
                : new[] { "|", "/", "-", "\\" };
            using CancellationTokenSource done = new CancellationTokenSource();
            Stopwatch stopwatch = Stopwatch.StartNew();
            Task spinner = Task.Run(async () =>
            {
                int frame = 0;
                while (!done.IsCancellationRequested)
                {
                    Ui.Live($"{Ui.Cyan(frames[frame++ % frames.Length])} {label} {Ui.Dim(Ui.Duration(stopwatch.Elapsed))}");
                    try
                    {
                        await Task.Delay(100, done.Token).ConfigureAwait(false);
                    }
                    catch (TaskCanceledException)
                    {
                        break;
                    }
                }
            });

            try
            {
                return work();
            }
            finally
            {
                done.Cancel();
                spinner.Wait();
                Ui.ClearLive();
            }
        }
    }
}
