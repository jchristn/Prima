namespace Prima.Publisher.Publishing
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>Runs external processes. Abstracted so packaging logic can be tested without shelling out.</summary>
    public interface IProcessRunner
    {
        /// <summary>
        /// Runs a process to completion, capturing stdout/stderr.
        /// </summary>
        /// <param name="executable">The program to run.</param>
        /// <param name="arguments">The argument list (no shell splitting).</param>
        /// <param name="workingDirectory">The working directory, or null for the current directory.</param>
        /// <param name="ct">A cancellation token.</param>
        /// <returns>The captured result.</returns>
        Task<ProcessResult> RunAsync(string executable, IReadOnlyList<string> arguments, string? workingDirectory, CancellationToken ct);
    }
}
