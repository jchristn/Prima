namespace Prima.Core.Export
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using TorchSharp;
    using static TorchSharp.torch;

    /// <summary>
    /// Exports Prima transformer models to standard ONNX (a serialized onnx.ModelProto) that can be
    /// loaded by ONNX Runtime, onnx.checker, Netron and other ONNX tools.
    /// </summary>
    /// <remarks>
    /// The graph takes <c>input_ids</c> (int64, [batch, sequence]) and returns <c>logits</c>
    /// (float32, [batch, sequence, vocabulary]). Batch and sequence are dynamic; sequence must not
    /// exceed the model's context size. All weights are stored as float32 initializers.
    /// Tokenizer details (type, special token ids, vocabulary, merges) are stored in the model's
    /// metadata_props under keys starting with <c>prima.</c>.
    /// </remarks>
    public class OnnxExporter
    {
        /// <summary>The lowest opset version the exporter can target.</summary>
        public const int MinimumOpsetVersion = 13;

        /// <summary>The highest opset version the exporter can target.</summary>
        public const int MaximumOpsetVersion = 21;

        /// <summary>The default opset version (first opset with LayerNormalization).</summary>
        public const int DefaultOpsetVersion = 17;

        /// <summary>Name of the graph input.</summary>
        public const string InputName = "input_ids";

        /// <summary>Name of the graph output.</summary>
        public const string OutputName = "logits";

        private const float LayerNormEpsilon = 1e-5f;
        private const long MaxProtobufBytes = 2_000_000_000L;

        private readonly ModelConfiguration _config;
        private readonly TransformerModel _model;
        private readonly ITokenizer? _tokenizer;

        /// <summary>
        /// Initializes a new instance of the OnnxExporter class.
        /// </summary>
        /// <param name="model">The transformer model to export.</param>
        /// <param name="config">The model configuration.</param>
        /// <param name="tokenizer">The tokenizer the model was trained with; recorded in the ONNX metadata. When null it is recreated from <paramref name="config"/> if possible.</param>
        public OnnxExporter(TransformerModel model, ModelConfiguration config, ITokenizer? tokenizer = null)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _tokenizer = tokenizer;
        }

        /// <summary>
        /// Extracts all model parameters (float32, on the CPU) keyed by their TorchSharp names.
        /// </summary>
        public Dictionary<string, ParameterData> ExtractParameters()
        {
            Dictionary<string, ParameterData> parameters = new Dictionary<string, ParameterData>();

            _model.eval();

            foreach ((string name, TorchSharp.Modules.Parameter param) in _model.named_parameters())
            {
                using DisposeScope scope = NewDisposeScope(); // Keeps the tensors in between alive while libtorch reads them
                using Tensor cpuTensor = param.detach().cpu().to(ScalarType.Float32).contiguous();
                float[] data = new float[cpuTensor.numel()];
                cpuTensor.data<float>().CopyTo(data, 0);

                parameters[name] = new ParameterData
                {
                    Data = data,
                    Shape = cpuTensor.shape.Select(s => (int)s).ToArray()
                };
            }

            return parameters;
        }

        /// <summary>
        /// Exports the model to an ONNX file.
        /// </summary>
        /// <param name="outputPath">The output file path (usually ending in .onnx).</param>
        /// <param name="opsetVersion">The default-domain opset to target, from <see cref="MinimumOpsetVersion"/> to <see cref="MaximumOpsetVersion"/>. Opset 17 and later use the native LayerNormalization operator; earlier opsets use an equivalent decomposition.</param>
        public void Export(string outputPath, int opsetVersion = DefaultOpsetVersion)
        {
            if (string.IsNullOrEmpty(outputPath))
            {
                throw new ArgumentNullException(nameof(outputPath));
            }

            if (opsetVersion < MinimumOpsetVersion || opsetVersion > MaximumOpsetVersion)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(opsetVersion),
                    opsetVersion,
                    $"ONNX export supports opset {MinimumOpsetVersion} to {MaximumOpsetVersion}.");
            }

            string? directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            OnnxProto.Message model = BuildModel(opsetVersion);
            if (model.Length > MaxProtobufBytes)
            {
                throw new NotSupportedException(
                    "The model is too large for a single-file ONNX export (protobuf files are limited to 2 GB).");
            }

            using FileStream stream = new FileStream(outputPath, FileMode.Create, FileAccess.Write);
            model.WriteTo(stream);
        }

        /// <summary>
        /// Checks that a file is a parseable ONNX ModelProto with a graph and opset import.
        /// </summary>
        /// <param name="filePath">The path to the exported file.</param>
        /// <returns>True if the file is a structurally valid ONNX model.</returns>
        public static bool ValidateExport(string filePath)
        {
            if (!File.Exists(filePath))
            {
                return false;
            }

            try
            {
                List<OnnxProto.Field> fields = OnnxProto.Parse(File.ReadAllBytes(filePath));
                bool hasIr = fields.Any(f => f.Number == OnnxProto.ModelIrVersion && f.WireType == 0 && f.Scalar >= 7);
                bool hasOpset = fields.Any(f => f.Number == OnnxProto.ModelOpsetImport && f.WireType == 2);
                OnnxProto.Field graph = fields.FirstOrDefault(f => f.Number == OnnxProto.ModelGraph && f.WireType == 2);
                if (!hasIr || !hasOpset || graph.Number == 0)
                {
                    return false;
                }

                List<OnnxProto.Field> graphFields = OnnxProto.Parse(graph.Payload);
                return graphFields.Any(f => f.Number == OnnxProto.GraphNode)
                    && graphFields.Any(f => f.Number == OnnxProto.GraphInput)
                    && graphFields.Any(f => f.Number == OnnxProto.GraphOutput);
            }
            catch (InvalidDataException)
            {
                return false;
            }
        }

        /// <summary>
        /// Reads the ONNX model's metadata_props (key/value pairs).
        /// </summary>
        /// <param name="filePath">The path to the ONNX file.</param>
        public static Dictionary<string, string> ReadMetadata(string filePath)
        {
            Dictionary<string, string> metadata = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (OnnxProto.Field field in OnnxProto.Parse(File.ReadAllBytes(filePath)))
            {
                if (field.Number != OnnxProto.ModelMetadataProps || field.WireType != 2)
                {
                    continue;
                }

                string key = string.Empty;
                string value = string.Empty;
                foreach (OnnxProto.Field entry in OnnxProto.Parse(field.Payload))
                {
                    if (entry.Number == OnnxProto.EntryKey)
                    {
                        key = entry.AsString();
                    }
                    else if (entry.Number == OnnxProto.EntryValue)
                    {
                        value = entry.AsString();
                    }
                }

                metadata[key] = value;
            }

            return metadata;
        }

        /// <summary>
        /// Reads the model configuration recorded in an exported ONNX file's metadata.
        /// </summary>
        /// <param name="filePath">The path to the ONNX file.</param>
        /// <returns>The configuration, or null if the file is not a Prima ONNX export.</returns>
        public static ModelConfiguration? ReadConfiguration(string filePath)
        {
            if (!File.Exists(filePath))
            {
                return null;
            }

            try
            {
                Dictionary<string, string> metadata = ReadMetadata(filePath);
                if (!metadata.ContainsKey("prima.vocabulary_size"))
                {
                    return null;
                }

                int Get(string key) => int.Parse(metadata[key], CultureInfo.InvariantCulture);

                ModelConfiguration configuration = new ModelConfiguration
                {
                    ModelName = metadata.TryGetValue("prima.model_name", out string? name) ? name : "PrimaGPT",
                    VocabularySize = Get("prima.vocabulary_size"),
                    EmbeddingDimension = Get("prima.embedding_dimension"),
                    NumberOfHeads = Get("prima.head_count"),
                    NumberOfLayers = Get("prima.layer_count"),
                    FeedForwardDimension = Get("prima.feed_forward_dimension"),
                    ContextSize = Get("prima.context_size")
                };

                if (metadata.TryGetValue("prima.tokenizer.type", out string? tokenizerType)
                    && Enum.TryParse(tokenizerType, ignoreCase: true, out TokenizerType parsed))
                {
                    configuration.TokenizerType = parsed;
                }

                return configuration;
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is FormatException || ex is KeyNotFoundException)
            {
                return null;
            }
        }

        private static int IrVersionForOpset(int opset)
        {
            // From onnx/docs/Versioning.md: the IR version that introduced each opset.
            if (opset <= 14)
            {
                return 7;
            }

            if (opset <= 18)
            {
                return 8;
            }

            if (opset <= 20)
            {
                return 9;
            }

            return 10;
        }

        private OnnxProto.Message BuildModel(int opset)
        {
            Dictionary<string, ParameterData> parameters = ExtractParameters();
            GraphBuilder g = new GraphBuilder();

            int vocab = _config.VocabularySize;
            int embed = _config.EmbeddingDimension;
            int heads = _config.NumberOfHeads;
            int headDim = embed / heads;
            int context = _config.ContextSize;

            ParameterData tokenEmbedding = Require(parameters, "_tokenEmbedding.weight");
            if (tokenEmbedding.Shape[0] != vocab || tokenEmbedding.Shape[1] != embed)
            {
                throw new InvalidOperationException(
                    $"Token embedding shape [{string.Join(", ", tokenEmbedding.Shape)}] does not match the configuration (vocabulary {vocab}, embedding {embed}).");
            }

            // Constants
            string zero = g.ScalarInt64("const_zero", 0);
            string one = g.ScalarInt64("const_one", 1);
            string headShape = g.Int64Vector("const_head_shape", new long[] { 0, 0, heads, headDim });
            string mergeShape = g.Int64Vector("const_merge_shape", new long[] { 0, 0, embed });
            string attnScale = g.ScalarFloat("const_attn_scale", 1.0f / MathF.Sqrt(headDim));
            string half = g.ScalarFloat("const_half", 0.5f);
            string sqrt2 = g.ScalarFloat("const_sqrt2", MathF.Sqrt(2.0f));
            string oneF = g.ScalarFloat("const_one_f", 1.0f);
            string epsilon = opset < 17 ? g.ScalarFloat("const_ln_eps", LayerNormEpsilon) : string.Empty;

            float[] mask = new float[context * context];
            for (int row = 0; row < context; row++)
            {
                for (int col = row + 1; col < context; col++)
                {
                    mask[row * context + col] = float.NegativeInfinity;
                }
            }

            string causalMask = g.FloatTensor("causal_mask", new long[] { context, context }, mask);

            // Sequence length and position ids
            string inputShape = g.Node("Shape", new[] { InputName }, "input_shape");
            string seqLen = g.Node("Gather", new[] { inputShape, one }, "seq_len", attrs: a => a.Int("axis", 0));
            string positions = g.Node("Range", new[] { zero, seqLen, one }, "position_ids");
            string seqLen1 = g.Node("Unsqueeze", new[] { seqLen, g.Int64Vector("const_axes0", new long[] { 0 }) }, "seq_len_1d");
            string maskEnds = g.Node("Concat", new[] { seqLen1, seqLen1 }, "mask_ends", attrs: a => a.Int("axis", 0));
            string maskSlice = g.Node(
                "Slice",
                new[] { causalMask, g.Int64Vector("const_mask_starts", new long[] { 0, 0 }), maskEnds, g.Int64Vector("const_mask_axes", new long[] { 0, 1 }) },
                "mask_slice");

            // Embeddings
            string wte = g.FloatTensor("token_embedding.weight", tokenEmbedding);
            string wpe = g.FloatTensor("position_embedding.weight", Require(parameters, "_positionEmbedding.weight"));
            string tokEmb = g.Node("Gather", new[] { wte, InputName }, "token_embeds", attrs: a => a.Int("axis", 0));
            string posEmb = g.Node("Gather", new[] { wpe, positions }, "position_embeds", attrs: a => a.Int("axis", 0));
            string hidden = g.Node("Add", new[] { tokEmb, posEmb }, "embeddings");

            for (int layer = 0; layer < _config.NumberOfLayers; layer++)
            {
                string p = $"_blocks.{layer}.";
                string n = $"layers.{layer}.";

                string ln1 = LayerNorm(g, opset, hidden, parameters, p + "_layerNorm1", n + "ln_1", epsilon);
                string q = LinearNode(g, ln1, parameters, p + "_attention._queryProjection", n + "attn.q_proj");
                string k = LinearNode(g, ln1, parameters, p + "_attention._keyProjection", n + "attn.k_proj");
                string v = LinearNode(g, ln1, parameters, p + "_attention._valueProjection", n + "attn.v_proj");

                string qh = g.Node("Transpose", new[] { g.Node("Reshape", new[] { q, headShape }, n + "attn.q_heads") }, n + "attn.q_t", attrs: a => a.Ints("perm", 0, 2, 1, 3));
                string kh = g.Node("Transpose", new[] { g.Node("Reshape", new[] { k, headShape }, n + "attn.k_heads") }, n + "attn.k_t", attrs: a => a.Ints("perm", 0, 2, 3, 1));
                string vh = g.Node("Transpose", new[] { g.Node("Reshape", new[] { v, headShape }, n + "attn.v_heads") }, n + "attn.v_t", attrs: a => a.Ints("perm", 0, 2, 1, 3));

                string scores = g.Node("MatMul", new[] { qh, kh }, n + "attn.scores");
                string scaled = g.Node("Mul", new[] { scores, attnScale }, n + "attn.scaled");
                string masked = g.Node("Add", new[] { scaled, maskSlice }, n + "attn.masked");
                string probs = g.Node("Softmax", new[] { masked }, n + "attn.probs", attrs: a => a.Int("axis", -1));
                string context4 = g.Node("MatMul", new[] { probs, vh }, n + "attn.context");
                string contextT = g.Node("Transpose", new[] { context4 }, n + "attn.context_t", attrs: a => a.Ints("perm", 0, 2, 1, 3));
                string merged = g.Node("Reshape", new[] { contextT, mergeShape }, n + "attn.merged");
                string attnOut = LinearNode(g, merged, parameters, p + "_attention._outputProjection", n + "attn.o_proj");
                hidden = g.Node("Add", new[] { hidden, attnOut }, n + "attn.residual");

                string ln2 = LayerNorm(g, opset, hidden, parameters, p + "_layerNorm2", n + "ln_2", epsilon);
                string up = LinearNode(g, ln2, parameters, p + "_feedForward._linear1", n + "mlp.fc_in");

                // Exact (erf) GELU, matching TorchSharp's default: 0.5 * x * (1 + erf(x / sqrt(2)))
                string erf = g.Node("Erf", new[] { g.Node("Div", new[] { up, sqrt2 }, n + "mlp.gelu_div") }, n + "mlp.gelu_erf");
                string gelu = g.Node(
                    "Mul",
                    new[] { g.Node("Mul", new[] { up, g.Node("Add", new[] { erf, oneF }, n + "mlp.gelu_add") }, n + "mlp.gelu_mul"), half },
                    n + "mlp.gelu");
                string down = LinearNode(g, gelu, parameters, p + "_feedForward._linear2", n + "mlp.fc_out");
                hidden = g.Node("Add", new[] { hidden, down }, n + "mlp.residual");
            }

            string finalNorm = LayerNorm(g, opset, hidden, parameters, "_layerNorm", "final_ln", epsilon);
            g.Node("MatMul", new[] { finalNorm, TransposedWeight(g, parameters, "_outputProjection", "lm_head") }, OutputName);
            if (parameters.ContainsKey("_outputProjection.bias"))
            {
                throw new NotSupportedException("Output projection bias is not supported by the ONNX exporter.");
            }

            OnnxProto.Message graph = g.Build(
                name: SanitizeName(_config.ModelName ?? "PrimaGPT"),
                input: TensorValueInfo(InputName, OnnxProto.DataTypeInt64, new object[] { "batch", "sequence" }),
                output: TensorValueInfo(OutputName, OnnxProto.DataTypeFloat, new object[] { "batch", "sequence", (long)vocab }));

            OnnxProto.Message model = new OnnxProto.Message()
                .Varint(OnnxProto.ModelIrVersion, IrVersionForOpset(opset))
                .Embedded(OnnxProto.ModelOpsetImport, new OnnxProto.Message().String(OnnxProto.OpsetDomain, string.Empty).Varint(OnnxProto.OpsetVersion, opset))
                .String(OnnxProto.ModelProducerName, "Prima")
                .String(OnnxProto.ModelProducerVersion, typeof(OnnxExporter).Assembly.GetName().Version?.ToString() ?? "1.0")
                .String(OnnxProto.ModelDomain, "ai.prima")
                .Varint(OnnxProto.ModelModelVersion, 1)
                .String(OnnxProto.ModelDocString, "Prima GPT-style causal language model. Input: input_ids int64 [batch, sequence<=context]. Output: logits float32 [batch, sequence, vocabulary]. See metadata_props for the tokenizer.")
                .Embedded(OnnxProto.ModelGraph, graph);

            foreach (KeyValuePair<string, string> entry in BuildMetadata(opset))
            {
                model.Embedded(OnnxProto.ModelMetadataProps, new OnnxProto.Message().String(OnnxProto.EntryKey, entry.Key).String(OnnxProto.EntryValue, entry.Value));
            }

            return model;
        }

        private List<KeyValuePair<string, string>> BuildMetadata(int opset)
        {
            string I(int value) => value.ToString(CultureInfo.InvariantCulture);

            List<KeyValuePair<string, string>> metadata = new List<KeyValuePair<string, string>>
            {
                new("prima.format_version", "1"),
                new("prima.model_name", _config.ModelName ?? "PrimaGPT"),
                new("prima.architecture", "gpt2-prenorm"),
                new("prima.vocabulary_size", I(_config.VocabularySize)),
                new("prima.embedding_dimension", I(_config.EmbeddingDimension)),
                new("prima.head_count", I(_config.NumberOfHeads)),
                new("prima.layer_count", I(_config.NumberOfLayers)),
                new("prima.feed_forward_dimension", I(_config.FeedForwardDimension)),
                new("prima.context_size", I(_config.ContextSize)),
                new("prima.layer_norm_epsilon", LayerNormEpsilon.ToString("R", CultureInfo.InvariantCulture)),
                new("prima.opset", I(opset)),
            };

            ITokenizer tokenizer = ExportTokenizer.Resolve(_tokenizer, _config);
            if (tokenizer.VocabularySize != _config.VocabularySize)
            {
                throw new InvalidOperationException(
                    $"Tokenizer vocabulary ({tokenizer.VocabularySize}) does not match the model vocabulary ({_config.VocabularySize}).");
            }

            metadata.Add(new("prima.tokenizer.type", tokenizer.Type.ToString().ToLowerInvariant()));
            metadata.Add(new("prima.tokenizer.pad_token_id", I(tokenizer.PadToken)));
            metadata.Add(new("prima.tokenizer.bos_token_id", I(tokenizer.BosToken)));
            metadata.Add(new("prima.tokenizer.eos_token_id", I(tokenizer.EosToken)));

            switch (tokenizer)
            {
                case ByteTokenizer:
                    metadata.Add(new("prima.tokenizer.byte_offset", "3"));
                    metadata.Add(new("prima.tokenizer.description", "token = utf8_byte + 3; 0=<PAD>, 1=<BOS>, 2=<EOS>"));
                    break;
                case CharacterTokenizer character:
                    metadata.Add(new("prima.tokenizer.unk_token_id", I(character.UnknownToken)));
                    metadata.Add(new("prima.tokenizer.vocabulary", JsonSerializer.Serialize(ExportTokenizer.TokenStrings(tokenizer))));
                    metadata.Add(new("prima.tokenizer.description", "one token per Unicode text element (grapheme); unknown elements map to unk"));
                    break;
                case WordTokenizer word:
                    metadata.Add(new("prima.tokenizer.unk_token_id", I(word.UnknownToken)));
                    metadata.Add(new("prima.tokenizer.vocabulary", JsonSerializer.Serialize(ExportTokenizer.TokenStrings(tokenizer))));
                    metadata.Add(new("prima.tokenizer.pattern", @"\w+|[^\w\s]"));
                    metadata.Add(new("prima.tokenizer.description", "case-insensitive words and single punctuation marks matched by the pattern; unknown words map to unk"));
                    break;
                case BpeTokenizer bpe:
                    metadata.Add(new("prima.tokenizer.unk_token_id", I(bpe.UnknownToken)));
                    metadata.Add(new("prima.tokenizer.vocabulary", JsonSerializer.Serialize(bpe.GetVocabularyList())));
                    metadata.Add(new("prima.tokenizer.merges", JsonSerializer.Serialize(bpe.GetMergesList())));
                    metadata.Add(new("prima.tokenizer.pattern", @"'s|'t|'re|'ve|'m|'ll|'d| ?\w+| ?\d+| ?[^\s\w\d]+|\s+(?!\S)|\s+"));
                    metadata.Add(new("prima.tokenizer.description", "character-level BPE: split with the pattern, start from UTF-16 characters, apply merges in order"));
                    break;
            }

            return metadata;
        }

        private static string LinearNode(GraphBuilder g, string input, Dictionary<string, ParameterData> parameters, string torchPrefix, string onnxPrefix)
        {
            string weight = TransposedWeight(g, parameters, torchPrefix, onnxPrefix);
            string product = g.Node("MatMul", new[] { input, weight }, onnxPrefix + ".matmul");
            string bias = g.FloatTensor(onnxPrefix + ".bias", Require(parameters, torchPrefix + ".bias"));
            return g.Node("Add", new[] { product, bias }, onnxPrefix + ".out");
        }

        /// <summary>
        /// Stores a torch Linear weight [out, in] as an ONNX initializer [in, out] so it can feed MatMul directly.
        /// </summary>
        private static string TransposedWeight(GraphBuilder g, Dictionary<string, ParameterData> parameters, string torchPrefix, string onnxPrefix)
        {
            ParameterData weight = Require(parameters, torchPrefix + ".weight");
            int rows = weight.Shape[0];
            int cols = weight.Shape[1];
            float[] transposed = new float[weight.Data.Length];
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    transposed[c * rows + r] = weight.Data[r * cols + c];
                }
            }

            return g.FloatTensor(onnxPrefix + ".weight", new long[] { cols, rows }, transposed);
        }

        private static string LayerNorm(GraphBuilder g, int opset, string input, Dictionary<string, ParameterData> parameters, string torchPrefix, string onnxPrefix, string epsilon)
        {
            string scale = g.FloatTensor(onnxPrefix + ".weight", Require(parameters, torchPrefix + ".weight"));
            string bias = g.FloatTensor(onnxPrefix + ".bias", Require(parameters, torchPrefix + ".bias"));

            if (opset >= 17)
            {
                return g.Node(
                    "LayerNormalization",
                    new[] { input, scale, bias },
                    onnxPrefix + ".out",
                    attrs: a => a.Int("axis", -1).Float("epsilon", LayerNormEpsilon));
            }

            // Opsets 13-16: ReduceMean takes axes as an attribute.
            string mean = g.Node("ReduceMean", new[] { input }, onnxPrefix + ".mean", attrs: a => a.Ints("axes", -1).Int("keepdims", 1));
            string centered = g.Node("Sub", new[] { input, mean }, onnxPrefix + ".centered");
            string squared = g.Node("Mul", new[] { centered, centered }, onnxPrefix + ".squared");
            string variance = g.Node("ReduceMean", new[] { squared }, onnxPrefix + ".variance", attrs: a => a.Ints("axes", -1).Int("keepdims", 1));
            string std = g.Node("Sqrt", new[] { g.Node("Add", new[] { variance, epsilon }, onnxPrefix + ".var_eps") }, onnxPrefix + ".std");
            string normalized = g.Node("Div", new[] { centered, std }, onnxPrefix + ".normalized");
            string scaled = g.Node("Mul", new[] { normalized, scale }, onnxPrefix + ".scaled");
            return g.Node("Add", new[] { scaled, bias }, onnxPrefix + ".out");
        }

        private static ParameterData Require(Dictionary<string, ParameterData> parameters, string name)
        {
            if (!parameters.TryGetValue(name, out ParameterData? data))
            {
                throw new InvalidOperationException($"Model parameter '{name}' was not found; the model layout is not supported by the ONNX exporter.");
            }

            return data;
        }

        private static OnnxProto.Message TensorValueInfo(string name, int elemType, object[] dims)
        {
            OnnxProto.Message shape = new OnnxProto.Message();
            foreach (object dim in dims)
            {
                OnnxProto.Message d = new OnnxProto.Message();
                if (dim is string symbolic)
                {
                    d.String(OnnxProto.DimParam, symbolic);
                }
                else
                {
                    d.Varint(OnnxProto.DimValue, (long)dim);
                }

                shape.Embedded(OnnxProto.ShapeDim, d);
            }

            OnnxProto.Message tensorType = new OnnxProto.Message()
                .Varint(OnnxProto.TensorTypeElemType, elemType)
                .Embedded(OnnxProto.TensorTypeShape, shape);

            return new OnnxProto.Message()
                .String(OnnxProto.ValueInfoName, name)
                .Embedded(OnnxProto.ValueInfoType, new OnnxProto.Message().Embedded(OnnxProto.TypeTensorType, tensorType));
        }

        private static string SanitizeName(string name)
        {
            return string.IsNullOrWhiteSpace(name) ? "PrimaGPT" : name;
        }

        /// <summary>
        /// Accumulates nodes and initializers for an ONNX GraphProto.
        /// </summary>
        private sealed class GraphBuilder
        {
            private readonly List<OnnxProto.Message> _nodes = new List<OnnxProto.Message>();
            private readonly List<OnnxProto.Message> _initializers = new List<OnnxProto.Message>();
            private readonly HashSet<string> _names = new HashSet<string>(StringComparer.Ordinal);

            public string Node(string opType, string[] inputs, string output, Action<AttributeList>? attrs = null)
            {
                Reserve(output);
                OnnxProto.Message node = new OnnxProto.Message();
                foreach (string input in inputs)
                {
                    node.String(OnnxProto.NodeInput, input);
                }

                node.String(OnnxProto.NodeOutput, output)
                    .String(OnnxProto.NodeName, output + "_" + opType)
                    .String(OnnxProto.NodeOpType, opType);

                if (attrs != null)
                {
                    AttributeList list = new AttributeList();
                    attrs(list);
                    foreach (OnnxProto.Message attribute in list.Items)
                    {
                        node.Embedded(OnnxProto.NodeAttribute, attribute);
                    }
                }

                _nodes.Add(node);
                return output;
            }

            public string FloatTensor(string name, ParameterData data)
            {
                return FloatTensor(name, data.Shape.Select(s => (long)s).ToArray(), data.Data);
            }

            public string FloatTensor(string name, long[] dims, float[] values)
            {
                byte[] raw = new byte[values.Length * sizeof(float)];
                Buffer.BlockCopy(values, 0, raw, 0, raw.Length);
                if (!BitConverter.IsLittleEndian)
                {
                    for (int i = 0; i < raw.Length; i += 4)
                    {
                        Array.Reverse(raw, i, 4);
                    }
                }

                return AddInitializer(name, dims, OnnxProto.DataTypeFloat, raw);
            }

            public string ScalarFloat(string name, float value) => FloatTensor(name, Array.Empty<long>(), new[] { value });

            public string ScalarInt64(string name, long value) => Int64Tensor(name, Array.Empty<long>(), new[] { value });

            public string Int64Vector(string name, long[] values) => Int64Tensor(name, new long[] { values.Length }, values);

            public OnnxProto.Message Build(string name, OnnxProto.Message input, OnnxProto.Message output)
            {
                OnnxProto.Message graph = new OnnxProto.Message();
                foreach (OnnxProto.Message node in _nodes)
                {
                    graph.Embedded(OnnxProto.GraphNode, node);
                }

                graph.String(OnnxProto.GraphName, name);
                foreach (OnnxProto.Message initializer in _initializers)
                {
                    graph.Embedded(OnnxProto.GraphInitializer, initializer);
                }

                graph.Embedded(OnnxProto.GraphInput, input);
                graph.Embedded(OnnxProto.GraphOutput, output);
                return graph;
            }

            private string Int64Tensor(string name, long[] dims, long[] values)
            {
                byte[] raw = new byte[values.Length * sizeof(long)];
                for (int i = 0; i < values.Length; i++)
                {
                    BitConverter.TryWriteBytes(raw.AsSpan(i * 8, 8), values[i]);
                    if (!BitConverter.IsLittleEndian)
                    {
                        Array.Reverse(raw, i * 8, 8);
                    }
                }

                return AddInitializer(name, dims, OnnxProto.DataTypeInt64, raw);
            }

            private string AddInitializer(string name, long[] dims, int dataType, byte[] raw)
            {
                Reserve(name);
                OnnxProto.Message tensor = new OnnxProto.Message();
                if (dims.Length > 0)
                {
                    tensor.PackedVarints(OnnxProto.TensorDims, dims);
                }

                tensor.Varint(OnnxProto.TensorDataType, dataType)
                    .String(OnnxProto.TensorName, name)
                    .Bytes(OnnxProto.TensorRawData, raw);
                _initializers.Add(tensor);
                return name;
            }

            private void Reserve(string name)
            {
                if (!_names.Add(name))
                {
                    throw new InvalidOperationException($"Duplicate ONNX value name '{name}'.");
                }
            }
        }

        /// <summary>
        /// Builds AttributeProto messages for a node.
        /// </summary>
        private sealed class AttributeList
        {
            public List<OnnxProto.Message> Items { get; } = new List<OnnxProto.Message>();

            public AttributeList Int(string name, long value)
            {
                Items.Add(new OnnxProto.Message()
                    .String(OnnxProto.AttrName, name)
                    .Varint(OnnxProto.AttrI, value)
                    .Varint(OnnxProto.AttrType, OnnxProto.AttrTypeInt));
                return this;
            }

            public AttributeList Float(string name, float value)
            {
                Items.Add(new OnnxProto.Message()
                    .String(OnnxProto.AttrName, name)
                    .Float(OnnxProto.AttrF, value)
                    .Varint(OnnxProto.AttrType, OnnxProto.AttrTypeFloat));
                return this;
            }

            public AttributeList Ints(string name, params long[] values)
            {
                Items.Add(new OnnxProto.Message()
                    .String(OnnxProto.AttrName, name)
                    .PackedVarints(OnnxProto.AttrInts, values)
                    .Varint(OnnxProto.AttrType, OnnxProto.AttrTypeInts));
                return this;
            }
        }
    }

    /// <summary>
    /// Represents extracted parameter data from a model.
    /// </summary>
    public class ParameterData
    {
        /// <summary>
        /// Gets or sets the parameter values as a flat array.
        /// </summary>
        public float[] Data { get; set; } = Array.Empty<float>();

        /// <summary>
        /// Gets or sets the shape of the parameter tensor.
        /// </summary>
        public int[] Shape { get; set; } = Array.Empty<int>();
    }
}
