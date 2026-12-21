namespace Prima.Tui.Pages
{
    using System;
    using System.Collections.Generic;
    using Prima.Tui.Text;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Widgets;

    /// <summary>
    /// A line of text to type.
    /// </summary>
    public sealed class TextRow : FieldRow
    {
        private readonly Func<string?> _Get;
        private readonly Action<string> _Set;
        private readonly TextField _Field = new TextField();

        /// <summary>
        /// Initializes a new instance of the <see cref="TextRow"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="label">The label.</param>
        /// <param name="get">Reads the value.</param>
        /// <param name="set">Stores the value.</param>
        public TextRow(UiContext ui, string label, Func<string?> get, Action<string> set)
            : base(ui, label)
        {
            ArgumentNullException.ThrowIfNull(get);
            ArgumentNullException.ThrowIfNull(set);
            _Get = get;
            _Set = set;
        }

        /// <summary>
        /// Text shown while the field is empty.
        /// </summary>
        public string? Placeholder
        {
            get { return _Field.Placeholder; }
            set { _Field.Placeholder = value; }
        }

        /// <summary>
        /// Runs when Enter is pressed. Null moves on to the next field.
        /// </summary>
        public Action? Submit { get; set; }

        /// <inheritdoc/>
        public override bool AcceptsText
        {
            get { return true; }
        }

        /// <inheritdoc/>
        public override bool HandleKey(KeyEvent key)
        {
            if (key.Code == KeyCode.Enter && Submit != null)
            {
                Submit();
                return true;
            }

            if (key.Code == KeyCode.Character || key.Code == KeyCode.Backspace || key.Code == KeyCode.Delete
                || key.Code == KeyCode.Left || key.Code == KeyCode.Right || key.Code == KeyCode.Home || key.Code == KeyCode.End)
            {
                Pull();
                bool handled = _Field.HandleKey(key);
                Push();
                return handled;
            }

            return false;
        }

        /// <inheritdoc/>
        public override bool HandlePaste(string text)
        {
            Pull();
            _Field.HandlePaste(text);
            Push();
            return true;
        }

        /// <inheritdoc/>
        public override void OnFocusChanged(bool focused)
        {
            Pull();
            _Field.OnFocusChanged(focused);
            _Field.IsFocused = focused;
        }

        /// <inheritdoc/>
        public override IEnumerable<KeyHint> GetHints()
        {
            if (Submit != null)
            {
                yield return new KeyHint("Enter", Ui.Text["hint.apply"]);
            }
        }

        /// <inheritdoc/>
        protected override void RenderControl(ISurface surface, bool focused)
        {
            ArgumentNullException.ThrowIfNull(surface);
            Pull();
            CellStyle line = Ui.Style(focused ? Tone.Accent : Tone.Muted);
            _Field.ApplyTheme(Ui.Theme);
            _Field.NormalStyle = Ui.Theme.Text.WithAttribute(CellAttributes.Underline, true);
            _Field.PlaceholderStyle = Ui.Style(Tone.Muted).WithAttribute(CellAttributes.Underline, true);
            _Field.IsFocused = focused;
            surface.DrawText(0, 0, "[", line);
            surface.DrawText(surface.Size.Width - 1, 0, "]", line);
            _Field.Render(new ClipSurface(surface, new Rect(1, 0, surface.Size.Width - 2, 1), new Rect(0, 0, surface.Size.Width, 1)));
        }

        private void Pull()
        {
            string value = SafeText.OneLine(_Get());
            if (!string.Equals(_Field.Value, value, StringComparison.Ordinal))
            {
                _Field.Value = value;
            }
        }

        private void Push()
        {
            if (!string.Equals(_Get() ?? string.Empty, _Field.Value, StringComparison.Ordinal))
            {
                _Set(_Field.Value);
            }
        }
    }
}
