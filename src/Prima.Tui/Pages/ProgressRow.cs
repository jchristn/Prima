namespace Prima.Tui.Pages
{
    using System;
    using System.Text;
    using TUIKit;
    using TUIKit.Unicode;

    /// <summary>
    /// A labelled bar from 0 to 100 percent.
    /// </summary>
    public sealed class ProgressRow : Row
    {
        private readonly string _Label;
        private readonly Func<double> _Percent;
        private readonly Func<string> _Value;

        /// <summary>
        /// Initializes a new instance of the <see cref="ProgressRow"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="label">The label.</param>
        /// <param name="percent">Supplies the progress, 0 to 100.</param>
        /// <param name="value">Supplies the text after the bar.</param>
        public ProgressRow(UiContext ui, string label, Func<double> percent, Func<string> value)
            : base(ui)
        {
            ArgumentNullException.ThrowIfNull(label);
            ArgumentNullException.ThrowIfNull(percent);
            ArgumentNullException.ThrowIfNull(value);
            _Label = label;
            _Percent = percent;
            _Value = value;
        }

        /// <summary>
        /// Supplies the tone of the bar. Null for the accent color.
        /// </summary>
        public Func<Tone>? BarTone { get; set; }

        /// <inheritdoc/>
        public override int MeasureHeight(int width)
        {
            return 1;
        }

        /// <inheritdoc/>
        public override void Render(ISurface surface, bool focused)
        {
            ArgumentNullException.ThrowIfNull(surface);
            const int labelWidth = 14;
            string value = _Value();
            int bar = Math.Max(4, surface.Size.Width - 2 - labelWidth - 1 - Math.Max(16, TextFit.Width(value)));
            double percent = _Percent();
            double share = double.IsFinite(percent) ? Math.Clamp(percent, 0, 100) / 100 : 0;
            int filled = (int)Math.Round(share * bar);
            surface.DrawText(2, 0, TextFit.Ellipsize(_Label, labelWidth - 1), Ui.Style(Tone.Muted));
            surface.DrawText(2 + labelWidth, 0, Repeat(Ui.Glyph("━", "#"), filled), Ui.Style(BarTone == null ? Tone.Accent : BarTone()));
            surface.DrawText(2 + labelWidth + filled, 0, Repeat(Ui.Glyph("─", "-"), bar - filled), Ui.Style(Tone.Muted));
            surface.DrawText(2 + labelWidth + bar + 1, 0, value, Ui.Style(Tone.Normal));
        }

        private static string Repeat(string text, int count)
        {
            return new StringBuilder().Insert(0, text, Math.Max(0, count)).ToString();
        }
    }
}
