namespace Prima.Desktop.Converters
{
    using System;
    using System.Globalization;
    using Avalonia.Data.Converters;
    using Material.Icons;

    /// <summary>
    /// Turns a workspace's navigation key into its icon in the navigation rail.
    /// </summary>
    public sealed class NavigationIconConverter : IValueConverter
    {
        /// <summary>
        /// The shared instance for XAML.
        /// </summary>
        public static NavigationIconConverter Instance { get; } = new NavigationIconConverter();

        /// <inheritdoc/>
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            return (value as string) switch
            {
                "home" => MaterialIconKind.HomeOutline,
                "training" => MaterialIconKind.School,
                "finetuning" => MaterialIconKind.Tune,
                "inference" => MaterialIconKind.MessageTextOutline,
                "models" => MaterialIconKind.Brain,
                "data" => MaterialIconKind.FolderTextOutline,
                "conversion" => MaterialIconKind.SwapHorizontal,
                "settings" => MaterialIconKind.CogOutline,
                _ => MaterialIconKind.HelpCircle
            };
        }

        /// <inheritdoc/>
        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
