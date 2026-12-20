# Model Export: Converting Prima Models to ONNX and GGUF

> [!NOTE]
> **Historical design document.** This is the original implementation plan for Prima's model export, written before the code existed. It is kept for contributors and is **not** a description of current behavior: the shipped exporters differ in important ways (for example, there is no `--export-*` CLI flag; export runs from the desktop app or `LanguageModel.ExportToOnnx`/`ExportToGguf`, and the files load in ONNX Runtime and llama.cpp). For how export works today, see [Exporting Models](../../MODEL_EXPORT.md).


This document outlines the steps and code changes required to implement native model format conversion from Prima's TorchSharp binary format (`.bin`) to ONNX and GGUF formats.

---

## Table of Contents

1. [Current Model Format](#current-model-format)
2. [ONNX Export Implementation](#onnx-export-implementation)
3. [GGUF Export Implementation](#gguf-export-implementation)
4. [Required NuGet Packages](#required-nuget-packages)
5. [Code Changes Summary](#code-changes-summary)

---

## Current Model Format

Prima models are saved using TorchSharp's native serialization:

- **`model.bin`** - Model weights in TorchSharp/PyTorch format
- **`model.json`** - Metadata (configuration, tokenizer info, architecture)

### Model Architecture

```
TransformerModel
├── Token Embedding: [vocab_size, embedding_dim]
├── Position Embedding: [context_size, embedding_dim]
├── Dropout
├── TransformerBlocks (N layers)
│   ├── LayerNorm1
│   ├── MultiHeadAttention
│   │   ├── Query Projection [embed_dim, embed_dim]
│   │   ├── Key Projection [embed_dim, embed_dim]
│   │   ├── Value Projection [embed_dim, embed_dim]
│   │   └── Output Projection [embed_dim, embed_dim]
│   ├── LayerNorm2
│   └── FeedForward
│       ├── Linear1 [embed_dim, ff_dim]
│       ├── GELU
│       └── Linear2 [ff_dim, embed_dim]
├── Final LayerNorm
└── Output Projection [embed_dim, vocab_size]
```

---

## ONNX Export Implementation

### Overview

ONNX (Open Neural Network Exchange) is an open format for representing machine learning models. TorchSharp supports ONNX export through its tracing mechanism.

### Step 1: Add ONNX Export Method to LanguageModel

Create a new file `src/Prima.Core/Export/OnnxExporter.cs`:

```csharp
using System;
using System.IO;
using TorchSharp;
using static TorchSharp.torch;

namespace Prima.Core.Export
{
    public class OnnxExporter
    {
        /// <summary>
        /// Exports a Prima model to ONNX format.
        /// </summary>
        /// <param name="model">The TransformerModel to export</param>
        /// <param name="config">Model configuration</param>
        /// <param name="outputPath">Path for the output .onnx file</param>
        /// <param name="opsetVersion">ONNX opset version (default: 14)</param>
        public static void Export(
            TransformerModel model,
            ModelConfiguration config,
            string outputPath,
            int opsetVersion = 14)
        {
            // Ensure model is in evaluation mode
            model.eval();

            // Create dummy input for tracing
            // Shape: [batch_size, sequence_length]
            var dummyInput = torch.zeros(
                new long[] { 1, config.ContextSize },
                dtype: ScalarType.Int64,
                device: model.parameters().First().device);

            // Export using TorchSharp's ONNX export
            model.ExportToOnnx(
                outputPath,
                new[] { dummyInput },
                inputNames: new[] { "input_ids" },
                outputNames: new[] { "logits" },
                opsetVersion: opsetVersion,
                dynamicAxes: new Dictionary<string, Dictionary<long, string>>
                {
                    ["input_ids"] = new Dictionary<long, string>
                    {
                        [0] = "batch_size",
                        [1] = "sequence_length"
                    },
                    ["logits"] = new Dictionary<long, string>
                    {
                        [0] = "batch_size",
                        [1] = "sequence_length"
                    }
                });

            Console.WriteLine($"Model exported to ONNX: {outputPath}");
        }
    }
}
```

### Step 2: Alternative Manual ONNX Export (If TorchSharp Export Unavailable)

If TorchSharp's built-in ONNX export is not available or insufficient, implement manual tensor extraction:

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TorchSharp;
using static TorchSharp.torch;

namespace Prima.Core.Export
{
    public class ManualOnnxExporter
    {
        /// <summary>
        /// Extracts all model parameters as a dictionary for manual ONNX construction.
        /// </summary>
        public static Dictionary<string, float[]> ExtractParameters(TransformerModel model)
        {
            var parameters = new Dictionary<string, float[]>();

            foreach (var (name, param) in model.named_parameters())
            {
                // Move to CPU and convert to float array
                var cpuTensor = param.cpu().to(ScalarType.Float32);
                var data = new float[cpuTensor.numel()];
                cpuTensor.data<float>().CopyTo(data, 0);
                parameters[name] = data;
            }

            return parameters;
        }

        /// <summary>
        /// Exports parameters to a format that can be loaded by ONNX Runtime.
        /// Uses a simple binary format with parameter metadata.
        /// </summary>
        public static void ExportParametersForOnnx(
            TransformerModel model,
            ModelConfiguration config,
            string outputPath)
        {
            var parameters = ExtractParameters(model);

            using var stream = new FileStream(outputPath, FileMode.Create);
            using var writer = new BinaryWriter(stream);

            // Write header
            writer.Write("PRIMA_ONNX_PARAMS");
            writer.Write(1); // Version
            writer.Write(parameters.Count);

            // Write each parameter
            foreach (var (name, data) in parameters)
            {
                writer.Write(name);
                writer.Write(data.Length);
                foreach (var value in data)
                {
                    writer.Write(value);
                }
            }

            // Write configuration
            writer.Write(config.VocabularySize);
            writer.Write(config.EmbeddingDimension);
            writer.Write(config.NumberOfHeads);
            writer.Write(config.NumberOfLayers);
            writer.Write(config.FeedForwardDimension);
            writer.Write(config.ContextSize);
        }
    }
}
```

### Step 3: Build ONNX Graph Programmatically

For full control, build the ONNX graph using the ONNX C# API:

```csharp
using Google.Protobuf;
using Onnx;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Prima.Core.Export
{
    public class OnnxGraphBuilder
    {
        private readonly ModelConfiguration _config;
        private readonly Dictionary<string, float[]> _parameters;
        private readonly List<NodeProto> _nodes = new();
        private readonly List<TensorProto> _initializers = new();
        private readonly List<ValueInfoProto> _inputs = new();
        private readonly List<ValueInfoProto> _outputs = new();

        public OnnxGraphBuilder(ModelConfiguration config, Dictionary<string, float[]> parameters)
        {
            _config = config;
            _parameters = parameters;
        }

        public void Build(string outputPath)
        {
            // Define input
            _inputs.Add(MakeValueInfo("input_ids", TensorProto.Types.DataType.Int64,
                new[] { -1L, -1L })); // Dynamic batch and sequence

            // Build the transformer graph
            BuildTokenEmbedding();
            BuildPositionEmbedding();
            BuildTransformerBlocks();
            BuildOutputLayer();

            // Define output
            _outputs.Add(MakeValueInfo("logits", TensorProto.Types.DataType.Float,
                new[] { -1L, -1L, (long)_config.VocabularySize }));

            // Create graph
            var graph = new GraphProto
            {
                Name = "PrimaGPT"
            };
            graph.Node.AddRange(_nodes);
            graph.Initializer.AddRange(_initializers);
            graph.Input.AddRange(_inputs);
            graph.Output.AddRange(_outputs);

            // Create model
            var model = new ModelProto
            {
                IrVersion = 8,
                ProducerName = "Prima",
                ProducerVersion = "1.0",
                Graph = graph
            };
            model.OpsetImport.Add(new OperatorSetIdProto { Version = 14 });

            // Save
            using var stream = File.Create(outputPath);
            model.WriteTo(stream);
        }

        private void BuildTokenEmbedding()
        {
            // Add embedding weight as initializer
            AddInitializer("token_embedding.weight",
                new[] { _config.VocabularySize, _config.EmbeddingDimension },
                _parameters["_tokenEmbedding.weight"]);

            // Gather operation for embedding lookup
            _nodes.Add(MakeNode("Gather",
                new[] { "token_embedding.weight", "input_ids" },
                new[] { "token_embed" },
                "token_embedding_gather",
                new Dictionary<string, long> { ["axis"] = 0 }));
        }

        private void BuildPositionEmbedding()
        {
            // Add position embedding weight
            AddInitializer("position_embedding.weight",
                new[] { _config.ContextSize, _config.EmbeddingDimension },
                _parameters["_positionEmbedding.weight"]);

            // Generate position indices using Shape + Range
            _nodes.Add(MakeNode("Shape",
                new[] { "input_ids" },
                new[] { "input_shape" },
                "get_input_shape"));

            // Gather the sequence length (index 1)
            AddInitializer("one", new[] { 1 }, new float[] { 1 });
            _nodes.Add(MakeNode("Gather",
                new[] { "input_shape", "one_int" },
                new[] { "seq_len" },
                "get_seq_len"));

            // Create position indices [0, 1, 2, ..., seq_len-1]
            AddInitializer("zero", new[] { 1 }, new float[] { 0 });
            _nodes.Add(MakeNode("Range",
                new[] { "zero_int", "seq_len", "one_int" },
                new[] { "position_ids" },
                "create_positions"));

            // Gather position embeddings
            _nodes.Add(MakeNode("Gather",
                new[] { "position_embedding.weight", "position_ids" },
                new[] { "position_embed" },
                "position_embedding_gather",
                new Dictionary<string, long> { ["axis"] = 0 }));

            // Add token and position embeddings
            _nodes.Add(MakeNode("Add",
                new[] { "token_embed", "position_embed" },
                new[] { "combined_embed" },
                "add_embeddings"));
        }

        private void BuildTransformerBlocks()
        {
            string currentInput = "combined_embed";

            for (int i = 0; i < _config.NumberOfLayers; i++)
            {
                string blockOutput = $"block_{i}_output";
                BuildTransformerBlock(i, currentInput, blockOutput);
                currentInput = blockOutput;
            }
        }

        private void BuildTransformerBlock(int layerIndex, string input, string output)
        {
            string prefix = $"block_{layerIndex}";

            // Layer Norm 1
            BuildLayerNorm($"{prefix}_ln1", input, $"{prefix}_ln1_out",
                $"_blocks.{layerIndex}._layerNorm1");

            // Multi-Head Attention
            BuildMultiHeadAttention(layerIndex, $"{prefix}_ln1_out", $"{prefix}_attn_out");

            // Residual connection 1
            _nodes.Add(MakeNode("Add",
                new[] { input, $"{prefix}_attn_out" },
                new[] { $"{prefix}_res1" },
                $"{prefix}_residual1"));

            // Layer Norm 2
            BuildLayerNorm($"{prefix}_ln2", $"{prefix}_res1", $"{prefix}_ln2_out",
                $"_blocks.{layerIndex}._layerNorm2");

            // Feed Forward
            BuildFeedForward(layerIndex, $"{prefix}_ln2_out", $"{prefix}_ff_out");

            // Residual connection 2
            _nodes.Add(MakeNode("Add",
                new[] { $"{prefix}_res1", $"{prefix}_ff_out" },
                new[] { output },
                $"{prefix}_residual2"));
        }

        private void BuildLayerNorm(string name, string input, string output, string paramPrefix)
        {
            AddInitializer($"{name}.weight", new[] { _config.EmbeddingDimension },
                _parameters[$"{paramPrefix}.weight"]);
            AddInitializer($"{name}.bias", new[] { _config.EmbeddingDimension },
                _parameters[$"{paramPrefix}.bias"]);

            _nodes.Add(MakeNode("LayerNormalization",
                new[] { input, $"{name}.weight", $"{name}.bias" },
                new[] { output },
                name,
                new Dictionary<string, float> { ["epsilon"] = 1e-5f }));
        }

        private void BuildMultiHeadAttention(int layerIndex, string input, string output)
        {
            string prefix = $"block_{layerIndex}_attn";
            string paramPrefix = $"_blocks.{layerIndex}._attention";
            int headDim = _config.EmbeddingDimension / _config.NumberOfHeads;

            // Q, K, V projections
            BuildLinear($"{prefix}_q", input, $"{prefix}_q_out",
                $"{paramPrefix}._queryProjection", _config.EmbeddingDimension, _config.EmbeddingDimension);
            BuildLinear($"{prefix}_k", input, $"{prefix}_k_out",
                $"{paramPrefix}._keyProjection", _config.EmbeddingDimension, _config.EmbeddingDimension);
            BuildLinear($"{prefix}_v", input, $"{prefix}_v_out",
                $"{paramPrefix}._valueProjection", _config.EmbeddingDimension, _config.EmbeddingDimension);

            // Reshape for multi-head: [batch, seq, embed] -> [batch, seq, heads, head_dim]
            AddInitializer($"{prefix}_reshape_shape", new[] { 4 },
                new float[] { 0, 0, _config.NumberOfHeads, headDim });

            // Transpose to [batch, heads, seq, head_dim]
            // ... (additional reshape and transpose operations)

            // Scaled dot-product attention
            // Q @ K^T / sqrt(head_dim)
            // Apply causal mask
            // Softmax
            // Attention @ V

            // Output projection
            BuildLinear($"{prefix}_out", $"{prefix}_attn_result", output,
                $"{paramPrefix}._outputProjection", _config.EmbeddingDimension, _config.EmbeddingDimension);
        }

        private void BuildFeedForward(int layerIndex, string input, string output)
        {
            string prefix = $"block_{layerIndex}_ff";
            string paramPrefix = $"_blocks.{layerIndex}._feedForward";

            // Linear 1
            BuildLinear($"{prefix}_l1", input, $"{prefix}_l1_out",
                $"{paramPrefix}._linear1", _config.EmbeddingDimension, _config.FeedForwardDimension);

            // GELU activation
            _nodes.Add(MakeNode("Gelu",
                new[] { $"{prefix}_l1_out" },
                new[] { $"{prefix}_gelu_out" },
                $"{prefix}_gelu"));

            // Linear 2
            BuildLinear($"{prefix}_l2", $"{prefix}_gelu_out", output,
                $"{paramPrefix}._linear2", _config.FeedForwardDimension, _config.EmbeddingDimension);
        }

        private void BuildLinear(string name, string input, string output,
            string paramPrefix, int inFeatures, int outFeatures)
        {
            AddInitializer($"{name}.weight", new[] { outFeatures, inFeatures },
                _parameters[$"{paramPrefix}.weight"]);

            if (_parameters.TryGetValue($"{paramPrefix}.bias", out var bias))
            {
                AddInitializer($"{name}.bias", new[] { outFeatures }, bias);
                _nodes.Add(MakeNode("Gemm",
                    new[] { input, $"{name}.weight", $"{name}.bias" },
                    new[] { output },
                    name,
                    new Dictionary<string, long> { ["transB"] = 1 }));
            }
            else
            {
                _nodes.Add(MakeNode("MatMul",
                    new[] { input, $"{name}.weight_transposed" },
                    new[] { output },
                    name));
            }
        }

        private void BuildOutputLayer()
        {
            // Final layer norm
            BuildLayerNorm("final_ln", $"block_{_config.NumberOfLayers - 1}_output", "final_ln_out",
                "_layerNorm");

            // Output projection (no bias)
            AddInitializer("output_proj.weight",
                new[] { _config.VocabularySize, _config.EmbeddingDimension },
                _parameters["_outputProjection.weight"]);

            _nodes.Add(MakeNode("MatMul",
                new[] { "final_ln_out", "output_proj.weight_transposed" },
                new[] { "logits" },
                "output_projection"));
        }

        // Helper methods
        private void AddInitializer(string name, int[] dims, float[] data)
        {
            var tensor = new TensorProto
            {
                Name = name,
                DataType = (int)TensorProto.Types.DataType.Float
            };
            tensor.Dims.AddRange(dims.Select(d => (long)d));
            tensor.FloatData.AddRange(data);
            _initializers.Add(tensor);
        }

        private ValueInfoProto MakeValueInfo(string name, TensorProto.Types.DataType dataType, long[] dims)
        {
            var shape = new TensorShapeProto();
            foreach (var dim in dims)
            {
                shape.Dim.Add(new TensorShapeProto.Types.Dimension
                {
                    DimValue = dim >= 0 ? dim : 0,
                    DimParam = dim < 0 ? "dynamic" : null
                });
            }

            return new ValueInfoProto
            {
                Name = name,
                Type = new TypeProto
                {
                    TensorType = new TypeProto.Types.Tensor
                    {
                        ElemType = (int)dataType,
                        Shape = shape
                    }
                }
            };
        }

        private NodeProto MakeNode(string opType, string[] inputs, string[] outputs,
            string name, Dictionary<string, long>? intAttrs = null,
            Dictionary<string, float>? floatAttrs = null)
        {
            var node = new NodeProto
            {
                OpType = opType,
                Name = name
            };
            node.Input.AddRange(inputs);
            node.Output.AddRange(outputs);

            if (intAttrs != null)
            {
                foreach (var (attrName, value) in intAttrs)
                {
                    node.Attribute.Add(new AttributeProto
                    {
                        Name = attrName,
                        Type = AttributeProto.Types.AttributeType.Int,
                        I = value
                    });
                }
            }

            if (floatAttrs != null)
            {
                foreach (var (attrName, value) in floatAttrs)
                {
                    node.Attribute.Add(new AttributeProto
                    {
                        Name = attrName,
                        Type = AttributeProto.Types.AttributeType.Float,
                        F = value
                    });
                }
            }

            return node;
        }
    }
}
```

---

## GGUF Export Implementation

### Overview

GGUF (GPT-Generated Unified Format) is the format used by llama.cpp and related projects. It's optimized for CPU inference and supports various quantization schemes.

### Step 1: Create GGUF Writer

Create a new file `src/Prima.Core/Export/GgufExporter.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TorchSharp;
using static TorchSharp.torch;

namespace Prima.Core.Export
{
    /// <summary>
    /// GGUF file format constants and types.
    /// Based on llama.cpp GGUF specification.
    /// </summary>
    public static class GgufConstants
    {
        public const uint Magic = 0x46554747; // "GGUF" in little-endian
        public const uint Version = 3;

        public enum GgmlType : uint
        {
            F32 = 0,
            F16 = 1,
            Q4_0 = 2,
            Q4_1 = 3,
            Q5_0 = 6,
            Q5_1 = 7,
            Q8_0 = 8,
            Q8_1 = 9,
            Q2_K = 10,
            Q3_K = 11,
            Q4_K = 12,
            Q5_K = 13,
            Q6_K = 14,
            Q8_K = 15,
            I8 = 16,
            I16 = 17,
            I32 = 18,
            I64 = 19,
            F64 = 20,
            BF16 = 21
        }

        public enum MetadataValueType : uint
        {
            Uint8 = 0,
            Int8 = 1,
            Uint16 = 2,
            Int16 = 3,
            Uint32 = 4,
            Int32 = 5,
            Float32 = 6,
            Bool = 7,
            String = 8,
            Array = 9,
            Uint64 = 10,
            Int64 = 11,
            Float64 = 12
        }
    }

    public class GgufExporter
    {
        private readonly ModelConfiguration _config;
        private readonly TransformerModel _model;
        private readonly GgufConstants.GgmlType _quantizationType;

        public GgufExporter(
            TransformerModel model,
            ModelConfiguration config,
            GgufConstants.GgmlType quantizationType = GgufConstants.GgmlType.F16)
        {
            _model = model;
            _config = config;
            _quantizationType = quantizationType;
        }

        public void Export(string outputPath)
        {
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
            WriteTensorInfo(writer, tensors);

            // Align to 32 bytes for tensor data
            AlignTo(writer, 32);

            // Write tensor data
            WriteTensorData(writer, tensors);

            Console.WriteLine($"Model exported to GGUF: {outputPath}");
            Console.WriteLine($"  Tensors: {tensors.Count}");
            Console.WriteLine($"  Quantization: {_quantizationType}");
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
            return new Dictionary<string, object>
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

                // Tokenizer (for byte-level)
                ["tokenizer.ggml.model"] = "gpt2",
                ["tokenizer.ggml.bos_token_id"] = (uint)1,
                ["tokenizer.ggml.eos_token_id"] = (uint)2,
                ["tokenizer.ggml.padding_token_id"] = (uint)0,
            };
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
            }

            return tensors;
        }

        private string ConvertTensorName(string torchName)
        {
            // Convert TorchSharp parameter names to GGUF convention
            // Example mappings:
            // _tokenEmbedding.weight -> token_embd.weight
            // _positionEmbedding.weight -> position_embd.weight
            // _blocks.0._attention._queryProjection.weight -> blk.0.attn_q.weight
            // _blocks.0._feedForward._linear1.weight -> blk.0.ffn_up.weight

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

        private byte[] ConvertToF32(float[] data)
        {
            var bytes = new byte[data.Length * 4];
            Buffer.BlockCopy(data, 0, bytes, 0, bytes.Length);
            return bytes;
        }

        private byte[] ConvertToF16(float[] data)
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

        private byte[] QuantizeQ8_0(float[] data)
        {
            // Q8_0: 8-bit quantization with block size 32
            // Each block: 1 float scale + 32 int8 values = 36 bytes per 32 floats
            const int blockSize = 32;
            int numBlocks = (data.Length + blockSize - 1) / blockSize;
            var result = new byte[numBlocks * (4 + blockSize)]; // 4 bytes scale + 32 bytes data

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

                // Write scale
                var scaleBytes = BitConverter.GetBytes(scale);
                int offset = block * (4 + blockSize);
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

        private byte[] QuantizeQ4_0(float[] data)
        {
            // Q4_0: 4-bit quantization with block size 32
            // Each block: 2 bytes scale + 16 bytes data (32 x 4-bit = 16 bytes)
            const int blockSize = 32;
            int numBlocks = (data.Length + blockSize - 1) / blockSize;
            var result = new byte[numBlocks * (2 + blockSize / 2)];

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
                var half = (Half)scale;
                var scaleBytes = BitConverter.GetBytes(half);
                int offset = block * (2 + blockSize / 2);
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

        private void WriteTensorInfo(BinaryWriter writer, List<GgufTensor> tensors)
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
        }

        private void WriteTensorData(BinaryWriter writer, List<GgufTensor> tensors)
        {
            foreach (var tensor in tensors)
            {
                writer.Write(tensor.Data);
            }
        }

        private void AlignTo(BinaryWriter writer, int alignment)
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
```

### Step 2: Add Vocabulary Export for GGUF

GGUF files typically include vocabulary data. Create `src/Prima.Core/Export/GgufVocabularyWriter.cs`:

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Prima.Core.Export
{
    public class GgufVocabularyWriter
    {
        /// <summary>
        /// Builds vocabulary metadata for byte-level tokenizer.
        /// </summary>
        public static Dictionary<string, object> BuildByteVocabularyMetadata(int vocabSize)
        {
            var metadata = new Dictionary<string, object>();

            // Build token list for byte tokenizer
            var tokens = new List<string>();
            var scores = new List<float>();
            var tokenTypes = new List<int>();

            // Special tokens
            tokens.Add("<pad>");   // 0
            tokens.Add("<bos>");   // 1
            tokens.Add("<eos>");   // 2
            scores.AddRange(new[] { 0f, 0f, 0f });
            tokenTypes.AddRange(new[] { 3, 3, 3 }); // 3 = control token

            // Byte tokens (3-258)
            for (int i = 0; i < 256; i++)
            {
                if (i >= 32 && i < 127)
                {
                    tokens.Add(((char)i).ToString());
                }
                else
                {
                    tokens.Add($"<0x{i:X2}>");
                }
                scores.Add(0f);
                tokenTypes.Add(1); // 1 = normal token
            }

            metadata["tokenizer.ggml.tokens"] = tokens.ToArray();
            metadata["tokenizer.ggml.scores"] = scores.ToArray();
            metadata["tokenizer.ggml.token_type"] = tokenTypes.ToArray();

            return metadata;
        }
    }
}
```

---

## Required NuGet Packages

Add the following packages to `Prima.Core.csproj`:

```xml
<ItemGroup>
    <!-- For ONNX export -->
    <PackageReference Include="Microsoft.ML.OnnxRuntime" Version="1.16.3" />
    <PackageReference Include="Google.Protobuf" Version="3.25.1" />

    <!-- ONNX format definitions (for programmatic ONNX graph building) -->
    <PackageReference Include="Onnx" Version="1.15.0" />
</ItemGroup>
```

**Note**: GGUF export requires no external packages - it's implemented using pure C# binary writing.

---

## Code Changes Summary

### New Files to Create

| File | Purpose |
|------|---------|
| `src/Prima.Core/Export/OnnxExporter.cs` | High-level ONNX export using TorchSharp |
| `src/Prima.Core/Export/ManualOnnxExporter.cs` | Parameter extraction for manual ONNX |
| `src/Prima.Core/Export/OnnxGraphBuilder.cs` | Programmatic ONNX graph construction |
| `src/Prima.Core/Export/GgufExporter.cs` | GGUF format export with quantization |
| `src/Prima.Core/Export/GgufVocabularyWriter.cs` | Vocabulary metadata for GGUF |

### Modifications to Existing Files

#### `src/Prima.Core/LanguageModel.cs`

Add export methods:

```csharp
public void ExportToOnnx(string outputPath, int opsetVersion = 14)
{
    if (_model == null)
        throw new InvalidOperationException("Model has not been initialized.");

    Export.OnnxExporter.Export(_model, _configuration, outputPath, opsetVersion);
}

public void ExportToGguf(string outputPath,
    GgufConstants.GgmlType quantization = GgufConstants.GgmlType.F16)
{
    if (_model == null)
        throw new InvalidOperationException("Model has not been initialized.");

    var exporter = new Export.GgufExporter(_model, _configuration, quantization);
    exporter.Export(outputPath);
}
```

#### `src/Prima.Training/Program.cs`

Add export command-line options:

```csharp
// Add to command-line options
var exportOnnxOption = new Option<string?>(
    "--export-onnx",
    "Export model to ONNX format");

var exportGgufOption = new Option<string?>(
    "--export-gguf",
    "Export model to GGUF format");

var quantizationOption = new Option<string>(
    "--quantization",
    getDefaultValue: () => "f16",
    "Quantization type for GGUF: f32, f16, q8_0, q4_0");

// Add handling in Main
if (exportOnnxPath != null)
{
    model.ExportToOnnx(exportOnnxPath);
}

if (exportGgufPath != null)
{
    var quantType = quantization.ToLower() switch
    {
        "f32" => GgufConstants.GgmlType.F32,
        "f16" => GgufConstants.GgmlType.F16,
        "q8_0" => GgufConstants.GgmlType.Q8_0,
        "q4_0" => GgufConstants.GgmlType.Q4_0,
        _ => GgufConstants.GgmlType.F16
    };
    model.ExportToGguf(exportGgufPath, quantType);
}
```

---

## Usage Examples

### Export to ONNX

```bash
# After training
dotnet Prima.Training.dll --export-onnx ./models/model.onnx

# Or load existing model and export
dotnet Prima.Training.dll --model ./models/model.bin --export-onnx ./models/model.onnx
```

### Export to GGUF

```bash
# Full precision (F16)
dotnet Prima.Training.dll --export-gguf ./models/model.gguf

# With quantization
dotnet Prima.Training.dll --export-gguf ./models/model.gguf --quantization q8_0
dotnet Prima.Training.dll --export-gguf ./models/model.gguf --quantization q4_0
```

### Programmatic Export

```csharp
var model = new LanguageModel();
model.Initialize(config);
model.Load("./models/model.bin");

// Export to ONNX
model.ExportToOnnx("./models/model.onnx");

// Export to GGUF with Q8 quantization
model.ExportToGguf("./models/model.gguf", GgufConstants.GgmlType.Q8_0);
```

---

## Limitations and Considerations

### ONNX Export

1. **Dynamic shapes**: The ONNX export supports dynamic batch size and sequence length, but some runtimes may require fixed shapes.

2. **Operator support**: Ensure the target ONNX runtime supports all operators (GELU, LayerNormalization, etc.).

3. **Attention mask**: The causal attention mask needs to be properly exported or computed at runtime.

### GGUF Export

1. **Quantization accuracy**: Lower-bit quantization (Q4_0) may reduce model quality. Test with your specific use case.

2. **Architecture mapping**: The tensor naming must match what llama.cpp expects for the GPT-2 architecture.

3. **Vocabulary**: For non-byte tokenizers (BPE, etc.), additional vocabulary export logic is needed.

4. **Compatibility**: Test exported GGUF files with the target inference engine (llama.cpp, llama-cpp-python, etc.).

---

## Testing Exported Models

### Verify ONNX Export

```csharp
using Microsoft.ML.OnnxRuntime;

var session = new InferenceSession("model.onnx");
var inputIds = new long[] { 1, 72, 101, 108, 108, 111 }; // "<bos>Hello"
var inputTensor = new DenseTensor<long>(inputIds, new[] { 1, inputIds.Length });
var inputs = new List<NamedOnnxValue>
{
    NamedOnnxValue.CreateFromTensor("input_ids", inputTensor)
};
var outputs = session.Run(inputs);
var logits = outputs.First().AsTensor<float>();
```

### Verify GGUF Export

```bash
# Using llama.cpp
./main -m model.gguf -p "Hello" -n 50

# Using llama-cpp-python
from llama_cpp import Llama
llm = Llama(model_path="model.gguf")
output = llm("Hello", max_tokens=50)
```

---

## Testing Strategy

This section outlines a comprehensive testing approach for validating model export functionality.

### Testing Philosophy

Model export testing requires validation at multiple levels:
1. **Unit tests** - Verify individual components work correctly in isolation
2. **Integration tests** - Verify the full export pipeline produces valid files
3. **Numerical validation** - Ensure exported models produce identical/similar outputs
4. **Format compliance** - Verify exported files meet format specifications
5. **Runtime compatibility** - Confirm exported models load in target inference engines

### Test Project Structure

Create a new test project `src/Prima.Export.Tests/`:

```
Prima.Export.Tests/
├── Prima.Export.Tests.csproj
├── Unit/
│   ├── QuantizationTests.cs
│   ├── TensorExtractionTests.cs
│   ├── TensorNameMappingTests.cs
│   └── BinaryWriterTests.cs
├── Integration/
│   ├── OnnxExportTests.cs
│   ├── GgufExportTests.cs
│   └── RoundTripTests.cs
├── Validation/
│   ├── NumericalAccuracyTests.cs
│   ├── FormatComplianceTests.cs
│   └── OutputComparisonTests.cs
├── Fixtures/
│   ├── TestModelFixture.cs
│   └── TestData/
│       └── (sample inputs and expected outputs)
└── Helpers/
    ├── TensorComparer.cs
    └── FileFormatValidator.cs
```

### 1. Unit Tests

#### Quantization Tests (`QuantizationTests.cs`)

```csharp
using Xunit;
using Prima.Core.Export;

namespace Prima.Export.Tests.Unit
{
    public class QuantizationTests
    {
        [Fact]
        public void QuantizeQ8_0_PreservesZero()
        {
            var input = new float[] { 0f, 0f, 0f, 0f };
            var quantized = QuantizationHelper.QuantizeQ8_0(input);
            var dequantized = QuantizationHelper.DequantizeQ8_0(quantized);

            Assert.All(dequantized, v => Assert.Equal(0f, v, precision: 5));
        }

        [Fact]
        public void QuantizeQ8_0_HandlesFullRange()
        {
            // Test values across the full float range that Q8 can represent
            var input = new float[32];
            for (int i = 0; i < 32; i++)
                input[i] = (i - 16) / 16f; // -1.0 to ~1.0

            var quantized = QuantizationHelper.QuantizeQ8_0(input);
            var dequantized = QuantizationHelper.DequantizeQ8_0(quantized);

            for (int i = 0; i < 32; i++)
            {
                // Q8_0 should have < 1% error for normalized values
                Assert.InRange(dequantized[i], input[i] - 0.01f, input[i] + 0.01f);
            }
        }

        [Fact]
        public void QuantizeQ4_0_BlockSizeIs32()
        {
            var input = new float[64]; // 2 blocks
            Array.Fill(input, 0.5f);

            var quantized = QuantizationHelper.QuantizeQ4_0(input);

            // Q4_0: 2 bytes scale + 16 bytes data per 32 floats = 18 bytes per block
            Assert.Equal(36, quantized.Length); // 2 blocks × 18 bytes
        }

        [Fact]
        public void QuantizeQ8_0_OutputSizeCorrect()
        {
            var input = new float[32]; // 1 block
            var quantized = QuantizationHelper.QuantizeQ8_0(input);

            // Q8_0: 4 bytes scale + 32 bytes data = 36 bytes per block
            Assert.Equal(36, quantized.Length);
        }

        [Theory]
        [InlineData(new float[] { 1f, 2f, 3f, 4f }, 4f)] // Max is 4
        [InlineData(new float[] { -5f, 1f, 2f, 3f }, 5f)] // Max abs is 5
        public void QuantizeQ8_0_ScaleCalculation(float[] input, float expectedMaxAbs)
        {
            // Pad to block size
            var padded = new float[32];
            Array.Copy(input, padded, input.Length);

            var quantized = QuantizationHelper.QuantizeQ8_0(padded);
            var scale = BitConverter.ToSingle(quantized, 0);

            Assert.Equal(expectedMaxAbs / 127f, scale, precision: 5);
        }

        [Fact]
        public void ConvertToF16_Precision()
        {
            var input = new float[] { 1.0f, 0.5f, 0.25f, 0.125f, -1.0f };
            var f16 = QuantizationHelper.ConvertToF16(input);
            var backToF32 = QuantizationHelper.ConvertF16ToF32(f16);

            for (int i = 0; i < input.Length; i++)
            {
                // F16 has ~3 decimal digits of precision
                Assert.Equal(input[i], backToF32[i], precision: 3);
            }
        }
    }
}
```

#### Tensor Name Mapping Tests (`TensorNameMappingTests.cs`)

```csharp
using Xunit;
using Prima.Core.Export;

namespace Prima.Export.Tests.Unit
{
    public class TensorNameMappingTests
    {
        [Theory]
        [InlineData("_tokenEmbedding.weight", "token_embd.weight")]
        [InlineData("_positionEmbedding.weight", "position_embd.weight")]
        [InlineData("_blocks.0._attention._queryProjection.weight", "blk.0.attn_q.weight")]
        [InlineData("_blocks.0._attention._keyProjection.weight", "blk.0.attn_k.weight")]
        [InlineData("_blocks.0._attention._valueProjection.weight", "blk.0.attn_v.weight")]
        [InlineData("_blocks.0._attention._outputProjection.weight", "blk.0.attn_output.weight")]
        [InlineData("_blocks.0._feedForward._linear1.weight", "blk.0.ffn_up.weight")]
        [InlineData("_blocks.0._feedForward._linear2.weight", "blk.0.ffn_down.weight")]
        [InlineData("_blocks.0._layerNorm1.weight", "blk.0.attn_norm.weight")]
        [InlineData("_blocks.0._layerNorm2.weight", "blk.0.ffn_norm.weight")]
        [InlineData("_layerNorm.weight", "output_norm.weight")]
        [InlineData("_outputProjection.weight", "output.weight")]
        public void ConvertTensorName_MapsCorrectly(string torchName, string expectedGguf)
        {
            var result = GgufExporter.ConvertTensorName(torchName);
            Assert.Equal(expectedGguf, result);
        }

        [Fact]
        public void ConvertTensorName_HandlesMultipleLayers()
        {
            for (int i = 0; i < 12; i++)
            {
                var torchName = $"_blocks.{i}._attention._queryProjection.weight";
                var expected = $"blk.{i}.attn_q.weight";
                Assert.Equal(expected, GgufExporter.ConvertTensorName(torchName));
            }
        }
    }
}
```

#### Binary Writer Tests (`BinaryWriterTests.cs`)

```csharp
using Xunit;
using Prima.Core.Export;

namespace Prima.Export.Tests.Unit
{
    public class BinaryWriterTests
    {
        [Fact]
        public void WriteGgufHeader_CorrectMagicNumber()
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);

            GgufWriter.WriteHeader(writer, tensorCount: 10, metadataCount: 5);

            stream.Position = 0;
            using var reader = new BinaryReader(stream);

            var magic = reader.ReadUInt32();
            Assert.Equal(0x46554747u, magic); // "GGUF"
        }

        [Fact]
        public void WriteGgufHeader_CorrectVersion()
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);

            GgufWriter.WriteHeader(writer, tensorCount: 10, metadataCount: 5);

            stream.Position = 4; // Skip magic
            using var reader = new BinaryReader(stream);

            var version = reader.ReadUInt32();
            Assert.Equal(3u, version);
        }

        [Fact]
        public void WriteString_CorrectFormat()
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);

            GgufWriter.WriteString(writer, "test");

            stream.Position = 0;
            using var reader = new BinaryReader(stream);

            var length = reader.ReadUInt64();
            var bytes = reader.ReadBytes((int)length);
            var result = System.Text.Encoding.UTF8.GetString(bytes);

            Assert.Equal(4ul, length);
            Assert.Equal("test", result);
        }

        [Fact]
        public void AlignTo_PadsCorrectly()
        {
            using var stream = new MemoryStream();
            using var writer = new BinaryWriter(stream);

            writer.Write(new byte[17]); // Write 17 bytes
            GgufWriter.AlignTo(writer, 32);

            Assert.Equal(32, stream.Position);
        }
    }
}
```

### 2. Integration Tests

#### ONNX Export Integration Tests (`OnnxExportTests.cs`)

```csharp
using Xunit;
using Prima.Core;
using Prima.Core.Export;
using Microsoft.ML.OnnxRuntime;

namespace Prima.Export.Tests.Integration
{
    public class OnnxExportTests : IClassFixture<TestModelFixture>
    {
        private readonly TestModelFixture _fixture;

        public OnnxExportTests(TestModelFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public void ExportToOnnx_CreatesValidFile()
        {
            var outputPath = Path.GetTempFileName() + ".onnx";
            try
            {
                _fixture.Model.ExportToOnnx(outputPath);

                Assert.True(File.Exists(outputPath));
                Assert.True(new FileInfo(outputPath).Length > 0);
            }
            finally
            {
                if (File.Exists(outputPath))
                    File.Delete(outputPath);
            }
        }

        [Fact]
        public void ExportToOnnx_LoadableByOnnxRuntime()
        {
            var outputPath = Path.GetTempFileName() + ".onnx";
            try
            {
                _fixture.Model.ExportToOnnx(outputPath);

                // Should not throw
                using var session = new InferenceSession(outputPath);

                Assert.Single(session.InputMetadata);
                Assert.Contains("input_ids", session.InputMetadata.Keys);
            }
            finally
            {
                if (File.Exists(outputPath))
                    File.Delete(outputPath);
            }
        }

        [Fact]
        public void ExportToOnnx_HasCorrectInputShape()
        {
            var outputPath = Path.GetTempFileName() + ".onnx";
            try
            {
                _fixture.Model.ExportToOnnx(outputPath);

                using var session = new InferenceSession(outputPath);
                var inputMeta = session.InputMetadata["input_ids"];

                Assert.Equal(typeof(long), inputMeta.ElementType);
                Assert.Equal(2, inputMeta.Dimensions.Length); // [batch, seq]
            }
            finally
            {
                if (File.Exists(outputPath))
                    File.Delete(outputPath);
            }
        }

        [Fact]
        public void ExportToOnnx_HasCorrectOutputShape()
        {
            var outputPath = Path.GetTempFileName() + ".onnx";
            try
            {
                _fixture.Model.ExportToOnnx(outputPath);

                using var session = new InferenceSession(outputPath);
                var outputMeta = session.OutputMetadata["logits"];

                Assert.Equal(typeof(float), outputMeta.ElementType);
                Assert.Equal(3, outputMeta.Dimensions.Length); // [batch, seq, vocab]
            }
            finally
            {
                if (File.Exists(outputPath))
                    File.Delete(outputPath);
            }
        }

        [Fact]
        public void ExportToOnnx_ProducesInferenceResults()
        {
            var outputPath = Path.GetTempFileName() + ".onnx";
            try
            {
                _fixture.Model.ExportToOnnx(outputPath);

                using var session = new InferenceSession(outputPath);

                var inputIds = new long[] { 1, 72, 101, 108, 108, 111 }; // <bos>Hello
                var inputTensor = new DenseTensor<long>(inputIds, new[] { 1, 6 });
                var inputs = new List<NamedOnnxValue>
                {
                    NamedOnnxValue.CreateFromTensor("input_ids", inputTensor)
                };

                using var outputs = session.Run(inputs);
                var logits = outputs.First().AsTensor<float>();

                Assert.Equal(new[] { 1, 6, _fixture.Config.VocabularySize }, logits.Dimensions.ToArray());
            }
            finally
            {
                if (File.Exists(outputPath))
                    File.Delete(outputPath);
            }
        }
    }
}
```

#### GGUF Export Integration Tests (`GgufExportTests.cs`)

```csharp
using Xunit;
using Prima.Core;
using Prima.Core.Export;

namespace Prima.Export.Tests.Integration
{
    public class GgufExportTests : IClassFixture<TestModelFixture>
    {
        private readonly TestModelFixture _fixture;

        public GgufExportTests(TestModelFixture fixture)
        {
            _fixture = fixture;
        }

        [Theory]
        [InlineData(GgufConstants.GgmlType.F32)]
        [InlineData(GgufConstants.GgmlType.F16)]
        [InlineData(GgufConstants.GgmlType.Q8_0)]
        [InlineData(GgufConstants.GgmlType.Q4_0)]
        public void ExportToGguf_CreatesValidFile(GgufConstants.GgmlType quantType)
        {
            var outputPath = Path.GetTempFileName() + ".gguf";
            try
            {
                _fixture.Model.ExportToGguf(outputPath, quantType);

                Assert.True(File.Exists(outputPath));
                Assert.True(new FileInfo(outputPath).Length > 0);
            }
            finally
            {
                if (File.Exists(outputPath))
                    File.Delete(outputPath);
            }
        }

        [Fact]
        public void ExportToGguf_HasValidMagicNumber()
        {
            var outputPath = Path.GetTempFileName() + ".gguf";
            try
            {
                _fixture.Model.ExportToGguf(outputPath);

                using var stream = File.OpenRead(outputPath);
                using var reader = new BinaryReader(stream);

                var magic = reader.ReadUInt32();
                Assert.Equal(0x46554747u, magic); // "GGUF"
            }
            finally
            {
                if (File.Exists(outputPath))
                    File.Delete(outputPath);
            }
        }

        [Fact]
        public void ExportToGguf_HasCorrectVersion()
        {
            var outputPath = Path.GetTempFileName() + ".gguf";
            try
            {
                _fixture.Model.ExportToGguf(outputPath);

                using var stream = File.OpenRead(outputPath);
                using var reader = new BinaryReader(stream);

                reader.ReadUInt32(); // Skip magic
                var version = reader.ReadUInt32();

                Assert.Equal(3u, version);
            }
            finally
            {
                if (File.Exists(outputPath))
                    File.Delete(outputPath);
            }
        }

        [Fact]
        public void ExportToGguf_ContainsAllTensors()
        {
            var outputPath = Path.GetTempFileName() + ".gguf";
            try
            {
                _fixture.Model.ExportToGguf(outputPath);

                using var stream = File.OpenRead(outputPath);
                using var reader = new BinaryReader(stream);

                reader.ReadUInt32(); // Magic
                reader.ReadUInt32(); // Version
                var tensorCount = reader.ReadUInt64();

                // Calculate expected tensor count based on config
                var expectedCount = 2 + // token + position embeddings
                    _fixture.Config.NumberOfLayers * 10 + // per block: Q,K,V,O weights + biases, LN1, LN2, FF1, FF2
                    2; // final LN + output projection

                Assert.True(tensorCount >= (ulong)expectedCount * 0.8); // Allow some flexibility
            }
            finally
            {
                if (File.Exists(outputPath))
                    File.Delete(outputPath);
            }
        }

        [Theory]
        [InlineData(GgufConstants.GgmlType.F32, GgufConstants.GgmlType.F16)]
        [InlineData(GgufConstants.GgmlType.F16, GgufConstants.GgmlType.Q8_0)]
        public void ExportToGguf_SmallerQuantProducesSmallerFile(
            GgufConstants.GgmlType larger, GgufConstants.GgmlType smaller)
        {
            var pathLarger = Path.GetTempFileName() + ".gguf";
            var pathSmaller = Path.GetTempFileName() + ".gguf";
            try
            {
                _fixture.Model.ExportToGguf(pathLarger, larger);
                _fixture.Model.ExportToGguf(pathSmaller, smaller);

                var sizeLarger = new FileInfo(pathLarger).Length;
                var sizeSmaller = new FileInfo(pathSmaller).Length;

                Assert.True(sizeSmaller < sizeLarger,
                    $"{smaller} ({sizeSmaller}) should be smaller than {larger} ({sizeLarger})");
            }
            finally
            {
                if (File.Exists(pathLarger)) File.Delete(pathLarger);
                if (File.Exists(pathSmaller)) File.Delete(pathSmaller);
            }
        }
    }
}
```

### 3. Numerical Validation Tests

#### Output Comparison Tests (`OutputComparisonTests.cs`)

```csharp
using Xunit;
using Prima.Core;
using Prima.Core.Export;
using Microsoft.ML.OnnxRuntime;
using TorchSharp;

namespace Prima.Export.Tests.Validation
{
    public class OutputComparisonTests : IClassFixture<TestModelFixture>
    {
        private readonly TestModelFixture _fixture;
        private const float Tolerance = 1e-4f;

        public OutputComparisonTests(TestModelFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public void OnnxOutput_MatchesTorchSharpOutput()
        {
            var onnxPath = Path.GetTempFileName() + ".onnx";
            try
            {
                _fixture.Model.ExportToOnnx(onnxPath);

                // Test input
                var inputIds = new long[] { 1, 72, 101, 108, 108, 111 };

                // Get TorchSharp output
                var torchInput = torch.tensor(inputIds).unsqueeze(0);
                var torchOutput = _fixture.TransformerModel.forward(torchInput);
                var torchLogits = torchOutput.cpu().data<float>().ToArray();

                // Get ONNX output
                using var session = new InferenceSession(onnxPath);
                var onnxInput = new DenseTensor<long>(inputIds, new[] { 1, inputIds.Length });
                var inputs = new List<NamedOnnxValue>
                {
                    NamedOnnxValue.CreateFromTensor("input_ids", onnxInput)
                };
                using var outputs = session.Run(inputs);
                var onnxLogits = outputs.First().AsTensor<float>().ToArray();

                // Compare
                Assert.Equal(torchLogits.Length, onnxLogits.Length);
                for (int i = 0; i < torchLogits.Length; i++)
                {
                    Assert.InRange(onnxLogits[i],
                        torchLogits[i] - Tolerance,
                        torchLogits[i] + Tolerance);
                }
            }
            finally
            {
                if (File.Exists(onnxPath)) File.Delete(onnxPath);
            }
        }

        [Fact]
        public void OnnxOutput_TopTokenMatchesTorchSharp()
        {
            var onnxPath = Path.GetTempFileName() + ".onnx";
            try
            {
                _fixture.Model.ExportToOnnx(onnxPath);

                var inputIds = new long[] { 1, 72, 101, 108, 108, 111 };

                // Get top token from TorchSharp
                var torchInput = torch.tensor(inputIds).unsqueeze(0);
                var torchOutput = _fixture.TransformerModel.forward(torchInput);
                var torchTopToken = torchOutput[0, -1, ..].argmax().item<long>();

                // Get top token from ONNX
                using var session = new InferenceSession(onnxPath);
                var onnxInput = new DenseTensor<long>(inputIds, new[] { 1, inputIds.Length });
                var inputs = new List<NamedOnnxValue>
                {
                    NamedOnnxValue.CreateFromTensor("input_ids", onnxInput)
                };
                using var outputs = session.Run(inputs);
                var logits = outputs.First().AsTensor<float>();

                // Get last position logits and find argmax
                var lastLogits = new float[_fixture.Config.VocabularySize];
                for (int i = 0; i < lastLogits.Length; i++)
                {
                    lastLogits[i] = logits[0, inputIds.Length - 1, i];
                }
                var onnxTopToken = Array.IndexOf(lastLogits, lastLogits.Max());

                Assert.Equal(torchTopToken, onnxTopToken);
            }
            finally
            {
                if (File.Exists(onnxPath)) File.Delete(onnxPath);
            }
        }

        [Theory]
        [InlineData(GgufConstants.GgmlType.F32, 1e-5f)]
        [InlineData(GgufConstants.GgmlType.F16, 1e-3f)]
        [InlineData(GgufConstants.GgmlType.Q8_0, 0.05f)]
        [InlineData(GgufConstants.GgmlType.Q4_0, 0.15f)]
        public void GgufQuantization_WithinExpectedError(
            GgufConstants.GgmlType quantType, float maxRelativeError)
        {
            // Test that quantized weights stay within expected error bounds
            var originalParams = ExtractModelParameters(_fixture.TransformerModel);

            var ggufPath = Path.GetTempFileName() + ".gguf";
            try
            {
                _fixture.Model.ExportToGguf(ggufPath, quantType);
                var exportedParams = ReadGgufParameters(ggufPath);

                foreach (var (name, original) in originalParams)
                {
                    if (!exportedParams.TryGetValue(name, out var exported))
                        continue;

                    var relativeError = CalculateRelativeError(original, exported);
                    Assert.True(relativeError <= maxRelativeError,
                        $"Parameter {name} has relative error {relativeError:P2}, " +
                        $"expected <= {maxRelativeError:P2}");
                }
            }
            finally
            {
                if (File.Exists(ggufPath)) File.Delete(ggufPath);
            }
        }

        private float CalculateRelativeError(float[] original, float[] reconstructed)
        {
            double sumSquaredError = 0;
            double sumSquaredOriginal = 0;

            for (int i = 0; i < original.Length; i++)
            {
                var diff = original[i] - reconstructed[i];
                sumSquaredError += diff * diff;
                sumSquaredOriginal += original[i] * original[i];
            }

            return (float)(Math.Sqrt(sumSquaredError) / Math.Sqrt(sumSquaredOriginal));
        }
    }
}
```

### 4. Test Fixtures and Helpers

#### Test Model Fixture (`TestModelFixture.cs`)

```csharp
using Prima.Core;
using TorchSharp;

namespace Prima.Export.Tests.Fixtures
{
    public class TestModelFixture : IDisposable
    {
        public LanguageModel Model { get; }
        public TransformerModel TransformerModel { get; }
        public ModelConfiguration Config { get; }

        public TestModelFixture()
        {
            // Create a small model for testing
            Config = new ModelConfiguration
            {
                VocabularySize = 259,
                EmbeddingDimension = 64,
                NumberOfHeads = 4,
                NumberOfLayers = 2,
                FeedForwardDimension = 256,
                ContextSize = 32
            };

            Model = new LanguageModel();
            Model.Initialize(Config);

            // Get internal transformer model for direct comparison
            TransformerModel = Model.GetTransformerModel();
            TransformerModel.eval(); // Set to evaluation mode
        }

        public void Dispose()
        {
            Model?.Dispose();
        }
    }
}
```

#### Tensor Comparer Helper (`TensorComparer.cs`)

```csharp
namespace Prima.Export.Tests.Helpers
{
    public static class TensorComparer
    {
        public static bool AreEqual(float[] a, float[] b, float tolerance = 1e-5f)
        {
            if (a.Length != b.Length) return false;

            for (int i = 0; i < a.Length; i++)
            {
                if (Math.Abs(a[i] - b[i]) > tolerance)
                    return false;
            }
            return true;
        }

        public static float MaxAbsoluteDifference(float[] a, float[] b)
        {
            if (a.Length != b.Length)
                throw new ArgumentException("Arrays must have same length");

            float maxDiff = 0;
            for (int i = 0; i < a.Length; i++)
            {
                maxDiff = Math.Max(maxDiff, Math.Abs(a[i] - b[i]));
            }
            return maxDiff;
        }

        public static float MeanAbsoluteError(float[] a, float[] b)
        {
            if (a.Length != b.Length)
                throw new ArgumentException("Arrays must have same length");

            double sum = 0;
            for (int i = 0; i < a.Length; i++)
            {
                sum += Math.Abs(a[i] - b[i]);
            }
            return (float)(sum / a.Length);
        }

        public static (int index, float diff) FindLargestDifference(float[] a, float[] b)
        {
            int maxIndex = 0;
            float maxDiff = 0;

            for (int i = 0; i < a.Length; i++)
            {
                var diff = Math.Abs(a[i] - b[i]);
                if (diff > maxDiff)
                {
                    maxDiff = diff;
                    maxIndex = i;
                }
            }

            return (maxIndex, maxDiff);
        }
    }
}
```

### 5. Format Compliance Tests

#### GGUF Format Validation (`FormatComplianceTests.cs`)

```csharp
using Xunit;
using Prima.Core.Export;

namespace Prima.Export.Tests.Validation
{
    public class FormatComplianceTests : IClassFixture<TestModelFixture>
    {
        private readonly TestModelFixture _fixture;

        public FormatComplianceTests(TestModelFixture fixture)
        {
            _fixture = fixture;
        }

        [Fact]
        public void Gguf_HeaderStructure_IsValid()
        {
            var path = Path.GetTempFileName() + ".gguf";
            try
            {
                _fixture.Model.ExportToGguf(path);

                using var stream = File.OpenRead(path);
                using var reader = new BinaryReader(stream);

                // Magic (4 bytes)
                var magic = reader.ReadUInt32();
                Assert.Equal(0x46554747u, magic);

                // Version (4 bytes)
                var version = reader.ReadUInt32();
                Assert.InRange(version, 1u, 3u);

                // Tensor count (8 bytes)
                var tensorCount = reader.ReadUInt64();
                Assert.True(tensorCount > 0);

                // Metadata count (8 bytes)
                var metadataCount = reader.ReadUInt64();
                Assert.True(metadataCount > 0);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Fact]
        public void Gguf_ContainsRequiredMetadata()
        {
            var path = Path.GetTempFileName() + ".gguf";
            try
            {
                _fixture.Model.ExportToGguf(path);

                var metadata = GgufReader.ReadMetadata(path);

                // Check required fields
                Assert.True(metadata.ContainsKey("general.architecture"));
                Assert.True(metadata.ContainsKey("general.name"));
                Assert.True(metadata.ContainsKey("gpt2.context_length"));
                Assert.True(metadata.ContainsKey("gpt2.embedding_length"));
                Assert.True(metadata.ContainsKey("gpt2.block_count"));
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Fact]
        public void Gguf_TensorDataAlignment_Is32Bytes()
        {
            var path = Path.GetTempFileName() + ".gguf";
            try
            {
                _fixture.Model.ExportToGguf(path);

                var dataOffset = GgufReader.GetTensorDataOffset(path);

                Assert.Equal(0, dataOffset % 32);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }

        [Fact]
        public void Onnx_HasValidGraphStructure()
        {
            var path = Path.GetTempFileName() + ".onnx";
            try
            {
                _fixture.Model.ExportToOnnx(path);

                // Use ONNX checker or OnnxRuntime to validate
                using var session = new InferenceSession(path);

                // Should have exactly one input
                Assert.Single(session.InputMetadata);

                // Should have exactly one output
                Assert.Single(session.OutputMetadata);

                // Input should be named input_ids
                Assert.Contains("input_ids", session.InputMetadata.Keys);

                // Output should be named logits
                Assert.Contains("logits", session.OutputMetadata.Keys);
            }
            finally
            {
                if (File.Exists(path)) File.Delete(path);
            }
        }
    }
}
```

### 6. Running the Tests

```bash
# Run all export tests
dotnet test src/Prima.Export.Tests/

# Run specific test category
dotnet test src/Prima.Export.Tests/ --filter "Category=Unit"
dotnet test src/Prima.Export.Tests/ --filter "Category=Integration"
dotnet test src/Prima.Export.Tests/ --filter "Category=Validation"

# Run with verbose output
dotnet test src/Prima.Export.Tests/ -v detailed

# Run with coverage
dotnet test src/Prima.Export.Tests/ --collect:"XPlat Code Coverage"
```

### 7. Test Coverage Targets

| Component | Target Coverage |
|-----------|-----------------|
| Quantization functions | 95% |
| Tensor name mapping | 100% |
| Binary writers | 90% |
| Export pipeline | 85% |
| Numerical validation | 80% |

### 8. Continuous Integration

Add to your CI pipeline:

```yaml
# .github/workflows/export-tests.yml
name: Export Tests

on: [push, pull_request]

jobs:
  test:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4

      - name: Setup .NET
        uses: actions/setup-dotnet@v4
        with:
          dotnet-version: '9.0.x'

      - name: Restore dependencies
        run: dotnet restore

      - name: Build
        run: dotnet build --no-restore

      - name: Run Export Tests
        run: dotnet test src/Prima.Export.Tests/ --no-build --verbosity normal

      - name: Upload test results
        uses: actions/upload-artifact@v4
        if: always()
        with:
          name: test-results
          path: '**/TestResults/*.trx'
```

---

## Future Enhancements

1. **Additional quantization types**: K-quant variants (Q4_K, Q5_K, Q6_K) for better quality/size tradeoffs.

2. **GGUF KV cache export**: Pre-computed KV cache for faster inference on specific prompts.

3. **ONNX optimization**: Graph optimizations like operator fusion.

4. **Safetensors export**: Alternative format for secure tensor storage.

5. **Model sharding**: Split large models across multiple files for GGUF.
