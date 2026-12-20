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
    private MaterialIconKind _icon = MaterialIconKind.HelpCircle;

    public bool HasDetail => !string.IsNullOrEmpty(Detail);

    public IBrush IconBrush => IsDestructive
        ? new SolidColorBrush(Color.Parse("#C42B1C"))
        : new SolidColorBrush(Color.Parse("#0F6CBD"));

    public static ConfirmationDialogViewModel CreateInfo(string title, string message, string? detail = null)
    {
        return new ConfirmationDialogViewModel
        {
            Title = title,
            Message = message,
            Detail = detail,
            Icon = MaterialIconKind.Information,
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
            Icon = MaterialIconKind.HelpCircle,
            IsDestructive = false,
            ConfirmText = "Confirm",
            CancelText = "Cancel"
        };
    }

    public static ConfirmationDialogViewModel CreateDelete(string itemName, string? detail = null)
    {
        return new ConfirmationDialogViewModel
        {
            Title = "Delete " + itemName,
            Message = $"Are you sure you want to delete this {itemName.ToLower()}? This action cannot be undone.",
            Detail = detail,
            Icon = MaterialIconKind.Delete,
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
            Icon = MaterialIconKind.Alert,
            IsDestructive = true,
            ConfirmText = "Continue",
            CancelText = "Cancel"
        };
    }
}
