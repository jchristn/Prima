namespace Prima.Core
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Metadata captured for a training or fine-tuning run.
    /// </summary>
    public class TrainingRunMetadata
    {
        /// <summary>
        /// Gets or sets the run identifier.
        /// </summary>
        public string RunId { get; set; } = Guid.NewGuid().ToString("N");

        /// <summary>
        /// Gets or sets the run type (train or finetune).
        /// </summary>
        public string RunType { get; set; } = "train";

        /// <summary>
        /// Gets or sets the time the run started (UTC).
        /// </summary>
        public DateTime StartedUtc { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Gets or sets the time the run completed (UTC).
        /// </summary>
        public DateTime? CompletedUtc { get; set; }

        /// <summary>
        /// Gets or sets the random seed used for the run.
        /// </summary>
        public int? Seed { get; set; }

        /// <summary>
        /// Gets or sets the number of epochs for the run.
        /// </summary>
        public int Epochs { get; set; }

        /// <summary>
        /// Gets or sets the learning rate used for the run.
        /// </summary>
        public float LearningRate { get; set; }

        /// <summary>
        /// Gets or sets the batch size used for the run.
        /// </summary>
        public int BatchSize { get; set; }

        /// <summary>
        /// Gets or sets the context size used for the run.
        /// </summary>
        public int ContextSize { get; set; }

        /// <summary>
        /// Gets or sets whether streaming batches were used.
        /// </summary>
        public bool UseStreamingBatches { get; set; }

        /// <summary>
        /// Gets or sets the sliding window overlap when streaming.
        /// </summary>
        public int SlidingWindowOverlap { get; set; }

        /// <summary>
        /// Gets or sets whether JSONL structured data was used.
        /// </summary>
        public bool IsStructured { get; set; }

        /// <summary>
        /// Gets or sets the JSONL split filter when structured data is used.
        /// </summary>
        public string? JsonlSplit { get; set; }

        /// <summary>
        /// Gets or sets whether metadata lines were included for structured data.
        /// </summary>
        public bool? IncludeMetadata { get; set; }

        /// <summary>
        /// Gets or sets whether feature lines were included for structured data.
        /// </summary>
        public bool? IncludeFeatures { get; set; }

        /// <summary>
        /// Gets or sets whether annotation lines were included for structured data.
        /// </summary>
        public bool? IncludeAnnotations { get; set; }

        /// <summary>
        /// Gets or sets the dataset file hashes.
        /// </summary>
        public List<DatasetFileHash> Dataset { get; set; } = new List<DatasetFileHash>();

        /// <summary>
        /// Gets or sets the checkpoint directory used for the run.
        /// </summary>
        public string? CheckpointDirectory { get; set; }

        /// <summary>
        /// Gets or sets the checkpoint used to resume the run.
        /// </summary>
        public string? ResumedFromCheckpoint { get; set; }
    }
}
