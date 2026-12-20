namespace Prima.Core
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Text;
    using TorchSharp;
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
        /// </summary>
        /// <param name="dataLoader">The data loader for training data.</param>
        /// <param name="progressCallback">Optional callback for reporting training progress.</param>
        public void Train(
            TextDataLoader dataLoader,
            Action<string>? progressCallback = null,
            System.Threading.CancellationToken cancellationToken = default,
            int progressIntervalMs = 1000)
        {
            if (_model == null)
            {
                Initialize();
            }

            object progressLock = new object();
            Action<string> report = message =>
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

            int progressInterval = Math.Max(100, progressIntervalMs);
            Stopwatch totalStopwatch = Stopwatch.StartNew();
            report($"Initializing training for '{_configuration.ModelName}'...");
            report($"  Device: {DeviceManager.DeviceDescription}");
            report($"  Vocabulary size: {_configuration.VocabularySize}");
            report($"  Embedding dimension: {_configuration.EmbeddingDimension}");
            report($"  Number of heads: {_configuration.NumberOfHeads}");
            report($"  Number of layers: {_configuration.NumberOfLayers}");
            report($"  Context size: {_configuration.ContextSize}");
            report("");

            FileInfo[] files = dataLoader.GetTextFiles();
            report($"Found {files.Length} training file(s)");
            report("");

            optim.Optimizer optimizer = optim.AdamW(_model!.parameters(), lr: _configuration.LearningRate);

            _model.train();

            for (int epoch = 0; epoch < _configuration.Epochs; epoch++)
            {
                double epochLoss = 0.0;
                int totalBatchCount = 0;

                report($"Epoch {epoch + 1}/{_configuration.Epochs}");

                for (int fileIndex = 0; fileIndex < files.Length; fileIndex++)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        report("Training canceled.");
                        return;
                    }

                    FileInfo file = files[fileIndex];
                    string text = dataLoader.LoadFile(file.FullName);

                    int sequenceCount = _configuration.UseStreamingBatches
                        ? dataLoader.GetSequenceCount(
                            text, _tokenizer, _configuration.ContextSize, _configuration.SlidingWindowOverlap)
                        : dataLoader.GetSequenceCount(text, _tokenizer, _configuration.ContextSize);
                    if (sequenceCount == 0)
                    {
                        report($"  [{fileIndex + 1}/{files.Length}] {file.Name} - skipped (too short)");
                        continue;
                    }

                    int totalBatches = GetTotalBatches(sequenceCount, _configuration.BatchSize);
                    string progressPrefix = $"  [{fileIndex + 1}/{files.Length}] {file.Name} | {file.Length:N0} bytes | {sequenceCount:N0} seq |";
                    report(
                        $"\r{progressPrefix} 0/{totalBatches:N0} (0%) | file {FormatElapsed(TimeSpan.Zero)} | run {FormatElapsed(totalStopwatch.Elapsed)}");

                    Stopwatch fileStopwatch = Stopwatch.StartNew();
                    double fileLoss = 0.0;
                    int fileBatchCount = 0;
                    int batchIndex = 0;

                    IEnumerable<TrainingBatch> batches = _configuration.UseStreamingBatches
                        ? dataLoader.CreateStreamingTrainingBatches(
                            text,
                            _tokenizer,
                            _configuration.ContextSize,
                            _configuration.BatchSize,
                            _configuration.SlidingWindowOverlap)
                        : dataLoader.CreateTrainingBatches(
                            text,
                            _tokenizer,
                            _configuration.ContextSize,
                            _configuration.BatchSize);

                    System.Threading.Timer? progressTimer = null;
                    try
                    {
                        progressTimer = StartProgressTimer(
                            report,
                            progressInterval,
                            () => batchIndex,
                            totalBatches,
                            progressPrefix,
                            () => fileStopwatch.Elapsed,
                            () => totalStopwatch.Elapsed);

                        foreach (TrainingBatch batch in batches)
                        {
                            if (cancellationToken.IsCancellationRequested)
                            {
                                report("Training canceled.");
                                return;
                            }

                            optimizer.zero_grad();

                        // Create tensors from batch data on the correct device
                        Tensor inputs = tensor(batch.Inputs, dtype: ScalarType.Int64, device: DeviceManager.CurrentDevice);
                        Tensor targets = tensor(batch.Targets, dtype: ScalarType.Int64, device: DeviceManager.CurrentDevice);

                        // Forward pass
                        Tensor logits = _model.forward(inputs);

                        // Reshape for cross-entropy loss
                        // logits: [batch, seq, vocab] -> [batch * seq, vocab]
                        // targets: [batch, seq] -> [batch * seq]
                        long batchSize = logits.shape[0];
                        long seqLen = logits.shape[1];
                        long vocabSize = logits.shape[2];

                        Tensor logitsFlat = logits.view(batchSize * seqLen, vocabSize);
                        Tensor targetsFlat = targets.view(batchSize * seqLen);

                        // Compute cross-entropy loss
                        Tensor loss = nn.functional.cross_entropy(logitsFlat, targetsFlat);

                        // Backward pass
                        loss.backward();
                        optimizer.step();

                            fileLoss += loss.item<float>();
                            fileBatchCount++;
                            batchIndex++;

                            // Dispose tensors to free memory
                            inputs.Dispose();
                            targets.Dispose();
                            logits.Dispose();
                            logitsFlat.Dispose();
                            targetsFlat.Dispose();
                            loss.Dispose();
                        }
                    }
                    finally
                    {
                        progressTimer?.Dispose();
                    }

                    fileStopwatch.Stop();
                    epochLoss += fileLoss;
                    totalBatchCount += fileBatchCount;

                    double avgFileLoss = fileLoss / fileBatchCount;
                    report(
                        $"\r{progressPrefix} {fileBatchCount:N0}/{totalBatches:N0} (100%) | loss: {avgFileLoss:F4} | file {FormatElapsed(fileStopwatch.Elapsed)} | run {FormatElapsed(totalStopwatch.Elapsed)}\n");
                }

                if (totalBatchCount > 0)
                {
                    double avgEpochLoss = epochLoss / totalBatchCount;
                    report($"  Epoch {epoch + 1} complete - Average Loss: {avgEpochLoss:F4}");
                }

                report("");
            }

            report("Training complete.");
        }

        /// <summary>
        /// Trains the model using structured JSONL records.
        /// </summary>
        /// <param name="dataLoader">The structured data loader.</param>
        /// <param name="options">Structured training options.</param>
        /// <param name="progressCallback">Optional callback for reporting training progress.</param>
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

            object progressLock = new object();
            Action<string> report = message =>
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

            int progressInterval = Math.Max(100, progressIntervalMs);
            Stopwatch totalStopwatch = Stopwatch.StartNew();
            report($"Initializing training for '{_configuration.ModelName}'...");
            report($"  Device: {DeviceManager.DeviceDescription}");
            report($"  Vocabulary size: {_configuration.VocabularySize}");
            report($"  Embedding dimension: {_configuration.EmbeddingDimension}");
            report($"  Number of heads: {_configuration.NumberOfHeads}");
            report($"  Number of layers: {_configuration.NumberOfLayers}");
            report($"  Context size: {_configuration.ContextSize}");
            report($"  Structured split: {options.Split ?? "all"}");
            report("");

            int recordCount = dataLoader.GetRecordCount(options.Split);
            report($"Found {recordCount} record(s)");
            report("");

            optim.Optimizer optimizer = optim.AdamW(_model!.parameters(), lr: _configuration.LearningRate);

            _model.train();

            for (int epoch = 0; epoch < _configuration.Epochs; epoch++)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    report("Training canceled.");
                    return;
                }

                double epochLoss = 0.0;
                int totalBatchCount = 0;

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
                    int sequenceCount = dataLoader.GetSequenceCount(
                        record,
                        options,
                        _tokenizer,
                        _configuration.ContextSize,
                        _configuration.UseStreamingBatches,
                        _configuration.SlidingWindowOverlap);

                    if (sequenceCount == 0)
                    {
                        report(
                            $"  [{recordIndex + 1}/{recordCount}] {recordName} - skipped (too short)");
                        recordIndex++;
                        continue;
                    }

                    int totalBatches = GetTotalBatches(sequenceCount, _configuration.BatchSize);
                    string progressPrefix = $"  [{recordIndex + 1}/{recordCount}] {recordName} | {sequenceCount:N0} seq |";
                    report(
                        $"\r{progressPrefix} 0/{totalBatches:N0} (0%) | file {FormatElapsed(TimeSpan.Zero)} | run {FormatElapsed(totalStopwatch.Elapsed)}");

                    Stopwatch recordStopwatch = Stopwatch.StartNew();
                    double recordLoss = 0.0;
                    int recordBatchCount = 0;
                    int batchIndex = 0;

                    IEnumerable<TrainingBatch> batches = dataLoader.CreateTrainingBatchesForRecord(
                        record,
                        options,
                        _tokenizer,
                        _configuration.ContextSize,
                        _configuration.BatchSize,
                        _configuration.UseStreamingBatches,
                        _configuration.SlidingWindowOverlap);

                    System.Threading.Timer? progressTimer = null;
                    try
                    {
                        progressTimer = StartProgressTimer(
                            report,
                            progressInterval,
                            () => batchIndex,
                            totalBatches,
                            progressPrefix,
                            () => recordStopwatch.Elapsed,
                            () => totalStopwatch.Elapsed);

                        foreach (TrainingBatch batch in batches)
                        {
                            if (cancellationToken.IsCancellationRequested)
                            {
                                report("Training canceled.");
                                return;
                            }

                            optimizer.zero_grad();

                            Tensor inputs = tensor(batch.Inputs, dtype: ScalarType.Int64, device: DeviceManager.CurrentDevice);
                            Tensor targets = tensor(batch.Targets, dtype: ScalarType.Int64, device: DeviceManager.CurrentDevice);

                            Tensor logits = _model.forward(inputs);

                            long batchSize = logits.shape[0];
                            long seqLen = logits.shape[1];
                            long vocabSize = logits.shape[2];

                            Tensor logitsFlat = logits.view(batchSize * seqLen, vocabSize);
                            Tensor targetsFlat = targets.view(batchSize * seqLen);

                            Tensor loss = nn.functional.cross_entropy(logitsFlat, targetsFlat);

                            loss.backward();
                            optimizer.step();

                            recordLoss += loss.item<float>();
                            recordBatchCount++;
                            batchIndex++;

                            inputs.Dispose();
                            targets.Dispose();
                            logits.Dispose();
                            logitsFlat.Dispose();
                            targetsFlat.Dispose();
                            loss.Dispose();
                        }
                    }
                    finally
                    {
                        progressTimer?.Dispose();
                    }

                    recordStopwatch.Stop();
                    epochLoss += recordLoss;
                    totalBatchCount += recordBatchCount;

                    double avgRecordLoss = recordLoss / recordBatchCount;
                    report(
                        $"\r{progressPrefix} {recordBatchCount:N0}/{totalBatches:N0} (100%) | loss: {avgRecordLoss:F4} | file {FormatElapsed(recordStopwatch.Elapsed)} | run {FormatElapsed(totalStopwatch.Elapsed)}\n");

                    recordIndex++;
                }

                if (totalBatchCount > 0)
                {
                    double avgEpochLoss = epochLoss / totalBatchCount;
                    report($"  Epoch {epoch + 1} complete - Average Loss: {avgEpochLoss:F4}");
                }

                report("");
            }

            report("Training complete.");
        }

        private static int GetTotalBatches(int sequenceCount, int batchSize)
        {
            int safeBatchSize = Math.Max(1, batchSize);
            return Math.Max(1, (int)Math.Ceiling(sequenceCount / (double)safeBatchSize));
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
                        $"\r{progressPrefix} {batchIndex:N0}/{totalBatches:N0} ({percent:P0}) | file {FormatElapsed(fileElapsed())} | run {FormatElapsed(runElapsed())}");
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
            if (_model == null)
            {
                throw new InvalidOperationException("Model has not been initialized. Call Initialize() or Train() first.");
            }

            if (string.IsNullOrEmpty(prompt))
            {
                throw new ArgumentNullException(nameof(prompt));
            }

            long[] promptTokens = _tokenizer.Encode(prompt);
            long[] generatedTokens = _model.Generate(promptTokens, maxLength, temperature);

            return _tokenizer.Decode(generatedTokens);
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
            if (_model == null)
            {
                throw new InvalidOperationException("Model has not been initialized. Call Initialize() or Train() first.");
            }

            if (string.IsNullOrEmpty(prompt))
            {
                throw new ArgumentNullException(nameof(prompt));
            }

            long[] promptTokens = _tokenizer.Encode(prompt);
            int promptLength = promptTokens.Length;
            int tokenIndex = 0;

            foreach (long token in _model.GenerateStreaming(promptTokens, maxLength, temperature))
            {
                tokenIndex++;
                // Skip prompt tokens
                if (tokenIndex <= promptLength)
                {
                    continue;
                }

                string s = _tokenizer.DecodeToken(token);
                yield return s;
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
            if (_model == null)
            {
                throw new InvalidOperationException("Model has not been initialized. Call Initialize() or Train() first.");
            }

            if (string.IsNullOrEmpty(prompt))
            {
                throw new ArgumentNullException(nameof(prompt));
            }

            long[] promptTokens = _tokenizer.Encode(prompt);
            StringBuilder result = new StringBuilder(prompt);
            int promptLength = promptTokens.Length;
            int tokenIndex = 0;

            foreach (long token in _model.GenerateStreaming(promptTokens, maxLength, temperature))
            {
                tokenIndex++;
                // Skip prompt tokens
                if (tokenIndex <= promptLength)
                {
                    continue;
                }

                string s = _tokenizer.DecodeToken(token);
                result.Append(s);
                onToken(s);
            }

            return result.ToString();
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
        /// Exports the model to GGUF format for use with llama.cpp and compatible inference engines.
        /// </summary>
        /// <param name="outputPath">The path for the output .gguf file.</param>
        /// <param name="quantization">The quantization type (default: F16).</param>
        public void ExportToGguf(string outputPath, Export.GgufConstants.GgmlType quantization = Export.GgufConstants.GgmlType.F16)
        {
            if (_model == null)
            {
                throw new InvalidOperationException("Model has not been initialized. Call Initialize() or Train() first.");
            }

            var exporter = new Export.GgufExporter(_model, _configuration, quantization);
            exporter.Export(outputPath);
        }

        /// <summary>
        /// Exports the model to ONNX format.
        /// </summary>
        /// <param name="outputPath">The path for the output .onnx file.</param>
        /// <param name="opsetVersion">The ONNX opset version (default: 14).</param>
        public void ExportToOnnx(string outputPath, int opsetVersion = 14)
        {
            if (_model == null)
            {
                throw new InvalidOperationException("Model has not been initialized. Call Initialize() or Train() first.");
            }

            var exporter = new Export.OnnxExporter(_model, _configuration);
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
            return GenerateTokensIterator(_model, prompt, options);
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
