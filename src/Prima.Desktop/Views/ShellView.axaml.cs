using Avalonia.Controls;
using Avalonia.Input;

namespace Prima.Desktop.Views;

public partial class ShellView : UserControl
{
    public ShellView()
    {
        InitializeComponent();
    }

    private void GpuMonitor_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        // Toggle GPU monitor expansion
        if (DataContext is Workbench.ViewModels.ShellViewModel vm)
        {
            vm.GpuMonitor.ToggleExpandedCommand.Execute(null);
        }
    }
}
