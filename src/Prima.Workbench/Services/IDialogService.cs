using System.Threading.Tasks;

namespace Prima.Workbench.Services;

/// <summary>
/// Service for displaying dialogs and file pickers.
/// </summary>
public interface IDialogService
{
    /// <summary>
    /// Show an information message box.
    /// </summary>
    Task ShowInfoAsync(string title, string message);

    /// <summary>
    /// Show a warning message box.
    /// </summary>
    Task ShowWarningAsync(string title, string message);

    /// <summary>
    /// Show an error message box.
    /// </summary>
    Task ShowErrorAsync(string title, string message);

    /// <summary>
    /// Show a confirmation dialog.
    /// </summary>
    /// <returns>True if confirmed, false otherwise.</returns>
    Task<bool> ShowConfirmAsync(string title, string message);

    /// <summary>
    /// Show a delete confirmation dialog with destructive styling.
    /// </summary>
    /// <param name="itemName">The type of item being deleted (e.g., "Model", "Dataset").</param>
    /// <param name="detail">Optional detail text about what will be deleted.</param>
    /// <returns>True if confirmed, false otherwise.</returns>
    Task<bool> ShowDeleteConfirmAsync(string itemName, string? detail = null);

    /// <summary>
    /// Show a warning confirmation dialog with destructive styling.
    /// </summary>
    /// <returns>True if user chose to continue, false otherwise.</returns>
    Task<bool> ShowWarningConfirmAsync(string title, string message, string? detail = null);

    /// <summary>
    /// Show a folder picker dialog.
    /// </summary>
    /// <returns>Selected folder path or null if cancelled.</returns>
    Task<string?> PickFolderAsync(string? title = null, string? startLocation = null);

    /// <summary>
    /// Show a file picker dialog for opening files.
    /// </summary>
    /// <returns>Selected file path or null if cancelled.</returns>
    Task<string?> PickOpenFileAsync(string? title = null, string[]? filters = null, string? startLocation = null);

    /// <summary>
    /// Show a file picker dialog for saving files.
    /// </summary>
    /// <returns>Selected file path or null if cancelled.</returns>
    Task<string?> PickSaveFileAsync(string? title = null, string? defaultFileName = null, string[]? filters = null, string? startLocation = null);

    /// <summary>
    /// Show a file picker dialog for selecting multiple files.
    /// </summary>
    /// <returns>Selected file paths or null if cancelled.</returns>
    Task<string[]?> PickFilesAsync(string? title = null, string[]? filters = null, string? startLocation = null);

    /// <summary>
    /// Show a choice dialog with multiple options.
    /// </summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="message">Message to display.</param>
    /// <param name="options">Array of option labels.</param>
    /// <returns>Index of selected option (0-based), or -1 if cancelled.</returns>
    Task<int> ShowChoiceAsync(string title, string message, string[] options);

    /// <summary>
    /// Show an input dialog for text entry.
    /// </summary>
    /// <param name="title">Dialog title.</param>
    /// <param name="message">Message to display.</param>
    /// <param name="defaultValue">Default value for the input field.</param>
    /// <returns>Entered text, or null if cancelled.</returns>
    Task<string?> ShowInputAsync(string title, string message, string? defaultValue = null);
}
