namespace Prima.Core
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;

    /// <summary>
    /// Factory for creating tokenizer instances.
    /// </summary>
    public static class TokenizerFactory
    {
        /// <summary>
        /// Creates a tokenizer based on configuration.
        /// </summary>
        /// <param name="config">Model configuration.</param>
        /// <returns>Configured tokenizer instance.</returns>
        public static ITokenizer Create(ModelConfiguration config)
        {
            return config.TokenizerType switch
            {
                TokenizerType.Byte => new ByteTokenizer(),

                TokenizerType.Character => CreateCharacterTokenizer(config),

                TokenizerType.Word => CreateWordTokenizer(config),

                TokenizerType.Bpe => CreateBpeTokenizer(config),

                _ => throw new ArgumentException(
                    $"Unknown tokenizer type: {config.TokenizerType}")
            };
        }

        /// <summary>
        /// Creates a tokenizer from saved metadata.
        /// </summary>
        /// <param name="metadata">Model metadata with tokenizer data.</param>
        /// <returns>Restored tokenizer instance.</returns>
        public static ITokenizer Create(ModelMetadata metadata)
        {
            if (metadata.Tokenizer == null)
            {
                // Legacy model without tokenizer data - assume byte
                return new ByteTokenizer();
            }

            return metadata.TokenizerType switch
            {
                TokenizerType.Byte => new ByteTokenizer(),

                TokenizerType.Character => CreateCharacterFromData(metadata.Tokenizer),

                TokenizerType.Word => CreateWordFromData(metadata.Tokenizer),

                TokenizerType.Bpe => CreateBpeFromData(metadata.Tokenizer),

                _ => throw new ArgumentException(
                    $"Unknown tokenizer type: {metadata.TokenizerType}")
            };
        }

        /// <summary>
        /// Creates tokenizer data for serialization.
        /// </summary>
        /// <param name="tokenizer">Tokenizer to serialize.</param>
        /// <returns>Serializable tokenizer data.</returns>
        public static TokenizerData CreateData(ITokenizer tokenizer)
        {
            return tokenizer switch
            {
                ByteTokenizer => new TokenizerData(),

                CharacterTokenizer ct => new TokenizerData
                {
                    Characters = ct.GetVocabulary(),
                    CharacterList = ct.GetVocabularyList()
                },

                WordTokenizer wt => CreateWordData(wt),

                BpeTokenizer bt => CreateBpeData(bt),

                _ => throw new ArgumentException(
                    $"Unknown tokenizer type: {tokenizer.GetType().Name}")
            };
        }

        private static CharacterTokenizer CreateCharacterTokenizer(ModelConfiguration config)
        {
            if (string.IsNullOrEmpty(config.CharacterSet))
            {
                return CharacterTokenizer.CreateAscii();
            }

            return config.CharacterSet.ToLowerInvariant() switch
            {
                "ascii" => CharacterTokenizer.CreateAscii(),
                "extended" => CharacterTokenizer.CreateExtendedAscii(),
                _ => CharacterTokenizer.FromText(config.CharacterSet)
            };
        }

        private static WordTokenizer CreateWordTokenizer(ModelConfiguration config)
        {
            if (string.IsNullOrEmpty(config.TokenizerVocabularyPath))
            {
                throw new ArgumentException(
                    "TokenizerVocabularyPath required for Word tokenizer");
            }

            if (!File.Exists(config.TokenizerVocabularyPath))
            {
                throw new FileNotFoundException(
                    $"Vocabulary file not found: {config.TokenizerVocabularyPath}");
            }

            return WordTokenizer.FromFile(config.TokenizerVocabularyPath);
        }

        private static BpeTokenizer CreateBpeTokenizer(ModelConfiguration config)
        {
            if (string.IsNullOrEmpty(config.TokenizerVocabularyPath) ||
                string.IsNullOrEmpty(config.TokenizerMergesPath))
            {
                throw new ArgumentException(
                    "TokenizerVocabularyPath and TokenizerMergesPath required for BPE tokenizer");
            }

            return BpeTokenizer.FromFiles(
                config.TokenizerVocabularyPath,
                config.TokenizerMergesPath);
        }

        private static CharacterTokenizer CreateCharacterFromData(TokenizerData data)
        {
            if (data.CharacterList != null && data.CharacterList.Count > 0)
            {
                return new CharacterTokenizer(data.CharacterList);
            }

            if (string.IsNullOrEmpty(data.Characters))
            {
                return CharacterTokenizer.CreateAscii();
            }

            return new CharacterTokenizer(data.Characters);
        }

        private static WordTokenizer CreateWordFromData(TokenizerData data)
        {
            if (data.Vocabulary == null || data.Vocabulary.Count == 0)
            {
                throw new ArgumentException("No vocabulary in tokenizer data");
            }

            return new WordTokenizer(data.Vocabulary);
        }

        private static BpeTokenizer CreateBpeFromData(TokenizerData data)
        {
            if (data.Vocabulary == null || (data.Merges == null && data.MergePairs == null))
            {
                throw new ArgumentException("Missing vocabulary or merges in tokenizer data");
            }

            var vocab = new Dictionary<string, int>();
            for (int i = 0; i < data.Vocabulary.Count; i++)
            {
                vocab[data.Vocabulary[i]] = i;
            }

            List<(string, string)> merges = data.MergePairs != null
                ? data.MergePairs
                    .Where(pair => pair != null && pair.Length == 2)
                    .Select(pair => (pair[0], pair[1]))
                    .ToList()
                : data.Merges!
                    .Select(m => SplitLegacyMerge(m, vocab))
                    .ToList();

            return new BpeTokenizer(vocab, merges);
        }

        /// <summary>
        /// Splits a legacy "left right" merge line. When a token itself contains spaces, picks the split whose
        /// halves and concatenation are all in the vocabulary.
        /// </summary>
        internal static (string, string) SplitLegacyMerge(string merge, Dictionary<string, int> vocab)
        {
            for (int i = merge.IndexOf(' '); i >= 0; i = merge.IndexOf(' ', i + 1))
            {
                string left = merge.Substring(0, i);
                string right = merge.Substring(i + 1);
                if (left.Length > 0 && right.Length > 0 &&
                    vocab.ContainsKey(left) && vocab.ContainsKey(right) && vocab.ContainsKey(left + right))
                {
                    return (left, right);
                }
            }

            var parts = merge.Split(' ', 2);
            return (parts[0], parts.Length > 1 ? parts[1] : string.Empty);
        }

        private static TokenizerData CreateWordData(WordTokenizer tokenizer)
        {
            return new TokenizerData
            {
                Vocabulary = tokenizer.GetVocabularyList()
            };
        }

        private static TokenizerData CreateBpeData(BpeTokenizer tokenizer)
        {
            return new TokenizerData
            {
                Vocabulary = tokenizer.GetVocabularyList(),
                Merges = tokenizer.GetMergesList(),
                MergePairs = tokenizer.GetMergePairs()
            };
        }
    }
}
