using Avalonia;
using Avalonia.Controls;

namespace Prima.Desktop.Controls;

/// <summary>
/// A help icon that displays a tooltip with contextual help text.
/// </summary>
public partial class HelpTooltip : UserControl
{
    public static readonly StyledProperty<string?> HelpTextProperty =
        AvaloniaProperty.Register<HelpTooltip, string?>(nameof(HelpText));

    /// <summary>
    /// Gets or sets the help text to display in the tooltip.
    /// </summary>
    public string? HelpText
    {
        get => GetValue(HelpTextProperty);
        set => SetValue(HelpTextProperty, value);
    }

    public HelpTooltip()
    {
        InitializeComponent();
    }
}
