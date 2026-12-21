namespace Prima.Tui.Pages
{
    using System;
    using System.Collections.Generic;
    using TUIKit;
    using TUIKit.Input;

    /// <summary>
    /// One part of a page, from a line of text to a table. Rows read their content each time they are drawn, so they
    /// always show the current state.
    /// </summary>
    public abstract class Row
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Row"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        protected Row(UiContext ui)
        {
            ArgumentNullException.ThrowIfNull(ui);
            Ui = ui;
        }

        /// <summary>
        /// Whether the row is shown. Null means always.
        /// </summary>
        public Func<bool>? Visible { get; set; }

        /// <summary>
        /// Whether the row can be used. Null means always.
        /// </summary>
        public Func<bool>? Enabled { get; set; }

        /// <summary>
        /// An explanation shown at the bottom of the page while the row has the focus.
        /// </summary>
        public string? Help { get; set; }

        /// <summary>
        /// True when the row should use the height that is left over.
        /// </summary>
        public bool Fill { get; set; }

        /// <summary>
        /// The catalog key of the row, for finding it. Empty for plain text.
        /// </summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>
        /// True when the row is shown now.
        /// </summary>
        public bool IsVisible
        {
            get { return Visible == null || Visible(); }
        }

        /// <summary>
        /// True when the row can be used now.
        /// </summary>
        public bool IsEnabled
        {
            get { return Enabled == null || Enabled(); }
        }

        /// <summary>
        /// True when the row can take the focus now.
        /// </summary>
        public virtual bool CanFocus
        {
            get { return false; }
        }

        /// <summary>
        /// True when letters go into the row as text.
        /// </summary>
        public virtual bool AcceptsText
        {
            get { return false; }
        }

        /// <summary>
        /// The first of the row's own lines that should stay visible while it has the focus.
        /// </summary>
        public virtual int FocusLine
        {
            get { return 0; }
        }

        /// <summary>
        /// Theme, text and loop.
        /// </summary>
        protected UiContext Ui { get; }

        /// <summary>
        /// The height the row needs.
        /// </summary>
        /// <param name="width">The width it gets.</param>
        /// <returns>The number of lines.</returns>
        public abstract int MeasureHeight(int width);

        /// <summary>
        /// Draws the row.
        /// </summary>
        /// <param name="surface">The row's own area.</param>
        /// <param name="focused">True when the row has the focus.</param>
        public abstract void Render(ISurface surface, bool focused);

        /// <summary>
        /// Handles a key while the row has the focus.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <returns>True when the row used it.</returns>
        public virtual bool HandleKey(KeyEvent key)
        {
            return false;
        }

        /// <summary>
        /// Handles the mouse.
        /// </summary>
        /// <param name="mouse">The event, in the row's own coordinates.</param>
        /// <returns>True when the row used it.</returns>
        public virtual bool HandleMouse(MouseEvent mouse)
        {
            return false;
        }

        /// <summary>
        /// Takes pasted text.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <returns>True when the row used it.</returns>
        public virtual bool HandlePaste(string text)
        {
            return false;
        }

        /// <summary>
        /// Called when the focus arrives or leaves.
        /// </summary>
        /// <param name="focused">True when it arrives.</param>
        public virtual void OnFocusChanged(bool focused)
        {
        }

        /// <summary>
        /// The keys that work in the row now.
        /// </summary>
        /// <returns>The hints.</returns>
        public virtual IEnumerable<KeyHint> GetHints()
        {
            return Array.Empty<KeyHint>();
        }
    }
}
