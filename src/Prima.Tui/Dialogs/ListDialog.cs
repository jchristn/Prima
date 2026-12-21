namespace Prima.Tui.Dialogs
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Prima.Tui.Pages;
    using Prima.Tui.Text;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Unicode;

    /// <summary>
    /// A list to choose from. Typing narrows it. The result is the index of the choice, or null when it was dismissed.
    /// </summary>
    public sealed class ListDialog : PrimaDialog
    {
        private readonly IReadOnlyList<ListEntry> _Entries;
        private readonly string _Message;
        private string _Filter = string.Empty;
        private List<int> _Matches;
        private int _Current;
        private int _Top;
        private int _ListTop;
        private int _Height = 1;

        /// <summary>
        /// Initializes a new instance of the <see cref="ListDialog"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="title">The title.</param>
        /// <param name="message">Text above the list. Empty for none.</param>
        /// <param name="entries">The entries.</param>
        /// <param name="selected">The index that is selected first, or -1.</param>
        public ListDialog(UiContext ui, string title, string message, IReadOnlyList<ListEntry> entries, int selected)
            : base(ui, title)
        {
            ArgumentNullException.ThrowIfNull(message);
            ArgumentNullException.ThrowIfNull(entries);
            _Entries = entries;
            _Message = message;
            _Matches = Enumerable.Range(0, entries.Count).ToList();
            _Current = Math.Max(0, selected);
            FooterHint = Ui.Text["dialog.list.hint"];
        }

        /// <summary>
        /// The entries.
        /// </summary>
        public IReadOnlyList<ListEntry> Entries
        {
            get { return _Entries; }
        }

        /// <summary>
        /// What was typed to narrow the list.
        /// </summary>
        public string Filter
        {
            get { return _Filter; }
        }

        /// <inheritdoc/>
        public override bool HandlePaste(string text)
        {
            SetFilter(_Filter + SafeText.OneLine(text));
            return true;
        }

        /// <inheritdoc/>
        protected override int MeasureContentWidth(int availableWidth)
        {
            int entries = _Entries.Select(entry => TextFit.Width(entry.Label) + (entry.Detail.Length > 0 ? TextFit.Width(entry.Detail) + 3 : 0) + 4).DefaultIfEmpty(0).Max();
            return Math.Max(40, Math.Max(entries, Widest(SafeText.Wrap(_Message, 60))));
        }

        /// <inheritdoc/>
        protected override int MeasureContentHeight(int contentWidth)
        {
            int message = SafeText.Wrap(_Message, contentWidth).Count;
            return (message > 0 ? message + 1 : 0) + 2 + Math.Clamp(_Entries.Count, 1, 14);
        }

        /// <inheritdoc/>
        protected override void RenderContent(ISurface content)
        {
            ArgumentNullException.ThrowIfNull(content);
            int y = 0;
            int width = content.Size.Width;
            IReadOnlyList<string> message = SafeText.Wrap(_Message, width);
            foreach (string line in message)
            {
                content.DrawText(0, y++, line, Ui.Style(Tone.Normal));
            }

            y += message.Count > 0 ? 1 : 0;
            int x = content.DrawText(0, y, Ui.Glyph("›", ">") + " ", Ui.Style(Tone.Accent));
            x += content.DrawText(x, y, _Filter, Ui.Style(Tone.Normal));
            content.DrawText(x, y, Ui.Glyph("▏", "_"), Ui.Style(Tone.Accent));
            if (_Filter.Length == 0)
            {
                content.DrawText(x + 1, y, Ui.Text["dialog.list.filter"], Ui.Style(Tone.Muted));
            }

            y += 2;
            _ListTop = y;
            _Height = Math.Max(1, content.Size.Height - y);
            _Top = Math.Clamp(_Top, Math.Max(0, _Current - _Height + 1), Math.Max(0, _Current));
            _Top = Math.Min(_Top, Math.Max(0, _Matches.Count - _Height));
            if (_Matches.Count == 0)
            {
                content.DrawText(2, y, Ui.Text["dialog.list.none"], Ui.Style(Tone.Muted));
            }

            for (int i = 0; i < _Height && _Top + i < _Matches.Count; i++)
            {
                bool selected = _Top + i == _Current;
                ListEntry entry = _Entries[_Matches[_Top + i]];
                CellStyle style = selected ? Ui.Theme.Selection : Ui.Style(Tone.Normal);
                if (selected)
                {
                    content.Fill(new Rect(0, y + i, width, 1), Cell.Blank(style));
                }

                int detail = TextFit.Width(entry.Detail);
                content.DrawText(2, y + i, TextFit.Ellipsize(entry.Label, width - 3 - (detail > 0 ? detail + 2 : 0)), style);
                content.DrawText(width - 1 - detail, y + i, entry.Detail, selected ? style : Ui.Style(Tone.Muted));
            }

            if (_Top + _Height < _Matches.Count)
            {
                content.DrawText(0, y + _Height - 1, Ui.Glyph("↓", "v"), Ui.Style(Tone.Accent));
            }

            if (_Top > 0)
            {
                content.DrawText(0, y, Ui.Glyph("↑", "^"), Ui.Style(Tone.Accent));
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
                    Choose();
                    break;
                case KeyCode.Up:
                    Move(_Current - 1);
                    break;
                case KeyCode.Down:
                    Move(_Current + 1);
                    break;
                case KeyCode.PageUp:
                    Move(_Current - _Height);
                    break;
                case KeyCode.PageDown:
                    Move(_Current + _Height);
                    break;
                case KeyCode.Home:
                    Move(0);
                    break;
                case KeyCode.End:
                    Move(int.MaxValue);
                    break;
                case KeyCode.Backspace when _Filter.Length > 0:
                    SetFilter(_Filter.Substring(0, TextFit.PreviousBoundary(_Filter, _Filter.Length)));
                    break;
                case KeyCode.Character when (key.Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt)) == 0:
                    SetFilter(_Filter + key.AsText());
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
                Move(_Current + (mouse.Button == MouseButton.WheelUp ? -1 : 1));
                return;
            }

            int index = _Top + mouse.Y - _ListTop;
            if (mouse.Kind == MouseEventKind.Press && mouse.Button == MouseButton.Left && mouse.Y >= _ListTop && index < _Matches.Count)
            {
                _Current = index;
                Choose();
            }
        }

        private void Choose()
        {
            if (_Matches.Count > 0)
            {
                Close(_Matches[_Current]);
            }
        }

        private void Move(int index)
        {
            _Current = Math.Clamp(index, 0, Math.Max(0, _Matches.Count - 1));
        }

        private void SetFilter(string filter)
        {
            _Filter = filter;
            string[] words = filter.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            _Matches = Enumerable.Range(0, _Entries.Count)
                .Where(index => words.All(word => (_Entries[index].Label + " " + _Entries[index].Detail).Contains(word, StringComparison.CurrentCultureIgnoreCase)))
                .ToList();
            _Current = 0;
        }
    }
}
