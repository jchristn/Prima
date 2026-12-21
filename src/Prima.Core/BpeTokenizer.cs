namespace Prima.Core
{
    using System;
    using System.Collections.Concurrent;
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
        private const string FileHeader = "#prima-bpe 2";
        private const int MaxEncodeCacheEntries = 200_000;
        private static readonly Regex DefaultPreTokenizePattern = new Regex(
            @"'s|'t|'re|'ve|'m|'ll|'d| ?\w+| ?\d+| ?[^\s\w\d]+|\s+(?!\S)|\s+",
            RegexOptions.Compiled);

        private readonly Dictionary<string, int> _tokenToId;
        private readonly Dictionary<int, string> _idToToken;
        private readonly List<(string, string)> _merges;
        private readonly Dictionary<(string, string), string> _mergeCache;
        private readonly Regex _preTokenizePattern;
        private readonly ConcurrentDictionary<string, long[]> _encodeCache = new ConcurrentDictionary<string, long[]>(StringComparer.Ordinal);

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
            foreach (string s in SplitSymbols(text).Distinct())
            {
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
                kv => SplitSymbols(kv.Key));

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
        /// Learns a BPE vocabulary and merge rules from a collection of documents.
        /// </summary>
        /// <remarks>
        /// Produces the same kind of tokenizer as <see cref="Train(string, int)"/>, but counts pairs incrementally so it
        /// stays fast on multi-megabyte corpora, and is deterministic (ties are broken by symbol order). Every character
        /// seen in the documents is in the base vocabulary, so the training text never produces UNK.
        /// </remarks>
        /// <param name="texts">The training documents.</param>
        /// <param name="vocabSize">Target vocabulary size, including the 4 special tokens. Training stops earlier when no pair occurs at least <paramref name="minPairFrequency"/> times.</param>
        /// <param name="minPairFrequency">Minimum number of occurrences for a pair to be merged. Default 2.</param>
        /// <returns>Trained BPE tokenizer.</returns>
        public static BpeTokenizer Train(IEnumerable<string> texts, int vocabSize, int minPairFrequency = 2)
        {
            if (texts == null)
            {
                throw new ArgumentNullException(nameof(texts));
            }

            if (vocabSize < SpecialTokenCount)
            {
                throw new ArgumentOutOfRangeException(nameof(vocabSize), vocabSize, $"Vocabulary size must be at least {SpecialTokenCount}.");
            }

            // Count pre-tokenized words across all documents.
            var wordFreqs = new Dictionary<string, long>(StringComparer.Ordinal);
            var characters = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string text in texts)
            {
                if (string.IsNullOrEmpty(text))
                {
                    continue;
                }

                foreach (Match match in DefaultPreTokenizePattern.Matches(text))
                {
                    wordFreqs[match.Value] = wordFreqs.GetValueOrDefault(match.Value) + 1;
                }

                foreach (string symbol in SplitSymbols(text))
                {
                    characters.Add(symbol);
                }
            }

            var vocab = new Dictionary<string, int>(StringComparer.Ordinal)
            {
                ["<PAD>"] = 0,
                ["<BOS>"] = 1,
                ["<EOS>"] = 2,
                ["<UNK>"] = 3,
            };
            var merges = new List<(string, string)>();

            // Symbol table (symbol ID -> string); the base symbols are single characters (Unicode scalar values).
            var symbols = new List<string>();
            var symbolIds = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string s in characters)
            {
                symbolIds[s] = symbols.Count;
                symbols.Add(s);
                if (!vocab.ContainsKey(s))
                {
                    vocab[s] = vocab.Count;
                }
            }

            var words = new List<int[]>(wordFreqs.Count);
            var freqs = new List<long>(wordFreqs.Count);
            foreach (var (word, freq) in wordFreqs.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                int[] split = SplitSymbols(word).Select(symbol => symbolIds[symbol]).ToArray();

                words.Add(split);
                freqs.Add(freq);
            }

            var pairCounts = new Dictionary<long, long>();
            var pairWords = new Dictionary<long, HashSet<int>>();
            var heap = new PriorityQueue<long, (long NegativeCount, long Key)>();
            var touched = new HashSet<long>();

            void PushTouched()
            {
                foreach (long key in touched)
                {
                    long count = pairCounts.GetValueOrDefault(key);
                    if (count > 0)
                    {
                        heap.Enqueue(key, (-count, key));
                    }
                }

                touched.Clear();
            }

            void UpdateWordPairs(int wordIndex, int sign)
            {
                int[] split = words[wordIndex];
                long delta = freqs[wordIndex] * sign;
                for (int i = 0; i < split.Length - 1; i++)
                {
                    long key = ((long)split[i] << 32) | (uint)split[i + 1];
                    long count = pairCounts.GetValueOrDefault(key) + delta;
                    pairCounts[key] = count;
                    if (sign > 0)
                    {
                        if (!pairWords.TryGetValue(key, out HashSet<int>? set))
                        {
                            set = new HashSet<int>();
                            pairWords[key] = set;
                        }

                        set.Add(wordIndex);
                    }

                    touched.Add(key);
                }
            }

            for (int w = 0; w < words.Count; w++)
            {
                UpdateWordPairs(w, +1);
            }

            PushTouched();

            while (vocab.Count < vocabSize && heap.TryDequeue(out long bestKey, out var priority))
            {
                long currentCount = pairCounts.GetValueOrDefault(bestKey);
                if (currentCount <= 0 || currentCount != -priority.NegativeCount)
                {
                    continue; // Stale heap entry.
                }

                if (currentCount < minPairFrequency)
                {
                    break;
                }

                int left = (int)(bestKey >> 32);
                int right = (int)(bestKey & 0xFFFFFFFF);
                string merged = symbols[left] + symbols[right];
                if (!symbolIds.TryGetValue(merged, out int mergedId))
                {
                    mergedId = symbols.Count;
                    symbolIds[merged] = mergedId;
                    symbols.Add(merged);
                }

                if (!vocab.ContainsKey(merged))
                {
                    vocab[merged] = vocab.Count;
                }

                merges.Add((symbols[left], symbols[right]));

                if (!pairWords.Remove(bestKey, out HashSet<int>? affected))
                {
                    continue;
                }

                foreach (int wordIndex in affected)
                {
                    int[] split = words[wordIndex];
                    UpdateWordPairs(wordIndex, -1);

                    var rewritten = new List<int>(split.Length);
                    int i = 0;
                    while (i < split.Length)
                    {
                        if (i < split.Length - 1 && split[i] == left && split[i + 1] == right)
                        {
                            rewritten.Add(mergedId);
                            i += 2;
                        }
                        else
                        {
                            rewritten.Add(split[i]);
                            i++;
                        }
                    }

                    words[wordIndex] = rewritten.ToArray();
                    UpdateWordPairs(wordIndex, +1);
                }

                pairCounts.Remove(bestKey);
                touched.Remove(bestKey);
                PushTouched();
            }

            return new BpeTokenizer(vocab, merges);
        }

        /// <summary>
        /// Splits text into BPE base symbols: one per Unicode scalar value, so a character outside the
        /// Basic Multilingual Plane (such as an emoji) is one symbol rather than two UTF-16 surrogates.
        /// For text without surrogate pairs this is one symbol per character.
        /// </summary>
        private static List<string> SplitSymbols(string text)
        {
            var symbols = new List<string>(text.Length);
            foreach (Rune rune in text.EnumerateRunes())
            {
                symbols.Add(rune.ToString());
            }

            return symbols;
        }

        /// <summary>
        /// Loads a BPE tokenizer from files.
        /// </summary>
        /// <remarks>
        /// Reads files written by <see cref="Save"/>, whose first line is <c>#prima-bpe 2</c> and whose tokens escape
        /// whitespace (<c>\s</c> space, <c>\n</c> newline, <c>\r</c>, <c>\t</c>, <c>\\</c> backslash). Files without that
        /// line are read as plain text: one token per line (blank lines skipped), and "left right" merges.
        /// </remarks>
        /// <param name="vocabPath">Path to vocabulary file.</param>
        /// <param name="mergesPath">Path to merges file.</param>
        public static BpeTokenizer FromFiles(string vocabPath, string mergesPath)
        {
            string[] vocabLines = File.ReadAllLines(vocabPath);
            var vocab = new Dictionary<string, int>();
            if (vocabLines.Length > 0 && vocabLines[0] == FileHeader)
            {
                for (int i = 1; i < vocabLines.Length; i++)
                {
                    if (!vocab.TryAdd(Unescape(vocabLines[i]), i - 1))
                    {
                        throw new InvalidDataException($"Duplicate token on line {i + 1} of {vocabPath}.");
                    }
                }
            }
            else
            {
                int id = 0;
                foreach (string line in vocabLines)
                {
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        vocab[line] = id++;
                    }
                }
            }

            string[] mergeLines = File.ReadAllLines(mergesPath);
            bool escapedMerges = mergeLines.Length > 0 && mergeLines[0] == FileHeader;
            var merges = new List<(string, string)>();

            foreach (string line in escapedMerges ? mergeLines.Skip(1) : mergeLines)
            {
                if (escapedMerges)
                {
                    var parts = line.Split(' ');
                    if (parts.Length != 2)
                    {
                        throw new InvalidDataException($"Invalid merge in {mergesPath}: \"{line}\".");
                    }

                    merges.Add((Unescape(parts[0]), Unescape(parts[1])));
                }
                else if (line.Contains(' '))
                {
                    merges.Add(TokenizerFactory.SplitLegacyMerge(line, vocab));
                }
            }

            return new BpeTokenizer(vocab, merges);
        }

        private static string Escape(string token)
        {
            return token
                .Replace("\\", "\\\\")
                .Replace(" ", "\\s")
                .Replace("\n", "\\n")
                .Replace("\r", "\\r")
                .Replace("\t", "\\t");
        }

        private static string Unescape(string text)
        {
            if (!text.Contains('\\'))
            {
                return text;
            }

            var result = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] != '\\' || i == text.Length - 1)
                {
                    result.Append(text[i]);
                    continue;
                }

                i++;
                result.Append(text[i] switch
                {
                    's' => ' ',
                    'n' => '\n',
                    'r' => '\r',
                    't' => '\t',
                    _ => text[i],
                });
            }

            return result.ToString();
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

            if (_encodeCache.TryGetValue(word, out long[]? cached))
            {
                return new List<long>(cached);
            }

            // Start with characters
            var tokens = SplitSymbols(word);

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
            List<long> ids = tokens.Select(t =>
                _tokenToId.TryGetValue(t, out int id) ? (long)id : UnknownToken
            ).ToList();

            if (_encodeCache.Count < MaxEncodeCacheEntries)
            {
                _encodeCache.TryAdd(word, ids.ToArray());
            }

            return ids;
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
        /// Saves the tokenizer to files that <see cref="FromFiles"/> restores exactly, including tokens that contain
        /// spaces or line breaks.
        /// </summary>
        /// <param name="vocabPath">Path for vocabulary file.</param>
        /// <param name="mergesPath">Path for merges file.</param>
        public void Save(string vocabPath, string mergesPath)
        {
            var vocabLines = _tokenToId
                .OrderBy(kv => kv.Value)
                .Select(kv => kv.Key);

            File.WriteAllLines(vocabPath, vocabLines.Select(Escape).Prepend(FileHeader));

            var mergeLines = _merges.Select(m => $"{Escape(m.Item1)} {Escape(m.Item2)}");
            File.WriteAllLines(mergesPath, mergeLines.Prepend(FileHeader));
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
        /// Gets the merge rules as ordered pairs. Unlike <see cref="GetMergesList"/>, this round-trips merges whose
        /// tokens contain spaces (for example " t" + "he").
        /// </summary>
        /// <returns>List of merge rules as two-element arrays.</returns>
        public List<string[]> GetMergePairs()
        {
            return _merges
                .Select(m => new[] { m.Item1, m.Item2 })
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
