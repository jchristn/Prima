using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Prima.Workbench.Data;

/// <summary>
/// Dataset format types.
/// </summary>
public enum DatasetFormat
{
    PlainText,
    JSONL
}

/// <summary>
/// Dataset validation status.
/// </summary>
public enum DatasetStatus
{
    Valid,
    Warning,
    Error
}

/// <summary>
/// Represents a dataset entry in the library.
/// </summary>
public class DatasetEntry
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Path { get; set; } = string.Empty;
    public DatasetFormat Format { get; set; }
    public DatasetStatus Status { get; set; }
    public string? ValidationMessage { get; set; }
    public int FileCount { get; set; }
    public long TotalSize { get; set; }
    public long CharacterCount { get; set; }
    public long EstimatedTokens { get; set; }
    public int EmptyFileCount { get; set; }
    public int InvalidFileCount { get; set; }
    public DateTime AddedAt { get; set; }

    /// <summary>
    /// True if this is a single file reference, false for folder.
    /// </summary>
    public bool IsFile { get; set; }

    /// <summary>
    /// File type breakdown for mixed folders (e.g., ".py:50, .js:30, .cs:20")
    /// </summary>
    public Dictionary<string, int> FileTypeBreakdown { get; set; } = new();

    /// <summary>
    /// For JSONL files: train/val/test split counts.
    /// </summary>
    public int TrainRecordCount { get; set; }
    public int ValidationRecordCount { get; set; }
    public int TestRecordCount { get; set; }

    /// <summary>
    /// Last time statistics were refreshed.
    /// </summary>
    public DateTime? LastRefreshed { get; set; }
}

/// <summary>
/// Repository for dataset library operations.
/// </summary>
public interface IDatasetRepository
{
    IAsyncEnumerable<DatasetEntry> GetAllAsync();
    Task<DatasetEntry?> GetByIdAsync(Guid id);
    IAsyncEnumerable<DatasetEntry> SearchAsync(string? nameFilter = null, DatasetFormat? formatFilter = null);
    Task<DatasetEntry> CreateAsync(DatasetEntry dataset);
    Task<DatasetEntry> UpdateAsync(DatasetEntry dataset);
    Task DeleteAsync(Guid id);

    /// <summary>
    /// Get the count of models trained on this dataset.
    /// </summary>
    Task<int> GetUsageCountAsync(Guid datasetId);

    /// <summary>
    /// Refresh statistics for a dataset by re-scanning its files.
    /// </summary>
    Task<DatasetEntry> RefreshStatisticsAsync(Guid datasetId);

    /// <summary>
    /// Auto-detect the format of a dataset based on file contents.
    /// </summary>
    DatasetFormat DetectFormat(string path, bool isFile);
}
