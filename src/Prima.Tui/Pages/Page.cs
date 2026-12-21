namespace Prima.Tui.Pages
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Runtime.CompilerServices;
    using System.Text.RegularExpressions;
    using System.Windows.Input;
    using Prima.Tui.Text;
    using Prima.Workbench.Models;
    using Prima.Workbench.ViewModels;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Unicode;

    /// <summary>
    /// A screen: sections of rows that scroll, with one row in focus. Wide pages get a second column.
    /// </summary>
    /// <remarks>
    /// Screens derive from this class and describe themselves in their constructor. Fields and actions are written as
    /// lambdas on a variable called "vm". The names used there are recorded in <see cref="Coverage"/>, which the parity
    /// test compares with what the desktop app offers.
    /// </remarks>
    public abstract class Page
    {
        #region Public-Members

        /// <summary>
        /// Pages at least this wide get a second column.
        /// </summary>
        public const int TwoColumnWidth = 116;

        /// <summary>
        /// The widest a single column gets, so that lines stay readable.
        /// </summary>
        public const int MaxColumnWidth = 110;

        /// <summary>
        /// The screen's navigation key.
        /// </summary>
        public string Key { get; }

        /// <summary>
        /// The view model behind the screen.
        /// </summary>
        public ViewModelBase ViewModel { get; }

        /// <summary>
        /// The heading.
        /// </summary>
        public string Title
        {
            get { return Ui.Text["screen." + Key]; }
        }

        /// <summary>
        /// The sections.
        /// </summary>
        public IReadOnlyList<PageSection> Sections
        {
            get { return _Sections; }
        }

        /// <summary>
        /// All actions, for the keys and the command palette.
        /// </summary>
        public IReadOnlyList<ScreenAction> Actions
        {
            get { return _Actions; }
        }

        /// <summary>
        /// The view model members this screen offers, as "Type.Member".
        /// </summary>
        public IReadOnlyCollection<string> Coverage
        {
            get { return _Coverage; }
        }

        /// <summary>
        /// The row with the focus.
        /// </summary>
        public Row? FocusedRow
        {
            get
            {
                RepairFocus();
                return _Focused;
            }
        }

        /// <summary>
        /// The rows that can take the focus now, in order.
        /// </summary>
        public IReadOnlyList<Row> FocusableRows
        {
            get
            {
                return _Sections.Where(section => !section.Side && section.IsVisible)
                    .Concat(_Sections.Where(section => section.Side && section.IsVisible))
                    .SelectMany(section => section.Rows)
                    .Where(row => row.IsVisible && row.CanFocus)
                    .ToList();
            }
        }

        /// <summary>
        /// The first line that is shown.
        /// </summary>
        public int ScrollOffset { get; private set; }

        /// <summary>
        /// True when content continues below what is shown.
        /// </summary>
        public bool HasMoreBelow
        {
            get { return ScrollOffset + _Viewport.Height < _ContentHeight; }
        }

        /// <summary>
        /// True when the page is wide enough for a second column.
        /// </summary>
        public bool HasTwoColumns
        {
            get { return _Viewport.Width >= TwoColumnWidth; }
        }

        #endregion

        #region Private-Members

        private static readonly Regex _MemberPattern = new Regex(@"\bvm\.([A-Za-z_][\w.]*)", RegexOptions.Compiled);

        private readonly List<PageSection> _Sections = new List<PageSection>();
        private readonly List<ScreenAction> _Actions = new List<ScreenAction>();
        private readonly HashSet<string> _Coverage = new HashSet<string>(StringComparer.Ordinal);
        private Row? _Focused;
        private int _FocusIndex;
        private bool _HasFocus;
        private bool _Reveal;
        private bool _Moved;
        private Size _Viewport = new Size(80, 20);
        private int _ContentHeight;
        private IReadOnlyList<PlacedRow> _Placed = Array.Empty<PlacedRow>();

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="Page"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="key">The navigation key.</param>
        /// <param name="viewModel">The view model.</param>
        protected Page(UiContext ui, string key, ViewModelBase viewModel)
        {
            ArgumentNullException.ThrowIfNull(ui);
            ArgumentException.ThrowIfNullOrEmpty(key);
            ArgumentNullException.ThrowIfNull(viewModel);
            Ui = ui;
            Key = key;
            ViewModel = viewModel;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Goes back one step inside the page, such as closing details.
        /// </summary>
        /// <returns>True when there was something to close.</returns>
        public virtual bool GoBack()
        {
            return false;
        }

        /// <summary>
        /// Tells the page whether the keyboard is on it.
        /// </summary>
        /// <param name="focused">True when it is.</param>
        public void SetFocused(bool focused)
        {
            if (_HasFocus == focused)
            {
                return;
            }

            _HasFocus = focused;
            RepairFocus();
            _Focused?.OnFocusChanged(focused);
            _Reveal = focused;
        }

        /// <summary>
        /// Moves the focus to a row.
        /// </summary>
        /// <param name="row">The row. Ignored when it cannot take the focus now.</param>
        public void Focus(Row row)
        {
            ArgumentNullException.ThrowIfNull(row);
            IReadOnlyList<Row> rows = FocusableRows;
            for (int i = 0; i < rows.Count; i++)
            {
                if (ReferenceEquals(rows[i], row))
                {
                    SetFocusedRow(rows, i);
                }
            }
        }

        /// <summary>
        /// Moves the focus to the row with a catalog key.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <returns>True when the row can take the focus.</returns>
        public bool FocusKey(string key)
        {
            _Moved = true;
            return FocusRow(key);
        }

        /// <summary>
        /// Handles a key.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <returns>True when the page used it.</returns>
        public bool HandleKey(KeyEvent key)
        {
            _Moved = true;
            RepairFocus();
            if (_Focused != null && _Focused.HandleKey(key))
            {
                _Reveal = true;
                return true;
            }

            KeyChord chord = KeyChord.FromKeyEvent(key);
            foreach (ScreenAction action in _Actions)
            {
                if (action.Chord.HasValue && action.Chord.Value.Equals(chord) && action.IsVisible)
                {
                    return action.TryRun();
                }
            }

            switch (key.Code)
            {
                case KeyCode.Tab:
                    return MoveFocus((key.Modifiers & KeyModifiers.Shift) != 0 ? -1 : 1, true);
                case KeyCode.Up:
                    return MoveFocus(-1, false) || ScrollBy(-1);
                case KeyCode.Down:
                case KeyCode.Enter:
                    return MoveFocus(1, false) || ScrollBy(1);
                case KeyCode.PageUp:
                    return MovePage(-1);
                case KeyCode.PageDown:
                    return MovePage(1);
                case KeyCode.Home:
                    ScrollOffset = 0;
                    return MoveTo(0);
                case KeyCode.End:
                    ScrollOffset = int.MaxValue;
                    return MoveTo(int.MaxValue);
                default:
                    return false;
            }
        }

        /// <summary>
        /// Handles the mouse.
        /// </summary>
        /// <param name="mouse">The event, in page coordinates.</param>
        /// <returns>True when the page used it.</returns>
        public bool HandleMouse(MouseEvent mouse)
        {
            ArgumentNullException.ThrowIfNull(mouse);
            _Moved = true;
            PlacedRow? hit = _Placed.FirstOrDefault(placed => placed.Row != null && placed.Bounds.Contains(new Point(mouse.X, mouse.Y + ScrollOffset)));
            if (hit != null)
            {
                if (mouse.Kind == MouseEventKind.Press && hit.Row!.CanFocus)
                {
                    Focus(hit.Row);
                    _Reveal = false;
                }

                MouseEvent local = new MouseEvent(mouse.Kind, mouse.Button, mouse.X - hit.Bounds.X, mouse.Y + ScrollOffset - hit.Bounds.Y, mouse.Modifiers, mouse.ClickCount);
                if (hit.Row!.HandleMouse(local))
                {
                    return true;
                }
            }

            if (mouse.Kind == MouseEventKind.Wheel)
            {
                ScrollBy(mouse.Button == MouseButton.WheelUp ? -3 : 3);
                return true;
            }

            return mouse.Kind == MouseEventKind.Press;
        }

        /// <summary>
        /// Takes pasted text.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <returns>True when a row used it.</returns>
        public bool HandlePaste(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            return FocusedRow != null && FocusedRow.HandlePaste(text);
        }

        /// <summary>
        /// Draws the page.
        /// </summary>
        /// <param name="surface">The page's area.</param>
        public void Render(ISurface surface)
        {
            ArgumentNullException.ThrowIfNull(surface);
            _Viewport = surface.Size;
            if (!_Moved && InitialFocus != null)
            {
                FocusRow(InitialFocus);
            }

            RepairFocus();
            Layout();
            if (_Reveal)
            {
                Reveal();
                _Reveal = false;
            }

            ScrollOffset = Math.Clamp(ScrollOffset, 0, Math.Max(0, _ContentHeight - _Viewport.Height));
            Rect clip = new Rect(0, 0, _Viewport.Width, _Viewport.Height);
            foreach (PlacedRow placed in _Placed)
            {
                Rect area = placed.Bounds.Offset(0, -ScrollOffset);
                if (area.Bottom <= 0 || area.Y >= _Viewport.Height)
                {
                    continue;
                }

                ClipSurface target = new ClipSurface(surface, area, clip);
                if (placed.Row == null)
                {
                    RenderHeading(target, placed.Title ?? string.Empty);
                }
                else
                {
                    placed.Row.Render(target, _HasFocus && ReferenceEquals(placed.Row, _Focused));
                }
            }
        }

        /// <summary>
        /// The keys that work now, the most useful first.
        /// </summary>
        /// <returns>The hints.</returns>
        public IEnumerable<KeyHint> GetHints()
        {
            foreach (ScreenAction action in _Actions.Where(action => action.Primary && action.IsEnabled && action.Chord.HasValue))
            {
                yield return new KeyHint(action.Chord!.Value, action.Label);
            }

            foreach (KeyHint hint in FocusedRow?.GetHints() ?? Array.Empty<KeyHint>())
            {
                yield return hint;
            }

            bool typing = FocusedRow?.AcceptsText == true;
            foreach (ScreenAction action in _Actions.Where(action => !action.Primary && action.IsEnabled && action.Chord.HasValue))
            {
                if (!typing || (!action.Chord!.Value.InsertsTextWhenTyping() && action.Chord.Value.Code != KeyCode.Delete))
                {
                    yield return new KeyHint(action.Chord!.Value, action.Label);
                }
            }
        }

        #endregion

        #region Protected-Methods

        /// <summary>
        /// Theme, text and loop.
        /// </summary>
        protected UiContext Ui { get; }

        /// <summary>
        /// The key of the row that has the focus when the page is opened. Null for the first one.
        /// </summary>
        protected string? InitialFocus { get; set; }

        /// <summary>
        /// Starts a section. Rows added afterwards go into it.
        /// </summary>
        /// <param name="key">The catalog key of the heading, or null for none.</param>
        /// <param name="visible">Whether the section is shown. Null means always.</param>
        /// <param name="side">True to place it in the right column when the page is wide.</param>
        /// <returns>The section.</returns>
        protected PageSection Section(string? key, Func<bool>? visible = null, bool side = false)
        {
            PageSection section = new PageSection(key == null ? string.Empty : Ui.Text[key], side, visible);
            _Sections.Add(section);
            return section;
        }

        /// <summary>
        /// Adds a row to the current section.
        /// </summary>
        /// <typeparam name="TRow">The row type.</typeparam>
        /// <param name="row">The row.</param>
        /// <returns>The row.</returns>
        protected TRow Add<TRow>(TRow row)
            where TRow : Row
        {
            ArgumentNullException.ThrowIfNull(row);
            if (_Sections.Count == 0)
            {
                Section(null);
            }

            _Sections[_Sections.Count - 1].Rows.Add(row);
            return row;
        }

        /// <summary>
        /// Adds fixed text.
        /// </summary>
        /// <param name="key">The catalog key.</param>
        /// <param name="tone">The tone.</param>
        /// <param name="visible">Whether it is shown. Null means always.</param>
        /// <returns>The row.</returns>
        protected NoteRow Note(string key, Tone tone = Tone.Muted, Func<bool>? visible = null)
        {
            string text = Ui.Text[key];
            return Add(new NoteRow(Ui, () => text, () => tone) { Visible = visible });
        }

        /// <summary>
        /// Adds text that changes.
        /// </summary>
        /// <param name="text">Supplies the text.</param>
        /// <param name="tone">The tone.</param>
        /// <param name="visible">Whether it is shown. Null means always.</param>
        /// <returns>The row.</returns>
        protected NoteRow Message(Func<string?> text, Tone tone = Tone.Normal, Func<bool>? visible = null)
        {
            return Add(new NoteRow(Ui, text, () => tone) { Visible = visible });
        }

        /// <summary>
        /// Adds an empty line.
        /// </summary>
        /// <param name="visible">Whether it is there. Null means always.</param>
        protected void Gap(Func<bool>? visible = null)
        {
            Add(new NoteRow(Ui, () => " ", () => Tone.Normal) { Visible = visible });
        }

        /// <summary>
        /// Adds labels with values. Each entry is a catalog key and its value.
        /// </summary>
        /// <param name="facts">Supplies the entries.</param>
        /// <param name="visible">Whether they are shown. Null means always.</param>
        /// <returns>The row.</returns>
        protected FactsRow Facts(Func<IEnumerable<LabeledValue>> facts, Func<bool>? visible = null)
        {
            return Add(new FactsRow(Ui, facts) { Visible = visible });
        }

        /// <summary>
        /// Makes an entry for <see cref="Facts"/>.
        /// </summary>
        /// <param name="key">The catalog key of the label.</param>
        /// <param name="value">The value.</param>
        /// <returns>The entry.</returns>
        protected LabeledValue Fact(string key, string? value)
        {
            return new LabeledValue(Ui.Text[key], value ?? string.Empty);
        }

        /// <summary>
        /// Adds a line of text to type.
        /// </summary>
        /// <param name="key">The catalog key of the label.</param>
        /// <param name="get">Reads the value.</param>
        /// <param name="set">Stores the value.</param>
        /// <param name="member">Filled in by the compiler.</param>
        /// <returns>The row.</returns>
        protected TextRow Text(string key, Func<string?> get, Action<string> set, [CallerArgumentExpression(nameof(get))] string member = "")
        {
            Cover(member);
            return Keyed(key, new TextRow(Ui, Ui.Text[key], get, set));
        }

        /// <summary>
        /// Adds a number.
        /// </summary>
        /// <param name="key">The catalog key of the label.</param>
        /// <param name="get">Reads the value.</param>
        /// <param name="set">Stores the value.</param>
        /// <param name="minimum">The smallest value.</param>
        /// <param name="maximum">The largest value.</param>
        /// <param name="step">What Left and Right add or take away.</param>
        /// <param name="member">Filled in by the compiler.</param>
        /// <returns>The row.</returns>
        protected NumberRow Number(string key, Func<decimal> get, Action<decimal> set, decimal minimum, decimal maximum, decimal step = 1, [CallerArgumentExpression(nameof(get))] string member = "")
        {
            Cover(member);
            return Keyed(key, new NumberRow(Ui, Ui.Text[key], get, set, minimum, maximum, step));
        }

        /// <summary>
        /// Adds a check box.
        /// </summary>
        /// <param name="key">The catalog key of the label.</param>
        /// <param name="get">Reads the state.</param>
        /// <param name="set">Stores the state.</param>
        /// <param name="member">Filled in by the compiler.</param>
        /// <returns>The row.</returns>
        protected ToggleRow Toggle(string key, Func<bool> get, Action<bool> set, [CallerArgumentExpression(nameof(get))] string member = "")
        {
            Cover(member);
            return Keyed(key, new ToggleRow(Ui, Ui.Text[key], get, set));
        }

        /// <summary>
        /// Adds a choice of texts.
        /// </summary>
        /// <param name="key">The catalog key of the label.</param>
        /// <param name="options">Supplies the options.</param>
        /// <param name="get">Reads the choice.</param>
        /// <param name="set">Stores the choice.</param>
        /// <param name="member">Filled in by the compiler.</param>
        /// <returns>The row.</returns>
        protected PickRow<string> Pick(string key, Func<IEnumerable<string>> options, Func<string?> get, Action<string> set, [CallerArgumentExpression(nameof(get))] string member = "")
        {
            return Pick(key, options, get, set, option => option, member);
        }

        /// <summary>
        /// Adds a choice of items.
        /// </summary>
        /// <typeparam name="T">The item type.</typeparam>
        /// <param name="key">The catalog key of the label.</param>
        /// <param name="options">Supplies the options.</param>
        /// <param name="get">Reads the choice.</param>
        /// <param name="set">Stores the choice.</param>
        /// <param name="describe">Turns an item into text.</param>
        /// <param name="member">Filled in by the compiler.</param>
        /// <returns>The row.</returns>
        protected PickRow<T> Pick<T>(string key, Func<IEnumerable<T>> options, Func<T?> get, Action<T> set, Func<T, string> describe, [CallerArgumentExpression(nameof(get))] string member = "")
        {
            Cover(member);
            return Keyed(key, new PickRow<T>(Ui, Ui.Text[key], options, get, set, describe));
        }

        /// <summary>
        /// Adds a row of buttons.
        /// </summary>
        /// <param name="actions">The buttons.</param>
        /// <returns>The row.</returns>
        protected ButtonsRow Buttons(params ScreenAction[] actions)
        {
            return Add(new ButtonsRow(Ui, actions));
        }

        /// <summary>
        /// Makes an action from a view model command.
        /// </summary>
        /// <param name="key">The catalog key of the label.</param>
        /// <param name="command">The command.</param>
        /// <param name="argument">Supplies the command's argument. The action is unavailable while this returns null.</param>
        /// <param name="member">Filled in by the compiler.</param>
        /// <returns>The action.</returns>
        protected ScreenAction Command(string key, ICommand command, Func<object?>? argument = null, [CallerArgumentExpression(nameof(command))] string member = "")
        {
            ArgumentNullException.ThrowIfNull(command);
            Cover(member);
            if (argument == null)
            {
                return Register(new ScreenAction(Ui, key, () => command.Execute(null), () => command.CanExecute(null)));
            }

            return Register(new ScreenAction(
                Ui,
                key,
                () => command.Execute(argument()),
                () =>
                {
                    object? value = argument();
                    return value != null && command.CanExecute(value);
                }));
        }

        /// <summary>
        /// Makes an action from code.
        /// </summary>
        /// <param name="key">The catalog key of the label.</param>
        /// <param name="run">What to do.</param>
        /// <param name="canRun">Whether it can be done now. Null means always.</param>
        /// <param name="member">Filled in by the compiler.</param>
        /// <returns>The action.</returns>
        protected ScreenAction Do(string key, Action run, Func<bool>? canRun = null, [CallerArgumentExpression(nameof(run))] string member = "")
        {
            Cover(member);
            return Register(new ScreenAction(Ui, key, run, canRun));
        }

        /// <summary>
        /// Opens a list with the available buttons of a row and presses the chosen one.
        /// </summary>
        /// <param name="title">The title.</param>
        /// <param name="buttons">The buttons.</param>
        protected async void OpenMenu(string title, ButtonsRow buttons)
        {
            ArgumentNullException.ThrowIfNull(buttons);
            List<ScreenAction> usable = buttons.Actions.Where(action => action.IsEnabled).ToList();
            if (Ui.PickAsync == null || usable.Count == 0)
            {
                return;
            }

            int chosen = await Ui.PickAsync(title, usable.Select(action => action.Label).ToList(), 0);
            if (chosen >= 0)
            {
                usable[chosen].TryRun();
            }
        }

        /// <summary>
        /// Records view model members that code of the screen offers.
        /// </summary>
        /// <param name="expression">An expression with members of "vm" in it.</param>
        protected void Cover(string expression)
        {
            ArgumentNullException.ThrowIfNull(expression);
            foreach (Match match in _MemberPattern.Matches(expression))
            {
                Type type = ViewModel.GetType();
                foreach (string name in match.Groups[1].Value.Split('.'))
                {
                    PropertyInfo? property = type.GetProperty(name);
                    if (property == null)
                    {
                        break;
                    }

                    _Coverage.Add(type.Name + "." + name);
                    type = property.PropertyType;
                }
            }
        }

        #endregion

        #region Private-Methods

        private ScreenAction Register(ScreenAction action)
        {
            _Actions.Add(action);
            return action;
        }

        private TRow Keyed<TRow>(string key, TRow row)
            where TRow : Row
        {
            row.Key = key;
            row.Help = Ui.Text.Find(key + ".help");
            return Add(row);
        }

        private void RenderHeading(ISurface surface, string title)
        {
            int x = surface.DrawText(1, 1, TextFit.Ellipsize(title, surface.Size.Width - 2), Ui.Bold(Tone.Normal));
            surface.DrawHorizontalLine(x + 2, 1, surface.Size.Width - x - 2, Ui.Glyph("─", "-"), Ui.Theme.Border);
        }

        private bool FocusRow(string key)
        {
            Row? row = FocusableRows.FirstOrDefault(candidate => string.Equals(candidate.Key, key, StringComparison.Ordinal)
                || (candidate is ButtonsRow buttons && buttons.Actions.Any(action => string.Equals(action.Key, key, StringComparison.Ordinal))));
            if (row == null)
            {
                return false;
            }

            Focus(row);
            return true;
        }

        private void RepairFocus()
        {
            IReadOnlyList<Row> rows = FocusableRows;
            if (rows.Count == 0)
            {
                _Focused = null;
                return;
            }

            for (int i = 0; i < rows.Count; i++)
            {
                if (ReferenceEquals(rows[i], _Focused))
                {
                    _FocusIndex = i;
                    return;
                }
            }

            // When a whole view is replaced, such as the setup by the running training, start at its top.
            PageSection? section = _Focused == null ? null : _Sections.FirstOrDefault(candidate => candidate.Rows.Contains(_Focused));
            if (section?.Visible != null && !section.Visible())
            {
                ScrollOffset = 0;
                if (InitialFocus == null || !FocusRow(InitialFocus))
                {
                    SetFocusedRow(rows, 0);
                }

                _Reveal = ReferenceEquals(rows[0], _Focused) ? false : _Reveal;
                return;
            }

            SetFocusedRow(rows, Math.Clamp(_FocusIndex, 0, rows.Count - 1));
        }

        private void SetFocusedRow(IReadOnlyList<Row> rows, int index)
        {
            Row next = rows[index];
            _FocusIndex = index;
            if (!ReferenceEquals(next, _Focused))
            {
                Row? previous = _Focused;
                _Focused = next;
                if (_HasFocus)
                {
                    previous?.OnFocusChanged(false);
                    next.OnFocusChanged(true);
                }
            }

            _Reveal = true;
        }

        private bool MoveFocus(int direction, bool wrap)
        {
            IReadOnlyList<Row> rows = FocusableRows;
            if (rows.Count == 0)
            {
                return false;
            }

            int next = _FocusIndex + direction;
            if (next < 0 || next >= rows.Count)
            {
                if (!wrap)
                {
                    return false;
                }

                next = next < 0 ? rows.Count - 1 : 0;
            }

            SetFocusedRow(rows, next);
            return true;
        }

        private bool MoveTo(int index)
        {
            IReadOnlyList<Row> rows = FocusableRows;
            if (rows.Count > 0)
            {
                SetFocusedRow(rows, Math.Clamp(index, 0, rows.Count - 1));
                _Reveal = false;
            }

            return true;
        }

        private bool MovePage(int direction)
        {
            ScrollBy(direction * Math.Max(1, _Viewport.Height - 2));
            Row? target = _Placed
                .Where(placed => placed.Row != null && placed.Row.CanFocus && placed.Bounds.Y >= ScrollOffset && placed.Bounds.Bottom <= ScrollOffset + _Viewport.Height)
                .OrderBy(placed => direction * placed.Bounds.Y)
                .Select(placed => placed.Row)
                .FirstOrDefault();
            if (target != null)
            {
                Focus(target);
                _Reveal = false;
            }

            return true;
        }

        private bool ScrollBy(int lines)
        {
            int before = ScrollOffset;
            ScrollOffset = Math.Clamp(ScrollOffset + lines, 0, Math.Max(0, _ContentHeight - _Viewport.Height));
            return ScrollOffset != before;
        }

        private void Reveal()
        {
            PlacedRow? placed = _Placed.FirstOrDefault(candidate => ReferenceEquals(candidate.Row, _Focused) && candidate.Row != null);
            if (placed == null)
            {
                return;
            }

            // Prefer the whole row. When it does not fit, make sure the line in use is visible.
            int top = placed.Bounds.Y;
            int bottom = placed.Bounds.Bottom;
            if (placed.Bounds.Height > _Viewport.Height)
            {
                top = placed.Bounds.Y + placed.Row!.FocusLine;
                bottom = top + 1;
            }

            // Scrolling up to the first field also brings back what stands above it.
            if (_FocusIndex == 0 && bottom <= _Viewport.Height)
            {
                top = 0;
            }

            if (top < ScrollOffset)
            {
                ScrollOffset = Math.Max(0, top - 1);
            }
            else if (bottom > ScrollOffset + _Viewport.Height)
            {
                ScrollOffset = bottom - _Viewport.Height;
            }
        }

        private void Layout()
        {
            List<PlacedRow> placed = new List<PlacedRow>();
            List<PageSection> visible = _Sections.Where(section => section.IsVisible && section.Rows.Any(row => row.IsVisible)).ToList();
            bool twoColumns = HasTwoColumns && visible.Any(section => section.Side) && visible.Any(section => !section.Side);
            if (twoColumns)
            {
                int sideWidth = Math.Min(64, _Viewport.Width * 2 / 5);
                int mainWidth = _Viewport.Width - sideWidth - 3;
                int main = Place(placed, visible.Where(section => !section.Side), 0, mainWidth);
                int side = Place(placed, visible.Where(section => section.Side), mainWidth + 3, sideWidth);
                _ContentHeight = Math.Max(main, side);
            }
            else
            {
                _ContentHeight = Place(placed, visible.OrderBy(section => section.Side), 0, Math.Min(MaxColumnWidth, _Viewport.Width));
            }

            _Placed = placed;
        }

        private int Place(List<PlacedRow> placed, IEnumerable<PageSection> sections, int x, int width)
        {
            List<PageSection> list = sections.ToList();
            int needed = 0;
            foreach (PageSection section in list)
            {
                needed += (section.Title.Length > 0 ? 2 : 0) + section.Rows.Where(row => row.IsVisible).Sum(row => row.MeasureHeight(width));
            }

            int spare = Math.Max(0, _Viewport.Height - needed);
            int y = 0;
            foreach (PageSection section in list)
            {
                if (section.Title.Length > 0)
                {
                    placed.Add(new PlacedRow(null, section.Title, new Rect(x, y, width, 2)));
                    y += 2;
                }

                foreach (Row row in section.Rows.Where(row => row.IsVisible))
                {
                    int height = row.MeasureHeight(width);
                    if (row.Fill && spare > 0)
                    {
                        height += spare;
                        spare = 0;
                    }

                    if (height > 0)
                    {
                        placed.Add(new PlacedRow(row, null, new Rect(x, y, width, height)));
                        y += height;
                    }
                }
            }

            return y;
        }

        #endregion
    }
}
