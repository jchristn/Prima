using System.Threading.Tasks;

namespace Prima.Workbench.Services;

/// <summary>
/// Service for managing first-run experience and welcome wizard.
/// </summary>
public interface IFirstRunService
{
    /// <summary>
    /// Gets whether this is the first time the application has been run.
    /// </summary>
    bool IsFirstRun { get; }

    /// <summary>
    /// Shows the welcome wizard if this is the first run.
    /// </summary>
    /// <returns>True if the wizard was shown, false if it was skipped.</returns>
    Task<bool> ShowWelcomeWizardIfNeededAsync();

    /// <summary>
    /// Marks the first run as complete so the wizard won't show again.
    /// </summary>
    Task MarkFirstRunCompleteAsync();

    /// <summary>
    /// Resets the first-run flag so the wizard will show again.
    /// Used for testing or if the user wants to see the wizard again.
    /// </summary>
    Task ResetFirstRunAsync();
}
