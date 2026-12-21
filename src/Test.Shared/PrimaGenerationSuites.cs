namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;

    using Prima.Core;
    using Prima.Workbench.ViewModels;
    using Touchstone.Core;

    /// <summary>
    /// Shared descriptors for sampling, learned tokenizer vocabularies and training data discovery.
    /// </summary>
    public static class PrimaGenerationSuites
    {
        private const float Tolerance = 1e-5f;

        /// <summary>
        /// Creates the sampling suite (temperature, top-k, top-p, repetition penalty, generation options).
        /// </summary>
        /// <returns>Sampling suite descriptor.</returns>
        public static TestSuiteDescriptor SamplingSuite()
        {
            const string suite = "Core.Sampling";
            return new TestSuiteDescriptor(
                suiteId: suite,
                displayName: "Sampling",
                cases: new List<TestCaseDescriptor>
                {
                    Case(suite, "DefaultOptionsMatchSoftmax", "Default options give the plain softmax", () =>
                    {
                        float[] logits = { 1f, 2f, 3f };
                        float[] probabilities = TokenSampler.ComputeProbabilities(logits, null, new GenerationOptions());
                        double sum = Math.Exp(1) + Math.Exp(2) + Math.Exp(3);
                        AssertClose((float)(Math.Exp(1) / sum), probabilities[0], "Softmax of token 0.");
                        AssertClose((float)(Math.Exp(2) / sum), probabilities[1], "Softmax of token 1.");
                        AssertClose((float)(Math.Exp(3) / sum), probabilities[2], "Softmax of token 2.");
                    }),

                    Case(suite, "TemperatureSharpensAndFlattens", "Temperature sharpens below 1 and flattens above 1", () =>
                    {
                        float[] logits = { 0f, 1f };
                        float cold = TokenSampler.ComputeProbabilities(logits, null, new GenerationOptions { Temperature = 0.5f })[1];
                        float normal = TokenSampler.ComputeProbabilities(logits, null, new GenerationOptions())[1];
                        float hot = TokenSampler.ComputeProbabilities(logits, null, new GenerationOptions { Temperature = 2f })[1];
                        TestAssertion.True(cold > normal && normal > hot, $"Expected {cold} > {normal} > {hot}.");
                        AssertClose((float)(Math.Exp(2) / (1 + Math.Exp(2))), cold, "Temperature 0.5 doubles the logits.");
                    }),

                    Case(suite, "ZeroTemperatureIsGreedy", "Temperature 0 puts all probability on the best token", () =>
                    {
                        float[] probabilities = TokenSampler.ComputeProbabilities(new[] { 0.1f, 5f, 4.9f }, null, new GenerationOptions { Temperature = 0f });
                        TestAssertion.Equal(1f, probabilities[1], "Best token should get probability 1.");
                        TestAssertion.Equal(0f, probabilities[0] + probabilities[2], "Other tokens should get 0.");
                    }),

                    Case(suite, "TopKKeepsKBestTokens", "Top-k keeps only the k most likely tokens and renormalizes", () =>
                    {
                        float[] logits = { 1f, 4f, 3f, 2f };
                        float[] probabilities = TokenSampler.ComputeProbabilities(logits, null, new GenerationOptions { TopK = 2 });
                        TestAssertion.Equal(0f, probabilities[0], "Token 0 is outside the top 2.");
                        TestAssertion.Equal(0f, probabilities[3], "Token 3 is outside the top 2.");
                        double sum = Math.Exp(4) + Math.Exp(3);
                        AssertClose((float)(Math.Exp(4) / sum), probabilities[1], "Top token renormalized.");
                        AssertClose((float)(Math.Exp(3) / sum), probabilities[2], "Second token renormalized.");
                    }),

                    Case(suite, "TopPKeepsSmallestNucleus", "Top-p keeps the smallest set reaching p", () =>
                    {
                        // Probabilities 0.5, 0.3, 0.15, 0.05 (as log-probabilities).
                        float[] logits = { MathF.Log(0.5f), MathF.Log(0.3f), MathF.Log(0.15f), MathF.Log(0.05f) };

                        float[] p75 = TokenSampler.ComputeProbabilities(logits, null, new GenerationOptions { TopP = 0.75f });
                        AssertClose(0.5f / 0.8f, p75[0], "0.5 + 0.3 reaches 0.75: first token.");
                        AssertClose(0.3f / 0.8f, p75[1], "0.5 + 0.3 reaches 0.75: second token.");
                        TestAssertion.Equal(0f, p75[2] + p75[3], "Tokens past the nucleus get 0.");

                        float[] p50 = TokenSampler.ComputeProbabilities(logits, null, new GenerationOptions { TopP = 0.5f });
                        AssertClose(1f, p50[0], "0.5 alone reaches 0.5.");

                        float[] p96 = TokenSampler.ComputeProbabilities(logits, null, new GenerationOptions { TopP = 0.96f });
                        TestAssertion.True(p96[3] > 0f, "0.96 needs all four tokens.");
                    }),

                    Case(suite, "TopKAppliesBeforeTopP", "Top-k is applied before top-p", () =>
                    {
                        float[] logits = { MathF.Log(0.4f), MathF.Log(0.3f), MathF.Log(0.2f), MathF.Log(0.1f) };
                        float[] probabilities = TokenSampler.ComputeProbabilities(logits, null, new GenerationOptions { TopK = 3, TopP = 0.75f });

                        // Within the top 3 (renormalized 4/9, 3/9, 2/9) the first two reach 7/9 >= 0.75.
                        AssertClose(4f / 7f, probabilities[0], "First token.");
                        AssertClose(3f / 7f, probabilities[1], "Second token.");
                        TestAssertion.Equal(0f, probabilities[2] + probabilities[3], "The rest are filtered.");
                    }),

                    Case(suite, "RepetitionPenaltyDividesAndMultiplies", "Repetition penalty divides positive and multiplies negative logits", () =>
                    {
                        float[] logits = { 2f, -1f, 1f, 3f };
                        TokenSampler.ApplyRepetitionPenalty(logits, new long[] { 0, 1, 0 }, 2f);
                        AssertClose(1f, logits[0], "Positive logit is divided (once, even though it repeats).");
                        AssertClose(-2f, logits[1], "Negative logit is multiplied.");
                        AssertClose(1f, logits[2], "Unseen token unchanged.");
                        AssertClose(3f, logits[3], "Unseen token unchanged.");
                    }),

                    Case(suite, "RepetitionPenaltyWindowLimitsLookback", "Repetition penalty window only looks at recent tokens", () =>
                    {
                        float[] logits = { 2f, 2f };
                        TokenSampler.ApplyRepetitionPenalty(logits, new long[] { 0, 1 }, 2f, window: 1);
                        AssertClose(2f, logits[0], "Token outside the window is not penalized.");
                        AssertClose(1f, logits[1], "Token inside the window is penalized.");
                    }),

                    Case(suite, "RepetitionPenaltyChangesDistribution", "Repetition penalty lowers the chance of seen tokens", () =>
                    {
                        float[] logits = { 2f, 2f };
                        float[] probabilities = TokenSampler.ComputeProbabilities(logits, new long[] { 0 }, new GenerationOptions { RepetitionPenalty = 2f });
                        AssertClose((float)(Math.Exp(1) / (Math.Exp(1) + Math.Exp(2))), probabilities[0], "Seen token is less likely.");
                    }),

                    Case(suite, "SampleFollowsDistribution", "Sampling is reproducible with a seed and never picks filtered tokens", () =>
                    {
                        float[] probabilities = TokenSampler.ComputeProbabilities(new[] { 0f, 3f, 2.5f, -1f }, null, new GenerationOptions { TopK = 2 });
                        Random a = new Random(7);
                        Random b = new Random(7);
                        int[] counts = new int[4];
                        for (int i = 0; i < 2000; i++)
                        {
                            int token = TokenSampler.Sample(probabilities, a);
                            TestAssertion.Equal(token, TokenSampler.Sample(probabilities, b), "Same seed should give the same draw.");
                            counts[token]++;
                        }

                        TestAssertion.Equal(0, counts[0] + counts[3], "Filtered tokens are never sampled.");
                        double expected = probabilities[1] * 2000;
                        TestAssertion.True(Math.Abs(counts[1] - expected) < 150, $"Token 1 drawn {counts[1]} times, expected about {expected:F0}.");
                    }),

                    Case(suite, "OptionsValidateRanges", "Generation options reject out-of-range values", () =>
                    {
                        TestAssertion.Throws<ArgumentOutOfRangeException>(() => new GenerationOptions { TopP = 0f }.Validate(), "TopP 0 is invalid.");
                        TestAssertion.Throws<ArgumentOutOfRangeException>(() => new GenerationOptions { TopP = 1.5f }.Validate(), "TopP above 1 is invalid.");
                        TestAssertion.Throws<ArgumentOutOfRangeException>(() => new GenerationOptions { TopK = -1 }.Validate(), "Negative TopK is invalid.");
                        TestAssertion.Throws<ArgumentOutOfRangeException>(() => new GenerationOptions { RepetitionPenalty = 0f }.Validate(), "Penalty 0 is invalid.");
                        TestAssertion.Throws<ArgumentOutOfRangeException>(() => new GenerationOptions { MaxNewTokens = -1 }.Validate(), "Negative length is invalid.");
                        new GenerationOptions { Temperature = 0f, TopK = 0, TopP = 1f }.Validate();
                    }),

                    Case(suite, "ModelGenerationHonorsOptions", "LanguageModel generation honors length, greedy decoding and seeds", () =>
                    {
                        ModelConfiguration configuration = PrimaTrainingSuites.CreateTinyConfiguration("sampling");
                        using LanguageModel model = new LanguageModel(configuration);
                        model.Initialize();

                        GenerationOptions greedy = new GenerationOptions { MaxNewTokens = 12, Temperature = 0f, StopAtEndOfSequence = false };
                        List<GeneratedToken> first = model.GenerateTokens("Hi", greedy).ToList();
                        List<GeneratedToken> second = model.GenerateTokens("Hi", greedy).ToList();
                        TestAssertion.Equal(12, first.Count, "MaxNewTokens should be honored.");
                        TestAssertion.True(first.Select(t => t.TokenId).SequenceEqual(second.Select(t => t.TokenId)), "Greedy decoding is deterministic.");

                        GenerationOptions seeded = new GenerationOptions { MaxNewTokens = 12, Seed = 42, TopK = 20, TopP = 0.9f, RepetitionPenalty = 1.3f, StopAtEndOfSequence = false };
                        List<long> s1 = model.GenerateTokens("Hi", seeded).Select(t => t.TokenId).ToList();
                        List<long> s2 = model.GenerateTokens("Hi", seeded).Select(t => t.TokenId).ToList();
                        TestAssertion.True(s1.SequenceEqual(s2), "The same seed should reproduce the same tokens.");

                        // The streamed text pieces add up to decoding the generated tokens.
                        string streamed = string.Concat(model.GenerateTokens("Hi", greedy).Select(t => t.Text));
                        long[] all = model.Tokenizer.Encode("Hi").Concat(first.Select(t => t.TokenId)).ToArray();
                        TestAssertion.Equal(model.Tokenizer.Decode(all), "Hi" + streamed, "Streamed pieces should match a full decode.");
                        TestAssertion.Equal("Hi" + streamed, model.Generate("Hi", greedy), "Generate returns the prompt plus the continuation.");

                        // Empty prompts start from BOS; zero tokens are allowed.
                        TestAssertion.Equal(3, model.GenerateTokens(string.Empty, new GenerationOptions { MaxNewTokens = 3, StopAtEndOfSequence = false }).Count(), "Empty prompt should generate.");
                        TestAssertion.Equal(0, model.GenerateTokens("Hi", new GenerationOptions { MaxNewTokens = 0 }).Count(), "MaxNewTokens 0 generates nothing.");

                        long[] tokenLevel = model.GetTransformerModel().GenerateTokens(model.Tokenizer.Encode("Hi"), greedy).ToArray();
                        TestAssertion.True(tokenLevel.SequenceEqual(first.Select(t => t.TokenId)), "TransformerModel.GenerateTokens matches LanguageModel.GenerateTokens.");
                        TestAssertion.Equal(configuration.VocabularySize, model.GetTransformerModel().GetNextTokenLogits(new long[] { 5 }).Length, "One logit per vocabulary entry.");
                    }),
                });
        }

        /// <summary>
        /// Creates the learned-vocabulary suite (Character, Word and BPE built from data, persisted in metadata).
        /// </summary>
        /// <returns>Vocabulary suite descriptor.</returns>
        public static TestSuiteDescriptor VocabularySuite()
        {
            const string suite = "Core.Vocabulary";
            string corpus = "The cat sat on the mat. The cat ate the rat.\r\nThe dog sat on the log; the dog ate the frog. 🐱 café";

            return new TestSuiteDescriptor(
                suiteId: suite,
                displayName: "Learned vocabularies",
                cases: new List<TestCaseDescriptor>
                {
                    Case(suite, "BpeLearnsMergesFromData", "BPE learns merges from data and encodes it without UNK", () =>
                    {
                        BpeTokenizer bpe = TokenizerBuilder.BuildBpe(new[] { corpus, corpus }, new TokenizerBuildOptions { VocabularySize = 120 });
                        TestAssertion.True(bpe.GetMergesList().Count > 0, "Merges should be learned.");
                        TestAssertion.True(bpe.VocabularySize <= 120, "Vocabulary should not exceed the target.");
                        long[] tokens = bpe.Encode(corpus);
                        TestAssertion.False(tokens.Contains(bpe.UnknownToken), "Training text should never be UNK.");
                        TestAssertion.True(tokens.Length < corpus.Length, "Merges should shorten the sequence.");
                        TestAssertion.Equal(corpus, bpe.Decode(tokens), "BPE should decode back to the text.");
                        TestAssertion.True(bpe.GetMergePairs().Any(p => p[0].Contains(' ') || p[1].Contains(' ')), "Some merges should involve space-prefixed tokens.");

                        BpeTokenizer again = TokenizerBuilder.BuildBpe(new[] { corpus, corpus }, new TokenizerBuildOptions { VocabularySize = 120 });
                        TestAssertion.True(bpe.GetMergesList().SequenceEqual(again.GetMergesList()), "BPE training should be deterministic.");
                    }),

                    Case(suite, "BpeRoundTripsThroughMetadata", "BPE vocabulary and merges round-trip through model metadata", () =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_bpe_meta");
                        BpeTokenizer bpe = TokenizerBuilder.BuildBpe(new[] { corpus }, new TokenizerBuildOptions { VocabularySize = 100 });
                        ITokenizer restored = SaveAndRestore(bpe, TokenizerType.Bpe, scope.PathValue);
                        TestAssertion.Equal(bpe.VocabularySize, restored.VocabularySize, "Vocabulary size should survive.");
                        TestAssertion.True(bpe.Encode(corpus).SequenceEqual(restored.Encode(corpus)), "Restored BPE should encode identically.");

                        // Models saved before MergePairs existed only have "left right" strings; spaces inside tokens must still parse.
                        TokenizerData legacy = TokenizerFactory.CreateData(bpe);
                        legacy.MergePairs = null;
                        ITokenizer legacyRestored = TokenizerFactory.Create(new ModelMetadata { TokenizerType = TokenizerType.Bpe, Tokenizer = legacy });
                        TestAssertion.True(bpe.Encode(corpus).SequenceEqual(legacyRestored.Encode(corpus)), "Legacy merges should parse tokens that contain spaces.");
                    }),

                    Case(suite, "WordVocabularyFromData", "Word vocabulary is built from frequent words and round-trips", () =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_word_meta");
                        WordTokenizer words = TokenizerBuilder.BuildWord(new[] { corpus }, new TokenizerBuildOptions { MinWordFrequency = 2 });
                        List<string> vocabulary = words.GetVocabularyList();
                        TestAssertion.Equal("the", vocabulary[0], "Most frequent word comes first.");
                        TestAssertion.Contains("cat", vocabulary, "Repeated words are kept.");
                        TestAssertion.False(vocabulary.Contains("frog"), "Words seen once are dropped at MinWordFrequency 2.");

                        WordTokenizer capped = TokenizerBuilder.BuildWord(new[] { corpus }, new TokenizerBuildOptions { MinWordFrequency = 1, VocabularySize = 8 });
                        TestAssertion.Equal(8, capped.VocabularySize, "VocabularySize caps the vocabulary (4 specials + 4 words).");

                        ITokenizer restored = SaveAndRestore(words, TokenizerType.Word, scope.PathValue);
                        TestAssertion.True(words.Encode(corpus).SequenceEqual(restored.Encode(corpus)), "Restored word tokenizer should encode identically.");
                        TestAssertion.Equal("the dog ate the cat.", restored.Decode(restored.Encode("The dog ate the cat.")), "Word tokenizer decodes with spaces.");
                    }),

                    Case(suite, "CharacterVocabularyFromData", "Character vocabulary keeps multi-character elements through metadata", () =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_char_meta");
                        CharacterTokenizer characters = TokenizerBuilder.BuildCharacter(new[] { corpus });
                        List<string> vocabulary = characters.GetVocabularyList();
                        TestAssertion.Contains("\r\n", vocabulary, "CRLF is one text element.");
                        TestAssertion.Contains("🐱", vocabulary, "Emoji are kept whole.");
                        TestAssertion.Contains("é", vocabulary, "Non-ASCII characters from the data are included.");
                        TestAssertion.Contains("Z", vocabulary, "Printable ASCII is included by default.");
                        TestAssertion.False(characters.Encode(corpus).Contains(characters.UnknownToken), "Training text never becomes UNK.");

                        ITokenizer restored = SaveAndRestore(characters, TokenizerType.Character, scope.PathValue);
                        TestAssertion.Equal(characters.VocabularySize, restored.VocabularySize, "Vocabulary size should survive.");
                        TestAssertion.True(characters.Encode(corpus).SequenceEqual(restored.Encode(corpus)), "Restored character tokenizer should encode identically.");
                    }),

                    Case(suite, "CreateForTrainingPrefersFiles", "CreateForTraining uses vocabulary files when given and data otherwise", () =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_tok_files");
                        string vocabPath = Path.Combine(scope.PathValue, "words.txt");
                        File.WriteAllLines(vocabPath, new[] { "alpha", "beta" });

                        bool textsRequested = false;
                        IEnumerable<string> Texts()
                        {
                            textsRequested = true;
                            return new[] { corpus };
                        }

                        ModelConfiguration withFile = new ModelConfiguration { TokenizerType = TokenizerType.Word, TokenizerVocabularyPath = vocabPath };
                        TestAssertion.False(TokenizerBuilder.WillBuildFromData(withFile), "A vocabulary file means no building.");
                        ITokenizer fromFile = TokenizerBuilder.CreateForTraining(withFile, Texts);
                        TestAssertion.Equal(6, fromFile.VocabularySize, "Vocabulary comes from the file.");
                        TestAssertion.False(textsRequested, "Training text should not be read when a file is given.");

                        ModelConfiguration bpe = new ModelConfiguration { TokenizerType = TokenizerType.Bpe, TokenizerVocabularyPath = vocabPath };
                        TestAssertion.True(TokenizerBuilder.WillBuildFromData(bpe), "BPE without a merges file builds from data.");
                        ITokenizer built = TokenizerBuilder.CreateForTraining(bpe, Texts, new TokenizerBuildOptions { VocabularySize = 80 });
                        TestAssertion.True(textsRequested, "Training text is read when building.");
                        TestAssertion.IsType<BpeTokenizer>(built, "BPE should be built.");

                        TestAssertion.IsType<ByteTokenizer>(
                            TokenizerBuilder.CreateForTraining(new ModelConfiguration(), () => throw new InvalidOperationException("not needed")),
                            "Byte never needs training text.");
                    }),
                });
        }

        /// <summary>
        /// Creates the data discovery suite (txt, md, jsonl, single files, subfolders) including the desktop's data panel model.
        /// </summary>
        /// <returns>Data discovery suite descriptor.</returns>
        public static TestSuiteDescriptor DataDiscoverySuite()
        {
            const string suite = "Core.DataDiscovery";
            return new TestSuiteDescriptor(
                suiteId: suite,
                displayName: "Data discovery",
                cases: new List<TestCaseDescriptor>
                {
                    Case(suite, "FolderFindsTextAndMarkdown", "A folder's .txt and .md files are used; subfolders and other files are not", () =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_discover_text");
                        File.WriteAllText(Path.Combine(scope.PathValue, "b.md"), "# Notes\nSome markdown.");
                        File.WriteAllText(Path.Combine(scope.PathValue, "a.txt"), "Plain text.");
                        File.WriteAllText(Path.Combine(scope.PathValue, "c.pdf"), "%PDF");
                        Directory.CreateDirectory(Path.Combine(scope.PathValue, "sub"));
                        File.WriteAllText(Path.Combine(scope.PathValue, "sub", "d.txt"), "Nested.");

                        TrainingDataSource source = TrainingDataSource.Discover(scope.PathValue);
                        TestAssertion.Equal(TrainingDataKind.Text, source.Kind, "Text data expected.");
                        TestAssertion.True(source.TextFiles.Select(f => f.Name).SequenceEqual(new[] { "a.txt", "b.md" }), "Top-level .txt and .md, sorted.");
                        TestAssertion.Equal("c.pdf", source.IgnoredFiles.Single().Name, "Unsupported files are reported.");
                        TestAssertion.Equal(1, source.SubfolderCount, "Subfolders are counted, not searched.");
                        TestAssertion.Equal(2, source.CreateTextLoader().GetTextFiles().Length, "The text loader gets both files.");
                        TestAssertion.Equal(2, source.EnumerateTrainingTexts().Count(), "One document per file.");
                    }),

                    Case(suite, "FolderPrefersJsonl", "A folder with JSONL uses the records and reports the text files as skipped", () =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_discover_jsonl");
                        WriteJsonl(Path.Combine(scope.PathValue, "data.jsonl"));
                        File.WriteAllText(Path.Combine(scope.PathValue, "readme.txt"), "Not training data.");

                        TrainingDataSource source = TrainingDataSource.Discover(scope.PathValue);
                        TestAssertion.Equal(TrainingDataKind.Jsonl, source.Kind, "JSONL takes priority.");
                        TestAssertion.Equal("data.jsonl", source.TrainingFiles.Single().Name, "Only the JSONL file trains.");
                        TestAssertion.Contains("readme.txt", source.IgnoredFiles.Select(f => f.Name), "Text files are reported as skipped.");

                        List<string> train = source.EnumerateTrainingTexts(new StructuredTrainingOptions { Split = "train", IncludeMetadata = true }).ToList();
                        TestAssertion.Equal(2, train.Count, "Split filter applies.");
                        TestAssertion.True(train[0].StartsWith("<META:id=r1>", StringComparison.Ordinal), "Metadata lines are injected.");
                        TestAssertion.Equal(3, source.EnumerateTrainingTexts(new StructuredTrainingOptions { Split = null }).Count(), "Null split uses every record.");

                        IReadOnlyList<KeyValuePair<string, int>> splits = source.GetJsonlSplits();
                        TestAssertion.Equal("train:2,val:1", string.Join(",", splits.Select(s => s.Key + ":" + s.Value)), "Split counts.");
                    }),

                    Case(suite, "SingleFilesAreAccepted", "Single .txt, .md and .jsonl files are accepted; other types are not", () =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_discover_single");
                        string md = Path.Combine(scope.PathValue, "story.md");
                        File.WriteAllText(md, "Once upon a time.");
                        string jsonl = Path.Combine(scope.PathValue, "records.jsonl");
                        WriteJsonl(jsonl);
                        string json = Path.Combine(scope.PathValue, "records.json");
                        File.WriteAllText(json, "[]");

                        TrainingDataSource mdSource = TrainingDataSource.Discover(md);
                        TestAssertion.True(mdSource.IsSingleFile, "Single file.");
                        TestAssertion.Equal(TrainingDataKind.Text, mdSource.Kind, "Markdown is text.");
                        TestAssertion.Equal("story.md", mdSource.CreateTextLoader().GetTextFiles().Single().Name, "Loader holds just the file.");

                        TrainingDataSource jsonlSource = TrainingDataSource.Discover(jsonl);
                        TestAssertion.Equal(TrainingDataKind.Jsonl, jsonlSource.Kind, "A single JSONL file.");
                        TestAssertion.Equal(3, jsonlSource.CreateStructuredLoader().GetRecordCount(), "Records are read from the single file.");

                        TestAssertion.Equal(TrainingDataKind.None, TrainingDataSource.Discover(json).Kind, ".json is not read.");
                        TestAssertion.Throws<FileNotFoundException>(() => TrainingDataSource.Discover(Path.Combine(scope.PathValue, "missing.txt")), "Missing paths throw.");
                        TestAssertion.Throws<FileNotFoundException>(() => new TextDataLoader(new[] { Path.Combine(scope.PathValue, "missing.txt") }), "Missing files are rejected.");
                        TestAssertion.Throws<ArgumentException>(() => new StructuredDataLoader(Array.Empty<string>()), "An empty file list is rejected.");
                    }),

                    Case(suite, "EmptyFolderHasNoData", "A folder with only subfolders has no training data", () =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_discover_empty");
                        Directory.CreateDirectory(Path.Combine(scope.PathValue, "books"));
                        TrainingDataSource source = TrainingDataSource.Discover(scope.PathValue);
                        TestAssertion.Equal(TrainingDataKind.None, source.Kind, "No data at the top level.");
                        TestAssertion.Equal(1, source.SubfolderCount, "The subfolder is reported.");
                        TestAssertion.Throws<InvalidOperationException>(() => source.CreateTextLoader(), "No text loader without text files.");
                    }),

                    CaseAsync(suite, "DesktopPanelExplainsData", "The desktop data panel reports files, notes and JSONL options", async () =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_discover_panel");
                        WriteJsonl(Path.Combine(scope.PathValue, "data.jsonl"));
                        Directory.CreateDirectory(Path.Combine(scope.PathValue, "more"));

                        TrainingDataSelectionViewModel panel = new TrainingDataSelectionViewModel();
                        await panel.AnalyzeAsync(scope.PathValue);
                        TestAssertion.True(panel.HasData && panel.IsJsonl, "JSONL data expected.");
                        TestAssertion.Equal(1, panel.FileCount, "One file used.");
                        TestAssertion.True(panel.Note != null && panel.Note.Contains("subfolder"), "Subfolder note expected.");
                        TestAssertion.Equal("train", panel.SelectedSplit?.Split, "Defaults to the train split like the CLI.");
                        TestAssertion.Equal(3, panel.SplitOptions.Count, "All, train and val.");
                        TestAssertion.Equal("2 of 3 records will be used.", panel.RecordSummary, "Record summary.");

                        panel.IncludeFeatures = true;
                        StructuredTrainingOptions options = TestAssertion.NotNull(panel.BuildJsonlOptions(), "JSONL options expected.");
                        TestAssertion.True(options.Split == "train" && options.IncludeMetadata && options.IncludeFeatures && !options.IncludeAnnotations, "Options mirror the panel.");
                        TestAssertion.Equal<string?>(null, panel.ValidateForTraining(), "Valid for training.");

                        panel.SelectedSplit = panel.SplitOptions[0];
                        TestAssertion.Equal<string?>(null, panel.BuildJsonlOptions()!.Split, "All records means no split filter.");

                        await panel.AnalyzeAsync(Path.Combine(scope.PathValue, "more"));
                        TestAssertion.False(panel.HasData, "Empty folder has no data.");
                        TestAssertion.True(panel.HasError, "An error explains why.");
                        TestAssertion.Equal<StructuredTrainingOptions?>(null, panel.BuildJsonlOptions(), "No JSONL options without JSONL.");
                    }),

                    Case(suite, "TrainsOnSingleMarkdownWithLearnedVocabulary", "A model trains on a single .md file with a learned vocabulary and reloads", () =>
                    {
                        using TestPathScope scope = new TestPathScope("prima_discover_train");
                        string md = Path.Combine(scope.PathValue, "notes.md");
                        File.WriteAllText(md, string.Concat(Enumerable.Repeat("The quick brown fox jumps over the lazy dog. ", 12)));
                        string modelPath = Path.Combine(scope.PathValue, "model.bin");

                        TrainingDataSource source = TrainingDataSource.Discover(md);
                        ModelConfiguration configuration = PrimaTrainingSuites.CreateTinyConfiguration("md");
                        configuration.TokenizerType = TokenizerType.Bpe;
                        ITokenizer tokenizer = TokenizerBuilder.CreateForTraining(configuration, () => source.EnumerateTrainingTexts(), new TokenizerBuildOptions { VocabularySize = 60 });

                        using (LanguageModel model = new LanguageModel(configuration, tokenizer))
                        {
                            model.Initialize();
                            model.Train(source.CreateTextLoader(), progressIntervalMs: 0);
                            model.Save(modelPath);
                            ModelSerializer.SaveMetadata(model, Path.ChangeExtension(modelPath, ".json"));
                        }

                        ModelMetadata metadata = ModelSerializer.LoadMetadata(Path.ChangeExtension(modelPath, ".json"));
                        using LanguageModel reloaded = ModelSerializer.CreateModelFromMetadata(metadata);
                        reloaded.Initialize();
                        reloaded.Load(modelPath);
                        TestAssertion.True(tokenizer.Encode("The quick fox").SequenceEqual(reloaded.Tokenizer.Encode("The quick fox")), "Reloaded tokenizer matches.");
                        string text = reloaded.Generate("The quick", new GenerationOptions { MaxNewTokens = 8, TopK = 10, TopP = 0.9f, RepetitionPenalty = 1.2f, Seed = 1 });
                        TestAssertion.True(text.StartsWith("The quick", StringComparison.Ordinal), "Generation returns the prompt and continuation.");
                    }),
                });
        }

        private static ITokenizer SaveAndRestore(ITokenizer tokenizer, TokenizerType type, string directory)
        {
            ModelConfiguration configuration = PrimaTrainingSuites.CreateTinyConfiguration("roundtrip");
            configuration.TokenizerType = type;
            using LanguageModel model = new LanguageModel(configuration, tokenizer);
            string metadataPath = Path.Combine(directory, type + ".json");
            ModelSerializer.SaveMetadata(model, metadataPath);
            ModelMetadata metadata = ModelSerializer.LoadMetadata(metadataPath);
            TestAssertion.Equal(type, metadata.TokenizerType, "Tokenizer type is saved.");
            return TokenizerFactory.Create(metadata);
        }

        private static void WriteJsonl(string path)
        {
            File.WriteAllLines(path, new[]
            {
                "{\"id\":\"r1\",\"split\":\"train\",\"text\":\"First training record with enough words to matter.\",\"features\":{\"lang\":\"en\"}}",
                "{\"id\":\"r2\",\"split\":\"val\",\"text\":\"A validation record.\"}",
                "{\"id\":\"r3\",\"split\":\"train\",\"text\":\"Second training record.\",\"annotations\":{\"label\":\"x\"}}",
            });
        }

        private static void AssertClose(float expected, float actual, string message)
        {
            if (Math.Abs(expected - actual) > Tolerance)
            {
                throw new InvalidOperationException($"{message} Expected {expected} but got {actual}.");
            }
        }

        private static TestCaseDescriptor Case(string suiteId, string caseId, string displayName, Action body)
        {
            return new TestCaseDescriptor(
                suiteId: suiteId,
                caseId: caseId,
                displayName: displayName,
                executeAsync: ct =>
                {
                    ct.ThrowIfCancellationRequested();
                    body();
                    return Task.CompletedTask;
                });
        }

        private static TestCaseDescriptor CaseAsync(string suiteId, string caseId, string displayName, Func<Task> body)
        {
            return new TestCaseDescriptor(
                suiteId: suiteId,
                caseId: caseId,
                displayName: displayName,
                executeAsync: async ct =>
                {
                    ct.ThrowIfCancellationRequested();
                    await body().ConfigureAwait(false);
                });
        }
    }
}
