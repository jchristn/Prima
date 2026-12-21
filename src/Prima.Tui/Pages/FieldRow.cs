namespace Prima.Tui.Pages
{
    using System;
    using System.Collections.Generic;
    using Prima.Tui.Text;
    using TUIKit;
    using TUIKit.Unicode;

    /// <summary>
    /// A label with something to change next to it, and a problem below it when there is one.
    /// </summary>
    public abstract class FieldRow : Row
    {
        private const int _LabelColumns = 26;

        /// <summary>
        /// Initializes a new instance of the <see cref="FieldRow"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="label">The label.</param>
        protected FieldRow(UiContext ui, string label)
            : base(ui)
        {
            ArgumentNullException.ThrowIfNull(label);
            Label = label;
        }

        /// <summary>
        /// The label.
        /// </summary>
        public string Label { get; }

        /// <summary>
        /// Supplies the problem with the value, or null.
        /// </summary>
        public Func<string?>? Problem { get; set; }

        /// <inheritdoc/>
        public override bool CanFocus
        {
            get { return IsVisible && IsEnabled; }
        }

        /// <inheritdoc/>
        public override int MeasureHeight(int width)
        {
            return 1 + SafeText.Wrap(CurrentProblem(), width - ControlColumn(width)).Count;
        }

        /// <inheritdoc/>
        public override void Render(ISurface surface, bool focused)
        {
            ArgumentNullException.ThrowIfNull(surface);
            int width = surface.Size.Width;
            int column = ControlColumn(width);
            if (focused)
            {
                surface.DrawText(0, 0, Ui.Glyph("▌", ">"), Ui.Bold(Tone.Accent));
            }

            CellStyle label = !IsEnabled ? Ui.Theme.Disabled : focused ? Ui.Bold(Tone.Accent) : Ui.Style(Tone.Normal);
            surface.DrawText(2, 0, TextFit.Ellipsize(Label, column - 3), label);
            RenderControl(new ClipSurface(surface, new Rect(column, 0, width - column, 1), new Rect(0, 0, width, surface.Size.Height)), focused);

            IReadOnlyList<string> problem = SafeText.Wrap(CurrentProblem(), width - column);
            for (int i = 0; i < problem.Count; i++)
            {
                surface.DrawText(column, i + 1, problem[i], Ui.Style(Tone.Error));
            }
        }

        /// <summary>
        /// The problem to show below the value.
        /// </summary>
        /// <returns>The problem, or null.</returns>
        protected virtual string? CurrentProblem()
        {
            return Problem?.Invoke();
        }

        /// <summary>
        /// The column where the value starts.
        /// </summary>
        /// <param name="width">The row width.</param>
        /// <returns>The column.</returns>
        protected static int ControlColumn(int width)
        {
            return 2 + Math.Min(_LabelColumns, Math.Max(10, width * 2 / 5));
        }

        /// <summary>
        /// Draws the value.
        /// </summary>
        /// <param name="surface">One line for the value.</param>
        /// <param name="focused">True when the row has the focus.</param>
        protected abstract void RenderControl(ISurface surface, bool focused);
    }
}
