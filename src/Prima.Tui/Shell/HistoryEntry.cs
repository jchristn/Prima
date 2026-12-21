namespace Prima.Tui.Shell
{
    using System;

    /// <summary>
    /// A notification that was shown.
    /// </summary>
    /// <param name="Time">When it was shown.</param>
    /// <param name="Title">The title.</param>
    /// <param name="Message">The message.</param>
    public sealed record HistoryEntry(DateTime Time, string Title, string Message);
}
