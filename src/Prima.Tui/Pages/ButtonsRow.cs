namespace Prima.Tui.Pages
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Unicode;

    /// <summary>
    /// Buttons next to each other. Left and Right move between them. They wrap when the page is narrow.
    /// </summary>
    public sealed class ButtonsRow : Row
    {
        private readonly IReadOnlyList<ScreenAction> _Actions;
        private ScreenAction? _Current;
        private int _Width = 80;

        /// <summary>
        /// Initializes a new instance of the <see cref="ButtonsRow"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="actions">The buttons.</param>
        public ButtonsRow(UiContext ui, IReadOnlyList<ScreenAction> actions)
            : base(ui)
        {
            ArgumentNullException.ThrowIfNull(actions);
            _Actions = actions;
        }

        /// <summary>
        /// The buttons.
        /// </summary>
        public IReadOnlyList<ScreenAction> Actions
        {
            get { return _Actions; }
        }

        /// <summary>
        /// The button that Enter presses.
        /// </summary>
        public ScreenAction? Current
        {
            get
            {
                if (_Current == null || !_Current.IsEnabled)
                {
                    _Current = _Actions.FirstOrDefault(action => action.IsEnabled);
                }

                return _Current;
            }
        }

        /// <inheritdoc/>
        public override bool CanFocus
        {
            get { return IsVisible && Current != null; }
        }

        /// <inheritdoc/>
        public override int FocusLine
        {
            get
            {
                ScreenAction? current = Current;
                return current == null ? 0 : Place(_Width).First(pair => pair.Value == current).Key.Y;
            }
        }

        /// <inheritdoc/>
        public override int MeasureHeight(int width)
        {
            _Width = width;
            return Place(width).Select(pair => pair.Key.Y + 1).DefaultIfEmpty(0).Max();
        }

        /// <inheritdoc/>
        public override void Render(ISurface surface, bool focused)
        {
            ArgumentNullException.ThrowIfNull(surface);
            foreach (KeyValuePair<Rect, ScreenAction> placed in Place(surface.Size.Width))
            {
                ScreenAction action = placed.Value;
                CellStyle style = !action.IsEnabled ? Ui.Theme.Disabled
                    : focused && action == Current ? Ui.Theme.Selection.WithAttribute(CellAttributes.Bold, true)
                    : action.Primary ? Ui.Bold(Tone.Accent)
                    : Ui.Style(Tone.Normal);
                surface.DrawText(placed.Key.X, placed.Key.Y, TextFit.Ellipsize(Caption(action), surface.Size.Width - placed.Key.X), style);
            }
        }

        /// <inheritdoc/>
        public override bool HandleKey(KeyEvent key)
        {
            if (key.Code == KeyCode.Enter || (key.Code == KeyCode.Character && key.Rune == ' '))
            {
                return Current != null && Current.TryRun();
            }

            if (key.Code != KeyCode.Left && key.Code != KeyCode.Right)
            {
                return false;
            }

            List<ScreenAction> usable = _Actions.Where(action => action.IsEnabled).ToList();
            int index = Current == null ? -1 : usable.IndexOf(Current);
            int next = index + (key.Code == KeyCode.Right ? 1 : -1);
            if (next >= 0 && next < usable.Count)
            {
                _Current = usable[next];
            }

            return true;
        }

        /// <inheritdoc/>
        public override bool HandleMouse(MouseEvent mouse)
        {
            ArgumentNullException.ThrowIfNull(mouse);
            if (mouse.Kind != MouseEventKind.Press || mouse.Button != MouseButton.Left)
            {
                return false;
            }

            foreach (KeyValuePair<Rect, ScreenAction> placed in Place(_Width))
            {
                if (placed.Key.Contains(new Point(mouse.X, mouse.Y)) && placed.Value.IsEnabled)
                {
                    _Current = placed.Value;
                    return placed.Value.TryRun();
                }
            }

            return false;
        }

        /// <inheritdoc/>
        public override IEnumerable<KeyHint> GetHints()
        {
            if (Current != null)
            {
                yield return new KeyHint("Enter", Current.Label);
            }

            if (_Actions.Count(action => action.IsEnabled) > 1)
            {
                yield return new KeyHint(Ui.Glyph("←→", "Left/Right"), Ui.Text["hint.select"]);
            }
        }

        private static string Caption(ScreenAction action)
        {
            return "[ " + action.Label + " ]";
        }

        private List<KeyValuePair<Rect, ScreenAction>> Place(int width)
        {
            List<KeyValuePair<Rect, ScreenAction>> placed = new List<KeyValuePair<Rect, ScreenAction>>();
            int x = 2;
            int y = 0;
            foreach (ScreenAction action in _Actions.Where(candidate => candidate.IsVisible))
            {
                int size = TextFit.Width(Caption(action));
                if (x > 2 && x + size > width)
                {
                    x = 2;
                    y++;
                }

                placed.Add(new KeyValuePair<Rect, ScreenAction>(new Rect(x, y, size, 1), action));
                x += size + 1;
            }

            return placed;
        }
    }
}
