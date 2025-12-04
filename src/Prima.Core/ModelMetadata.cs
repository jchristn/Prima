namespace Prima.Core
{
    /// <summary>
    /// Metadata for a saved transformer language model.
    /// </summary>
    public class ModelMetadata
    {
        /// <summary>
        /// Gets or sets the model configuration.
        /// </summary>
        public ModelConfiguration Configuration { get; set; } = new ModelConfiguration();

        /// <summary>
        /// Gets or sets the model version.
        /// </summary>
        public string Version { get; set; } = "1.0";

        /// <summary>
        /// Gets or sets the architecture type.
        /// </summary>
        public string Architecture { get; set; } = "Transformer";
    }
}
