namespace Prima.Publisher.Channels
{
    using System;
    using System.Collections.Generic;

    /// <summary>A single external command to run as part of a channel's execution.</summary>
    public sealed class ShellCommand
    {
        /// <summary>The executable to invoke (for example <c>iscc</c>, <c>codesign</c>, <c>fpm</c>).</summary>
        public string Executable { get; }

        /// <summary>The argument list, one token per element (no shell splitting).</summary>
        public List<string> Arguments { get; }

        /// <summary>Optional working directory; null means the staging directory.</summary>
        public string? WorkingDirectory { get; set; }

        /// <summary>Human-readable description of the step.</summary>
        public string Description { get; set; } = string.Empty;

        /// <summary>When true, a non-zero exit does not abort the channel (best-effort steps).</summary>
        public bool ContinueOnError { get; set; }

        /// <summary>
        /// The environment variable holding the secret this command needs (for example a push API key), or
        /// null when it needs none. When the variable is unset at execution time the command is skipped with
        /// a note instead of failing, so a release without publishing secrets still builds and uploads its
        /// artifacts.
        /// </summary>
        public string? RequiresSecret { get; set; }

        /// <summary>
        /// Initializes a new instance of the <see cref="ShellCommand"/> class.
        /// </summary>
        /// <param name="executable">The executable to invoke.</param>
        /// <param name="arguments">The argument list.</param>
        public ShellCommand(string executable, List<string> arguments)
        {
            Executable = executable ?? throw new ArgumentNullException(nameof(executable));
            Arguments = arguments ?? new List<string>();
        }

        /// <summary>
        /// Renders the command as a readable, roughly shell-quoted line for logs and dry-run output.
        /// </summary>
        /// <returns>The formatted command line.</returns>
        public string ToDisplayString()
        {
            System.Text.StringBuilder builder = new System.Text.StringBuilder();
            builder.Append(Quote(Executable));
            foreach (string argument in Arguments)
            {
                builder.Append(' ');
                builder.Append(Quote(argument));
            }

            return builder.ToString();
        }

        private static string Quote(string token)
        {
            if (string.IsNullOrEmpty(token)) return "\"\"";
            bool needsQuotes = token.IndexOfAny(new[] { ' ', '\t', '"', '\'', '\\' }) >= 0;
            if (!needsQuotes) return token;
            return "\"" + token.Replace("\"", "\\\"") + "\"";
        }
    }
}
