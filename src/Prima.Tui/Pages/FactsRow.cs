namespace Prima.Tui.Pages
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Prima.Tui.Text;
    using Prima.Workbench.Models;
    using TUIKit;
    using TUIKit.Unicode;

    /// <summary>
    /// Labels with values, for things that can be read but not changed. Entries without a value are left out.
    /// </summary>
    public sealed class FactsRow : Row
    {
        private readonly Func<IEnumerable<LabeledValue>> _Facts;

        /// <summary>
        /// Initializes a new instance of the <see cref="FactsRow"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="facts">Supplies the labels and values.</param>
        public FactsRow(UiContext ui, Func<IEnumerable<LabeledValue>> facts)
            : base(ui)
        {
            ArgumentNullException.ThrowIfNull(facts);
            _Facts = facts;
        }

        /// <inheritdoc/>
        public override int MeasureHeight(int width)
        {
            return Lines(width).Count;
        }

        /// <inheritdoc/>
        public override void Render(ISurface surface, bool focused)
        {
            ArgumentNullException.ThrowIfNull(surface);
            int labelWidth = LabelWidth(surface.Size.Width);
            IReadOnlyList<LabeledValue> lines = Lines(surface.Size.Width);
            for (int i = 0; i < lines.Count; i++)
            {
                surface.DrawText(2, i, TextFit.Ellipsize(lines[i].Label, labelWidth - 1), Ui.Style(Tone.Muted));
                surface.DrawText(2 + labelWidth, i, lines[i].Value, Ui.Style(Tone.Normal));
            }
        }

        private int LabelWidth(int width)
        {
            int longest = _Facts().Where(fact => !string.IsNullOrEmpty(fact.Value)).Select(fact => TextFit.Width(fact.Label)).DefaultIfEmpty(0).Max();
            return Math.Clamp(longest + 2, 12, Math.Max(12, width / 2));
        }

        private IReadOnlyList<LabeledValue> Lines(int width)
        {
            int valueWidth = Math.Max(8, width - 2 - LabelWidth(width));
            List<LabeledValue> lines = new List<LabeledValue>();
            foreach (LabeledValue fact in _Facts())
            {
                IReadOnlyList<string> wrapped = SafeText.Wrap(fact.Value, valueWidth);
                for (int i = 0; i < wrapped.Count; i++)
                {
                    lines.Add(new LabeledValue(i == 0 ? fact.Label : string.Empty, wrapped[i]));
                }
            }

            return lines;
        }
    }
}
