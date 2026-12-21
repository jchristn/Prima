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
        /// Gets or sets a checkpoint folder for the next <c>Train</c> call to continue from, or null to start normally.
        /// Training restores the weights, optimizer and CPU random state and skips the batches already done, so on the
        /// CPU the result is the same as if the run had never stopped. (GPU random state, used by dropout, is not saved.)
        /// The model shape, tokenizer, batch settings and data must match; see <see cref="TrainingCheckpoint.DescribeConflict"/>.
        /// Cleared once training starts.
        /// </summary>
        public string? ResumeFromCheckpoint { get; set; }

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

            if (_model == null)
            {
                DeviceManager.ModelLoaded();
            }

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

            using TrainingSession session = BeginSession(
                report,
                () => TrainingDataFingerprint.Compute(dataLoader),
                () => files.Sum(f => (long)CountBatches(dataLoader.LoadFile(f.FullName))));

            for (int epoch = session.StartEpoch; epoch < _configuration.Epochs; epoch++)
            {
                session.BeginEpoch(epoch + 1);

                report($"Epoch {epoch + 1}/{_configuration.Epochs}");

                for (int fileIndex = 0; fileIndex < files.Length; fileIndex++)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        CancelTraining(session);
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
                    if (session.SkipUnit(totalBatches))
                    {
                        continue;
                    }

                    string progressPrefix = FormattableString.Invariant($"  [{fileIndex + 1}/{files.Length}] {file.Name} | {file.Length:N0} bytes | {sequenceCount:N0} seq |");

                    IEnumerable<TrainingBatch> batches = streaming
                        ? TextDataLoader.CreateStreamingTrainingBatches(tokens, _configuration.ContextSize, _configuration.BatchSize, _configuration.SlidingWindowOverlap)
                        : TextDataLoader.CreateTrainingBatches(tokens, _configuration.ContextSize, _configuration.BatchSize);

                    BatchLoopOutcome outcome = RunBatches(session, batches, totalBatches, progressPrefix, totalStopwatch, progressInterval, cancellationToken);
                    if (outcome != BatchLoopOutcome.Completed)
                    {
                        return;
                    }
                }

                ReportEpochLoss(report, epoch, session.EpochLoss, session.EpochBatches);
                if (!session.CompleteEpoch(epoch + 1, cancellationToken))
                {
                    CancelTraining(session);
                    return;
                }

                report("");
            }

            FinishTraining(session);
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

            using TrainingSession session = BeginSession(
                report,
                () => TrainingDataFingerprint.Compute(dataLoader, options),
                () => dataLoader.EnumerateRecords(options.Split).Sum(r => (long)CountBatches(dataLoader.BuildTrainingText(r, options))));

            for (int epoch = session.StartEpoch; epoch < _configuration.Epochs; epoch++)
            {
                session.BeginEpoch(epoch + 1);

                report($"Epoch {epoch + 1}/{_configuration.Epochs}");

                int recordIndex = 0;
                foreach (StructuredRecord record in dataLoader.EnumerateRecords(options.Split))
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        CancelTraining(session);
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
                    if (session.SkipUnit(totalBatches))
                    {
                        recordIndex++;
                        continue;
                    }

                    string progressPrefix = FormattableString.Invariant($"  [{recordIndex + 1}/{recordCount}] {recordName} | {sequenceCount:N0} seq |");

                    IEnumerable<TrainingBatch> batches = streaming
                        ? TextDataLoader.CreateStreamingTrainingBatches(tokens, _configuration.ContextSize, _configuration.BatchSize, _configuration.SlidingWindowOverlap)
                        : TextDataLoader.CreateTrainingBatches(tokens, _configuration.ContextSize, _configuration.BatchSize);

                    BatchLoopOutcome outcome = RunBatches(session, batches, totalBatches, progressPrefix, totalStopwatch, progressInterval, cancellationToken);
                    if (outcome != BatchLoopOutcome.Completed)
                    {
                        return;
                    }

                    recordIndex++;
                }

                ReportEpochLoss(report, epoch, session.EpochLoss, session.EpochBatches);
                if (!session.CompleteEpoch(epoch + 1, cancellationToken))
                {
                    CancelTraining(session);
                    return;
                }

                report("");
            }

            FinishTraining(session);
        }

        private enum BatchLoopOutcome
        {
            Completed,
            Cancelled,
            SafetyStop
        }

        /// <summary>
        /// The loss of the batches since the last progress report. Training adds to it; the progress timer reads it.
        /// </summary>
        private sealed class LossWindow
        {
            private readonly object _lock = new object();
            private double _sum;
            private int _count;

            public void Add(double loss)
            {
                lock (_lock)
                {
                    _sum += loss;
                    _count++;
                }
            }

            /// <summary>Returns the average since the last call and starts over, or null when no batch has finished.</summary>
            public double? Take()
            {
                lock (_lock)
                {
                    double? average = _count > 0 ? _sum / _count : null;
                    _sum = 0;
                    _count = 0;
                    return average;
                }
            }
        }

        /// <summary>
        /// Per-run state shared by both Train overloads: optimizer, governor and step counter.
        /// </summary>
        private sealed class TrainingSession : IDisposable
        {
            private long _stepsToSkip;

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

            public int Epoch { get; private set; }

            public long GlobalStep { get; set; }

            /// <summary>The first epoch to run (0-based); above 0 only when resuming.</summary>
            public int StartEpoch { get; private set; }

            public double EpochLoss { get; private set; }

            public int EpochBatches { get; private set; }

            public string RunId { get; private set; } = Guid.NewGuid().ToString("N");

            public string? DataFingerprint { get; set; }

            public string? OwnCheckpointRoot { get; set; }

            /// <summary>Folders holding this run's checkpoints: its own, and the one it was resumed from.</summary>
            public HashSet<string> CheckpointRoots { get; } = new HashSet<string>(StringComparer.Ordinal);

            /// <summary>The step of the newest checkpoint, so stopping does not save the same state twice.</summary>
            public long? LastCheckpointStep { get; set; }

            /// <summary>Batches of the current file or record that were trained before resuming.</summary>
            public int BatchesToSkip { get; private set; }

            public void ResumeAt(TrainingCheckpoint checkpoint, long stepsPerEpoch)
            {
                TrainingCheckpointMetadata metadata = checkpoint.Metadata;
                GlobalStep = metadata.GlobalStep;
                LastCheckpointStep = metadata.GlobalStep;
                RunId = metadata.RunId ?? RunId;
                StartEpoch = (int)Math.Min(int.MaxValue, metadata.GlobalStep / stepsPerEpoch);
                _stepsToSkip = metadata.GlobalStep % stepsPerEpoch;
                if (metadata.EpochBatchCount == _stepsToSkip)
                {
                    // Keep the interrupted epoch's average loss covering the whole epoch.
                    EpochLoss = metadata.EpochLossSum;
                    EpochBatches = metadata.EpochBatchCount;
                }
            }

            public void BeginEpoch(int epoch)
            {
                Epoch = epoch;
                if (_stepsToSkip == 0)
                {
                    EpochLoss = 0;
                    EpochBatches = 0;
                }
            }

            /// <summary>
            /// Returns true if every batch of the next file or record was trained before resuming; otherwise sets
            /// <see cref="BatchesToSkip"/> for it.
            /// </summary>
            public bool SkipUnit(int batches)
            {
                if (_stepsToSkip >= batches)
                {
                    _stepsToSkip -= batches;
                    return true;
                }

                BatchesToSkip = (int)_stepsToSkip;
                _stepsToSkip = 0;
                return false;
            }

            public void CompleteStep(double loss)
            {
                EpochLoss += loss;
                EpochBatches++;
                GlobalStep++;
            }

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

        private TrainingSession BeginSession(Action<string> report, Func<string> computeFingerprint, Func<long> countStepsPerEpoch)
        {
            SafetyStopReason = null;
            LastCheckpointPath = null;
            string? resumeFrom = ResumeFromCheckpoint;
            ResumeFromCheckpoint = null;
            TrainingCheckpoint? checkpoint = resumeFrom != null ? TrainingCheckpoint.Load(resumeFrom) : null;
            string? checkpointRoot = SafetyGovernor?.CheckpointDirectory ?? _configuration.CheckpointDirectory;
            string? fingerprint = checkpoint != null || !string.IsNullOrWhiteSpace(checkpointRoot) ? computeFingerprint() : null;
            if (checkpoint?.DescribeConflict(_configuration, _tokenizer, fingerprint) is string conflict)
            {
                throw new InvalidOperationException($"Cannot resume from {resumeFrom}: {conflict}.");
            }

            if (checkpoint != null)
            {
                Load(checkpoint.ModelPath);
            }

            optim.Optimizer optimizer = optim.AdamW(_model!.parameters(), lr: _configuration.LearningRate);
            _model.train();

            SafetyGovernor? governor = SafetyGovernor;
            bool owns = false;
            if (governor == null && AutomaticSafety)
            {
                governor = Core.SafetyGovernor.CreateForConfiguration(_configuration);
                owns = true;
            }

            TrainingSession session = new TrainingSession(this, report, optimizer, governor, owns) { DataFingerprint = fingerprint };
            if (!string.IsNullOrWhiteSpace(checkpointRoot))
            {
                session.OwnCheckpointRoot = Path.GetFullPath(checkpointRoot);
                session.CheckpointRoots.Add(session.OwnCheckpointRoot);
            }

            if (checkpoint != null)
            {
                RestoreSession(session, checkpoint, countStepsPerEpoch());
            }

            return session;
        }

        private void RestoreSession(TrainingSession session, TrainingCheckpoint checkpoint, long stepsPerEpoch)
        {
            if (stepsPerEpoch == 0)
            {
                throw new InvalidOperationException($"Cannot resume from {checkpoint.Directory}: every file is shorter than the context size.");
            }

            OptimizerHelper optimizer = (OptimizerHelper)session.Optimizer;
            optimizer.load_state_dict(checkpoint.OptimizerPath);
            foreach (optim.ILearningRateController group in optimizer.ParamGroups)
            {
                group.LearningRate = _configuration.LearningRate;
            }

            session.ResumeAt(checkpoint, stepsPerEpoch);
            LastCheckpointPath = checkpoint.Directory;
            string? root = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(checkpoint.Directory)));
            if (root != null)
            {
                session.CheckpointRoots.Add(root);
            }

            session.Report(FormattableString.Invariant(
                $"Resuming from step {session.GlobalStep:N0} of {stepsPerEpoch * _configuration.Epochs:N0} (checkpoint {Path.GetFileName(checkpoint.Directory)})"));
            session.Report("");

            // Last, so that nothing above disturbs the restored state.
            if (File.Exists(checkpoint.CpuRngStatePath))
            {
                using Tensor state = Tensor.load(checkpoint.CpuRngStatePath);
                RngUtilities.RestoreCpuState(state);
            }
        }

        private int CountBatches(string text)
        {
            int sequences = TextDataLoader.CountSequences(
                _tokenizer.EncodeWithSpecialTokens(text).Length,
                _configuration.ContextSize,
                _configuration.UseStreamingBatches,
                _configuration.SlidingWindowOverlap);
            return TextDataLoader.CountBatches(sequences, _configuration.BatchSize);
        }

        /// <summary>Saves a checkpoint so the run can be resumed, then reports the cancellation.</summary>
        private void CancelTraining(TrainingSession session)
        {
            if (session.Governor != null && session.GlobalStep > 0 && session.LastCheckpointStep != session.GlobalStep)
            {
                SaveSafetyCheckpoint(session, "cancelled", "training cancelled");
            }

            session.Report("Training canceled.");
        }

        private void FinishTraining(TrainingSession session)
        {
            foreach (string root in session.CheckpointRoots)
            {
                DismissCheckpoints(root, c => c.Metadata.RunId == session.RunId);
            }

            // Earlier interrupted runs of this model in the same folder have been superseded by the finished one.
            if (session.OwnCheckpointRoot != null)
            {
                DismissCheckpoints(session.OwnCheckpointRoot, c => c.Metadata.ModelName == _configuration.ModelName);
            }

            session.Report("Training complete.");
        }

        private static void DismissCheckpoints(string root, Func<TrainingCheckpoint, bool> filter)
        {
            try
            {
                TrainingCheckpoint.Dismiss(root, filter);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                // Best effort: the only consequence is that an old checkpoint is offered for resuming.
            }
        }

        private BatchLoopOutcome RunBatches(
            TrainingSession session,
            IEnumerable<TrainingBatch> batches,
            int totalBatches,
            string progressPrefix,
            Stopwatch totalStopwatch,
            int progressInterval,
            CancellationToken cancellationToken)
        {
            Action<string> report = session.Report;
            int skipped = session.BatchesToSkip;
            report(
                FormattableString.Invariant($"\r{progressPrefix} {skipped:N0}/{totalBatches:N0} ({(double)skipped / totalBatches * 100:F0}%) | file {FormatElapsed(TimeSpan.Zero)} | run {FormatElapsed(totalStopwatch.Elapsed)}"));

            Stopwatch unitStopwatch = Stopwatch.StartNew();
            double loss = 0.0;
            int batchCount = 0;
            int batchIndex = skipped;
            LossWindow recentLoss = new LossWindow();

            System.Threading.Timer? progressTimer = null;
            try
            {
                progressTimer = StartProgressTimer(
                    report,
                    progressInterval,
                    () => Volatile.Read(ref batchIndex),
                    recentLoss,
                    totalBatches,
                    progressPrefix,
                    () => unitStopwatch.Elapsed,
                    () => totalStopwatch.Elapsed);

                foreach (TrainingBatch batch in skipped > 0 ? batches.Skip(skipped) : batches)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        CancelTraining(session);
                        return BatchLoopOutcome.Cancelled;
                    }

                    if (session.Governor != null)
                    {
                        SafetyStepContext step = new SafetyStepContext(session.Epoch, _configuration.Epochs, session.GlobalStep);
                        SafetyCheckResult check = session.Governor.CheckStep(step, cancellationToken);
                        if (check.PausePending)
                        {
                            SaveSafetyCheckpoint(session, "thermal-pause", "before pausing");
                            check = session.Governor.CheckStep(step, cancellationToken);
                        }

                        if (check.CheckpointDue)
                        {
                            SaveSafetyCheckpoint(session, "periodic", "periodic");
                        }

                        if (check.Stop)
                        {
                            SafetyStopReason = check.StopReason ?? "safety stop";
                            SaveSafetyCheckpoint(session, "safety-stop", "safety stop");
                            report($"Training stopped for safety: {SafetyStopReason}");
                            return BatchLoopOutcome.SafetyStop;
                        }

                        if (cancellationToken.IsCancellationRequested)
                        {
                            CancelTraining(session);
                            return BatchLoopOutcome.Cancelled;
                        }
                    }

                    float batchLoss = TrainStep(session.Optimizer, batch);
                    loss += batchLoss;
                    recentLoss.Add(batchLoss);
                    batchCount++;
                    Interlocked.Increment(ref batchIndex);
                    session.CompleteStep(batchLoss);
                }
            }
            finally
            {
                progressTimer?.Dispose();
            }

            unitStopwatch.Stop();
            double avgLoss = batchCount > 0 ? loss / batchCount : 0.0;
            report(
                FormattableString.Invariant($"\r{progressPrefix} {batchIndex:N0}/{totalBatches:N0} (100%) | loss: {avgLoss:F4} | file {FormatElapsed(unitStopwatch.Elapsed)} | run {FormatElapsed(totalStopwatch.Elapsed)}\n"));

            return BatchLoopOutcome.Completed;
        }

        private float TrainStep(optim.Optimizer optimizer, TrainingBatch batch)
        {
            // The scope keeps every tensor of this step alive until the step is done, and then frees them all at once.
            // Without it the garbage collector may free a tensor that libtorch is still computing with, which crashes the process.
            using DisposeScope scope = NewDisposeScope();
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
                if (kind == "safety-stop")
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
                    RunId = session.RunId,
                    DataFingerprint = session.DataFingerprint,
                    EpochLossSum = session.EpochLoss,
                    EpochBatchCount = session.EpochBatches,
                    Configuration = _configuration,
                    LastGpuTemperature = governor.LastSnapshot?.TemperatureCelsius is double last ? (int)Math.Round(last) : null,
                    PeakGpuTemperature = stats.PeakTemperatureCelsius is double peak ? (int)Math.Round(peak) : null,
                    ThermalThrottleCount = stats.ThrottleEvents,
                    TotalThrottleTimeSeconds = stats.ThrottleTime.TotalSeconds,
                    ThermalCriticalCount = stats.Pauses,
                    IsThermalCheckpoint = kind is "safety-stop" or "thermal-pause",
                    ThermalState = governor.State.ToString(),
                    AbortReason = SafetyStopReason
                };

                TrainingCheckpoint.Save(directory, this, (OptimizerHelper)session.Optimizer, metadata);
                LastCheckpointPath = directory;
                session.LastCheckpointStep = session.GlobalStep;

                // This checkpoint replaces the ones in the folder the run was resumed from.
                foreach (string previous in session.CheckpointRoots.Where(r => r != session.OwnCheckpointRoot))
                {
                    DismissCheckpoints(previous, c => c.Metadata.RunId == session.RunId);
                }
                governor.ReportCheckpoint(directory, reason, session.Epoch, session.GlobalStep);

                if (kind != "safety-stop")
                {
                    PruneCheckpoints(root, kind, Math.Max(1, governor.Options.CheckpointsToKeep));
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is InvalidOperationException || ex is ExternalException)
            {
                governor.ReportCheckpointFailed(ex.Message, session.Epoch, session.GlobalStep);
            }
        }

        /// <summary>
        /// Keeps this model's newest checkpoints of one kind. Newest means most recently saved, not highest step: the
        /// folder may still hold checkpoints from an earlier, longer run.
        /// </summary>
        private void PruneCheckpoints(string root, string kind, int keep)
        {
            string prefix = SanitizeFileName(_configuration.ModelName) + "-epoch";
            IEnumerable<string> old = TrainingCheckpoint.Enumerate(root)
                .Where(c => Path.GetFileName(c.Directory).StartsWith(prefix, StringComparison.Ordinal)
                    && c.Directory.EndsWith("-" + kind, StringComparison.Ordinal))
                .OrderByDescending(c => c.Metadata.CreatedUtc)
                .ThenByDescending(c => c.Metadata.GlobalStep)
                .Skip(keep)
                .Select(c => c.Directory)
                .ToList();

            foreach (string directory in old)
            {
                try
                {
                    Directory.Delete(directory, recursive: true);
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
            LossWindow recentLoss,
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
                    double? loss = recentLoss.Take();
                    string lossText = loss.HasValue ? FormattableString.Invariant($" | loss: {loss.Value:F4}") : string.Empty;
                    report(
                        FormattableString.Invariant($"\r{progressPrefix} {batchIndex:N0}/{totalBatches:N0} ({percent * 100:F0}%){lossText} | file {FormatElapsed(fileElapsed())} | run {FormatElapsed(runElapsed())}"));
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
            return DecodeStream(promptTokens, GenerateTokens(promptTokens, maxLength, temperature, cancellationToken));
        }

        /// <summary>Decodes tokens as they arrive; the pieces join up to the same text as decoding them all at once.</summary>
        private IEnumerable<string> DecodeStream(long[] promptTokens, IEnumerable<long> tokens)
        {
            IncrementalDecoder decoder = new IncrementalDecoder(_tokenizer, promptTokens);
            foreach (long token in tokens)
            {
                yield return decoder.Append(token);
            }

            string rest = decoder.Flush();
            if (rest.Length > 0)
            {
                yield return rest;
            }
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
            foreach (string s in DecodeStream(promptTokens, GenerateTokens(promptTokens, maxLength, temperature, cancellationToken)))
            {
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

            IncrementalDecoder decoder = new IncrementalDecoder(_tokenizer, promptTokens);

            for (int i = 0; i < options.MaxNewTokens; i++)
            {
                float[] logits = model.GetNextTokenLogits(context);
                long next = TokenSampler.SampleNextToken(logits, context, options, random);

                if (options.StopAtEndOfSequence && next == _tokenizer.EosToken)
                {
                    // Flush any text held back while waiting for the rest of a multi-byte character.
                    string tail = decoder.Flush();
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

                // Never hold text back on the last token.
                string piece = decoder.Append(next);
                yield return new GeneratedToken(next, i == options.MaxNewTokens - 1 ? piece + decoder.Flush() : piece);
            }
        }

        /// <summary>
        /// Turns tokens into text one at a time. Decoding starts from the prompt so that spacing (word tokenizer) and
        /// multi-byte characters (byte tokenizer) come out the same as decoding the whole sequence.
        /// </summary>
        private sealed class IncrementalDecoder
        {
            private const int MaxPendingTokens = 3;

            private readonly ITokenizer _tokenizer;
            private readonly List<long> _tokens;
            private string _emitted;
            private string _latest;
            private int _pending;

            public IncrementalDecoder(ITokenizer tokenizer, long[] promptTokens)
            {
                _tokenizer = tokenizer;
                _tokens = new List<long>(promptTokens);
                _emitted = tokenizer.Decode(promptTokens);
                _latest = _emitted;
            }

            public string Append(long token)
            {
                _tokens.Add(token);
                _latest = _tokenizer.Decode(_tokens.ToArray());

                // An incomplete UTF-8 sequence decodes to U+FFFD; wait for the rest of the character.
                if (_latest.Length > 0 && _latest[_latest.Length - 1] == '\uFFFD' && _pending < MaxPendingTokens)
                {
                    _pending++;
                    return string.Empty;
                }

                return Flush();
            }

            public string Flush()
            {
                string piece = _latest.StartsWith(_emitted, StringComparison.Ordinal)
                    ? _latest.Substring(_emitted.Length)
                    : _tokenizer.DecodeToken(_tokens[_tokens.Count - 1]);
                _emitted = _latest;
                _pending = 0;
                return piece;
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
                    if (_model != null)
                    {
                        _model.Dispose();
                        DeviceManager.ModelUnloaded();
                    }
                }

                _disposed = true;
            }
        }
    }
}
