using System.Diagnostics;
using System.Text;
using Prima.Core;
using Prima.Core.Export;
using static TorchSharp.torch;

namespace Test.Export;

/// <summary>
/// Test program for validating GGUF and ONNX model export functionality.
/// Creates a test model, exports to various formats, and validates the results.
/// </summary>
public class Program
{
    private static int _passed = 0;
    private static int _failed = 0;
    private static readonly List<string> _failures = new();

    public static int Main(string[] args)
    {
        Console.WriteLine("=".PadRight(60, '='));
        Console.WriteLine("Prima Model Export Test Suite");
        Console.WriteLine("=".PadRight(60, '='));
        Console.WriteLine();

        var outputDir = Path.Combine(Path.GetTempPath(), "prima_export_tests");
        Directory.CreateDirectory(outputDir);

        try
        {
            // Create test model
            Console.WriteLine("Creating test model...");
            var config = new ModelConfiguration
            {
                ModelName = "TestExportModel",
                VocabularySize = 259,
                EmbeddingDimension = 64,
                NumberOfHeads = 4,
                NumberOfLayers = 2,
                FeedForwardDimension = 256,
                ContextSize = 32,
                DropoutRate = 0.0f,
                DevicePreference = DeviceManager.DevicePreference.Cpu
            };

            using var model = new LanguageModel(config);
            model.Initialize();
            var transformer = model.GetTransformerModel();
            transformer.eval();

            Console.WriteLine($"  Model: {config.ModelName}");
            Console.WriteLine($"  Parameters: {CountParameters(transformer):N0}");
            Console.WriteLine($"  Vocab: {config.VocabularySize}, Embed: {config.EmbeddingDimension}");
            Console.WriteLine($"  Layers: {config.NumberOfLayers}, Heads: {config.NumberOfHeads}");
            Console.WriteLine();

            // Run GGUF export tests
            Console.WriteLine("-".PadRight(60, '-'));
            Console.WriteLine("GGUF Export Tests");
            Console.WriteLine("-".PadRight(60, '-'));

            TestGgufExport(model, config, outputDir, GgufConstants.GgmlType.F32);
            TestGgufExport(model, config, outputDir, GgufConstants.GgmlType.F16);
            TestGgufExport(model, config, outputDir, GgufConstants.GgmlType.Q8_0);
            TestGgufExport(model, config, outputDir, GgufConstants.GgmlType.Q4_0);

            TestGgufFileSizeOrdering(outputDir);
            TestGgufTensorValidation(model, config, outputDir);
            TestGgufMetadataValidation(config, outputDir);

            Console.WriteLine();

            // Run ONNX export tests
            Console.WriteLine("-".PadRight(60, '-'));
            Console.WriteLine("ONNX Export Tests");
            Console.WriteLine("-".PadRight(60, '-'));

            TestOnnxExport(model, config, outputDir);
            TestOnnxConfigurationRoundTrip(model, config, outputDir);
            TestOnnxParameterExtraction(transformer, config);

            Console.WriteLine();

            // Run quantization tests
            Console.WriteLine("-".PadRight(60, '-'));
            Console.WriteLine("Quantization Tests");
            Console.WriteLine("-".PadRight(60, '-'));

            TestQ8Quantization();
            TestQ4Quantization();
            TestTensorNameMapping();

            Console.WriteLine();

            // Run numerical accuracy tests
            Console.WriteLine("-".PadRight(60, '-'));
            Console.WriteLine("Numerical Accuracy Tests");
            Console.WriteLine("-".PadRight(60, '-'));

            TestForwardPassDeterminism(transformer);
            TestParameterExtraction(transformer);
            TestQuantizationAccuracy(transformer);

            Console.WriteLine();

            // Summary
            Console.WriteLine("=".PadRight(60, '='));
            Console.WriteLine($"Results: {_passed} passed, {_failed} failed");
            Console.WriteLine("=".PadRight(60, '='));

            if (_failures.Count > 0)
            {
                Console.WriteLine();
                Console.WriteLine("Failures:");
                foreach (var failure in _failures)
                {
                    Console.WriteLine($"  - {failure}");
                }
            }

            return _failed > 0 ? 1 : 0;
        }
        finally
        {
            // Cleanup
            if (Directory.Exists(outputDir))
            {
                try { Directory.Delete(outputDir, true); }
                catch { /* ignore cleanup errors */ }
            }
        }
    }

    private static long CountParameters(TransformerModel model)
    {
        long count = 0;
        foreach (var (_, param) in model.named_parameters())
        {
            count += param.numel();
        }
        return count;
    }

    #region GGUF Tests

    private static void TestGgufExport(LanguageModel model, ModelConfiguration config,
        string outputDir, GgufConstants.GgmlType quantType)
    {
        var testName = $"GGUF export ({quantType})";
        var outputPath = Path.Combine(outputDir, $"model_{quantType}.gguf");

        try
        {
            var sw = Stopwatch.StartNew();
            model.ExportToGguf(outputPath, quantType);
            sw.Stop();

            if (!File.Exists(outputPath))
                throw new Exception("File was not created");

            var fileSize = new FileInfo(outputPath).Length;
            if (fileSize == 0)
                throw new Exception("File is empty");

            // Validate header
            using var stream = File.OpenRead(outputPath);
            using var reader = new BinaryReader(stream);

            var magic = reader.ReadUInt32();
            if (magic != 0x46554747)
                throw new Exception($"Invalid magic: 0x{magic:X8}");

            var version = reader.ReadUInt32();
            if (version != 3)
                throw new Exception($"Invalid version: {version}");

            var tensorCount = reader.ReadUInt64();
            if (tensorCount == 0)
                throw new Exception("No tensors in file");

            Pass($"{testName} - {fileSize:N0} bytes, {tensorCount} tensors, {sw.ElapsedMilliseconds}ms");
        }
        catch (Exception ex)
        {
            Fail(testName, ex.Message);
        }
    }

    private static void TestGgufFileSizeOrdering(string outputDir)
    {
        var testName = "GGUF file size ordering (F32 > F16 > Q8 > Q4)";

        try
        {
            var f32Size = new FileInfo(Path.Combine(outputDir, "model_F32.gguf")).Length;
            var f16Size = new FileInfo(Path.Combine(outputDir, "model_F16.gguf")).Length;
            var q8Size = new FileInfo(Path.Combine(outputDir, "model_Q8_0.gguf")).Length;
            var q4Size = new FileInfo(Path.Combine(outputDir, "model_Q4_0.gguf")).Length;

            if (f32Size <= f16Size)
                throw new Exception($"F32 ({f32Size}) should be > F16 ({f16Size})");
            if (f16Size <= q8Size)
                throw new Exception($"F16 ({f16Size}) should be > Q8 ({q8Size})");
            if (q8Size <= q4Size)
                throw new Exception($"Q8 ({q8Size}) should be > Q4 ({q4Size})");

            Pass(testName);
        }
        catch (Exception ex)
        {
            Fail(testName, ex.Message);
        }
    }

    private static void TestGgufTensorValidation(LanguageModel model, ModelConfiguration config, string outputDir)
    {
        var testName = "GGUF tensor names and shapes";

        try
        {
            var outputPath = Path.Combine(outputDir, "model_F32.gguf");
            var tensorInfo = ReadGgufTensorInfo(outputPath);

            // Check required tensors exist
            var requiredPrefixes = new[] { "token_embd", "position_embd", "output_norm", "output" };
            foreach (var prefix in requiredPrefixes)
            {
                if (!tensorInfo.Any(t => t.Name.Contains(prefix)))
                    throw new Exception($"Missing tensor with prefix: {prefix}");
            }

            // Check block tensors
            for (int i = 0; i < config.NumberOfLayers; i++)
            {
                var blockTensors = new[] { "attn_q", "attn_k", "attn_v", "attn_output", "ffn_up", "ffn_down" };
                foreach (var name in blockTensors)
                {
                    if (!tensorInfo.Any(t => t.Name.Contains($"blk.{i}.{name}")))
                        throw new Exception($"Missing tensor: blk.{i}.{name}");
                }
            }

            // Validate token embedding shape
            var tokenEmbd = tensorInfo.First(t => t.Name.Contains("token_embd.weight"));
            if (tokenEmbd.Dimensions[0] != config.VocabularySize || tokenEmbd.Dimensions[1] != config.EmbeddingDimension)
                throw new Exception($"Token embedding shape mismatch: [{tokenEmbd.Dimensions[0]}, {tokenEmbd.Dimensions[1]}]");

            Pass($"{testName} - {tensorInfo.Count} tensors validated");
        }
        catch (Exception ex)
        {
            Fail(testName, ex.Message);
        }
    }

    private static void TestGgufMetadataValidation(ModelConfiguration config, string outputDir)
    {
        var testName = "GGUF metadata validation";

        try
        {
            var outputPath = Path.Combine(outputDir, "model_F32.gguf");
            var metadata = ReadGgufMetadata(outputPath);

            if (!metadata.TryGetValue("general.architecture", out var arch) || (string)arch != "gpt2")
                throw new Exception("Missing or invalid general.architecture");

            if (!metadata.TryGetValue("gpt2.context_length", out var ctx) || (uint)ctx != config.ContextSize)
                throw new Exception($"Context length mismatch: {ctx} != {config.ContextSize}");

            if (!metadata.TryGetValue("gpt2.embedding_length", out var emb) || (uint)emb != config.EmbeddingDimension)
                throw new Exception($"Embedding dimension mismatch: {emb} != {config.EmbeddingDimension}");

            if (!metadata.TryGetValue("gpt2.block_count", out var blocks) || (uint)blocks != config.NumberOfLayers)
                throw new Exception($"Block count mismatch: {blocks} != {config.NumberOfLayers}");

            Pass($"{testName} - {metadata.Count} metadata entries");
        }
        catch (Exception ex)
        {
            Fail(testName, ex.Message);
        }
    }

    #endregion

    #region ONNX Tests

    private static void TestOnnxExport(LanguageModel model, ModelConfiguration config, string outputDir)
    {
        var testName = "ONNX export";
        var outputPath = Path.Combine(outputDir, "model.onnx");

        try
        {
            var sw = Stopwatch.StartNew();
            model.ExportToOnnx(outputPath);
            sw.Stop();

            if (!File.Exists(outputPath))
                throw new Exception("File was not created");

            var fileSize = new FileInfo(outputPath).Length;
            if (fileSize == 0)
                throw new Exception("File is empty");

            if (!OnnxExporter.ValidateExport(outputPath))
                throw new Exception("File validation failed");

            Pass($"{testName} - {fileSize:N0} bytes, {sw.ElapsedMilliseconds}ms");
        }
        catch (Exception ex)
        {
            Fail(testName, ex.Message);
        }
    }

    private static void TestOnnxConfigurationRoundTrip(LanguageModel model, ModelConfiguration config, string outputDir)
    {
        var testName = "ONNX configuration round-trip";
        var outputPath = Path.Combine(outputDir, "model.onnx");

        try
        {
            var readConfig = OnnxExporter.ReadConfiguration(outputPath);
            if (readConfig == null)
                throw new Exception("Failed to read configuration");

            if (readConfig.VocabularySize != config.VocabularySize)
                throw new Exception($"VocabularySize mismatch: {readConfig.VocabularySize} != {config.VocabularySize}");
            if (readConfig.EmbeddingDimension != config.EmbeddingDimension)
                throw new Exception($"EmbeddingDimension mismatch");
            if (readConfig.NumberOfHeads != config.NumberOfHeads)
                throw new Exception($"NumberOfHeads mismatch");
            if (readConfig.NumberOfLayers != config.NumberOfLayers)
                throw new Exception($"NumberOfLayers mismatch");
            if (readConfig.ModelName != config.ModelName)
                throw new Exception($"ModelName mismatch: {readConfig.ModelName} != {config.ModelName}");

            Pass(testName);
        }
        catch (Exception ex)
        {
            Fail(testName, ex.Message);
        }
    }

    private static void TestOnnxParameterExtraction(TransformerModel transformer, ModelConfiguration config)
    {
        var testName = "ONNX parameter extraction";

        try
        {
            var exporter = new OnnxExporter(transformer, config);
            var parameters = exporter.ExtractParameters();

            if (parameters.Count == 0)
                throw new Exception("No parameters extracted");

            // Verify token embedding
            var tokenKey = parameters.Keys.FirstOrDefault(k => k.Contains("tokenEmbedding"));
            if (tokenKey == null)
                throw new Exception("Token embedding not found");

            var tokenEmbed = parameters[tokenKey];
            if (tokenEmbed.Shape[0] != config.VocabularySize || tokenEmbed.Shape[1] != config.EmbeddingDimension)
                throw new Exception($"Token embedding shape mismatch");

            Pass($"{testName} - {parameters.Count} parameters");
        }
        catch (Exception ex)
        {
            Fail(testName, ex.Message);
        }
    }

    #endregion

    #region Quantization Tests

    private static void TestQ8Quantization()
    {
        var testName = "Q8_0 quantization round-trip";

        try
        {
            var original = new float[64];
            for (int i = 0; i < 64; i++)
                original[i] = (i - 32) / 32f;

            var quantized = GgufExporter.QuantizeQ8_0(original);
            var dequantized = GgufExporter.DequantizeQ8_0(quantized, original.Length);

            // Expected size: 2 blocks * 36 bytes = 72 bytes
            if (quantized.Length != 72)
                throw new Exception($"Unexpected quantized size: {quantized.Length}");

            var maxError = 0f;
            for (int i = 0; i < original.Length; i++)
                maxError = Math.Max(maxError, Math.Abs(original[i] - dequantized[i]));

            if (maxError > 0.02f)
                throw new Exception($"Max error too high: {maxError}");

            Pass($"{testName} - max error: {maxError:F6}");
        }
        catch (Exception ex)
        {
            Fail(testName, ex.Message);
        }
    }

    private static void TestQ4Quantization()
    {
        var testName = "Q4_0 quantization round-trip";

        try
        {
            var original = new float[64];
            for (int i = 0; i < 64; i++)
                original[i] = (i - 32) / 32f;

            var quantized = GgufExporter.QuantizeQ4_0(original);
            var dequantized = GgufExporter.DequantizeQ4_0(quantized, original.Length);

            // Expected size: 2 blocks * 18 bytes = 36 bytes
            if (quantized.Length != 36)
                throw new Exception($"Unexpected quantized size: {quantized.Length}");

            var maxError = 0f;
            for (int i = 0; i < original.Length; i++)
                maxError = Math.Max(maxError, Math.Abs(original[i] - dequantized[i]));

            if (maxError > 0.2f)
                throw new Exception($"Max error too high: {maxError}");

            Pass($"{testName} - max error: {maxError:F6}");
        }
        catch (Exception ex)
        {
            Fail(testName, ex.Message);
        }
    }

    private static void TestTensorNameMapping()
    {
        var testName = "Tensor name mapping";

        try
        {
            var mappings = new Dictionary<string, string>
            {
                ["_tokenEmbedding.weight"] = "token_embd.weight",
                ["_positionEmbedding.weight"] = "position_embd.weight",
                ["_blocks.0._attention._queryProjection.weight"] = "blk.0.attn_q.weight",
                ["_blocks.5._feedForward._linear1.weight"] = "blk.5.ffn_up.weight",
                ["_layerNorm.weight"] = "output_norm.weight",
                ["_outputProjection.weight"] = "output.weight"
            };

            foreach (var (torch, expected) in mappings)
            {
                var actual = GgufExporter.ConvertTensorName(torch);
                if (actual != expected)
                    throw new Exception($"Mapping failed: {torch} -> {actual} (expected {expected})");
            }

            Pass($"{testName} - {mappings.Count} mappings verified");
        }
        catch (Exception ex)
        {
            Fail(testName, ex.Message);
        }
    }

    #endregion

    #region Numerical Accuracy Tests

    private static void TestForwardPassDeterminism(TransformerModel transformer)
    {
        var testName = "Forward pass determinism";

        try
        {
            var inputIds = new long[] { 1, 72, 101, 108, 108, 111 };
            using var input = tensor(inputIds, dtype: ScalarType.Int64).unsqueeze(0);

            transformer.eval();

            using var output1 = transformer.forward(input);
            using var output2 = transformer.forward(input);

            var logits1 = output1.cpu().data<float>().ToArray();
            var logits2 = output2.cpu().data<float>().ToArray();

            for (int i = 0; i < logits1.Length; i++)
            {
                if (Math.Abs(logits1[i] - logits2[i]) > 1e-6)
                    throw new Exception($"Non-deterministic output at index {i}");
            }

            Pass(testName);
        }
        catch (Exception ex)
        {
            Fail(testName, ex.Message);
        }
    }

    private static void TestParameterExtraction(TransformerModel transformer)
    {
        var testName = "Parameter extraction completeness";

        try
        {
            var hasNaN = false;
            var hasInf = false;
            var paramCount = 0;
            long totalElements = 0;

            foreach (var (name, param) in transformer.named_parameters())
            {
                paramCount++;
                totalElements += param.numel();

                var data = param.cpu().data<float>().ToArray();
                if (data.Any(float.IsNaN)) hasNaN = true;
                if (data.Any(float.IsInfinity)) hasInf = true;
            }

            if (hasNaN) throw new Exception("Parameters contain NaN values");
            if (hasInf) throw new Exception("Parameters contain Infinity values");

            Pass($"{testName} - {paramCount} params, {totalElements:N0} elements");
        }
        catch (Exception ex)
        {
            Fail(testName, ex.Message);
        }
    }

    private static void TestQuantizationAccuracy(TransformerModel transformer)
    {
        var testName = "Quantization accuracy bounds";

        try
        {
            // Test on first weight tensor
            foreach (var (name, param) in transformer.named_parameters())
            {
                if (!name.Contains("weight")) continue;

                var original = param.cpu().data<float>().ToArray();

                // Test Q8_0
                var q8 = GgufExporter.QuantizeQ8_0(original);
                var dq8 = GgufExporter.DequantizeQ8_0(q8, original.Length);
                var q8Error = CalculateRelativeError(original, dq8);

                if (q8Error > 0.02f)
                    throw new Exception($"Q8_0 error too high for {name}: {q8Error:P2}");

                // Test Q4_0
                var q4 = GgufExporter.QuantizeQ4_0(original);
                var dq4 = GgufExporter.DequantizeQ4_0(q4, original.Length);
                var q4Error = CalculateRelativeError(original, dq4);

                if (q4Error > 0.20f)
                    throw new Exception($"Q4_0 error too high for {name}: {q4Error:P2}");

                Pass($"{testName} - Q8: {q8Error:P2}, Q4: {q4Error:P2}");
                return;
            }

            throw new Exception("No weight tensors found");
        }
        catch (Exception ex)
        {
            Fail(testName, ex.Message);
        }
    }

    #endregion

    #region Helper Methods

    private static void Pass(string testName)
    {
        _passed++;
        Console.WriteLine($"  [PASS] {testName}");
    }

    private static void Fail(string testName, string reason)
    {
        _failed++;
        Console.WriteLine($"  [FAIL] {testName}");
        Console.WriteLine($"         {reason}");
        _failures.Add($"{testName}: {reason}");
    }

    private static float CalculateRelativeError(float[] original, float[] reconstructed)
    {
        double sumSquaredError = 0;
        double sumSquaredOriginal = 0;

        for (int i = 0; i < original.Length; i++)
        {
            var diff = original[i] - reconstructed[i];
            sumSquaredError += diff * diff;
            sumSquaredOriginal += original[i] * original[i];
        }

        if (sumSquaredOriginal < 1e-10) return 0;
        return (float)(Math.Sqrt(sumSquaredError) / Math.Sqrt(sumSquaredOriginal));
    }

    private static List<TensorInfo> ReadGgufTensorInfo(string filePath)
    {
        var tensors = new List<TensorInfo>();

        using var stream = File.OpenRead(filePath);
        using var reader = new BinaryReader(stream);

        reader.ReadUInt32(); // Magic
        reader.ReadUInt32(); // Version
        var tensorCount = reader.ReadUInt64();
        var metadataCount = reader.ReadUInt64();

        // Skip metadata
        for (ulong i = 0; i < metadataCount; i++)
        {
            SkipGgufString(reader);
            SkipGgufMetadataValue(reader);
        }

        // Read tensor info
        for (ulong i = 0; i < tensorCount; i++)
        {
            var name = ReadGgufString(reader);
            var ndims = reader.ReadUInt32();
            var dims = new long[ndims];
            for (int j = 0; j < ndims; j++)
                dims[j] = (long)reader.ReadUInt64();
            var type = (GgufConstants.GgmlType)reader.ReadUInt32();
            var offset = reader.ReadUInt64();

            tensors.Add(new TensorInfo { Name = name, Dimensions = dims, Type = type, Offset = offset });
        }

        return tensors;
    }

    private static Dictionary<string, object> ReadGgufMetadata(string filePath)
    {
        var metadata = new Dictionary<string, object>();

        using var stream = File.OpenRead(filePath);
        using var reader = new BinaryReader(stream);

        reader.ReadUInt32(); // Magic
        reader.ReadUInt32(); // Version
        reader.ReadUInt64(); // Tensor count
        var metadataCount = reader.ReadUInt64();

        for (ulong i = 0; i < metadataCount; i++)
        {
            var key = ReadGgufString(reader);
            var value = ReadGgufMetadataValue(reader);
            metadata[key] = value;
        }

        return metadata;
    }

    private static string ReadGgufString(BinaryReader reader)
    {
        var length = reader.ReadUInt64();
        var bytes = reader.ReadBytes((int)length);
        return Encoding.UTF8.GetString(bytes);
    }

    private static void SkipGgufString(BinaryReader reader)
    {
        var length = reader.ReadUInt64();
        reader.BaseStream.Position += (long)length;
    }

    private static object ReadGgufMetadataValue(BinaryReader reader)
    {
        var type = (GgufConstants.MetadataValueType)reader.ReadUInt32();

        return type switch
        {
            GgufConstants.MetadataValueType.Uint8 => reader.ReadByte(),
            GgufConstants.MetadataValueType.Int8 => reader.ReadSByte(),
            GgufConstants.MetadataValueType.Uint16 => reader.ReadUInt16(),
            GgufConstants.MetadataValueType.Int16 => reader.ReadInt16(),
            GgufConstants.MetadataValueType.Uint32 => reader.ReadUInt32(),
            GgufConstants.MetadataValueType.Int32 => reader.ReadInt32(),
            GgufConstants.MetadataValueType.Float32 => reader.ReadSingle(),
            GgufConstants.MetadataValueType.Bool => reader.ReadByte() != 0,
            GgufConstants.MetadataValueType.String => ReadGgufString(reader),
            GgufConstants.MetadataValueType.Uint64 => reader.ReadUInt64(),
            GgufConstants.MetadataValueType.Int64 => reader.ReadInt64(),
            GgufConstants.MetadataValueType.Float64 => reader.ReadDouble(),
            _ => throw new NotSupportedException($"Unsupported metadata type: {type}")
        };
    }

    private static void SkipGgufMetadataValue(BinaryReader reader)
    {
        var type = (GgufConstants.MetadataValueType)reader.ReadUInt32();

        switch (type)
        {
            case GgufConstants.MetadataValueType.Uint8:
            case GgufConstants.MetadataValueType.Int8:
            case GgufConstants.MetadataValueType.Bool:
                reader.ReadByte();
                break;
            case GgufConstants.MetadataValueType.Uint16:
            case GgufConstants.MetadataValueType.Int16:
                reader.ReadUInt16();
                break;
            case GgufConstants.MetadataValueType.Uint32:
            case GgufConstants.MetadataValueType.Int32:
            case GgufConstants.MetadataValueType.Float32:
                reader.ReadUInt32();
                break;
            case GgufConstants.MetadataValueType.Uint64:
            case GgufConstants.MetadataValueType.Int64:
            case GgufConstants.MetadataValueType.Float64:
                reader.ReadUInt64();
                break;
            case GgufConstants.MetadataValueType.String:
                SkipGgufString(reader);
                break;
        }
    }

    private class TensorInfo
    {
        public string Name { get; set; } = "";
        public long[] Dimensions { get; set; } = Array.Empty<long>();
        public GgufConstants.GgmlType Type { get; set; }
        public ulong Offset { get; set; }
    }

    #endregion
}
