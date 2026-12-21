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
    /// Exports Prima transformer models to GGUF (version 3) using llama.cpp's <c>gpt2</c> architecture,
    /// so the file can be loaded by llama.cpp and other GGUF runtimes.
    /// </summary>
    /// <remarks>
    /// Layout follows llama.cpp (src/models/gpt2.cpp, convert_hf_to_gguf.py): Q/K/V are fused into
    /// <c>blk.N.attn_qkv</c>, tensor dimensions are written innermost-first (a torch [out, in] weight
    /// is GGUF [in, out]), 1-D tensors (norms, biases) and the position embedding stay F32 in
    /// quantized files, and every tensor's data offset is aligned to <c>general.alignment</c> (32).
    /// llama.cpp's gpt2 graph uses the tanh approximation of GELU, while Prima trains with the exact
    /// (erf) GELU; the resulting logit difference is small but not zero.
    /// </remarks>
    public class GgufExporter
    {
        /// <summary>Tensor data alignment in bytes (GGUF default, written as general.alignment).</summary>
        public const int Alignment = 32;

        private const float LayerNormEpsilon = 1e-5f;

        private readonly ModelConfiguration _config;
        private readonly TransformerModel _model;
        private readonly GgufConstants.GgmlType _quantizationType;
        private readonly ITokenizer? _tokenizer;

        /// <summary>
        /// Initializes a new instance of the GgufExporter class.
        /// </summary>
        /// <param name="model">The transformer model to export.</param>
        /// <param name="config">The model configuration.</param>
        /// <param name="quantizationType">The storage type for the 2-D weight matrices: F32, F16, Q8_0 or Q4_0.</param>
        /// <param name="tokenizer">The tokenizer the model was trained with. When null it is recreated from <paramref name="config"/> if possible.</param>
        public GgufExporter(
            TransformerModel model,
            ModelConfiguration config,
            GgufConstants.GgmlType quantizationType = GgufConstants.GgmlType.F16,
            ITokenizer? tokenizer = null)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _config = config ?? throw new ArgumentNullException(nameof(config));

            if (quantizationType != GgufConstants.GgmlType.F32
                && quantizationType != GgufConstants.GgmlType.F16
                && quantizationType != GgufConstants.GgmlType.Q8_0
                && quantizationType != GgufConstants.GgmlType.Q4_0)
            {
                throw new NotSupportedException(
                    $"GGUF export supports F32, F16, Q8_0 and Q4_0; {quantizationType} is not implemented.");
            }

            _quantizationType = quantizationType;
            _tokenizer = tokenizer;
        }

        /// <summary>
        /// Exports the model to a GGUF file.
        /// </summary>
        /// <param name="outputPath">The output file path.</param>
        /// <exception cref="NotSupportedException">The model's tokenizer cannot be represented in llama.cpp.</exception>
        public void Export(string outputPath)
        {
            if (string.IsNullOrEmpty(outputPath))
            {
                throw new ArgumentNullException(nameof(outputPath));
            }

            // Build everything first so an unsupported tokenizer fails before a file is created.
            ITokenizer tokenizer = ExportTokenizer.Resolve(_tokenizer, _config);
            if (tokenizer.VocabularySize != _config.VocabularySize)
            {
                throw new InvalidOperationException(
                    $"Tokenizer vocabulary ({tokenizer.VocabularySize}) does not match the model vocabulary ({_config.VocabularySize}).");
            }

            GgufVocabulary vocabulary = ExportTokenizer.ToGgufVocabulary(tokenizer);
            List<GgufTensor> tensors = CollectTensors();
            List<(string Key, object Value)> metadata = BuildMetadata(vocabulary);

            string? directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            using FileStream stream = new FileStream(outputPath, FileMode.Create, FileAccess.Write);
            using BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8);

            writer.Write(GgufConstants.Magic);
            writer.Write(GgufConstants.Version);
            writer.Write((ulong)tensors.Count);
            writer.Write((ulong)metadata.Count);

            foreach ((string key, object value) in metadata)
            {
                WriteString(writer, key);
                WriteMetadataValue(writer, value);
            }

            ulong offset = 0;
            foreach (GgufTensor tensor in tensors)
            {
                WriteString(writer, tensor.Name);
                writer.Write((uint)tensor.Dimensions.Length);
                foreach (long dim in tensor.Dimensions)
                {
                    writer.Write((ulong)dim);
                }

                writer.Write((uint)tensor.Type);
                writer.Write(offset);
                offset += (ulong)AlignUp(tensor.Data.Length, Alignment);
            }

            Pad(writer, Alignment);
            foreach (GgufTensor tensor in tensors)
            {
                writer.Write(tensor.Data);
                Pad(writer, Alignment);
            }
        }

        /// <summary>
        /// Maps a TorchSharp parameter name to the llama.cpp gpt2 tensor it is stored in.
        /// Query, key and value projections all map to the fused <c>attn_qkv</c> tensor.
        /// </summary>
        public static string ConvertTensorName(string torchName)
        {
            return torchName
                .Replace("_tokenEmbedding", "token_embd")
                .Replace("_positionEmbedding", "position_embd")
                .Replace("_blocks.", "blk.")
                .Replace("._attention._queryProjection", ".attn_qkv")
                .Replace("._attention._keyProjection", ".attn_qkv")
                .Replace("._attention._valueProjection", ".attn_qkv")
                .Replace("._attention._outputProjection", ".attn_output")
                .Replace("._feedForward._linear1", ".ffn_up")
                .Replace("._feedForward._linear2", ".ffn_down")
                .Replace("._layerNorm1", ".attn_norm")
                .Replace("._layerNorm2", ".ffn_norm")
                .Replace("_layerNorm", "output_norm")
                .Replace("_outputProjection", "output");
        }

        /// <summary>
        /// Gets the llama.cpp file type (general.file_type, enum llama_ftype) for a storage type.
        /// Note this differs from the ggml tensor type id for quantized types (Q8_0 is ftype 7, type 8).
        /// </summary>
        public static uint GetFileType(GgufConstants.GgmlType type)
        {
            return type switch
            {
                GgufConstants.GgmlType.F32 => 0,
                GgufConstants.GgmlType.F16 => 1,
                GgufConstants.GgmlType.Q4_0 => 2,
                GgufConstants.GgmlType.Q8_0 => 7,
                _ => throw new NotSupportedException($"No llama.cpp file type for {type}.")
            };
        }

        /// <summary>
        /// Quantizes floats to ggml Q8_0: blocks of 32 values stored as an fp16 scale followed by 32 int8 values (34 bytes).
        /// Matches ggml's quantize_row_q8_0_ref. A partial final block is zero-padded.
        /// </summary>
        public static byte[] QuantizeQ8_0(float[] data)
        {
            const int blockSize = GgufConstants.QK8_0;
            const int bytesPerBlock = GgufConstants.BlockQ8_0Bytes;
            int numBlocks = (data.Length + blockSize - 1) / blockSize;
            byte[] result = new byte[numBlocks * bytesPerBlock];
            Span<float> block = stackalloc float[blockSize];

            for (int b = 0; b < numBlocks; b++)
            {
                LoadBlock(data, b * blockSize, block);

                float amax = 0f;
                for (int j = 0; j < blockSize; j++)
                {
                    amax = MathF.Max(amax, MathF.Abs(block[j]));
                }

                float d = amax / 127f;
                float id = d != 0f ? 1f / d : 0f;

                int offset = b * bytesPerBlock;
                WriteHalf(result, offset, d);
                for (int j = 0; j < blockSize; j++)
                {
                    result[offset + 2 + j] = (byte)(sbyte)MathF.Round(block[j] * id, MidpointRounding.AwayFromZero);
                }
            }

            return result;
        }

        /// <summary>
        /// Dequantizes ggml Q8_0 data (34-byte blocks).
        /// </summary>
        public static float[] DequantizeQ8_0(byte[] data, int originalLength)
        {
            const int blockSize = GgufConstants.QK8_0;
            const int bytesPerBlock = GgufConstants.BlockQ8_0Bytes;
            float[] result = new float[originalLength];

            for (int i = 0; i < originalLength; i++)
            {
                int offset = (i / blockSize) * bytesPerBlock;
                float d = (float)BitConverter.ToHalf(data, offset);
                result[i] = (sbyte)data[offset + 2 + (i % blockSize)] * d;
            }

            return result;
        }

        /// <summary>
        /// Quantizes floats to ggml Q4_0: blocks of 32 values stored as an fp16 scale followed by 16 bytes (18 bytes).
        /// Byte j holds value j in its low nibble and value j+16 in its high nibble, each offset by 8.
        /// Matches ggml's quantize_row_q4_0_ref. A partial final block is zero-padded.
        /// </summary>
        public static byte[] QuantizeQ4_0(float[] data)
        {
            const int blockSize = GgufConstants.QK4_0;
            const int bytesPerBlock = GgufConstants.BlockQ4_0Bytes;
            int numBlocks = (data.Length + blockSize - 1) / blockSize;
            byte[] result = new byte[numBlocks * bytesPerBlock];
            Span<float> block = stackalloc float[blockSize];

            for (int b = 0; b < numBlocks; b++)
            {
                LoadBlock(data, b * blockSize, block);

                float amax = 0f;
                float max = 0f;
                for (int j = 0; j < blockSize; j++)
                {
                    float v = block[j];
                    if (amax < MathF.Abs(v))
                    {
                        amax = MathF.Abs(v);
                        max = v;
                    }
                }

                float d = max / -8f;
                float id = d != 0f ? 1f / d : 0f;

                int offset = b * bytesPerBlock;
                WriteHalf(result, offset, d);
                for (int j = 0; j < blockSize / 2; j++)
                {
                    int q0 = Math.Min(15, (int)(block[j] * id + 8.5f));
                    int q1 = Math.Min(15, (int)(block[j + blockSize / 2] * id + 8.5f));
                    result[offset + 2 + j] = (byte)(q0 | (q1 << 4));
                }
            }

            return result;
        }

        /// <summary>
        /// Dequantizes ggml Q4_0 data (18-byte blocks).
        /// </summary>
        public static float[] DequantizeQ4_0(byte[] data, int originalLength)
        {
            const int blockSize = GgufConstants.QK4_0;
            const int bytesPerBlock = GgufConstants.BlockQ4_0Bytes;
            float[] result = new float[originalLength];

            for (int i = 0; i < originalLength; i++)
            {
                int offset = (i / blockSize) * bytesPerBlock;
                float d = (float)BitConverter.ToHalf(data, offset);
                int j = i % blockSize;
                byte packed = data[offset + 2 + (j % (blockSize / 2))];
                int q = j < blockSize / 2 ? packed & 0x0F : packed >> 4;
                result[i] = (q - 8) * d;
            }

            return result;
        }

        private List<(string Key, object Value)> BuildMetadata(GgufVocabulary vocabulary)
        {
            List<(string Key, object Value)> metadata = new List<(string Key, object Value)>
            {
                ("general.architecture", "gpt2"),
                ("general.name", string.IsNullOrWhiteSpace(_config.ModelName) ? "PrimaGPT" : _config.ModelName),
                ("general.description", "Prima GPT model exported to GGUF"),
                ("general.file_type", GetFileType(_quantizationType)),
                ("general.alignment", (uint)Alignment),
            };

            if (_quantizationType == GgufConstants.GgmlType.Q8_0 || _quantizationType == GgufConstants.GgmlType.Q4_0)
            {
                metadata.Add(("general.quantization_version", (uint)2));
            }

            metadata.Add(("gpt2.context_length", (uint)_config.ContextSize));
            metadata.Add(("gpt2.embedding_length", (uint)_config.EmbeddingDimension));
            metadata.Add(("gpt2.block_count", (uint)_config.NumberOfLayers));
            metadata.Add(("gpt2.feed_forward_length", (uint)_config.FeedForwardDimension));
            metadata.Add(("gpt2.attention.head_count", (uint)_config.NumberOfHeads));
            metadata.Add(("gpt2.attention.head_count_kv", (uint)_config.NumberOfHeads));
            metadata.Add(("gpt2.attention.layer_norm_epsilon", LayerNormEpsilon));
            metadata.Add(("gpt2.vocab_size", (uint)_config.VocabularySize));

            metadata.Add(("tokenizer.ggml.model", "gpt2"));
            metadata.Add(("tokenizer.ggml.pre", "gpt-2"));
            metadata.Add(("tokenizer.ggml.tokens", vocabulary.Tokens.ToArray()));
            metadata.Add(("tokenizer.ggml.token_type", vocabulary.TokenTypes.ToArray()));
            metadata.Add(("tokenizer.ggml.merges", vocabulary.Merges.ToArray()));
            metadata.Add(("tokenizer.ggml.bos_token_id", (uint)vocabulary.BosTokenId));
            metadata.Add(("tokenizer.ggml.eos_token_id", (uint)vocabulary.EosTokenId));
            metadata.Add(("tokenizer.ggml.padding_token_id", (uint)vocabulary.PadTokenId));
            if (vocabulary.UnknownTokenId.HasValue)
            {
                metadata.Add(("tokenizer.ggml.unknown_token_id", (uint)vocabulary.UnknownTokenId.Value));
            }

            // Prima generates from the raw prompt without BOS/EOS and decodes text verbatim.
            metadata.Add(("tokenizer.ggml.add_bos_token", false));
            metadata.Add(("tokenizer.ggml.add_eos_token", false));
            metadata.Add(("tokenizer.ggml.clean_spaces", false));

            return metadata;
        }

        private List<GgufTensor> CollectTensors()
        {
            Dictionary<string, (float[] Data, long[] Shape)> parameters = new Dictionary<string, (float[] Data, long[] Shape)>();
            _model.eval();
            foreach ((string name, TorchSharp.Modules.Parameter param) in _model.named_parameters())
            {
                using DisposeScope scope = NewDisposeScope(); // Keeps the tensors in between alive while libtorch reads them
                using Tensor cpu = param.detach().cpu().to(ScalarType.Float32).contiguous();
                float[] data = new float[cpu.numel()];
                cpu.data<float>().CopyTo(data, 0);
                parameters[name] = (data, cpu.shape.ToArray());
            }

            if (parameters.ContainsKey("_outputProjection.bias"))
            {
                throw new NotSupportedException("Output projection bias is not supported by the GGUF exporter.");
            }

            GgufConstants.GgmlType matrixType = _quantizationType;
            GgufConstants.GgmlType positionType = _quantizationType == GgufConstants.GgmlType.F16
                ? GgufConstants.GgmlType.F16
                : GgufConstants.GgmlType.F32;

            // Like llama.cpp's Q4_0 mixes, keep the output projection at higher precision.
            GgufConstants.GgmlType outputType = _quantizationType == GgufConstants.GgmlType.Q4_0
                ? GgufConstants.GgmlType.Q8_0
                : _quantizationType;

            List<GgufTensor> tensors = new List<GgufTensor>
            {
                MakeTensor("token_embd.weight", Get(parameters, "_tokenEmbedding.weight"), matrixType),
                MakeTensor("position_embd.weight", Get(parameters, "_positionEmbedding.weight"), positionType),
            };

            for (int layer = 0; layer < _config.NumberOfLayers; layer++)
            {
                string t = $"_blocks.{layer}.";
                string g = $"blk.{layer}.";

                tensors.Add(MakeTensor(g + "attn_norm.weight", Get(parameters, t + "_layerNorm1.weight"), GgufConstants.GgmlType.F32));
                tensors.Add(MakeTensor(g + "attn_norm.bias", Get(parameters, t + "_layerNorm1.bias"), GgufConstants.GgmlType.F32));

                tensors.Add(MakeTensor(g + "attn_qkv.weight", Concat(
                    Get(parameters, t + "_attention._queryProjection.weight"),
                    Get(parameters, t + "_attention._keyProjection.weight"),
                    Get(parameters, t + "_attention._valueProjection.weight")), matrixType));
                tensors.Add(MakeTensor(g + "attn_qkv.bias", Concat(
                    Get(parameters, t + "_attention._queryProjection.bias"),
                    Get(parameters, t + "_attention._keyProjection.bias"),
                    Get(parameters, t + "_attention._valueProjection.bias")), GgufConstants.GgmlType.F32));

                tensors.Add(MakeTensor(g + "attn_output.weight", Get(parameters, t + "_attention._outputProjection.weight"), matrixType));
                tensors.Add(MakeTensor(g + "attn_output.bias", Get(parameters, t + "_attention._outputProjection.bias"), GgufConstants.GgmlType.F32));

                tensors.Add(MakeTensor(g + "ffn_norm.weight", Get(parameters, t + "_layerNorm2.weight"), GgufConstants.GgmlType.F32));
                tensors.Add(MakeTensor(g + "ffn_norm.bias", Get(parameters, t + "_layerNorm2.bias"), GgufConstants.GgmlType.F32));

                tensors.Add(MakeTensor(g + "ffn_up.weight", Get(parameters, t + "_feedForward._linear1.weight"), matrixType));
                tensors.Add(MakeTensor(g + "ffn_up.bias", Get(parameters, t + "_feedForward._linear1.bias"), GgufConstants.GgmlType.F32));
                tensors.Add(MakeTensor(g + "ffn_down.weight", Get(parameters, t + "_feedForward._linear2.weight"), matrixType));
                tensors.Add(MakeTensor(g + "ffn_down.bias", Get(parameters, t + "_feedForward._linear2.bias"), GgufConstants.GgmlType.F32));
            }

            tensors.Add(MakeTensor("output_norm.weight", Get(parameters, "_layerNorm.weight"), GgufConstants.GgmlType.F32));
            tensors.Add(MakeTensor("output_norm.bias", Get(parameters, "_layerNorm.bias"), GgufConstants.GgmlType.F32));
            tensors.Add(MakeTensor("output.weight", Get(parameters, "_outputProjection.weight"), outputType));

            return tensors;
        }

        private static (float[] Data, long[] Shape) Get(Dictionary<string, (float[] Data, long[] Shape)> parameters, string name)
        {
            if (!parameters.TryGetValue(name, out (float[] Data, long[] Shape) value))
            {
                throw new InvalidOperationException($"Model parameter '{name}' was not found; the model layout is not supported by the GGUF exporter.");
            }

            return value;
        }

        /// <summary>
        /// Concatenates tensors along the outermost torch dimension (rows of [out, in] weights, or 1-D biases).
        /// </summary>
        private static (float[] Data, long[] Shape) Concat(params (float[] Data, long[] Shape)[] parts)
        {
            float[] data = parts.SelectMany(p => p.Data).ToArray();
            long[] shape = (long[])parts[0].Shape.Clone();
            shape[0] = parts.Sum(p => p.Shape[0]);
            return (data, shape);
        }

        private static GgufTensor MakeTensor(string name, (float[] Data, long[] Shape) source, GgufConstants.GgmlType type)
        {
            // GGUF lists dimensions innermost first: torch [rows, cols] becomes ne = [cols, rows].
            long[] dims = source.Shape.Reverse().ToArray();

            if ((type == GgufConstants.GgmlType.Q8_0 || type == GgufConstants.GgmlType.Q4_0)
                && (dims.Length < 2 || dims[0] % GgufConstants.GetBlockSize(type) != 0))
            {
                // Quantized rows must be a whole number of 32-value blocks; llama.cpp falls back the same way.
                type = GgufConstants.GgmlType.F16;
            }

            byte[] data = type switch
            {
                GgufConstants.GgmlType.F32 => ToF32(source.Data),
                GgufConstants.GgmlType.F16 => ToF16(source.Data),
                GgufConstants.GgmlType.Q8_0 => QuantizeQ8_0(source.Data),
                GgufConstants.GgmlType.Q4_0 => QuantizeQ4_0(source.Data),
                _ => throw new NotSupportedException($"Tensor type not implemented: {type}")
            };

            return new GgufTensor { Name = name, Dimensions = dims, Type = type, Data = data };
        }

        private static byte[] ToF32(float[] data)
        {
            byte[] bytes = new byte[data.Length * 4];
            Buffer.BlockCopy(data, 0, bytes, 0, bytes.Length);
            return bytes;
        }

        private static byte[] ToF16(float[] data)
        {
            byte[] bytes = new byte[data.Length * 2];
            for (int i = 0; i < data.Length; i++)
            {
                WriteHalf(bytes, i * 2, data[i]);
            }

            return bytes;
        }

        private static void WriteHalf(byte[] destination, int offset, float value)
        {
            BitConverter.TryWriteBytes(destination.AsSpan(offset, 2), (Half)value);
        }

        private static void LoadBlock(float[] data, int start, Span<float> block)
        {
            block.Clear();
            int count = Math.Min(block.Length, data.Length - start);
            data.AsSpan(start, count).CopyTo(block);
        }

        private static long AlignUp(long value, int alignment)
        {
            return (value + alignment - 1) / alignment * alignment;
        }

        private static void Pad(BinaryWriter writer, int alignment)
        {
            long position = writer.BaseStream.Position;
            long padding = AlignUp(position, alignment) - position;
            for (long i = 0; i < padding; i++)
            {
                writer.Write((byte)0);
            }
        }

        private static void WriteString(BinaryWriter writer, string value)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            writer.Write((ulong)bytes.Length);
            writer.Write(bytes);
        }

        private static void WriteMetadataValue(BinaryWriter writer, object value)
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
                case bool b:
                    writer.Write((uint)GgufConstants.MetadataValueType.Bool);
                    writer.Write(b ? (byte)1 : (byte)0);
                    break;
                case string s:
                    writer.Write((uint)GgufConstants.MetadataValueType.String);
                    WriteString(writer, s);
                    break;
                case string[] strings:
                    writer.Write((uint)GgufConstants.MetadataValueType.Array);
                    writer.Write((uint)GgufConstants.MetadataValueType.String);
                    writer.Write((ulong)strings.Length);
                    foreach (string s in strings)
                    {
                        WriteString(writer, s);
                    }

                    break;
                case int[] ints:
                    writer.Write((uint)GgufConstants.MetadataValueType.Array);
                    writer.Write((uint)GgufConstants.MetadataValueType.Int32);
                    writer.Write((ulong)ints.Length);
                    foreach (int i in ints)
                    {
                        writer.Write(i);
                    }

                    break;
                default:
                    throw new NotSupportedException($"Metadata type not supported: {value.GetType()}");
            }
        }

        private sealed class GgufTensor
        {
            public string Name { get; set; } = string.Empty;

            public long[] Dimensions { get; set; } = Array.Empty<long>();

            public GgufConstants.GgmlType Type { get; set; }

            public byte[] Data { get; set; } = Array.Empty<byte>();
        }
    }
}
