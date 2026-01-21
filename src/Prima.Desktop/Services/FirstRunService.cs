using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Prima.Desktop.Data;
using Prima.Desktop.Views;
using System.Threading.Tasks;

namespace Prima.Desktop.Services;

/// <summary>
/// Service for managing first-run experience and welcome wizard.
/// </summary>
public class FirstRunService : IFirstRunService
{
    private readonly ISettingsRepository _settingsRepository;
    private bool? _isFirstRun;

    /// <summary>
    /// Initializes a new instance of the <see cref="FirstRunService"/> class.
    /// </summary>
    /// <param name="settingsRepository">The settings repository.</param>
    public FirstRunService(ISettingsRepository settingsRepository)
    {
        _settingsRepository = settingsRepository;
    }

    /// <inheritdoc/>
    public bool IsFirstRun
    {
        get
        {
            if (_isFirstRun.HasValue)
                return _isFirstRun.Value;

            // Check synchronously - will be properly loaded in ShowWelcomeWizardIfNeededAsync
            return true;
        }
    }

    /// <inheritdoc/>
    public async Task<bool> ShowWelcomeWizardIfNeededAsync()
    {
        var settings = await _settingsRepository.LoadAsync();
        _isFirstRun = !settings.HasShownWelcomeWizard;

        if (!_isFirstRun.Value)
            return false;

        // Show the welcome wizard
        var wizard = new WelcomeWizard();

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainWindow = desktop.MainWindow;
            if (mainWindow != null)
            {
                await wizard.ShowDialog(mainWindow);

                // Mark as complete if the user chose "Don't show again"
                if (wizard.DontShowAgainChecked)
                {
                    await MarkFirstRunCompleteAsync();
                }

                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public async Task MarkFirstRunCompleteAsync()
    {
        var settings = await _settingsRepository.LoadAsync();
        settings.HasShownWelcomeWizard = true;
        await _settingsRepository.SaveAsync(settings);
        _isFirstRun = false;
    }

    /// <inheritdoc/>
    public async Task ResetFirstRunAsync()
    {
        var settings = await _settingsRepository.LoadAsync();
        settings.HasShownWelcomeWizard = false;
        await _settingsRepository.SaveAsync(settings);
        _isFirstRun = true;
    }
}
