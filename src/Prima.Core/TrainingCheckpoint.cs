namespace Prima.Core
{
    using System;
    using System.IO;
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
            optimizer.save_state_dict(optimizerPath);

            using Tensor cpuRng = RngUtilities.CaptureCpuState();
            cpuRng.save(Path.Combine(directory, metadata.CpuRngStateFile));

            string metadataPath = Path.Combine(directory, MetadataFileName);
            JsonSerializerOptions options = new JsonSerializerOptions
            {
                WriteIndented = true
            };

            File.WriteAllText(metadataPath, JsonSerializer.Serialize(metadata, options));

            return new TrainingCheckpoint(directory, metadata);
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
