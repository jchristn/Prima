namespace Prima.Core
{
    using System.Collections.Generic;
    using System.Text;

    /// <summary>
    /// A byte-level tokenizer for text processing.
    /// Each byte (0-255) maps directly to a token, plus special tokens.
    /// </summary>
    public class Tokenizer
    {
        /// <summary>
        /// Special token index for padding.
        /// </summary>
        public const int PadToken = 0;

        /// <summary>
        /// Special token index for beginning of sequence.
        /// </summary>
        public const int BosToken = 1;

        /// <summary>
        /// Special token index for end of sequence.
        /// </summary>
        public const int EosToken = 2;

        /// <summary>
        /// Offset for byte values to account for special tokens.
        /// </summary>
        private const int ByteOffset = 3;

        /// <summary>
        /// Gets the total vocabulary size (256 bytes + special tokens).
        /// </summary>
        public int VocabularySize => 256 + ByteOffset;

        /// <summary>
        /// Initializes a new instance of the Tokenizer class.
        /// </summary>
        public Tokenizer()
        {
        }

        /// <summary>
        /// Encodes a string into a sequence of token indices.
        /// </summary>
        /// <param name="text">The text to encode.</param>
        /// <returns>An array of token indices.</returns>
        public long[] Encode(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            long[] tokens = new long[bytes.Length];

            for (int i = 0; i < bytes.Length; i++)
            {
                tokens[i] = bytes[i] + ByteOffset;
            }

            return tokens;
        }

        /// <summary>
        /// Encodes a string with beginning and end of sequence tokens.
        /// </summary>
        /// <param name="text">The text to encode.</param>
        /// <returns>An array of token indices with BOS and EOS tokens.</returns>
        public long[] EncodeWithSpecialTokens(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            long[] tokens = new long[bytes.Length + 2];

            tokens[0] = BosToken;

            for (int i = 0; i < bytes.Length; i++)
            {
                tokens[i + 1] = bytes[i] + ByteOffset;
            }

            tokens[tokens.Length - 1] = EosToken;

            return tokens;
        }

        /// <summary>
        /// Decodes a sequence of token indices back into a string.
        /// </summary>
        /// <param name="tokens">The token indices to decode.</param>
        /// <returns>The decoded string.</returns>
        public string Decode(long[] tokens)
        {
            List<byte> bytes = new List<byte>();

            foreach (long token in tokens)
            {
                if (token >= ByteOffset && token < VocabularySize)
                {
                    bytes.Add((byte)(token - ByteOffset));
                }
            }

            return Encoding.UTF8.GetString(bytes.ToArray());
        }

        /// <summary>
        /// Decodes a single token index to its string representation.
        /// </summary>
        /// <param name="token">The token index to decode.</param>
        /// <returns>The decoded character or special token representation.</returns>
        public string DecodeToken(long token)
        {
            if (token == PadToken)
            {
                return "<PAD>";
            }

            if (token == BosToken)
            {
                return "<BOS>";
            }

            if (token == EosToken)
            {
                return "<EOS>";
            }

            if (token >= ByteOffset && token < VocabularySize)
            {
                byte b = (byte)(token - ByteOffset);
                return Encoding.UTF8.GetString(new[] { b });
            }

            return "<UNK>";
        }
    }
}
