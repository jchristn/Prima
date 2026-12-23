namespace Prima.Publisher.Manifest
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    /// <summary>Configuration for a single distribution channel.</summary>
    public sealed class ChannelConfig
    {
        /// <summary>Whether this channel participates in a release.</summary>
        [JsonPropertyName("enabled")]
        public bool Enabled { get; set; }

        /// <summary>The id of the artifact this channel distributes.</summary>
        [JsonPropertyName("artifact")]
        public string Artifact { get; set; } = string.Empty;

        /// <summary>
        /// Optional driver override, letting several channel keys share one driver (for example a
        /// <c>homebrew-cask</c> and a <c>homebrew</c> key both driven by the Homebrew driver). When
        /// absent, the channel key names the driver.
        /// </summary>
        [JsonPropertyName("driver")]
        public string? Driver { get; set; }

        /// <summary>Optional runtime subset; when empty, the channel applies to all build runtimes it supports.</summary>
        [JsonPropertyName("runtimes")]
        public List<string> Runtimes { get; set; } = new List<string>();

        /// <summary>
        /// Optional explicit CI matrix job (<c>windows</c>/<c>macos</c>/<c>linux</c>) this channel runs in.
        /// Required for OS-agnostic channels (nuget, scoop, homebrew) so job placement is unambiguous;
        /// inferred from the driver's required OS otherwise.
        /// </summary>
        [JsonPropertyName("os")]
        public string? Os { get; set; }

        /// <summary>Free-form channel options (tap, bucket, packageId, vaultRef, ...).</summary>
        [JsonPropertyName("options")]
        public Dictionary<string, JsonElement> Options { get; set; } = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Reads a string option by key, or returns the fallback when absent.
        /// </summary>
        /// <param name="key">The option name.</param>
        /// <param name="fallback">Value to return when the option is missing.</param>
        /// <returns>The option value, or the fallback.</returns>
        public string OptionOrDefault(string key, string fallback = "")
        {
            if (Options != null && Options.TryGetValue(key, out JsonElement value) && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString() ?? fallback;
            }

            return fallback;
        }
    }
}
