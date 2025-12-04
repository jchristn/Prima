namespace Prima.Core
{
    /// <summary>
    /// Defines the contract for text tokenization.
    /// </summary>
    public interface ITokenizer
    {
        /// <summary>
        /// Gets the total vocabulary size (number of unique tokens).
        /// </summary>
        int VocabularySize { get; }

        /// <summary>
        /// Gets the token ID used for padding sequences.
        /// </summary>
        int PadToken { get; }

        /// <summary>
        /// Gets the token ID for beginning of sequence.
        /// </summary>
        int BosToken { get; }

        /// <summary>
        /// Gets the token ID for end of sequence.
        /// </summary>
        int EosToken { get; }

        /// <summary>
        /// Gets the tokenizer type identifier.
        /// </summary>
        TokenizerType Type { get; }

        /// <summary>
        /// Encodes text into a sequence of token IDs.
        /// </summary>
        /// <param name="text">The text to encode.</param>
        /// <returns>Array of token IDs.</returns>
        long[] Encode(string text);

        /// <summary>
        /// Encodes text with BOS and EOS tokens.
        /// </summary>
        /// <param name="text">The text to encode.</param>
        /// <returns>Array of token IDs with special tokens.</returns>
        long[] EncodeWithSpecialTokens(string text);

        /// <summary>
        /// Decodes a sequence of token IDs back to text.
        /// </summary>
        /// <param name="tokens">The token IDs to decode.</param>
        /// <returns>The decoded text.</returns>
        string Decode(long[] tokens);

        /// <summary>
        /// Decodes a single token ID to its string representation.
        /// </summary>
        /// <param name="token">The token ID to decode.</param>
        /// <returns>String representation of the token.</returns>
        string DecodeToken(long token);
    }
}
