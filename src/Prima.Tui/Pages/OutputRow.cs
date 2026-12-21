namespace Prima.Tui.Pages
{
    using System;
    using System.Collections.Generic;
    using Prima.Tui.Text;
    using TUIKit;
    using TUIKit.Input;

    /// <summary>
    /// Text that can be long. It scrolls, and follows the end while text is added unless the user scrolled up.
    /// </summary>
    public sealed class OutputRow : Row
    {
        private readonly Func<string?> _Text;
        private IReadOnlyList<string> _Lines = Array.Empty<string>();
        private string? _CachedText;
        private int _CachedWidth;
        private int _Top;
        private int _Height = 3;
        private bool _Follow;

        /// <summary>
        /// Initializes a new instance of the <see cref="OutputRow"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="text">Supplies the text.</param>
        /// <param name="follow">True to start at the end and stay there.</param>
        public OutputRow(UiContext ui, Func<string?> text, bool follow)
            : base(ui)
        {
            ArgumentNullException.ThrowIfNull(text);
            _Text = text;
            FollowsEnd = follow;
            _Follow = follow;
        }

        /// <summary>
        /// True when the row follows the end of the text.
        /// </summary>
        public bool FollowsEnd { get; }

        /// <summary>
        /// The number of text lines. Default 6, minimum 1.
        /// </summary>
        public int Lines { get; set; } = 6;

        /// <summary>
        /// Text shown while there is none.
        /// </summary>
        public string Placeholder { get; set; } = string.Empty;

        /// <inheritdoc/>
        public override bool CanFocus
        {
            get { return IsVisible && !string.IsNullOrEmpty(_Text()); }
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
            surface.DrawBox(new Rect(1, 0, surface.Size.Width - 1, surface.Size.Height), focused ? Ui.Style(Tone.Accent) : Ui.Theme.Border, Ui.Border);
            int width = surface.Size.Width - 5;
            _Height = Math.Max(1, surface.Size.Height - 2);
            string text = _Text() ?? string.Empty;
            if (!string.Equals(text, _CachedText, StringComparison.Ordinal) || width != _CachedWidth)
            {
                _Lines = SafeText.Wrap(text, width);
                _CachedText = text;
                _CachedWidth = width;
            }

            if (_Lines.Count == 0)
            {
                surface.DrawText(3, 1, TUIKit.Unicode.TextFit.Ellipsize(Placeholder, width), Ui.Style(Tone.Muted));
                return;
            }

            int last = Math.Max(0, _Lines.Count - _Height);
            _Top = _Follow ? last : Math.Clamp(_Top, 0, last);
            for (int i = 0; i < _Height && _Top + i < _Lines.Count; i++)
            {
                surface.DrawText(3, i + 1, _Lines[_Top + i], Ui.Style(Tone.Normal));
            }

            if (last > 0)
            {
                string position = " " + Ui.Text.Format("output.position", Math.Min(_Lines.Count, _Top + _Height), _Lines.Count) + " ";
                surface.DrawText(Math.Max(3, surface.Size.Width - 3 - position.Length), surface.Size.Height - 1, position, Ui.Style(Tone.Muted));
            }
        }

        /// <inheritdoc/>
        public override bool HandleKey(KeyEvent key)
        {
            int last = Math.Max(0, _Lines.Count - _Height);
            switch (key.Code)
            {
                case KeyCode.Up:
                    return _Top > 0 && ScrollTo(_Top - 1, last);
                case KeyCode.Down:
                    return _Top < last && ScrollTo(_Top + 1, last);
                case KeyCode.PageUp:
                    return _Top > 0 && ScrollTo(_Top - _Height, last);
                case KeyCode.PageDown:
                    return _Top < last && ScrollTo(_Top + _Height, last);
                case KeyCode.Home:
                    return ScrollTo(0, last);
                case KeyCode.End:
                    return ScrollTo(last, last);
                default:
                    return false;
            }
        }

        /// <inheritdoc/>
        public override bool HandleMouse(MouseEvent mouse)
        {
            ArgumentNullException.ThrowIfNull(mouse);
            if (mouse.Kind != MouseEventKind.Wheel || _Lines.Count <= _Height)
            {
                return false;
            }

            return ScrollTo(_Top + (mouse.Button == MouseButton.WheelUp ? -3 : 3), _Lines.Count - _Height);
        }

        /// <inheritdoc/>
        public override IEnumerable<KeyHint> GetHints()
        {
            if (_Lines.Count > _Height)
            {
                yield return new KeyHint(Ui.Glyph("↑↓", "Up/Down"), Ui.Text["hint.scroll"]);
            }
        }

        private bool ScrollTo(int top, int last)
        {
            _Top = Math.Clamp(top, 0, last);
            _Follow = FollowsEnd && _Top == last;
            return true;
        }
    }
}
