namespace Prima.Core
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using TorchSharp;
    using TorchSharp.Modules;
    using static TorchSharp.torch;

    /// <summary>
    /// Handles saving and loading training checkpoints.
    /// </summary>
    public sealed class TrainingCheckpoint
    {
        private const string MetadataFileName = "checkpoint.json";

        private TrainingCheckpoint(string directory, TrainingCheckpointMetadata metadata)
        {
            Directory = directory;
            Metadata = metadata;
        }

        /// <summary>
        /// Gets the checkpoint directory path.
        /// </summary>
        public string Directory { get; }

        /// <summary>
        /// Gets the checkpoint metadata.
        /// </summary>
        public TrainingCheckpointMetadata Metadata { get; }

        /// <summary>
        /// Gets the model weights path.
        /// </summary>
        public string ModelPath => Path.Combine(Directory, Metadata.ModelFile);

        /// <summary>
        /// Gets the optimizer state path.
        /// </summary>
        public string OptimizerPath => Path.Combine(Directory, Metadata.OptimizerFile);

        /// <summary>
        /// Gets the CPU RNG state path.
        /// </summary>
        public string CpuRngStatePath => Path.Combine(Directory, Metadata.CpuRngStateFile);

        /// <summary>
        /// Saves a training checkpoint to disk.
        /// </summary>
        public static TrainingCheckpoint Save(
            string directory,
            LanguageModel model,
            OptimizerHelper optimizer,
            TrainingCheckpointMetadata metadata)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                throw new ArgumentNullException(nameof(directory));
            }

            if (model == null)
            {
                throw new ArgumentNullException(nameof(model));
            }

            if (optimizer == null)
            {
                throw new ArgumentNullException(nameof(optimizer));
            }

            if (metadata == null)
            {
                throw new ArgumentNullException(nameof(metadata));
            }

            System.IO.Directory.CreateDirectory(directory);

            string modelPath = Path.Combine(directory, metadata.ModelFile);
            model.Save(modelPath);

            string optimizerPath = Path.Combine(directory, metadata.OptimizerFile);
            using (torch.NewDisposeScope())
            {
                optimizer.save_state_dict(optimizerPath);
            }

            using Tensor cpuRng = RngUtilities.CaptureCpuState();
            cpuRng.save(Path.Combine(directory, metadata.CpuRngStateFile));

            // Metadata beside model.bin so the checkpoint can be loaded by Prima.Inference / Prima.FineTuning.
            // checkpoint.json goes last: a checkpoint without it is incomplete and is ignored.
            ModelSerializer.SaveMetadata(model, Path.ChangeExtension(modelPath, ".json"));

            TrainingCheckpoint checkpoint = new TrainingCheckpoint(directory, metadata);
            checkpoint.WriteMetadata();
            return checkpoint;
        }

        /// <summary>
        /// Gets the path of the model metadata (shape and tokenizer) saved beside the weights.
        /// </summary>
        public string ModelMetadataPath => Path.ChangeExtension(ModelPath, ".json");

        /// <summary>
        /// Finds the newest checkpoint directly inside a folder that a run can be resumed from.
        /// Incomplete checkpoints and those of finished runs are skipped.
        /// </summary>
        /// <param name="root">The checkpoint folder (for example "mygpt-checkpoints").</param>
        /// <param name="modelName">Only consider this model's checkpoints, or null for any.</param>
        /// <returns>The checkpoint, or null if there is none.</returns>
        public static TrainingCheckpoint? FindLatest(string root, string? modelName = null)
        {
            return Enumerate(root)
                .Where(c => c.Metadata.Resumable && c.IsComplete)
                .Where(c => modelName == null || string.Equals(c.Metadata.ModelName, modelName, StringComparison.Ordinal))
                .OrderByDescending(c => c.Metadata.CreatedUtc)
                .ThenByDescending(c => c.Metadata.GlobalStep)
                .FirstOrDefault();
        }

        /// <summary>
        /// Marks every checkpoint of this checkpoint's run, in the same folder, as finished so it is no longer
        /// offered for resuming. The files are kept.
        /// </summary>
        public void Dismiss()
        {
            string? root = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Directory)));
            if (Metadata.RunId == null || root == null)
            {
                Metadata.Resumable = false;
                WriteMetadata();
                return;
            }

            Dismiss(root, c => c.Metadata.RunId == Metadata.RunId);
            Metadata.Resumable = false;
        }

        /// <summary>
        /// Explains why a run with the given settings cannot continue from this checkpoint, or returns null if it can.
        /// Epochs, learning rate, dropout, device and safety settings may differ; everything that determines the
        /// weights' shape or the order of batches must match.
        /// </summary>
        /// <param name="configuration">The configuration of the run that wants to resume.</param>
        /// <param name="tokenizer">Its tokenizer, or null to skip that check.</param>
        /// <param name="dataFingerprint">Its data fingerprint (<see cref="TrainingDataFingerprint"/>), or null to skip that check.</param>
        /// <returns>The first conflict found, or null.</returns>
        public string? DescribeConflict(ModelConfiguration configuration, ITokenizer? tokenizer = null, string? dataFingerprint = null)
        {
            if (configuration == null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            ModelConfiguration saved = Metadata.Configuration;
            (string Name, object Saved, object Requested)[] settings =
            {
                ("layers", saved.NumberOfLayers, configuration.NumberOfLayers),
                ("heads", saved.NumberOfHeads, configuration.NumberOfHeads),
                ("embedding size", saved.EmbeddingDimension, configuration.EmbeddingDimension),
                ("feed-forward size", saved.FeedForwardDimension, configuration.FeedForwardDimension),
                ("context size", saved.ContextSize, configuration.ContextSize),
                ("tokenizer", saved.TokenizerType, configuration.TokenizerType),
                ("batch size", saved.BatchSize, configuration.BatchSize),
                ("streaming", saved.UseStreamingBatches, configuration.UseStreamingBatches),
                ("overlap", saved.UseStreamingBatches ? saved.SlidingWindowOverlap : 0, configuration.UseStreamingBatches ? configuration.SlidingWindowOverlap : 0),
            };

            foreach ((string name, object was, object now) in settings)
            {
                if (!was.Equals(now))
                {
                    return $"the checkpoint used {name} {was.ToString()!.ToLowerInvariant()}, this run uses {now.ToString()!.ToLowerInvariant()}";
                }
            }

            if (tokenizer != null && File.Exists(ModelMetadataPath))
            {
                ModelMetadata model = ModelSerializer.LoadMetadata(ModelMetadataPath);
                string savedTokenizer = JsonSerializer.Serialize(TokenizerFactory.CreateData(TokenizerFactory.Create(model)));
                if (savedTokenizer != JsonSerializer.Serialize(TokenizerFactory.CreateData(tokenizer)))
                {
                    return "the tokenizer vocabulary is different";
                }
            }

            if (dataFingerprint != null && Metadata.DataFingerprint != null && dataFingerprint != Metadata.DataFingerprint)
            {
                return "the training data has changed since the checkpoint was saved";
            }

            return null;
        }

        internal static IEnumerable<TrainingCheckpoint> Enumerate(string root)
        {
            if (!System.IO.Directory.Exists(root))
            {
                yield break;
            }

            foreach (string directory in System.IO.Directory.GetDirectories(root))
            {
                TrainingCheckpoint? checkpoint = null;
                try
                {
                    checkpoint = Load(directory);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is InvalidOperationException)
                {
                    // Not a checkpoint, or an incomplete one.
                }

                if (checkpoint != null)
                {
                    yield return checkpoint;
                }
            }
        }

        internal static void Dismiss(string root, Func<TrainingCheckpoint, bool> filter)
        {
            foreach (TrainingCheckpoint checkpoint in Enumerate(root).Where(c => c.Metadata.Resumable && filter(c)))
            {
                checkpoint.Metadata.Resumable = false;
                checkpoint.WriteMetadata();
            }
        }

        private bool IsComplete => File.Exists(ModelPath) && File.Exists(OptimizerPath) && File.Exists(ModelMetadataPath);

        private void WriteMetadata()
        {
            // Write beside, then swap, so an interruption never leaves a truncated file.
            string path = Path.Combine(Directory, MetadataFileName);
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(Metadata, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, path, overwrite: true);
        }

        /// <summary>
        /// Loads checkpoint metadata from disk.
        /// </summary>
        public static TrainingCheckpoint Load(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                throw new ArgumentNullException(nameof(directory));
            }

            string metadataPath = Path.Combine(directory, MetadataFileName);
            if (!File.Exists(metadataPath))
            {
                throw new FileNotFoundException($"Checkpoint metadata not found: {metadataPath}");
            }

            string json = File.ReadAllText(metadataPath);
            TrainingCheckpointMetadata? metadata = JsonSerializer.Deserialize<TrainingCheckpointMetadata>(json);
            if (metadata == null)
            {
                throw new InvalidOperationException("Failed to deserialize checkpoint metadata.");
            }

            return new TrainingCheckpoint(directory, metadata);
        }
    }
}
