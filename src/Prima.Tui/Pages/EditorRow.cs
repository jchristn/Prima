namespace Prima.Tui.Pages
{
    using System;
    using System.Collections.Generic;
    using Prima.Tui.Text;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Widgets;

    /// <summary>
    /// Several lines of text to type. Tab leaves it, and so do Up on the first and Down on the last line.
    /// </summary>
    public sealed class EditorRow : Row
    {
        private readonly Func<string?> _Get;
        private readonly Action<string> _Set;
        private readonly TextEditor _Editor = new TextEditor { WordWrap = true };

        /// <summary>
        /// Initializes a new instance of the <see cref="EditorRow"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="get">Reads the text.</param>
        /// <param name="set">Stores the text.</param>
        public EditorRow(UiContext ui, Func<string?> get, Action<string> set)
            : base(ui)
        {
            ArgumentNullException.ThrowIfNull(get);
            ArgumentNullException.ThrowIfNull(set);
            _Get = get;
            _Set = set;
        }

        /// <summary>
        /// Text shown while the editor is empty.
        /// </summary>
        public string Placeholder { get; set; } = string.Empty;

        /// <summary>
        /// The number of text lines. Default 4, minimum 1.
        /// </summary>
        public int Lines { get; set; } = 4;

        /// <inheritdoc/>
        public override bool CanFocus
        {
            get { return IsVisible && IsEnabled; }
        }

        /// <inheritdoc/>
        public override bool AcceptsText
        {
            get { return true; }
        }

        /// <inheritdoc/>
        public override int MeasureHeight(int width)
        {
            return Math.Max(1, Lines) + 2;
        }

        /// <inheritdoc/>
        public override void Render(ISurface surface, bool focused)
        {
            ArgumentNullException.ThrowIfNull(surface);
            Pull();
            Rect box = new Rect(1, 0, surface.Size.Width - 1, surface.Size.Height);
            surface.DrawBox(box, focused ? Ui.Style(Tone.Accent) : Ui.Theme.Border, Ui.Border);
            Rect inner = new Rect(3, 1, surface.Size.Width - 5, surface.Size.Height - 2);
            _Editor.ApplyTheme(Ui.Theme);
            _Editor.IsFocused = focused;
            _Editor.Render(new ClipSurface(surface, inner, inner));
            if (!focused && string.IsNullOrEmpty(_Editor.Text))
            {
                IReadOnlyList<string> lines = SafeText.Wrap(Placeholder, inner.Width);
                for (int i = 0; i < lines.Count && i < inner.Height; i++)
                {
                    surface.DrawText(inner.X, inner.Y + i, lines[i], Ui.Style(Tone.Muted));
                }
            }
        }

        /// <inheritdoc/>
        public override bool HandleKey(KeyEvent key)
        {
            Pull();
            if (key.Code == KeyCode.Tab || key.Code == KeyCode.Escape || key.Code >= KeyCode.F1
                || key.Code == KeyCode.PageUp || key.Code == KeyCode.PageDown
                || (key.Code == KeyCode.Up && _Editor.CaretRow == 0)
                || (key.Code == KeyCode.Down && _Editor.CaretRow >= _Editor.LineCount - 1))
            {
                return false;
            }

            bool handled = _Editor.HandleKey(key);
            Push();
            return handled;
        }

        /// <inheritdoc/>
        public override bool HandlePaste(string text)
        {
            Pull();
            _Editor.HandlePaste(text);
            Push();
            return true;
        }

        /// <inheritdoc/>
        public override void OnFocusChanged(bool focused)
        {
            _Editor.OnFocusChanged(focused);
        }

        private void Pull()
        {
            string value = (_Get() ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal);
            if (!string.Equals(_Editor.Text, value, StringComparison.Ordinal))
            {
                _Editor.Text = value;
            }
        }

        private void Push()
        {
            if (!string.Equals(_Get(), _Editor.Text, StringComparison.Ordinal))
            {
                _Set(_Editor.Text);
            }
        }
    }
}
