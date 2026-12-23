namespace Prima.Publisher.Channels
{
    using System;
    using System.Collections.Generic;

    /// <summary>A file a channel driver renders (an Inno script, a Homebrew formula, a control file).</summary>
    public sealed class GeneratedFile
    {
        /// <summary>Path relative to the staging directory.</summary>
        public string RelativePath { get; }

        /// <summary>The file's textual content.</summary>
        public string Content { get; }

        /// <summary>
        /// Initializes a new instance of the <see cref="GeneratedFile"/> class.
        /// </summary>
        /// <param name="relativePath">Path relative to the staging directory.</param>
        /// <param name="content">The file content.</param>
        public GeneratedFile(string relativePath, string content)
        {
            RelativePath = relativePath ?? throw new ArgumentNullException(nameof(relativePath));
            Content = content ?? string.Empty;
        }
    }
}
