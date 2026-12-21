using System;
using System.Threading.Tasks;

namespace Prima.Workbench.Data;

/// <summary>
/// Represents the result of a database migration.
/// </summary>
public record MigrationResult(
    bool Success,
    string FromVersion,
    string ToVersion,
    string? ErrorMessage = null
);

/// <summary>
/// Service for handling database schema migrations.
/// </summary>
public interface IDatabaseMigrationService
{
    /// <summary>
    /// Current database schema version.
    /// </summary>
    string CurrentVersion { get; }

    /// <summary>
    /// Check if migration is needed.
    /// </summary>
    Task<bool> IsMigrationNeededAsync();

    /// <summary>
    /// Perform migration from current version to latest.
    /// </summary>
    Task<MigrationResult> MigrateAsync();

    /// <summary>
    /// Create a backup of the current database.
    /// </summary>
    Task<string?> CreateBackupAsync();

    /// <summary>
    /// Restore database from a backup.
    /// </summary>
    Task<bool> RestoreBackupAsync(string backupPath);

    /// <summary>
    /// Get list of available backups.
    /// </summary>
    Task<string[]> GetAvailableBackupsAsync();

    /// <summary>
    /// Delete old backups, keeping the specified number of most recent.
    /// </summary>
    Task CleanupBackupsAsync(int keepCount = 7);
}
