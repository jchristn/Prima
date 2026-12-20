namespace Prima.Core.Export
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Text;

    /// <summary>
    /// Tokenizer helpers shared by the exporters: resolving the tokenizer for a model and converting
    /// Prima vocabularies into llama.cpp's byte-level BPE ("gpt2") tokenizer representation.
    /// </summary>
    public static class ExportTokenizer
    {
        /// <summary>llama.cpp token type: normal token.</summary>
        public const int TokenTypeNormal = 1;

        /// <summary>llama.cpp token type: control (special) token.</summary>
        public const int TokenTypeControl = 3;

        private static readonly string[] ByteToUnicode = BuildByteToUnicode();

        /// <summary>
        /// Returns <paramref name="tokenizer"/> if provided, otherwise recreates it from the configuration.
        /// </summary>
        public static ITokenizer Resolve(ITokenizer? tokenizer, ModelConfiguration config)
        {
            if (tokenizer != null)
            {
                return tokenizer;
            }

            try
            {
                return TokenizerFactory.Create(config);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is System.IO.IOException)
            {
                throw new InvalidOperationException(
                    $"The model's {config.TokenizerType} tokenizer could not be recreated for export ({ex.Message}). " +
                    "Export through LanguageModel (which passes its tokenizer) or pass the tokenizer to the exporter.",
                    ex);
            }
        }

        /// <summary>
        /// Gets each token's string form, indexed by token id. Special tokens use their display names (e.g. &lt;PAD&gt;).
        /// </summary>
        public static List<string> TokenStrings(ITokenizer tokenizer)
        {
            if (tokenizer is BpeTokenizer bpe)
            {
                return bpe.GetVocabularyList();
            }

            List<string> tokens = new List<string>(tokenizer.VocabularySize);
            for (int id = 0; id < tokenizer.VocabularySize; id++)
            {
                tokens.Add(tokenizer.DecodeToken(id));
            }

            return tokens;
        }

        /// <summary>
        /// Encodes UTF-8 bytes with GPT-2's reversible byte-to-unicode mapping (as used by llama.cpp's BPE vocabularies).
        /// </summary>
        public static string ByteEncode(ReadOnlySpan<byte> bytes)
        {
            StringBuilder builder = new StringBuilder(bytes.Length);
            foreach (byte b in bytes)
            {
                builder.Append(ByteToUnicode[b]);
            }

            return builder.ToString();
        }

        /// <summary>
        /// Encodes a string's UTF-8 bytes with GPT-2's byte-to-unicode mapping.
        /// </summary>
        public static string ByteEncode(string text)
        {
            return ByteEncode(Encoding.UTF8.GetBytes(text));
        }

        /// <summary>
        /// Converts a Prima tokenizer to llama.cpp's byte-level BPE vocabulary (tokenizer.ggml.model = "gpt2").
        /// </summary>
        /// <param name="tokenizer">The Prima tokenizer.</param>
        /// <returns>The vocabulary, token types and merges.</returns>
        /// <exception cref="NotSupportedException">The tokenizer cannot be represented exactly enough for llama.cpp.</exception>
        public static GgufVocabulary ToGgufVocabulary(ITokenizer tokenizer)
        {
            switch (tokenizer)
            {
                case ByteTokenizer byteTokenizer:
                    return ByteVocabulary(byteTokenizer);
                case CharacterTokenizer character:
                    return CharacterVocabulary(character);
                case BpeTokenizer bpe:
                    return BpeVocabulary(bpe);
                case WordTokenizer:
                    throw new NotSupportedException(
                        "GGUF export does not support the word tokenizer: llama.cpp has no whole-word, case-insensitive tokenizer, " +
                        "so prompts would be tokenized differently from training. Use ONNX export (which records the vocabulary " +
                        "in its metadata), or train with the byte, character or BPE tokenizer for llama.cpp.");
                default:
                    throw new NotSupportedException($"GGUF export does not support the {tokenizer.GetType().Name} tokenizer.");
            }
        }

        private static GgufVocabulary ByteVocabulary(ByteTokenizer tokenizer)
        {
            GgufVocabulary vocabulary = NewVocabulary(tokenizer, unknownToken: null);
            for (int b = 0; b < 256; b++)
            {
                vocabulary.Tokens[b + 3] = ByteToUnicode[b];
            }

            return vocabulary;
        }

        private static GgufVocabulary CharacterVocabulary(CharacterTokenizer tokenizer)
        {
            GgufVocabulary vocabulary = NewVocabulary(tokenizer, tokenizer.UnknownToken);
            MergeSet merges = new MergeSet();

            for (int id = 0; id < tokenizer.VocabularySize; id++)
            {
                if (vocabulary.TokenTypes[id] == TokenTypeControl)
                {
                    continue;
                }

                string element = tokenizer.DecodeToken(id);
                RequireWellFormed(element, "character", id);
                vocabulary.Tokens[id] = ByteEncode(element);
                AddCodePointMerges(element, merges);
            }

            // Multi-code-point text elements (e.g. "\r\n", base letter + combining mark) are assembled
            // code point by code point after every code point has been assembled from its bytes.
            for (int id = 0; id < tokenizer.VocabularySize; id++)
            {
                if (vocabulary.TokenTypes[id] == TokenTypeControl)
                {
                    continue;
                }

                List<string> codePoints = CodePoints(tokenizer.DecodeToken(id));
                string current = ByteEncode(codePoints[0]);
                for (int i = 1; i < codePoints.Count; i++)
                {
                    string next = ByteEncode(codePoints[i]);
                    merges.Add(current, next);
                    current += next;
                }
            }

            vocabulary.Merges.AddRange(merges.Items);
            return vocabulary;
        }

        private static GgufVocabulary BpeVocabulary(BpeTokenizer tokenizer)
        {
            List<string> tokens = tokenizer.GetVocabularyList();
            if (tokens.Count != tokenizer.VocabularySize)
            {
                throw new NotSupportedException("The BPE vocabulary has gaps in its token ids and cannot be exported to GGUF.");
            }

            GgufVocabulary vocabulary = NewVocabulary(tokenizer, tokenizer.UnknownToken);
            MergeSet merges = new MergeSet();

            for (int id = 0; id < tokens.Count; id++)
            {
                if (vocabulary.TokenTypes[id] == TokenTypeControl)
                {
                    vocabulary.Tokens[id] = tokens[id];
                    continue;
                }

                RequireWellFormed(tokens[id], "BPE", id);
                vocabulary.Tokens[id] = ByteEncode(tokens[id]);

                // Prima's BPE starts from characters, llama.cpp's from bytes: first rebuild every
                // multi-byte character from its bytes, then apply Prima's merges in order.
                AddCodePointMerges(tokens[id], merges);
            }

            foreach ((string left, string right) in tokenizer.GetMerges())
            {
                RequireWellFormed(left + right, "BPE merge", -1);
                merges.Add(ByteEncode(left), ByteEncode(right));
            }

            vocabulary.Merges.AddRange(merges.Items);
            return vocabulary;
        }

        private static GgufVocabulary NewVocabulary(ITokenizer tokenizer, int? unknownToken)
        {
            GgufVocabulary vocabulary = new GgufVocabulary
            {
                BosTokenId = tokenizer.BosToken,
                EosTokenId = tokenizer.EosToken,
                PadTokenId = tokenizer.PadToken,
                UnknownTokenId = unknownToken
            };

            for (int id = 0; id < tokenizer.VocabularySize; id++)
            {
                vocabulary.Tokens.Add(string.Empty);
                vocabulary.TokenTypes.Add(TokenTypeNormal);
            }

            void MarkControl(int id, string text)
            {
                vocabulary.Tokens[id] = text;
                vocabulary.TokenTypes[id] = TokenTypeControl;
            }

            MarkControl(tokenizer.PadToken, "<PAD>");
            MarkControl(tokenizer.BosToken, "<BOS>");
            MarkControl(tokenizer.EosToken, "<EOS>");
            if (unknownToken.HasValue)
            {
                MarkControl(unknownToken.Value, "<UNK>");
            }

            return vocabulary;
        }

        private static void AddCodePointMerges(string text, MergeSet merges)
        {
            foreach (string codePoint in CodePoints(text))
            {
                byte[] bytes = Encoding.UTF8.GetBytes(codePoint);
                string current = ByteToUnicode[bytes[0]];
                for (int i = 1; i < bytes.Length; i++)
                {
                    merges.Add(current, ByteToUnicode[bytes[i]]);
                    current += ByteToUnicode[bytes[i]];
                }
            }
        }

        private static List<string> CodePoints(string text)
        {
            List<string> result = new List<string>();
            for (int i = 0; i < text.Length; i += char.IsSurrogatePair(text, i) ? 2 : 1)
            {
                result.Add(char.ConvertFromUtf32(char.ConvertToUtf32(text, i)));
            }

            return result;
        }

        private static void RequireWellFormed(string text, string kind, int id)
        {
            if (string.IsNullOrEmpty(text))
            {
                throw new NotSupportedException($"The {kind} token {id} is empty and cannot be exported to GGUF.");
            }

            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    i++;
                    continue;
                }

                if (char.IsSurrogate(text[i]))
                {
                    string where = id >= 0 ? "token " + id.ToString(CultureInfo.InvariantCulture) : "a merge rule";
                    throw new NotSupportedException(
                        $"The {kind} vocabulary contains half of a UTF-16 surrogate pair ({where}), which has no UTF-8 form, " +
                        "so it cannot be exported to GGUF. This happens when a BPE vocabulary is trained on text with emoji or " +
                        "other characters outside the Basic Multilingual Plane.");
                }
            }
        }

        private static string[] BuildByteToUnicode()
        {
            // GPT-2 bytes_to_unicode(): printable bytes map to themselves, the rest to U+0100 onwards.
            string[] map = new string[256];
            int next = 0;
            for (int b = 0; b < 256; b++)
            {
                bool printable = (b >= '!' && b <= '~') || (b >= 0xA1 && b <= 0xAC) || (b >= 0xAE && b <= 0xFF);
                map[b] = printable ? ((char)b).ToString() : ((char)(256 + next++)).ToString();
            }

            return map;
        }

        private sealed class MergeSet
        {
            private readonly HashSet<string> _seen = new HashSet<string>(StringComparer.Ordinal);

            public List<string> Items { get; } = new List<string>();

            public void Add(string left, string right)
            {
                string merge = left + " " + right;
                if (_seen.Add(merge))
                {
                    Items.Add(merge);
                }
            }
        }
    }

    /// <summary>
    /// A vocabulary in llama.cpp's GGUF tokenizer representation.
    /// </summary>
    public sealed class GgufVocabulary
    {
        /// <summary>Gets the token strings (byte-level BPE encoded), indexed by id.</summary>
        public List<string> Tokens { get; } = new List<string>();

        /// <summary>Gets the llama.cpp token types, indexed by id.</summary>
        public List<int> TokenTypes { get; } = new List<int>();

        /// <summary>Gets the merge rules ("left right"), in priority order.</summary>
        public List<string> Merges { get; } = new List<string>();

        /// <summary>Gets or sets the beginning-of-sequence token id.</summary>
        public int BosTokenId { get; set; }

        /// <summary>Gets or sets the end-of-sequence token id.</summary>
        public int EosTokenId { get; set; }

        /// <summary>Gets or sets the padding token id.</summary>
        public int PadTokenId { get; set; }

        /// <summary>Gets or sets the unknown token id, if the tokenizer has one.</summary>
        public int? UnknownTokenId { get; set; }
    }
}
