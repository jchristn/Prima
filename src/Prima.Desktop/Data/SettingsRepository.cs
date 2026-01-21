using Prima.Desktop.Models;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace Prima.Desktop.Data;

public class SettingsRepository : ISettingsRepository
{
    private readonly string _filePath;
    private const string CurrentVersion = "1.1";

    public SettingsRepository(IPrimaDatabase db)
    {
        _filePath = Path.Combine(db.DataPath, "settings.json");
    }

    public async Task<AppSettings> LoadAsync()
    {
        if (!File.Exists(_filePath))
            return AppSettings.CreateDefaults();

        try
        {
            var json = await File.ReadAllTextAsync(_filePath).ConfigureAwait(false);
            var settings = JsonSerializer.Deserialize<AppSettings>(json) ?? AppSettings.CreateDefaults();

            // Check if migration is needed
            if (NeedsMigration(settings.Version))
            {
                settings = MigrateSettings(settings);
                await SaveAsync(settings).ConfigureAwait(false);
            }

            return settings;
        }
        catch
        {
            return AppSettings.CreateDefaults();
        }
    }

    public async Task SaveAsync(AppSettings settings)
    {
        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(_filePath, json).ConfigureAwait(false);
    }

    /// <summary>
    /// Check if settings need migration based on version comparison.
    /// </summary>
    private bool NeedsMigration(string version)
    {
        return CompareVersions(version, CurrentVersion) < 0;
    }

    /// <summary>
    /// Migrate settings from an older version to the current version.
    /// </summary>
    private AppSettings MigrateSettings(AppSettings settings)
    {
        var fromVersion = settings.Version;

        // Migration from 1.0 to 1.1
        if (CompareVersions(fromVersion, "1.1") < 0)
        {
            // In 1.1, we added new safety settings with better defaults
            // Only set if they're at the old defaults
            if (settings.WarningTemperature == 0)
                settings.WarningTemperature = 75;
            if (settings.ThrottleTemperature == 0)
                settings.ThrottleTemperature = 80;
            if (settings.CriticalTemperature == 0)
                settings.CriticalTemperature = 85;
            if (settings.ShutdownTemperature == 0)
                settings.ShutdownTemperature = 90;

            // Enable thermal logging by default if not set
            settings.EnableThermalLogging = true;
        }

        // Add future migrations here:
        // if (CompareVersions(fromVersion, "1.2") < 0) { ... }

        // Update version to current
        settings.Version = CurrentVersion;

        Console.WriteLine($"[Prima] Settings migrated from {fromVersion} to {CurrentVersion}");
        return settings;
    }

    /// <summary>
    /// Compare two version strings. Returns -1 if v1 &lt; v2, 0 if equal, 1 if v1 &gt; v2.
    /// </summary>
    private static int CompareVersions(string v1, string v2)
    {
        var parts1 = v1.Split('.').Select(s => int.TryParse(s, out var n) ? n : 0).ToArray();
        var parts2 = v2.Split('.').Select(s => int.TryParse(s, out var n) ? n : 0).ToArray();

        var maxLength = Math.Max(parts1.Length, parts2.Length);

        for (int i = 0; i < maxLength; i++)
        {
            var p1 = i < parts1.Length ? parts1[i] : 0;
            var p2 = i < parts2.Length ? parts2[i] : 0;

            if (p1 < p2) return -1;
            if (p1 > p2) return 1;
        }

        return 0;
    }
}
