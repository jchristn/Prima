namespace Prima.Tui.Dialogs
{
    using System;
    using System.Collections.Generic;
    using Prima.Tui.Pages;
    using Prima.Tui.Text;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Modals;

    /// <summary>
    /// The look and the shared behavior of all dialogs.
    /// </summary>
    public abstract class PrimaDialog : DialogModal
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="PrimaDialog"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="title">The title.</param>
        /// <param name="tone">The tone of the frame.</param>
        protected PrimaDialog(UiContext ui, string title, Tone tone = Tone.Accent)
        {
            ArgumentNullException.ThrowIfNull(ui);
            ArgumentNullException.ThrowIfNull(title);
            Ui = ui;
            Title = SafeText.OneLine(title);
            Border = ui.Border;
            BorderStyleColor = ui.Style(tone);
            BackgroundStyle = ui.Style(Tone.Normal);
            MinContentWidth = 30;
            MaxContentWidth = 76;
        }

        /// <summary>
        /// Theme, text and loop.
        /// </summary>
        protected UiContext Ui { get; }

        /// <inheritdoc/>
        public sealed override bool HandleKey(KeyEvent key)
        {
            Ui.Loop.Run(() => OnKey(key));
            return true;
        }

        /// <inheritdoc/>
        public override bool HandleMouse(MouseEvent mouse)
        {
            ArgumentNullException.ThrowIfNull(mouse);
            if (ContentBounds.Contains(new Point(mouse.X, mouse.Y)))
            {
                MouseEvent local = new MouseEvent(mouse.Kind, mouse.Button, mouse.X - ContentBounds.X, mouse.Y - ContentBounds.Y, mouse.Modifiers, mouse.ClickCount);
                Ui.Loop.Run(() => OnMouse(local));
            }

            return true;
        }

        /// <summary>
        /// Handles a key.
        /// </summary>
        /// <param name="key">The key.</param>
        protected abstract void OnKey(KeyEvent key);

        /// <summary>
        /// Handles the mouse.
        /// </summary>
        /// <param name="mouse">The event, in content coordinates.</param>
        protected virtual void OnMouse(MouseEvent mouse)
        {
        }

        /// <summary>
        /// The widest of some lines.
        /// </summary>
        /// <param name="lines">The lines.</param>
        /// <returns>The width in columns.</returns>
        protected static int Widest(IEnumerable<string> lines)
        {
            ArgumentNullException.ThrowIfNull(lines);
            int widest = 0;
            foreach (string line in lines)
            {
                widest = Math.Max(widest, TUIKit.Unicode.TextFit.Width(line));
            }

            return widest;
        }
    }
}
