namespace Prima.Publisher.Publishing
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>The captured outcome of a process run.</summary>
    public sealed class ProcessResult
    {
        /// <summary>The process exit code.</summary>
        public int ExitCode { get; set; }

        /// <summary>Captured standard output.</summary>
        public string StandardOutput { get; set; } = string.Empty;

        /// <summary>Captured standard error.</summary>
        public string StandardError { get; set; } = string.Empty;

        /// <summary>
        /// Captured standard output followed by standard error, trimmed, for failure messages. Tools such as
        /// <c>dotnet publish</c> write their errors to standard output, so standard error alone can be empty.
        /// Never null; empty when the process wrote nothing.
        /// </summary>
        public string CombinedOutput
        {
            get { return (StandardOutput.TrimEnd() + Environment.NewLine + StandardError.TrimEnd()).Trim(); }
        }
    }
}
