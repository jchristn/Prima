namespace Prima.Tui.Shell
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text;
    using System.Threading.Tasks;
    using Prima.Tui.Dialogs;
    using Prima.Tui.Pages;
    using Prima.Tui.Services;
    using Prima.Tui.Text;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Unicode;
    using TUIKit.Widgets;

    /// <summary>
    /// The whole window: header, sidebar, page, help line and status bar.
    /// </summary>
    public sealed class ShellView : IWidget, IFocusable, IFocusAware, IMouseAware, ITextEntry, IPasteTarget
    {
        #region Public-Members

        /// <summary>
        /// The smallest width that can be used.
        /// </summary>
        public const int MinimumWidth = 60;

        /// <summary>
        /// The smallest height that can be used.
        /// </summary>
        public const int MinimumHeight = 18;

        /// <summary>
        /// From this width on the sidebar is always shown.
        /// </summary>
        public const int SidebarWidth = 100;

        /// <summary>
        /// The screens in sidebar order.
        /// </summary>
        public static IReadOnlyList<NavEntry> Entries { get; } = new NavEntry[]
        {
            new NavEntry("home", '1', false),
            new NavEntry("training", '2', true),
            new NavEntry("finetuning", '3', false),
            new NavEntry("inference", '4', false),
            new NavEntry("models", '5', true),
            new NavEntry("data", '6', false),
            new NavEntry("conversion", '7', false),
            new NavEntry("monitor", '8', true),
            new NavEntry("tools", '9', false),
            new NavEntry("settings", '0', false)
        };

        /// <summary>
        /// The start screen. Null once it is gone.
        /// </summary>
        public SplashView? Splash { get; private set; }

        /// <summary>
        /// The page that is shown. Null until <see cref="Attach"/>.
        /// </summary>
        public Page? CurrentPage { get; private set; }

        /// <summary>
        /// All pages by navigation key.
        /// </summary>
        public IReadOnlyDictionary<string, Page> Pages
        {
            get { return _Pages; }
        }

        /// <summary>
        /// True while the keyboard is on the sidebar.
        /// </summary>
        public bool SidebarFocused { get; private set; }

        /// <summary>
        /// Whether the user asked for the sidebar to be hidden or shown. Null follows the width.
        /// </summary>
        public bool? SidebarChoice { get; private set; }

        /// <summary>
        /// True when the sidebar is drawn at the current size.
        /// </summary>
        public bool SidebarVisible
        {
            get { return SidebarFocused || (SidebarChoice ?? _Size.Width >= SidebarWidth); }
        }

        /// <summary>
        /// True when the terminal is too small to draw anything useful.
        /// </summary>
        public bool TooSmall
        {
            get { return _Size.Width < MinimumWidth || _Size.Height < MinimumHeight; }
        }

        /// <summary>
        /// Notifications that were shown, oldest first.
        /// </summary>
        public IList<HistoryEntry> History { get; } = new List<HistoryEntry>();

        /// <summary>
        /// Supplies the text at the right end of the header.
        /// </summary>
        public Func<string>? Status { get; set; }

        /// <summary>
        /// Opens a screen by navigation key.
        /// </summary>
        public Action<string>? Navigate { get; set; }

        /// <summary>
        /// Ends the app, after asking when work is running.
        /// </summary>
        public Action? Quit { get; set; }

        /// <summary>
        /// Shows the introduction again.
        /// </summary>
        public Action? ShowWelcome { get; set; }

        /// <inheritdoc/>
        public bool IsFocused { get; set; }

        /// <inheritdoc/>
        public bool AcceptsText
        {
            get { return !SidebarFocused && CurrentPage?.FocusedRow?.AcceptsText == true; }
        }

        #endregion

        #region Private-Members

        private const int _SidebarColumns = 19;

        private readonly UiContext _Ui;
        private readonly TuiDialogService _Dialogs;
        private readonly Dictionary<string, Page> _Pages = new Dictionary<string, Page>(StringComparer.Ordinal);
        private Size _Size = new Size(80, 24);
        private int _SidebarIndex;
        private Rect _PageArea = Rect.Empty;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="ShellView"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="dialogs">Shows dialogs.</param>
        public ShellView(UiContext ui, TuiDialogService dialogs)
        {
            ArgumentNullException.ThrowIfNull(ui);
            ArgumentNullException.ThrowIfNull(dialogs);
            _Ui = ui;
            _Dialogs = dialogs;
            Splash = new SplashView(ui);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Supplies the pages once everything is loaded.
        /// </summary>
        /// <param name="pages">The pages.</param>
        public void Attach(IEnumerable<Page> pages)
        {
            ArgumentNullException.ThrowIfNull(pages);
            foreach (Page page in pages)
            {
                _Pages[page.Key] = page;
            }
        }

        /// <summary>
        /// Removes the start screen.
        /// </summary>
        public void CloseSplash()
        {
            Splash = null;
        }

        /// <summary>
        /// Shows a page and moves the keyboard to it.
        /// </summary>
        /// <param name="key">The navigation key.</param>
        public void Show(string key)
        {
            ArgumentNullException.ThrowIfNull(key);
            if (!_Pages.TryGetValue(key, out Page? page))
            {
                return;
            }

            if (!ReferenceEquals(page, CurrentPage))
            {
                CurrentPage?.SetFocused(false);
                CurrentPage = page;
            }

            _SidebarIndex = Math.Max(0, Entries.ToList().FindIndex(entry => entry.Key == key));
            FocusSidebar(false);
        }

        /// <inheritdoc/>
        public void OnFocusChanged(bool focused)
        {
            IsFocused = focused;
        }

        /// <inheritdoc/>
        public Size Measure(Size available)
        {
            return available;
        }

        /// <inheritdoc/>
        public bool HandleKey(KeyEvent key)
        {
            bool handled = false;
            _Ui.Loop.Run(() => handled = OnKey(key));
            return handled;
        }

        /// <inheritdoc/>
        public bool HandlePaste(string text)
        {
            bool handled = false;
            _Ui.Loop.Run(() => handled = Splash == null && !SidebarFocused && CurrentPage != null && CurrentPage.HandlePaste(text));
            return handled;
        }

        /// <inheritdoc/>
        public bool HandleMouse(MouseEvent mouse)
        {
            ArgumentNullException.ThrowIfNull(mouse);
            bool handled = false;
            _Ui.Loop.Run(() => handled = OnMouse(mouse));
            return handled;
        }

        /// <inheritdoc/>
        public void Render(ISurface surface)
        {
            ArgumentNullException.ThrowIfNull(surface);
            _Size = surface.Size;
            surface.Fill(new Rect(0, 0, _Size.Width, _Size.Height), Cell.Blank(_Ui.Style(Tone.Normal)));
            if (TooSmall)
            {
                RenderTooSmall(surface);
                return;
            }

            if (Splash != null || CurrentPage == null)
            {
                Splash?.Render(surface);
                return;
            }

            RenderHeader(surface);
            int left = 0;
            int bodyHeight = _Size.Height - 5;
            if (SidebarVisible)
            {
                Rect side = new Rect(0, 1, _SidebarColumns, _Size.Height - 2);
                RenderSidebar(new ClipSurface(surface, side, side));
                left = _SidebarColumns;
            }

            CurrentPage.SetFocused(!SidebarFocused);
            _PageArea = new Rect(left + 1, 1, _Size.Width - left - 2, bodyHeight);
            CurrentPage.Render(new ClipSurface(surface, _PageArea, _PageArea));
            RenderScrollMarks(surface);
            RenderHelp(surface, left);
            RenderStatusBar(surface);
        }

        /// <summary>
        /// The key hints that fit the current focus, in the order they are shown.
        /// </summary>
        /// <returns>The hints.</returns>
        public IReadOnlyList<KeyHint> GetHints()
        {
            List<KeyHint> hints = new List<KeyHint>();
            if (SidebarFocused)
            {
                hints.Add(new KeyHint("Enter", _Ui.Text["hint.open"]));
                hints.Add(new KeyHint(_Ui.Glyph("↑↓", "Up/Down"), _Ui.Text["hint.select"]));
                hints.Add(new KeyHint("0-9", _Ui.Text["hint.jump"]));
            }
            else if (CurrentPage != null)
            {
                foreach (KeyHint hint in CurrentPage.GetHints())
                {
                    // A button in focus often has a key of its own; one of the two is enough.
                    if (!hints.Any(shown => shown.Description == hint.Description))
                    {
                        hints.Add(hint);
                    }
                }

                hints.Add(new KeyHint("Tab", _Ui.Text["hint.next"]));
                hints.Add(new KeyHint("Esc", _Ui.Text["hint.menu"]));
            }

            hints.Add(new KeyHint("Ctrl+K", _Ui.Text["hint.commands"]));
            hints.Add(new KeyHint("F1", _Ui.Text["hint.help"]));
            hints.Add(new KeyHint("Ctrl+Q", _Ui.Text["hint.quit"]));
            return hints;
        }

        /// <summary>
        /// Opens the command palette.
        /// </summary>
        public async void OpenPalette()
        {
            List<ListEntry> entries = new List<ListEntry>();
            List<Action> actions = new List<Action>();
            void Add(string label, string detail, Action action)
            {
                if (!entries.Any(entry => entry.Label == label))
                {
                    entries.Add(new ListEntry(label, detail));
                    actions.Add(action);
                }
            }

            foreach (ScreenAction action in (CurrentPage?.Actions ?? Array.Empty<ScreenAction>()).Where(action => action.IsEnabled))
            {
                Add(action.Label, action.Chord.HasValue ? action.Chord.Value.ToLabel(KeyLabelStyle.Ascii) : string.Empty, () => action.TryRun());
            }

            foreach (NavEntry entry in Entries)
            {
                Add(_Ui.Text.Format("command.open", _Ui.Text["screen." + entry.Key]), "Alt+" + entry.Digit, () => Navigate?.Invoke(entry.Key));
            }

            Add(_Ui.Text["command.sidebar"], "Ctrl+B", ToggleSidebar);
            Add(_Ui.Text["command.notifications"], "Ctrl+N", ShowHistory);
            Add(_Ui.Text["command.welcome"], string.Empty, () => ShowWelcome?.Invoke());
            Add(_Ui.Text["command.help"], "F1", ShowHelp);
            Add(_Ui.Text["command.quit"], "Ctrl+Q", () => Quit?.Invoke());

            int chosen = await _Dialogs.ShowListAsync(_Ui.Text["command.title"], string.Empty, entries, 0);
            if (chosen >= 0)
            {
                actions[chosen]();
            }
        }

        /// <summary>
        /// Shows the keys.
        /// </summary>
        public async void ShowHelp()
        {
            StringBuilder text = new StringBuilder();
            void Line(string keys, string description)
            {
                text.Append(TextFit.PadRight(keys, 18)).Append(description).Append('\n');
            }

            List<ScreenAction> actions = (CurrentPage?.Actions ?? Array.Empty<ScreenAction>()).Where(action => action.Chord.HasValue && action.IsVisible).ToList();
            if (CurrentPage != null && actions.Count > 0)
            {
                text.Append(CurrentPage.Title).Append('\n');
                foreach (IGrouping<string, ScreenAction> group in actions.GroupBy(action => action.Chord!.Value.ToLabel(KeyLabelStyle.Ascii)))
                {
                    Line(group.Key, string.Join(", ", group.Select(action => action.Label).Distinct()));
                }

                text.Append('\n');
            }

            text.Append(_Ui.Text["help.everywhere"]).Append('\n');
            Line("Ctrl+K", _Ui.Text["help.commands"]);
            Line("Alt+1 ... Alt+0", _Ui.Text["help.screens"]);
            Line("Tab, Shift+Tab", _Ui.Text["help.tab"]);
            Line(_Ui.Glyph("↑ ↓", "Up, Down"), _Ui.Text["help.updown"]);
            Line(_Ui.Glyph("← →", "Left, Right"), _Ui.Text["help.leftright"]);
            Line("Enter, Space", _Ui.Text["help.enter"]);
            Line("PgUp, PgDn", _Ui.Text["help.page"]);
            Line("Esc", _Ui.Text["help.escape"]);
            Line("Ctrl+B", _Ui.Text["help.sidebar"]);
            Line("Ctrl+N", _Ui.Text["help.notifications"]);
            Line("F1, ?", _Ui.Text["help.help"]);
            Line("Ctrl+Q, Ctrl+C", _Ui.Text["help.quit"]);
            text.Append('\n').Append(_Ui.Text["help.mouse"]);
            await _Dialogs.ShowTextAsync(_Ui.Text["help.title"], text.ToString());
        }

        /// <summary>
        /// Shows past notifications.
        /// </summary>
        public async void ShowHistory()
        {
            string text = History.Count == 0
                ? _Ui.Text["notifications.none"]
                : string.Join("\n\n", History.Reverse().Select(entry => entry.Time.ToString("t", _Ui.Text.Culture) + "  " + entry.Title + "\n" + entry.Message));
            await _Dialogs.ShowTextAsync(_Ui.Text["notifications.title"], text);
        }

        /// <summary>
        /// Shows or hides the sidebar.
        /// </summary>
        public void ToggleSidebar()
        {
            bool visible = SidebarVisible;
            FocusSidebar(false);
            SidebarChoice = !visible;
        }

        #endregion

        #region Private-Methods

        private void FocusSidebar(bool focused)
        {
            SidebarFocused = focused;
            CurrentPage?.SetFocused(!focused);
        }

        private bool OnKey(KeyEvent key)
        {
            bool ctrl = (key.Modifiers & KeyModifiers.Ctrl) != 0;
            bool alt = (key.Modifiers & KeyModifiers.Alt) != 0;
            char letter = key.Code == KeyCode.Character && key.Rune <= char.MaxValue ? char.ToLowerInvariant((char)key.Rune) : '\0';
            if (ctrl && (letter == 'q' || letter == 'c'))
            {
                Quit?.Invoke();
                return true;
            }

            if (Splash != null)
            {
                if (!Splash.Loading)
                {
                    CloseSplash();
                }

                return true;
            }

            if (CurrentPage == null || TooSmall)
            {
                return true;
            }

            if (ctrl && letter == 'k')
            {
                OpenPalette();
                return true;
            }

            if (ctrl && letter == 'b')
            {
                ToggleSidebar();
                return true;
            }

            if (ctrl && letter == 'n')
            {
                ShowHistory();
                return true;
            }

            if (key.Code == KeyCode.F1 || (letter == '?' && !AcceptsText))
            {
                ShowHelp();
                return true;
            }

            if (char.IsAsciiDigit(letter) && (alt || SidebarFocused))
            {
                Navigate?.Invoke(Entries.First(entry => entry.Digit == letter).Key);
                return true;
            }

            if (SidebarFocused)
            {
                return OnSidebarKey(key);
            }

            if (CurrentPage.HandleKey(key))
            {
                return true;
            }

            if (key.Code == KeyCode.Escape)
            {
                if (!CurrentPage.GoBack())
                {
                    _SidebarIndex = Math.Max(0, Entries.ToList().FindIndex(entry => entry.Key == CurrentPage.Key));
                    FocusSidebar(true);
                }

                return true;
            }

            return false;
        }

        private bool OnSidebarKey(KeyEvent key)
        {
            switch (key.Code)
            {
                case KeyCode.Up:
                    _SidebarIndex = Math.Max(0, _SidebarIndex - 1);
                    return true;
                case KeyCode.Down:
                    _SidebarIndex = Math.Min(Entries.Count - 1, _SidebarIndex + 1);
                    return true;
                case KeyCode.Home:
                    _SidebarIndex = 0;
                    return true;
                case KeyCode.End:
                    _SidebarIndex = Entries.Count - 1;
                    return true;
                case KeyCode.Enter:
                case KeyCode.Right:
                    Navigate?.Invoke(Entries[_SidebarIndex].Key);
                    return true;
                case KeyCode.Escape:
                case KeyCode.Tab:
                    FocusSidebar(false);
                    return true;
                default:
                    return true;
            }
        }

        private bool OnMouse(MouseEvent mouse)
        {
            if (Splash != null)
            {
                if (!Splash.HandleMouse(mouse) && mouse.Kind == MouseEventKind.Press && !Splash.Loading)
                {
                    CloseSplash();
                }

                return true;
            }

            if (CurrentPage == null || TooSmall)
            {
                return false;
            }

            if (_PageArea.Contains(new Point(mouse.X, mouse.Y)))
            {
                if (mouse.Kind == MouseEventKind.Press)
                {
                    FocusSidebar(false);
                }

                return CurrentPage.HandleMouse(new MouseEvent(mouse.Kind, mouse.Button, mouse.X - _PageArea.X, mouse.Y - _PageArea.Y, mouse.Modifiers, mouse.ClickCount));
            }

            if (SidebarVisible && mouse.X < _SidebarColumns && mouse.Kind == MouseEventKind.Press)
            {
                for (int i = 0; i < Entries.Count; i++)
                {
                    if (SidebarLine(i) == mouse.Y - 1)
                    {
                        Navigate?.Invoke(Entries[i].Key);
                        return true;
                    }
                }
            }

            return false;
        }

        private int SidebarLine(int index)
        {
            // The gaps between groups go first when the terminal is low.
            int gaps = _Size.Height - 2 >= Entries.Count + 4 ? Entries.Take(index + 1).Count(entry => entry.StartsGroup) : 0;
            return 1 + index + gaps;
        }

        private void RenderTooSmall(ISurface surface)
        {
            int y = Math.Max(0, (_Size.Height / 2) - 1);
            foreach (string line in SafeText.Wrap(_Ui.Text.Format("shell.small", MinimumWidth, MinimumHeight, _Size.Width, _Size.Height), Math.Max(1, _Size.Width)))
            {
                surface.DrawText(0, y++, line, _Ui.Style(Tone.Warning));
            }
        }

        private void RenderHeader(ISurface surface)
        {
            int x = 1 + surface.DrawText(1, 0, "Prima", _Ui.Bold(Tone.Accent));
            x += surface.DrawText(x, 0, " " + _Ui.Glyph("›", ">") + " ", _Ui.Style(Tone.Muted));
            x += surface.DrawText(x, 0, CurrentPage!.Title, _Ui.Bold(Tone.Normal));
            string status = TextFit.Ellipsize(SafeText.OneLine(Status?.Invoke()), Math.Max(0, _Size.Width - x - 4));
            surface.DrawText(_Size.Width - 1 - TextFit.Width(status), 0, status, _Ui.Style(Tone.Muted));
        }

        private void RenderSidebar(ISurface surface)
        {
            for (int y = 0; y < surface.Size.Height; y++)
            {
                surface.DrawText(surface.Size.Width - 1, y, _Ui.Glyph("│", "|"), SidebarFocused ? _Ui.Style(Tone.Accent) : _Ui.Theme.Border);
            }

            for (int i = 0; i < Entries.Count; i++)
            {
                NavEntry entry = Entries[i];
                int y = SidebarLine(i);
                bool current = entry.Key == CurrentPage?.Key;
                bool selected = SidebarFocused && i == _SidebarIndex;
                CellStyle style = selected ? _Ui.Theme.Selection : current ? _Ui.Bold(Tone.Accent) : _Ui.Style(Tone.Normal);
                if (selected)
                {
                    surface.Fill(new Rect(1, y, surface.Size.Width - 2, 1), Cell.Blank(style));
                }

                if (current)
                {
                    surface.DrawText(0, y, _Ui.Glyph("▌", ">"), _Ui.Bold(Tone.Accent));
                }

                surface.DrawText(2, y, entry.Digit.ToString(), selected ? style : _Ui.Style(Tone.Muted));
                surface.DrawText(4, y, TextFit.Ellipsize(_Ui.Text["screen." + entry.Key], surface.Size.Width - 6), style);
            }
        }

        private void RenderScrollMarks(ISurface surface)
        {
            if (CurrentPage!.ScrollOffset > 0)
            {
                surface.DrawText(_Size.Width - 1, _PageArea.Y, _Ui.Glyph("↑", "^"), _Ui.Bold(Tone.Accent));
            }

            if (CurrentPage.HasMoreBelow)
            {
                surface.DrawText(_Size.Width - 1, _PageArea.Bottom - 1, _Ui.Glyph("↓", "v"), _Ui.Bold(Tone.Accent));
            }
        }

        private void RenderHelp(ISurface surface, int left)
        {
            string? help = SidebarFocused ? _Ui.Text["screen." + Entries[_SidebarIndex].Key + ".help"] : CurrentPage!.FocusedRow?.Help;
            IReadOnlyList<string> lines = SafeText.Wrap(help, _Size.Width - left - 4);
            for (int i = 0; i < Math.Min(3, lines.Count); i++)
            {
                string line = i == 2 && lines.Count > 3 ? TextFit.Ellipsize(lines[i] + " " + lines[i + 1], _Size.Width - left - 4) : lines[i];
                surface.DrawText(left + 3, _Size.Height - 4 + i, line, _Ui.Style(Tone.Muted));
            }
        }

        private void RenderStatusBar(ISurface surface)
        {
            int y = _Size.Height - 1;
            List<KeyHint> hints = GetHints().ToList();
            int Length(KeyHint hint)
            {
                return TextFit.Width(hint.Key) + TextFit.Width(hint.Description) + 3;
            }

            // The keys for getting around stay; page keys give way when there is no room.
            int fixedCount = SidebarFocused ? 3 : 4;
            while (hints.Count > fixedCount && hints.Sum(Length) > _Size.Width - 2)
            {
                hints.RemoveAt(hints.Count - fixedCount - 1);
            }

            int x = 1;
            foreach (KeyHint hint in hints)
            {
                x += surface.DrawText(x, y, hint.Key, _Ui.Bold(Tone.Accent));
                x += surface.DrawText(x + 1, y, hint.Description, _Ui.Style(Tone.Muted)) + 3;
            }
        }

        #endregion
    }
}
