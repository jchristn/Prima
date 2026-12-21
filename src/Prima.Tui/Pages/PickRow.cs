namespace Prima.Tui.Pages
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;
    using Prima.Tui.Text;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Unicode;

    /// <summary>
    /// One of several options. Left and Right step through them, Enter opens the list.
    /// </summary>
    /// <typeparam name="T">The option type.</typeparam>
    public sealed class PickRow<T> : FieldRow
    {
        private readonly Func<IEnumerable<T>> _Options;
        private readonly Func<T?> _Get;
        private readonly Action<T> _Set;
        private readonly Func<T, string> _Describe;

        /// <summary>
        /// Initializes a new instance of the <see cref="PickRow{T}"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="label">The label.</param>
        /// <param name="options">Supplies the options.</param>
        /// <param name="get">Reads the choice.</param>
        /// <param name="set">Stores the choice.</param>
        /// <param name="describe">Turns an option into text.</param>
        public PickRow(UiContext ui, string label, Func<IEnumerable<T>> options, Func<T?> get, Action<T> set, Func<T, string> describe)
            : base(ui, label)
        {
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(get);
            ArgumentNullException.ThrowIfNull(set);
            ArgumentNullException.ThrowIfNull(describe);
            _Options = options;
            _Get = get;
            _Set = set;
            _Describe = describe;
        }

        /// <summary>
        /// Text shown while nothing is chosen.
        /// </summary>
        public string? Placeholder { get; set; }

        /// <summary>
        /// Text shown when there are no options.
        /// </summary>
        public string? EmptyText { get; set; }

        /// <summary>
        /// False when stepping with Left and Right would do too much, such as loading a model for each step.
        /// </summary>
        public bool CanStep { get; set; } = true;

        /// <inheritdoc/>
        public override bool HandleKey(KeyEvent key)
        {
            switch (key.Code)
            {
                case KeyCode.Left when CanStep:
                    Step(-1);
                    return true;
                case KeyCode.Right when CanStep:
                    Step(1);
                    return true;
                case KeyCode.Enter:
                    Open();
                    return true;
                case KeyCode.Character when key.Rune == ' ' && key.Modifiers == KeyModifiers.None:
                    Open();
                    return true;
                default:
                    return false;
            }
        }

        /// <inheritdoc/>
        public override bool HandleMouse(MouseEvent mouse)
        {
            ArgumentNullException.ThrowIfNull(mouse);
            if (mouse.Kind != MouseEventKind.Press || mouse.Button != MouseButton.Left)
            {
                return false;
            }

            Open();
            return true;
        }

        /// <inheritdoc/>
        public override IEnumerable<KeyHint> GetHints()
        {
            yield return new KeyHint("Enter", Ui.Text["hint.choose"]);
            if (CanStep)
            {
                yield return new KeyHint(Ui.Glyph("←→", "Left/Right"), Ui.Text["hint.change"]);
            }
        }

        /// <inheritdoc/>
        protected override void RenderControl(ISurface surface, bool focused)
        {
            ArgumentNullException.ThrowIfNull(surface);
            T? current = _Get();
            bool has = current != null && !(current is string text && text.Length == 0);
            string shown = has ? SafeText.OneLine(_Describe(current!)) : (!_Options().Any() ? EmptyText : null) ?? Placeholder ?? string.Empty;
            CellStyle style = !IsEnabled ? Ui.Theme.Disabled : !has ? Ui.Style(Tone.Muted) : focused ? Ui.Bold(Tone.Normal) : Ui.Style(Tone.Normal);
            CellStyle arrows = Ui.Style(focused ? Tone.Accent : Tone.Muted);
            if (focused && CanStep)
            {
                surface.DrawText(0, 0, Ui.Glyph("‹", "<"), arrows);
            }

            int x = 2 + surface.DrawText(2, 0, TextFit.Ellipsize(shown, surface.Size.Width - 6), style);
            if (focused && CanStep)
            {
                surface.DrawText(x + 1, 0, Ui.Glyph("›", ">"), arrows);
                x += 2;
            }

            surface.DrawText(x + 1, 0, Ui.Glyph("▾", "v"), arrows);
        }

        private int CurrentIndex(IReadOnlyList<T> options)
        {
            T? current = _Get();
            for (int i = 0; i < options.Count; i++)
            {
                if (EqualityComparer<T>.Default.Equals(options[i], current))
                {
                    return i;
                }
            }

            return -1;
        }

        private void Step(int direction)
        {
            List<T> options = _Options().ToList();
            if (options.Count == 0)
            {
                return;
            }

            int index = CurrentIndex(options);
            int next = index < 0 ? 0 : Math.Clamp(index + direction, 0, options.Count - 1);
            if (next != index)
            {
                _Set(options[next]);
            }
        }

        private async void Open()
        {
            List<T> options = _Options().ToList();
            if (options.Count == 0 || Ui.PickAsync == null)
            {
                return;
            }

            int chosen = await Ui.PickAsync(Label, options.Select(option => SafeText.OneLine(_Describe(option))).ToList(), CurrentIndex(options));
            if (chosen >= 0 && chosen < options.Count)
            {
                _Set(options[chosen]);
            }
        }
    }
}
