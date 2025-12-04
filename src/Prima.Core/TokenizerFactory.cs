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
                    Characters = ct.GetVocabulary()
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
                _ => new CharacterTokenizer(config.CharacterSet)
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
            if (data.Vocabulary == null || data.Merges == null)
            {
                throw new ArgumentException("Missing vocabulary or merges in tokenizer data");
            }

            var vocab = new Dictionary<string, int>();
            for (int i = 0; i < data.Vocabulary.Count; i++)
            {
                vocab[data.Vocabulary[i]] = i;
            }

            var merges = data.Merges
                .Select(m => {
                    var parts = m.Split(' ', 2);
                    return (parts[0], parts[1]);
                })
                .ToList();

            return new BpeTokenizer(vocab, merges);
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
                Merges = tokenizer.GetMergesList()
            };
        }
    }
}
