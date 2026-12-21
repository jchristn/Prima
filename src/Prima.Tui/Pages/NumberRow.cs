namespace Prima.Tui.Pages
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using Prima.Tui.Text;
    using TUIKit;
    using TUIKit.Input;

    /// <summary>
    /// A number with limits. Left and Right change it by a step, digits replace it.
    /// </summary>
    public sealed class NumberRow : FieldRow
    {
        private readonly Func<decimal> _Get;
        private readonly Action<decimal> _Set;
        private string? _Typed;
        private bool _Invalid;

        /// <summary>
        /// Initializes a new instance of the <see cref="NumberRow"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="label">The label.</param>
        /// <param name="get">Reads the value.</param>
        /// <param name="set">Stores the value.</param>
        /// <param name="minimum">The smallest value.</param>
        /// <param name="maximum">The largest value.</param>
        /// <param name="step">What Left and Right add or take away.</param>
        public NumberRow(UiContext ui, string label, Func<decimal> get, Action<decimal> set, decimal minimum, decimal maximum, decimal step)
            : base(ui, label)
        {
            ArgumentNullException.ThrowIfNull(get);
            ArgumentNullException.ThrowIfNull(set);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(minimum, maximum);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(step);
            _Get = get;
            _Set = set;
            Minimum = minimum;
            Maximum = maximum;
            Step = step;
        }

        /// <summary>
        /// The smallest value.
        /// </summary>
        public decimal Minimum { get; }

        /// <summary>
        /// The largest value.
        /// </summary>
        public decimal Maximum { get; }

        /// <summary>
        /// What Left and Right add or take away.
        /// </summary>
        public decimal Step { get; }

        /// <inheritdoc/>
        public override bool AcceptsText
        {
            get { return true; }
        }

        /// <inheritdoc/>
        public override bool HandleKey(KeyEvent key)
        {
            switch (key.Code)
            {
                case KeyCode.Left:
                    Change(-1);
                    return true;
                case KeyCode.Right:
                    Change(1);
                    return true;
                case KeyCode.Enter when _Typed != null:
                    Commit();
                    return true;
                case KeyCode.Escape when _Typed != null:
                    Cancel();
                    return true;
                case KeyCode.Backspace:
                    string shown = _Typed ?? Format(_Get());
                    _Typed = shown.Length > 0 ? shown.Substring(0, shown.Length - 1) : shown;
                    _Invalid = false;
                    return true;
                case KeyCode.Character when (key.Modifiers & (KeyModifiers.Ctrl | KeyModifiers.Alt)) == 0:
                    string typed = key.AsText();
                    if (typed == "+" || (typed == "-" && Minimum >= 0))
                    {
                        Change(typed == "+" ? 1 : -1);
                    }
                    else if (typed.Length == 1 && (char.IsAsciiDigit(typed[0]) || typed == "." || typed == "," || typed == "-"))
                    {
                        _Typed = (_Typed ?? string.Empty) + typed;
                        _Invalid = false;
                    }

                    return !char.IsWhiteSpace(typed[0]);
                default:
                    return false;
            }
        }

        /// <inheritdoc/>
        public override bool HandlePaste(string text)
        {
            _Typed = SafeText.OneLine(text).Trim();
            Commit();
            return true;
        }

        /// <inheritdoc/>
        public override bool HandleMouse(MouseEvent mouse)
        {
            ArgumentNullException.ThrowIfNull(mouse);
            return false;
        }

        /// <inheritdoc/>
        public override void OnFocusChanged(bool focused)
        {
            if (!focused && _Typed != null)
            {
                Commit();
                if (_Invalid)
                {
                    Cancel();
                }
            }
        }

        /// <inheritdoc/>
        public override IEnumerable<KeyHint> GetHints()
        {
            if (_Typed != null)
            {
                yield return new KeyHint("Enter", Ui.Text["hint.apply"]);
                yield return new KeyHint("Esc", Ui.Text["hint.cancel"]);
            }
            else
            {
                yield return new KeyHint(Ui.Glyph("←→", "Left/Right"), Ui.Text["hint.change"]);
            }
        }

        /// <inheritdoc/>
        protected override string? CurrentProblem()
        {
            return _Invalid ? Ui.Text.Format("field.range", Format(Minimum), Format(Maximum)) : base.CurrentProblem();
        }

        /// <inheritdoc/>
        protected override void RenderControl(ISurface surface, bool focused)
        {
            ArgumentNullException.ThrowIfNull(surface);
            string value = _Typed ?? Format(_Get());
            CellStyle valueStyle = !IsEnabled ? Ui.Theme.Disabled : focused ? Ui.Bold(Tone.Normal) : Ui.Style(Tone.Normal);
            if (!focused)
            {
                surface.DrawText(2, 0, value, valueStyle);
                return;
            }

            CellStyle arrows = Ui.Style(Tone.Accent);
            surface.DrawText(0, 0, Ui.Glyph("‹", "<"), arrows);
            int x = 2 + surface.DrawText(2, 0, value, valueStyle);
            if (_Typed != null)
            {
                surface.DrawText(x++, 0, Ui.Glyph("▏", "_"), arrows);
            }

            surface.DrawText(x + 1, 0, Ui.Glyph("›", ">"), arrows);
            surface.DrawText(x + 4, 0, Ui.Text.Format("field.range", Format(Minimum), Format(Maximum)), Ui.Style(Tone.Muted));
        }

        private string Format(decimal value)
        {
            return value.ToString("0.########", Ui.Text.Culture);
        }

        private void Change(int direction)
        {
            Cancel();
            decimal current = _Get();
            decimal next = current + (direction * Step);

            // Step sizes such as 64 stay on their grid, also when starting from the minimum of 1.
            if (Step >= 1 && Step == decimal.Truncate(Step))
            {
                next = direction > 0 ? (Math.Floor(current / Step) + 1) * Step : (Math.Ceiling(current / Step) - 1) * Step;
            }

            _Set(Math.Clamp(next, Minimum, Maximum));
        }

        private void Cancel()
        {
            _Typed = null;
            _Invalid = false;
        }

        private void Commit()
        {
            string typed = _Typed ?? string.Empty;
            bool parsed = decimal.TryParse(typed, NumberStyles.Float, Ui.Text.Culture, out decimal value)
                || decimal.TryParse(typed, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
            bool whole = Step < 1 || value == decimal.Truncate(value);
            if (!parsed || !whole || value < Minimum || value > Maximum)
            {
                _Invalid = true;
                return;
            }

            Cancel();
            _Set(value);
        }
    }
}
