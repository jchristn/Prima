namespace Prima.Workbench.Services
{
    /// <summary>
    /// Applies appearance settings to the running application.
    /// </summary>
    public interface IAppearanceService
    {
        /// <summary>
        /// Applies a theme: "Default", "Light", "Dark" or a palette name from <see cref="Models.ThemePalettes"/>.
        /// </summary>
        /// <param name="theme">The theme name.</param>
        void SetTheme(string theme);

        /// <summary>
        /// Applies an accent color: "Blue", "Green", "Purple", "Orange" or "Red". A palette theme brings its own accent instead.
        /// </summary>
        /// <param name="accent">The color name.</param>
        void SetAccentColor(string accent);

        /// <summary>
        /// Applies a text size: "Small", "Medium" or "Large".
        /// </summary>
        /// <param name="size">The size name.</param>
        void SetFontSize(string size);
    }
}
