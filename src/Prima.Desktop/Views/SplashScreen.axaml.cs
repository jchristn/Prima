using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;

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
}
