namespace Prima.Tui.Dialogs
{
    using System;
    using System.Collections.Generic;
    using Prima.Tui.Pages;
    using Prima.Tui.Text;
    using TUIKit;
    using TUIKit.Input;

    /// <summary>
    /// Text to read. It scrolls when it is long.
    /// </summary>
    public sealed class TextDialog : PrimaDialog
    {
        private readonly string _Text;
        private int _Top;
        private int _Height = 1;
        private int _Count = 1;

        /// <summary>
        /// Initializes a new instance of the <see cref="TextDialog"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="title">The title.</param>
        /// <param name="text">The text.</param>
        public TextDialog(UiContext ui, string title, string text)
            : base(ui, title)
        {
            ArgumentNullException.ThrowIfNull(text);
            _Text = text;
            MinContentWidth = 50;
            FooterHint = Ui.Text["dialog.text.hint"];
        }

        /// <summary>
        /// The text.
        /// </summary>
        public string Text
        {
            get { return _Text; }
        }

        /// <inheritdoc/>
        protected override int MeasureContentWidth(int availableWidth)
        {
            return Widest(SafeText.Wrap(_Text, Math.Min(availableWidth, MaxContentWidth)));
        }

        /// <inheritdoc/>
        protected override int MeasureContentHeight(int contentWidth)
        {
            return SafeText.Wrap(_Text, contentWidth).Count;
        }

        /// <inheritdoc/>
        protected override void RenderContent(ISurface content)
        {
            ArgumentNullException.ThrowIfNull(content);
            IReadOnlyList<string> lines = SafeText.Wrap(_Text, content.Size.Width);
            _Height = content.Size.Height;
            _Count = lines.Count;
            _Top = Math.Clamp(_Top, 0, Math.Max(0, _Count - _Height));
            for (int i = 0; i < _Height && _Top + i < lines.Count; i++)
            {
                content.DrawText(0, i, lines[_Top + i], Ui.Style(Tone.Normal));
            }

            if (_Top + _Height < lines.Count)
            {
                content.DrawText(content.Size.Width - 1, _Height - 1, Ui.Glyph("↓", "v"), Ui.Bold(Tone.Accent));
            }
        }

        /// <inheritdoc/>
        protected override void OnKey(KeyEvent key)
        {
            switch (key.Code)
            {
                case KeyCode.Up:
                    _Top--;
                    break;
                case KeyCode.Down:
                    _Top++;
                    break;
                case KeyCode.PageUp:
                    _Top -= _Height;
                    break;
                case KeyCode.PageDown:
                case KeyCode.Character when key.Rune == ' ':
                    _Top += _Height;
                    break;
                case KeyCode.Home:
                    _Top = 0;
                    break;
                case KeyCode.End:
                    _Top = _Count;
                    break;
                case KeyCode.Escape:
                case KeyCode.Enter:
                case KeyCode.F1:
                case KeyCode.Character when key.Rune == 'q' || key.Rune == '?':
                    Close(null);
                    break;
                default:
                    break;
            }
        }

        /// <inheritdoc/>
        protected override void OnMouse(MouseEvent mouse)
        {
            ArgumentNullException.ThrowIfNull(mouse);
            if (mouse.Kind == MouseEventKind.Wheel)
            {
                _Top += mouse.Button == MouseButton.WheelUp ? -3 : 3;
            }
        }
    }
}
