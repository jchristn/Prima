namespace Prima.Tui.Pages
{
    using System;
    using System.Collections.Generic;
    using Prima.Tui.Text;
    using TUIKit;

    /// <summary>
    /// Text that wraps. It takes no space while it is empty.
    /// </summary>
    public sealed class NoteRow : Row
    {
        private readonly Func<string?> _Text;
        private readonly Func<Tone> _Tone;

        /// <summary>
        /// Initializes a new instance of the <see cref="NoteRow"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="text">Supplies the text.</param>
        /// <param name="tone">Supplies the tone.</param>
        public NoteRow(UiContext ui, Func<string?> text, Func<Tone> tone)
            : base(ui)
        {
            ArgumentNullException.ThrowIfNull(text);
            ArgumentNullException.ThrowIfNull(tone);
            _Text = text;
            _Tone = tone;
        }

        /// <summary>
        /// True to draw the text bold.
        /// </summary>
        public bool Bold { get; set; }

        /// <inheritdoc/>
        public override int MeasureHeight(int width)
        {
            return SafeText.Wrap(_Text(), width - 2).Count;
        }

        /// <inheritdoc/>
        public override void Render(ISurface surface, bool focused)
        {
            ArgumentNullException.ThrowIfNull(surface);
            Tone tone = _Tone();
            CellStyle style = Bold ? Ui.Bold(tone) : Ui.Style(tone);
            IReadOnlyList<string> lines = SafeText.Wrap(_Text(), surface.Size.Width - 2);
            for (int i = 0; i < lines.Count; i++)
            {
                surface.DrawText(2, i, lines[i], style);
            }
        }
    }
}
