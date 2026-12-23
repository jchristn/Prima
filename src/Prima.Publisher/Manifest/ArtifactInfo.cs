namespace Prima.Publisher.Manifest
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    /// <summary>A single publishable artifact.</summary>
    public sealed class ArtifactInfo
    {
        /// <summary>Stable artifact id referenced by channels (for example <c>cli</c>, <c>desktop</c>).</summary>
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        /// <summary>Path to the project file, relative to the repo root.</summary>
        [JsonPropertyName("csproj")]
        public string Csproj { get; set; } = string.Empty;

        /// <summary>The artifact kind, controlling how it is published and packaged.</summary>
        [JsonPropertyName("kind")]
        public ArtifactKind Kind { get; set; } = ArtifactKind.Console;

        /// <summary>
        /// Additional projects published <b>into the same payload</b> as this artifact, so one installer ships
        /// several executables side by side (for example the desktop app bundles the tray agent and the CLI).
        /// Each is published self-contained next to the primary binary. Empty for a single-executable artifact.
        /// </summary>
        [JsonPropertyName("bundle")]
        public List<BundledProject> Bundle { get; set; } = new List<BundledProject>();

        /// <summary>
        /// Whether each executable is published as a single file. True by default. An app that ships large native
        /// libraries (Prima's libtorch) sets it to false, so the executables share one copy of the runtime and the
        /// libraries in the payload folder instead of each extracting its own on first run.
        /// </summary>
        [JsonPropertyName("singleFile")]
        public bool SingleFile { get; set; } = true;

        /// <summary>
        /// The first part of the portable archive's name, for example <c>prima</c> in <c>prima-1.0.0-linux-x64.tar.gz</c>.
        /// Empty means the project name, plus the artifact id for a desktop app.
        /// </summary>
        [JsonPropertyName("archiveName")]
        public string ArchiveName { get; set; } = string.Empty;
    }
}
