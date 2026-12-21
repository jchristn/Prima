namespace Prima.Tui.Pages
{
    using System;
    using TUIKit;

    /// <summary>
    /// Draws into a part of another surface. Unlike a plain view the area may start above the visible part, which is how
    /// a half scrolled row is drawn.
    /// </summary>
    public sealed class ClipSurface : ISurface
    {
        private readonly ISurface _Parent;
        private readonly int _X;
        private readonly int _Y;
        private readonly Rect _Clip;

        /// <summary>
        /// Initializes a new instance of the <see cref="ClipSurface"/> class.
        /// </summary>
        /// <param name="parent">The surface to draw on.</param>
        /// <param name="area">Where the content goes, in parent coordinates. It may reach outside the clip.</param>
        /// <param name="clip">The part of the parent that may be drawn on.</param>
        public ClipSurface(ISurface parent, Rect area, Rect clip)
        {
            ArgumentNullException.ThrowIfNull(parent);

            _Parent = parent;
            _X = area.X;
            _Y = area.Y;
            _Clip = clip;
            Size = new Size(area.Width, area.Height);
        }

        /// <inheritdoc/>
        public Size Size { get; }

        /// <inheritdoc/>
        public void Set(int x, int y, Cell cell)
        {
            if (x >= 0 && y >= 0 && x < Size.Width && y < Size.Height && _Clip.Contains(new Point(x + _X, y + _Y)))
            {
                _Parent.Set(x + _X, y + _Y, cell);
            }
        }

        /// <inheritdoc/>
        public void Fill(Rect region, Cell cell)
        {
            for (int y = Math.Max(0, region.Y); y < Math.Min(Size.Height, region.Bottom); y++)
            {
                for (int x = Math.Max(0, region.X); x < Math.Min(Size.Width, region.Right); x++)
                {
                    Set(x, y, cell);
                }
            }
        }
    }
}
