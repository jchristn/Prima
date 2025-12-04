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
        /// Loads all text content from text files in the data directory.
        /// </summary>
        /// <returns>The concatenated text content from all files.</returns>
        public string LoadAllText()
        {
            List<string> allText = new List<string>();
            string[] textFiles = Directory.GetFiles(_dataDirectory, "*.txt");

            if (textFiles.Length == 0)
            {
                throw new InvalidOperationException($"No text files found in directory: {_dataDirectory}");
            }

            foreach (string filePath in textFiles)
            {
                string content = File.ReadAllText(filePath);
                allText.Add(content);
            }

            return string.Join("\n", allText);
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
            Tokenizer tokenizer,
            int contextSize,
            int batchSize)
        {
            long[] allTokens = tokenizer.Encode(text);

            if (allTokens.Length <= contextSize)
            {
                throw new InvalidOperationException(
                    $"Text is too short. Need at least {contextSize + 1} tokens, but only have {allTokens.Length}.");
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
        public int GetSequenceCount(string text, Tokenizer tokenizer, int contextSize)
        {
            long[] tokens = tokenizer.Encode(text);
            return Math.Max(0, tokens.Length - contextSize);
        }
    }
}
