namespace Prima.Desktop.Services
{
    using Prima.Workbench.Services;

    /// <summary>
    /// Applies appearance settings to the Avalonia application.
    /// </summary>
    public sealed class DesktopAppearanceService : IAppearanceService
    {
        /// <inheritdoc/>
        public void SetTheme(string theme)
        {
            App.Instance?.SetTheme(theme);
        }

        /// <inheritdoc/>
        public void SetAccentColor(string accent)
        {
            App.Instance?.SetAccentColor(accent);
        }

        /// <inheritdoc/>
        public void SetFontSize(string size)
        {
            App.Instance?.SetFontSize(size);
        }
    }
}
