namespace Prima.Tui.Dialogs
{
    using System;
    using Prima.Tui.Pages;
    using Prima.Tui.Text;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Widgets;

    /// <summary>
    /// Asks for a line of text. The result is the text, or null when it was cancelled.
    /// </summary>
    public sealed class InputDialog : PrimaDialog
    {
        private readonly string _Message;
        private readonly TextField _Field = new TextField();

        /// <summary>
        /// Initializes a new instance of the <see cref="InputDialog"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="title">The title.</param>
        /// <param name="message">What to type.</param>
        /// <param name="value">The text to start with.</param>
        public InputDialog(UiContext ui, string title, string message, string value)
            : base(ui, title)
        {
            ArgumentNullException.ThrowIfNull(message);
            ArgumentNullException.ThrowIfNull(value);
            _Message = message;
            _Field.Value = SafeText.OneLine(value);
            _Field.ApplyTheme(Ui.Theme);
            _Field.OnFocusChanged(true);
            _Field.IsFocused = true;
            _Field.SelectAll();
            FooterHint = Ui.Text["dialog.input.hint"];
        }

        /// <inheritdoc/>
        public override bool HandlePaste(string text)
        {
            _Field.HandlePaste(text);
            return true;
        }

        /// <inheritdoc/>
        protected override int MeasureContentWidth(int availableWidth)
        {
            return Math.Min(availableWidth, 60);
        }

        /// <inheritdoc/>
        protected override int MeasureContentHeight(int contentWidth)
        {
            return SafeText.Wrap(_Message, contentWidth).Count + 2;
        }

        /// <inheritdoc/>
        protected override void RenderContent(ISurface content)
        {
            ArgumentNullException.ThrowIfNull(content);
            int y = 0;
            foreach (string line in SafeText.Wrap(_Message, content.Size.Width))
            {
                content.DrawText(0, y++, line, Ui.Style(Tone.Normal));
            }

            Rect area = new Rect(0, y + 1, content.Size.Width, 1);
            _Field.NormalStyle = Ui.Style(Tone.Normal).WithAttribute(CellAttributes.Underline, true);
            _Field.Render(new ClipSurface(content, area, area));
        }

        /// <inheritdoc/>
        protected override void OnKey(KeyEvent key)
        {
            if (key.Code == KeyCode.Escape)
            {
                Close(null);
            }
            else if (key.Code == KeyCode.Enter)
            {
                if (!string.IsNullOrWhiteSpace(_Field.Value))
                {
                    Close(_Field.Value.Trim());
                }
            }
            else
            {
                _Field.HandleKey(key);
            }
        }
    }
}
