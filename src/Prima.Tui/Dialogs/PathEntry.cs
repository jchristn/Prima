namespace Prima.Tui.Dialogs
{
    /// <summary>
    /// A line in a <see cref="PathDialog"/>.
    /// </summary>
    /// <param name="Label">What is shown.</param>
    /// <param name="Path">The full path.</param>
    /// <param name="IsFolder">True for a folder to go into.</param>
    /// <param name="Accept">True when choosing the line finishes the dialog.</param>
    public sealed record PathEntry(string Label, string Path, bool IsFolder, bool Accept);
}
