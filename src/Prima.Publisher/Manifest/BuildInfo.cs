namespace Prima.Publisher.Manifest
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    /// <summary>Build inputs: artifacts and the framework/runtime matrix.</summary>
    public sealed class BuildInfo
    {
        /// <summary>The publishable artifacts.</summary>
        [JsonPropertyName("artifacts")]
        public List<ArtifactInfo> Artifacts { get; set; } = new List<ArtifactInfo>();

        /// <summary>Target frameworks (for example <c>net10.0</c>). The first is the default.</summary>
        [JsonPropertyName("frameworks")]
        public List<string> Frameworks { get; set; } = new List<string>();

        /// <summary>The runtime-identifier matrix (win-x64, osx-arm64, linux-x64, ...).</summary>
        [JsonPropertyName("runtimes")]
        public List<string> Runtimes { get; set; } = new List<string>();

        /// <summary>
        /// Extra MSBuild properties for one runtime identifier, as <c>Name=Value</c>, passed to every publish for it.
        /// Prima uses this to choose the CPU build of libtorch where the CUDA one is too large to ship.
        /// </summary>
        [JsonPropertyName("publishProperties")]
        public Dictionary<string, List<string>> PublishProperties { get; set; } = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Returns the extra MSBuild properties for a runtime identifier, or an empty list.
        /// </summary>
        /// <param name="rid">The runtime identifier.</param>
        /// <returns>The properties, as <c>Name=Value</c>.</returns>
        public List<string> PropertiesFor(string rid)
        {
            if (PublishProperties != null && PublishProperties.TryGetValue(rid, out List<string>? properties) && properties != null)
            {
                return properties;
            }

            return new List<string>();
        }
    }
}
