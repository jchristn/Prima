namespace Prima.Tui.Pages
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// A titled group of rows.
    /// </summary>
    public sealed class PageSection
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="PageSection"/> class.
        /// </summary>
        /// <param name="title">The heading. Empty for none.</param>
        /// <param name="side">True to place the section in the right column when the page is wide.</param>
        /// <param name="visible">Whether the section is shown. Null means always.</param>
        public PageSection(string title, bool side, Func<bool>? visible)
        {
            ArgumentNullException.ThrowIfNull(title);
            Title = title;
            Side = side;
            Visible = visible;
        }

        /// <summary>
        /// The heading.
        /// </summary>
        public string Title { get; }

        /// <summary>
        /// True to place the section in the right column when the page is wide.
        /// </summary>
        public bool Side { get; }

        /// <summary>
        /// Whether the section is shown. Null means always.
        /// </summary>
        public Func<bool>? Visible { get; set; }

        /// <summary>
        /// The rows.
        /// </summary>
        public IList<Row> Rows { get; } = new List<Row>();

        /// <summary>
        /// True when the section is shown now.
        /// </summary>
        public bool IsVisible
        {
            get { return Visible == null || Visible(); }
        }
    }
}
