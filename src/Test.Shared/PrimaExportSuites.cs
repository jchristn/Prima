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
                                AssertTensorContains(tensors, "blk." + layerIndex + ".attn_qkv.weight");
                                AssertTensorContains(tensors, "blk." + layerIndex + ".attn_qkv.bias");
                                AssertTensorContains(tensors, "blk." + layerIndex + ".attn_norm.bias");
                                AssertTensorContains(tensors, "blk." + layerIndex + ".ffn_norm.bias");
                                AssertTensorContains(tensors, "blk." + layerIndex + ".attn_output");
                                AssertTensorContains(tensors, "blk." + layerIndex + ".ffn_up");
                                AssertTensorContains(tensors, "blk." + layerIndex + ".ffn_down");
                            }

                            TestAssertion.False(tensors.Any(tensor => tensor.Name.Contains(".attn_q.", StringComparison.Ordinal)), "Q/K/V must be fused into attn_qkv for llama.cpp's gpt2 architecture.");

                            // GGUF lists dimensions innermost first: token_embd is [embedding, vocabulary].
                            GgufTensorInfo tokenEmbedding = tensors.First(tensor => tensor.Name == "token_embd.weight");
                            TestAssertion.Equal((long)configuration.EmbeddingDimension, tokenEmbedding.Dimensions[0], "Token embedding width mismatch.");
                            TestAssertion.Equal((long)configuration.VocabularySize, tokenEmbedding.Dimensions[1], "Token embedding vocabulary dimension mismatch.");

                            GgufTensorInfo qkv = tensors.First(tensor => tensor.Name == "blk.0.attn_qkv.weight");
                            TestAssertion.Equal((long)configuration.EmbeddingDimension, qkv.Dimensions[0], "attn_qkv input dimension mismatch.");
                            TestAssertion.Equal(3L * configuration.EmbeddingDimension, qkv.Dimensions[1], "attn_qkv output dimension mismatch.");

                            GgufTensorInfo ffnDown = tensors.First(tensor => tensor.Name == "blk.0.ffn_down.weight");
                            TestAssertion.Equal((long)configuration.FeedForwardDimension, ffnDown.Dimensions[0], "ffn_down input dimension mismatch.");
                            TestAssertion.Equal((long)configuration.EmbeddingDimension, ffnDown.Dimensions[1], "ffn_down output dimension mismatch.");

                            GgufTensorInfo positions = tensors.First(tensor => tensor.Name == "position_embd.weight");
                            TestAssertion.Equal((long)configuration.ContextSize, positions.Dimensions[1], "Position embedding context dimension mismatch.");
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
                            TestAssertion.Equal((uint)configuration.FeedForwardDimension, (uint)metadata["gpt2.feed_forward_length"], "GGUF feed-forward metadata mismatch.");
                            TestAssertion.Equal((uint)configuration.NumberOfHeads, (uint)metadata["gpt2.attention.head_count"], "GGUF head-count metadata mismatch.");
                            TestAssertion.Equal(1e-5f, (float)metadata["gpt2.attention.layer_norm_epsilon"], "GGUF layer-norm epsilon mismatch.");
                            TestAssertion.Equal(0u, (uint)metadata["general.file_type"], "F32 file type should be LLAMA_FTYPE_ALL_F32 (0).");
                            TestAssertion.Equal(32u, (uint)metadata["general.alignment"], "GGUF alignment metadata mismatch.");

                            // Byte tokenizer as llama.cpp byte-level BPE: 3 control tokens + 256 byte tokens, no merges.
                            TestAssertion.Equal("gpt2", (string)metadata["tokenizer.ggml.model"], "Tokenizer model mismatch.");
                            TestAssertion.Equal("gpt-2", (string)metadata["tokenizer.ggml.pre"], "Pre-tokenizer mismatch.");
                            object[] tokens = (object[])metadata["tokenizer.ggml.tokens"];
                            object[] tokenTypes = (object[])metadata["tokenizer.ggml.token_type"];
                            object[] merges = (object[])metadata["tokenizer.ggml.merges"];
                            TestAssertion.Equal(configuration.VocabularySize, tokens.Length, "Token list length must equal the vocabulary size.");
                            TestAssertion.Equal(configuration.VocabularySize, tokenTypes.Length, "Token type list length must equal the vocabulary size.");
                            TestAssertion.Equal(0, merges.Length, "Byte tokenizer needs no merges.");
                            TestAssertion.Equal("<BOS>", (string)tokens[1], "BOS token text mismatch.");
                            TestAssertion.Equal(3, (int)tokenTypes[2], "EOS should be a control token.");
                            TestAssertion.Equal("A", (string)tokens['A' + 3], "Printable byte token should map to itself.");
                            TestAssertion.Equal("\u0120", (string)tokens[' ' + 3], "Space byte should use GPT-2's byte-to-unicode mapping.");
                            TestAssertion.Equal(1u, (uint)metadata["tokenizer.ggml.bos_token_id"], "BOS id mismatch.");
                            TestAssertion.Equal(2u, (uint)metadata["tokenizer.ggml.eos_token_id"], "EOS id mismatch.");
                            TestAssertion.Equal(0u, (uint)metadata["tokenizer.ggml.padding_token_id"], "Padding id mismatch.");
                            TestAssertion.False((bool)metadata["tokenizer.ggml.add_bos_token"], "Prima prompts do not start with BOS.");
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

                            List<OnnxProto.Field> modelFields = OnnxProto.Parse(File.ReadAllBytes(outputPath));
                            OnnxProto.Field opset = modelFields.Single(field => field.Number == 8);
                            List<OnnxProto.Field> opsetFields = OnnxProto.Parse(opset.Payload);
                            TestAssertion.Equal((ulong)OnnxExporter.DefaultOpsetVersion, opsetFields.Single(field => field.Number == 2).Scalar, "Default opset mismatch.");
                            TestAssertion.Equal(8UL, modelFields.Single(field => field.Number == 1).Scalar, "Opset 17 requires IR version 8.");

                            List<OnnxProto.Field> graph = OnnxProto.Parse(modelFields.Single(field => field.Number == 7).Payload);
                            List<string> opTypes = graph.Where(field => field.Number == 1)
                                .Select(node => OnnxProto.Parse(node.Payload).Single(field => field.Number == 4).AsString())
                                .ToList();
                            TestAssertion.True(opTypes.Contains("LayerNormalization"), "Opset 17 export should use LayerNormalization.");
                            TestAssertion.True(opTypes.Contains("Erf"), "GELU should be the exact erf form.");
                            TestAssertion.True(opTypes.Contains("Softmax"), "Attention should use Softmax.");

                            string inputName = OnnxProto.Parse(graph.Single(field => field.Number == 11).Payload).Single(field => field.Number == 1).AsString();
                            string outputName = OnnxProto.Parse(graph.Single(field => field.Number == 12).Payload).Single(field => field.Number == 1).AsString();
                            TestAssertion.Equal("input_ids", inputName, "ONNX input name mismatch.");
                            TestAssertion.Equal("logits", outputName, "ONNX output name mismatch.");

                            TestAssertion.False(OnnxExporter.ValidateExport(Path.Combine(scope.PathValue, "missing.onnx")), "Missing file should not validate.");
                            string garbagePath = Path.Combine(scope.PathValue, "garbage.onnx");
                            File.WriteAllBytes(garbagePath, new byte[] { 0xFF, 0xFF, 0xFF, 0xFF });
                            TestAssertion.False(OnnxExporter.ValidateExport(garbagePath), "Non-protobuf bytes should not validate.");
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
                            TestAssertion.Equal(configuration.ContextSize, actual.ContextSize, "ONNX context size mismatch.");
                            TestAssertion.Equal(TokenizerType.Byte, actual.TokenizerType, "ONNX tokenizer type mismatch.");

                            Dictionary<string, string> metadata = OnnxExporter.ReadMetadata(outputPath);
                            TestAssertion.Equal("byte", metadata["prima.tokenizer.type"], "ONNX tokenizer metadata mismatch.");
                            TestAssertion.Equal("2", metadata["prima.tokenizer.eos_token_id"], "ONNX EOS metadata mismatch.");
                            TestAssertion.Equal("3", metadata["prima.tokenizer.byte_offset"], "ONNX byte offset metadata mismatch.");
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

                            TestAssertion.Equal(2 * 34, quantized.Length, "Q8_0 blocks are 34 bytes (fp16 scale + 32 int8).");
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

                            TestAssertion.Equal(2 * 18, quantized.Length, "Q4_0 blocks are 18 bytes (fp16 scale + 16 bytes of nibbles).");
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
                                ["_blocks.0._attention._queryProjection.weight"] = "blk.0.attn_qkv.weight",
                                ["_blocks.0._attention._valueProjection.bias"] = "blk.0.attn_qkv.bias",
                                ["_blocks.1._layerNorm2.bias"] = "blk.1.ffn_norm.bias",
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
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "Q8BlockLayout",
                        displayName: "Q8_0 blocks are an fp16 scale followed by 32 int8 values",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            float[] values = new float[32];
                            for (int index = 0; index < values.Length; index++)
                            {
                                values[index] = (index - 16) / 16f * 2.54f;
                            }

                            byte[] block = GgufExporter.QuantizeQ8_0(values);
                            TestAssertion.Equal(GgufConstants.BlockQ8_0Bytes, block.Length, "One Q8_0 block should be 34 bytes.");

                            float scale = (float)BitConverter.ToHalf(block, 0);
                            TestAssertion.True(Math.Abs(scale - 2.54f / 127f) < 1e-4f, "Q8_0 scale should be amax / 127 stored as fp16.");
                            TestAssertion.Equal(-127, (int)(sbyte)block[2], "Most negative value should quantize to -127.");
                            TestAssertion.Equal(0, (int)(sbyte)block[2 + 16], "Zero should quantize to 0.");
                            TestAssertion.Equal(GgufConstants.BlockQ8_0Bytes / 32f, GgufConstants.GetBytesPerElement(GgufConstants.GgmlType.Q8_0), "Q8_0 bytes per element mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "Q4NibbleOrder",
                        displayName: "Q4_0 packs value j in the low nibble and value j+16 in the high nibble",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            float[] values = new float[32];
                            values[0] = -8f;  // sets the scale: d = max / -8 = 1
                            values[1] = 3f;
                            values[16] = 5f;
                            values[17] = -2f;

                            byte[] block = GgufExporter.QuantizeQ4_0(values);
                            TestAssertion.Equal(GgufConstants.BlockQ4_0Bytes, block.Length, "One Q4_0 block should be 18 bytes.");
                            TestAssertion.Equal(1f, (float)BitConverter.ToHalf(block, 0), "Q4_0 scale should be max / -8.");

                            // Stored nibble = round(x / d) + 8, d = 1.
                            TestAssertion.Equal(0xD0, (int)block[2 + 0], "Byte 0 should hold x[0]=-8 (0) low and x[16]=5 (13) high.");
                            TestAssertion.Equal(0x6B, (int)block[2 + 1], "Byte 1 should hold x[1]=3 (11) low and x[17]=-2 (6) high.");
                            TestAssertion.Equal(0x88, (int)block[2 + 2], "Zeros should store 8 in both nibbles.");

                            float[] restored = GgufExporter.DequantizeQ4_0(block, 32);
                            TestAssertion.Equal(5f, restored[16], "Dequantized x[16] mismatch.");
                            TestAssertion.Equal(-2f, restored[17], "Dequantized x[17] mismatch.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "GgufAlignmentAndTypes",
                        displayName: "GGUF tensor data is 32-byte aligned and only 2-D weights are quantized",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_export_alignment");
                            using LanguageModel model = CreateInitializedModel();

                            foreach (GgufConstants.GgmlType type in new[] { GgufConstants.GgmlType.F32, GgufConstants.GgmlType.F16, GgufConstants.GgmlType.Q8_0, GgufConstants.GgmlType.Q4_0 })
                            {
                                string outputPath = Path.Combine(scope.PathValue, "model_" + type + ".gguf");
                                model.ExportToGguf(outputPath, type);

                                List<GgufTensorInfo> tensors = GgufTestReader.ReadTensorInfo(outputPath, out long dataStart);
                                Dictionary<string, object> metadata = GgufTestReader.ReadMetadata(outputPath);
                                TestAssertion.Equal(0L, dataStart % 32, "Tensor data section must start on a 32-byte boundary.");
                                TestAssertion.Equal(GgufExporter.GetFileType(type), (uint)metadata["general.file_type"], "general.file_type mismatch for " + type + ".");

                                long expectedEnd = dataStart;
                                foreach (GgufTensorInfo tensor in tensors)
                                {
                                    TestAssertion.Equal(0UL, tensor.Offset % 32, "Tensor " + tensor.Name + " offset must be 32-byte aligned.");
                                    TestAssertion.Equal((ulong)(expectedEnd - dataStart), tensor.Offset, "Tensor " + tensor.Name + " offset should follow the previous tensor.");
                                    long elements = tensor.Dimensions.Aggregate(1L, (product, dim) => product * dim);
                                    long bytes = tensor.Type switch
                                    {
                                        GgufConstants.GgmlType.F32 => elements * 4,
                                        GgufConstants.GgmlType.F16 => elements * 2,
                                        GgufConstants.GgmlType.Q8_0 => elements / 32 * GgufConstants.BlockQ8_0Bytes,
                                        GgufConstants.GgmlType.Q4_0 => elements / 32 * GgufConstants.BlockQ4_0Bytes,
                                        _ => throw new InvalidOperationException("Unexpected tensor type " + tensor.Type)
                                    };
                                    expectedEnd += (bytes + 31) / 32 * 32;

                                    if (tensor.Dimensions.Length == 1)
                                    {
                                        TestAssertion.Equal(GgufConstants.GgmlType.F32, tensor.Type, "1-D tensor " + tensor.Name + " must stay F32.");
                                    }
                                    else if (tensor.Name == "position_embd.weight")
                                    {
                                        TestAssertion.True(tensor.Type == GgufConstants.GgmlType.F32 || tensor.Type == GgufConstants.GgmlType.F16, "Position embedding must not be quantized.");
                                    }
                                    else if (tensor.Name == "output.weight" && type == GgufConstants.GgmlType.Q4_0)
                                    {
                                        TestAssertion.Equal(GgufConstants.GgmlType.Q8_0, tensor.Type, "Q4_0 files keep the output projection at Q8_0.");
                                    }
                                    else
                                    {
                                        TestAssertion.Equal(type, tensor.Type, "Weight " + tensor.Name + " should use the requested type.");
                                    }
                                }

                                TestAssertion.Equal(expectedEnd, new FileInfo(outputPath).Length, "GGUF file length should equal the aligned end of the last tensor for " + type + ".");
                            }

                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "GgufCharacterTokenizer",
                        displayName: "GGUF export maps the character tokenizer to byte-level BPE with merges for multi-byte characters",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_export_char");
                            CharacterTokenizer tokenizer = new CharacterTokenizer(new[] { "a", "b", " ", "\u00e9", "\u2019" });
                            using LanguageModel model = CreateInitializedModel(tokenizer);
                            string outputPath = Path.Combine(scope.PathValue, "model.gguf");

                            model.ExportToGguf(outputPath, GgufConstants.GgmlType.F16);
                            Dictionary<string, object> metadata = GgufTestReader.ReadMetadata(outputPath);
                            object[] tokens = (object[])metadata["tokenizer.ggml.tokens"];
                            List<string> merges = ((object[])metadata["tokenizer.ggml.merges"]).Cast<string>().ToList();

                            TestAssertion.Equal(tokenizer.VocabularySize, tokens.Length, "Token count mismatch.");
                            TestAssertion.Equal("<UNK>", (string)tokens[3], "Unknown token text mismatch.");
                            TestAssertion.Equal(3u, (uint)metadata["tokenizer.ggml.unknown_token_id"], "Unknown token id mismatch.");
                            TestAssertion.Equal("\u00c3\u00a9", (string)tokens[tokenizer.Encode("\u00e9")[0]], "e-acute should be its byte-encoded UTF-8 (C3 A9).");
                            TestAssertion.True(merges.Contains("\u00c3 \u00a9"), "A merge should rebuild e-acute from its two bytes.");
                            TestAssertion.True(merges.Contains("\u00e2 \u0122") && merges.Contains("\u00e2\u0122 \u013b"), "Merges should rebuild a 3-byte character in two steps.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "GgufBpeTokenizer",
                        displayName: "GGUF export carries BPE merges in priority order",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_export_bpe");
                            BpeTokenizer tokenizer = BpeTokenizer.Train("the cat sat on the mat. the hat. " + "the cat sat on the mat. ", 40);
                            using LanguageModel model = CreateInitializedModel(tokenizer);
                            string outputPath = Path.Combine(scope.PathValue, "model.gguf");

                            model.ExportToGguf(outputPath, GgufConstants.GgmlType.Q8_0);
                            Dictionary<string, object> metadata = GgufTestReader.ReadMetadata(outputPath);
                            List<string> merges = ((object[])metadata["tokenizer.ggml.merges"]).Cast<string>().ToList();
                            IReadOnlyList<(string Left, string Right)> primaMerges = tokenizer.GetMerges();

                            TestAssertion.Equal(primaMerges.Count, merges.Count, "ASCII-only BPE should export exactly Prima's merges.");
                            for (int index = 0; index < primaMerges.Count; index++)
                            {
                                string expected = ExportTokenizer.ByteEncode(primaMerges[index].Left) + " " + ExportTokenizer.ByteEncode(primaMerges[index].Right);
                                TestAssertion.Equal(expected, merges[index], "Merge " + index + " mismatch.");
                            }

                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "GgufWordTokenizerRejected",
                        displayName: "GGUF export rejects the word tokenizer with a clear error and writes no file",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_export_word");
                            using LanguageModel model = CreateInitializedModel(new WordTokenizer(new[] { "hello", "world", "." }));
                            string outputPath = Path.Combine(scope.PathValue, "model.gguf");

                            TestAssertion.Throws<NotSupportedException>(() => model.ExportToGguf(outputPath, GgufConstants.GgmlType.F16), "Word tokenizer GGUF export should throw.");
                            TestAssertion.False(File.Exists(outputPath), "A rejected export should not leave a file behind.");

                            string onnxPath = Path.Combine(scope.PathValue, "model.onnx");
                            model.ExportToOnnx(onnxPath);
                            Dictionary<string, string> onnxMetadata = OnnxExporter.ReadMetadata(onnxPath);
                            TestAssertion.Equal("word", onnxMetadata["prima.tokenizer.type"], "ONNX should record the word tokenizer.");
                            TestAssertion.True(onnxMetadata["prima.tokenizer.vocabulary"].Contains("\"hello\"", StringComparison.Ordinal), "ONNX should embed the word vocabulary.");
                            return Task.CompletedTask;
                        }),

                    new TestCaseDescriptor(
                        suiteId: "Export",
                        caseId: "OnnxOpsetRange",
                        displayName: "ONNX export supports opsets 13-21 and rejects others",
                        executeAsync: ct =>
                        {
                            ct.ThrowIfCancellationRequested();
                            using TestPathScope scope = new TestPathScope("prima_export_onnx_opset");
                            using LanguageModel model = CreateInitializedModel();

                            string legacyPath = Path.Combine(scope.PathValue, "model14.onnx");
                            model.ExportToOnnx(legacyPath, 14);
                            TestAssertion.True(OnnxExporter.ValidateExport(legacyPath), "Opset 14 export should validate.");
                            List<OnnxProto.Field> graph = OnnxProto.Parse(OnnxProto.Parse(File.ReadAllBytes(legacyPath)).Single(field => field.Number == 7).Payload);
                            bool usesLayerNorm = graph.Where(field => field.Number == 1)
                                .Any(node => OnnxProto.Parse(node.Payload).Single(field => field.Number == 4).AsString() == "LayerNormalization");
                            TestAssertion.False(usesLayerNorm, "Opsets before 17 must decompose LayerNormalization.");

                            TestAssertion.Throws<ArgumentOutOfRangeException>(() => model.ExportToOnnx(Path.Combine(scope.PathValue, "bad.onnx"), 12), "Opset 12 should be rejected.");
                            TestAssertion.Throws<ArgumentOutOfRangeException>(() => model.ExportToOnnx(Path.Combine(scope.PathValue, "bad.onnx"), 22), "Opset 22 should be rejected.");
                            return Task.CompletedTask;
                        })
                });
        }

        private static LanguageModel CreateInitializedModel(ITokenizer? tokenizer = null)
        {
            DeviceManager.Reset();
            ModelConfiguration configuration = PrimaTrainingSuites.CreateTinyConfiguration("TestExportModel");
            configuration.VocabularySize = 259;
            configuration.ContextSize = 32;
            configuration.EmbeddingDimension = 32;
            configuration.NumberOfHeads = 4;
            configuration.FeedForwardDimension = 64;

            LanguageModel model = tokenizer == null ? new LanguageModel(configuration) : new LanguageModel(configuration, tokenizer);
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
