namespace Prima.Tui.Pages
{
    using System;
    using TUIKit.Input;

    /// <summary>
    /// Something a page can do: a button, a key and an entry in the command palette at once.
    /// </summary>
    public sealed class ScreenAction
    {
        private readonly UiContext _Ui;
        private readonly Action _Run;
        private readonly Func<bool>? _CanRun;

        /// <summary>
        /// Initializes a new instance of the <see cref="ScreenAction"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="key">The catalog key of the label. A key with ".help" added holds the explanation, if there is one.</param>
        /// <param name="run">What to do.</param>
        /// <param name="canRun">Whether it can be done now. Null means always.</param>
        public ScreenAction(UiContext ui, string key, Action run, Func<bool>? canRun = null)
        {
            ArgumentNullException.ThrowIfNull(ui);
            ArgumentException.ThrowIfNullOrEmpty(key);
            ArgumentNullException.ThrowIfNull(run);
            _Ui = ui;
            Key = key;
            _Run = run;
            _CanRun = canRun;
        }

        /// <summary>
        /// The catalog key.
        /// </summary>
        public string Key { get; }

        /// <summary>
        /// The label.
        /// </summary>
        public string Label
        {
            get { return _Ui.Text[Key]; }
        }

        /// <summary>
        /// The key that runs it from anywhere on the page. Null for none.
        /// </summary>
        public KeyChord? Chord { get; private set; }

        /// <summary>
        /// True for the main action of the page.
        /// </summary>
        public bool Primary { get; private set; }

        /// <summary>
        /// Whether it is offered. Null means always.
        /// </summary>
        public Func<bool>? Visible { get; private set; }

        /// <summary>
        /// True when it is offered now.
        /// </summary>
        public bool IsVisible
        {
            get { return Visible == null || Visible(); }
        }

        /// <summary>
        /// True when it can run now.
        /// </summary>
        public bool IsEnabled
        {
            get { return IsVisible && (_CanRun == null || _CanRun()); }
        }

        /// <summary>
        /// Sets the key.
        /// </summary>
        /// <param name="chord">A key such as "f9" or "ctrl+n".</param>
        /// <returns>This action.</returns>
        public ScreenAction On(string chord)
        {
            Chord = KeyChord.Parse(chord);
            return this;
        }

        /// <summary>
        /// Offers the action only under a condition.
        /// </summary>
        /// <param name="visible">The condition.</param>
        /// <returns>This action.</returns>
        public ScreenAction When(Func<bool> visible)
        {
            ArgumentNullException.ThrowIfNull(visible);
            Visible = visible;
            return this;
        }

        /// <summary>
        /// Marks the main action of the page.
        /// </summary>
        /// <returns>This action.</returns>
        public ScreenAction AsPrimary()
        {
            Primary = true;
            return this;
        }

        /// <summary>
        /// Runs the action when it can run now.
        /// </summary>
        /// <returns>True when it ran.</returns>
        public bool TryRun()
        {
            if (!IsEnabled)
            {
                return false;
            }

            _Ui.Loop.Run(_Run);
            return true;
        }
    }
}
