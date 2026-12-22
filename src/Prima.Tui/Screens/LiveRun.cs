namespace Prima.Tui.Screens
{
    using System.Collections.Generic;

    /// <summary>
    /// The state of a training or fine-tuning run at one moment.
    /// </summary>
    public sealed class LiveRun
    {
        /// <summary>The current epoch, from 1.</summary>
        public int Epoch { get; init; }

        /// <summary>The number of epochs.</summary>
        public int Epochs { get; init; }

        /// <summary>The current batch, from 1.</summary>
        public int Batch { get; init; }

        /// <summary>The number of batches in an epoch.</summary>
        public int Batches { get; init; }

        /// <summary>The loss of the last batch.</summary>
        public float Loss { get; init; }

        /// <summary>The loss averaged over the epoch.</summary>
        public float AverageLoss { get; init; }

        /// <summary>The speed.</summary>
        public float TokensPerSecond { get; init; }

        /// <summary>The time since the start.</summary>
        public string Elapsed { get; init; } = string.Empty;

        /// <summary>The expected time to the end.</summary>
        public string Remaining { get; init; } = string.Empty;

        /// <summary>The file (or JSONL record) being trained on, with its place in the run. Empty when unknown.</summary>
        public string File { get; init; } = string.Empty;

        /// <summary>The losses so far, oldest first.</summary>
        public IReadOnlyList<float> Losses { get; init; } = new List<float>();
    }
}
