using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Prima.Desktop.Utilities;
using Prima.Workbench.Utilities;

namespace Prima.Desktop.Views;

/// <summary>
/// The window shown while the app starts, and again as About from the Prima menu.
/// </summary>
public partial class SplashScreen : Window
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SplashScreen"/> class, for startup.
    /// </summary>
    public SplashScreen()
        : this(false)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SplashScreen"/> class.
    /// </summary>
    /// <param name="about">True to show it as About: the version instead of the loading message, closed by
    /// Esc, a click on the logo, or switching to another window.</param>
    public SplashScreen(bool about)
    {
        InitializeComponent();
        DataContext = new SplashScreenViewModel { IsAbout = about, LoadingMessage = about ? "Version " + ProductVersion.Display.TrimStart('v') : "Initializing..." };
        if (about)
        {
            ShowInTaskbar = false;
            Deactivated += (sender, args) => Close();
            PointerPressed += (sender, args) =>
            {
                if (args.Source is not Visual visual || visual.FindAncestorOfType<Button>(true) == null)
                {
                    Close();
                }
            };
            KeyDown += (sender, args) =>
            {
                if (args.Key == Key.Escape || args.Key == Key.Enter)
                {
                    Close();
                }
            };
        }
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

    /// <summary>True when the window is shown as About rather than at startup.</summary>
    [ObservableProperty]
    private bool _isAbout;

    [RelayCommand]
    private static void OpenRepository() => WebLinks.Open(WebLinks.Repository);

    [RelayCommand]
    private static void OpenDiscord() => WebLinks.Open(WebLinks.Discord);
}
