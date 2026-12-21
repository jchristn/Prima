using System;

namespace Prima.Desktop.Utilities;

/// <summary>
/// Console output for the desktop app: quiet unless started with --verbose, but problems are always reported.
/// </summary>
public static class AppLog
{
    /// <summary>
    /// Gets or sets whether <see cref="Detail"/> messages are written.
    /// </summary>
    public static bool Verbose { get; set; }

    /// <summary>
    /// Writes a diagnostic message to standard output, only with --verbose.
    /// </summary>
    public static void Detail(string message)
    {
        if (Verbose)
        {
            Console.WriteLine($"[Prima] {message}");
        }
    }

    /// <summary>
    /// Writes a problem to standard error. The full exception is included only with --verbose.
    /// </summary>
    public static void Problem(string message, Exception? exception = null)
    {
        Console.Error.WriteLine($"[Prima] {message}{(exception == null ? string.Empty : $": {(Verbose ? exception : exception.Message)}")}");
    }
}
