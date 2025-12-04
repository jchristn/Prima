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
        /// Gets information about all text files in the data directory.
        /// </summary>
        /// <returns>Array of FileInfo objects for each text file.</returns>
        public FileInfo[] GetTextFiles()
        {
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
        /// Creates training batches from text data.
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
            long[] allTokens = tokenizer.Encode(text);

            if (allTokens.Length <= contextSize)
            {
                yield break;
            }

            int numSequences = allTokens.Length - contextSize;
            List<long[]> inputSequences = new List<long[]>();
            List<long[]> targetSequences = new List<long[]>();

            for (int i = 0; i < numSequences; i++)
            {
                long[] input = new long[contextSize];
                long[] target = new long[contextSize];

                for (int j = 0; j < contextSize; j++)
                {
                    input[j] = allTokens[i + j];
                    target[j] = allTokens[i + j + 1];
                }

                inputSequences.Add(input);
                targetSequences.Add(target);
            }

            // Shuffle the sequences
            Random random = new Random(42);
            int[] indices = Enumerable.Range(0, numSequences).ToArray();
            random.Shuffle(indices);

            // Create batches
            for (int batchStart = 0; batchStart < numSequences; batchStart += batchSize)
            {
                int currentBatchSize = Math.Min(batchSize, numSequences - batchStart);
                long[,] batchInputs = new long[currentBatchSize, contextSize];
                long[,] batchTargets = new long[currentBatchSize, contextSize];

                for (int i = 0; i < currentBatchSize; i++)
                {
                    int idx = indices[batchStart + i];

                    for (int j = 0; j < contextSize; j++)
                    {
                        batchInputs[i, j] = inputSequences[idx][j];
                        batchTargets[i, j] = targetSequences[idx][j];
                    }
                }

                yield return new TrainingBatch(batchInputs, batchTargets);
            }
        }

        /// <summary>
        /// Gets the total number of sequences that can be created from the text.
        /// </summary>
        /// <param name="text">The source text.</param>
        /// <param name="tokenizer">The tokenizer to use.</param>
        /// <param name="contextSize">The context window size.</param>
        /// <returns>The number of training sequences.</returns>
        public int GetSequenceCount(string text, ITokenizer tokenizer, int contextSize)
        {
            long[] tokens = tokenizer.Encode(text);
            return Math.Max(0, tokens.Length - contextSize);
        }
    }
}
