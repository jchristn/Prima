namespace Prima.Tui.Dialogs
{
    /// <summary>
    /// An entry of a <see cref="ListDialog"/>.
    /// </summary>
    /// <param name="Label">What it is.</param>
    /// <param name="Detail">Text at the right edge, such as a key. Empty for none.</param>
    public sealed record ListEntry(string Label, string Detail = "");
}
