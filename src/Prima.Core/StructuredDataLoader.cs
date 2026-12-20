namespace Prima.Core
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Text.Json;

    /// <summary>
    /// Loads structured JSONL records for training and fine-tuning.
    /// </summary>
    public class StructuredDataLoader
    {
        private readonly string _dataDirectory;
        private readonly string[]? _files;
        private readonly JsonSerializerOptions _serializerOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        /// <summary>
        /// Initializes a new instance of the StructuredDataLoader class.
        /// </summary>
        /// <param name="dataDirectory">The directory containing JSONL files.</param>
        public StructuredDataLoader(string dataDirectory)
        {
            if (string.IsNullOrWhiteSpace(dataDirectory))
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
        /// Initializes a new instance of the StructuredDataLoader class over an explicit list of JSONL files
        /// (for example a single <c>.jsonl</c> file).
        /// </summary>
        /// <param name="jsonlFilePaths">The JSONL files to read, in training order.</param>
        public StructuredDataLoader(IEnumerable<string> jsonlFilePaths)
        {
            if (jsonlFilePaths == null)
            {
                throw new ArgumentNullException(nameof(jsonlFilePaths));
            }

            _files = jsonlFilePaths.ToArray();
            if (_files.Length == 0)
            {
                throw new ArgumentException("At least one JSONL file is required.", nameof(jsonlFilePaths));
            }

            foreach (string file in _files)
            {
                if (!File.Exists(file))
                {
                    throw new FileNotFoundException($"File not found: {file}", file);
                }
            }

            _dataDirectory = Path.GetDirectoryName(Path.GetFullPath(_files[0])) ?? string.Empty;
        }

        /// <summary>
        /// Enumerates all JSONL records in the data directory.
        /// </summary>
        /// <param name="split">Optional split filter (e.g., "train", "val", "test").</param>
        public IEnumerable<StructuredRecord> EnumerateRecords(string? split = null)
        {
            foreach (string filePath in GetJsonlFiles())
            {
                foreach (string line in File.ReadLines(filePath))
                {
                    if (string.IsNullOrWhiteSpace(line))
                    {
                        continue;
                    }

                    StructuredRecord? record = JsonSerializer.Deserialize<StructuredRecord>(line, _serializerOptions);
                    if (record == null)
                    {
                        throw new InvalidOperationException($"Failed to parse JSONL record in {filePath}");
                    }

                    if (!string.IsNullOrEmpty(split) &&
                        !string.Equals(record.Split, split, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(record.Text))
                    {
                        throw new InvalidOperationException($"Record text is required in {filePath}");
                    }

                    yield return record;
                }
            }
        }

        /// <summary>
        /// Gets the number of records in the data directory.
        /// </summary>
        /// <param name="split">Optional split filter (e.g., "train", "val", "test").</param>
        public int GetRecordCount(string? split = null)
        {
            int count = 0;
            foreach (StructuredRecord _ in EnumerateRecords(split))
            {
                count++;
            }

            return count;
        }

        /// <summary>
        /// Builds the training text for a record by injecting metadata and features.
        /// </summary>
        public string BuildTrainingText(StructuredRecord record, StructuredTrainingOptions options)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            var sb = new StringBuilder();

            if (options.IncludeMetadata)
            {
                if (!string.IsNullOrWhiteSpace(record.Id))
                {
                    sb.AppendLine($"<{options.MetadataPrefix}:id={record.Id}>");
                }

                if (!string.IsNullOrWhiteSpace(record.Source))
                {
                    sb.AppendLine($"<{options.MetadataPrefix}:source={record.Source}>");
                }

                AppendKeyValueLines(sb, record.Metadata, options.MetadataPrefix);
            }

            if (options.IncludeFeatures)
            {
                AppendKeyValueLines(sb, record.Features, options.FeaturePrefix);
            }

            if (options.IncludeAnnotations)
            {
                AppendKeyValueLines(sb, record.Annotations, options.AnnotationPrefix);
            }

            sb.Append(record.Text);

            return sb.ToString();
        }

        /// <summary>
        /// Creates training batches for a structured record.
        /// </summary>
        public IEnumerable<TrainingBatch> CreateTrainingBatchesForRecord(
            StructuredRecord record,
            StructuredTrainingOptions options,
            ITokenizer tokenizer,
            int contextSize,
            int batchSize,
            bool streaming,
            int overlap)
        {
            string text = BuildTrainingText(record, options);

            return streaming
                ? CreateStreamingBatches(text, tokenizer, contextSize, batchSize, overlap)
                : CreateBatches(text, tokenizer, contextSize, batchSize);
        }

        /// <summary>
        /// Gets the sequence count for a structured record.
        /// </summary>
        public int GetSequenceCount(
            StructuredRecord record,
            StructuredTrainingOptions options,
            ITokenizer tokenizer,
            int contextSize,
            bool streaming,
            int overlap)
        {
            string text = BuildTrainingText(record, options);

            return streaming
                ? GetSequenceCountStreaming(text, tokenizer, contextSize, overlap)
                : GetSequenceCount(text, tokenizer, contextSize);
        }

        private IEnumerable<string> GetJsonlFiles()
        {
            if (_files != null)
            {
                return _files;
            }

            string[] files = Directory.GetFiles(_dataDirectory, "*.jsonl");
            if (files.Length == 0)
            {
                throw new InvalidOperationException($"No JSONL files found in directory: {_dataDirectory}");
            }

            return files;
        }

        private static void AppendKeyValueLines(
            StringBuilder sb,
            Dictionary<string, string>? values,
            string prefix)
        {
            if (values == null || values.Count == 0)
            {
                return;
            }

            foreach (var kvp in values)
            {
                if (string.IsNullOrWhiteSpace(kvp.Key) || kvp.Value == null)
                {
                    continue;
                }

                sb.AppendLine($"<{prefix}:{kvp.Key}={kvp.Value}>");
            }
        }

        private static IEnumerable<TrainingBatch> CreateBatches(
            string text,
            ITokenizer tokenizer,
            int contextSize,
            int batchSize)
        {
            long[] allTokens = tokenizer.EncodeWithSpecialTokens(text);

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

        private static IEnumerable<TrainingBatch> CreateStreamingBatches(
            string text,
            ITokenizer tokenizer,
            int contextSize,
            int batchSize,
            int overlap)
        {
            if (overlap < 0 || overlap >= contextSize)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(overlap),
                    $"Overlap must be between 0 and {contextSize - 1}.");
            }

            long[] allTokens = tokenizer.EncodeWithSpecialTokens(text);

            if (allTokens.Length <= contextSize)
            {
                yield break;
            }

            int stride = contextSize - overlap;
            int maxStart = allTokens.Length - contextSize - 1;
            if (maxStart < 0)
            {
                yield break;
            }

            int totalSequences = (maxStart / stride) + 1;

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

        private static int GetSequenceCount(string text, ITokenizer tokenizer, int contextSize)
        {
            long[] tokens = tokenizer.EncodeWithSpecialTokens(text);
            return Math.Max(0, tokens.Length - contextSize);
        }

        private static int GetSequenceCountStreaming(
            string text,
            ITokenizer tokenizer,
            int contextSize,
            int overlap)
        {
            if (overlap < 0 || overlap >= contextSize)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(overlap),
                    $"Overlap must be between 0 and {contextSize - 1}.");
            }

            long[] tokens = tokenizer.EncodeWithSpecialTokens(text);
            if (tokens.Length <= contextSize)
            {
                return 0;
            }

            int stride = contextSize - overlap;
            int maxStart = tokens.Length - contextSize - 1;
            if (maxStart < 0)
            {
                return 0;
            }

            return (maxStart / stride) + 1;
        }
    }
}
