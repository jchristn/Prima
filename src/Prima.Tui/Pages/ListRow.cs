namespace Prima.Tui.Pages
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Prima.Tui.Text;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Unicode;

    /// <summary>
    /// A table of items with one selected.
    /// </summary>
    /// <typeparam name="T">The item type.</typeparam>
    public sealed class ListRow<T> : Row
        where T : class
    {
        private readonly Func<IReadOnlyList<T>> _Items;
        private readonly IReadOnlyList<ListColumn<T>> _Columns;
        private T? _Selected;
        private int _Index;
        private int _Top;
        private int _Height = 5;

        /// <summary>
        /// Initializes a new instance of the <see cref="ListRow{T}"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="items">Supplies the items.</param>
        /// <param name="columns">The columns.</param>
        public ListRow(UiContext ui, Func<IReadOnlyList<T>> items, IReadOnlyList<ListColumn<T>> columns)
            : base(ui)
        {
            ArgumentNullException.ThrowIfNull(items);
            ArgumentNullException.ThrowIfNull(columns);
            _Items = items;
            _Columns = columns;
        }

        /// <summary>
        /// The most lines to use when the list does not fill the page. Default 8, minimum 3 with the heading.
        /// </summary>
        public int MaxHeight { get; set; } = 8;

        /// <summary>
        /// Text shown while there are no items.
        /// </summary>
        public Func<string>? EmptyText { get; set; }

        /// <summary>
        /// Runs when Enter is pressed on an item.
        /// </summary>
        public Action<T>? Open { get; set; }

        /// <summary>
        /// What Enter does, for the key hints.
        /// </summary>
        public string? OpenHint { get; set; }

        /// <summary>
        /// Called when another item is selected.
        /// </summary>
        public Action<T?>? SelectionChanged { get; set; }

        /// <summary>
        /// The selected item, or null when the list is empty.
        /// </summary>
        public T? Selected
        {
            get
            {
                Sync();
                return _Selected;
            }

            set
            {
                _Selected = value;
                Sync();
            }
        }

        /// <inheritdoc/>
        public override bool CanFocus
        {
            get { return IsVisible && _Items().Count > 0; }
        }

        /// <inheritdoc/>
        public override int FocusLine
        {
            get
            {
                Sync();
                return Math.Max(0, _Index - _Top) + 1;
            }
        }

        /// <inheritdoc/>
        public override int MeasureHeight(int width)
        {
            int count = _Items().Count;
            return count == 0 ? Math.Max(1, SafeText.Wrap(EmptyText?.Invoke(), width - 2).Count) : Math.Min(count + 1, Math.Max(3, MaxHeight));
        }

        /// <inheritdoc/>
        public override void Render(ISurface surface, bool focused)
        {
            ArgumentNullException.ThrowIfNull(surface);
            IReadOnlyList<T> items = _Items();
            int width = surface.Size.Width;
            if (items.Count == 0)
            {
                IReadOnlyList<string> empty = SafeText.Wrap(EmptyText?.Invoke(), width - 2);
                for (int i = 0; i < empty.Count; i++)
                {
                    surface.DrawText(2, i, empty[i], Ui.Style(Tone.Muted));
                }

                return;
            }

            _Height = Math.Max(1, surface.Size.Height - 1);
            Sync();
            List<ListColumn<T>> columns = _Columns.Where(column => width >= column.MinimumListWidth).ToList();
            int flexible = columns.Count(column => column.Width == 0);
            int available = width - 3 - columns.Sum(column => column.Width) - columns.Count;
            int share = flexible == 0 ? 0 : Math.Max(6, available / flexible);

            int x = 2;
            foreach (ListColumn<T> column in columns)
            {
                int size = column.Width == 0 ? share : column.Width;
                surface.DrawText(x, 0, Fit(column.Title, size, column.AlignRight), Ui.Style(Tone.Muted));
                x += size + 1;
            }

            for (int line = 0; line < _Height && _Top + line < items.Count; line++)
            {
                int index = _Top + line;
                bool selected = index == _Index;
                CellStyle rowStyle = selected && focused ? Ui.Theme.Selection : Ui.Style(Tone.Normal);
                if (selected && focused)
                {
                    surface.Fill(new Rect(1, line + 1, width - 2, 1), Cell.Blank(rowStyle));
                }

                if (selected)
                {
                    surface.DrawText(0, line + 1, Ui.Glyph("▌", ">"), Ui.Bold(focused ? Tone.Accent : Tone.Muted));
                }

                x = 2;
                foreach (ListColumn<T> column in columns)
                {
                    int size = column.Width == 0 ? share : column.Width;
                    CellStyle style = selected && focused ? rowStyle : column.Tone == null ? (selected ? Ui.Bold(Tone.Normal) : rowStyle) : Ui.Style(column.Tone(items[index]));
                    surface.DrawText(x, line + 1, Fit(SafeText.OneLine(column.Value(items[index])), size, column.AlignRight), style);
                    x += size + 1;
                }
            }

            DrawScrollBar(surface, items.Count);
        }

        /// <inheritdoc/>
        public override bool HandleKey(KeyEvent key)
        {
            IReadOnlyList<T> items = _Items();
            Sync();
            switch (key.Code)
            {
                case KeyCode.Up:
                    return _Index > 0 && Move(items, _Index - 1);
                case KeyCode.Down:
                    return _Index < items.Count - 1 && Move(items, _Index + 1);
                case KeyCode.PageUp:
                    return Move(items, _Index - _Height);
                case KeyCode.PageDown:
                    return Move(items, _Index + _Height);
                case KeyCode.Home:
                    return Move(items, 0);
                case KeyCode.End:
                    return Move(items, items.Count - 1);
                case KeyCode.Enter when Open != null && _Selected != null:
                    Open(_Selected);
                    return true;
                default:
                    return false;
            }
        }

        /// <inheritdoc/>
        public override bool HandleMouse(MouseEvent mouse)
        {
            ArgumentNullException.ThrowIfNull(mouse);
            IReadOnlyList<T> items = _Items();
            if (mouse.Kind == MouseEventKind.Wheel)
            {
                if (items.Count <= _Height)
                {
                    return false;
                }

                Move(items, _Index + (mouse.Button == MouseButton.WheelUp ? -1 : 1));
                return true;
            }

            if (mouse.Kind != MouseEventKind.Press || mouse.Button != MouseButton.Left || mouse.Y < 1 || _Top + mouse.Y - 1 >= items.Count)
            {
                return false;
            }

            Move(items, _Top + mouse.Y - 1);
            if (mouse.ClickCount == 2 && Open != null && _Selected != null)
            {
                Open(_Selected);
            }

            return true;
        }

        /// <inheritdoc/>
        public override IEnumerable<KeyHint> GetHints()
        {
            if (Open != null)
            {
                yield return new KeyHint("Enter", OpenHint ?? Ui.Text["hint.open"]);
            }

            yield return new KeyHint(Ui.Glyph("↑↓", "Up/Down"), Ui.Text["hint.select"]);
        }

        private static string Fit(string text, int width, bool alignRight)
        {
            string cut = TextFit.Ellipsize(text, width);
            return alignRight ? TextFit.PadLeft(cut, width) : cut;
        }

        private bool Move(IReadOnlyList<T> items, int index)
        {
            int next = Math.Clamp(index, 0, items.Count - 1);
            _Selected = items[next];
            Sync();
            return true;
        }

        // Lists are reloaded by replacing every item, so the selection falls back to the same position.
        private void Sync()
        {
            IReadOnlyList<T> items = _Items();
            T? before = _Selected;
            if (items.Count == 0)
            {
                _Selected = null;
                _Index = 0;
                _Top = 0;
            }
            else
            {
                int found = -1;
                for (int i = 0; i < items.Count && found < 0; i++)
                {
                    if (ReferenceEquals(items[i], _Selected))
                    {
                        found = i;
                    }
                }

                _Index = found >= 0 ? found : Math.Clamp(_Index, 0, items.Count - 1);
                _Selected = items[_Index];
                _Top = Math.Clamp(_Top, Math.Max(0, _Index - _Height + 1), _Index);
                _Top = Math.Min(_Top, Math.Max(0, items.Count - _Height));
            }

            if (!ReferenceEquals(before, _Selected))
            {
                SelectionChanged?.Invoke(_Selected);
            }
        }

        private void DrawScrollBar(ISurface surface, int count)
        {
            if (count <= _Height)
            {
                return;
            }

            int thumb = Math.Max(1, _Height * _Height / count);
            int start = (int)((long)_Top * (_Height - thumb) / Math.Max(1, count - _Height));
            for (int line = 0; line < _Height; line++)
            {
                bool on = line >= start && line < start + thumb;
                surface.DrawText(surface.Size.Width - 1, line + 1, on ? Ui.Glyph("┃", "#") : Ui.Glyph("│", "|"), Ui.Style(on ? Tone.Accent : Tone.Muted));
            }
        }
    }
}
