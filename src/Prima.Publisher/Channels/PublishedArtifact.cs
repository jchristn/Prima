namespace Prima.Publisher.Channels
{
    using System;
    using System.Collections.Generic;
    using Prima.Publisher.Manifest;

    /// <summary>
    /// A single published output of an artifact for one runtime identifier: the self-contained,
    /// single-file publish directory and its primary binary, plus SHA-256 checksums for the binary
    /// and any archive produced from it.
    /// </summary>
    public sealed class PublishedArtifact
    {
        /// <summary>The artifact id.</summary>
        public string ArtifactId { get; set; } = string.Empty;

        /// <summary>The runtime identifier this output targets.</summary>
        public string Rid { get; set; } = string.Empty;

        /// <summary>The target framework this output was built for.</summary>
        public string Tfm { get; set; } = string.Empty;

        /// <summary>The self-contained publish directory.</summary>
        public string PublishDir { get; set; } = string.Empty;

        /// <summary>The primary binary or app launcher inside <see cref="PublishDir"/>.</summary>
        public string PrimaryBinary { get; set; } = string.Empty;

        /// <summary>SHA-256 of the primary binary, lowercase hex; empty when not yet computed.</summary>
        public string Sha256 { get; set; } = string.Empty;

        /// <summary>Path to a distributable archive (zip/tar.gz) of the publish output, if built.</summary>
        public string? ArchivePath { get; set; }

        /// <summary>SHA-256 of the archive, lowercase hex; empty when not built.</summary>
        public string ArchiveSha256 { get; set; } = string.Empty;

        /// <summary>
        /// Secondary binaries published into <see cref="PublishDir"/> alongside <see cref="PrimaryBinary"/>
        /// (for the desktop artifact: the tray agent and the CLI). Empty for a single-executable artifact.
        /// </summary>
        public System.Collections.Generic.List<BundledBinary> Bundled { get; set; } = new System.Collections.Generic.List<BundledBinary>();

        /// <summary>
        /// Every bundled command-line executable (role <c>cli</c>), in manifest order. Installers put each on PATH.
        /// </summary>
        public System.Collections.Generic.List<string> CliBinaries
        {
            get
            {
                System.Collections.Generic.List<string> names = new System.Collections.Generic.List<string>();
                foreach (BundledBinary b in Bundled)
                {
                    if (string.Equals(b.Role, "cli", System.StringComparison.OrdinalIgnoreCase)) names.Add(b.FileName);
                }

                return names;
            }
        }

        /// <summary>The bundled CLI binary's file name (for the PATH / <c>/usr/bin</c> launcher), or null.</summary>
        public string? CliBinary
        {
            get
            {
                foreach (BundledBinary b in Bundled)
                {
                    if (string.Equals(b.Role, "cli", System.StringComparison.OrdinalIgnoreCase)) return b.FileName;
                }

                return null;
            }
        }

        /// <summary>The bundled tray agent's file name, or null when the payload has no agent.</summary>
        public string? AgentBinary
        {
            get
            {
                foreach (BundledBinary b in Bundled)
                {
                    if (string.Equals(b.Role, "agent", System.StringComparison.OrdinalIgnoreCase)) return b.FileName;
                }

                return null;
            }
        }
    }
}
