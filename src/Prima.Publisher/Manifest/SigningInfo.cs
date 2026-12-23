namespace Prima.Publisher.Manifest
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    /// <summary>Per-OS signing configuration. Values are secret names, never secret material.</summary>
    public sealed class SigningInfo
    {
        /// <summary>macOS signing/notarization identity.</summary>
        [JsonPropertyName("macOs")]
        public SigningEntry? MacOs { get; set; }

        /// <summary>Windows Authenticode identity.</summary>
        [JsonPropertyName("windows")]
        public SigningEntry? Windows { get; set; }

        /// <summary>Linux repository-metadata GPG identity.</summary>
        [JsonPropertyName("linux")]
        public SigningEntry? Linux { get; set; }
    }
}
