namespace Prima.Core
{
    /// <summary>
    /// Options for controlling training checkpoints and resume behavior.
    /// </summary>
    public class TrainingRunOptions
    {
        /// <summary>
        /// Gets or sets the directory where checkpoints are saved.
        /// </summary>
        public string? CheckpointDirectory { get; set; }

        /// <summary>
        /// Gets or sets the number of epochs between checkpoints.
        /// </summary>
        public int CheckpointEveryEpochs { get; set; } = 1;

        /// <summary>
        /// Gets or sets whether to save a final checkpoint when training completes.
        /// </summary>
        public bool SaveFinalCheckpoint { get; set; } = true;

        /// <summary>
        /// Gets or sets the checkpoint directory to resume from.
        /// </summary>
        public string? ResumeFromCheckpointDirectory { get; set; }
    }
}
