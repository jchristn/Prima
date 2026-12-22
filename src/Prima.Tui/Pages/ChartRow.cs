namespace Prima.Tui.Pages
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using TUIKit;
    using TUIKit.Unicode;
    using TUIKit.Widgets;

    /// <summary>
    /// A line chart with its highest, lowest and latest value.
    /// </summary>
    public sealed class ChartRow : Row
    {
        private readonly Func<IReadOnlyList<double>> _Values;
        private readonly string _Format;

        /// <summary>
        /// Initializes a new instance of the <see cref="ChartRow"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="values">Supplies the values, oldest first.</param>
        /// <param name="format">The number format of the axis.</param>
        public ChartRow(UiContext ui, Func<IReadOnlyList<double>> values, string format)
            : base(ui)
        {
            ArgumentNullException.ThrowIfNull(values);
            ArgumentNullException.ThrowIfNull(format);
            _Values = values;
            _Format = format;
        }

        /// <summary>
        /// The height of the chart. Default 7, minimum 3.
        /// </summary>
        public int Lines { get; set; } = 7;

        /// <summary>
        /// Text shown until there are two values.
        /// </summary>
        public string Placeholder { get; set; } = string.Empty;

        /// <inheritdoc/>
        public override int MeasureHeight(int width)
        {
            return Math.Max(3, Lines);
        }

        /// <inheritdoc/>
        public override void Render(ISurface surface, bool focused)
        {
            ArgumentNullException.ThrowIfNull(surface);
            List<double> values = _Values().Where(double.IsFinite).ToList();
            int height = surface.Size.Height;
            if (values.Count < 2)
            {
                surface.DrawText(2, 0, Placeholder, Ui.Style(Tone.Muted));
                return;
            }

            double low = values.Min();
            double high = values.Max();
            string top = high.ToString(_Format, Ui.Text.Culture);
            string bottom = low.ToString(_Format, Ui.Text.Culture);
            int axis = Math.Max(TextFit.Width(top), TextFit.Width(bottom)) + 1;
            surface.DrawText(2, 0, top, Ui.Style(Tone.Muted));
            surface.DrawText(2, height - 1, bottom, Ui.Style(Tone.Muted));
            for (int y = 0; y < height; y++)
            {
                surface.DrawText(2 + axis, y, Ui.Glyph("│", "|"), Ui.Theme.Border);
            }

            Rect area = new Rect(3 + axis, 0, surface.Size.Width - 3 - axis, height);
            if (Ui.Ascii)
            {
                DrawPlain(new ClipSurface(surface, area, area), values, low, high);
                return;
            }

            LineChart chart = new LineChart(values) { Minimum = low, Maximum = high > low ? high : low + 1, Color = Ui.Theme.Accent.Foreground };
            chart.Render(new ThemedSurface(new ClipSurface(surface, area, area), Ui.Theme.Text.Background));
        }

        private void DrawPlain(ISurface surface, IReadOnlyList<double> values, double low, double high)
        {
            for (int x = 0; x < surface.Size.Width; x++)
            {
                double value = values[(int)((long)x * (values.Count - 1) / Math.Max(1, surface.Size.Width - 1))];
                double share = high > low ? (value - low) / (high - low) : 0;
                surface.DrawText(x, (int)Math.Round((1 - share) * (surface.Size.Height - 1)), "*", Ui.Style(Tone.Accent));
            }
        }
    }
}
