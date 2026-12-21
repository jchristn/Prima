namespace Prima.Workbench.ViewModels;

public partial class MainWindowViewModel : ViewModelBase
{
    public ShellViewModel Shell { get; }

    public MainWindowViewModel(ShellViewModel shellViewModel)
    {
        Shell = shellViewModel;
    }

    protected override void OnDispose()
    {
        Shell.Dispose();
    }
}
