namespace Prima.Tui.Dialogs
{
    using System;
    using System.Collections.Generic;
    using Prima.Tui.Pages;
    using Prima.Tui.Text;
    using TUIKit;
    using TUIKit.Input;

    /// <summary>
    /// A log that is still growing, in a window over the screen. It keeps the newest lines in view until scrolled up.
    /// </summary>
    public sealed class LogDialog : PrimaDialog
    {
        private readonly Func<IReadOnlyList<string>> _Lines;
        private readonly Action? _Clear;
        private int _Top;
        private int _Height = 1;
        private int _Count;
        private bool _Follow = true;

        /// <summary>
        /// Initializes a new instance of the <see cref="LogDialog"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="title">The title.</param>
        /// <param name="lines">Supplies the lines of the log, read again at every redraw.</param>
        /// <param name="clear">Empties the log. Null when it cannot be emptied.</param>
        public LogDialog(UiContext ui, string title, Func<IReadOnlyList<string>> lines, Action? clear)
            : base(ui, title)
        {
            ArgumentNullException.ThrowIfNull(lines);
            _Lines = lines;
            _Clear = clear;
            MaxContentWidth = 120;
            MinContentWidth = 60;
            MaxContentHeight = 40;
            MinContentHeight = 10;
            FooterHint = Ui.Text[clear == null ? "dialog.log.hint" : "dialog.log.hint.clear"];
        }

        /// <inheritdoc/>
        protected override int MeasureContentWidth(int availableWidth)
        {
            return availableWidth;
        }

        /// <inheritdoc/>
        protected override int MeasureContentHeight(int contentWidth)
        {
            return Wrap(contentWidth).Count;
        }

        /// <inheritdoc/>
        protected override void RenderContent(ISurface content)
        {
            ArgumentNullException.ThrowIfNull(content);
            List<string> lines = Wrap(content.Size.Width);
            _Height = content.Size.Height;
            _Count = lines.Count;
            int last = Math.Max(0, _Count - _Height);
            if (_Follow || _Top >= last)
            {
                _Top = last;
                _Follow = true;
            }

            _Top = Math.Clamp(_Top, 0, last);
            if (lines.Count == 0)
            {
                content.DrawText(0, 0, Ui.Text["dialog.log.empty"], Ui.Style(Tone.Muted));
                return;
            }

            for (int i = 0; i < _Height && _Top + i < lines.Count; i++)
            {
                content.DrawText(0, i, lines[_Top + i], Ui.Style(Tone.Normal));
            }

            if (_Top + _Height < lines.Count)
            {
                content.DrawText(content.Size.Width - 1, _Height - 1, Ui.Glyph("\u2193", "v"), Ui.Bold(Tone.Accent));
            }
        }

        /// <inheritdoc/>
        protected override void OnKey(KeyEvent key)
        {
            switch (key.Code)
            {
                case KeyCode.Up:
                    Scroll(-1);
                    break;
                case KeyCode.Down:
                    Scroll(1);
                    break;
                case KeyCode.PageUp:
                    Scroll(-_Height);
                    break;
                case KeyCode.PageDown:
                case KeyCode.Character when key.Rune == ' ':
                    Scroll(_Height);
                    break;
                case KeyCode.Home:
                    _Follow = false;
                    _Top = 0;
                    break;
                case KeyCode.End:
                    _Follow = true;
                    break;
                case KeyCode.Character when (key.Rune == 'c' || key.Rune == 'C') && _Clear != null:
                    _Clear();
                    _Top = 0;
                    _Follow = true;
                    break;
                case KeyCode.Escape:
                case KeyCode.Enter:
                case KeyCode.F6:
                case KeyCode.Character when key.Rune == 'q':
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
                Scroll(mouse.Button == MouseButton.WheelUp ? -3 : 3);
            }
        }

        private void Scroll(int lines)
        {
            _Top = Math.Clamp(_Top + lines, 0, Math.Max(0, _Count - _Height));
            _Follow = _Top >= _Count - _Height;
        }

        private List<string> Wrap(int width)
        {
            List<string> wrapped = new List<string>();
            foreach (string line in _Lines())
            {
                wrapped.AddRange(SafeText.Wrap(line, Math.Max(1, width)));
            }

            return wrapped;
        }
    }
}
