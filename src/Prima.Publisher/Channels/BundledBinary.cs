namespace Prima.Publisher.Channels
{
    using System;
    using System.Collections.Generic;
    using Prima.Publisher.Manifest;

    /// <summary>
    /// A secondary executable published into an artifact's payload, tagged with its role (<c>cli</c>,
    /// <c>agent</c>).
    /// </summary>
    public sealed class BundledBinary
    {
        /// <summary>The role: <c>cli</c>, <c>agent</c>, or empty.</summary>
        public string Role { get; set; } = string.Empty;

        /// <summary>The binary file name (no path) inside the publish directory.</summary>
        public string FileName { get; set; } = string.Empty;
    }
}
