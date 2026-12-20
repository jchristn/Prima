namespace Prima.Core
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Text.RegularExpressions;

    /// <summary>
    /// Byte Pair Encoding (BPE) tokenizer for subword tokenization.
    /// </summary>
    public class BpeTokenizer : ITokenizer
    {
        private const int SpecialTokenCount = 4; // PAD, BOS, EOS, UNK
        private static readonly Regex DefaultPreTokenizePattern = new Regex(
            @"'s|'t|'re|'ve|'m|'ll|'d| ?\w+| ?\d+| ?[^\s\w\d]+|\s+(?!\S)|\s+",
            RegexOptions.Compiled);

        private readonly Dictionary<string, int> _tokenToId;
        private readonly Dictionary<int, string> _idToToken;
        private readonly List<(string, string)> _merges;
        private readonly Dictionary<(string, string), string> _mergeCache;
        private readonly Regex _preTokenizePattern;

        /// <inheritdoc />
        public int PadToken => 0;

        /// <inheritdoc />
        public int BosToken => 1;

        /// <inheritdoc />
        public int EosToken => 2;

        /// <summary>
        /// Gets the token ID for unknown tokens.
        /// </summary>
        public int UnknownToken => 3;

        /// <inheritdoc />
        public int VocabularySize { get; }

        /// <inheritdoc />
        public TokenizerType Type => TokenizerType.Bpe;

        /// <summary>
        /// Initializes BPE tokenizer with vocabulary and merge rules.
        /// </summary>
        /// <param name="vocabulary">Token to ID mapping.</param>
        /// <param name="merges">Ordered list of merge operations.</param>
        public BpeTokenizer(
            Dictionary<string, int> vocabulary,
            List<(string, string)> merges)
        {
            _tokenToId = new Dictionary<string, int>(vocabulary);
            _idToToken = vocabulary.ToDictionary(kv => kv.Value, kv => kv.Key);
            _merges = merges;
            _mergeCache = new Dictionary<(string, string), string>();

            // Build merge cache
            foreach (var (a, b) in merges)
            {
                _mergeCache[(a, b)] = a + b;
            }

            // GPT-2 style pre-tokenization pattern
            _preTokenizePattern = DefaultPreTokenizePattern;

            VocabularySize = vocabulary.Count;
        }

        /// <summary>
        /// Trains a BPE tokenizer on text.
        /// </summary>
        /// <param name="text">Training text.</param>
        /// <param name="vocabSize">Target vocabulary size.</param>
        /// <returns>Trained BPE tokenizer.</returns>
        public static BpeTokenizer Train(string text, int vocabSize = 8000)
        {
            // Start with character vocabulary
            var vocab = new Dictionary<string, int>();
            var merges = new List<(string, string)>();

            // Add special tokens
            vocab["<PAD>"] = 0;
            vocab["<BOS>"] = 1;
            vocab["<EOS>"] = 2;
            vocab["<UNK>"] = 3;

            // Add all unique bytes/characters
            int nextId = SpecialTokenCount;
            foreach (char c in text.Distinct())
            {
                string s = c.ToString();
                if (!vocab.ContainsKey(s))
                {
                    vocab[s] = nextId++;
                }
            }

            // Pre-tokenize into words
            var wordFreqs = new Dictionary<string, int>();

            foreach (Match match in DefaultPreTokenizePattern.Matches(text))
            {
                string word = match.Value;
                wordFreqs[word] = wordFreqs.GetValueOrDefault(word) + 1;
            }

            // Split each word into characters
            var wordSplits = wordFreqs.ToDictionary(
                kv => kv.Key,
                kv => kv.Key.Select(c => c.ToString()).ToList());

            // Perform merges until vocabulary size reached
            while (vocab.Count < vocabSize)
            {
                // Count pairs
                var pairCounts = new Dictionary<(string, string), int>();

                foreach (var (word, freq) in wordFreqs)
                {
                    var splits = wordSplits[word];

                    for (int i = 0; i < splits.Count - 1; i++)
                    {
                        var pair = (splits[i], splits[i + 1]);
                        pairCounts[pair] = pairCounts.GetValueOrDefault(pair) + freq;
                    }
                }

                if (pairCounts.Count == 0) break;

                // Find most frequent pair
                var bestPair = pairCounts.OrderByDescending(kv => kv.Value).First().Key;
                string merged = bestPair.Item1 + bestPair.Item2;

                // Add to vocabulary and merges
                vocab[merged] = nextId++;
                merges.Add(bestPair);

                // Update word splits
                foreach (var word in wordSplits.Keys.ToList())
                {
                    var splits = wordSplits[word];
                    var newSplits = new List<string>();
                    int i = 0;

                    while (i < splits.Count)
                    {
                        if (i < splits.Count - 1 &&
                            splits[i] == bestPair.Item1 &&
                            splits[i + 1] == bestPair.Item2)
                        {
                            newSplits.Add(merged);
                            i += 2;
                        }
                        else
                        {
                            newSplits.Add(splits[i]);
                            i++;
                        }
                    }

                    wordSplits[word] = newSplits;
                }
            }

            return new BpeTokenizer(vocab, merges);
        }

        /// <summary>
        /// Loads a BPE tokenizer from files.
        /// </summary>
        /// <param name="vocabPath">Path to vocabulary file.</param>
        /// <param name="mergesPath">Path to merges file.</param>
        public static BpeTokenizer FromFiles(string vocabPath, string mergesPath)
        {
            var vocab = new Dictionary<string, int>();
            int id = 0;

            foreach (string line in File.ReadAllLines(vocabPath))
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    vocab[line] = id++;
                }
            }

            var merges = new List<(string, string)>();

            foreach (string line in File.ReadAllLines(mergesPath))
            {
                var parts = line.Split(' ', 2);
                if (parts.Length == 2)
                {
                    merges.Add((parts[0], parts[1]));
                }
            }

            return new BpeTokenizer(vocab, merges);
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

            var result = new List<long>();
            var matches = _preTokenizePattern.Matches(text);

            foreach (Match match in matches)
            {
                string word = match.Value;
                var tokens = BpeEncode(word);
                result.AddRange(tokens);
            }

            return result.ToArray();
        }

        private List<long> BpeEncode(string word)
        {
            if (string.IsNullOrEmpty(word))
            {
                return new List<long>();
            }

            // Start with characters
            var tokens = word.Select(c => c.ToString()).ToList();

            // Apply merges
            foreach (var (a, b) in _merges)
            {
                int i = 0;
                while (i < tokens.Count - 1)
                {
                    if (tokens[i] == a && tokens[i + 1] == b)
                    {
                        tokens[i] = a + b;
                        tokens.RemoveAt(i + 1);
                    }
                    else
                    {
                        i++;
                    }
                }
            }

            // Convert to IDs
            return tokens.Select(t =>
                _tokenToId.TryGetValue(t, out int id) ? (long)id : UnknownToken
            ).ToList();
        }

        /// <inheritdoc />
        public long[] EncodeWithSpecialTokens(string text)
        {
            var inner = Encode(text);
            var result = new long[inner.Length + 2];

            result[0] = BosToken;
            Array.Copy(inner, 0, result, 1, inner.Length);
            result[result.Length - 1] = EosToken;

            return result;
        }

        /// <inheritdoc />
        public string Decode(long[] tokens)
        {
            var sb = new StringBuilder();

            foreach (long token in tokens)
            {
                if (token >= SpecialTokenCount && _idToToken.TryGetValue((int)token, out string? t))
                {
                    sb.Append(t);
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

            return _idToToken.TryGetValue((int)token, out string? t)
                ? t
                : "<UNK>";
        }

        /// <summary>
        /// Saves the tokenizer to files.
        /// </summary>
        /// <param name="vocabPath">Path for vocabulary file.</param>
        /// <param name="mergesPath">Path for merges file.</param>
        public void Save(string vocabPath, string mergesPath)
        {
            var vocabLines = _tokenToId
                .OrderBy(kv => kv.Value)
                .Select(kv => kv.Key);

            File.WriteAllLines(vocabPath, vocabLines);

            var mergeLines = _merges.Select(m => $"{m.Item1} {m.Item2}");
            File.WriteAllLines(mergesPath, mergeLines);
        }

        /// <summary>
        /// Gets the vocabulary as a list of tokens (for serialization).
        /// Tokens are ordered by token ID.
        /// </summary>
        /// <returns>List of vocabulary tokens.</returns>
        public List<string> GetVocabularyList()
        {
            return _tokenToId
                .OrderBy(kv => kv.Value)
                .Select(kv => kv.Key)
                .ToList();
        }

        /// <summary>
        /// Gets the merge rules as a list of strings (for serialization).
        /// Each merge is formatted as "token1 token2".
        /// </summary>
        /// <returns>List of merge rules.</returns>
        public List<string> GetMergesList()
        {
            return _merges
                .Select(m => $"{m.Item1} {m.Item2}")
                .ToList();
        }

        /// <summary>
        /// Gets the merge rules in priority order as (left, right) pairs.
        /// Unlike <see cref="GetMergesList"/>, this is unambiguous when tokens contain spaces.
        /// </summary>
        /// <returns>The ordered merge rules.</returns>
        public IReadOnlyList<(string Left, string Right)> GetMerges()
        {
            return _merges.AsReadOnly();
        }
    }
}
