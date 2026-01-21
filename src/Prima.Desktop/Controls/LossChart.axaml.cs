using Avalonia;
using Avalonia.Controls;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;

namespace Prima.Desktop.Controls;

public partial class LossChart : UserControl
{
    public static readonly StyledProperty<double> ChartHeightProperty =
        AvaloniaProperty.Register<LossChart, double>(nameof(ChartHeight), 180);

    public static readonly StyledProperty<ISeries[]?> SeriesProperty =
        AvaloniaProperty.Register<LossChart, ISeries[]?>(nameof(Series));

    public static readonly StyledProperty<Axis[]?> XAxesProperty =
        AvaloniaProperty.Register<LossChart, Axis[]?>(nameof(XAxes));

    public static readonly StyledProperty<Axis[]?> YAxesProperty =
        AvaloniaProperty.Register<LossChart, Axis[]?>(nameof(YAxes));

    public double ChartHeight
    {
        get => GetValue(ChartHeightProperty);
        set => SetValue(ChartHeightProperty, value);
    }

    public ISeries[]? Series
    {
        get => GetValue(SeriesProperty);
        set => SetValue(SeriesProperty, value);
    }

    public Axis[]? XAxes
    {
        get => GetValue(XAxesProperty);
        set => SetValue(XAxesProperty, value);
    }

    public Axis[]? YAxes
    {
        get => GetValue(YAxesProperty);
        set => SetValue(YAxesProperty, value);
    }

    public LossChart()
    {
        InitializeComponent();
    }
}
