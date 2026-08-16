namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading.Tasks;

    using Prima.Core;
    using TorchSharp;
    using Touchstone.Core;
    using static TorchSharp.torch;

    /// <summary>
    /// Shared descriptors for core Prima behavior.
    /// </summary>
    public static class PrimaCoreSuites
    {
        /// <summary>
        /// Creates the device-management suite.
        /// </summary>
        /// <returns>Device-management suite descriptor.</returns>
        public static TestSuiteDescriptor DeviceSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: "Device",
                displayName: "Device Management",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: "Device",
                        caseId: "InitializeAuto",
                        displayName: "DeviceManager initializes with Auto preference",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            DeviceManager.Reset();
                            DeviceManager.Initialize(DeviceManager.DevicePreference.Auto);
                            TestAssertion.True(DeviceManager.CurrentDevice != null, "CurrentDevice should not be null.");
                            DeviceManager.Reset();
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Device",
                        caseId: "CpuMode",
                        displayName: "DeviceManager initializes CPU mode",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            DeviceManager.Reset();
                            DeviceManager.Initialize(DeviceManager.DevicePreference.Cpu);
                            TestAssertion.Equal(TorchSharp.DeviceType.CPU, DeviceManager.CurrentDevice.type, "Device should be CPU.");
                            DeviceManager.Reset();
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Device",
                        caseId: "ToDevice",
                        displayName: "DeviceManager moves tensors to current device",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            DeviceManager.Reset();
                            DeviceManager.Initialize(DeviceManager.DevicePreference.Cpu);

                            using Tensor tensor = TorchSharp.torch.zeros(10);
                            using Tensor movedTensor = DeviceManager.ToDevice(tensor);

                            TestAssertion.Equal(DeviceManager.CurrentDevice.type, movedTensor.device.type, "Tensor device should match current device.");
                            DeviceManager.Reset();
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Device",
                        caseId: "CreateTensor",
                        displayName: "DeviceManager creates tensors on current device",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            DeviceManager.Reset();
                            DeviceManager.Initialize(DeviceManager.DevicePreference.Cpu);

                            long[] data = new long[] { 1, 2, 3, 4, 5 };
                            using Tensor tensor = DeviceManager.CreateTensor(data);

                            TestAssertion.Equal(DeviceManager.CurrentDevice.type, tensor.device.type, "Created tensor device should match current device.");
                            DeviceManager.Reset();
                            return Task.CompletedTask;
                        })
                });
        }

        /// <summary>
        /// Creates the tokenizer suite.
        /// </summary>
        /// <returns>Tokenizer suite descriptor.</returns>
        public static TestSuiteDescriptor TokenizerSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: "Tokenizer",
                displayName: "Tokenizers",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: "Tokenizer",
                        caseId: "ByteTokenizerRoundTrip",
                        displayName: "ByteTokenizer encodes and decodes text",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            TestTokenizer(new ByteTokenizer(), "Hello, World!");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Tokenizer",
                        caseId: "CharacterTokenizerRoundTrip",
                        displayName: "CharacterTokenizer encodes and decodes ASCII text",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            CharacterTokenizer tokenizer = CharacterTokenizer.CreateAscii();
                            TestTokenizer(tokenizer, "Hello, World!");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Tokenizer",
                        caseId: "CharacterTokenizerFromText",
                        displayName: "CharacterTokenizer builds vocabulary from text",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            string corpus = "The quick brown fox jumps over the lazy dog.";
                            CharacterTokenizer tokenizer = CharacterTokenizer.FromText(corpus);
                            TestTokenizer(tokenizer, corpus);
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Tokenizer",
                        caseId: "WordTokenizerRoundTrip",
                        displayName: "WordTokenizer encodes and decodes known words",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            string corpus = "The cat sat on the mat. The dog ran in the park.";
                            WordTokenizer tokenizer = WordTokenizer.FromText(corpus, maxVocabularySize: 100, minFrequency: 1);
                            TestTokenizer(tokenizer, "The cat sat");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Tokenizer",
                        caseId: "BpeTokenizerRoundTrip",
                        displayName: "BpeTokenizer trains and tokenizes text",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            BpeTokenizer tokenizer = BpeTokenizer.Train("hello world hello earth hello moon", vocabSize: 50);
                            TestTokenizer(tokenizer, "hello world");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Tokenizer",
                        caseId: "TokenizerFactory",
                        displayName: "TokenizerFactory creates configured tokenizers",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();

                            ModelConfiguration byteConfig = new ModelConfiguration { TokenizerType = TokenizerType.Byte };
                            ITokenizer byteTokenizer = TokenizerFactory.Create(byteConfig);
                            TestAssertion.True(byteTokenizer is ByteTokenizer, "Expected ByteTokenizer from factory.");

                            ModelConfiguration charConfig = new ModelConfiguration
                            {
                                TokenizerType = TokenizerType.Character,
                                CharacterSet = "ascii"
                            };
                            ITokenizer characterTokenizer = TokenizerFactory.Create(charConfig);
                            TestAssertion.True(characterTokenizer is CharacterTokenizer, "Expected CharacterTokenizer from factory.");

                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Tokenizer",
                        caseId: "TrainingBatchesIncludeBosEos",
                        displayName: "Training batches include BOS and EOS tokens",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();

                            using TestPathScope scope = new TestPathScope("prima_batches");
                            File.WriteAllText(Path.Combine(scope.PathValue, "data.txt"), "a");

                            ITokenizer tokenizer = new ByteTokenizer();
                            TextDataLoader loader = new TextDataLoader(scope.PathValue);
                            TrainingBatch batch = loader.CreateTrainingBatches("a", tokenizer, contextSize: 2, batchSize: 1).First();
                            long aToken = tokenizer.Encode("a")[0];

                            TestAssertion.Equal(tokenizer.BosToken, batch.Inputs[0, 0], "Expected BOS at the start of the input sequence.");
                            TestAssertion.Equal(aToken, batch.Inputs[0, 1], "Expected tokenized input after BOS.");
                            TestAssertion.Equal(aToken, batch.Targets[0, 0], "Expected tokenized input at the start of targets.");
                            TestAssertion.Equal(tokenizer.EosToken, batch.Targets[0, 1], "Expected EOS at the end of targets.");

                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Tokenizer",
                        caseId: "EncodeRejectsNullText",
                        displayName: "Tokenizers reject null text on Encode",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            TestAssertion.Throws<ArgumentNullException>(
                                () => new ByteTokenizer().Encode(null!),
                                "ByteTokenizer should reject null text.");
                            TestAssertion.Throws<ArgumentNullException>(
                                () => CharacterTokenizer.CreateAscii().Encode(null!),
                                "CharacterTokenizer should reject null text.");
                            TestAssertion.Throws<ArgumentNullException>(
                                () => WordTokenizer.FromText("the cat sat", minFrequency: 1).Encode(null!),
                                "WordTokenizer should reject null text.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Tokenizer",
                        caseId: "EncodeEmptyReturnsEmpty",
                        displayName: "Tokenizers return no tokens for empty text",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            TestAssertion.Equal(0, new ByteTokenizer().Encode(string.Empty).Length, "ByteTokenizer should return no tokens for empty text.");
                            TestAssertion.Equal(0, CharacterTokenizer.CreateAscii().Encode(string.Empty).Length, "CharacterTokenizer should return no tokens for empty text.");
                            TestAssertion.Equal(0, WordTokenizer.FromText("the cat sat", minFrequency: 1).Encode(string.Empty).Length, "WordTokenizer should return no tokens for empty text.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Tokenizer",
                        caseId: "ByteTokenizerRoundTripsMultiByte",
                        displayName: "ByteTokenizer round-trips multibyte UTF-8 text",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            ByteTokenizer tokenizer = new ByteTokenizer();
                            string text = "café 汉字 🚀";

                            long[] tokens = tokenizer.Encode(text);
                            string decoded = tokenizer.Decode(tokens);

                            TestAssertion.Equal(text, decoded, "ByteTokenizer should losslessly round-trip multibyte UTF-8 text.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Tokenizer",
                        caseId: "CharacterTokenizerMapsUnknownCharacters",
                        displayName: "CharacterTokenizer maps out-of-vocabulary characters to UNK",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            CharacterTokenizer tokenizer = CharacterTokenizer.CreateAscii();

                            long[] tokens = tokenizer.Encode("A汉");

                            TestAssertion.Equal(2, tokens.Length, "Encoding should produce one token per text element.");
                            TestAssertion.NotEqual((long)tokenizer.UnknownToken, tokens[0], "In-vocabulary character should not map to UNK.");
                            TestAssertion.Equal((long)tokenizer.UnknownToken, tokens[1], "Out-of-vocabulary character should map to UNK.");
                            TestAssertion.True(
                                tokenizer.DecodeToken(tokenizer.UnknownToken).Contains("UNK", StringComparison.Ordinal),
                                "Unknown token should decode as UNK.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Tokenizer",
                        caseId: "WordTokenizerMapsUnknownWords",
                        displayName: "WordTokenizer maps out-of-vocabulary words to UNK",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            WordTokenizer tokenizer = WordTokenizer.FromText(
                                "the cat sat on the mat the dog ran",
                                maxVocabularySize: 100,
                                minFrequency: 1);

                            long[] tokens = tokenizer.Encode("the zebra");

                            TestAssertion.Equal(2, tokens.Length, "Encoding should produce one token per word.");
                            TestAssertion.NotEqual((long)tokenizer.UnknownToken, tokens[0], "Known word should not map to UNK.");
                            TestAssertion.Equal((long)tokenizer.UnknownToken, tokens[1], "Unknown word should map to UNK.");
                            TestAssertion.True(
                                Math.Abs(tokenizer.GetOovRate("the zebra") - 0.5) <= 1e-9,
                                "Out-of-vocabulary rate should reflect the unknown word.");
                            return Task.CompletedTask;
                        })
                });
        }

        private static void TestTokenizer(ITokenizer tokenizer, string text)
        {
            long[] tokens = tokenizer.Encode(text);
            TestAssertion.True(tokens.Length > 0, "Encode should return at least one token.");

            string decoded = tokenizer.Decode(tokens);
            TestAssertion.True(!string.IsNullOrEmpty(decoded), "Decode should return text.");

            long[] withSpecialTokens = tokenizer.EncodeWithSpecialTokens(text);
            TestAssertion.Equal(tokens.Length + 2, withSpecialTokens.Length, "EncodeWithSpecialTokens should add BOS and EOS.");
            TestAssertion.Equal(tokenizer.BosToken, withSpecialTokens[0], "First special token should be BOS.");
            TestAssertion.Equal(tokenizer.EosToken, withSpecialTokens[withSpecialTokens.Length - 1], "Last special token should be EOS.");

            TestAssertion.True(tokenizer.DecodeToken(tokenizer.PadToken).Contains("PAD", StringComparison.Ordinal), "PAD token should decode as PAD.");
            TestAssertion.True(tokenizer.DecodeToken(tokenizer.BosToken).Contains("BOS", StringComparison.Ordinal), "BOS token should decode as BOS.");
            TestAssertion.True(tokenizer.DecodeToken(tokenizer.EosToken).Contains("EOS", StringComparison.Ordinal), "EOS token should decode as EOS.");
        }
    }
}
