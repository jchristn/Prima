using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Material.Icons;

namespace Prima.Desktop.Views;

public partial class ConfirmationDialog : Window
{
    public bool Result { get; private set; }

    public ConfirmationDialog()
    {
        InitializeComponent();
    }

    private void OnConfirm(object? sender, RoutedEventArgs e)
    {
        Result = true;
        Close();
    }

    private void OnCancel(object? sender, RoutedEventArgs e)
    {
        Result = false;
        Close();
    }
}

public partial class ConfirmationDialogViewModel : ObservableObject
{
    [ObservableProperty]
    private string _title = "Confirm";

    [ObservableProperty]
    private string _message = "";

    [ObservableProperty]
    private string? _detail;

    [ObservableProperty]
    private string _confirmText = "OK";

    [ObservableProperty]
    private string _cancelText = "Cancel";

    [ObservableProperty]
    private bool _showCancel = true;

    [ObservableProperty]
    private bool _isDestructive;

    [ObservableProperty]
    private MaterialIconKind _icon = MaterialIconKind.AlertCircleOutline;

    public bool HasDetail => !string.IsNullOrEmpty(Detail);

    /// <summary>The color family of the icon: accent, warning or error.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWarningTone))]
    [NotifyPropertyChangedFor(nameof(IsErrorTone))]
    private DialogTone _tone = DialogTone.Accent;

    /// <summary>True when the icon uses the theme's warning colors.</summary>
    public bool IsWarningTone => Tone == DialogTone.Warning;

    /// <summary>True when the icon uses the theme's error colors.</summary>
    public bool IsErrorTone => Tone == DialogTone.Error;

    public static ConfirmationDialogViewModel CreateInfo(string title, string message, string? detail = null)
    {
        return new ConfirmationDialogViewModel
        {
            Title = title,
            Message = message,
            Detail = detail,
            Icon = MaterialIconKind.InformationOutline,
            IsDestructive = false,
            ShowCancel = false,
            ConfirmText = "OK"
        };
    }

    public static ConfirmationDialogViewModel CreateConfirm(string title, string message, string? detail = null)
    {
        return new ConfirmationDialogViewModel
        {
            Title = title,
            Message = message,
            Detail = detail,
            Icon = MaterialIconKind.AlertCircleOutline,
            IsDestructive = false,
            ConfirmText = "Yes",
            CancelText = "No"
        };
    }

    /// <summary>
    /// A message about something that went wrong, with only an OK button.
    /// </summary>
    public static ConfirmationDialogViewModel CreateError(string title, string message, string? detail = null)
    {
        return new ConfirmationDialogViewModel
        {
            Title = title,
            Message = message,
            Detail = detail,
            Icon = MaterialIconKind.CloseCircleOutline,
            Tone = DialogTone.Error,
            ShowCancel = false,
            ConfirmText = "OK"
        };
    }

    /// <summary>
    /// A warning with only an OK button.
    /// </summary>
    public static ConfirmationDialogViewModel CreateNotice(string title, string message, string? detail = null)
    {
        return new ConfirmationDialogViewModel
        {
            Title = title,
            Message = message,
            Detail = detail,
            Icon = MaterialIconKind.AlertOutline,
            Tone = DialogTone.Warning,
            ShowCancel = false,
            ConfirmText = "OK"
        };
    }

    public static ConfirmationDialogViewModel CreateDelete(string itemName, string? detail = null)
    {
        return new ConfirmationDialogViewModel
        {
            Title = "Delete " + itemName,
            Message = $"Are you sure you want to delete this {itemName.ToLower()}? This action cannot be undone.",
            Detail = detail,
            Icon = MaterialIconKind.DeleteOutline,
            Tone = DialogTone.Error,
            IsDestructive = true,
            ConfirmText = "Delete",
            CancelText = "Cancel"
        };
    }

    public static ConfirmationDialogViewModel CreateWarning(string title, string message, string? detail = null)
    {
        return new ConfirmationDialogViewModel
        {
            Title = title,
            Message = message,
            Detail = detail,
            Icon = MaterialIconKind.AlertOutline,
            Tone = DialogTone.Warning,
            IsDestructive = true,
            ConfirmText = "Continue",
            CancelText = "Cancel"
        };
    }
}

/// <summary>
/// The color family of a dialog's icon.
/// </summary>
public enum DialogTone
{
    /// <summary>The theme's accent color.</summary>
    Accent,

    /// <summary>The theme's warning color.</summary>
    Warning,

    /// <summary>The theme's error color.</summary>
    Error
}
