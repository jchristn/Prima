using Avalonia;
using Avalonia.Controls;

namespace Prima.Desktop.Controls;

public partial class SkeletonLoader : UserControl
{
    public static readonly StyledProperty<string?> VariantProperty =
        AvaloniaProperty.Register<SkeletonLoader, string?>(nameof(Variant));

    /// <summary>
    /// Gets or sets the skeleton variant type.
    /// Supported values: List, CardGrid, Form, Chart, or empty/null for default.
    /// </summary>
    public string? Variant
    {
        get => GetValue(VariantProperty);
        set => SetValue(VariantProperty, value);
    }

    // Computed properties for visibility
    public bool ShowDefault => string.IsNullOrEmpty(Variant);
    public bool ShowList => string.Equals(Variant, "List", System.StringComparison.OrdinalIgnoreCase);
    public bool ShowCardGrid => string.Equals(Variant, "CardGrid", System.StringComparison.OrdinalIgnoreCase);
    public bool ShowForm => string.Equals(Variant, "Form", System.StringComparison.OrdinalIgnoreCase);
    public bool ShowChart => string.Equals(Variant, "Chart", System.StringComparison.OrdinalIgnoreCase);

    public SkeletonLoader()
    {
        InitializeComponent();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == VariantProperty)
        {
            // Notify the UI about computed property changes
            RaisePropertyChanged(ShowDefaultProperty, !ShowDefault, ShowDefault);
            RaisePropertyChanged(ShowListProperty, !ShowList, ShowList);
            RaisePropertyChanged(ShowCardGridProperty, !ShowCardGrid, ShowCardGrid);
            RaisePropertyChanged(ShowFormProperty, !ShowForm, ShowForm);
            RaisePropertyChanged(ShowChartProperty, !ShowChart, ShowChart);
        }
    }

    // Define Avalonia properties for computed values so they can notify changes
    public static readonly DirectProperty<SkeletonLoader, bool> ShowDefaultProperty =
        AvaloniaProperty.RegisterDirect<SkeletonLoader, bool>(
            nameof(ShowDefault),
            o => o.ShowDefault);

    public static readonly DirectProperty<SkeletonLoader, bool> ShowListProperty =
        AvaloniaProperty.RegisterDirect<SkeletonLoader, bool>(
            nameof(ShowList),
            o => o.ShowList);

    public static readonly DirectProperty<SkeletonLoader, bool> ShowCardGridProperty =
        AvaloniaProperty.RegisterDirect<SkeletonLoader, bool>(
            nameof(ShowCardGrid),
            o => o.ShowCardGrid);

    public static readonly DirectProperty<SkeletonLoader, bool> ShowFormProperty =
        AvaloniaProperty.RegisterDirect<SkeletonLoader, bool>(
            nameof(ShowForm),
            o => o.ShowForm);

    public static readonly DirectProperty<SkeletonLoader, bool> ShowChartProperty =
        AvaloniaProperty.RegisterDirect<SkeletonLoader, bool>(
            nameof(ShowChart),
            o => o.ShowChart);
}
