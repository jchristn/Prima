namespace Prima.Tui.Dialogs
{
    using System;
    using System.Collections.Generic;
    using Prima.Tui.Pages;
    using Prima.Tui.Text;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Unicode;

    /// <summary>
    /// A message with buttons. The result is the index of the button, or null when it was dismissed.
    /// </summary>
    public sealed class MessageDialog : PrimaDialog
    {
        private readonly string _Message;
        private readonly IReadOnlyList<string> _Buttons;
        private int _Current;
        private int _Top;
        private int _MessageHeight = 1;
        private int _MessageLines = 1;

        /// <summary>
        /// Initializes a new instance of the <see cref="MessageDialog"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="title">The title.</param>
        /// <param name="message">The message.</param>
        /// <param name="buttons">The buttons, at least one.</param>
        /// <param name="selected">The button that is selected first.</param>
        /// <param name="tone">The tone of the frame.</param>
        public MessageDialog(UiContext ui, string title, string message, IReadOnlyList<string> buttons, int selected, Tone tone)
            : base(ui, title, tone)
        {
            ArgumentNullException.ThrowIfNull(message);
            ArgumentNullException.ThrowIfNull(buttons);
            ArgumentOutOfRangeException.ThrowIfZero(buttons.Count);
            _Message = message;
            _Buttons = buttons;
            _Current = Math.Clamp(selected, 0, buttons.Count - 1);
        }

        /// <summary>
        /// The message.
        /// </summary>
        public string Message
        {
            get { return _Message; }
        }

        /// <summary>
        /// The buttons.
        /// </summary>
        public IReadOnlyList<string> Buttons
        {
            get { return _Buttons; }
        }

        /// <inheritdoc/>
        protected override int MeasureContentWidth(int availableWidth)
        {
            return Math.Max(Widest(SafeText.Wrap(_Message, Math.Min(availableWidth, MaxContentWidth))), ButtonsWidth());
        }

        /// <inheritdoc/>
        protected override int MeasureContentHeight(int contentWidth)
        {
            return SafeText.Wrap(_Message, contentWidth).Count + 1 + (Stacked(contentWidth) ? _Buttons.Count : 1);
        }

        /// <inheritdoc/>
        protected override void RenderContent(ISurface content)
        {
            ArgumentNullException.ThrowIfNull(content);
            IReadOnlyList<string> lines = SafeText.Wrap(_Message, content.Size.Width);
            int buttonLines = Stacked(content.Size.Width) ? _Buttons.Count : 1;
            _MessageLines = lines.Count;
            _MessageHeight = Math.Max(1, content.Size.Height - buttonLines - 1);
            _Top = Math.Clamp(_Top, 0, Math.Max(0, lines.Count - _MessageHeight));
            for (int i = 0; i < _MessageHeight && _Top + i < lines.Count; i++)
            {
                content.DrawText(0, i, lines[_Top + i], Ui.Style(Tone.Normal));
            }

            if (_Top + _MessageHeight < lines.Count)
            {
                content.DrawText(content.Size.Width - 1, _MessageHeight - 1, Ui.Glyph("↓", "v"), Ui.Style(Tone.Accent));
            }

            foreach (KeyValuePair<Rect, int> button in Place(content.Size))
            {
                CellStyle style = button.Value == _Current ? Ui.Theme.Selection.WithAttribute(CellAttributes.Bold, true) : Ui.Style(Tone.Normal);
                content.DrawText(button.Key.X, button.Key.Y, TextFit.Ellipsize(Caption(button.Value), button.Key.Width), style);
            }
        }

        /// <inheritdoc/>
        protected override void OnKey(KeyEvent key)
        {
            switch (key.Code)
            {
                case KeyCode.Escape:
                    Close(null);
                    break;
                case KeyCode.Enter:
                    Close(_Current);
                    break;
                case KeyCode.Character when key.Rune == ' ':
                    Close(_Current);
                    break;
                case KeyCode.Left:
                    _Current = Math.Max(0, _Current - 1);
                    break;
                case KeyCode.Right:
                    _Current = Math.Min(_Buttons.Count - 1, _Current + 1);
                    break;
                case KeyCode.Tab:
                    _Current = (_Current + ((key.Modifiers & KeyModifiers.Shift) != 0 ? _Buttons.Count - 1 : 1)) % _Buttons.Count;
                    break;
                case KeyCode.Up:
                    Vertical(-1);
                    break;
                case KeyCode.Down:
                    Vertical(1);
                    break;
                case KeyCode.PageUp:
                    _Top -= _MessageHeight;
                    break;
                case KeyCode.PageDown:
                    _Top += _MessageHeight;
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
                _Top += mouse.Button == MouseButton.WheelUp ? -1 : 1;
                return;
            }

            if (mouse.Kind != MouseEventKind.Press || mouse.Button != MouseButton.Left)
            {
                return;
            }

            foreach (KeyValuePair<Rect, int> button in Place(ContentBounds.Size))
            {
                if (button.Key.Contains(new Point(mouse.X, mouse.Y)))
                {
                    Close(button.Value);
                    return;
                }
            }
        }

        private void Vertical(int direction)
        {
            if (_MessageLines > _MessageHeight)
            {
                _Top += direction;
            }
            else
            {
                _Current = Math.Clamp(_Current + direction, 0, _Buttons.Count - 1);
            }
        }

        private string Caption(int index)
        {
            return "[ " + SafeText.OneLine(_Buttons[index]) + " ]";
        }

        private int ButtonsWidth()
        {
            int width = _Buttons.Count - 1;
            for (int i = 0; i < _Buttons.Count; i++)
            {
                width += TextFit.Width(Caption(i));
            }

            return width;
        }

        private bool Stacked(int width)
        {
            return ButtonsWidth() > width;
        }

        private List<KeyValuePair<Rect, int>> Place(Size size)
        {
            List<KeyValuePair<Rect, int>> placed = new List<KeyValuePair<Rect, int>>();
            bool stacked = Stacked(size.Width);
            int x = stacked ? 0 : size.Width - ButtonsWidth();
            for (int i = 0; i < _Buttons.Count; i++)
            {
                int width = Math.Min(size.Width, TextFit.Width(Caption(i)));
                placed.Add(new KeyValuePair<Rect, int>(new Rect(x, stacked ? size.Height - _Buttons.Count + i : size.Height - 1, width, 1), i));
                x += stacked ? 0 : width + 1;
            }

            return placed;
        }
    }
}
