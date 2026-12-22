namespace Prima.Tui.Pages
{
    using System;
    using TUIKit;

    /// <summary>
    /// Passes drawing on to another surface and gives cells without a background color the one of the theme.
    /// Widgets that draw on the terminal's own background would otherwise show it through a palette's colors.
    /// </summary>
    public sealed class ThemedSurface : ISurface
    {
        private readonly ISurface _Parent;
        private readonly Color _Background;

        /// <summary>
        /// Initializes a new instance of the <see cref="ThemedSurface"/> class.
        /// </summary>
        /// <param name="parent">The surface to draw on.</param>
        /// <param name="background">The background for cells that have none.</param>
        public ThemedSurface(ISurface parent, Color background)
        {
            ArgumentNullException.ThrowIfNull(parent);
            _Parent = parent;
            _Background = background;
        }

        /// <inheritdoc/>
        public Size Size
        {
            get { return _Parent.Size; }
        }

        /// <inheritdoc/>
        public void Set(int x, int y, Cell cell)
        {
            _Parent.Set(x, y, Themed(cell));
        }

        /// <inheritdoc/>
        public void Fill(Rect region, Cell cell)
        {
            _Parent.Fill(region, Themed(cell));
        }

        private Cell Themed(Cell cell)
        {
            if (!cell.Style.Background.Equals(Color.Default) || _Background.Equals(Color.Default))
            {
                return cell;
            }

            CellStyle style = cell.Style.WithBackground(_Background);
            if (cell.IsContinuation)
            {
                return Cell.Continuation(style);
            }

            return Cell.Glyph(cell.Grapheme, style, cell.Width);
        }
    }
}
