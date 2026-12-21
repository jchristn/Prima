namespace Prima.Tui.Pages
{
    using TUIKit;

    /// <summary>
    /// Where a row or a section heading was placed on the page.
    /// </summary>
    /// <param name="Row">The row, or null for a heading.</param>
    /// <param name="Title">The heading, or null for a row.</param>
    /// <param name="Bounds">The place, in page coordinates before scrolling.</param>
    public sealed record PlacedRow(Row? Row, string? Title, Rect Bounds);
}
