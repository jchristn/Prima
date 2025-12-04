namespace Prima.Core
{
    /// <summary>
    /// Contains a batch of training data with input and target sequences.
    /// </summary>
    public class TrainingBatch
    {
        /// <summary>
        /// Gets the input token sequences [batch_size, context_size].
        /// </summary>
        public long[,] Inputs { get; }

        /// <summary>
        /// Gets the target token sequences [batch_size, context_size].
        /// </summary>
        public long[,] Targets { get; }

        /// <summary>
        /// Gets the batch size.
        /// </summary>
        public int BatchSize => Inputs.GetLength(0);

        /// <summary>
        /// Gets the sequence length.
        /// </summary>
        public int SequenceLength => Inputs.GetLength(1);

        /// <summary>
        /// Initializes a new instance of the TrainingBatch class.
        /// </summary>
        /// <param name="inputs">The input sequences.</param>
        /// <param name="targets">The target sequences.</param>
        public TrainingBatch(long[,] inputs, long[,] targets)
        {
            Inputs = inputs;
            Targets = targets;
        }
    }
}
