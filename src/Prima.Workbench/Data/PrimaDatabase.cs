using System;
using System.IO;
using System.Threading.Tasks;

namespace Prima.Workbench.Data;

/// <summary>
/// File-based JSON database for Prima desktop application.
/// </summary>
public sealed class PrimaDatabase : IPrimaDatabase
{
    public string DataPath { get; }

    /// <summary>
    /// Default path for model storage.
    /// </summary>
    public string DefaultModelPath { get; }

    /// <summary>
    /// Default path for training data storage.
    /// </summary>
    public string DefaultDataPath { get; }

    private PrimaDatabase(string dataPath)
    {
        DataPath = dataPath;
        DefaultModelPath = Path.Combine(dataPath, "Models");
        DefaultDataPath = Path.Combine(dataPath, "Data");
    }

    /// <summary>
    /// Initialize the database and create default storage directories.
    /// </summary>
    public static Task<PrimaDatabase> InitializeAsync(string dbPath)
    {
        var dataPath = Path.GetDirectoryName(dbPath) ?? dbPath;
        Directory.CreateDirectory(dataPath);

        var db = new PrimaDatabase(dataPath);

        // Create default storage directories
        Directory.CreateDirectory(db.DefaultModelPath);
        Directory.CreateDirectory(db.DefaultDataPath);

        return Task.FromResult(db);
    }

    public Task SaveAsync()
    {
         return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }
}
