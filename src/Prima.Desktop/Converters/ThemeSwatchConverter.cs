namespace Prima.Desktop.Converters
{
    using System;
    using System.Globalization;
    using Avalonia.Data.Converters;
    using Avalonia.Media;
    using Prima.Workbench.Models;

    /// <summary>
    /// Turns a theme name into one of its colors, for the swatches in the theme list.
    /// The parameter picks the color: "background", "surface" or "accent".
    /// </summary>
    public sealed class ThemeSwatchConverter : IValueConverter
    {
        /// <summary>
        /// The shared instance for XAML.
        /// </summary>
        public static ThemeSwatchConverter Instance { get; } = new ThemeSwatchConverter();

        /// <inheritdoc/>
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            string part = parameter as string ?? "background";
            ThemePalette? palette = ThemePalettes.Find(value as string);
            int color;
            if (palette != null)
            {
                color = part switch
                {
                    "surface" => palette.Surface,
                    "accent" => palette.AccentText,
                    _ => palette.Background
                };
            }
            else
            {
                bool dark = string.Equals(value as string, "Dark", StringComparison.OrdinalIgnoreCase);
                bool system = string.Equals(value as string, "Default", StringComparison.OrdinalIgnoreCase);
                color = part switch
                {
                    "surface" => dark || system ? 0x232529 : 0xFFFFFF,
                    "accent" => dark ? 0x6CB4F2 : 0x0F6CBD,
                    _ => dark ? 0x18191C : 0xF6F7F9
                };
            }

            return new SolidColorBrush(Color.FromRgb((byte)((color >> 16) & 0xFF), (byte)((color >> 8) & 0xFF), (byte)(color & 0xFF)));
        }

        /// <inheritdoc/>
        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
