namespace Prima.Core
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Text.RegularExpressions;

    /// <summary>
    /// Word-level tokenizer. Each word maps to a token.
    /// </summary>
    public class WordTokenizer : ITokenizer
    {
        private const int SpecialTokenCount = 4; // PAD, BOS, EOS, UNK

        private static readonly HashSet<string> ContractionEndings =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "s", "t", "re", "ve", "m", "ll", "d" };

        private readonly Dictionary<string, int> _wordToId;
        private readonly Dictionary<int, string> _idToWord;
        private readonly Regex _tokenPattern;

        /// <inheritdoc />
        public int PadToken => 0;

        /// <inheritdoc />
        public int BosToken => 1;

        /// <inheritdoc />
        public int EosToken => 2;

        /// <summary>
        /// Gets the token ID for unknown words.
        /// </summary>
        public int UnknownToken => 3;

        /// <inheritdoc />
        public int VocabularySize { get; }

        /// <inheritdoc />
        public TokenizerType Type => TokenizerType.Word;

        /// <summary>
        /// Initializes a word tokenizer with the specified vocabulary.
        /// </summary>
        /// <param name="vocabulary">Words to include in vocabulary.</param>
        /// <param name="caseSensitive">Whether tokenization is case-sensitive.</param>
        public WordTokenizer(IEnumerable<string> vocabulary, bool caseSensitive = false)
        {
            _wordToId = new Dictionary<string, int>(
                caseSensitive ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
            _idToWord = new Dictionary<int, string>();

            // Pattern: words and individual punctuation
            _tokenPattern = new Regex(@"\w+|[^\w\s]", RegexOptions.Compiled);

            int id = SpecialTokenCount;

            foreach (string word in vocabulary.Distinct())
            {
                string key = caseSensitive ? word : word.ToLowerInvariant();

                if (!_wordToId.ContainsKey(key))
                {
                    _wordToId[key] = id;
                    _idToWord[id] = word;
                    id++;
                }
            }

            VocabularySize = id;
        }

        /// <summary>
        /// Creates a word tokenizer from a text corpus.
        /// </summary>
        /// <param name="text">Text to build vocabulary from.</param>
        /// <param name="maxVocabularySize">Maximum vocabulary size.</param>
        /// <param name="minFrequency">Minimum word frequency to include.</param>
        public static WordTokenizer FromText(
            string text,
            int maxVocabularySize = 50000,
            int minFrequency = 2)
        {
            var pattern = new Regex(@"\w+|[^\w\s]", RegexOptions.Compiled);
            var wordCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (Match match in pattern.Matches(text))
            {
                string word = match.Value.ToLowerInvariant();
                wordCounts[word] = wordCounts.GetValueOrDefault(word) + 1;
            }

            var vocabulary = wordCounts
                .Where(kv => kv.Value >= minFrequency)
                .OrderByDescending(kv => kv.Value)
                .Take(maxVocabularySize - SpecialTokenCount)
                .Select(kv => kv.Key);

            return new WordTokenizer(vocabulary);
        }

        /// <summary>
        /// Creates a word tokenizer from a vocabulary file.
        /// </summary>
        /// <param name="filePath">Path to vocabulary file (one word per line).</param>
        public static WordTokenizer FromFile(string filePath)
        {
            var vocabulary = File.ReadAllLines(filePath)
                .Where(line => !string.IsNullOrWhiteSpace(line));

            return new WordTokenizer(vocabulary);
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

            var matches = _tokenPattern.Matches(text);
            long[] tokens = new long[matches.Count];

            for (int i = 0; i < matches.Count; i++)
            {
                string word = matches[i].Value;
                tokens[i] = _wordToId.TryGetValue(word, out int id)
                    ? id
                    : UnknownToken;
            }

            return tokens;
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
            StringBuilder sb = new StringBuilder();
            string? beforePrevious = null;
            string? previous = null;
            bool insideQuotes = false;

            foreach (long token in tokens)
            {
                if (token < SpecialTokenCount) continue;

                if (_idToWord.TryGetValue((int)token, out string? word) && word.Length > 0)
                {
                    // Spacing depends only on what came before, so a longer sequence never changes text already decoded
                    // (streaming relies on this).
                    if (previous != null && NeedsSpace(beforePrevious, previous, word, insideQuotes))
                    {
                        sb.Append(' ');
                    }

                    if (word == "\"")
                    {
                        insideQuotes = !insideQuotes;
                    }

                    sb.Append(word);
                    beforePrevious = previous;
                    previous = word;
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// Decides whether a space belongs between two tokens. The tokenizer discards whitespace, so this applies
        /// ordinary English typography: "hello, world", "(see below)", "don't", "well-known", "3.14", "1,000".
        /// </summary>
        private static bool NeedsSpace(string? beforePrevious, string previous, string current, bool insideQuotes)
        {
            const string Opening = "([{<\u201C\u2018\u00BF\u00A1";
            const string JoinsNext = "-/\\@#$\u00A3\u20AC~^*_\u2013\u2014";
            const string SpacedBefore = "@#$\u00A3\u20AC&+=";

            char left = previous[previous.Length - 1];
            char right = current[0];
            bool leftIsWord = char.IsLetterOrDigit(left) || (left == '_' && previous.Length > 1);
            bool rightIsWord = char.IsLetterOrDigit(right) || (right == '_' && current.Length > 1);

            if (!leftIsWord && (Opening.Contains(left) || JoinsNext.Contains(left)))
            {
                return false;
            }

            if (current == "\"")
            {
                return !insideQuotes; // Space before an opening quote, none before a closing one.
            }

            if (previous == "\"" && insideQuotes)
            {
                return false; // Just after an opening quote.
            }

            if (!rightIsWord)
            {
                return Opening.Contains(right) || SpacedBefore.Contains(right);
            }

            if (leftIsWord)
            {
                return true;
            }

            bool afterNumber = beforePrevious != null && beforePrevious.All(char.IsDigit);
            bool number = current.All(char.IsDigit);
            switch (left)
            {
                case '\'':
                case '\u2019':
                    // Contractions and possessives (don't, it's, o'clock) join; a plural possessive (dogs' tails) does not.
                    return beforePrevious != null
                        && beforePrevious.Length > 1
                        && char.IsLetterOrDigit(beforePrevious[0])
                        && !ContractionEndings.Contains(current);
                case '.':
                case ':':
                    return !(afterNumber && number);
                case ',':
                    return !(afterNumber && number && beforePrevious!.Length <= 3 && current.Length == 3);
                default:
                    return true;
            }
        }

        /// <inheritdoc />
        public string DecodeToken(long token)
        {
            if (token == PadToken) return "<PAD>";
            if (token == BosToken) return "<BOS>";
            if (token == EosToken) return "<EOS>";
            if (token == UnknownToken) return "<UNK>";

            return _idToWord.TryGetValue((int)token, out string? word)
                ? word
                : "<UNK>";
        }

        /// <summary>
        /// Saves the vocabulary to a file.
        /// </summary>
        /// <param name="filePath">Path to save vocabulary.</param>
        public void SaveVocabulary(string filePath)
        {
            var words = _idToWord
                .OrderBy(kv => kv.Key)
                .Select(kv => kv.Value);

            File.WriteAllLines(filePath, words);
        }

        /// <summary>
        /// Gets out-of-vocabulary rate for a text.
        /// </summary>
        /// <param name="text">Text to analyze.</param>
        /// <returns>Percentage of tokens that are unknown.</returns>
        public double GetOovRate(string text)
        {
            var tokens = Encode(text);

            if (tokens.Length == 0) return 0;

            int unknownCount = tokens.Count(t => t == UnknownToken);
            return (double)unknownCount / tokens.Length;
        }

        /// <summary>
        /// Gets the vocabulary as a list of words (for serialization).
        /// Words are ordered by token ID.
        /// </summary>
        /// <returns>List of vocabulary words.</returns>
        public List<string> GetVocabularyList()
        {
            return _idToWord
                .OrderBy(kv => kv.Key)
                .Select(kv => kv.Value)
                .ToList();
        }
    }
}
