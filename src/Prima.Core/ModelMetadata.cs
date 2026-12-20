namespace Prima.Core
{
    using System.Collections.Generic;

    /// <summary>
    /// Metadata for a saved transformer language model.
    /// </summary>
    public class ModelMetadata
    {
        /// <summary>
        /// Gets or sets the model configuration.
        /// </summary>
        public ModelConfiguration Configuration { get; set; } = new ModelConfiguration();

        /// <summary>
        /// Gets or sets the model version.
        /// </summary>
        public string Version { get; set; } = "1.1";

        /// <summary>
        /// Gets or sets the architecture type.
        /// </summary>
        public string Architecture { get; set; } = "Transformer";

        /// <summary>
        /// Gets or sets the tokenizer type used by this model.
        /// </summary>
        public TokenizerType TokenizerType { get; set; } = TokenizerType.Byte;

        /// <summary>
        /// Gets or sets embedded tokenizer data (vocabulary, etc.).
        /// </summary>
        public TokenizerData? Tokenizer { get; set; }
    }

    /// <summary>
    /// Embedded tokenizer data for serialization.
    /// </summary>
    public class TokenizerData
    {
        /// <summary>
        /// Character vocabulary (for Character tokenizer).
        /// </summary>
        public string? Characters { get; set; }

        /// <summary>
        /// Word vocabulary (for Word tokenizer).
        /// </summary>
        public List<string>? Vocabulary { get; set; }

        /// <summary>
        /// BPE merge rules (for BPE tokenizer), each formatted as "left right".
        /// Kept for compatibility; <see cref="MergePairs"/> is preferred when present because it keeps tokens that contain spaces intact.
        /// </summary>
        public List<string>? Merges { get; set; }

        /// <summary>
        /// BPE merge rules as [left, right] pairs (for BPE tokenizer). Preferred over <see cref="Merges"/> when present.
        /// </summary>
        public List<string[]>? MergePairs { get; set; }

        /// <summary>
        /// Character vocabulary as a list of text elements in token order (for Character tokenizer).
        /// Preferred over <see cref="Characters"/> when present because it keeps multi-character elements
        /// (such as "\r\n" or emoji with modifiers) as single tokens.
        /// </summary>
        public List<string>? CharacterList { get; set; }
    }
}
