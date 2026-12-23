namespace Prima.Publisher
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Threading;
    using System.Threading.Tasks;
    using Prima.Publisher.Channels;
    using Prima.Publisher.Manifest;
    using Prima.Publisher.Publishing;

    /// <summary>Options for a single channel run.</summary>
    public sealed class RunOptions
    {
        /// <summary>The channel to run.</summary>
        public string Channel { get; set; } = string.Empty;

        /// <summary>Optional framework override for publish and pack, including restore.</summary>
        public string? Framework { get; set; }

        /// <summary>The release version (supplied at build time; never from the manifest).</summary>
        public string Version { get; set; } = string.Empty;

        /// <summary>Repository root containing <c>publisher.json</c>.</summary>
        public string RepoRoot { get; set; } = string.Empty;

        /// <summary>Directory for final, uploadable artifacts.</summary>
        public string OutputRoot { get; set; } = string.Empty;

        /// <summary>Directory for recipes and intermediate packaging inputs.</summary>
        public string StagingRoot { get; set; } = string.Empty;

        /// <summary>When true, print the plan without publishing or packaging.</summary>
        public bool DryRun { get; set; }

        /// <summary>When true, skip the OS guard (advanced/testing only).</summary>
        public bool Force { get; set; }
    }
}
