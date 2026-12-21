namespace Prima.Tui.Pages
{
    using System;

    /// <summary>
    /// A column of a <see cref="ListRow{T}"/>.
    /// </summary>
    /// <typeparam name="T">The item type.</typeparam>
    public sealed class ListColumn<T>
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ListColumn{T}"/> class.
        /// </summary>
        /// <param name="title">The heading.</param>
        /// <param name="width">The width, or 0 to share what is left over.</param>
        /// <param name="value">Turns an item into text.</param>
        public ListColumn(string title, int width, Func<T, string> value)
        {
            ArgumentNullException.ThrowIfNull(title);
            ArgumentOutOfRangeException.ThrowIfNegative(width);
            ArgumentNullException.ThrowIfNull(value);
            Title = title;
            Width = width;
            Value = value;
        }

        /// <summary>
        /// The heading.
        /// </summary>
        public string Title { get; }

        /// <summary>
        /// The width, or 0 to share what is left over.
        /// </summary>
        public int Width { get; }

        /// <summary>
        /// Turns an item into text.
        /// </summary>
        public Func<T, string> Value { get; }

        /// <summary>
        /// The tone of an item's text. Null for ordinary text.
        /// </summary>
        public Func<T, Tone>? Tone { get; set; }

        /// <summary>
        /// The column is left out when the list is narrower than this. Default 0.
        /// </summary>
        public int MinimumListWidth { get; set; }

        /// <summary>
        /// True to align to the right, for numbers.
        /// </summary>
        public bool AlignRight { get; set; }
    }
}
