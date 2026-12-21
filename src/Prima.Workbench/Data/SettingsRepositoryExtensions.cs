using Prima.Workbench.Models;
using System.Threading.Tasks;

namespace Prima.Workbench.Data;

public static class SettingsRepositoryExtensions
{
    /// <summary>
    /// Loads the settings, or returns null when there is no repository or it cannot be read, so that a settings
    /// problem never blocks a job; callers fall back to defaults.
    /// </summary>
    public static async Task<AppSettings?> TryLoadAsync(this ISettingsRepository? repository)
    {
        if (repository == null)
        {
            return null;
        }

        try
        {
            return await repository.LoadAsync();
        }
        catch
        {
            return null;
        }
    }
}
