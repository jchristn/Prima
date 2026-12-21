namespace Prima.Tui.Services
{
    using System;
    using Prima.Tui.Theming;
    using Prima.Workbench.Services;
    using TUIKit.Theming;

    /// <summary>
    /// Applies appearance settings to the terminal app. Text size belongs to the terminal, so it is ignored here.
    /// </summary>
    public sealed class TuiAppearanceService : IAppearanceService
    {
        private readonly bool _Ascii;
        private string _Theme;
        private string _Accent = "Blue";
        private bool _ThemeFixed;

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiAppearanceService"/> class.
        /// </summary>
        /// <param name="themeOverride">A theme given on the command line, which wins over the saved one until the user picks another. Null for none.</param>
        /// <param name="ascii">True to draw with plain characters only.</param>
        public TuiAppearanceService(string? themeOverride, bool ascii)
        {
            _Ascii = ascii;
            _Theme = themeOverride ?? "Default";
            _ThemeFixed = themeOverride != null;
            Current = ThemeFactory.Create(_Theme, _Accent, ascii);
        }

        /// <summary>
        /// Raised when the theme changes.
        /// </summary>
        public event EventHandler? Changed;

        /// <summary>
        /// The theme in use.
        /// </summary>
        public Theme Current { get; private set; }

        /// <summary>
        /// Applies the saved appearance at startup. A theme from the command line stays in force.
        /// </summary>
        /// <param name="theme">The saved theme.</param>
        /// <param name="accent">The saved accent color.</param>
        public void Initialize(string theme, string accent)
        {
            _Accent = accent;
            if (!_ThemeFixed)
            {
                _Theme = theme;
            }

            Apply();
        }

        /// <summary>
        /// Lets saved and chosen themes take effect again after a command line override.
        /// </summary>
        public void ReleaseOverride()
        {
            _ThemeFixed = false;
        }

        /// <inheritdoc/>
        public void SetTheme(string theme)
        {
            if (!_ThemeFixed)
            {
                _Theme = theme;
                Apply();
            }
        }

        /// <inheritdoc/>
        public void SetAccentColor(string accent)
        {
            _Accent = accent;
            Apply();
        }

        /// <inheritdoc/>
        public void SetFontSize(string size)
        {
        }

        private void Apply()
        {
            Current = ThemeFactory.Create(_Theme, _Accent, _Ascii);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
