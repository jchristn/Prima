using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Prima.Desktop.Utilities;
using Prima.Workbench.Utilities;

namespace Prima.Desktop.Views;

public partial class SplashScreen : Window
{
    public SplashScreen()
    {
        InitializeComponent();
        DataContext = new SplashScreenViewModel();
    }

    public void UpdateMessage(string message)
    {
        if (DataContext is SplashScreenViewModel vm)
        {
            vm.LoadingMessage = message;
        }
    }
}

public partial class SplashScreenViewModel : ObservableObject
{
    [ObservableProperty]
    private string _loadingMessage = "Initializing...";

    [RelayCommand]
    private static void OpenRepository() => WebLinks.Open(WebLinks.Repository);

    [RelayCommand]
    private static void OpenDiscord() => WebLinks.Open(WebLinks.Discord);
}
