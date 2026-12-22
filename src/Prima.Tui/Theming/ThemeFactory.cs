namespace Prima.Tui.Theming
{
    using System;
    using Prima.Workbench.Models;
    using TUIKit;
    using TUIKit.Theming;

    /// <summary>
    /// Builds the terminal themes from the theme and accent names the settings use.
    /// </summary>
    public static class ThemeFactory
    {
        /// <summary>
        /// Creates a theme.
        /// </summary>
        /// <param name="theme">"Light", "Dark", a palette name from <see cref="ThemePalettes"/>, or anything else to keep the terminal's own colors.</param>
        /// <param name="accent">"Blue", "Green", "Purple", "Orange" or "Red". Anything else means blue. Palettes bring their own.</param>
        /// <param name="ascii">True to draw borders with plain characters.</param>
        /// <returns>The theme.</returns>
        public static Theme Create(string? theme, string? accent, bool ascii)
        {
            ThemePalette? palette = ThemePalettes.Find(theme);
            if (palette != null)
            {
                return FromPalette(palette, ascii);
            }

            if (string.Equals(theme, "Light", StringComparison.OrdinalIgnoreCase))
            {
                return Build("light", LightAccent(accent), 0x1B1F24, 0xFFFFFF, 0xC8CDD3, 0x5F6A76, 0x107C41, 0x9A5B00, 0xB3261E, 0xFFFFFF, ascii);
            }

            if (string.Equals(theme, "Dark", StringComparison.OrdinalIgnoreCase))
            {
                return Build("dark", DarkAccent(accent), 0xE6E8EB, 0x16181C, 0x3A4048, 0x98A2AE, 0x6CCB8F, 0xF5A55A, 0xFF8F84, 0x101215, ascii);
            }

            return FromTerminal(accent, ascii);
        }

        private static Theme Build(string name, int accent, int text, int background, int border, int muted, int success, int warning, int error, int onAccent, bool ascii)
        {
            Color back = Color.FromRgb(background);
            CellStyle basis = CellStyle.Default.WithForeground(Color.FromRgb(text)).WithBackground(back);
            CellStyle Tint(int rgb)
            {
                return basis.WithForeground(Color.FromRgb(rgb));
            }

            return new Theme(
                name,
                basis,
                Tint(accent),
                Tint(border),
                Tint(muted),
                ascii,
                Tint(success),
                Tint(warning),
                Tint(error),
                Tint(accent),
                CellStyle.Default.WithForeground(Color.FromRgb(onAccent)).WithBackground(Color.FromRgb(accent)),
                Tint(muted).WithAttribute(CellAttributes.Dim, true));
        }

        private static Theme FromPalette(ThemePalette palette, bool ascii)
        {
            // Selected rows are accent text color behind the page color (dark palettes) or white (light ones).
            int onAccent = palette.IsDark ? palette.Background : 0xFFFFFF;
            return palette.IsDark
                ? Build(palette.Name.ToLowerInvariant(), palette.AccentText, palette.Text, palette.Background, palette.Border, palette.MutedText, 0x6CCB8F, 0xF5A55A, 0xFF8F84, onAccent, ascii)
                : Build(palette.Name.ToLowerInvariant(), palette.AccentText, palette.Text, palette.Background, palette.Border, palette.MutedText, 0x107C41, 0x9A5B00, 0xB3261E, onAccent, ascii);
        }

        // Palette colors follow whatever scheme the terminal uses, so nothing here assumes a dark background.
        private static Theme FromTerminal(string? accent, bool ascii)
        {
            CellStyle basis = CellStyle.Default;
            CellStyle Tint(byte index)
            {
                return basis.WithForeground(Color.FromPalette(index));
            }

            byte accentIndex = (accent ?? string.Empty).ToUpperInvariant() switch
            {
                "GREEN" => 2,
                "PURPLE" => 5,
                "ORANGE" => 3,
                "RED" => 1,
                _ => 6 // Cyan. The palette's blue is nearly black in many dark terminals.
            };

            return new Theme(
                "terminal",
                basis,
                Tint(accentIndex),
                Tint(8),
                Tint(8),
                ascii,
                Tint(2),
                Tint(3),
                Tint(1),
                Tint(accentIndex),
                basis.WithAttribute(CellAttributes.Reverse, true),
                Tint(8).WithAttribute(CellAttributes.Dim, true));
        }

        private static int LightAccent(string? accent)
        {
            return (accent ?? string.Empty).ToUpperInvariant() switch
            {
                "GREEN" => 0x107C41,
                "PURPLE" => 0x6B3FA0,
                "ORANGE" => 0xB85A00,
                "RED" => 0xC42B1C,
                _ => 0x0F6CBD
            };
        }

        private static int DarkAccent(string? accent)
        {
            return (accent ?? string.Empty).ToUpperInvariant() switch
            {
                "GREEN" => 0x6CCB8F,
                "PURPLE" => 0xB79AF0,
                "ORANGE" => 0xF5A55A,
                "RED" => 0xFF8F84,
                _ => 0x6CB4F2
            };
        }
    }
}
