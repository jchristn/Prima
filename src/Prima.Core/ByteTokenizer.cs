namespace Prima.Core
{
    using System.Collections.Generic;
    using System.Text;

    /// <summary>
    /// Byte-level tokenizer. Each UTF-8 byte (0-255) maps to a token.
    /// </summary>
    public class ByteTokenizer : ITokenizer
    {
        /// <summary>
        /// Offset for byte values to account for special tokens.
        /// </summary>
        private const int ByteOffset = 3;

        /// <inheritdoc />
        public int PadToken => 0;

        /// <inheritdoc />
        public int BosToken => 1;

        /// <inheritdoc />
        public int EosToken => 2;

        /// <inheritdoc />
        public int VocabularySize => 256 + ByteOffset;

        /// <inheritdoc />
        public TokenizerType Type => TokenizerType.Byte;

        /// <summary>
        /// Initializes a new instance of the ByteTokenizer class.
        /// </summary>
        public ByteTokenizer()
        {
        }

        /// <inheritdoc />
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

        /// <inheritdoc />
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

        /// <inheritdoc />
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

        /// <inheritdoc />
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
