using Avalonia;
using Avalonia.Controls;
using System.Windows.Input;

namespace Prima.Desktop.Controls;

public partial class DeviceSafetyPanel : UserControl
{
    public static readonly StyledProperty<string?> DeviceNameProperty =
        AvaloniaProperty.Register<DeviceSafetyPanel, string?>(nameof(DeviceName), "Detecting...");

    public static readonly StyledProperty<string?> DeviceMemoryProperty =
        AvaloniaProperty.Register<DeviceSafetyPanel, string?>(nameof(DeviceMemory));

    public static readonly StyledProperty<string?> DeviceStatusProperty =
        AvaloniaProperty.Register<DeviceSafetyPanel, string?>(nameof(DeviceStatus));

    public static readonly StyledProperty<string[]?> DeviceTypesProperty =
        AvaloniaProperty.Register<DeviceSafetyPanel, string[]?>(nameof(DeviceTypes));

    public static readonly StyledProperty<string?> SelectedDeviceTypeProperty =
        AvaloniaProperty.Register<DeviceSafetyPanel, string?>(nameof(SelectedDeviceType), "Auto");

    public static readonly StyledProperty<string[]?> SafetyModesProperty =
        AvaloniaProperty.Register<DeviceSafetyPanel, string[]?>(nameof(SafetyModes));

    public static readonly StyledProperty<string?> SelectedSafetyModeProperty =
        AvaloniaProperty.Register<DeviceSafetyPanel, string?>(nameof(SelectedSafetyMode), "Balanced");

    public static readonly StyledProperty<bool> ThermalProtectionEnabledProperty =
        AvaloniaProperty.Register<DeviceSafetyPanel, bool>(nameof(ThermalProtectionEnabled), true);

    public static readonly StyledProperty<ICommand?> RefreshCommandProperty =
        AvaloniaProperty.Register<DeviceSafetyPanel, ICommand?>(nameof(RefreshCommand));

    public static readonly StyledProperty<ICommand?> AdvancedSettingsCommandProperty =
        AvaloniaProperty.Register<DeviceSafetyPanel, ICommand?>(nameof(AdvancedSettingsCommand));

    public string? DeviceName
    {
        get => GetValue(DeviceNameProperty);
        set => SetValue(DeviceNameProperty, value);
    }

    public string? DeviceMemory
    {
        get => GetValue(DeviceMemoryProperty);
        set => SetValue(DeviceMemoryProperty, value);
    }

    public string? DeviceStatus
    {
        get => GetValue(DeviceStatusProperty);
        set => SetValue(DeviceStatusProperty, value);
    }

    public string[]? DeviceTypes
    {
        get => GetValue(DeviceTypesProperty);
        set => SetValue(DeviceTypesProperty, value);
    }

    public string? SelectedDeviceType
    {
        get => GetValue(SelectedDeviceTypeProperty);
        set => SetValue(SelectedDeviceTypeProperty, value);
    }

    public string[]? SafetyModes
    {
        get => GetValue(SafetyModesProperty);
        set => SetValue(SafetyModesProperty, value);
    }

    public string? SelectedSafetyMode
    {
        get => GetValue(SelectedSafetyModeProperty);
        set => SetValue(SelectedSafetyModeProperty, value);
    }

    public bool ThermalProtectionEnabled
    {
        get => GetValue(ThermalProtectionEnabledProperty);
        set => SetValue(ThermalProtectionEnabledProperty, value);
    }

    public ICommand? RefreshCommand
    {
        get => GetValue(RefreshCommandProperty);
        set => SetValue(RefreshCommandProperty, value);
    }

    public ICommand? AdvancedSettingsCommand
    {
        get => GetValue(AdvancedSettingsCommandProperty);
        set => SetValue(AdvancedSettingsCommandProperty, value);
    }

    public DeviceSafetyPanel()
    {
        InitializeComponent();
    }
}
