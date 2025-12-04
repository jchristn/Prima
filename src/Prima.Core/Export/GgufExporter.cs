namespace Prima.Core.Export
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text;
    using TorchSharp;
    using static TorchSharp.torch;

    /// <summary>
    /// Exports Prima transformer models to GGUF format for use with llama.cpp and compatible inference engines.
    /// </summary>
    public class GgufExporter
    {
        private readonly ModelConfiguration _config;
        private readonly TransformerModel _model;
        private readonly GgufConstants.GgmlType _quantizationType;

        /// <summary>
        /// Initializes a new instance of the GgufExporter class.
        /// </summary>
        /// <param name="model">The transformer model to export.</param>
        /// <param name="config">The model configuration.</param>
        /// <param name="quantizationType">The quantization type for tensor storage.</param>
        public GgufExporter(
            TransformerModel model,
            ModelConfiguration config,
            GgufConstants.GgmlType quantizationType = GgufConstants.GgmlType.F16)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _quantizationType = quantizationType;
        }

        /// <summary>
        /// Exports the model to a GGUF file.
        /// </summary>
        /// <param name="outputPath">The output file path.</param>
        public void Export(string outputPath)
        {
            if (string.IsNullOrEmpty(outputPath))
                throw new ArgumentNullException(nameof(outputPath));

            string? directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using var stream = new FileStream(outputPath, FileMode.Create);
            using var writer = new BinaryWriter(stream);

            // Collect all tensors and metadata
            var tensors = CollectTensors();
            var metadata = BuildMetadata();

            // Write GGUF header
            WriteHeader(writer, metadata.Count, tensors.Count);

            // Write metadata
            WriteMetadata(writer, metadata);

            // Write tensor info
            long tensorDataOffset = WriteTensorInfo(writer, tensors);

            // Align to 32 bytes for tensor data
            AlignTo(writer, 32);

            // Write tensor data
            WriteTensorData(writer, tensors);
        }

        private void WriteHeader(BinaryWriter writer, int metadataCount, int tensorCount)
        {
            writer.Write(GgufConstants.Magic);
            writer.Write(GgufConstants.Version);
            writer.Write((ulong)tensorCount);
            writer.Write((ulong)metadataCount);
        }

        private Dictionary<string, object> BuildMetadata()
        {
            var metadata = new Dictionary<string, object>
            {
                // General metadata
                ["general.architecture"] = "gpt2",
                ["general.name"] = _config.ModelName,
                ["general.author"] = "Prima",
                ["general.version"] = "1.0",
                ["general.description"] = "Prima GPT model exported to GGUF",
                ["general.file_type"] = (uint)_quantizationType,

                // Model architecture
                ["gpt2.context_length"] = (uint)_config.ContextSize,
                ["gpt2.embedding_length"] = (uint)_config.EmbeddingDimension,
                ["gpt2.block_count"] = (uint)_config.NumberOfLayers,
                ["gpt2.feed_forward_length"] = (uint)_config.FeedForwardDimension,
                ["gpt2.attention.head_count"] = (uint)_config.NumberOfHeads,
                ["gpt2.attention.head_count_kv"] = (uint)_config.NumberOfHeads,
                ["gpt2.attention.layer_norm_epsilon"] = 1e-5f,
                ["gpt2.vocab_size"] = (uint)_config.VocabularySize,

                // Tokenizer metadata for byte-level tokenizer
                ["tokenizer.ggml.model"] = "gpt2",
                ["tokenizer.ggml.bos_token_id"] = (uint)1,
                ["tokenizer.ggml.eos_token_id"] = (uint)2,
                ["tokenizer.ggml.padding_token_id"] = (uint)0
            };

            return metadata;
        }

        private void WriteMetadata(BinaryWriter writer, Dictionary<string, object> metadata)
        {
            foreach (var (key, value) in metadata)
            {
                WriteString(writer, key);
                WriteMetadataValue(writer, value);
            }
        }

        private void WriteMetadataValue(BinaryWriter writer, object value)
        {
            switch (value)
            {
                case uint u:
                    writer.Write((uint)GgufConstants.MetadataValueType.Uint32);
                    writer.Write(u);
                    break;
                case int i:
                    writer.Write((uint)GgufConstants.MetadataValueType.Int32);
                    writer.Write(i);
                    break;
                case float f:
                    writer.Write((uint)GgufConstants.MetadataValueType.Float32);
                    writer.Write(f);
                    break;
                case string s:
                    writer.Write((uint)GgufConstants.MetadataValueType.String);
                    WriteString(writer, s);
                    break;
                case bool b:
                    writer.Write((uint)GgufConstants.MetadataValueType.Bool);
                    writer.Write(b ? (byte)1 : (byte)0);
                    break;
                default:
                    throw new NotSupportedException($"Metadata type not supported: {value.GetType()}");
            }
        }

        private void WriteString(BinaryWriter writer, string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            writer.Write((ulong)bytes.Length);
            writer.Write(bytes);
        }

        private List<GgufTensor> CollectTensors()
        {
            var tensors = new List<GgufTensor>();

            foreach (var (name, param) in _model.named_parameters())
            {
                var ggufName = ConvertTensorName(name);
                var tensor = param.cpu().to(ScalarType.Float32);

                tensors.Add(new GgufTensor
                {
                    Name = ggufName,
                    OriginalName = name,
                    Dimensions = tensor.shape.ToArray(),
                    Type = _quantizationType,
                    Data = ExtractTensorData(tensor)
                });

                tensor.Dispose();
            }

            return tensors;
        }

        /// <summary>
        /// Converts TorchSharp parameter names to GGUF convention.
        /// </summary>
        public static string ConvertTensorName(string torchName)
        {
            // Convert TorchSharp parameter names to GGUF/llama.cpp convention
            var name = torchName
                .Replace("_tokenEmbedding", "token_embd")
                .Replace("_positionEmbedding", "position_embd")
                .Replace("_blocks.", "blk.")
                .Replace("._attention._queryProjection", ".attn_q")
                .Replace("._attention._keyProjection", ".attn_k")
                .Replace("._attention._valueProjection", ".attn_v")
                .Replace("._attention._outputProjection", ".attn_output")
                .Replace("._feedForward._linear1", ".ffn_up")
                .Replace("._feedForward._linear2", ".ffn_down")
                .Replace("._layerNorm1", ".attn_norm")
                .Replace("._layerNorm2", ".ffn_norm")
                .Replace("_layerNorm", "output_norm")
                .Replace("_outputProjection", "output");

            return name;
        }

        private byte[] ExtractTensorData(Tensor tensor)
        {
            var floatData = new float[tensor.numel()];
            tensor.data<float>().CopyTo(floatData, 0);

            return _quantizationType switch
            {
                GgufConstants.GgmlType.F32 => ConvertToF32(floatData),
                GgufConstants.GgmlType.F16 => ConvertToF16(floatData),
                GgufConstants.GgmlType.Q8_0 => QuantizeQ8_0(floatData),
                GgufConstants.GgmlType.Q4_0 => QuantizeQ4_0(floatData),
                _ => throw new NotSupportedException($"Quantization type not implemented: {_quantizationType}")
            };
        }

        private static byte[] ConvertToF32(float[] data)
        {
            var bytes = new byte[data.Length * 4];
            Buffer.BlockCopy(data, 0, bytes, 0, bytes.Length);
            return bytes;
        }

        private static byte[] ConvertToF16(float[] data)
        {
            var bytes = new byte[data.Length * 2];
            for (int i = 0; i < data.Length; i++)
            {
                var half = (Half)data[i];
                var halfBytes = BitConverter.GetBytes(half);
                bytes[i * 2] = halfBytes[0];
                bytes[i * 2 + 1] = halfBytes[1];
            }
            return bytes;
        }

        /// <summary>
        /// Quantizes float array to Q8_0 format.
        /// Q8_0: 8-bit quantization with block size 32.
        /// Each block: 4 bytes scale + 32 int8 values = 36 bytes per 32 floats.
        /// </summary>
        public static byte[] QuantizeQ8_0(float[] data)
        {
            const int blockSize = 32;
            int numBlocks = (data.Length + blockSize - 1) / blockSize;
            var result = new byte[numBlocks * (4 + blockSize)];

            for (int block = 0; block < numBlocks; block++)
            {
                int start = block * blockSize;
                int end = Math.Min(start + blockSize, data.Length);

                // Find max absolute value for scale
                float maxAbs = 0;
                for (int i = start; i < end; i++)
                {
                    maxAbs = Math.Max(maxAbs, Math.Abs(data[i]));
                }

                float scale = maxAbs / 127f;
                float invScale = scale > 0 ? 1f / scale : 0;

                // Write scale as float32
                int offset = block * (4 + blockSize);
                var scaleBytes = BitConverter.GetBytes(scale);
                Array.Copy(scaleBytes, 0, result, offset, 4);

                // Write quantized values
                for (int i = 0; i < blockSize; i++)
                {
                    int idx = start + i;
                    sbyte quantized = idx < end
                        ? (sbyte)Math.Clamp(Math.Round(data[idx] * invScale), -128, 127)
                        : (sbyte)0;
                    result[offset + 4 + i] = (byte)quantized;
                }
            }

            return result;
        }

        /// <summary>
        /// Dequantizes Q8_0 data back to float array.
        /// Used for testing quantization accuracy.
        /// </summary>
        public static float[] DequantizeQ8_0(byte[] data, int originalLength)
        {
            const int blockSize = 32;
            const int bytesPerBlock = 4 + blockSize;
            int numBlocks = data.Length / bytesPerBlock;
            var result = new float[originalLength];

            for (int block = 0; block < numBlocks; block++)
            {
                int offset = block * bytesPerBlock;
                float scale = BitConverter.ToSingle(data, offset);

                int start = block * blockSize;
                int end = Math.Min(start + blockSize, originalLength);

                for (int i = start; i < end; i++)
                {
                    sbyte quantized = (sbyte)data[offset + 4 + (i - start)];
                    result[i] = quantized * scale;
                }
            }

            return result;
        }

        /// <summary>
        /// Quantizes float array to Q4_0 format.
        /// Q4_0: 4-bit quantization with block size 32.
        /// Each block: 2 bytes scale (float16) + 16 bytes data (32 x 4-bit) = 18 bytes per 32 floats.
        /// </summary>
        public static byte[] QuantizeQ4_0(float[] data)
        {
            const int blockSize = 32;
            int numBlocks = (data.Length + blockSize - 1) / blockSize;
            var result = new byte[numBlocks * 18]; // 2 bytes scale + 16 bytes data

            for (int block = 0; block < numBlocks; block++)
            {
                int start = block * blockSize;
                int end = Math.Min(start + blockSize, data.Length);

                // Find max absolute value for scale
                float maxAbs = 0;
                for (int i = start; i < end; i++)
                {
                    maxAbs = Math.Max(maxAbs, Math.Abs(data[i]));
                }

                float scale = maxAbs / 7f; // 4-bit signed: -8 to 7
                float invScale = scale > 0 ? 1f / scale : 0;

                // Write scale as float16
                int offset = block * 18;
                var half = (Half)scale;
                var scaleBytes = BitConverter.GetBytes(half);
                result[offset] = scaleBytes[0];
                result[offset + 1] = scaleBytes[1];

                // Write quantized values (2 per byte)
                for (int i = 0; i < blockSize / 2; i++)
                {
                    int idx1 = start + i * 2;
                    int idx2 = start + i * 2 + 1;

                    int q1 = idx1 < end
                        ? (int)Math.Clamp(Math.Round(data[idx1] * invScale), -8, 7) + 8
                        : 8;
                    int q2 = idx2 < end
                        ? (int)Math.Clamp(Math.Round(data[idx2] * invScale), -8, 7) + 8
                        : 8;

                    result[offset + 2 + i] = (byte)((q2 << 4) | q1);
                }
            }

            return result;
        }

        /// <summary>
        /// Dequantizes Q4_0 data back to float array.
        /// Used for testing quantization accuracy.
        /// </summary>
        public static float[] DequantizeQ4_0(byte[] data, int originalLength)
        {
            const int blockSize = 32;
            const int bytesPerBlock = 18;
            int numBlocks = data.Length / bytesPerBlock;
            var result = new float[originalLength];

            for (int block = 0; block < numBlocks; block++)
            {
                int offset = block * bytesPerBlock;
                var half = BitConverter.ToHalf(data, offset);
                float scale = (float)half;

                int start = block * blockSize;
                int end = Math.Min(start + blockSize, originalLength);

                for (int i = 0; i < (end - start) / 2; i++)
                {
                    byte packed = data[offset + 2 + i];
                    int q1 = (packed & 0x0F) - 8;
                    int q2 = ((packed >> 4) & 0x0F) - 8;

                    int idx1 = start + i * 2;
                    int idx2 = start + i * 2 + 1;

                    if (idx1 < end) result[idx1] = q1 * scale;
                    if (idx2 < end) result[idx2] = q2 * scale;
                }
            }

            return result;
        }

        private long WriteTensorInfo(BinaryWriter writer, List<GgufTensor> tensors)
        {
            ulong dataOffset = 0;

            foreach (var tensor in tensors)
            {
                WriteString(writer, tensor.Name);
                writer.Write((uint)tensor.Dimensions.Length);

                foreach (var dim in tensor.Dimensions)
                {
                    writer.Write((ulong)dim);
                }

                writer.Write((uint)tensor.Type);
                writer.Write(dataOffset);

                dataOffset += (ulong)tensor.Data.Length;
            }

            return (long)dataOffset;
        }

        private void WriteTensorData(BinaryWriter writer, List<GgufTensor> tensors)
        {
            foreach (var tensor in tensors)
            {
                writer.Write(tensor.Data);
            }
        }

        private static void AlignTo(BinaryWriter writer, int alignment)
        {
            long pos = writer.BaseStream.Position;
            long padding = (alignment - (pos % alignment)) % alignment;
            for (int i = 0; i < padding; i++)
            {
                writer.Write((byte)0);
            }
        }

        private class GgufTensor
        {
            public string Name { get; set; } = "";
            public string OriginalName { get; set; } = "";
            public long[] Dimensions { get; set; } = Array.Empty<long>();
            public GgufConstants.GgmlType Type { get; set; }
            public byte[] Data { get; set; } = Array.Empty<byte>();
        }
    }
}
