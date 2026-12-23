namespace Prima.Cli
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using Prima.Core;
    using Prima.Core.Gpu;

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
            // Before anything touches libtorch: use the NVIDIA GPU support pack when it is installed.
            Prima.Core.Gpu.GpuSupport.Activate();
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
            spec.Add(Groups.Training, "--streaming", null, "Step through the text in order with stride context - overlap, instead of one shuffled window per token offset (far fewer batches)");
            spec.Add(Groups.Training, "--overlap", "n", "Tokens shared between consecutive windows (with --streaming)", "0");
            spec.Add(Groups.Training, "--progress-interval-ms|--progress-ms", "ms", "How often the progress line refreshes", "1000");
        }

        public static void AddJsonlOptions(CliSpec spec)
        {
            spec.Add(Groups.Data, "--jsonl", null, "Read .jsonl records from <input-dir> instead of text files");
            spec.Add(Groups.Data, "--jsonl-split", "name", "Only use records with this split; pass an empty value for all", "train");
            spec.Add(Groups.Data, "--jsonl-no-metadata", null, "Do not inject metadata lines into the training text");
            spec.Add(Groups.Data, "--jsonl-features", null, "Inject feature lines into the training text");
            spec.Add(Groups.Data, "--jsonl-annotations", null, "Inject annotation lines into the training text");
        }

        public static void AddTrainingSafetyOptions(CliSpec spec)
        {
            spec.Add(Groups.Safety, "--safety-mode", "mode", "Thermal/checkpoint profile: conservative (consumer GPUs, laptops), balanced, performance (datacenter), unrestricted (needs --i-accept-the-risk)", "balanced", new[] { "conservative", "balanced", "performance", "unrestricted" });
            spec.Add(Groups.Safety, "--gpu-warning-temp", "°C", "Warn at this temperature (CPU sensors use these limits +10°C)", "75 (balanced)");
            spec.Add(Groups.Safety, "--gpu-throttle-temp", "°C", "Slow down (delay each batch) at this temperature", "80 (balanced)");
            spec.Add(Groups.Safety, "--gpu-critical-temp", "°C", "Pause until cooled to the cooldown target at this temperature", "85 (balanced)");
            spec.Add(Groups.Safety, "--gpu-shutdown-temp", "°C", "Save a checkpoint and stop (exit 75) at this temperature", "90 (balanced)");
            spec.Add(Groups.Safety, "--throttle-delay-ms", "ms", "Delay added before each batch while throttling (grows 1x per 5°C over the limit)", "100 (balanced)");
            spec.Add(Groups.Safety, "--epoch-cooldown-seconds", "s", "Cooldown between epochs; ends early once the device is cool", "30 (balanced)");
            spec.Add(Groups.Safety, "--checkpoint-interval-minutes", "min", "Automatic checkpoint interval; 0 disables", "15 (balanced)");
            spec.Add(Groups.Safety, "--checkpoint-dir", "path", "Directory for automatic and safety-stop checkpoints", "<output>-checkpoints");
            spec.Add(Groups.Safety, "--eco-mode", null, "Thresholds 10°C lower and, on NVIDIA, a 70% power cap (needs admin)");
            spec.Add(Groups.Safety, "--power-limit-watts", "w", "GPU power limit via nvidia-smi -pl (needs admin; restored afterwards); 0 keeps the default", "0");
            spec.Add(Groups.Safety, "--allow-memory-overflow", null, "Skip the GPU memory (VRAM) estimate check");
            spec.Add(Groups.Safety, "--allow-large-context", null, "Allow --context above 1024");
            spec.Add(Groups.Safety, "--no-gc-between-epochs", null, "Skip garbage collection between epochs (performance mode already does)");
            spec.Add(Groups.Safety, "--disable-thermal-protection", null, "Turn off temperature monitoring and all thermal actions");
            spec.Add(Groups.Safety, "--thermal-log", "path", "Append thermal readings and safety events to this file");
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

        /// <summary>
        /// Finds the training files with the same rules as the desktop app: the .txt, .md and .text files (or .jsonl
        /// with --jsonl) directly inside a folder, in name order, or a single file.
        /// </summary>
        public static TrainingDataSource FindTrainingData(string path, bool jsonl, out string description)
        {
            string wanted = jsonl ? ".jsonl" : ".txt or .md";
            TrainingDataSource source;
            try
            {
                source = TrainingDataSource.Discover(path);
            }
            catch (FileNotFoundException)
            {
                throw new CliException(
                    ExitCodes.NotFound,
                    $"Training data not found: {path}",
                    $"Pass a folder containing {wanted} files, or a single file, as <input-dir>.");
            }

            IReadOnlyList<FileInfo> files = jsonl ? source.JsonlFiles : source.TextFiles;
            if (files.Count == 0)
            {
                bool otherKind = (jsonl ? source.TextFiles : source.JsonlFiles).Count > 0;
                string hint = otherKind
                    ? (jsonl ? "Text files were found; drop --jsonl to train on them." : "JSONL files were found; add --jsonl to train on them.")
                    : source.IsSingleFile ? $"Use a {wanted} file." : $"Add one or more {wanted} files (UTF-8 text) directly inside {path}; subfolders are not searched.";
                throw new CliException(ExitCodes.NotFound, $"No {wanted} files found in {path}", hint);
            }

            long total = files.Sum(f => f.Length);
            description = $"{path}  {Ui.Dim($"({files.Count} {(jsonl ? "JSONL" : "text")} file{(files.Count == 1 ? string.Empty : "s")}, {Ui.Bytes(total)})")}";
            return source;
        }

        // ----- Resuming ----------------------------------------------------------------

        public static void AddResumeOption(CliSpec spec)
        {
            spec.Add(Groups.Training, "--resume", null, "Continue an interrupted run from its newest checkpoint, using the same data and settings");
        }

        /// <summary>Where a run keeps its checkpoints: --checkpoint-dir, or &lt;output&gt;-checkpoints.</summary>
        private static string CheckpointDirectoryFor(ModelConfiguration configuration, string outputPath)
        {
            if (!string.IsNullOrWhiteSpace(configuration.CheckpointDirectory))
            {
                return configuration.CheckpointDirectory!;
            }

            string full = Path.GetFullPath(outputPath);
            return Path.Combine(Path.GetDirectoryName(full) ?? ".", Path.GetFileNameWithoutExtension(full) + "-checkpoints");
        }

        /// <summary>Finds the checkpoint for --resume (exit 3 if there is none), or returns null without the option.</summary>
        public static TrainingCheckpoint? FindCheckpoint(ParsedArgs args, ModelConfiguration configuration, string outputPath)
        {
            if (!args.Has("--resume"))
            {
                return null;
            }

            string root = CheckpointDirectoryFor(configuration, outputPath);
            return TrainingCheckpoint.FindLatest(root, configuration.ModelName)
                ?? throw new CliException(
                    ExitCodes.NotFound,
                    $"Nothing to resume: no checkpoint of an unfinished \"{configuration.ModelName}\" run in {root}",
                    "Checkpoints are saved periodically, on Ctrl-C and on a safety stop. Drop --resume to start a new run, or use Prima.FineTuning to train a finished model further.");
        }

        /// <summary>Fails with exit 2 if the run's settings or data do not match the checkpoint.</summary>
        public static void RequireResumable(TrainingCheckpoint checkpoint, LanguageModel model, Func<string> dataFingerprint)
        {
            string? conflict = checkpoint.DescribeConflict(model.Configuration, model.Tokenizer, dataFingerprint());
            if (conflict != null)
            {
                throw new CliException(
                    ExitCodes.Usage,
                    $"Cannot resume: {conflict}.",
                    "Repeat the original command with --resume added, or drop --resume to start over.");
            }

            model.ResumeFromCheckpoint = checkpoint.Directory;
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
                "gpu" => DeviceManager.DevicePreference.Gpu,
                "cuda" => DeviceManager.DevicePreference.Cuda,
                "mps" or "metal" => DeviceManager.DevicePreference.Mps,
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
                    DeviceHint(preference));
            }
        }

        private static string DeviceHint(DeviceManager.DevicePreference preference)
        {
            bool mac = DeviceManager.OperatingSystem == "macOS";
            if (preference == DeviceManager.DevicePreference.Cuda && DeviceManager.IsMpsAvailable)
            {
                return "This Mac has an Apple GPU: use --device=mps (or --device=auto, which picks it automatically).";
            }

            if (preference == DeviceManager.DevicePreference.Mps && !mac)
            {
                return DeviceManager.IsCudaAvailable
                    ? "Apple Metal exists only on Macs; this machine has an NVIDIA GPU, so use --device=cuda or --device=auto."
                    : "Apple Metal exists only on Macs; use --device=auto or --device=cpu.";
            }

            return mac
                ? "Apple Metal needs an Apple silicon Mac; use --device=auto to fall back to the CPU automatically, or --device=cpu."
                : "Use --device=auto to fall back to the CPU automatically, or --device=cpu. Run with --device-info to see what was detected.";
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
                    "CUDA not available" or "no supported GPU found" or "CUDA not available; Apple Metal not available" => "no supported GPU found",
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
            bool onGpu = DeviceManager.IsGpu;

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
                rows.Add(("GPU", DeviceManager.IsCudaAvailable || DeviceManager.IsMpsAvailable
                    ? (DeviceManager.IsMpsAvailable && !DeviceManager.IsCudaAvailable ? "Apple GPU (shares system memory)" : "available (monitoring unavailable)")
                    : Ui.Dim("none detected")));
            }

            if (detailed)
            {
                rows.Add(("GPU backend", DeviceManager.IsCudaAvailable
                    ? $"NVIDIA CUDA {Ui.Dot} {TorchSharp.torch.cuda.device_count()} device(s)"
                    : DeviceManager.IsMpsAvailable
                    ? "Apple Metal (MPS)"
                    : DeviceManager.OperatingSystem switch
                    {
                        "macOS" => "none (Apple Metal needs an Apple silicon Mac)",
                        "Windows" => DeviceManager.Architecture == "arm64"
                            ? "none (no GPU training backend exists for Windows on ARM; training runs natively on the ARM64 CPU)"
                            : "none (needs an NVIDIA GPU and a recent driver)",
                        "Linux" => DeviceManager.Architecture == "arm64"
                            ? "none (GPU training is not yet supported on Linux on ARM; training runs natively on the ARM64 CPU)"
                            : "none (needs an NVIDIA GPU and a recent driver)",
                        _ => "none",
                    }));
            }

            // The Windows and Linux x64 installers carry CPU libtorch; GPU support is a separate download.
            GpuSupportState support = GpuSupport.Check();
            if (GpuSupport.Pack != null && support != GpuSupportState.BuiltIn)
            {
                bool nvidiaHere = monitor != null && monitor.IsSupported;
                if (detailed || (nvidiaHere && !onGpu && support == GpuSupportState.NotInstalled))
                {
                    string value = support == GpuSupportState.NotInstalled
                        ? nvidiaHere
                            ? Ui.Yellow("not installed") + Ui.Dim($"  (run '{GpuSupport.InstallCommand}' to train on this GPU)")
                            : Ui.Dim("not installed (needed only with an NVIDIA GPU)")
                        : GpuSupport.Describe(GpuSupport.VerifyLoaded());
                    rows.Add(("GPU support", value));
                }
            }

            rows.Add(("System", $"{DeviceManager.OperatingSystem} {DeviceManager.Architecture} {Ui.Dot} {Versions.Runtime} {Ui.Dot} TorchSharp {Versions.TorchSharp}"));
            Ui.Block("Hardware", rows);
        }

        private static int ShowDeviceInfo(ParsedArgs args, string verb)
        {
            InitializeDevice(ParseDevice(args));
            using (GpuMonitor monitor = new GpuMonitor())
            {
                PrintHardware(monitor, detailed: true);
            }

            List<(string, string)> sensors = new List<(string, string)>();
            foreach (IHardwareTelemetryProvider provider in HardwareTelemetry.CreateAll())
            {
                using (provider)
                {
                    HardwareTelemetrySnapshot? reading = provider.IsAvailable ? provider.Read() : null;
                    sensors.Add((provider.Name, provider.IsAvailable
                        ? Ui.Green("available") + (reading != null ? Ui.Dim($"  {Ui.Dot} {reading}") : string.Empty)
                        : Ui.Dim("not available")));
                }
            }

            Ui.Block("Telemetry", sensors);

            (string name, _) = SplitDeviceDescription();
            Ui.Result($"{Ui.Green(Ui.Check)} {char.ToUpperInvariant(verb[0])}{verb.Substring(1)} would run on: {Ui.Bold(name)}");
            return ExitCodes.Success;
        }

        /// <summary>Safety settings, telemetry source and live reading, plus validation of the configuration.</summary>
        public static void PrintAndValidateSafety(ModelConfiguration configuration, SafetySettings settings, GpuMonitor monitor, bool acceptRisk, SafetyGovernor? governor = null)
        {
            RequireRiskAcceptance(configuration, acceptRisk);

            List<(string, string)> rows = new List<(string, string)>();
            string mode = settings.Mode.ToString().ToLowerInvariant();
            bool onGpu = DeviceManager.IsGpu;
            if (!settings.ThermalProtectionEnabled)
            {
                rows.Add(("Mode", $"{mode}  {Ui.Yellow("thermal protection OFF")}"));
            }
            else
            {
                rows.Add(("Mode", mode + (settings.EcoMode ? "  " + Ui.Green("eco") : string.Empty)));
                HardwareTelemetrySnapshot? reading = governor?.Sample();
                IHardwareTelemetryProvider? provider = governor?.Provider;
                if (provider != null && provider.IsAvailable)
                {
                    rows.Add(("Telemetry", provider.Name + (reading != null ? Ui.Dim($"  {Ui.Dot} {reading.Describe()}") : string.Empty)));
                }
                else
                {
                    rows.Add(("Telemetry", Ui.Yellow("none") + Ui.Dim("  (no temperature sensor readable; thermal limits cannot trigger)")));
                }

                HardwareDeviceKind kind = reading?.DeviceKind ?? provider?.DeviceKind ?? (DeviceManager.IsCuda ? HardwareDeviceKind.NvidiaGpu : HardwareDeviceKind.Cpu);
                if (reading != null && !reading.HasTemperature && reading.ThermalPressure != ThermalPressureLevel.Unknown)
                {
                    rows.Add(("Limits", "OS thermal pressure: fair warns, serious throttles, critical pauses"));
                }
                else
                {
                    SafetyPolicy policy = governor?.Policy ?? new SafetyPolicy(settings);
                    var limits = policy.ThresholdsFor(kind);
                    string label = kind == HardwareDeviceKind.Cpu || kind == HardwareDeviceKind.System ? "CPU limits" : "GPU limits";
                    rows.Add((label, $"warn {limits.Warning}°C {Ui.Dot} throttle {limits.Throttle}°C {Ui.Dot} pause {limits.Critical}°C (resume ≤{limits.CooldownTarget}°C) {Ui.Dot} stop {limits.Shutdown}°C"));
                }

                rows.Add(("Cooldown", settings.EpochCooldownSeconds > 0
                    ? $"up to {settings.EpochCooldownSeconds}s between epochs (ends early when cool)"
                    : "none between epochs"));
            }

            string? checkpointDirectory = governor?.CheckpointDirectory ?? configuration.CheckpointDirectory;
            rows.Add(("Checkpoints", settings.CheckpointIntervalMinutes > 0
                ? $"every {settings.CheckpointIntervalMinutes} min" + (checkpointDirectory != null ? Ui.Dim($"  {Ui.Arrow} {checkpointDirectory}") : string.Empty)
                : "off" + (checkpointDirectory != null ? Ui.Dim($"  (safety-stop checkpoint {Ui.Arrow} {checkpointDirectory})") : string.Empty)));

            if (!string.IsNullOrWhiteSpace(configuration.ThermalLogPath))
            {
                rows.Add(("Thermal log", configuration.ThermalLogPath!));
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

        // ----- Safety governor -----------------------------------------------------------

        /// <summary>
        /// Creates the safety governor for a run and wires its events to the console. Training runs get a default
        /// checkpoint directory of &lt;output&gt;-checkpoints when --checkpoint-dir is not given.
        /// </summary>
        public static SafetyGovernor CreateSafetyGovernor(ModelConfiguration configuration, string? outputPath)
        {
            if (string.IsNullOrWhiteSpace(configuration.CheckpointDirectory) && !string.IsNullOrWhiteSpace(outputPath))
            {
                configuration.CheckpointDirectory = CheckpointDirectoryFor(configuration, outputPath);
            }

            SafetyGovernor governor;
            try
            {
                governor = SafetyGovernor.CreateForConfiguration(configuration);
            }
            catch (FormatException ex)
            {
                throw new CliException(ExitCodes.Usage, $"{HardwareTelemetry.FakeTelemetryEnvironmentVariable}: {ex.Message}");
            }

            governor.SafetyEvent += (_, e) => RenderSafetyEvent(e);
            return governor;
        }

        /// <summary>Prints a safety event in the console style ("! Throttling: GPU 86°C ...").</summary>
        public static void RenderSafetyEvent(SafetyEventArgs e)
        {
            string time = Ui.Dim(e.TimestampUtc.ToLocalTime().ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
            switch (e.Kind)
            {
                case SafetyEventKind.Stopping:
                case SafetyEventKind.CheckpointFailed:
                    Ui.ClearLive();
                    Ui.Line($"  {Ui.Red(Ui.Cross)} {time} {Ui.Red(e.Message)}");
                    break;
                case SafetyEventKind.Paused:
                case SafetyEventKind.StillPaused:
                case SafetyEventKind.ThrottleStarted:
                case SafetyEventKind.Warning:
                case SafetyEventKind.GenerationTimeout:
                    Ui.ClearLive();
                    Ui.Line($"  {Ui.Yellow(Ui.WarnGlyph)} {time} {Ui.Yellow(e.Message)}");
                    break;
                case SafetyEventKind.Resumed:
                case SafetyEventKind.ThrottleEnded:
                case SafetyEventKind.CooldownEnded:
                case SafetyEventKind.CheckpointSaved:
                case SafetyEventKind.PowerLimit:
                    Ui.ClearLive();
                    Ui.Line($"  {Ui.Green(Ui.Check)} {time} {e.Message}");
                    break;
                default:
                    Ui.ClearLive();
                    Ui.Line($"  {Ui.Dim(Ui.Arrow)} {time} {Ui.Dim(e.Message)}");
                    break;
            }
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
