using Avalonia.Data.Converters;
using Avalonia.Media;
using Material.Icons;
using Prima.Workbench.Data;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Prima.Desktop.Converters;

/// <summary>
/// Converts a temperature value to a color brush based on severity thresholds.
/// </summary>
public class TemperatureToColorConverter : IValueConverter
{
    public static readonly TemperatureToColorConverter Instance = new();

    // Threshold temperatures (in Celsius)
    public int WarningTemp { get; set; } = 70;
    public int ThrottleTemp { get; set; } = 80;
    public int CriticalTemp { get; set; } = 85;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not int temp)
            return Brushes.Gray;

        if (temp >= CriticalTemp)
            return new SolidColorBrush(Color.Parse("#D13438")); // Red/Critical
        if (temp >= ThrottleTemp)
            return new SolidColorBrush(Color.Parse("#FF4500")); // OrangeRed/Throttling
        if (temp >= WarningTemp)
            return new SolidColorBrush(Color.Parse("#FF8C00")); // Orange/Warning
        return new SolidColorBrush(Color.Parse("#107C10")); // Green/Normal
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Converts a status string to a color brush.
/// </summary>
public class StatusToColorConverter : IValueConverter
{
    public static readonly StatusToColorConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var status = value?.ToString()?.ToLowerInvariant();
        return status switch
        {
            "normal" => new SolidColorBrush(Color.Parse("#107C10")),
            "warning" => new SolidColorBrush(Color.Parse("#FF8C00")),
            "throttling" => new SolidColorBrush(Color.Parse("#FF4500")),
            "critical" => new SolidColorBrush(Color.Parse("#D13438")),
            _ => Brushes.Gray
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Converts bytes to human-readable format (KB, MB, GB).
/// </summary>
public class BytesToHumanReadableConverter : IValueConverter
{
    public static readonly BytesToHumanReadableConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        long bytes;
        if (value is long l)
            bytes = l;
        else if (value is int i)
            bytes = i;
        else
            return "0 B";

        if (bytes == 0)
            return "0 B";

        string[] suffixes = { "B", "KB", "MB", "GB", "TB" };
        int suffixIndex = 0;
        double size = bytes;
        while (size >= 1024 && suffixIndex < suffixes.Length - 1)
        {
            size /= 1024;
            suffixIndex++;
        }
        return $"{size:F1} {suffixes[suffixIndex]}";
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Converts a boolean to a percentage-based width for progress bars.
/// Parameter should be the maximum width in pixels.
/// </summary>
public class PercentToWidthConverter : IMultiValueConverter
{
    public static readonly PercentToWidthConverter Instance = new();

    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        if (values.Count < 2 || values[0] is not double percent || values[1] is not double maxWidth)
            return 0.0;

        return Math.Max(0, Math.Min(maxWidth, maxWidth * percent / 100.0));
    }
}

/// <summary>
/// Converts ModelFormat enum to Material icon kind.
/// </summary>
public class ModelFormatToIconConverter : IValueConverter
{
    public static readonly ModelFormatToIconConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not ModelFormat format)
            return MaterialIconKind.File;

        return format switch
        {
            ModelFormat.PrimaBinary => MaterialIconKind.Brain,
            ModelFormat.GGUF => MaterialIconKind.Package,
            ModelFormat.ONNX => MaterialIconKind.Cog,
            _ => MaterialIconKind.File
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Converts DateTime values to relative time strings (e.g., "2 days ago").
/// </summary>
public class DateTimeToRelativeConverter : IValueConverter
{
    public static readonly DateTimeToRelativeConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        DateTime dateTime;

        if (value is DateTime dt)
            dateTime = dt;
        else if (value is DateTimeOffset dto)
            dateTime = dto.DateTime;
        else
            return "Unknown";

        if (dateTime == DateTime.MinValue)
            return "Unknown";

        var now = DateTime.Now;
        var diff = now - dateTime;

        if (diff.TotalSeconds < 60)
            return "Just now";
        if (diff.TotalMinutes < 60)
            return $"{(int)diff.TotalMinutes}m ago";
        if (diff.TotalHours < 24)
            return $"{(int)diff.TotalHours}h ago";
        if (diff.TotalDays < 7)
            return $"{(int)diff.TotalDays}d ago";
        if (diff.TotalDays < 30)
            return $"{(int)(diff.TotalDays / 7)}w ago";
        if (diff.TotalDays < 365)
            return dateTime.ToString("MMM d");

        return dateTime.ToString("MMM d, yyyy");
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Converts a boolean to a MaterialIconKind, selecting between two icons based on the value.
/// </summary>
public class BoolToMaterialIconConverter : IValueConverter
{
    public MaterialIconKind TrueIcon { get; set; } = MaterialIconKind.Check;
    public MaterialIconKind FalseIcon { get; set; } = MaterialIconKind.Close;

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is bool boolValue)
        {
            return boolValue ? TrueIcon : FalseIcon;
        }
        return FalseIcon;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Converts a DatasetFormat enum to a Material icon kind.
/// </summary>
public class DatasetFormatToIconConverter : IValueConverter
{
    public static readonly DatasetFormatToIconConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not DatasetFormat format)
            return MaterialIconKind.File;

        return format switch
        {
            DatasetFormat.PlainText => MaterialIconKind.FileDocument,
            DatasetFormat.JSONL => MaterialIconKind.CodeJson,
            _ => MaterialIconKind.File
        };
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Compares a value to the parameter for equality.
/// Used for skeleton loader variants and other conditional styling.
/// </summary>
public class EqualConverter : IValueConverter
{
    public static readonly EqualConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value == null && parameter == null)
            return true;
        if (value == null || parameter == null)
            return false;

        return value.ToString()?.Equals(parameter.ToString(), StringComparison.OrdinalIgnoreCase) ?? false;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Negates a boolean value.
/// </summary>
public class InverseBoolConverter : IValueConverter
{
    public static readonly InverseBoolConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is bool b)
            return !b;
        return false;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is bool b)
            return !b;
        return false;
    }
}

/// <summary>
/// Converts a count to a boolean indicating if the count is zero (for empty states).
/// </summary>
public class CountToIsEmptyConverter : IValueConverter
{
    public static readonly CountToIsEmptyConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is int count)
            return count == 0;
        if (value is long lcount)
            return lcount == 0;
        return true;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Converts a string to a boolean indicating if the string is null or empty.
/// </summary>
public class StringIsNullOrEmptyConverter : IValueConverter
{
    public static readonly StringIsNullOrEmptyConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        return string.IsNullOrEmpty(value?.ToString());
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Converts a TimeSpan to a human-readable duration string.
/// </summary>
public class TimeSpanToHumanReadableConverter : IValueConverter
{
    public static readonly TimeSpanToHumanReadableConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not TimeSpan ts)
            return "0s";

        if (ts.TotalSeconds < 60)
            return $"{ts.Seconds}s";
        if (ts.TotalMinutes < 60)
            return $"{ts.Minutes}m {ts.Seconds}s";
        if (ts.TotalHours < 24)
            return $"{(int)ts.TotalHours}h {ts.Minutes}m";

        return $"{(int)ts.TotalDays}d {ts.Hours}h";
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Combines multiple boolean values with AND logic.
/// </summary>
public class MultiBoolAndConverter : IMultiValueConverter
{
    public static readonly MultiBoolAndConverter Instance = new();

    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        foreach (var value in values)
        {
            if (value is not bool b || !b)
                return false;
        }
        return true;
    }
}

/// <summary>
/// Combines multiple boolean values with OR logic.
/// </summary>
public class MultiBoolOrConverter : IMultiValueConverter
{
    public static readonly MultiBoolOrConverter Instance = new();

    public object? Convert(IList<object?> values, Type targetType, object? parameter, CultureInfo culture)
    {
        foreach (var value in values)
        {
            if (value is bool b && b)
                return true;
        }
        return false;
    }
}
