namespace Test.Shared
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading.Tasks;

    using Prima.Core;
    using Prima.Core.Export;
    using TorchSharp;
    using TorchSharp.Modules;
    using Touchstone.Core;
    using static TorchSharp.torch;

    /// <summary>
    /// Shared descriptors for Prima export behavior.
    /// </summary>
    public static class PrimaExportSuites
    {
        /// <summary>
        /// Creates the export suite.
        /// </summary>
        /// <returns>Export suite descriptor.</returns>
        public static TestSuiteDescriptor ExportSuite()
        {
            return new TestSuiteDescriptor(
                suiteId: "Export",
                displayName: "Model Export",
                cases: new List<TestCaseDescriptor>
                {
                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "GgufExportF32",
                        displayName: "GGUF export writes F32 model",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_export_f32");
                            using LanguageModel model = CreateInitializedModel();
                            string outputPath = Path.Combine(scope.PathValue, "model_F32.gguf");

                            model.ExportToGguf(outputPath, GgufConstants.GgmlType.F32);
                            AssertGgufFile(outputPath);
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "GgufExportF16",
                        displayName: "GGUF export writes F16 model",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_export_f16");
                            using LanguageModel model = CreateInitializedModel();
                            string outputPath = Path.Combine(scope.PathValue, "model_F16.gguf");

                            model.ExportToGguf(outputPath, GgufConstants.GgmlType.F16);
                            AssertGgufFile(outputPath);
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "GgufExportQ8",
                        displayName: "GGUF export writes Q8_0 model",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_export_q8");
                            using LanguageModel model = CreateInitializedModel();
                            string outputPath = Path.Combine(scope.PathValue, "model_Q8_0.gguf");

                            model.ExportToGguf(outputPath, GgufConstants.GgmlType.Q8_0);
                            AssertGgufFile(outputPath);
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "GgufExportQ4",
                        displayName: "GGUF export writes Q4_0 model",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_export_q4");
                            using LanguageModel model = CreateInitializedModel();
                            string outputPath = Path.Combine(scope.PathValue, "model_Q4_0.gguf");

                            model.ExportToGguf(outputPath, GgufConstants.GgmlType.Q4_0);
                            AssertGgufFile(outputPath);
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "GgufFileSizeOrdering",
                        displayName: "GGUF quantized files are smaller than F32",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_export_sizes");
                            using LanguageModel model = CreateInitializedModel();

                            string f32Path = Path.Combine(scope.PathValue, "model_F32.gguf");
                            string f16Path = Path.Combine(scope.PathValue, "model_F16.gguf");
                            string q8Path = Path.Combine(scope.PathValue, "model_Q8_0.gguf");
                            string q4Path = Path.Combine(scope.PathValue, "model_Q4_0.gguf");

                            model.ExportToGguf(f32Path, GgufConstants.GgmlType.F32);
                            model.ExportToGguf(f16Path, GgufConstants.GgmlType.F16);
                            model.ExportToGguf(q8Path, GgufConstants.GgmlType.Q8_0);
                            model.ExportToGguf(q4Path, GgufConstants.GgmlType.Q4_0);

                            long f32Size = new FileInfo(f32Path).Length;
                            long f16Size = new FileInfo(f16Path).Length;
                            long q8Size = new FileInfo(q8Path).Length;
                            long q4Size = new FileInfo(q4Path).Length;

                            TestAssertion.True(f32Size > f16Size, "F32 export should be larger than F16 export.");
                            TestAssertion.True(f16Size > q8Size, "F16 export should be larger than Q8 export.");
                            TestAssertion.True(q8Size > q4Size, "Q8 export should be larger than Q4 export.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "GgufTensorValidation",
                        displayName: "GGUF export includes expected tensor names and shapes",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_export_tensors");
                            using LanguageModel model = CreateInitializedModel();
                            ModelConfiguration configuration = model.Configuration;
                            string outputPath = Path.Combine(scope.PathValue, "model_F32.gguf");

                            model.ExportToGguf(outputPath, GgufConstants.GgmlType.F32);
                            List<GgufTensorInfo> tensors = GgufTestReader.ReadTensorInfo(outputPath);

                            AssertTensorContains(tensors, "token_embd");
                            AssertTensorContains(tensors, "position_embd");
                            AssertTensorContains(tensors, "output_norm");
                            AssertTensorContains(tensors, "output");

                            for (int layerIndex = 0; layerIndex < configuration.NumberOfLayers; layerIndex++)
                            {
                                AssertTensorContains(tensors, "blk." + layerIndex + ".attn_q");
                                AssertTensorContains(tensors, "blk." + layerIndex + ".attn_k");
                                AssertTensorContains(tensors, "blk." + layerIndex + ".attn_v");
                                AssertTensorContains(tensors, "blk." + layerIndex + ".attn_output");
                                AssertTensorContains(tensors, "blk." + layerIndex + ".ffn_up");
                                AssertTensorContains(tensors, "blk." + layerIndex + ".ffn_down");
                            }

                            GgufTensorInfo tokenEmbedding = tensors.First(tensor => tensor.Name.Contains("token_embd.weight", StringComparison.Ordinal));
                            TestAssertion.Equal((long)configuration.VocabularySize, tokenEmbedding.Dimensions[0], "Token embedding vocabulary dimension mismatch.");
                            TestAssertion.Equal((long)configuration.EmbeddingDimension, tokenEmbedding.Dimensions[1], "Token embedding width mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "GgufMetadataValidation",
                        displayName: "GGUF export includes expected metadata",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_export_metadata");
                            using LanguageModel model = CreateInitializedModel();
                            ModelConfiguration configuration = model.Configuration;
                            string outputPath = Path.Combine(scope.PathValue, "model_F32.gguf");

                            model.ExportToGguf(outputPath, GgufConstants.GgmlType.F32);
                            Dictionary<string, object> metadata = GgufTestReader.ReadMetadata(outputPath);

                            TestAssertion.Equal("gpt2", (string)metadata["general.architecture"], "GGUF architecture metadata mismatch.");
                            TestAssertion.Equal((uint)configuration.ContextSize, (uint)metadata["gpt2.context_length"], "GGUF context metadata mismatch.");
                            TestAssertion.Equal((uint)configuration.EmbeddingDimension, (uint)metadata["gpt2.embedding_length"], "GGUF embedding metadata mismatch.");
                            TestAssertion.Equal((uint)configuration.NumberOfLayers, (uint)metadata["gpt2.block_count"], "GGUF layer-count metadata mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "OnnxExport",
                        displayName: "ONNX export writes a valid file",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_export_onnx");
                            using LanguageModel model = CreateInitializedModel();
                            string outputPath = Path.Combine(scope.PathValue, "model.onnx");

                            model.ExportToOnnx(outputPath);
                            TestAssertion.True(File.Exists(outputPath), "ONNX export should create a file.");
                            TestAssertion.True(new FileInfo(outputPath).Length > 0, "ONNX export should not be empty.");
                            TestAssertion.True(OnnxExporter.ValidateExport(outputPath), "ONNX export should validate.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "OnnxConfigurationRoundTrip",
                        displayName: "ONNX export preserves model configuration",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_export_onnx_config");
                            using LanguageModel model = CreateInitializedModel();
                            ModelConfiguration configuration = model.Configuration;
                            string outputPath = Path.Combine(scope.PathValue, "model.onnx");

                            model.ExportToOnnx(outputPath);
                            ModelConfiguration? readConfiguration = OnnxExporter.ReadConfiguration(outputPath);
                            TestAssertion.True(readConfiguration != null, "ONNX configuration should be readable.");

                            ModelConfiguration actual = readConfiguration!;
                            TestAssertion.Equal(configuration.VocabularySize, actual.VocabularySize, "ONNX vocabulary size mismatch.");
                            TestAssertion.Equal(configuration.EmbeddingDimension, actual.EmbeddingDimension, "ONNX embedding dimension mismatch.");
                            TestAssertion.Equal(configuration.NumberOfHeads, actual.NumberOfHeads, "ONNX head count mismatch.");
                            TestAssertion.Equal(configuration.NumberOfLayers, actual.NumberOfLayers, "ONNX layer count mismatch.");
                            TestAssertion.Equal(configuration.ModelName, actual.ModelName, "ONNX model name mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "OnnxParameterExtraction",
                        displayName: "ONNX exporter extracts model parameters",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using LanguageModel model = CreateInitializedModel();
                            TransformerModel transformer = model.GetTransformerModel();
                            OnnxExporter exporter = new OnnxExporter(transformer, model.Configuration);
                            Dictionary<string, ParameterData> parameters = exporter.ExtractParameters();

                            TestAssertion.True(parameters.Count > 0, "ONNX exporter should extract parameters.");
                            string? tokenKey = parameters.Keys.FirstOrDefault(key => key.Contains("tokenEmbedding", StringComparison.Ordinal));
                            TestAssertion.True(tokenKey != null, "Token embedding parameter should be present.");

                            ParameterData tokenEmbedding = parameters[tokenKey!];
                            TestAssertion.Equal(model.Configuration.VocabularySize, tokenEmbedding.Shape[0], "Token embedding shape vocabulary mismatch.");
                            TestAssertion.Equal(model.Configuration.EmbeddingDimension, tokenEmbedding.Shape[1], "Token embedding shape width mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "Q8QuantizationRoundTrip",
                        displayName: "Q8_0 quantization round-trips within tolerance",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            float[] original = CreateQuantizationSample();
                            byte[] quantized = GgufExporter.QuantizeQ8_0(original);
                            float[] dequantized = GgufExporter.DequantizeQ8_0(quantized, original.Length);
                            float maxError = CalculateMaxError(original, dequantized);

                            TestAssertion.Equal(72, quantized.Length, "Q8_0 quantized byte length mismatch.");
                            TestAssertion.True(maxError <= 0.02f, "Q8_0 max error should be at most 0.02.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "Q4QuantizationRoundTrip",
                        displayName: "Q4_0 quantization round-trips within tolerance",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            float[] original = CreateQuantizationSample();
                            byte[] quantized = GgufExporter.QuantizeQ4_0(original);
                            float[] dequantized = GgufExporter.DequantizeQ4_0(quantized, original.Length);
                            float maxError = CalculateMaxError(original, dequantized);

                            TestAssertion.Equal(36, quantized.Length, "Q4_0 quantized byte length mismatch.");
                            TestAssertion.True(maxError <= 0.2f, "Q4_0 max error should be at most 0.2.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "TensorNameMapping",
                        displayName: "GGUF tensor name mapping follows expected convention",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            Dictionary<string, string> mappings = new Dictionary<string, string>
                            {
                                ["_tokenEmbedding.weight"] = "token_embd.weight",
                                ["_positionEmbedding.weight"] = "position_embd.weight",
                                ["_blocks.0._attention._queryProjection.weight"] = "blk.0.attn_q.weight",
                                ["_blocks.5._feedForward._linear1.weight"] = "blk.5.ffn_up.weight",
                                ["_layerNorm.weight"] = "output_norm.weight",
                                ["_outputProjection.weight"] = "output.weight"
                            };

                            foreach (KeyValuePair<string, string> mapping in mappings)
                            {
                                string actual = GgufExporter.ConvertTensorName(mapping.Key);
                                TestAssertion.Equal(mapping.Value, actual, "GGUF tensor name mapping mismatch for " + mapping.Key + ".");
                            }

                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "ForwardPassDeterminism",
                        displayName: "Transformer forward pass is deterministic in eval mode",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using LanguageModel model = CreateInitializedModel();
                            TransformerModel transformer = model.GetTransformerModel();
                            transformer.eval();

                            long[] inputIds = new long[] { 1, 72, 101, 108, 108, 111 };
                            using Tensor input = TorchSharp.torch.tensor(inputIds, dtype: TorchSharp.torch.ScalarType.Int64).unsqueeze(0);
                            using Tensor output1 = transformer.forward(input);
                            using Tensor output2 = transformer.forward(input);

                            float[] logits1 = output1.cpu().data<float>().ToArray();
                            float[] logits2 = output2.cpu().data<float>().ToArray();

                            for (int index = 0; index < logits1.Length; index++)
                            {
                                TestAssertion.True(Math.Abs(logits1[index] - logits2[index]) <= 1e-6f, "Forward pass output should be deterministic.");
                            }

                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "ParameterExtractionCompleteness",
                        displayName: "Transformer parameters do not contain NaN or infinity",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using LanguageModel model = CreateInitializedModel();
                            TransformerModel transformer = model.GetTransformerModel();
                            int parameterCount = 0;

                            foreach ((string Name, Parameter Parameter) parameter in transformer.named_parameters())
                            {
                                parameterCount++;
                                float[] data = parameter.Parameter.cpu().data<float>().ToArray();
                                TestAssertion.False(data.Any(float.IsNaN), "Parameter " + parameter.Name + " should not contain NaN.");
                                TestAssertion.False(data.Any(float.IsInfinity), "Parameter " + parameter.Name + " should not contain Infinity.");
                            }

                            TestAssertion.True(parameterCount > 0, "Transformer should expose parameters.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "QuantizationAccuracyBounds",
                        displayName: "Tensor quantization stays within accuracy bounds",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using LanguageModel model = CreateInitializedModel();
                            TransformerModel transformer = model.GetTransformerModel();

                            foreach ((string Name, Parameter Parameter) parameter in transformer.named_parameters())
                            {
                                if (!parameter.Name.Contains("weight", StringComparison.Ordinal))
                                {
                                    continue;
                                }

                                float[] original = parameter.Parameter.cpu().data<float>().ToArray();
                                byte[] q8 = GgufExporter.QuantizeQ8_0(original);
                                float[] dq8 = GgufExporter.DequantizeQ8_0(q8, original.Length);
                                float q8Error = CalculateRelativeError(original, dq8);

                                byte[] q4 = GgufExporter.QuantizeQ4_0(original);
                                float[] dq4 = GgufExporter.DequantizeQ4_0(q4, original.Length);
                                float q4Error = CalculateRelativeError(original, dq4);

                                TestAssertion.True(q8Error <= 0.02f, "Q8_0 relative error too high for " + parameter.Name + ".");
                                TestAssertion.True(q4Error <= 0.20f, "Q4_0 relative error too high for " + parameter.Name + ".");
                                return Task.CompletedTask;
                            }

                            throw new InvalidOperationException("No weight tensors found.");
                        })
                });
        }

        private static LanguageModel CreateInitializedModel()
        {
            DeviceManager.Reset();
            ModelConfiguration configuration = PrimaTrainingSuites.CreateTinyConfiguration("TestExportModel");
            configuration.VocabularySize = 259;
            configuration.ContextSize = 32;
            configuration.EmbeddingDimension = 32;
            configuration.NumberOfHeads = 4;
            configuration.FeedForwardDimension = 64;

            LanguageModel model = new LanguageModel(configuration);
            model.Initialize();
            model.GetTransformerModel().eval();
            return model;
        }

        private static void AssertGgufFile(string outputPath)
        {
            TestAssertion.True(File.Exists(outputPath), "GGUF export should create a file.");
            TestAssertion.True(new FileInfo(outputPath).Length > 0, "GGUF export should not be empty.");

            using FileStream stream = File.OpenRead(outputPath);
            using BinaryReader reader = new BinaryReader(stream);

            uint magic = reader.ReadUInt32();
            uint version = reader.ReadUInt32();
            ulong tensorCount = reader.ReadUInt64();

            TestAssertion.Equal(GgufConstants.Magic, magic, "GGUF magic mismatch.");
            TestAssertion.Equal(GgufConstants.Version, version, "GGUF version mismatch.");
            TestAssertion.True(tensorCount > 0, "GGUF export should contain tensors.");
        }

        private static void AssertTensorContains(List<GgufTensorInfo> tensors, string namePart)
        {
            TestAssertion.True(
                tensors.Any(tensor => tensor.Name.Contains(namePart, StringComparison.Ordinal)),
                "Expected GGUF tensor containing '" + namePart + "'.");
        }

        private static float[] CreateQuantizationSample()
        {
            float[] original = new float[64];
            for (int index = 0; index < original.Length; index++)
            {
                original[index] = (index - 32) / 32f;
            }

            return original;
        }

        private static float CalculateMaxError(float[] original, float[] reconstructed)
        {
            float maxError = 0f;

            for (int index = 0; index < original.Length; index++)
            {
                maxError = Math.Max(maxError, Math.Abs(original[index] - reconstructed[index]));
            }

            return maxError;
        }

        private static float CalculateRelativeError(float[] original, float[] reconstructed)
        {
            double sumSquaredError = 0;
            double sumSquaredOriginal = 0;

            for (int index = 0; index < original.Length; index++)
            {
                float difference = original[index] - reconstructed[index];
                sumSquaredError += difference * difference;
                sumSquaredOriginal += original[index] * original[index];
            }

            if (sumSquaredOriginal < 1e-10)
            {
                return 0;
            }

            return (float)(Math.Sqrt(sumSquaredError) / Math.Sqrt(sumSquaredOriginal));
        }
    }
}
