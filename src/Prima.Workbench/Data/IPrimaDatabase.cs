using System;
using System.Threading.Tasks;

namespace Prima.Workbench.Data;

/// <summary>
/// Interface for the Prima desktop application database.
/// Uses file-based JSON storage for persistence.
/// </summary>
public interface IPrimaDatabase : IAsyncDisposable
{
    /// <summary>
    /// The data directory path.
    /// </summary>
    string DataPath { get; }

    /// <summary>
    /// Default path for model storage.
    /// </summary>
    string DefaultModelPath { get; }

    /// <summary>
    /// Default path for training data storage.
    /// </summary>
    string DefaultDataPath { get; }

    /// <summary>
    /// Save any pending changes.
    /// </summary>
    Task SaveAsync();
}
