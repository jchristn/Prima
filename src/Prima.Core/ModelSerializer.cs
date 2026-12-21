namespace Prima.Core
{
    using System;
    using System.IO;
    using System.Text.Json;

    /// <summary>
    /// Handles serialization and deserialization of model metadata.
    /// </summary>
    public static class ModelSerializer
    {
        /// <summary>
        /// Saves model metadata to a JSON file.
        /// </summary>
        /// <param name="model">The language model.</param>
        /// <param name="metadataPath">The path to save the metadata file.</param>
        public static void SaveMetadata(LanguageModel model, string metadataPath)
        {
            if (model == null)
            {
                throw new ArgumentNullException(nameof(model));
            }

            if (string.IsNullOrEmpty(metadataPath))
            {
                throw new ArgumentNullException(nameof(metadataPath));
            }

            ModelMetadata metadata = new ModelMetadata
            {
                Configuration = model.Configuration,
                Version = "1.1",
                Architecture = "Transformer",
                TokenizerType = model.Tokenizer.Type,
                Tokenizer = TokenizerFactory.CreateData(model.Tokenizer)
            };

            JsonSerializerOptions options = new JsonSerializerOptions
            {
                WriteIndented = true
            };

            string json = JsonSerializer.Serialize(metadata, options);

            string? directory = Path.GetDirectoryName(metadataPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(metadataPath, json);
        }

        /// <summary>
        /// Loads model metadata from a JSON file.
        /// </summary>
        /// <param name="metadataPath">The path to the metadata file.</param>
        /// <returns>The loaded model metadata.</returns>
        public static ModelMetadata LoadMetadata(string metadataPath)
        {
            if (string.IsNullOrEmpty(metadataPath))
            {
                throw new ArgumentNullException(nameof(metadataPath));
            }

            if (!File.Exists(metadataPath))
            {
                throw new FileNotFoundException($"Metadata file not found: {metadataPath}");
            }

            string json = File.ReadAllText(metadataPath);
            ModelMetadata? metadata = JsonSerializer.Deserialize<ModelMetadata>(json);

            if (metadata == null)
            {
                throw new InvalidOperationException("Failed to deserialize model metadata.");
            }

            // Turning safeguards off is a choice for one run on one machine; a model file must not carry it to the next.
            if (metadata.Configuration.SafetyMode == SafetyMode.Unrestricted)
            {
                metadata.Configuration.SafetyMode = SafetyMode.Balanced;
            }

            metadata.Configuration.DisableThermalProtection = false;

            return metadata;
        }

        /// <summary>
        /// Creates a language model from metadata.
        /// </summary>
        /// <param name="metadata">The model metadata.</param>
        /// <returns>A new language model instance.</returns>
        public static LanguageModel CreateModelFromMetadata(ModelMetadata metadata)
        {
            if (metadata == null)
            {
                throw new ArgumentNullException(nameof(metadata));
            }

            ITokenizer tokenizer = TokenizerFactory.Create(metadata);
            return new LanguageModel(metadata.Configuration, tokenizer);
        }
    }
}
