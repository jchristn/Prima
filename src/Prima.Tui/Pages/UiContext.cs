namespace Prima.Tui.Pages
{
    using System;
    using System.Collections.Generic;
    using Prima.Tui.Hosting;
    using Prima.Tui.Services;
    using Prima.Tui.Text;
    using TUIKit;
    using TUIKit.Theming;

    /// <summary>
    /// What rows and dialogs need to draw themselves and to run work.
    /// </summary>
    public sealed class UiContext
    {
        private readonly TuiAppearanceService _Appearance;

        /// <summary>
        /// Initializes a new instance of the <see cref="UiContext"/> class.
        /// </summary>
        /// <param name="text">The text catalog.</param>
        /// <param name="appearance">Supplies the theme.</param>
        /// <param name="loop">Runs work in the terminal loop.</param>
        /// <param name="ascii">True to use plain characters only.</param>
        public UiContext(Localizer text, TuiAppearanceService appearance, LoopSynchronizationContext loop, bool ascii)
        {
            ArgumentNullException.ThrowIfNull(text);
            ArgumentNullException.ThrowIfNull(appearance);
            ArgumentNullException.ThrowIfNull(loop);

            Text = text;
            _Appearance = appearance;
            Loop = loop;
            Ascii = ascii;
        }

        /// <summary>
        /// The text catalog.
        /// </summary>
        public Localizer Text { get; }

        /// <summary>
        /// The theme in use.
        /// </summary>
        public Theme Theme
        {
            get { return _Appearance.Current; }
        }

        /// <summary>
        /// The terminal loop.
        /// </summary>
        public LoopSynchronizationContext Loop { get; }

        /// <summary>
        /// True to use plain characters only.
        /// </summary>
        public bool Ascii { get; }

        /// <summary>
        /// The border for boxes.
        /// </summary>
        public BorderStyle Border
        {
            get { return Ascii ? BorderStyle.Ascii : BorderStyle.Rounded; }
        }

        /// <summary>
        /// Opens the picker for a list of options. The first argument is the title, then the options and the current index.
        /// The task result is the chosen index, or -1.
        /// </summary>
        public Func<string, IReadOnlyList<string>, int, System.Threading.Tasks.Task<int>>? PickAsync { get; set; }

        /// <summary>
        /// Shows a dialog over the screen. The task result is what the dialog closed with.
        /// </summary>
        public Func<TUIKit.Modals.Modal, System.Threading.Tasks.Task<object?>>? ShowAsync { get; set; }

        /// <summary>
        /// Chooses between a symbol and its plain replacement.
        /// </summary>
        /// <param name="symbol">The symbol.</param>
        /// <param name="plain">The replacement for terminals without it.</param>
        /// <returns>The one to draw.</returns>
        public string Glyph(string symbol, string plain)
        {
            return Ascii ? plain : symbol;
        }

        /// <summary>
        /// The style for a tone.
        /// </summary>
        /// <param name="tone">The tone.</param>
        /// <returns>The style.</returns>
        public CellStyle Style(Tone tone)
        {
            switch (tone)
            {
                case Tone.Muted:
                    return Theme.Muted;
                case Tone.Accent:
                    return Theme.Accent;
                case Tone.Success:
                    return Theme.Success;
                case Tone.Warning:
                    return Theme.Warning;
                case Tone.Error:
                    return Theme.Error;
                default:
                    return Theme.Text;
            }
        }

        /// <summary>
        /// The style for a tone, in bold.
        /// </summary>
        /// <param name="tone">The tone.</param>
        /// <returns>The style.</returns>
        public CellStyle Bold(Tone tone)
        {
            return Style(tone).WithAttribute(CellAttributes.Bold, true);
        }
    }
}
