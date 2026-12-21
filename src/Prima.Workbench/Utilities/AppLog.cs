using System;

namespace Prima.Workbench.Utilities;

/// <summary>
/// Diagnostic output for the applications: quiet unless started with --verbose, but problems are always reported.
/// It goes to the console unless <see cref="Sink"/> is set; a terminal app sets it because it owns the screen.
/// </summary>
public static class AppLog
{
    /// <summary>
    /// Gets or sets whether <see cref="Detail"/> messages are written.
    /// </summary>
    public static bool Verbose { get; set; }

    /// <summary>
    /// Gets or sets where messages go instead of the console. Null, the default, means the console.
    /// </summary>
    public static Action<string>? Sink { get; set; }

    /// <summary>
    /// Writes a diagnostic message to standard output, only with --verbose.
    /// </summary>
    public static void Detail(string message)
    {
        if (Verbose)
        {
            if (Sink != null)
            {
                Sink(message);
                return;
            }

            Console.WriteLine($"[Prima] {message}");
        }
    }

    /// <summary>
    /// Writes a problem to standard error. The full exception is included only with --verbose.
    /// </summary>
    public static void Problem(string message, Exception? exception = null)
    {
        string text = $"{message}{(exception == null ? string.Empty : $": {(Verbose ? exception : exception.Message)}")}";
        if (Sink != null)
        {
            Sink(text);
            return;
        }

        Console.Error.WriteLine($"[Prima] {text}");
    }
}
