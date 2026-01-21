using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;

namespace Prima.Desktop.Views;

public partial class ChoiceDialog : Window
{
    public ChoiceDialog()
    {
        InitializeComponent();
    }
}

public partial class ChoiceDialogViewModel : ObservableObject
{
    [ObservableProperty] private string _title;
    [ObservableProperty] private string _message;
    [ObservableProperty] private int _selectedIndex = -1;

    public ObservableCollection<ChoiceOption> Options { get; } = new();

    public ChoiceDialogViewModel(string title, string message, string[] options)
    {
        _title = title;
        _message = message;

        for (int i = 0; i < options.Length; i++)
        {
            Options.Add(new ChoiceOption { Label = options[i], Index = i });
        }
    }

    [RelayCommand]
    private void Select(int index)
    {
        SelectedIndex = index;
        CloseDialog();
    }

    [RelayCommand]
    private void Cancel()
    {
        SelectedIndex = -1;
        CloseDialog();
    }

    private void CloseDialog()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime lifetime)
        {
            foreach (var window in lifetime.Windows)
            {
                if (window is ChoiceDialog dialog && dialog.DataContext == this)
                {
                    dialog.Close();
                    break;
                }
            }
        }
    }
}

public class ChoiceOption
{
    public string Label { get; set; } = string.Empty;
    public int Index { get; set; }
}
