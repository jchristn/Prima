namespace Prima.Core
{
    /// <summary>
    /// Configuration settings for creating and training a transformer language model.
    /// </summary>
    public class ModelConfiguration
    {
        /// <summary>
        /// Gets or sets the name of the model.
        /// </summary>
        public string ModelName { get; set; } = "PrimaGPT";

        /// <summary>
        /// Gets or sets the size of the vocabulary (number of unique tokens).
        /// </summary>
        public int VocabularySize { get; set; } = 256;

        /// <summary>
        /// Gets or sets the embedding dimension size.
        /// </summary>
        public int EmbeddingDimension { get; set; } = 128;

        /// <summary>
        /// Gets or sets the number of attention heads.
        /// </summary>
        public int NumberOfHeads { get; set; } = 4;

        /// <summary>
        /// Gets or sets the number of transformer layers.
        /// </summary>
        public int NumberOfLayers { get; set; } = 4;

        /// <summary>
        /// Gets or sets the feed-forward hidden dimension.
        /// </summary>
        public int FeedForwardDimension { get; set; } = 512;

        /// <summary>
        /// Gets or sets the context window size (maximum sequence length).
        /// </summary>
        public int ContextSize { get; set; } = 128;

        /// <summary>
        /// Gets or sets the dropout rate for regularization.
        /// </summary>
        public float DropoutRate { get; set; } = 0.1f;

        /// <summary>
        /// Gets or sets the number of training epochs.
        /// </summary>
        public int Epochs { get; set; } = 10;

        /// <summary>
        /// Gets or sets the learning rate for training.
        /// </summary>
        public float LearningRate { get; set; } = 0.001f;

        /// <summary>
        /// Gets or sets the batch size for training.
        /// </summary>
        public int BatchSize { get; set; } = 32;

        /// <summary>
        /// Gets or sets whether to use streaming batches with a sliding window.
        /// </summary>
        public bool UseStreamingBatches { get; set; } = false;

        /// <summary>
        /// Gets or sets the overlap between consecutive sliding windows.
        /// Must be less than ContextSize.
        /// </summary>
        public int SlidingWindowOverlap { get; set; } = 0;

        /// <summary>
        /// Gets or sets the tokenizer type to use.
        /// </summary>
        public TokenizerType TokenizerType { get; set; } = TokenizerType.Byte;

        /// <summary>
        /// Gets or sets the path to tokenizer vocabulary file (for Word/BPE).
        /// </summary>
        public string? TokenizerVocabularyPath { get; set; }

        /// <summary>
        /// Gets or sets the path to tokenizer merges file (for BPE).
        /// </summary>
        public string? TokenizerMergesPath { get; set; }

        /// <summary>
        /// Gets or sets the character set for character tokenizer.
        /// Options: "ascii", "extended", "custom", or a string of characters.
        /// </summary>
        public string? CharacterSet { get; set; }

        /// <summary>
        /// Gets or sets the device preference for training/inference.
        /// Default: Auto (use GPU if available, fallback to CPU).
        /// </summary>
        public DeviceManager.DevicePreference DevicePreference { get; set; }
            = DeviceManager.DevicePreference.Auto;

        /// <summary>
        /// Gets or sets the minimum GPU memory required in MB.
        /// If GPU has less memory, falls back to CPU.
        /// Default: 512MB.
        /// </summary>
        public int MinimumGpuMemoryMb { get; set; } = 512;
    }
}
