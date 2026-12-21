using Prima.Workbench.Models;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace Prima.Workbench.Data;

/// <summary>
/// Implementation of database migration service.
/// </summary>
public class DatabaseMigrationService : IDatabaseMigrationService
{
    private readonly IPrimaDatabase _database;
    private readonly ISettingsRepository _settingsRepository;
    private readonly string _backupFolder;

    /// <summary>
    /// Current database schema version.
    /// </summary>
    public string CurrentVersion => "1.1";

    public DatabaseMigrationService(IPrimaDatabase database, ISettingsRepository settingsRepository)
    {
        _database = database;
        _settingsRepository = settingsRepository;
        _backupFolder = Path.Combine(_database.DataPath, "backups");
    }

    public async Task<bool> IsMigrationNeededAsync()
    {
        try
        {
            var settings = await _settingsRepository.LoadAsync();
            return CompareVersions(settings.Version, CurrentVersion) < 0;
        }
        catch
        {
            // If settings can't be loaded, assume migration needed
            return true;
        }
    }

    public async Task<MigrationResult> MigrateAsync()
    {
        AppSettings settings;
        string fromVersion;

        try
        {
            settings = await _settingsRepository.LoadAsync();
            fromVersion = settings.Version;
        }
        catch
        {
            // Can't load settings, start fresh
            settings = AppSettings.CreateDefaults();
            fromVersion = "0.0";
        }

        if (CompareVersions(fromVersion, CurrentVersion) >= 0)
        {
            return new MigrationResult(true, fromVersion, CurrentVersion, "No migration needed");
        }

        try
        {
            // Create backup before migration
            await CreateBackupAsync();

            // Apply migrations in order
            if (CompareVersions(fromVersion, "1.0") < 0)
            {
                MigrateToV1_0(settings);
            }

            if (CompareVersions(fromVersion, "1.1") < 0)
            {
                MigrateToV1_1(settings);
            }

            // Update version and save
            settings.Version = CurrentVersion;
            await _settingsRepository.SaveAsync(settings);

            // Cleanup old backups
            await CleanupBackupsAsync(7);

            return new MigrationResult(true, fromVersion, CurrentVersion);
        }
        catch (Exception ex)
        {
            return new MigrationResult(false, fromVersion, CurrentVersion, ex.Message);
        }
    }

    public async Task<string?> CreateBackupAsync()
    {
        try
        {
            Directory.CreateDirectory(_backupFolder);

            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var backupPath = Path.Combine(_backupFolder, $"prima_backup_{timestamp}");

            Directory.CreateDirectory(backupPath);

            // Backup all JSON files
            var dataFiles = Directory.GetFiles(_database.DataPath, "*.json");
            foreach (var file in dataFiles)
            {
                var fileName = Path.GetFileName(file);
                File.Copy(file, Path.Combine(backupPath, fileName), overwrite: true);
            }

            return backupPath;
        }
        catch
        {
            return null;
        }
    }

    public async Task<bool> RestoreBackupAsync(string backupPath)
    {
        if (!Directory.Exists(backupPath))
            return false;

        try
        {
            // Restore all JSON files from backup
            var backupFiles = Directory.GetFiles(backupPath, "*.json");
            foreach (var file in backupFiles)
            {
                var fileName = Path.GetFileName(file);
                var targetPath = Path.Combine(_database.DataPath, fileName);
                File.Copy(file, targetPath, overwrite: true);
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    public Task<string[]> GetAvailableBackupsAsync()
    {
        if (!Directory.Exists(_backupFolder))
            return Task.FromResult(Array.Empty<string>());

        var backups = Directory.GetDirectories(_backupFolder, "prima_backup_*")
            .OrderByDescending(d => d)
            .ToArray();

        return Task.FromResult(backups);
    }

    public async Task CleanupBackupsAsync(int keepCount = 7)
    {
        var backups = await GetAvailableBackupsAsync();

        if (backups.Length <= keepCount)
            return;

        var backupsToDelete = backups.Skip(keepCount);
        foreach (var backup in backupsToDelete)
        {
            try
            {
                Directory.Delete(backup, recursive: true);
            }
            catch
            {
                // Ignore deletion failures
            }
        }
    }

    /// <summary>
    /// Compare version strings (e.g., "1.0" vs "1.1").
    /// </summary>
    private static int CompareVersions(string v1, string v2)
    {
        var parts1 = v1.Split('.').Select(int.Parse).ToArray();
        var parts2 = v2.Split('.').Select(int.Parse).ToArray();

        var maxLen = Math.Max(parts1.Length, parts2.Length);
        for (int i = 0; i < maxLen; i++)
        {
            var p1 = i < parts1.Length ? parts1[i] : 0;
            var p2 = i < parts2.Length ? parts2[i] : 0;

            if (p1 < p2) return -1;
            if (p1 > p2) return 1;
        }

        return 0;
    }

    /// <summary>
    /// Migration to version 1.0 (initial schema).
    /// </summary>
    private void MigrateToV1_0(AppSettings settings)
    {
        // Ensure all required fields have default values
        settings.Theme ??= "Default";
        settings.AccentColor ??= "Blue";
        settings.FontSize ??= "Medium";
        settings.DefaultDevice ??= "Auto";
        settings.DefaultSafetyMode ??= "Balanced";
        settings.RecentModels ??= new();
        settings.RecentDataFolders ??= new();

        // Set sensible defaults for safety settings if not present
        if (settings.WarningTemperature == 0) settings.WarningTemperature = 75;
        if (settings.ThrottleTemperature == 0) settings.ThrottleTemperature = 80;
        if (settings.CriticalTemperature == 0) settings.CriticalTemperature = 85;
        if (settings.ShutdownTemperature == 0) settings.ShutdownTemperature = 90;
        if (settings.MaxTokensPerSecond == 0) settings.MaxTokensPerSecond = 100;
        if (settings.GenerationTimeoutSeconds == 0) settings.GenerationTimeoutSeconds = 300;
        if (settings.CheckpointIntervalMinutes == 0) settings.CheckpointIntervalMinutes = 15;
        if (settings.WindowWidth == 0) settings.WindowWidth = 1280;
        if (settings.WindowHeight == 0) settings.WindowHeight = 800;
    }

    /// <summary>
    /// Migration to version 1.1 (added fields for new features).
    /// </summary>
    private void MigrateToV1_1(AppSettings settings)
    {
        // Future migrations can add new fields here
        // For now, just ensure all new fields have defaults
    }
}
