namespace Prima.Core
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Text.RegularExpressions;

    /// <summary>
    /// Settings for building a tokenizer vocabulary from training text.
    /// </summary>
    public sealed class TokenizerBuildOptions
    {
        /// <summary>
        /// The default maximum vocabulary size for the word tokenizer.
        /// </summary>
        public const int DefaultWordVocabularySize = 20000;

        /// <summary>
        /// The default target vocabulary size for the BPE tokenizer.
        /// </summary>
        public const int DefaultBpeVocabularySize = 4000;

        /// <summary>
        /// Gets or sets the vocabulary size, including the 4 special tokens. For Word this is the maximum
        /// (the most frequent words are kept); for BPE it is the target (merges stop early if the data runs out of
        /// repeated pairs). 0 uses <see cref="DefaultWordVocabularySize"/> or <see cref="DefaultBpeVocabularySize"/>.
        /// Ignored for Byte and Character.
        /// </summary>
        public int VocabularySize { get; set; }

        /// <summary>
        /// Gets or sets how many times a word must appear to be included in a Word vocabulary. Default 2;
        /// rarer words become UNK.
        /// </summary>
        public int MinWordFrequency { get; set; } = 2;

        /// <summary>
        /// Gets or sets how many times a pair must appear to become a BPE merge. Default 2.
        /// </summary>
        public int MinPairFrequency { get; set; } = 2;

        /// <summary>
        /// Gets or sets a value indicating whether a Character vocabulary also includes the printable ASCII characters,
        /// newline and tab, so prompts with characters missing from the data still encode. Default true.
        /// </summary>
        public bool IncludeAsciiInCharacterVocabulary { get; set; } = true;
    }

    /// <summary>
    /// Builds tokenizers whose vocabulary is learned from training text, so Character, Word and BPE models can be
    /// trained without separate vocabulary files. The tokenizer is saved in the model's metadata
    /// (<see cref="ModelSerializer.SaveMetadata"/>) and restored automatically for inference and fine-tuning.
    /// </summary>
    public static class TokenizerBuilder
    {
        private static readonly Regex WordPattern = new Regex(@"\w+|[^\w\s]", RegexOptions.Compiled);

        /// <summary>
        /// Gets a value indicating whether the given tokenizer type needs a vocabulary learned from data
        /// (or supplied as files). Byte does not.
        /// </summary>
        /// <param name="type">The tokenizer type.</param>
        /// <returns>True for Character, Word and BPE.</returns>
        public static bool UsesLearnedVocabulary(TokenizerType type)
        {
            return type == TokenizerType.Character || type == TokenizerType.Word || type == TokenizerType.Bpe;
        }

        /// <summary>
        /// Gets a value indicating whether <see cref="CreateForTraining"/> will build the vocabulary from data for this
        /// configuration (as opposed to using the configured character set or vocabulary/merges files).
        /// </summary>
        /// <param name="configuration">The model configuration.</param>
        /// <returns>True when the training text is needed.</returns>
        public static bool WillBuildFromData(ModelConfiguration configuration)
        {
            if (configuration == null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            return configuration.TokenizerType switch
            {
                TokenizerType.Character => string.IsNullOrEmpty(configuration.CharacterSet),
                TokenizerType.Word => string.IsNullOrEmpty(configuration.TokenizerVocabularyPath),
                TokenizerType.Bpe => string.IsNullOrEmpty(configuration.TokenizerVocabularyPath) || string.IsNullOrEmpty(configuration.TokenizerMergesPath),
                _ => false,
            };
        }

        /// <summary>
        /// Creates the tokenizer for a new training run: uses the configured character set or vocabulary files when
        /// given (like <see cref="TokenizerFactory.Create(ModelConfiguration)"/>), otherwise learns the vocabulary
        /// from the training text.
        /// </summary>
        /// <param name="configuration">The model configuration.</param>
        /// <param name="trainingTexts">Supplies the training documents; only called when the vocabulary is built from data.</param>
        /// <param name="options">Build options, or null for defaults.</param>
        /// <returns>The tokenizer.</returns>
        public static ITokenizer CreateForTraining(
            ModelConfiguration configuration,
            Func<IEnumerable<string>> trainingTexts,
            TokenizerBuildOptions? options = null)
        {
            if (configuration == null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            if (trainingTexts == null)
            {
                throw new ArgumentNullException(nameof(trainingTexts));
            }

            return WillBuildFromData(configuration)
                ? Build(configuration.TokenizerType, trainingTexts(), options)
                : TokenizerFactory.Create(configuration);
        }

        /// <summary>
        /// Builds a tokenizer of the given type from training text.
        /// </summary>
        /// <param name="type">The tokenizer type.</param>
        /// <param name="texts">The training documents.</param>
        /// <param name="options">Build options, or null for defaults.</param>
        /// <returns>The tokenizer. Byte ignores the text.</returns>
        public static ITokenizer Build(TokenizerType type, IEnumerable<string> texts, TokenizerBuildOptions? options = null)
        {
            if (texts == null)
            {
                throw new ArgumentNullException(nameof(texts));
            }

            options ??= new TokenizerBuildOptions();

            return type switch
            {
                TokenizerType.Byte => new ByteTokenizer(),
                TokenizerType.Character => BuildCharacter(texts, options),
                TokenizerType.Word => BuildWord(texts, options),
                TokenizerType.Bpe => BuildBpe(texts, options),
                _ => throw new ArgumentException($"Unknown tokenizer type: {type}", nameof(type)),
            };
        }

        /// <summary>
        /// Builds a character tokenizer whose vocabulary is every text element in the documents
        /// (plus printable ASCII, newline and tab unless turned off).
        /// </summary>
        /// <param name="texts">The training documents.</param>
        /// <param name="options">Build options, or null for defaults.</param>
        /// <returns>The tokenizer.</returns>
        public static CharacterTokenizer BuildCharacter(IEnumerable<string> texts, TokenizerBuildOptions? options = null)
        {
            if (texts == null)
            {
                throw new ArgumentNullException(nameof(texts));
            }

            options ??= new TokenizerBuildOptions();
            List<string> elements = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);

            void Add(string element)
            {
                if (!string.IsNullOrEmpty(element) && seen.Add(element))
                {
                    elements.Add(element);
                }
            }

            if (options.IncludeAsciiInCharacterVocabulary)
            {
                Add("\n");
                Add("\t");
                for (int c = 32; c < 127; c++)
                {
                    Add(((char)c).ToString());
                }
            }

            SortedSet<string> fromData = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string text in texts)
            {
                if (string.IsNullOrEmpty(text))
                {
                    continue;
                }

                TextElementEnumerator enumerator = StringInfo.GetTextElementEnumerator(text);
                while (enumerator.MoveNext())
                {
                    string element = enumerator.GetTextElement();
                    if (!seen.Contains(element))
                    {
                        fromData.Add(element);
                    }
                }
            }

            foreach (string element in fromData)
            {
                Add(element);
            }

            return new CharacterTokenizer(elements);
        }

        /// <summary>
        /// Builds a word tokenizer from the most frequent words (and punctuation marks) in the documents.
        /// Matching is case-insensitive, like <see cref="WordTokenizer"/>.
        /// </summary>
        /// <param name="texts">The training documents.</param>
        /// <param name="options">Build options, or null for defaults.</param>
        /// <returns>The tokenizer.</returns>
        public static WordTokenizer BuildWord(IEnumerable<string> texts, TokenizerBuildOptions? options = null)
        {
            if (texts == null)
            {
                throw new ArgumentNullException(nameof(texts));
            }

            options ??= new TokenizerBuildOptions();
            int vocabularySize = options.VocabularySize > 0 ? options.VocabularySize : TokenizerBuildOptions.DefaultWordVocabularySize;
            int minFrequency = Math.Max(1, options.MinWordFrequency);

            Dictionary<string, long> counts = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (string text in texts)
            {
                if (string.IsNullOrEmpty(text))
                {
                    continue;
                }

                foreach (Match match in WordPattern.Matches(text))
                {
                    string word = match.Value.ToLowerInvariant();
                    counts[word] = counts.GetValueOrDefault(word) + 1;
                }
            }

            IEnumerable<string> vocabulary = counts
                .Where(kv => kv.Value >= minFrequency)
                .OrderByDescending(kv => kv.Value)
                .ThenBy(kv => kv.Key, StringComparer.Ordinal)
                .Take(Math.Max(0, vocabularySize - 4))
                .Select(kv => kv.Key);

            return new WordTokenizer(vocabulary);
        }

        /// <summary>
        /// Builds a BPE tokenizer by learning merges from the documents.
        /// </summary>
        /// <param name="texts">The training documents.</param>
        /// <param name="options">Build options, or null for defaults.</param>
        /// <returns>The tokenizer.</returns>
        public static BpeTokenizer BuildBpe(IEnumerable<string> texts, TokenizerBuildOptions? options = null)
        {
            if (texts == null)
            {
                throw new ArgumentNullException(nameof(texts));
            }

            options ??= new TokenizerBuildOptions();
            int vocabularySize = options.VocabularySize > 0 ? options.VocabularySize : TokenizerBuildOptions.DefaultBpeVocabularySize;
            return BpeTokenizer.Train(texts, vocabularySize, Math.Max(1, options.MinPairFrequency));
        }
    }
}
