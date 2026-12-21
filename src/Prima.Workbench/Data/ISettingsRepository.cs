using System;
using System.Threading.Tasks;
using Prima.Workbench.Models;

namespace Prima.Workbench.Data;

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

    /// <summary>
    /// Changes some settings and keeps all others as they are on disk.
    /// </summary>
    /// <param name="change">Sets the values to change.</param>
    /// <returns>The settings as saved.</returns>
    async Task<AppSettings> UpdateAsync(Action<AppSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        AppSettings settings = await LoadAsync().ConfigureAwait(false);
        change(settings);
        await SaveAsync(settings).ConfigureAwait(false);
        return settings;
    }
}
