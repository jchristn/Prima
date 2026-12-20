namespace Prima.Core
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;

    /// <summary>
    /// The kind of training data found by <see cref="TrainingDataSource.Discover(string)"/>.
    /// </summary>
    public enum TrainingDataKind
    {
        /// <summary>
        /// No usable training files were found.
        /// </summary>
        None,

        /// <summary>
        /// Plain-text files (<c>.txt</c>, <c>.md</c>, <c>.text</c>), read with <see cref="TextDataLoader"/>.
        /// </summary>
        Text,

        /// <summary>
        /// JSONL records (<c>.jsonl</c>), read with <see cref="StructuredDataLoader"/>.
        /// </summary>
        Jsonl
    }

    /// <summary>
    /// Describes the training files found at a path (a single file or a folder) and creates the matching data loader.
    /// </summary>
    /// <remarks>
    /// Only files directly inside a folder are used; subfolders are not searched, matching the command-line tools.
    /// When a folder holds both JSONL and text files, the JSONL records are used and the text files are reported
    /// in <see cref="IgnoredFiles"/>.
    /// </remarks>
    public sealed class TrainingDataSource
    {
        /// <summary>
        /// File extensions read as plain text.
        /// </summary>
        public static readonly IReadOnlyList<string> TextExtensions = new[] { ".txt", ".md", ".text" };

        /// <summary>
        /// File extensions read as JSONL records.
        /// </summary>
        public static readonly IReadOnlyList<string> JsonlExtensions = new[] { ".jsonl" };

        private TrainingDataSource(
            string path,
            bool isSingleFile,
            IReadOnlyList<FileInfo> textFiles,
            IReadOnlyList<FileInfo> jsonlFiles,
            IReadOnlyList<FileInfo> ignoredFiles,
            int subfolderCount)
        {
            Path = path;
            IsSingleFile = isSingleFile;
            TextFiles = textFiles;
            JsonlFiles = jsonlFiles;
            Kind = jsonlFiles.Count > 0
                ? TrainingDataKind.Jsonl
                : textFiles.Count > 0 ? TrainingDataKind.Text : TrainingDataKind.None;
            IgnoredFiles = Kind == TrainingDataKind.Jsonl
                ? ignoredFiles.Concat(textFiles).OrderBy(f => f.Name, StringComparer.Ordinal).ToList()
                : ignoredFiles;
            SubfolderCount = subfolderCount;
        }

        /// <summary>
        /// Gets the file or folder that was examined.
        /// </summary>
        public string Path { get; }

        /// <summary>
        /// Gets a value indicating whether <see cref="Path"/> is a single file rather than a folder.
        /// </summary>
        public bool IsSingleFile { get; }

        /// <summary>
        /// Gets the kind of data that will be used for training.
        /// </summary>
        public TrainingDataKind Kind { get; }

        /// <summary>
        /// Gets the plain-text files found (sorted by name).
        /// </summary>
        public IReadOnlyList<FileInfo> TextFiles { get; }

        /// <summary>
        /// Gets the JSONL files found (sorted by name).
        /// </summary>
        public IReadOnlyList<FileInfo> JsonlFiles { get; }

        /// <summary>
        /// Gets the files that will be used for training: <see cref="JsonlFiles"/> for JSONL data, otherwise <see cref="TextFiles"/>.
        /// </summary>
        public IReadOnlyList<FileInfo> TrainingFiles => Kind == TrainingDataKind.Jsonl ? JsonlFiles : TextFiles;

        /// <summary>
        /// Gets files at the top level that will not be used (unsupported extensions, or text files next to JSONL files).
        /// </summary>
        public IReadOnlyList<FileInfo> IgnoredFiles { get; }

        /// <summary>
        /// Gets the number of subfolders directly inside the folder. Their contents are not used.
        /// </summary>
        public int SubfolderCount { get; }

        /// <summary>
        /// Gets the total size in bytes of <see cref="TrainingFiles"/>.
        /// </summary>
        public long TotalBytes => TrainingFiles.Sum(f => f.Length);

        /// <summary>
        /// Examines a file or folder and lists the training files it contains.
        /// </summary>
        /// <param name="path">A folder (only files directly inside it are used) or a single <c>.txt</c>, <c>.md</c>, <c>.text</c> or <c>.jsonl</c> file.</param>
        /// <returns>The discovered data source. Check <see cref="Kind"/> for <see cref="TrainingDataKind.None"/>.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="path"/> is null or empty.</exception>
        /// <exception cref="FileNotFoundException">Thrown when the path does not exist.</exception>
        public static TrainingDataSource Discover(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentNullException(nameof(path));
            }

            List<FileInfo> candidates;
            bool isSingleFile;
            int subfolderCount = 0;

            if (File.Exists(path))
            {
                isSingleFile = true;
                candidates = new List<FileInfo> { new FileInfo(path) };
            }
            else if (Directory.Exists(path))
            {
                isSingleFile = false;
                DirectoryInfo directory = new DirectoryInfo(path);
                candidates = directory.GetFiles()
                    .Where(f => !f.Name.StartsWith(".", StringComparison.Ordinal))
                    .OrderBy(f => f.Name, StringComparer.Ordinal)
                    .ToList();
                subfolderCount = directory.GetDirectories()
                    .Count(d => !d.Name.StartsWith(".", StringComparison.Ordinal));
            }
            else
            {
                throw new FileNotFoundException($"Training data not found: {path}", path);
            }

            List<FileInfo> text = new List<FileInfo>();
            List<FileInfo> jsonl = new List<FileInfo>();
            List<FileInfo> ignored = new List<FileInfo>();

            foreach (FileInfo file in candidates)
            {
                if (HasExtension(file, JsonlExtensions))
                {
                    jsonl.Add(file);
                }
                else if (HasExtension(file, TextExtensions))
                {
                    text.Add(file);
                }
                else
                {
                    ignored.Add(file);
                }
            }

            return new TrainingDataSource(path, isSingleFile, text, jsonl, ignored, subfolderCount);
        }

        /// <summary>
        /// Creates a text data loader over <see cref="TextFiles"/>.
        /// </summary>
        /// <returns>A text data loader.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the source has no text files.</exception>
        public TextDataLoader CreateTextLoader()
        {
            if (TextFiles.Count == 0)
            {
                throw new InvalidOperationException($"No text files (.txt, .md) found in {Path}");
            }

            return new TextDataLoader(TextFiles.Select(f => f.FullName));
        }

        /// <summary>
        /// Creates a structured data loader over <see cref="JsonlFiles"/>.
        /// </summary>
        /// <returns>A structured data loader.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the source has no JSONL files.</exception>
        public StructuredDataLoader CreateStructuredLoader()
        {
            if (JsonlFiles.Count == 0)
            {
                throw new InvalidOperationException($"No JSONL files (.jsonl) found in {Path}");
            }

            return new StructuredDataLoader(JsonlFiles.Select(f => f.FullName));
        }

        /// <summary>
        /// Enumerates the training text exactly as the model will see it, one document (file or JSONL record) at a time.
        /// Useful for building a tokenizer vocabulary from the data.
        /// </summary>
        /// <param name="jsonlOptions">Options used to build the text of JSONL records; ignored for text data. Defaults to <see cref="StructuredTrainingOptions"/> defaults.</param>
        /// <returns>The training documents.</returns>
        public IEnumerable<string> EnumerateTrainingTexts(StructuredTrainingOptions? jsonlOptions = null)
        {
            if (Kind == TrainingDataKind.Jsonl)
            {
                StructuredTrainingOptions options = jsonlOptions ?? new StructuredTrainingOptions();
                StructuredDataLoader loader = CreateStructuredLoader();
                foreach (StructuredRecord record in loader.EnumerateRecords(options.Split))
                {
                    yield return loader.BuildTrainingText(record, options);
                }
            }
            else if (Kind == TrainingDataKind.Text)
            {
                foreach (FileInfo file in TextFiles)
                {
                    yield return File.ReadAllText(file.FullName);
                }
            }
        }

        /// <summary>
        /// Lists the distinct <c>split</c> values used by the JSONL records (for example "train" and "val").
        /// Records without a split are not counted.
        /// </summary>
        /// <returns>The split names with their record counts, ordered by name.</returns>
        public IReadOnlyList<KeyValuePair<string, int>> GetJsonlSplits()
        {
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            if (JsonlFiles.Count == 0)
            {
                return new List<KeyValuePair<string, int>>();
            }

            foreach (StructuredRecord record in CreateStructuredLoader().EnumerateRecords())
            {
                if (!string.IsNullOrWhiteSpace(record.Split))
                {
                    counts[record.Split] = counts.GetValueOrDefault(record.Split) + 1;
                }
            }

            return counts.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static bool HasExtension(FileInfo file, IReadOnlyList<string> extensions)
        {
            foreach (string extension in extensions)
            {
                if (string.Equals(file.Extension, extension, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
