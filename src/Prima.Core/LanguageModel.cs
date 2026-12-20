namespace Prima.Core
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Threading;
    using TorchSharp;
    using TorchSharp.Modules;
    using static TorchSharp.torch;
    using FileInfo = System.IO.FileInfo;

    /// <summary>
    /// A GPT-style language model using TorchSharp for text generation.
    /// </summary>
    public class LanguageModel : IDisposable
    {
        private readonly ModelConfiguration _configuration;
        private readonly ITokenizer _tokenizer;
        private TransformerModel? _model;
        private bool _disposed;

        /// <summary>
        /// Gets the model configuration.
        /// </summary>
        public ModelConfiguration Configuration => _configuration;

        /// <summary>
        /// Gets the tokenizer used by this model.
        /// </summary>
        public ITokenizer Tokenizer => _tokenizer;

        /// <summary>
        /// Gets a value indicating whether the model has been initialized.
        /// </summary>
        public bool IsInitialized => _model != null;

        /// <summary>
        /// Gets or sets the hardware safety governor used by training, fine-tuning and generation. When null and
        /// <see cref="AutomaticSafety"/> is true, each Train/Generate call creates one from <see cref="Configuration"/>
        /// (<see cref="Core.SafetyGovernor.CreateForConfiguration"/>) and disposes it afterwards. Set it yourself to
        /// subscribe to <see cref="Core.SafetyGovernor.SafetyEvent"/> or to supply a custom telemetry provider.
        /// </summary>
        public SafetyGovernor? SafetyGovernor { get; set; }

        /// <summary>
        /// Gets or sets whether a default <see cref="Core.SafetyGovernor"/> is created when <see cref="SafetyGovernor"/> is null (default true).
        /// </summary>
        public bool AutomaticSafety { get; set; } = true;

        /// <summary>
        /// Gets why the last training run was stopped by the safety governor (null if it was not).
        /// A checkpoint is saved before stopping when a checkpoint directory is configured.
        /// </summary>
        public string? SafetyStopReason { get; private set; }

        /// <summary>
        /// Gets the most recent checkpoint saved by the safety governor during training (periodic or safety stop).
        /// </summary>
        public string? LastCheckpointPath { get; private set; }

        /// <summary>
        /// Gets why the last generation ended early (timeout, thermal stop), or null if it ran to completion.
        /// </summary>
        public string? LastGenerationStopReason { get; private set; }

        /// <summary>
        /// Initializes a new instance of the LanguageModel class.
        /// </summary>
        /// <param name="configuration">The model configuration.</param>
        public LanguageModel(ModelConfiguration configuration)
            : this(configuration, TokenizerFactory.Create(configuration))
        {
        }

        /// <summary>
        /// Initializes a new instance of the LanguageModel class with an explicit tokenizer.
        /// </summary>
        /// <param name="configuration">The model configuration.</param>
        /// <param name="tokenizer">The tokenizer to use.</param>
        public LanguageModel(ModelConfiguration configuration, ITokenizer tokenizer)
        {
            _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
            _tokenizer = tokenizer ?? throw new ArgumentNullException(nameof(tokenizer));
            _configuration.VocabularySize = _tokenizer.VocabularySize;
        }

        /// <summary>
        /// Initializes the transformer model.
        /// </summary>
        public void Initialize()
        {
            // Initialize device management first
            DeviceManager.Initialize(_configuration.DevicePreference, _configuration.MinimumGpuMemoryMb);

            _model = new TransformerModel(_configuration, _tokenizer.EosToken);
        }

        /// <summary>
        /// Trains the model using the provided training data, processing files sequentially.
        /// Safety (throttling, pausing, periodic checkpoints, epoch cooldown, safety stop) is applied through
        /// <see cref="SafetyGovernor"/>; see <see cref="SafetyStopReason"/> after the call.
        /// </summary>
        /// <param name="dataLoader">The data loader for training data.</param>
        /// <param name="progressCallback">Optional callback for reporting training progress.</param>
        /// <param name="cancellationToken">Cancels training after the current batch.</param>
        /// <param name="progressIntervalMs">How often the progress line is refreshed.</param>
        public void Train(
            TextDataLoader dataLoader,
            Action<string>? progressCallback = null,
            System.Threading.CancellationToken cancellationToken = default,
            int progressIntervalMs = 1000)
        {
            if (dataLoader == null)
            {
                throw new ArgumentNullException(nameof(dataLoader));
            }

            if (_model == null)
            {
                Initialize();
            }

            Action<string> report = CreateReporter(progressCallback);
            int progressInterval = Math.Max(100, progressIntervalMs);
            Stopwatch totalStopwatch = Stopwatch.StartNew();
            ReportHeader(report, null);

            FileInfo[] files = dataLoader.GetTextFiles();
            report($"Found {files.Length} training file(s)");
            report("");

            using TrainingSession session = BeginSession(report);

            for (int epoch = 0; epoch < _configuration.Epochs; epoch++)
            {
                double epochLoss = 0.0;
                int totalBatchCount = 0;
                session.Epoch = epoch + 1;

                report($"Epoch {epoch + 1}/{_configuration.Epochs}");

                for (int fileIndex = 0; fileIndex < files.Length; fileIndex++)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        report("Training canceled.");
                        return;
                    }

                    FileInfo file = files[fileIndex];
                    long[] tokens = _tokenizer.EncodeWithSpecialTokens(dataLoader.LoadFile(file.FullName));
                    bool streaming = _configuration.UseStreamingBatches;
                    if (streaming)
                    {
                        TextDataLoader.ValidateOverlap(_configuration.ContextSize, _configuration.SlidingWindowOverlap);
                    }

                    int sequenceCount = TextDataLoader.CountSequences(tokens.Length, _configuration.ContextSize, streaming, _configuration.SlidingWindowOverlap);
                    if (sequenceCount == 0)
                    {
                        report($"  [{fileIndex + 1}/{files.Length}] {file.Name} - skipped (too short)");
                        continue;
                    }

                    int totalBatches = TextDataLoader.CountBatches(sequenceCount, _configuration.BatchSize);
                    string progressPrefix = FormattableString.Invariant($"  [{fileIndex + 1}/{files.Length}] {file.Name} | {file.Length:N0} bytes | {sequenceCount:N0} seq |");

                    IEnumerable<TrainingBatch> batches = streaming
                        ? TextDataLoader.CreateStreamingTrainingBatches(tokens, _configuration.ContextSize, _configuration.BatchSize, _configuration.SlidingWindowOverlap)
                        : TextDataLoader.CreateTrainingBatches(tokens, _configuration.ContextSize, _configuration.BatchSize);

                    BatchLoopOutcome outcome = RunBatches(session, batches, totalBatches, progressPrefix, totalStopwatch, progressInterval, cancellationToken, out double fileLoss, out int fileBatchCount);
                    epochLoss += fileLoss;
                    totalBatchCount += fileBatchCount;
                    if (outcome != BatchLoopOutcome.Completed)
                    {
                        return;
                    }
                }

                ReportEpochLoss(report, epoch, epochLoss, totalBatchCount);
                if (!session.CompleteEpoch(epoch + 1, cancellationToken))
                {
                    report("Training canceled.");
                    return;
                }

                report("");
            }

            report("Training complete.");
        }

        /// <summary>
        /// Trains the model using structured JSONL records. Safety is applied as in
        /// <see cref="Train(TextDataLoader, Action{string}, System.Threading.CancellationToken, int)"/>.
        /// </summary>
        /// <param name="dataLoader">The structured data loader.</param>
        /// <param name="options">Structured training options.</param>
        /// <param name="progressCallback">Optional callback for reporting training progress.</param>
        /// <param name="cancellationToken">Cancels training after the current batch.</param>
        /// <param name="progressIntervalMs">How often the progress line is refreshed.</param>
        public void Train(
            StructuredDataLoader dataLoader,
            StructuredTrainingOptions options,
            Action<string>? progressCallback = null,
            System.Threading.CancellationToken cancellationToken = default,
            int progressIntervalMs = 1000)
        {
            if (dataLoader == null)
            {
                throw new ArgumentNullException(nameof(dataLoader));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (_model == null)
            {
                Initialize();
            }

            Action<string> report = CreateReporter(progressCallback);
            int progressInterval = Math.Max(100, progressIntervalMs);
            Stopwatch totalStopwatch = Stopwatch.StartNew();
            ReportHeader(report, options.Split ?? "all");

            int recordCount = dataLoader.GetRecordCount(options.Split);
            report($"Found {recordCount} record(s)");
            report("");

            using TrainingSession session = BeginSession(report);

            for (int epoch = 0; epoch < _configuration.Epochs; epoch++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    report("Training canceled.");
                    return;
                }

                double epochLoss = 0.0;
                int totalBatchCount = 0;
                session.Epoch = epoch + 1;

                report($"Epoch {epoch + 1}/{_configuration.Epochs}");

                int recordIndex = 0;
                foreach (StructuredRecord record in dataLoader.EnumerateRecords(options.Split))
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        report("Training canceled.");
                        return;
                    }

                    string recordName = record.Id ?? record.Source ?? $"record {recordIndex + 1}";
                    long[] tokens = _tokenizer.EncodeWithSpecialTokens(dataLoader.BuildTrainingText(record, options));
                    bool streaming = _configuration.UseStreamingBatches;
                    if (streaming)
                    {
                        TextDataLoader.ValidateOverlap(_configuration.ContextSize, _configuration.SlidingWindowOverlap);
                    }

                    int sequenceCount = TextDataLoader.CountSequences(tokens.Length, _configuration.ContextSize, streaming, _configuration.SlidingWindowOverlap);
                    if (sequenceCount == 0)
                    {
                        report(
                            $"  [{recordIndex + 1}/{recordCount}] {recordName} - skipped (too short)");
                        recordIndex++;
                        continue;
                    }

                    int totalBatches = TextDataLoader.CountBatches(sequenceCount, _configuration.BatchSize);
                    string progressPrefix = FormattableString.Invariant($"  [{recordIndex + 1}/{recordCount}] {recordName} | {sequenceCount:N0} seq |");

                    IEnumerable<TrainingBatch> batches = streaming
                        ? TextDataLoader.CreateStreamingTrainingBatches(tokens, _configuration.ContextSize, _configuration.BatchSize, _configuration.SlidingWindowOverlap)
                        : TextDataLoader.CreateTrainingBatches(tokens, _configuration.ContextSize, _configuration.BatchSize);

                    BatchLoopOutcome outcome = RunBatches(session, batches, totalBatches, progressPrefix, totalStopwatch, progressInterval, cancellationToken, out double recordLoss, out int recordBatchCount);
                    epochLoss += recordLoss;
                    totalBatchCount += recordBatchCount;
                    if (outcome != BatchLoopOutcome.Completed)
                    {
                        return;
                    }

                    recordIndex++;
                }

                ReportEpochLoss(report, epoch, epochLoss, totalBatchCount);
                if (!session.CompleteEpoch(epoch + 1, cancellationToken))
                {
                    report("Training canceled.");
                    return;
                }

                report("");
            }

            report("Training complete.");
        }

        private enum BatchLoopOutcome
        {
            Completed,
            Cancelled,
            SafetyStop
        }

        /// <summary>
        /// Per-run state shared by both Train overloads: optimizer, governor and step counter.
        /// </summary>
        private sealed class TrainingSession : IDisposable
        {
            public TrainingSession(LanguageModel owner, Action<string> report, optim.Optimizer optimizer, SafetyGovernor? governor, bool ownsGovernor)
            {
                Owner = owner;
                Report = report;
                Optimizer = optimizer;
                Governor = governor;
                OwnsGovernor = ownsGovernor;
            }

            public LanguageModel Owner { get; }

            public Action<string> Report { get; }

            public optim.Optimizer Optimizer { get; }

            public SafetyGovernor? Governor { get; }

            public bool OwnsGovernor { get; }

            public int Epoch { get; set; }

            public long GlobalStep { get; set; }

            public bool CompleteEpoch(int epoch, CancellationToken cancellationToken)
            {
                if (Governor == null)
                {
                    if (Owner._configuration.GcBetweenEpochs)
                    {
                        GC.Collect();
                    }

                    return !cancellationToken.IsCancellationRequested;
                }

                return Governor.CompleteEpoch(epoch, Owner._configuration.Epochs, cancellationToken);
            }

            public void Dispose()
            {
                if (OwnsGovernor)
                {
                    Governor?.Dispose();
                }
            }
        }

        private TrainingSession BeginSession(Action<string> report)
        {
            SafetyStopReason = null;
            LastCheckpointPath = null;
            optim.Optimizer optimizer = optim.AdamW(_model!.parameters(), lr: _configuration.LearningRate);
            _model.train();

            SafetyGovernor? governor = SafetyGovernor;
            bool owns = false;
            if (governor == null && AutomaticSafety)
            {
                governor = Core.SafetyGovernor.CreateForConfiguration(_configuration);
                owns = true;
            }

            return new TrainingSession(this, report, optimizer, governor, owns);
        }

        private BatchLoopOutcome RunBatches(
            TrainingSession session,
            IEnumerable<TrainingBatch> batches,
            int totalBatches,
            string progressPrefix,
            Stopwatch totalStopwatch,
            int progressInterval,
            CancellationToken cancellationToken,
            out double unitLoss,
            out int unitBatchCount)
        {
            Action<string> report = session.Report;
            report(
                FormattableString.Invariant($"\r{progressPrefix} 0/{totalBatches:N0} (0%) | file {FormatElapsed(TimeSpan.Zero)} | run {FormatElapsed(totalStopwatch.Elapsed)}"));

            Stopwatch unitStopwatch = Stopwatch.StartNew();
            double loss = 0.0;
            int batchCount = 0;
            int batchIndex = 0;

            System.Threading.Timer? progressTimer = null;
            try
            {
                progressTimer = StartProgressTimer(
                    report,
                    progressInterval,
                    () => Volatile.Read(ref batchIndex),
                    totalBatches,
                    progressPrefix,
                    () => unitStopwatch.Elapsed,
                    () => totalStopwatch.Elapsed);

                foreach (TrainingBatch batch in batches)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        report("Training canceled.");
                        unitLoss = loss;
                        unitBatchCount = batchCount;
                        return BatchLoopOutcome.Cancelled;
                    }

                    if (session.Governor != null)
                    {
                        SafetyCheckResult check = session.Governor.CheckStep(
                            new SafetyStepContext(session.Epoch, _configuration.Epochs, session.GlobalStep),
                            cancellationToken);

                        if (check.CheckpointDue)
                        {
                            SaveSafetyCheckpoint(session, "periodic", "periodic");
                        }

                        if (check.Stop)
                        {
                            SafetyStopReason = check.StopReason ?? "safety stop";
                            SaveSafetyCheckpoint(session, "safety-stop", "safety stop");
                            report($"Training stopped for safety: {SafetyStopReason}");
                            unitLoss = loss;
                            unitBatchCount = batchCount;
                            return BatchLoopOutcome.SafetyStop;
                        }

                        if (cancellationToken.IsCancellationRequested)
                        {
                            report("Training canceled.");
                            unitLoss = loss;
                            unitBatchCount = batchCount;
                            return BatchLoopOutcome.Cancelled;
                        }
                    }

                    loss += TrainStep(session.Optimizer, batch);
                    batchCount++;
                    Interlocked.Increment(ref batchIndex);
                    session.GlobalStep++;
                }
            }
            finally
            {
                progressTimer?.Dispose();
            }

            unitStopwatch.Stop();
            double avgLoss = batchCount > 0 ? loss / batchCount : 0.0;
            report(
                FormattableString.Invariant($"\r{progressPrefix} {batchCount:N0}/{totalBatches:N0} (100%) | loss: {avgLoss:F4} | file {FormatElapsed(unitStopwatch.Elapsed)} | run {FormatElapsed(totalStopwatch.Elapsed)}\n"));

            unitLoss = loss;
            unitBatchCount = batchCount;
            return BatchLoopOutcome.Completed;
        }

        private float TrainStep(optim.Optimizer optimizer, TrainingBatch batch)
        {
            optimizer.zero_grad();

            // Create tensors from batch data on the correct device
            using Tensor inputs = tensor(batch.Inputs, dtype: ScalarType.Int64, device: DeviceManager.CurrentDevice);
            using Tensor targets = tensor(batch.Targets, dtype: ScalarType.Int64, device: DeviceManager.CurrentDevice);

            // Forward pass
            using Tensor logits = _model!.forward(inputs);

            // Reshape for cross-entropy loss
            // logits: [batch, seq, vocab] -> [batch * seq, vocab]
            // targets: [batch, seq] -> [batch * seq]
            long batchSize = logits.shape[0];
            long seqLen = logits.shape[1];
            long vocabSize = logits.shape[2];

            using Tensor logitsFlat = logits.view(batchSize * seqLen, vocabSize);
            using Tensor targetsFlat = targets.view(batchSize * seqLen);

            // Compute cross-entropy loss, then backward pass and optimizer step
            using Tensor loss = nn.functional.cross_entropy(logitsFlat, targetsFlat);
            loss.backward();
            optimizer.step();

            return loss.item<float>();
        }

        private void SaveSafetyCheckpoint(TrainingSession session, string kind, string reason)
        {
            SafetyGovernor governor = session.Governor!;
            string? root = governor.CheckpointDirectory ?? _configuration.CheckpointDirectory;
            if (string.IsNullOrWhiteSpace(root))
            {
                if (kind != "periodic")
                {
                    governor.ReportCheckpointFailed("no checkpoint directory configured; the caller should save the model", session.Epoch, session.GlobalStep);
                }

                return;
            }

            string directory = Path.Combine(root, $"{SanitizeFileName(_configuration.ModelName)}-epoch{session.Epoch}-step{session.GlobalStep}-{kind}");
            try
            {
                SafetyStatistics stats = governor.Statistics;
                TrainingCheckpointMetadata metadata = new TrainingCheckpointMetadata
                {
                    ModelName = _configuration.ModelName,
                    Epoch = session.Epoch,
                    TotalEpochs = _configuration.Epochs,
                    GlobalStep = session.GlobalStep,
                    Configuration = _configuration,
                    LastGpuTemperature = governor.LastSnapshot?.TemperatureCelsius is double last ? (int)Math.Round(last) : null,
                    PeakGpuTemperature = stats.PeakTemperatureCelsius is double peak ? (int)Math.Round(peak) : null,
                    ThermalThrottleCount = stats.ThrottleEvents,
                    TotalThrottleTimeSeconds = stats.ThrottleTime.TotalSeconds,
                    ThermalCriticalCount = stats.Pauses,
                    IsThermalCheckpoint = kind != "periodic",
                    ThermalState = governor.State.ToString(),
                    AbortReason = kind == "periodic" ? null : SafetyStopReason
                };

                if (session.Optimizer is OptimizerHelper helper)
                {
                    TrainingCheckpoint.Save(directory, this, helper, metadata);
                }
                else
                {
                    Directory.CreateDirectory(directory);
                    Save(Path.Combine(directory, metadata.ModelFile));
                }

                // Metadata beside model.bin so the checkpoint can be loaded by Prima.Inference / Prima.FineTuning.
                ModelSerializer.SaveMetadata(this, Path.Combine(directory, Path.ChangeExtension(metadata.ModelFile, ".json")));
                LastCheckpointPath = directory;
                governor.ReportCheckpoint(directory, reason, session.Epoch, session.GlobalStep);

                if (kind == "periodic")
                {
                    PrunePeriodicCheckpoints(root, Math.Max(1, governor.Options.CheckpointsToKeep));
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException || ex is ExternalException)
            {
                governor.ReportCheckpointFailed(ex.Message, session.Epoch, session.GlobalStep);
            }
        }

        private void PrunePeriodicCheckpoints(string root, int keep)
        {
            string prefix = SanitizeFileName(_configuration.ModelName) + "-epoch";
            DirectoryInfo[] periodic = new DirectoryInfo(root)
                .GetDirectories(prefix + "*-periodic")
                .OrderByDescending(d => CheckpointStep(d.Name))
                .ThenByDescending(d => d.CreationTimeUtc)
                .ToArray();

            foreach (DirectoryInfo old in periodic.Skip(keep))
            {
                try
                {
                    old.Delete(recursive: true);
                }
                catch (IOException)
                {
                    // Best effort.
                }
                catch (UnauthorizedAccessException)
                {
                    // Best effort.
                }
            }
        }

        private static long CheckpointStep(string directoryName)
        {
            const string marker = "-step";
            int start = directoryName.LastIndexOf(marker, StringComparison.Ordinal);
            if (start < 0)
            {
                return -1;
            }

            start += marker.Length;
            int end = directoryName.IndexOf('-', start);
            string digits = end > start ? directoryName.Substring(start, end - start) : directoryName.Substring(start);
            return long.TryParse(digits, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long step) ? step : -1;
        }

        private static string SanitizeFileName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            string clean = new string((name ?? "model").Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '_' : c).ToArray());
            return string.IsNullOrEmpty(clean) ? "model" : clean;
        }

        private Action<string> CreateReporter(Action<string>? progressCallback)
        {
            object progressLock = new object();
            return message =>
            {
                if (progressCallback == null)
                {
                    return;
                }

                lock (progressLock)
                {
                    progressCallback(message);
                }
            };
        }

        private void ReportHeader(Action<string> report, string? structuredSplit)
        {
            report($"Initializing training for '{_configuration.ModelName}'...");
            report($"  Device: {DeviceManager.DeviceDescription}");
            report($"  Vocabulary size: {_configuration.VocabularySize}");
            report($"  Embedding dimension: {_configuration.EmbeddingDimension}");
            report($"  Number of heads: {_configuration.NumberOfHeads}");
            report($"  Number of layers: {_configuration.NumberOfLayers}");
            report($"  Context size: {_configuration.ContextSize}");
            if (structuredSplit != null)
            {
                report($"  Structured split: {structuredSplit}");
            }

            report("");
        }

        private static void ReportEpochLoss(Action<string> report, int epoch, double epochLoss, int totalBatchCount)
        {
            if (totalBatchCount > 0)
            {
                double avgEpochLoss = epochLoss / totalBatchCount;
                report(FormattableString.Invariant($"  Epoch {epoch + 1} complete - Average Loss: {avgEpochLoss:F4}"));
            }
        }

        private static System.Threading.Timer? StartProgressTimer(
            Action<string> report,
            int intervalMs,
            Func<int> getBatchIndex,
            int totalBatches,
            string progressPrefix,
            Func<TimeSpan> fileElapsed,
            Func<TimeSpan> runElapsed)
        {
            if (intervalMs <= 0)
            {
                return null;
            }

            return new System.Threading.Timer(
                _ =>
                {
                    int batchIndex = getBatchIndex();
                    double percent = totalBatches > 0
                        ? Math.Min(1.0, batchIndex / (double)totalBatches)
                        : 1.0;
                    report(
                        FormattableString.Invariant($"\r{progressPrefix} {batchIndex:N0}/{totalBatches:N0} ({percent * 100:F0}%) | file {FormatElapsed(fileElapsed())} | run {FormatElapsed(runElapsed())}"));
                },
                null,
                intervalMs,
                intervalMs);
        }

        private static string FormatElapsed(TimeSpan elapsed)
        {
            if (elapsed.TotalHours >= 1)
            {
                return $"{(int)elapsed.TotalHours}:{elapsed.Minutes:00}:{elapsed.Seconds:00}";
            }

            return $"{elapsed.Minutes}:{elapsed.Seconds:00}";
        }

        /// <summary>
        /// Generates text based on a prompt.
        /// </summary>
        /// <param name="prompt">The input prompt text.</param>
        /// <param name="maxLength">The maximum number of tokens to generate.</param>
        /// <param name="temperature">Sampling temperature (higher = more random).</param>
        /// <returns>The generated text.</returns>
        public string Generate(string prompt, int maxLength = 1024, float temperature = 1.0f)
        {
            return Generate(prompt, maxLength, temperature, CancellationToken.None);
        }

        /// <summary>
        /// Generates text based on a prompt, honoring the safety governor (timeout, tokens-per-second cap,
        /// thermal checks) and cancellation. See <see cref="LastGenerationStopReason"/> if output ends early.
        /// </summary>
        /// <param name="prompt">The input prompt text.</param>
        /// <param name="maxLength">The maximum number of tokens to generate.</param>
        /// <param name="temperature">Sampling temperature (higher = more random).</param>
        /// <param name="cancellationToken">Stops generation before the next token.</param>
        /// <returns>The prompt followed by the generated text.</returns>
        public string Generate(string prompt, int maxLength, float temperature, CancellationToken cancellationToken)
        {
            long[] promptTokens = PrepareGeneration(prompt);
            List<long> result = new List<long>(promptTokens);
            result.AddRange(GenerateTokens(promptTokens, maxLength, temperature, cancellationToken));
            return _tokenizer.Decode(result.ToArray());
        }

        /// <summary>
        /// Generates text based on a prompt with streaming output.
        /// </summary>
        /// <param name="prompt">The input prompt text.</param>
        /// <param name="maxLength">The maximum number of tokens to generate.</param>
        /// <param name="temperature">Sampling temperature (higher = more random).</param>
        /// <returns>An enumerable of generated token strings as they are produced.</returns>
        public IEnumerable<string> GenerateStreaming(string prompt, int maxLength = 1024, float temperature = 1.0f)
        {
            return GenerateStreaming(prompt, maxLength, temperature, CancellationToken.None);
        }

        /// <summary>
        /// Generates text with streaming output, honoring the safety governor and cancellation.
        /// </summary>
        /// <param name="prompt">The input prompt text.</param>
        /// <param name="maxLength">The maximum number of tokens to generate.</param>
        /// <param name="temperature">Sampling temperature (higher = more random).</param>
        /// <param name="cancellationToken">Stops generation before the next token.</param>
        /// <returns>An enumerable of generated token strings as they are produced.</returns>
        public IEnumerable<string> GenerateStreaming(string prompt, int maxLength, float temperature, CancellationToken cancellationToken)
        {
            long[] promptTokens = PrepareGeneration(prompt);
            return GenerateTokens(promptTokens, maxLength, temperature, cancellationToken).Select(token => _tokenizer.DecodeToken(token));
        }

        /// <summary>
        /// Generates text based on a prompt with a callback for each token.
        /// </summary>
        /// <param name="prompt">The input prompt text.</param>
        /// <param name="onToken">Callback invoked for each generated token string.</param>
        /// <param name="maxLength">The maximum number of tokens to generate.</param>
        /// <param name="temperature">Sampling temperature (higher = more random).</param>
        /// <returns>The complete generated text.</returns>
        public string GenerateWithCallback(string prompt, Action<string> onToken, int maxLength = 1024, float temperature = 1.0f)
        {
            return GenerateWithCallback(prompt, onToken, maxLength, temperature, CancellationToken.None);
        }

        /// <summary>
        /// Generates text with a callback for each token, honoring the safety governor and cancellation.
        /// </summary>
        /// <param name="prompt">The input prompt text.</param>
        /// <param name="onToken">Callback invoked for each generated token string.</param>
        /// <param name="maxLength">The maximum number of tokens to generate.</param>
        /// <param name="temperature">Sampling temperature (higher = more random).</param>
        /// <param name="cancellationToken">Stops generation before the next token.</param>
        /// <returns>The complete generated text.</returns>
        public string GenerateWithCallback(string prompt, Action<string> onToken, int maxLength, float temperature, CancellationToken cancellationToken)
        {
            if (onToken == null)
            {
                throw new ArgumentNullException(nameof(onToken));
            }

            long[] promptTokens = PrepareGeneration(prompt);
            StringBuilder result = new StringBuilder(prompt);
            foreach (long token in GenerateTokens(promptTokens, maxLength, temperature, cancellationToken))
            {
                string s = _tokenizer.DecodeToken(token);
                result.Append(s);
                onToken(s);
            }

            return result.ToString();
        }

        private long[] PrepareGeneration(string prompt)
        {
            if (_model == null)
            {
                throw new InvalidOperationException("Model has not been initialized. Call Initialize() or Train() first.");
            }

            if (string.IsNullOrEmpty(prompt))
            {
                throw new ArgumentNullException(nameof(prompt));
            }

            return _tokenizer.Encode(prompt);
        }

        /// <summary>
        /// The one generation loop: yields new tokens (not the prompt), asking the safety governor before each one.
        /// </summary>
        private IEnumerable<long> GenerateTokens(long[] promptTokens, int maxLength, float temperature, CancellationToken cancellationToken)
        {
            LastGenerationStopReason = null;
            SafetyGovernor? governor = SafetyGovernor;
            bool owns = false;
            if (governor == null && AutomaticSafety)
            {
                // Generation never writes checkpoints, and must not append to a training run's thermal log
                // recorded in the model's metadata.
                governor = Core.SafetyGovernor.CreateForConfiguration(_configuration, useConfiguredPaths: false);
                owns = true;
            }

            try
            {
                governor?.BeginGeneration();
                using IEnumerator<long> tokens = _model!.GenerateStreaming(promptTokens, maxLength, temperature).Skip(promptTokens.Length).GetEnumerator();
                int produced = 0;
                while (true)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        LastGenerationStopReason = "cancelled";
                        yield break;
                    }

                    if (governor != null)
                    {
                        SafetyCheckResult check = governor.CheckToken(produced, cancellationToken);
                        if (check.Stop)
                        {
                            LastGenerationStopReason = check.StopReason ?? "safety stop";
                            yield break;
                        }
                    }

                    if (!tokens.MoveNext())
                    {
                        yield break;
                    }

                    produced++;
                    yield return tokens.Current;
                }
            }
            finally
            {
                governor?.EndGeneration();
                if (owns)
                {
                    governor?.Dispose();
                }
            }
        }

        /// <summary>
        /// Saves the trained model to the specified file path.
        /// </summary>
        /// <param name="filePath">The path where the model should be saved.</param>
        public void Save(string filePath)
        {
            if (_model == null)
            {
                throw new InvalidOperationException("Model has not been initialized.");
            }

            if (string.IsNullOrEmpty(filePath))
            {
                throw new ArgumentNullException(nameof(filePath));
            }

            string? directory = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            _model.save(filePath);
        }

        /// <summary>
        /// Loads a trained model from the specified file path.
        /// </summary>
        /// <param name="filePath">The path to the saved model.</param>
        public void Load(string filePath)
        {
            if (string.IsNullOrEmpty(filePath))
            {
                throw new ArgumentNullException(nameof(filePath));
            }

            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException($"Model file not found: {filePath}");
            }

            if (_model == null)
            {
                Initialize();
            }

            _model!.load(filePath);

            // Move model to the current device after loading
            _model.to(DeviceManager.CurrentDevice);
        }

        /// <summary>
        /// Gets the internal transformer model for direct access.
        /// </summary>
        /// <returns>The transformer model.</returns>
        /// <exception cref="InvalidOperationException">Thrown if the model has not been initialized.</exception>
        public TransformerModel GetTransformerModel()
        {
            if (_model == null)
            {
                throw new InvalidOperationException("Model has not been initialized. Call Initialize() or Train() first.");
            }

            return _model;
        }

        /// <summary>
        /// Exports the model to GGUF (llama.cpp "gpt2" architecture) for use with llama.cpp and compatible inference engines.
        /// </summary>
        /// <param name="outputPath">The path for the output .gguf file.</param>
        /// <param name="quantization">The storage type for weight matrices: F32, F16 (default), Q8_0 or Q4_0.</param>
        /// <exception cref="NotSupportedException">The model uses a tokenizer llama.cpp cannot reproduce (the word tokenizer).</exception>
        public void ExportToGguf(string outputPath, Export.GgufConstants.GgmlType quantization = Export.GgufConstants.GgmlType.F16)
        {
            if (_model == null)
            {
                throw new InvalidOperationException("Model has not been initialized. Call Initialize() or Train() first.");
            }

            var exporter = new Export.GgufExporter(_model, _configuration, quantization, _tokenizer);
            exporter.Export(outputPath);
        }

        /// <summary>
        /// Exports the model to a standard ONNX model (input_ids int64 [batch, sequence] to logits float32 [batch, sequence, vocabulary]).
        /// </summary>
        /// <param name="outputPath">The path for the output .onnx file.</param>
        /// <param name="opsetVersion">The ONNX opset version, 13 to 21 (default: 17).</param>
        public void ExportToOnnx(string outputPath, int opsetVersion = Export.OnnxExporter.DefaultOpsetVersion)
        {
            if (_model == null)
            {
                throw new InvalidOperationException("Model has not been initialized. Call Initialize() or Train() first.");
            }

            var exporter = new Export.OnnxExporter(_model, _configuration, _tokenizer);
            exporter.Export(outputPath, opsetVersion);
        }

        /// <summary>
        /// Generates a continuation of <paramref name="prompt"/> with full sampling control
        /// (temperature, top-k, top-p, repetition penalty).
        /// </summary>
        /// <param name="prompt">The input prompt text.</param>
        /// <param name="options">Sampling options.</param>
        /// <returns>The original prompt followed by the generated text.</returns>
        public string Generate(string prompt, GenerationOptions options)
        {
            StringBuilder result = new StringBuilder(prompt ?? throw new ArgumentNullException(nameof(prompt)));
            foreach (GeneratedToken token in GenerateTokens(prompt, options))
            {
                result.Append(token.Text);
            }

            return result.ToString();
        }

        /// <summary>
        /// Generates a continuation of <paramref name="prompt"/> one token at a time, with full sampling control
        /// (temperature, top-k, top-p, repetition penalty).
        /// </summary>
        /// <remarks>
        /// Each item carries the token ID and the text it adds, decoded so that concatenating the texts gives the same
        /// result as decoding the whole sequence: word tokens are spaced correctly and multi-byte characters are not split.
        /// An empty prompt starts from the beginning-of-sequence token.
        /// </remarks>
        /// <param name="prompt">The input prompt text (may be empty).</param>
        /// <param name="options">Sampling options.</param>
        /// <returns>The generated tokens, not including the prompt.</returns>
        public IEnumerable<GeneratedToken> GenerateTokens(string prompt, GenerationOptions options)
        {
            if (_model == null)
            {
                throw new InvalidOperationException("Model has not been initialized. Call Initialize() or Train() first.");
            }

            if (prompt == null)
            {
                throw new ArgumentNullException(nameof(prompt));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            options.Validate();
            return GovernedGeneration(GenerateTokensIterator(_model, prompt, options));
        }

        /// <summary>
        /// Wraps a token stream so the safety governor is consulted before each token, exactly as in the
        /// temperature-only generation loop (rate cap, timeout, thermal throttle/pause/stop).
        /// </summary>
        private IEnumerable<GeneratedToken> GovernedGeneration(IEnumerable<GeneratedToken> source)
        {
            LastGenerationStopReason = null;
            SafetyGovernor? governor = SafetyGovernor;
            bool owns = false;
            if (governor == null && AutomaticSafety)
            {
                governor = Core.SafetyGovernor.CreateForConfiguration(_configuration, useConfiguredPaths: false);
                owns = true;
            }

            try
            {
                governor?.BeginGeneration();
                using IEnumerator<GeneratedToken> tokens = source.GetEnumerator();
                int produced = 0;
                while (true)
                {
                    if (governor != null)
                    {
                        SafetyCheckResult check = governor.CheckToken(produced, CancellationToken.None);
                        if (check.Stop)
                        {
                            LastGenerationStopReason = check.StopReason ?? "safety stop";
                            yield break;
                        }
                    }

                    if (!tokens.MoveNext())
                    {
                        yield break;
                    }

                    produced++;
                    yield return tokens.Current;
                }
            }
            finally
            {
                governor?.EndGeneration();
                if (owns)
                {
                    governor?.Dispose();
                }
            }
        }

        private IEnumerable<GeneratedToken> GenerateTokensIterator(TransformerModel model, string prompt, GenerationOptions options)
        {
            const int DecodeTailTokens = 16;
            const int MaxPendingTokens = 3;

            long[] promptTokens = _tokenizer.Encode(prompt);
            List<long> context = new List<long>(promptTokens.Length + Math.Min(options.MaxNewTokens, 4096) + 1);
            if (promptTokens.Length == 0)
            {
                context.Add(_tokenizer.BosToken);
            }
            else
            {
                context.AddRange(promptTokens);
            }

            Random random = options.Seed.HasValue ? new Random(options.Seed.Value) : new Random();

            // Decode against a short tail of the prompt so spacing (word tokenizer) and multi-byte
            // characters (byte tokenizer) come out the same as decoding the whole sequence.
            List<long> decodeWindow = new List<long>();
            for (int i = Math.Max(0, promptTokens.Length - DecodeTailTokens); i < promptTokens.Length; i++)
            {
                decodeWindow.Add(promptTokens[i]);
            }

            string decoded = _tokenizer.Decode(decodeWindow.ToArray());
            string latest = decoded;
            int pending = 0;

            for (int i = 0; i < options.MaxNewTokens; i++)
            {
                float[] logits = model.GetNextTokenLogits(context);
                long next = TokenSampler.SampleNextToken(logits, context, options, random);

                if (options.StopAtEndOfSequence && next == _tokenizer.EosToken)
                {
                    // Flush any text held back while waiting for the rest of a multi-byte character.
                    string tail = pending > 0 && latest.StartsWith(decoded, StringComparison.Ordinal)
                        ? latest.Substring(decoded.Length)
                        : string.Empty;
                    if (options.IncludeSpecialTokens)
                    {
                        tail += _tokenizer.DecodeToken(next);
                    }

                    if (tail.Length > 0)
                    {
                        yield return new GeneratedToken(next, tail);
                    }

                    yield break;
                }

                context.Add(next);

                if (IsSpecialToken(next))
                {
                    yield return new GeneratedToken(next, options.IncludeSpecialTokens ? _tokenizer.DecodeToken(next) : string.Empty);
                    continue;
                }

                decodeWindow.Add(next);
                string full = _tokenizer.Decode(decodeWindow.ToArray());
                latest = full;

                // An incomplete UTF-8 sequence decodes to U+FFFD; wait for the rest of the character
                // (but never hold text back on the last token).
                bool isLastToken = i == options.MaxNewTokens - 1;
                if (full.Length > 0 && full[full.Length - 1] == '\uFFFD' && pending < MaxPendingTokens && !isLastToken)
                {
                    pending++;
                    yield return new GeneratedToken(next, string.Empty);
                    continue;
                }

                pending = 0;
                string piece = full.StartsWith(decoded, StringComparison.Ordinal)
                    ? full.Substring(decoded.Length)
                    : _tokenizer.DecodeToken(next);
                decoded = full;
                yield return new GeneratedToken(next, piece);
            }
        }

        private bool IsSpecialToken(long token)
        {
            return token == _tokenizer.PadToken
                || token == _tokenizer.BosToken
                || token == _tokenizer.EosToken
                || _tokenizer.Decode(new[] { token }).Length == 0;
        }

        /// <summary>
        /// Disposes the model and releases resources.
        /// </summary>
        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// Disposes the model and releases resources.
        /// </summary>
        /// <param name="disposing">True if disposing managed resources.</param>
        protected virtual void Dispose(bool disposing)
        {
            if (!_disposed)
            {
                if (disposing)
                {
                    _model?.Dispose();
                }

                _disposed = true;
            }
        }
    }
}
