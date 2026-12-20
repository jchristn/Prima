namespace Prima.Core
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Text;

    /// <summary>
    /// Character-level tokenizer. Each Unicode text element (grapheme) maps to a token.
    /// Properly handles characters outside BMP (emoji, etc.) that use surrogate pairs.
    /// </summary>
    public class CharacterTokenizer : ITokenizer
    {
        private const int SpecialTokenCount = 4; // PAD, BOS, EOS, UNK

        private readonly Dictionary<string, int> _charToId;
        private readonly Dictionary<int, string> _idToChar;

        /// <inheritdoc />
        public int PadToken => 0;

        /// <inheritdoc />
        public int BosToken => 1;

        /// <inheritdoc />
        public int EosToken => 2;

        /// <summary>
        /// Gets the token ID for unknown characters.
        /// </summary>
        public int UnknownToken => 3;

        /// <inheritdoc />
        public int VocabularySize { get; }

        /// <inheritdoc />
        public TokenizerType Type => TokenizerType.Character;

        /// <summary>
        /// Initializes a character tokenizer with the specified characters.
        /// </summary>
        /// <param name="characters">The characters to include in vocabulary.</param>
        public CharacterTokenizer(IEnumerable<char> characters)
            : this(characters.Select(c => c.ToString()))
        {
        }

        /// <summary>
        /// Initializes a character tokenizer with the specified text elements.
        /// Supports full Unicode including emoji and other characters outside BMP.
        /// </summary>
        /// <param name="textElements">The text elements (graphemes) to include.</param>
        public CharacterTokenizer(IEnumerable<string> textElements)
        {
            _charToId = new Dictionary<string, int>();
            _idToChar = new Dictionary<int, string>();

            int id = SpecialTokenCount; // Start after special tokens

            foreach (string element in textElements.Distinct())
            {
                if (!string.IsNullOrEmpty(element) && !_charToId.ContainsKey(element))
                {
                    _charToId[element] = id;
                    _idToChar[id] = element;
                    id++;
                }
            }

            VocabularySize = id;
        }

        /// <summary>
        /// Creates a character tokenizer with ASCII printable characters.
        /// </summary>
        public static CharacterTokenizer CreateAscii()
        {
            var chars = Enumerable.Range(32, 95).Select(i => ((char)i).ToString());
            return new CharacterTokenizer(chars);
        }

        /// <summary>
        /// Creates a character tokenizer with extended ASCII (0-255).
        /// </summary>
        public static CharacterTokenizer CreateExtendedAscii()
        {
            var chars = Enumerable.Range(0, 256).Select(i => ((char)i).ToString());
            return new CharacterTokenizer(chars);
        }

        /// <summary>
        /// Creates a character tokenizer from a text corpus.
        /// Properly handles Unicode text elements including emoji.
        /// </summary>
        /// <param name="text">Text to extract characters from.</param>
        public static CharacterTokenizer FromText(string text)
        {
            var elements = EnumerateTextElements(text).Distinct();
            return new CharacterTokenizer(elements);
        }

        /// <inheritdoc />
        public long[] Encode(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (text.Length == 0)
            {
                return Array.Empty<long>();
            }

            var tokens = new List<long>();
            var enumerator = StringInfo.GetTextElementEnumerator(text);

            while (enumerator.MoveNext())
            {
                string element = enumerator.GetTextElement();
                tokens.Add(_charToId.TryGetValue(element, out int id) ? id : UnknownToken);
            }

            return tokens.ToArray();
        }

        /// <inheritdoc />
        public long[] EncodeWithSpecialTokens(string text)
        {
            long[] inner = Encode(text);
            long[] result = new long[inner.Length + 2];

            result[0] = BosToken;
            Array.Copy(inner, 0, result, 1, inner.Length);
            result[result.Length - 1] = EosToken;

            return result;
        }

        /// <inheritdoc />
        public string Decode(long[] tokens)
        {
            if (tokens == null)
            {
                throw new ArgumentNullException(nameof(tokens));
            }

            StringBuilder sb = new StringBuilder();

            foreach (long token in tokens)
            {
                if (token >= SpecialTokenCount && _idToChar.TryGetValue((int)token, out string? element))
                {
                    sb.Append(element);
                }
            }

            return sb.ToString();
        }

        /// <inheritdoc />
        public string DecodeToken(long token)
        {
            if (token == PadToken) return "<PAD>";
            if (token == BosToken) return "<BOS>";
            if (token == EosToken) return "<EOS>";
            if (token == UnknownToken) return "<UNK>";

            return _idToChar.TryGetValue((int)token, out string? element)
                ? element
                : "<UNK>";
        }

        /// <summary>
        /// Gets the character vocabulary as a list of text elements in token order (token IDs start at 4).
        /// </summary>
        /// <returns>The vocabulary entries.</returns>
        public List<string> GetVocabularyList()
        {
            return _idToChar.OrderBy(kv => kv.Key).Select(kv => kv.Value).ToList();
        }

        /// <summary>
        /// Gets the character vocabulary as a string.
        /// </summary>
        public string GetVocabulary()
        {
            return string.Concat(_idToChar.OrderBy(kv => kv.Key).Select(kv => kv.Value));
        }

        /// <summary>
        /// Enumerates text elements (graphemes) in a string.
        /// Properly handles surrogate pairs and combining characters.
        /// </summary>
        private static IEnumerable<string> EnumerateTextElements(string text)
        {
            var enumerator = StringInfo.GetTextElementEnumerator(text);
            while (enumerator.MoveNext())
            {
                yield return enumerator.GetTextElement();
            }
        }
    }
}
