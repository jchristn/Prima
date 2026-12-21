namespace Prima.Tui.Shell
{
    /// <summary>
    /// A screen in the sidebar.
    /// </summary>
    /// <param name="Key">The navigation key.</param>
    /// <param name="Digit">The digit that opens it.</param>
    /// <param name="StartsGroup">True to leave a line free above it.</param>
    public sealed record NavEntry(string Key, char Digit, bool StartsGroup);
}
