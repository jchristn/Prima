namespace Prima.Tui.Pages
{
    using System;
    using System.Collections.Generic;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Unicode;

    /// <summary>
    /// Something that is on or off.
    /// </summary>
    public sealed class ToggleRow : Row
    {
        private readonly string _Label;
        private readonly Func<bool> _Get;
        private readonly Action<bool> _Set;

        /// <summary>
        /// Initializes a new instance of the <see cref="ToggleRow"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="label">The label.</param>
        /// <param name="get">Reads the state.</param>
        /// <param name="set">Stores the state.</param>
        public ToggleRow(UiContext ui, string label, Func<bool> get, Action<bool> set)
            : base(ui)
        {
            ArgumentNullException.ThrowIfNull(label);
            ArgumentNullException.ThrowIfNull(get);
            ArgumentNullException.ThrowIfNull(set);
            _Label = label;
            _Get = get;
            _Set = set;
        }

        /// <summary>
        /// True to draw an arrow that opens more rows, false for a check box.
        /// </summary>
        public bool Expander { get; set; }

        /// <inheritdoc/>
        public override bool CanFocus
        {
            get { return IsVisible && IsEnabled; }
        }

        /// <inheritdoc/>
        public override int MeasureHeight(int width)
        {
            return 1;
        }

        /// <inheritdoc/>
        public override void Render(ISurface surface, bool focused)
        {
            ArgumentNullException.ThrowIfNull(surface);
            if (focused)
            {
                surface.DrawText(0, 0, Ui.Glyph("▌", ">"), Ui.Bold(Tone.Accent));
            }

            bool on = _Get();
            string mark = Expander
                ? (on ? Ui.Glyph("▾", "v") : Ui.Glyph("▸", ">")) + " "
                : on ? "[" + Ui.Glyph("✓", "x") + "] " : "[ ] ";
            CellStyle style = !IsEnabled ? Ui.Theme.Disabled : focused ? Ui.Bold(Tone.Accent) : Ui.Style(Tone.Normal);
            CellStyle markStyle = on && IsEnabled && !Expander ? Ui.Bold(Tone.Accent) : style;
            int x = 2 + surface.DrawText(2, 0, mark, markStyle);
            surface.DrawText(x, 0, TextFit.Ellipsize(_Label, surface.Size.Width - x), style);
        }

        /// <inheritdoc/>
        public override bool HandleKey(KeyEvent key)
        {
            if (key.Code == KeyCode.Enter || (key.Code == KeyCode.Character && key.Rune == ' '))
            {
                _Set(!_Get());
                return true;
            }

            if (Expander && (key.Code == KeyCode.Right || key.Code == KeyCode.Left))
            {
                _Set(key.Code == KeyCode.Right);
                return true;
            }

            return false;
        }

        /// <inheritdoc/>
        public override bool HandleMouse(MouseEvent mouse)
        {
            ArgumentNullException.ThrowIfNull(mouse);
            if (mouse.Kind != MouseEventKind.Press || mouse.Button != MouseButton.Left)
            {
                return false;
            }

            _Set(!_Get());
            return true;
        }

        /// <inheritdoc/>
        public override IEnumerable<KeyHint> GetHints()
        {
            yield return new KeyHint("Space", Ui.Text[Expander ? "hint.expand" : "hint.toggle"]);
        }
    }
}
