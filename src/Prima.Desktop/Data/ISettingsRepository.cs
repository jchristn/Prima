using System.Threading.Tasks;
using Prima.Desktop.Models;

namespace Prima.Desktop.Data;

/// <summary>
/// Repository for loading and saving application settings.
/// Settings are persisted as JSON and support version migration.
/// </summary>
public interface ISettingsRepository
{
    /// <summary>
    /// Loads application settings from persistent storage.
    /// Returns default settings if no saved settings exist.
    /// </summary>
    /// <returns>The loaded or default application settings.</returns>
    Task<AppSettings> LoadAsync();

    /// <summary>
    /// Saves application settings to persistent storage.
    /// </summary>
    /// <param name="settings">The settings to save.</param>
    Task SaveAsync(AppSettings settings);
}
