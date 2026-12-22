using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Prima.Desktop.Views;

/// <summary>
/// Temperature, length and sampling for the Inference screen, in a small window of its own.
/// It shares the screen's view model, so changes apply to the next generation right away.
/// </summary>
public partial class GenerationSettingsWindow : Window
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GenerationSettingsWindow"/> class.
    /// </summary>
    public GenerationSettingsWindow()
    {
        InitializeComponent();
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    private void OnDone(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
