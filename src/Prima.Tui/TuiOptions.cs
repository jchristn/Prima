namespace Prima.Tui
{
    /// <summary>
    /// How the terminal app starts.
    /// </summary>
    public sealed class TuiOptions
    {
        /// <summary>
        /// The screen to open, by navigation key. Null for home.
        /// </summary>
        public string? Screen { get; set; }

        /// <summary>
        /// The folder with the library and settings. Null for the one the desktop app uses.
        /// </summary>
        public string? DataPath { get; set; }

        /// <summary>
        /// "Default", "Light", "Dark" or a palette name (see ThemePalettes). Null for the saved one.
        /// </summary>
        public string? Theme { get; set; }

        /// <summary>
        /// The language. Default "en".
        /// </summary>
        public string Locale { get; set; } = Text.Localizer.SourceLocale;

        /// <summary>
        /// False to skip the start screen. Default true.
        /// </summary>
        public bool ShowSplash { get; set; } = true;

        /// <summary>
        /// True to draw with plain characters only. Default false.
        /// </summary>
        public bool Ascii { get; set; }

        /// <summary>
        /// True to print the version and stop.
        /// </summary>
        public bool ShowVersion { get; set; }

        /// <summary>
        /// True to print the help and stop.
        /// </summary>
        public bool ShowHelp { get; set; }
    }
}
