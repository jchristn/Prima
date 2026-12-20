using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Prima.Desktop.Views;

public partial class InputDialog : Window
{
    public InputDialog()
    {
        InitializeComponent();

        // Put the caret in the text box so the user can type straight away.
        Opened += (_, _) =>
        {
            var box = this.FindControl<TextBox>("InputBox");
            box?.Focus();
            box?.SelectAll();
        };
    }
}

public partial class InputDialogViewModel : ObservableObject
{
    [ObservableProperty] private string _title;
    [ObservableProperty] private string _message;
    [ObservableProperty] private string _inputText;
    [ObservableProperty] private bool _confirmed;

    public InputDialogViewModel(string title, string message, string? defaultValue = null)
    {
        _title = title;
        _message = message;
        _inputText = defaultValue ?? string.Empty;
    }

    [RelayCommand]
    private void Confirm()
    {
        Confirmed = true;
        CloseDialog();
    }

    [RelayCommand]
    private void Cancel()
    {
        Confirmed = false;
        CloseDialog();
    }

    private void CloseDialog()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime lifetime)
        {
            foreach (var window in lifetime.Windows)
            {
                if (window is InputDialog dialog && dialog.DataContext == this)
                {
                    dialog.Close();
                    break;
                }
            }
        }
    }
}
