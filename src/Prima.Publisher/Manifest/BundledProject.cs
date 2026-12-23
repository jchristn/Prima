namespace Prima.Publisher.Manifest
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    /// <summary>
    /// A secondary project published into an artifact's payload alongside its primary binary.
    /// </summary>
    public sealed class BundledProject
    {
        /// <summary>Path to the project file, relative to the repo root.</summary>
        [JsonPropertyName("csproj")]
        public string Csproj { get; set; } = string.Empty;

        /// <summary>
        /// The bundled binary's role, used by drivers to wire it correctly: <c>cli</c> (put on PATH /
        /// <c>/usr/bin</c>), <c>agent</c> (the tray agent, discovered beside the desktop binary), or empty.
        /// </summary>
        [JsonPropertyName("role")]
        public string Role { get; set; } = string.Empty;

        /// <summary>
        /// The command the executable ships as, for example <c>prima</c> for <c>Prima.Tui</c>. Empty keeps the project
        /// name. On Windows <c>.exe</c> is added.
        /// </summary>
        [JsonPropertyName("command")]
        public string Command { get; set; } = string.Empty;
    }
}
