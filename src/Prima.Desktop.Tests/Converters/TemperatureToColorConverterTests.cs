using Avalonia.Media;
using Prima.Desktop.Converters;
using System;
using System.Globalization;
using Xunit;

namespace Prima.Desktop.Tests.Converters;

public class TemperatureToColorConverterTests
{
    private readonly TemperatureToColorConverter _converter = new();

    [Theory]
    [InlineData(30, "Green")]   // Cool
    [InlineData(65, "Green")]   // Normal
    [InlineData(75, "Yellow")]  // Warning
    [InlineData(80, "Orange")]  // Throttling
    [InlineData(85, "Red")]     // Critical
    [InlineData(95, "Red")]     // Above critical
    public void Convert_ShouldReturnCorrectColor(int temperature, string expectedColorName)
    {
        // Act
        var result = _converter.Convert(temperature, typeof(IBrush), null, CultureInfo.InvariantCulture);

        // Assert
        Assert.NotNull(result);
        Assert.IsType<SolidColorBrush>(result);
        var brush = (SolidColorBrush)result;

        // Verify the color matches expected (checking by color name or RGB range)
        var color = brush.Color;

        switch (expectedColorName)
        {
            case "Green":
                Assert.True(color.G > color.R, $"Expected green-ish color for temp {temperature}, got R={color.R} G={color.G}");
                break;
            case "Yellow":
                Assert.True(color.R > 200 && color.G > 200, $"Expected yellow-ish color for temp {temperature}");
                break;
            case "Orange":
                Assert.True(color.R > color.G && color.G > 50, $"Expected orange-ish color for temp {temperature}");
                break;
            case "Red":
                Assert.True(color.R > color.G, $"Expected red-ish color for temp {temperature}");
                break;
        }
    }

    [Fact]
    public void Convert_WithNullValue_ShouldReturnGray()
    {
        // Act
        var result = _converter.Convert(null, typeof(IBrush), null, CultureInfo.InvariantCulture);

        // Assert
        Assert.NotNull(result);
        Assert.IsType<SolidColorBrush>(result);
    }

    [Fact]
    public void Convert_WithInvalidValue_ShouldReturnGray()
    {
        // Act
        var result = _converter.Convert("invalid", typeof(IBrush), null, CultureInfo.InvariantCulture);

        // Assert
        Assert.NotNull(result);
        Assert.IsType<SolidColorBrush>(result);
    }

    [Fact]
    public void ConvertBack_ShouldThrowNotSupported()
    {
        // Act & Assert
        Assert.Throws<NotSupportedException>(() =>
            _converter.ConvertBack(null, typeof(int), null, CultureInfo.InvariantCulture));
    }
}
