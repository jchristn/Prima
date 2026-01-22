using CommunityToolkit.Mvvm.Input;
using Material.Icons;
using System.Diagnostics;

namespace Prima.Desktop.ViewModels;

public partial class HomeViewModel : WorkspaceViewModel
{
    public override string Title => "Home";
    public override MaterialIconKind Icon => MaterialIconKind.Home;
    public override string NavigationKey => "home";

    public string AppVersion => "v0.1.0";
    public string Copyright => "(c)2026 Joel Christner";
    public string RepositoryUrl => "https://github.com/jchristn/prima";
    public string LicenseUrl => "https://github.com/jchristn/prima/blob/main/LICENSE";

    public string AppDescription =>
        "Prima is a desktop application for training, fine-tuning, and running inference on small language models. " +
        "Built with .NET and Avalonia UI, Prima provides an intuitive interface for machine learning practitioners " +
        "to create custom language models from scratch or fine-tune existing ones on their own hardware. " +
        "Features include real-time training progress monitoring, GPU thermal protection, model library management, " +
        "and an interactive inference chat interface.";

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
