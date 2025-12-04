namespace Prima.Core
{
    /// <summary>
    /// Specifies the type of tokenization strategy.
    /// </summary>
    public enum TokenizerType
    {
        /// <summary>
        /// Byte-level tokenization. Each UTF-8 byte becomes a token.
        /// Vocabulary size: 259 (256 bytes + 3 special tokens).
        /// </summary>
        Byte = 0,

        /// <summary>
        /// Character-level tokenization. Each Unicode character becomes a token.
        /// Vocabulary size: Varies based on character set.
        /// </summary>
        Character = 1,

        /// <summary>
        /// Word-level tokenization. Each word becomes a token.
        /// Vocabulary size: Varies based on vocabulary file.
        /// </summary>
        Word = 2,

        /// <summary>
        /// Byte Pair Encoding (BPE) subword tokenization.
        /// Vocabulary size: Configurable (typically 8000-50000).
        /// </summary>
        Bpe = 3
    }
}
