using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Prima.Desktop.Views;

/// <summary>
/// First-run welcome wizard that introduces the app's key features.
/// </summary>
public partial class WelcomeWizard : Window
{
    private int _currentPage = 0;
    private const int TotalPages = 3;

    /// <summary>
    /// Gets whether the user chose not to show the wizard again.
    /// </summary>
    public bool DontShowAgainChecked => DontShowAgain?.IsChecked ?? true;

    /// <summary>
    /// Initializes a new instance of the <see cref="WelcomeWizard"/> class.
    /// </summary>
    public WelcomeWizard()
    {
        InitializeComponent();
        UpdateUI();
    }

    private void OnBack(object? sender, RoutedEventArgs e)
    {
        if (_currentPage > 0)
        {
            _currentPage--;
            WizardCarousel.Previous();
            UpdateUI();
        }
    }

    private void OnNext(object? sender, RoutedEventArgs e)
    {
        if (_currentPage < TotalPages - 1)
        {
            _currentPage++;
            WizardCarousel.Next();
            UpdateUI();
        }
    }

    private void OnFinish(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void UpdateUI()
    {
        // Update navigation buttons
        BackButton.IsVisible = _currentPage > 0;
        NextButton.IsVisible = _currentPage < TotalPages - 1;
        FinishButton.IsVisible = _currentPage == TotalPages - 1;

        // Update page indicators
        UpdateDot(Dot1, _currentPage == 0);
        UpdateDot(Dot2, _currentPage == 1);
        UpdateDot(Dot3, _currentPage == 2);
    }

    private void UpdateDot(Avalonia.Controls.Shapes.Ellipse dot, bool isActive)
    {
        if (dot == null) return;

        if (isActive)
        {
            dot.Fill = this.TryFindResource("AccentBrush", ActualThemeVariant, out var accent) ? accent as IBrush : null;
        }
        else
        {
            dot.Fill = this.TryFindResource("TextDisabledBrush", ActualThemeVariant, out var muted) ? muted as IBrush : null;
        }
    }
}
