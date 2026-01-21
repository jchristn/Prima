using Avalonia;
using Avalonia.Controls;

namespace Prima.Desktop.Controls;

/// <summary>
/// A popup control that displays detailed parameter reference information.
/// Shows parameter name, description, default value, valid range, examples, and tips.
/// </summary>
public partial class ParameterReferencePopup : UserControl
{
    /// <summary>
    /// Defines the <see cref="ParameterName"/> property.
    /// </summary>
    public static readonly StyledProperty<string?> ParameterNameProperty =
        AvaloniaProperty.Register<ParameterReferencePopup, string?>(nameof(ParameterName));

    /// <summary>
    /// Defines the <see cref="Description"/> property.
    /// </summary>
    public static readonly StyledProperty<string?> DescriptionProperty =
        AvaloniaProperty.Register<ParameterReferencePopup, string?>(nameof(Description));

    /// <summary>
    /// Defines the <see cref="DefaultValue"/> property.
    /// </summary>
    public static readonly StyledProperty<string?> DefaultValueProperty =
        AvaloniaProperty.Register<ParameterReferencePopup, string?>(nameof(DefaultValue));

    /// <summary>
    /// Defines the <see cref="ValidRange"/> property.
    /// </summary>
    public static readonly StyledProperty<string?> ValidRangeProperty =
        AvaloniaProperty.Register<ParameterReferencePopup, string?>(nameof(ValidRange));

    /// <summary>
    /// Defines the <see cref="Example"/> property.
    /// </summary>
    public static readonly StyledProperty<string?> ExampleProperty =
        AvaloniaProperty.Register<ParameterReferencePopup, string?>(nameof(Example));

    /// <summary>
    /// Defines the <see cref="Tip"/> property.
    /// </summary>
    public static readonly StyledProperty<string?> TipProperty =
        AvaloniaProperty.Register<ParameterReferencePopup, string?>(nameof(Tip));

    /// <summary>
    /// Gets or sets the parameter name displayed in the popup header.
    /// </summary>
    public string? ParameterName
    {
        get => GetValue(ParameterNameProperty);
        set => SetValue(ParameterNameProperty, value);
    }

    /// <summary>
    /// Gets or sets the description explaining what the parameter does.
    /// </summary>
    public string? Description
    {
        get => GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    /// <summary>
    /// Gets or sets the default value for the parameter.
    /// </summary>
    public string? DefaultValue
    {
        get => GetValue(DefaultValueProperty);
        set => SetValue(DefaultValueProperty, value);
    }

    /// <summary>
    /// Gets or sets the valid range description (e.g., "0.0 - 1.0" or "1 - 2048").
    /// </summary>
    public string? ValidRange
    {
        get => GetValue(ValidRangeProperty);
        set => SetValue(ValidRangeProperty, value);
    }

    /// <summary>
    /// Gets or sets an example value or usage.
    /// </summary>
    public string? Example
    {
        get => GetValue(ExampleProperty);
        set => SetValue(ExampleProperty, value);
    }

    /// <summary>
    /// Gets or sets an optional tip or warning about the parameter.
    /// </summary>
    public string? Tip
    {
        get => GetValue(TipProperty);
        set => SetValue(TipProperty, value);
    }

    /// <summary>
    /// Gets whether any detail fields are populated.
    /// </summary>
    public bool HasDetails =>
        !string.IsNullOrEmpty(DefaultValue) ||
        !string.IsNullOrEmpty(ValidRange) ||
        !string.IsNullOrEmpty(Example);

    /// <summary>
    /// Initializes a new instance of the <see cref="ParameterReferencePopup"/> class.
    /// </summary>
    public ParameterReferencePopup()
    {
        InitializeComponent();
    }
}
