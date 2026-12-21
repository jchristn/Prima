namespace Prima.Desktop.Converters
{
    using System;
    using System.Globalization;
    using Avalonia.Data.Converters;
    using Material.Icons;

    /// <summary>
    /// Turns the status of a conversion queue item into an icon.
    /// </summary>
    public sealed class QueueStatusIconConverter : IValueConverter
    {
        /// <summary>
        /// The shared instance for XAML.
        /// </summary>
        public static QueueStatusIconConverter Instance { get; } = new QueueStatusIconConverter();

        /// <inheritdoc/>
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            return (value as string) switch
            {
                "Pending" => MaterialIconKind.Clock,
                "Processing" => MaterialIconKind.Sync,
                "Completed" => MaterialIconKind.CheckCircle,
                "Failed" => MaterialIconKind.AlertCircle,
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
