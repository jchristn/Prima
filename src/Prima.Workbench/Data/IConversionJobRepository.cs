using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Prima.Workbench.Data;

/// <summary>
/// Represents a conversion job.
/// </summary>
public class ConversionJob
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Status { get; set; } = "pending";
    public string SourcePath { get; set; } = string.Empty;
    public string TargetPath { get; set; } = string.Empty;
    public string SourceFormat { get; set; } = string.Empty;
    public string TargetFormat { get; set; } = string.Empty;
    public DateTime StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public long? OutputSize { get; set; }
    public string? ErrorMessage { get; set; }
}

/// <summary>
/// Repository for conversion job history.
/// </summary>
public interface IConversionJobRepository
{
    IAsyncEnumerable<ConversionJob> GetAllAsync();
    IAsyncEnumerable<ConversionJob> GetPendingAsync();
    IAsyncEnumerable<ConversionJob> GetRecentJobsAsync(int limit = 50);
    Task<ConversionJob?> GetByIdAsync(Guid id);
    Task<Guid> CreateJobAsync(string sourcePath, string targetPath, string sourceFormat, string targetFormat);
    Task CompleteJobAsync(Guid id, long outputSize);
    Task FailJobAsync(Guid id, string errorMessage);
}
