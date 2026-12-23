namespace Prima.Publisher.Manifest
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    /// <summary>A signing identity that references a secret by name.</summary>
    public sealed class SigningEntry
    {
        /// <summary>The name of the secret providing the signing credential.</summary>
        [JsonPropertyName("vaultRef")]
        public string VaultRef { get; set; } = string.Empty;

        /// <summary>Whether this OS additionally requires notarization (macOS).</summary>
        [JsonPropertyName("notarize")]
        public bool Notarize { get; set; }
    }
}
