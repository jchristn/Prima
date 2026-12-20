namespace Prima.Core
{
    using System;

    /// <summary>
    /// Sampling and decoding settings for text generation.
    /// </summary>
    /// <remarks>
    /// Sampling is applied in this order: repetition penalty, temperature, top-k, then top-p (nucleus).
    /// The defaults (temperature 1, top-k 0, top-p 1, repetition penalty 1) sample from the model's full distribution,
    /// which matches the original temperature-only generation methods.
    /// </remarks>
    public sealed class GenerationOptions
    {
        /// <summary>
        /// Gets or sets the maximum number of new tokens to generate. Default 1024.
        /// </summary>
        public int MaxNewTokens { get; set; } = 1024;

        /// <summary>
        /// Gets or sets the sampling temperature. Higher is more random; values at or below 0 pick the most likely
        /// token every time (greedy decoding). Default 1.0.
        /// </summary>
        public float Temperature { get; set; } = 1.0f;

        /// <summary>
        /// Gets or sets how many of the most likely tokens to sample from. 0 turns top-k filtering off. Default 0.
        /// </summary>
        public int TopK { get; set; }

        /// <summary>
        /// Gets or sets the nucleus (top-p) threshold: sample only from the smallest set of tokens whose probabilities
        /// add up to at least this value. 1.0 turns it off. Must be greater than 0 and at most 1. Default 1.0.
        /// </summary>
        public float TopP { get; set; } = 1.0f;

        /// <summary>
        /// Gets or sets the repetition penalty applied to tokens that already appear in the context
        /// (CTRL-style: positive logits are divided by it, negative logits multiplied). 1.0 means no penalty;
        /// values above 1 discourage repetition. Must be greater than 0. Default 1.0.
        /// </summary>
        public float RepetitionPenalty { get; set; } = 1.0f;

        /// <summary>
        /// Gets or sets how many of the most recent tokens the repetition penalty looks at. 0 uses the whole
        /// context (prompt and generated text). Default 0.
        /// </summary>
        public int RepetitionPenaltyWindow { get; set; }

        /// <summary>
        /// Gets or sets an optional seed for reproducible sampling. Null uses a random seed.
        /// </summary>
        public int? Seed { get; set; }

        /// <summary>
        /// Gets or sets a value indicating whether generation stops when the model produces the end-of-sequence token.
        /// Default true.
        /// </summary>
        public bool StopAtEndOfSequence { get; set; } = true;

        /// <summary>
        /// Gets or sets a value indicating whether text-producing methods include special tokens
        /// (for example <c>&lt;UNK&gt;</c> or a final <c>&lt;EOS&gt;</c>) in the returned text. Default false.
        /// </summary>
        public bool IncludeSpecialTokens { get; set; }

        /// <summary>
        /// Throws if any setting is out of range.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Thrown when a setting is out of range.</exception>
        public void Validate()
        {
            if (MaxNewTokens < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(MaxNewTokens), MaxNewTokens, "MaxNewTokens cannot be negative.");
            }

            if (float.IsNaN(Temperature) || float.IsInfinity(Temperature))
            {
                throw new ArgumentOutOfRangeException(nameof(Temperature), Temperature, "Temperature must be a finite number.");
            }

            if (TopK < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(TopK), TopK, "TopK cannot be negative (0 turns it off).");
            }

            if (!(TopP > 0f && TopP <= 1f))
            {
                throw new ArgumentOutOfRangeException(nameof(TopP), TopP, "TopP must be greater than 0 and at most 1 (1 turns it off).");
            }

            if (!(RepetitionPenalty > 0f) || float.IsInfinity(RepetitionPenalty))
            {
                throw new ArgumentOutOfRangeException(nameof(RepetitionPenalty), RepetitionPenalty, "RepetitionPenalty must be greater than 0 (1 turns it off).");
            }

            if (RepetitionPenaltyWindow < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(RepetitionPenaltyWindow), RepetitionPenaltyWindow, "RepetitionPenaltyWindow cannot be negative (0 uses the whole context).");
            }
        }

        /// <summary>
        /// Creates a copy of these options.
        /// </summary>
        /// <returns>A copy.</returns>
        public GenerationOptions Clone()
        {
            return (GenerationOptions)MemberwiseClone();
        }
    }

    /// <summary>
    /// A token produced during generation together with the text it adds.
    /// </summary>
    /// <param name="TokenId">The generated token ID.</param>
    /// <param name="Text">
    /// The text this token adds to the output. It can be empty, for example for a special token when
    /// <see cref="GenerationOptions.IncludeSpecialTokens"/> is off, or for the first byte of a multi-byte character
    /// (the character appears with its last byte).
    /// </param>
    public readonly record struct GeneratedToken(long TokenId, string Text);
}
