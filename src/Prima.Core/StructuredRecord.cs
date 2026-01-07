namespace Prima.Core
{
    using System.Collections.Generic;

    /// <summary>
    /// A structured training record loaded from JSONL.
    /// </summary>
    public class StructuredRecord
    {
        /// <summary>
        /// Optional stable identifier for the record.
        /// </summary>
        public string? Id { get; set; }

        /// <summary>
        /// Optional source label (e.g., filename or dataset).
        /// </summary>
        public string? Source { get; set; }

        /// <summary>
        /// Optional split indicator (e.g., "train", "val", "test").
        /// </summary>
        public string? Split { get; set; }

        /// <summary>
        /// The primary text payload.
        /// </summary>
        public string? Text { get; set; }

        /// <summary>
        /// Free-form metadata for conditioning or filtering.
        /// </summary>
        public Dictionary<string, string>? Metadata { get; set; }

        /// <summary>
        /// Precomputed features for conditioning or filtering.
        /// </summary>
        public Dictionary<string, string>? Features { get; set; }

        /// <summary>
        /// Annotations (e.g., labels, tasks, responses).
        /// </summary>
        public Dictionary<string, string>? Annotations { get; set; }
    }

    /// <summary>
    /// Options for turning structured records into training text.
    /// </summary>
    public class StructuredTrainingOptions
    {
        /// <summary>
        /// Optional split filter (e.g., "train", "val", "test").
        /// </summary>
        public string? Split { get; set; } = "train";

        /// <summary>
        /// Include metadata lines before the text.
        /// </summary>
        public bool IncludeMetadata { get; set; } = true;

        /// <summary>
        /// Include feature lines before the text.
        /// </summary>
        public bool IncludeFeatures { get; set; } = false;

        /// <summary>
        /// Include annotation lines before the text.
        /// </summary>
        public bool IncludeAnnotations { get; set; } = false;

        /// <summary>
        /// Prefix tag for metadata lines.
        /// </summary>
        public string MetadataPrefix { get; set; } = "META";

        /// <summary>
        /// Prefix tag for feature lines.
        /// </summary>
        public string FeaturePrefix { get; set; } = "FEAT";

        /// <summary>
        /// Prefix tag for annotation lines.
        /// </summary>
        public string AnnotationPrefix { get; set; } = "ANN";
    }
}
