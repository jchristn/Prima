namespace Prima.Core
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;

    /// <summary>
    /// Loads text data from a directory of text files for model training.
    /// </summary>
    public class TextDataLoader
    {
        private readonly string _dataDirectory;
        private readonly FileInfo[]? _files;

        /// <summary>
        /// Initializes a new instance of the TextDataLoader class.
        /// </summary>
        /// <param name="dataDirectory">The directory containing text files to load.</param>
        public TextDataLoader(string dataDirectory)
        {
            if (string.IsNullOrEmpty(dataDirectory))
            {
                throw new ArgumentNullException(nameof(dataDirectory));
            }

            if (!Directory.Exists(dataDirectory))
            {
                throw new DirectoryNotFoundException($"Data directory not found: {dataDirectory}");
            }

            _dataDirectory = dataDirectory;
        }

        /// <summary>
        /// Initializes a new instance of the TextDataLoader class over an explicit list of text files
        /// (for example a single file, or a folder's <c>.txt</c> and <c>.md</c> files from <see cref="TrainingDataSource"/>).
        /// </summary>
        /// <param name="filePaths">The text files to load, in training order.</param>
        public TextDataLoader(IEnumerable<string> filePaths)
        {
            if (filePaths == null)
            {
                throw new ArgumentNullException(nameof(filePaths));
            }

            _files = filePaths.Select(path => new FileInfo(path)).ToArray();
            if (_files.Length == 0)
            {
                throw new ArgumentException("At least one text file is required.", nameof(filePaths));
            }

            foreach (FileInfo file in _files)
            {
                if (!file.Exists)
                {
                    throw new FileNotFoundException($"File not found: {file.FullName}", file.FullName);
                }
            }

            _dataDirectory = _files[0].DirectoryName ?? string.Empty;
        }

        /// <summary>
        /// Gets information about all text files in the data directory.
        /// </summary>
        /// <returns>Array of FileInfo objects for each text file.</returns>
        public FileInfo[] GetTextFiles()
        {
            if (_files != null)
            {
                return (FileInfo[])_files.Clone();
            }

            string[] filePaths = Directory.GetFiles(_dataDirectory, "*.txt");

            if (filePaths.Length == 0)
            {
                throw new InvalidOperationException($"No text files found in directory: {_dataDirectory}");
            }

            FileInfo[] files = new FileInfo[filePaths.Length];
            for (int i = 0; i < filePaths.Length; i++)
            {
                files[i] = new FileInfo(filePaths[i]);
            }

            return files;
        }

        /// <summary>
        /// Loads text content from a specific file.
        /// </summary>
        /// <param name="filePath">The path to the file to load.</param>
        /// <returns>The text content of the file.</returns>
        public string LoadFile(string filePath)
        {
            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException($"File not found: {filePath}");
            }

            return File.ReadAllText(filePath);
        }

        /// <summary>
        /// Enumerates text files and their content one at a time.
        /// </summary>
        /// <returns>An enumerable of tuples containing file info and content.</returns>
        public IEnumerable<(FileInfo File, string Content)> EnumerateFiles()
        {
            FileInfo[] files = GetTextFiles();

            foreach (FileInfo file in files)
            {
                string content = File.ReadAllText(file.FullName);
                yield return (file, content);
            }
        }

        /// <summary>
        /// Creates training batches from text data: one sequence starting at every token offset (stride 1),
        /// shuffled with a fixed seed. Yields <see cref="CountBatches(int, int)"/> of
        /// <see cref="GetSequenceCount(string, ITokenizer, int)"/> batches.
        /// </summary>
        /// <param name="text">The source text.</param>
        /// <param name="tokenizer">The tokenizer to use.</param>
        /// <param name="contextSize">The context window size.</param>
        /// <param name="batchSize">The batch size.</param>
        /// <returns>An enumerable of training batches (input tokens, target tokens).</returns>
        public IEnumerable<TrainingBatch> CreateTrainingBatches(
            string text,
            ITokenizer tokenizer,
            int contextSize,
            int batchSize)
        {
            return CreateTrainingBatches(tokenizer.EncodeWithSpecialTokens(text), contextSize, batchSize);
        }

        /// <summary>
        /// Creates training batches from already-tokenized text (one sequence per token offset, shuffled).
        /// </summary>
        /// <param name="allTokens">The tokens, including special tokens.</param>
        /// <param name="contextSize">The context window size.</param>
        /// <param name="batchSize">The batch size.</param>
        /// <returns>An enumerable of training batches.</returns>
        public static IEnumerable<TrainingBatch> CreateTrainingBatches(long[] allTokens, int contextSize, int batchSize)
        {
            if (allTokens == null)
            {
                throw new ArgumentNullException(nameof(allTokens));
            }

            return CreateTrainingBatchesIterator(allTokens, contextSize, Math.Max(1, batchSize));
        }

        /// <summary>
        /// Creates training batches using a sliding window with configurable overlap
        /// (stride = context size - overlap, in file order).
        /// </summary>
        /// <param name="text">The source text.</param>
        /// <param name="tokenizer">The tokenizer to use.</param>
        /// <param name="contextSize">The context window size.</param>
        /// <param name="batchSize">The batch size.</param>
        /// <param name="overlap">Number of tokens shared between consecutive windows.</param>
        /// <returns>An enumerable of training batches (input tokens, target tokens).</returns>
        public IEnumerable<TrainingBatch> CreateStreamingTrainingBatches(
            string text,
            ITokenizer tokenizer,
            int contextSize,
            int batchSize,
            int overlap)
        {
            ValidateOverlap(contextSize, overlap);
            return CreateStreamingTrainingBatches(tokenizer.EncodeWithSpecialTokens(text), contextSize, batchSize, overlap);
        }

        /// <summary>
        /// Creates streaming (strided) training batches from already-tokenized text.
        /// </summary>
        /// <param name="allTokens">The tokens, including special tokens.</param>
        /// <param name="contextSize">The context window size.</param>
        /// <param name="batchSize">The batch size.</param>
        /// <param name="overlap">Number of tokens shared between consecutive windows.</param>
        /// <returns>An enumerable of training batches.</returns>
        public static IEnumerable<TrainingBatch> CreateStreamingTrainingBatches(long[] allTokens, int contextSize, int batchSize, int overlap)
        {
            if (allTokens == null)
            {
                throw new ArgumentNullException(nameof(allTokens));
            }

            ValidateOverlap(contextSize, overlap);
            return CreateStreamingTrainingBatchesIterator(allTokens, contextSize, Math.Max(1, batchSize), overlap);
        }

        /// <summary>
        /// Gets the number of training sequences <see cref="CreateTrainingBatches(string, ITokenizer, int, int)"/>
        /// produces (non-streaming mode: one per token offset, i.e. token count minus context size).
        /// </summary>
        /// <param name="text">The source text.</param>
        /// <param name="tokenizer">The tokenizer to use.</param>
        /// <param name="contextSize">The context window size.</param>
        /// <returns>The number of training sequences.</returns>
        public int GetSequenceCount(string text, ITokenizer tokenizer, int contextSize)
        {
            return CountSequences(tokenizer.EncodeWithSpecialTokens(text).Length, contextSize, streaming: false, overlap: 0);
        }

        /// <summary>
        /// Gets the number of sequences <see cref="CreateStreamingTrainingBatches(string, ITokenizer, int, int, int)"/>
        /// produces (streaming mode: a sliding window with overlap).
        /// </summary>
        /// <param name="text">The source text.</param>
        /// <param name="tokenizer">The tokenizer to use.</param>
        /// <param name="contextSize">The context window size.</param>
        /// <param name="overlap">Number of tokens shared between consecutive windows.</param>
        /// <returns>The number of training sequences.</returns>
        public int GetSequenceCount(string text, ITokenizer tokenizer, int contextSize, int overlap)
        {
            ValidateOverlap(contextSize, overlap);
            return CountSequences(tokenizer.EncodeWithSpecialTokens(text).Length, contextSize, streaming: true, overlap: overlap);
        }

        /// <summary>
        /// Gets the number of batches the given mode produces for a text. This is the total reported in training progress.
        /// </summary>
        /// <param name="text">The source text.</param>
        /// <param name="tokenizer">The tokenizer to use.</param>
        /// <param name="contextSize">The context window size.</param>
        /// <param name="batchSize">The batch size.</param>
        /// <param name="streaming">True for streaming (strided) batches, false for one sequence per token offset.</param>
        /// <param name="overlap">Window overlap (streaming only).</param>
        /// <returns>The number of batches.</returns>
        public int GetBatchCount(string text, ITokenizer tokenizer, int contextSize, int batchSize, bool streaming, int overlap = 0)
        {
            if (streaming)
            {
                ValidateOverlap(contextSize, overlap);
            }

            int sequences = CountSequences(tokenizer.EncodeWithSpecialTokens(text).Length, contextSize, streaming, overlap);
            return CountBatches(sequences, batchSize);
        }

        /// <summary>
        /// The single source of truth for how many sequences a token stream yields.
        /// Non-streaming: one per token offset (<c>tokens - context</c>). Streaming: windows with
        /// stride <c>context - overlap</c> (<c>(tokens - context - 1) / stride + 1</c>).
        /// </summary>
        /// <param name="tokenCount">Number of tokens, including special tokens.</param>
        /// <param name="contextSize">The context window size.</param>
        /// <param name="streaming">Streaming (strided) mode.</param>
        /// <param name="overlap">Window overlap (streaming only).</param>
        /// <returns>The number of sequences (0 if the text is not longer than one context window).</returns>
        public static int CountSequences(int tokenCount, int contextSize, bool streaming, int overlap)
        {
            if (tokenCount <= contextSize)
            {
                return 0;
            }

            if (!streaming)
            {
                return tokenCount - contextSize;
            }

            int stride = Math.Max(1, contextSize - overlap);
            int maxStart = tokenCount - contextSize - 1;
            return maxStart < 0 ? 0 : (maxStart / stride) + 1;
        }

        /// <summary>
        /// Number of batches for a sequence count (the last batch may be partial).
        /// </summary>
        /// <param name="sequenceCount">Number of sequences.</param>
        /// <param name="batchSize">The batch size.</param>
        /// <returns>The number of batches.</returns>
        public static int CountBatches(int sequenceCount, int batchSize)
        {
            if (sequenceCount <= 0)
            {
                return 0;
            }

            int safeBatchSize = Math.Max(1, batchSize);
            return (int)(((long)sequenceCount + safeBatchSize - 1) / safeBatchSize);
        }

        internal static void ValidateOverlap(int contextSize, int overlap)
        {
            if (overlap < 0 || overlap >= contextSize)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(overlap),
                    $"Overlap must be between 0 and {contextSize - 1}.");
            }
        }

        private static IEnumerable<TrainingBatch> CreateTrainingBatchesIterator(long[] allTokens, int contextSize, int batchSize)
        {
            int numSequences = CountSequences(allTokens.Length, contextSize, streaming: false, overlap: 0);
            if (numSequences == 0)
            {
                yield break;
            }

            // Shuffle the sequence start offsets (fixed seed for reproducibility)
            Random random = new Random(42);
            int[] indices = Enumerable.Range(0, numSequences).ToArray();
            random.Shuffle(indices);

            for (int batchStart = 0; batchStart < numSequences; batchStart += batchSize)
            {
                int currentBatchSize = Math.Min(batchSize, numSequences - batchStart);
                long[,] batchInputs = new long[currentBatchSize, contextSize];
                long[,] batchTargets = new long[currentBatchSize, contextSize];

                for (int i = 0; i < currentBatchSize; i++)
                {
                    int start = indices[batchStart + i];
                    for (int j = 0; j < contextSize; j++)
                    {
                        batchInputs[i, j] = allTokens[start + j];
                        batchTargets[i, j] = allTokens[start + j + 1];
                    }
                }

                yield return new TrainingBatch(batchInputs, batchTargets);
            }
        }

        private static IEnumerable<TrainingBatch> CreateStreamingTrainingBatchesIterator(long[] allTokens, int contextSize, int batchSize, int overlap)
        {
            int totalSequences = CountSequences(allTokens.Length, contextSize, streaming: true, overlap: overlap);
            int stride = contextSize - overlap;

            for (int sequenceIndex = 0; sequenceIndex < totalSequences; sequenceIndex += batchSize)
            {
                int currentBatchSize = Math.Min(batchSize, totalSequences - sequenceIndex);
                long[,] batchInputs = new long[currentBatchSize, contextSize];
                long[,] batchTargets = new long[currentBatchSize, contextSize];

                for (int i = 0; i < currentBatchSize; i++)
                {
                    int start = (sequenceIndex + i) * stride;
                    for (int j = 0; j < contextSize; j++)
                    {
                        batchInputs[i, j] = allTokens[start + j];
                        batchTargets[i, j] = allTokens[start + j + 1];
                    }
                }

                yield return new TrainingBatch(batchInputs, batchTargets);
            }
        }
    }
}
