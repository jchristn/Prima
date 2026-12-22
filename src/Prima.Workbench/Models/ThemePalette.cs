namespace Prima.Workbench.Models
{
    using System;

    /// <summary>
    /// A named set of colors for the whole app: backgrounds, text, borders and the accent. Colors are 0xRRGGBB.
    /// The desktop app and the terminal app both draw from these, so a palette looks the same in each.
    /// </summary>
    public sealed class ThemePalette
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ThemePalette"/> class.
        /// </summary>
        /// <param name="name">The name shown in Settings and stored in the settings file.</param>
        /// <param name="description">A few words about how it looks.</param>
        /// <param name="isDark">True for light text on a dark background.</param>
        /// <param name="background">The page behind everything.</param>
        /// <param name="surface">Cards, panels and the sidebar.</param>
        /// <param name="surfaceAlt">Hovered rows and secondary buttons.</param>
        /// <param name="border">Borders and dividers.</param>
        /// <param name="text">Body text.</param>
        /// <param name="mutedText">Captions and help text.</param>
        /// <param name="accentFill">The fill of primary buttons, with white text on it.</param>
        /// <param name="accentText">Accent text, links and highlights on the background.</param>
        public ThemePalette(string name, string description, bool isDark, int background, int surface, int surfaceAlt, int border, int text, int mutedText, int accentFill, int accentText)
        {
            ArgumentException.ThrowIfNullOrEmpty(name);
            ArgumentNullException.ThrowIfNull(description);
            Name = name;
            Description = description;
            IsDark = isDark;
            Background = background;
            Surface = surface;
            SurfaceAlt = surfaceAlt;
            Border = border;
            Text = text;
            MutedText = mutedText;
            AccentFill = accentFill;
            AccentText = accentText;
        }

        /// <summary>The name shown in Settings and stored in the settings file.</summary>
        public string Name { get; }

        /// <summary>A few words about how it looks.</summary>
        public string Description { get; }

        /// <summary>True for light text on a dark background.</summary>
        public bool IsDark { get; }

        /// <summary>The page behind everything.</summary>
        public int Background { get; }

        /// <summary>Cards, panels and the sidebar.</summary>
        public int Surface { get; }

        /// <summary>Hovered rows and secondary buttons.</summary>
        public int SurfaceAlt { get; }

        /// <summary>Borders and dividers.</summary>
        public int Border { get; }

        /// <summary>Body text.</summary>
        public int Text { get; }

        /// <summary>Captions and help text.</summary>
        public int MutedText { get; }

        /// <summary>The fill of primary buttons, with white text on it.</summary>
        public int AccentFill { get; }

        /// <summary>Accent text, links and highlights on the background.</summary>
        public int AccentText { get; }

        /// <summary>
        /// Mixes two colors.
        /// </summary>
        /// <param name="from">The first color.</param>
        /// <param name="to">The second color.</param>
        /// <param name="amount">How much of the second color, from 0 to 1.</param>
        /// <returns>The mixed color.</returns>
        public static int Mix(int from, int to, double amount)
        {
            double t = Math.Clamp(amount, 0, 1);
            int r = (int)Math.Round(((from >> 16) & 0xFF) + ((((to >> 16) & 0xFF) - ((from >> 16) & 0xFF)) * t));
            int g = (int)Math.Round(((from >> 8) & 0xFF) + ((((to >> 8) & 0xFF) - ((from >> 8) & 0xFF)) * t));
            int b = (int)Math.Round((from & 0xFF) + (((to & 0xFF) - (from & 0xFF)) * t));
            return (r << 16) | (g << 8) | b;
        }

        /// <summary>
        /// Writes a color as "#RRGGBB".
        /// </summary>
        /// <param name="color">The color.</param>
        /// <returns>The text.</returns>
        public static string ToHex(int color)
        {
            return "#" + (color & 0xFFFFFF).ToString("X6", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
