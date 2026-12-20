using CommunityToolkit.Mvvm.Input;
using Material.Icons;
using Prima.Desktop.Services;
using System.Diagnostics;

namespace Prima.Desktop.ViewModels;

public partial class HomeViewModel : WorkspaceViewModel
{
    public override string Title => "Home";
    public override MaterialIconKind Icon => MaterialIconKind.Home;
    public override string NavigationKey => "home";

    private readonly INavigationService? _navigationService;

    /// <summary>Design-time / test constructor.</summary>
    public HomeViewModel()
    {
    }

    public HomeViewModel(INavigationService navigationService)
    {
        _navigationService = navigationService;
    }

    public string AppVersion => "v0.1.0";
    public string Copyright => "(c)2026 Joel Christner";
    public string RepositoryUrl => "https://github.com/jchristn/prima";
    public string LicenseUrl => "https://github.com/jchristn/prima/blob/main/LICENSE";

    public string AppDescription =>
        "Prima is a desktop application for training, fine-tuning, and running small GPT-style language models " +
        "on your own hardware. Create a model from scratch with your own text, adapt an existing model to a new task, " +
        "chat with it, and export it to GGUF or ONNX. Prima watches your GPU temperature while it works and pauses " +
        "training before your hardware overheats.";

    [RelayCommand]
    private void GoTo(string? navigationKey)
    {
        if (!string.IsNullOrEmpty(navigationKey))
        {
            _navigationService?.NavigateTo(navigationKey);
        }
    }

    [RelayCommand]
    private void OpenRepository()
    {
        OpenUrl(RepositoryUrl);
    }

    [RelayCommand]
    private void OpenLicense()
    {
        OpenUrl(LicenseUrl);
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch
        {
            // Silently ignore if we can't open the URL
        }
    }
}
