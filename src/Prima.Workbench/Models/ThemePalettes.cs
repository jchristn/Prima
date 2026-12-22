namespace Prima.Workbench.Models
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    /// <summary>
    /// The color palettes offered under Settings, Theme, besides Default, Light and Dark.
    /// Every one keeps body text, captions and accent text readable (contrast of 4.5 or more).
    /// </summary>
    public static class ThemePalettes
    {
        private static readonly IReadOnlyList<ThemePalette> _All = new List<ThemePalette>
        {
                new ThemePalette("Midnight", "Deep navy with a soft blue accent", true, 0x0F1420, 0x161D2C, 0x1F2839, 0x2A3550, 0xE3E8F2, 0x94A0B8, 0x2F6FDB, 0x7CB2FF),
                new ThemePalette("Forest", "Dark green with a fresh green accent", true, 0x111A15, 0x17231C, 0x1F2E25, 0x2B3D32, 0xE2EDE6, 0x93AA9B, 0x1E7F4F, 0x62D196),
                new ThemePalette("Ember", "Warm charcoal with an orange glow", true, 0x1A1411, 0x231B17, 0x2E241E, 0x3E3129, 0xF2E8E0, 0xAE9D90, 0xB4521A, 0xFF9A5C),
                new ThemePalette("Lagoon", "Dark teal with an aqua accent", true, 0x0C171B, 0x112127, 0x182C33, 0x22404A, 0xDCEEF1, 0x86A7AF, 0x0F7C86, 0x4FD6DF),
                new ThemePalette("Amethyst", "Dark plum with a violet accent", true, 0x16121F, 0x1E1829, 0x282036, 0x362B48, 0xECE6F5, 0xA397B8, 0x7446C9, 0xBC9BFA),
                new ThemePalette("Graphite", "Neutral dark gray with an amber accent", true, 0x141516, 0x1C1D1F, 0x252729, 0x333538, 0xE8E9EA, 0x9DA0A4, 0x966000, 0xF5B83D),
                new ThemePalette("Rosewood", "Dark wine with a rose accent", true, 0x1C1215, 0x26181C, 0x311F25, 0x432B32, 0xF3E4E8, 0xB3979F, 0xB8366A, 0xFF85AE),
                new ThemePalette("Nightfall", "Blue-black with a periwinkle accent", true, 0x101018, 0x171722, 0x1F1F2D, 0x2C2C3F, 0xE6E6F2, 0x9898B3, 0x4F55D6, 0x9EA3FF),
                new ThemePalette("Paper", "Warm cream with a teal accent", false, 0xF6F2EA, 0xFFFDF8, 0xF0EADF, 0xE2D9C8, 0x2B2620, 0x6F6558, 0x0F6E66, 0x0F6E66),
                new ThemePalette("Sky", "Airy light blue", false, 0xF1F6FC, 0xFFFFFF, 0xE8F0F9, 0xD3E1EF, 0x16202B, 0x566679, 0x1B6FD1, 0x1B6FD1),
                new ThemePalette("Mint", "Soft green with an emerald accent", false, 0xF0F7F3, 0xFFFFFF, 0xE6F2EB, 0xCFE5D8, 0x17241D, 0x56695E, 0x0E7A54, 0x0E7A54),
                new ThemePalette("Lavender", "Pale lilac with a violet accent", false, 0xF6F3FB, 0xFFFFFF, 0xEEE8F8, 0xDDD4EE, 0x221B2E, 0x665C7A, 0x6D3FD0, 0x6D3FD0),
                new ThemePalette("Sandstone", "Warm sand with a terracotta accent", false, 0xF8F3EA, 0xFFFFFF, 0xF2EADC, 0xE6DAC4, 0x2A241B, 0x716552, 0xB4440B, 0xA63F0A),
                new ThemePalette("Blossom", "Light pink with a raspberry accent", false, 0xFCF3F6, 0xFFFFFF, 0xF8E8EE, 0xEFD5DE, 0x2B1B20, 0x7A606A, 0xC52A62, 0xB82659)
        };

        /// <summary>
        /// The themes that are not palettes: follow the system, light and dark.
        /// </summary>
        public static IReadOnlyList<string> BasicThemes { get; } = new List<string> { "Default", "Light", "Dark" };

        /// <summary>
        /// All palettes, dark ones first.
        /// </summary>
        public static IReadOnlyList<ThemePalette> All
        {
            get { return _All; }
        }

        /// <summary>
        /// Every theme name: the basic themes, then the palettes.
        /// </summary>
        public static IReadOnlyList<string> ThemeNames { get; } = BasicThemes.Concat(_All.Select(palette => palette.Name)).ToList();

        /// <summary>
        /// Finds a palette by name, ignoring case.
        /// </summary>
        /// <param name="name">The theme name.</param>
        /// <returns>The palette, or null when the name is a basic theme or unknown.</returns>
        public static ThemePalette? Find(string? name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return null;
            }

            return _All.FirstOrDefault(palette => string.Equals(palette.Name, name, StringComparison.OrdinalIgnoreCase));
        }
    }
}
