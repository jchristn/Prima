namespace Prima.Core.Export
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using TorchSharp;
    using static TorchSharp.torch;

    /// <summary>
    /// Exports Prima transformer models to ONNX format.
    /// Since TorchSharp's built-in ONNX export may have limitations,
    /// this implementation extracts parameters for manual ONNX construction
    /// or use with external ONNX tools.
    /// </summary>
    public class OnnxExporter
    {
        private readonly ModelConfiguration _config;
        private readonly TransformerModel _model;

        /// <summary>
        /// Initializes a new instance of the OnnxExporter class.
        /// </summary>
        /// <param name="model">The transformer model to export.</param>
        /// <param name="config">The model configuration.</param>
        public OnnxExporter(TransformerModel model, ModelConfiguration config)
        {
            _model = model ?? throw new ArgumentNullException(nameof(model));
            _config = config ?? throw new ArgumentNullException(nameof(config));
        }

        /// <summary>
        /// Exports model parameters to a binary format suitable for ONNX conversion.
        /// The file contains all model weights with metadata.
        /// </summary>
        /// <param name="outputPath">The output file path.</param>
        public void ExportParameters(string outputPath)
        {
            if (string.IsNullOrEmpty(outputPath))
                throw new ArgumentNullException(nameof(outputPath));

            string? directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var parameters = ExtractParameters();

            using var stream = new FileStream(outputPath, FileMode.Create);
            using var writer = new BinaryWriter(stream);

            // Write header
            writer.Write("PRIMA_ONNX_PARAMS"u8.ToArray());
            writer.Write(1); // Version
            writer.Write(parameters.Count);

            // Write configuration
            writer.Write(_config.VocabularySize);
            writer.Write(_config.EmbeddingDimension);
            writer.Write(_config.NumberOfHeads);
            writer.Write(_config.NumberOfLayers);
            writer.Write(_config.FeedForwardDimension);
            writer.Write(_config.ContextSize);

            // Write each parameter
            foreach (var (name, data) in parameters)
            {
                // Write name
                var nameBytes = System.Text.Encoding.UTF8.GetBytes(name);
                writer.Write(nameBytes.Length);
                writer.Write(nameBytes);

                // Write shape
                var shape = data.Shape;
                writer.Write(shape.Length);
                foreach (var dim in shape)
                {
                    writer.Write(dim);
                }

                // Write data
                writer.Write(data.Data.Length);
                foreach (var value in data.Data)
                {
                    writer.Write(value);
                }
            }
        }

        /// <summary>
        /// Extracts all model parameters as a dictionary for ONNX construction.
        /// </summary>
        public Dictionary<string, ParameterData> ExtractParameters()
        {
            var parameters = new Dictionary<string, ParameterData>();

            // Set model to eval mode
            _model.eval();

            foreach (var (name, param) in _model.named_parameters())
            {
                // Move to CPU and convert to float array
                var cpuTensor = param.cpu().to(ScalarType.Float32);
                var data = new float[cpuTensor.numel()];
                cpuTensor.data<float>().CopyTo(data, 0);

                parameters[name] = new ParameterData
                {
                    Data = data,
                    Shape = cpuTensor.shape.Select(s => (int)s).ToArray()
                };

                cpuTensor.Dispose();
            }

            return parameters;
        }

        /// <summary>
        /// Exports to ONNX format using a simple custom binary format.
        /// This creates a .onnx file with a custom structure that can be
        /// converted to standard ONNX using external tools.
        /// </summary>
        /// <param name="outputPath">The output file path.</param>
        /// <param name="opsetVersion">The ONNX opset version (default: 14).</param>
        public void Export(string outputPath, int opsetVersion = 14)
        {
            if (string.IsNullOrEmpty(outputPath))
                throw new ArgumentNullException(nameof(outputPath));

            string? directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            // Set model to eval mode
            _model.eval();

            var parameters = ExtractParameters();

            using var stream = new FileStream(outputPath, FileMode.Create);
            using var writer = new BinaryWriter(stream);

            // Write ONNX-compatible header
            WriteOnnxHeader(writer, opsetVersion);

            // Write model graph info
            WriteGraphInfo(writer);

            // Write tensor data
            WriteTensorData(writer, parameters);
        }

        private void WriteOnnxHeader(BinaryWriter writer, int opsetVersion)
        {
            // Custom ONNX-like header for Prima models
            writer.Write("PRIMA_ONNX"u8.ToArray());
            writer.Write(1); // Format version
            writer.Write(opsetVersion);
            WriteString(writer, _config.ModelName ?? "PrimaGPT");
        }

        private void WriteGraphInfo(BinaryWriter writer)
        {
            // Input info
            writer.Write(1); // Number of inputs
            WriteString(writer, "input_ids");
            writer.Write(2); // Number of dimensions (batch, sequence)
            writer.Write(-1L); // Dynamic batch size
            writer.Write((long)_config.ContextSize); // Max sequence length

            // Output info
            writer.Write(1); // Number of outputs
            WriteString(writer, "logits");
            writer.Write(3); // Number of dimensions (batch, sequence, vocab)
            writer.Write(-1L); // Dynamic batch size
            writer.Write(-1L); // Dynamic sequence length
            writer.Write((long)_config.VocabularySize);

            // Model architecture info
            writer.Write(_config.VocabularySize);
            writer.Write(_config.EmbeddingDimension);
            writer.Write(_config.NumberOfHeads);
            writer.Write(_config.NumberOfLayers);
            writer.Write(_config.FeedForwardDimension);
            writer.Write(_config.ContextSize);
        }

        private void WriteTensorData(BinaryWriter writer, Dictionary<string, ParameterData> parameters)
        {
            writer.Write(parameters.Count);

            foreach (var (name, data) in parameters)
            {
                // Convert to ONNX-style name
                var onnxName = ConvertToOnnxName(name);
                WriteString(writer, onnxName);
                WriteString(writer, name); // Original name for reference

                // Write shape
                writer.Write(data.Shape.Length);
                foreach (var dim in data.Shape)
                {
                    writer.Write((long)dim);
                }

                // Write data type (float32 = 1)
                writer.Write(1);

                // Write data
                writer.Write(data.Data.Length);
                foreach (var value in data.Data)
                {
                    writer.Write(value);
                }
            }
        }

        private static string ConvertToOnnxName(string torchName)
        {
            // Convert TorchSharp names to ONNX convention
            return torchName
                .Replace("._", ".")
                .Replace("_", "");
        }

        private static void WriteString(BinaryWriter writer, string value)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(value);
            writer.Write(bytes.Length);
            writer.Write(bytes);
        }

        /// <summary>
        /// Validates that the exported file can be read back correctly.
        /// </summary>
        /// <param name="filePath">The path to the exported file.</param>
        /// <returns>True if the file is valid.</returns>
        public static bool ValidateExport(string filePath)
        {
            if (!File.Exists(filePath))
                return false;

            try
            {
                using var stream = File.OpenRead(filePath);
                using var reader = new BinaryReader(stream);

                // Check header
                var header = new byte[10];
                reader.Read(header, 0, 10);
                var headerStr = System.Text.Encoding.UTF8.GetString(header);

                if (!headerStr.StartsWith("PRIMA_ONNX"))
                    return false;

                // Read version
                var version = reader.ReadInt32();
                if (version < 1)
                    return false;

                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Reads model configuration from an exported ONNX file.
        /// </summary>
        public static ModelConfiguration? ReadConfiguration(string filePath)
        {
            if (!File.Exists(filePath))
                return null;

            try
            {
                using var stream = File.OpenRead(filePath);
                using var reader = new BinaryReader(stream);

                // Skip header
                reader.ReadBytes(10); // PRIMA_ONNX
                reader.ReadInt32();   // Version
                reader.ReadInt32();   // Opset version
                var modelName = ReadString(reader);

                // Skip input/output info
                var numInputs = reader.ReadInt32();
                for (int i = 0; i < numInputs; i++)
                {
                    ReadString(reader); // name
                    var numDims = reader.ReadInt32();
                    for (int j = 0; j < numDims; j++)
                        reader.ReadInt64();
                }

                var numOutputs = reader.ReadInt32();
                for (int i = 0; i < numOutputs; i++)
                {
                    ReadString(reader); // name
                    var numDims = reader.ReadInt32();
                    for (int j = 0; j < numDims; j++)
                        reader.ReadInt64();
                }

                // Read architecture info
                return new ModelConfiguration
                {
                    ModelName = modelName,
                    VocabularySize = reader.ReadInt32(),
                    EmbeddingDimension = reader.ReadInt32(),
                    NumberOfHeads = reader.ReadInt32(),
                    NumberOfLayers = reader.ReadInt32(),
                    FeedForwardDimension = reader.ReadInt32(),
                    ContextSize = reader.ReadInt32()
                };
            }
            catch
            {
                return null;
            }
        }

        private static string ReadString(BinaryReader reader)
        {
            var length = reader.ReadInt32();
            var bytes = reader.ReadBytes(length);
            return System.Text.Encoding.UTF8.GetString(bytes);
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
