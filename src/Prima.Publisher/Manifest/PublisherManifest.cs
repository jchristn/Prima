namespace Prima.Publisher.Manifest
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The committed <c>publisher.json</c> manifest: the single source of truth for a release. It
    /// describes the artifacts, the runtime-identifier matrix, the enabled channels, and the per-OS
    /// signing configuration, but never the version. A release is this manifest replayed against a
    /// version string supplied at build time (see <see cref="ManifestValidator"/>).
    /// </summary>
    public sealed class PublisherManifest
    {
        /// <summary>Manifest schema version, for forward compatibility.</summary>
        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; set; } = 1;

        /// <summary>Project identity (name, repo, homepage, license).</summary>
        [JsonPropertyName("project")]
        public ProjectInfo Project { get; set; } = new ProjectInfo();

        /// <summary>Build inputs: the artifacts to publish and the framework/runtime matrix.</summary>
        [JsonPropertyName("build")]
        public BuildInfo Build { get; set; } = new BuildInfo();

        /// <summary>Enabled distribution channels, keyed by channel name (inno, dmg, winget, ...).</summary>
        [JsonPropertyName("channels")]
        public Dictionary<string, ChannelConfig> Channels { get; set; } = new Dictionary<string, ChannelConfig>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Per-OS signing configuration referencing secret names (never secret values).</summary>
        [JsonPropertyName("signing")]
        public SigningInfo Signing { get; set; } = new SigningInfo();

        /// <summary>Where release notes are sourced from for a given version.</summary>
        [JsonPropertyName("releaseNotes")]
        public ReleaseNotesInfo? ReleaseNotes { get; set; }

        /// <summary>
        /// A version string, if one was (incorrectly) committed into the manifest. Must always be
        /// null/absent: <see cref="ManifestValidator"/> rejects a manifest that encodes a version.
        /// </summary>
        [JsonPropertyName("version")]
        public string? Version { get; set; }

        private static readonly JsonSerializerOptions SerializerOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        /// <summary>
        /// Deserializes a manifest from its JSON text.
        /// </summary>
        /// <param name="json">The raw <c>publisher.json</c> content.</param>
        /// <returns>The parsed manifest.</returns>
        public static PublisherManifest Parse(string json)
        {
            if (json == null) throw new ArgumentNullException(nameof(json));
            PublisherManifest? manifest = JsonSerializer.Deserialize<PublisherManifest>(json, SerializerOptions);
            if (manifest == null) throw new FormatException("publisher.json deserialized to null.");
            return manifest;
        }

        /// <summary>
        /// Looks up an artifact by id.
        /// </summary>
        /// <param name="id">The artifact id (for example <c>cli</c> or <c>desktop</c>).</param>
        /// <returns>The matching artifact.</returns>
        public ArtifactInfo GetArtifact(string id)
        {
            foreach (ArtifactInfo artifact in Build.Artifacts)
            {
                if (string.Equals(artifact.Id, id, StringComparison.OrdinalIgnoreCase)) return artifact;
            }

            throw new KeyNotFoundException("No artifact with id '" + id + "' in publisher.json.");
        }
    }
}
