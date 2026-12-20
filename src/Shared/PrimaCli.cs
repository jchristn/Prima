namespace Prima.Cli
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using Prima.Core;

    /// <summary>
    /// Pieces shared by Prima.Training, Prima.FineTuning and Prima.Inference.
    /// </summary>
    internal static class PrimaCli
    {
        /// <summary>
        /// Standard entry point: handles --help/--version, maps exceptions to exit codes and error output.
        /// </summary>
        private static CliSpec? _spec;

        public static int Run(string[] args, CliSpec spec, Func<ParsedArgs, int> body)
        {
            Ui.Initialize(args);
            _spec = spec;

            ParsedArgs parsed;
            try
            {
                parsed = spec.Parse(args);
            }
            catch (CliException ex)
            {
                Ui.Error(ex.Message, ex.Hint);
                return ex.ExitCode;
            }

            if (parsed.Has("--help"))
            {
                spec.PrintHelp();
                return ExitCodes.Success;
            }

            if (parsed.Has("--version"))
            {
                Ui.Result($"{spec.Tool} {Versions.Tool}");
                if (!parsed.Has("--quiet"))
                {
                    Ui.Result($"  Prima.Core  {Versions.Core}");
                    Ui.Result($"  TorchSharp  {Versions.TorchSharp}");
                    Ui.Result($"  Runtime     {Versions.Runtime}");
                }

                return ExitCodes.Success;
            }

            Ui.Quiet = parsed.Has("--quiet");

            if (args.Length == 0)
            {
                Ui.Banner(spec.Title, spec.Tagline);
                spec.PrintShortUsage();
                return ExitCodes.Usage;
            }

            try
            {
                if (parsed.Has("--device-info"))
                {
                    Banner();
                    return ShowDeviceInfo(parsed, spec.Title.ToLowerInvariant());
                }

                return body(parsed);
            }
            catch (CliException ex)
            {
                Ui.Error(ex.Message, ex.Hint);
                return ex.ExitCode;
            }
            catch (Exception ex)
            {
                Ui.Error(Describe(ex), HintFor(ex));
                if (Environment.GetEnvironmentVariable("PRIMA_DEBUG") == "1")
                {
                    Console.Error.WriteLine(ex.ToString());
                }

                return ex is FileNotFoundException || ex is DirectoryNotFoundException ? ExitCodes.NotFound : ExitCodes.Failure;
            }
        }

        /// <summary>The tool banner, using the running tool's title and tagline.</summary>
        public static void Banner()
        {
            if (_spec != null)
            {
                Ui.Banner(_spec.Title, _spec.Tagline);
            }
        }

        /// <summary>Fails fast (exit 5) when unrestricted mode is requested without --i-accept-the-risk.</summary>
        public static void RequireRiskAcceptance(ModelConfiguration configuration, bool acceptRisk)
        {
            if (configuration.SafetyMode == SafetyMode.Unrestricted && !acceptRisk)
            {
                throw new CliException(
                    ExitCodes.Safety,
                    "--safety-mode=unrestricted disables every thermal safeguard and requires --i-accept-the-risk.",
                    "Use --safety-mode=performance for high-end GPUs, or add --i-accept-the-risk if you really mean it.");
            }
        }

        private static string Describe(Exception ex)
        {
            string message = ex.Message;
            if (ex.InnerException != null && !string.IsNullOrEmpty(ex.InnerException.Message) && !message.Contains(ex.InnerException.Message, StringComparison.Ordinal))
            {
                message += " (" + ex.InnerException.Message + ")";
            }

            return message;
        }

        private static string HintFor(Exception ex)
        {
            if (ex is OutOfMemoryException || ex.Message.Contains("out of memory", StringComparison.OrdinalIgnoreCase))
            {
                return "Try a smaller --batch, --context or --embedding, or run with --device=cpu.";
            }

            return "Set PRIMA_DEBUG=1 to print the full stack trace.";
        }

        // ----- Shared option sets ------------------------------------------------------

        public static void AddTrainingLoopOptions(CliSpec spec, string epochs, string batch, string learningRate)
        {
            spec.Add(Groups.Training, "--epochs", "n", "Passes over the training data", epochs);
            spec.Add(Groups.Training, "--batch|--batch-size", "n", "Sequences per optimizer step (lower it if memory runs out)", batch);
            spec.Add(Groups.Training, "--learning-rate|--lr", "f", "Optimizer step size", learningRate);
            spec.Add(Groups.Training, "--streaming", null, "Stream batches through a sliding window instead of fixed chunks");
            spec.Add(Groups.Training, "--overlap", "n", "Tokens shared between sliding windows (with --streaming)", "0");
            spec.Add(Groups.Training, "--progress-interval-ms|--progress-ms", "ms", "How often the progress line refreshes", "1000");
        }

        public static void AddJsonlOptions(CliSpec spec)
        {
            spec.Add(Groups.Data, "--jsonl", null, "Read *.jsonl records from <input-dir> instead of *.txt files");
            spec.Add(Groups.Data, "--jsonl-split", "name", "Only use records with this split; pass an empty value for all", "train");
            spec.Add(Groups.Data, "--jsonl-no-metadata", null, "Do not inject metadata lines into the training text");
            spec.Add(Groups.Data, "--jsonl-features", null, "Inject feature lines into the training text");
            spec.Add(Groups.Data, "--jsonl-annotations", null, "Inject annotation lines into the training text");
        }

        public static void AddTrainingSafetyOptions(CliSpec spec)
        {
            spec.Add(Groups.Safety, "--safety-mode", "mode", "Thermal/checkpoint profile: conservative (consumer GPUs), balanced, performance (datacenter), unrestricted (needs --i-accept-the-risk)", "balanced", new[] { "conservative", "balanced", "performance", "unrestricted" });
            spec.Add(Groups.Safety, "--gpu-warning-temp", "°C", "Warn at this GPU temperature", "75 (balanced)");
            spec.Add(Groups.Safety, "--gpu-throttle-temp", "°C", "Slow down at this GPU temperature", "80 (balanced)");
            spec.Add(Groups.Safety, "--gpu-critical-temp", "°C", "Pause training at this GPU temperature", "85 (balanced)");
            spec.Add(Groups.Safety, "--gpu-shutdown-temp", "°C", "Save and stop at this GPU temperature", "90 (balanced)");
            spec.Add(Groups.Safety, "--throttle-delay-ms", "ms", "Pause between batches while throttling", "100 (balanced)");
            spec.Add(Groups.Safety, "--epoch-cooldown-seconds", "s", "Cooldown between epochs", "30 (balanced)");
            spec.Add(Groups.Safety, "--checkpoint-interval-minutes", "min", "Automatic checkpoint interval; 0 disables", "15 (balanced)");
            spec.Add(Groups.Safety, "--checkpoint-dir", "path", "Directory for automatic checkpoints");
            spec.Add(Groups.Safety, "--eco-mode", null, "Lower power and temperature targets (about 70% power)");
            spec.Add(Groups.Safety, "--power-limit-watts", "w", "GPU power limit; 0 keeps the GPU default", "0");
            spec.Add(Groups.Safety, "--allow-memory-overflow", null, "Skip the GPU memory (VRAM) estimate check");
            spec.Add(Groups.Safety, "--allow-large-context", null, "Allow --context above 1024");
            spec.Add(Groups.Safety, "--no-gc-between-epochs", null, "Skip garbage collection between epochs");
            spec.Add(Groups.Safety, "--disable-thermal-protection", null, "Turn off GPU temperature monitoring");
            spec.Add(Groups.Safety, "--thermal-log", "path", "Write thermal events to this file");
            spec.Add(Groups.Safety, "--i-accept-the-risk", null, "Required with --safety-mode=unrestricted");
        }

        /// <summary>Applies safety options that were given on the command line (unset options are left alone).</summary>
        public static void ApplyTrainingSafetyOptions(ParsedArgs args, ModelConfiguration configuration)
        {
            if (args.Has("--safety-mode"))
            {
                configuration.SafetyMode = args.GetChoice("--safety-mode", "balanced") switch
                {
                    "conservative" => SafetyMode.Conservative,
                    "performance" => SafetyMode.Performance,
                    "unrestricted" => SafetyMode.Unrestricted,
                    _ => SafetyMode.Balanced,
                };
            }

            configuration.GpuWarningTemperature = args.GetInt("--gpu-warning-temp", 0, 150) ?? configuration.GpuWarningTemperature;
            configuration.GpuThrottleTemperature = args.GetInt("--gpu-throttle-temp", 0, 150) ?? configuration.GpuThrottleTemperature;
            configuration.GpuCriticalTemperature = args.GetInt("--gpu-critical-temp", 0, 150) ?? configuration.GpuCriticalTemperature;
            configuration.GpuShutdownTemperature = args.GetInt("--gpu-shutdown-temp", 0, 150) ?? configuration.GpuShutdownTemperature;
            configuration.ThrottleDelayMs = args.GetInt("--throttle-delay-ms", 0) ?? configuration.ThrottleDelayMs;
            configuration.EpochCooldownSeconds = args.GetInt("--epoch-cooldown-seconds", 0) ?? configuration.EpochCooldownSeconds;
            configuration.CheckpointIntervalMinutes = args.GetInt("--checkpoint-interval-minutes", 0) ?? configuration.CheckpointIntervalMinutes;
            configuration.CheckpointDirectory = args.Get("--checkpoint-dir") ?? configuration.CheckpointDirectory;
            configuration.PowerLimitWatts = args.GetInt("--power-limit-watts", 0) ?? configuration.PowerLimitWatts;
            configuration.ThermalLogPath = args.Get("--thermal-log") ?? configuration.ThermalLogPath;

            if (args.Has("--eco-mode"))
            {
                configuration.EcoMode = true;
            }

            if (args.Has("--allow-memory-overflow"))
            {
                configuration.AllowMemoryOverflow = true;
            }

            if (args.Has("--allow-large-context"))
            {
                configuration.AllowLargeContext = true;
            }

            if (args.Has("--no-gc-between-epochs"))
            {
                configuration.GcBetweenEpochs = false;
            }

            if (args.Has("--disable-thermal-protection"))
            {
                configuration.DisableThermalProtection = true;
            }
        }

        public static StructuredTrainingOptions BuildJsonlOptions(ParsedArgs args)
        {
            string? split = args.Has("--jsonl-split") ? args.Get("--jsonl-split") : "train";
            return new StructuredTrainingOptions
            {
                Split = string.IsNullOrWhiteSpace(split) ? null : split,
                IncludeMetadata = !args.Has("--jsonl-no-metadata"),
                IncludeFeatures = args.Has("--jsonl-features"),
                IncludeAnnotations = args.Has("--jsonl-annotations"),
            };
        }

        // ----- Inputs ------------------------------------------------------------------

        /// <summary>Validates a training data directory and returns a short description of what it holds.</summary>
        public static string DescribeDataDirectory(string directory, bool jsonl, string tool)
        {
            if (!Directory.Exists(directory))
            {
                throw new CliException(
                    ExitCodes.NotFound,
                    $"Data directory not found: {directory}",
                    $"Pass a folder containing {(jsonl ? "*.jsonl" : "*.txt")} files as <input-dir>.");
            }

            string pattern = jsonl ? "*.jsonl" : "*.txt";
            FileInfo[] files = new DirectoryInfo(directory).GetFiles(pattern);
            if (files.Length == 0)
            {
                bool otherKind = new DirectoryInfo(directory).GetFiles(jsonl ? "*.txt" : "*.jsonl").Length > 0;
                string hint = otherKind
                    ? (jsonl ? "The folder has *.txt files; drop --jsonl to train on them." : "The folder has *.jsonl files; add --jsonl to train on them.")
                    : $"Add one or more {pattern} files (UTF-8 text) to {directory}.";
                throw new CliException(ExitCodes.NotFound, $"No {pattern} files found in {directory}", hint);
            }

            long total = files.Sum(f => f.Length);
            return $"{directory}  {Ui.Dim($"({files.Length} {(jsonl ? "JSONL" : "text")} file{(files.Length == 1 ? string.Empty : "s")}, {Ui.Bytes(total)})")}";
        }

        /// <summary>Checks that a model file and its metadata JSON both exist.</summary>
        public static string RequireModelFiles(string modelPath, string argumentName)
        {
            string metadataPath = Path.ChangeExtension(modelPath, ".json");
            if (!File.Exists(modelPath))
            {
                throw new CliException(
                    ExitCodes.NotFound,
                    $"Model file not found: {modelPath}",
                    $"Check the <{argumentName}> path, or train one first: Prima.Training MyGPT ./data {modelPath}");
            }

            if (!File.Exists(metadataPath))
            {
                throw new CliException(
                    ExitCodes.NotFound,
                    $"Model metadata not found: {metadataPath}",
                    "Prima saves <name>.json next to <name>.bin; copy it alongside the model or re-save the model.");
            }

            return metadataPath;
        }

        public static void EnsureOutputDirectory(string outputPath)
        {
            string? directory = Path.GetDirectoryName(Path.GetFullPath(outputPath));
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }

        // ----- Hardware ----------------------------------------------------------------

        public static DeviceManager.DevicePreference ParseDevice(ParsedArgs args)
        {
            return args.GetChoice("--device", "auto") switch
            {
                "gpu" or "cuda" => DeviceManager.DevicePreference.Cuda,
                "cpu" => DeviceManager.DevicePreference.Cpu,
                _ => DeviceManager.DevicePreference.Auto,
            };
        }

        /// <summary>Initializes the compute device, turning failures into an actionable error (exit 4).</summary>
        public static void InitializeDevice(DeviceManager.DevicePreference preference)
        {
            try
            {
                DeviceManager.Initialize(preference);
            }
            catch (Exception ex)
            {
                throw new CliException(
                    ExitCodes.Device,
                    $"Could not use the requested GPU: {ex.Message}",
                    DeviceManager.OperatingSystem == "macOS"
                        ? "GPU acceleration is not yet supported on macOS; use --device=auto or --device=cpu."
                        : "Use --device=auto to fall back to the CPU automatically, or --device=cpu. Run with --device-info to see what was detected.");
            }
        }

        /// <summary>The device name without the CPU fallback reason.</summary>
        public static (string Name, string? Reason) SplitDeviceDescription()
        {
            string description = DeviceManager.DeviceDescription;
            const string marker = " (Reason: ";
            int index = description.IndexOf(marker, StringComparison.Ordinal);
            if (index > 0 && description.EndsWith(")", StringComparison.Ordinal))
            {
                string reason = description.Substring(index + marker.Length, description.Length - index - marker.Length - 1);
                reason = reason switch
                {
                    "CUDA not available" => "no supported GPU found",
                    "User requested CPU" => "requested with --device=cpu",
                    _ => reason,
                };
                return (description.Substring(0, index), reason);
            }

            return (description, null);
        }

        /// <summary>The standard "Hardware" block shown by every tool.</summary>
        public static void PrintHardware(GpuMonitor? monitor, bool detailed = false)
        {
            (string name, string? reason) = SplitDeviceDescription();
            bool onGpu = DeviceManager.CurrentDevice.type == TorchSharp.DeviceType.CUDA;

            List<(string, string)> rows = new List<(string, string)>
            {
                ("Device", (onGpu ? Ui.Green(name) : Ui.Bold(name)) + (reason != null ? Ui.Dim($"  ({reason})") : string.Empty)),
            };

            if (monitor != null && monitor.IsSupported)
            {
                GpuMetrics? metrics = monitor.QueryMetrics();
                string gpuName = monitor.DeviceName;
                rows.Add(("GPU", string.IsNullOrWhiteSpace(gpuName) ? "detected" : gpuName));
                if (metrics.HasValue)
                {
                    GpuMetrics m = metrics.Value;
                    rows.Add(("GPU status", $"{m.TemperatureCelsius}°C {Ui.Dot} {m.PowerDrawWatts:F0} W {Ui.Dot} {m.UtilizationPercent}% busy {Ui.Dot} {m.MemoryUsedMb:N0}/{m.MemoryTotalMb:N0} MB memory"));
                }
            }
            else if (detailed)
            {
                rows.Add(("GPU", DeviceManager.IsCudaAvailable ? "available (monitoring unavailable)" : Ui.Dim("none detected")));
            }

            if (detailed)
            {
                rows.Add(("GPU backend", DeviceManager.IsCudaAvailable
                    ? $"NVIDIA CUDA {Ui.Dot} {TorchSharp.torch.cuda.device_count()} device(s)"
                    : DeviceManager.OperatingSystem switch
                    {
                        "macOS" => "none (GPU acceleration is not yet supported on macOS)",
                        "Windows" => "none (needs an NVIDIA GPU, driver and the TorchSharp-cuda-windows package)",
                        "Linux" => "none (needs an NVIDIA GPU, driver and the TorchSharp-cuda-linux package)",
                        _ => "none",
                    }));
            }

            rows.Add(("System", $"{DeviceManager.OperatingSystem} {Ui.Dot} {Versions.Runtime} {Ui.Dot} TorchSharp {Versions.TorchSharp}"));
            Ui.Block("Hardware", rows);
        }

        private static int ShowDeviceInfo(ParsedArgs args, string verb)
        {
            InitializeDevice(ParseDevice(args));
            using (GpuMonitor monitor = new GpuMonitor())
            {
                PrintHardware(monitor, detailed: true);
            }

            (string name, _) = SplitDeviceDescription();
            Ui.Result($"{Ui.Green(Ui.Check)} {char.ToUpperInvariant(verb[0])}{verb.Substring(1)} would run on: {Ui.Bold(name)}");
            return ExitCodes.Success;
        }

        /// <summary>Safety settings and live GPU readings, plus validation of the configuration.</summary>
        public static void PrintAndValidateSafety(ModelConfiguration configuration, SafetySettings settings, GpuMonitor monitor, bool acceptRisk)
        {
            RequireRiskAcceptance(configuration, acceptRisk);

            List<(string, string)> rows = new List<(string, string)>();
            string mode = settings.Mode.ToString().ToLowerInvariant();
            bool onGpu = DeviceManager.CurrentDevice.type == TorchSharp.DeviceType.CUDA;
            if (!onGpu)
            {
                rows.Add(("Mode", mode + Ui.Dim("  (GPU temperature limits do not apply to CPU runs)")));
            }
            else if (!settings.ThermalProtectionEnabled)
            {
                rows.Add(("Mode", $"{mode}  {Ui.Yellow("thermal protection OFF")}"));
            }
            else
            {
                rows.Add(("Mode", mode + (settings.EcoMode ? "  " + Ui.Green("eco") : string.Empty)));
                rows.Add(("GPU limits", $"warn {settings.WarningTemperature}°C {Ui.Dot} throttle {settings.ThrottleTemperature}°C {Ui.Dot} pause {settings.CriticalTemperature}°C {Ui.Dot} stop {settings.ShutdownTemperature}°C"));
                rows.Add(("Cooldown", $"{settings.EpochCooldownSeconds}s between epochs {Ui.Dot} checkpoint every {(settings.CheckpointIntervalMinutes > 0 ? settings.CheckpointIntervalMinutes + " min" : "never")}"));
            }

            if (onGpu && !monitor.IsSupported)
            {
                rows.Add(("Monitoring", Ui.Dim("GPU temperature monitoring unavailable on this system")));
            }

            Ui.Block("Safety", rows);

            if (!monitor.IsSupported || !onGpu)
            {
                return;
            }

            using (ThermalThrottleController controller = new ThermalThrottleController(monitor, settings))
            {
                foreach (string issue in controller.ValidateConfiguration(configuration))
                {
                    if (issue.StartsWith("Warning:", StringComparison.OrdinalIgnoreCase))
                    {
                        Ui.Warning(issue.Substring("Warning:".Length).Trim());
                    }
                    else if (configuration.AllowMemoryOverflow || configuration.AllowLargeContext)
                    {
                        Ui.Warning(issue + " (continuing because an --allow-* override was given)");
                    }
                    else
                    {
                        throw new CliException(
                            ExitCodes.Safety,
                            issue,
                            "Reduce --batch, --context or --embedding, or pass --allow-memory-overflow / --allow-large-context to override.");
                    }
                }
            }
        }

        /// <summary>
        /// Exact batches per file for plain-text training (see <see cref="TrainingProgress.ExpectedBatches"/>).
        /// Returns null for streaming mode, where Prima.Core's own count is already exact.
        /// </summary>
        public static IReadOnlyDictionary<string, long>? CountTextBatches(string directory, ITokenizer tokenizer, ModelConfiguration configuration)
        {
            if (configuration.UseStreamingBatches)
            {
                return null;
            }

            Dictionary<string, long> result = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (FileInfo file in new DirectoryInfo(directory).GetFiles("*.txt"))
            {
                Ui.Live($"{Ui.Dim(Ui.Arrow)} Scanning {file.Name}");
                long tokens = tokenizer.EncodeWithSpecialTokens(File.ReadAllText(file.FullName)).LongLength;
                long sequences = Math.Max(0, tokens - configuration.ContextSize);
                result[file.Name] = (sequences + Math.Max(1, configuration.BatchSize) - 1) / Math.Max(1, configuration.BatchSize);
            }

            Ui.ClearLive();
            return result;
        }

        public static string ModelShape(ModelConfiguration c)
        {
            return $"{c.NumberOfLayers} layers {Ui.Dot} {c.NumberOfHeads} heads {Ui.Dot} {c.EmbeddingDimension} embedding {Ui.Dot} {c.FeedForwardDimension} feed-forward {Ui.Dot} {c.ContextSize} context";
        }

        public static string LossSummary(IReadOnlyList<double> losses)
        {
            if (losses.Count == 0)
            {
                return Ui.Dim("n/a (no complete epoch)");
            }

            string last = Ui.Bold(losses[losses.Count - 1].ToString("F4"));
            if (losses.Count == 1)
            {
                return $"{last} {Ui.Dim("(1 epoch)")}";
            }

            return $"{losses[0]:F4} {Ui.Arrow} {last} {Ui.Dim($"({losses.Count} epochs)")}";
        }

        public static string OneLine(string text)
        {
            string flat = text.Replace("\r", string.Empty).Replace("\n", " ").Replace("\t", " ");
            int max = Math.Max(20, Ui.Width - 20);
            return flat.Length > max ? flat.Substring(0, max - 1) + (Ui.Unicode ? "…" : "...") : flat;
        }

        public static string Quote(string path) => path.Contains(' ') ? $"\"{path}\"" : path;

        public static string FileWithSize(string path)
        {
            try
            {
                FileInfo info = new FileInfo(path);
                return info.Exists ? $"{path}  {Ui.Dim("(" + Ui.Bytes(info.Length) + ")")}" : path;
            }
            catch
            {
                return path;
            }
        }

        /// <summary>
        /// Installs the Ctrl-C handler: first press cancels gracefully, second exits immediately.
        /// </summary>
        public static System.Threading.CancellationTokenSource InstallCancelHandler(string whatStops)
        {
            System.Threading.CancellationTokenSource source = new System.Threading.CancellationTokenSource();
            Console.CancelKeyPress += (_, e) =>
            {
                if (source.IsCancellationRequested)
                {
                    Ui.Warning("Second Ctrl-C received; exiting immediately without saving.");
                    Environment.Exit(ExitCodes.Cancelled);
                }

                e.Cancel = true;
                Ui.Warning($"Cancelling: {whatStops}. Press Ctrl-C again to exit immediately.");
                source.Cancel();
            };

            return source;
        }
    }
}
