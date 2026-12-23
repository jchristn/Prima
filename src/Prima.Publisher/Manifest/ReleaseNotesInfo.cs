namespace Prima.Publisher.Manifest
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    /// <summary>Where to source release notes for a version.</summary>
    public sealed class ReleaseNotesInfo
    {
        /// <summary>The file to read notes from (for example <c>CHANGELOG.md</c>).</summary>
        [JsonPropertyName("source")]
        public string Source { get; set; } = string.Empty;

        /// <summary>The section header pattern; <c>{version}</c> is substituted with the release version.</summary>
        [JsonPropertyName("section")]
        public string Section { get; set; } = string.Empty;
    }
}
