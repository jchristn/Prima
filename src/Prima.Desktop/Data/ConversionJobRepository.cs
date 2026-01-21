using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace Prima.Desktop.Data;

public class ConversionJobRepository : IConversionJobRepository
{
    private readonly string _filePath;
    private List<ConversionJob> _jobs = new();
    private bool _loaded;

    public ConversionJobRepository(IPrimaDatabase db)
    {
        _filePath = Path.Combine(db.DataPath, "conversion_jobs.json");
    }

    private async Task EnsureLoadedAsync()
    {
        if (_loaded) return;
        if (File.Exists(_filePath))
        {
            var json = await File.ReadAllTextAsync(_filePath);
            _jobs = JsonSerializer.Deserialize<List<ConversionJob>>(json) ?? new();
        }
        _loaded = true;
    }

    private async Task SaveAsync()
    {
        var json = JsonSerializer.Serialize(_jobs, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(_filePath, json);
    }

    public async IAsyncEnumerable<ConversionJob> GetAllAsync()
    {
        await EnsureLoadedAsync();
        foreach (var job in _jobs)
            yield return job;
    }

    public async IAsyncEnumerable<ConversionJob> GetPendingAsync()
    {
        await EnsureLoadedAsync();
        foreach (var job in _jobs.Where(j => j.Status == "pending"))
            yield return job;
    }

    public async IAsyncEnumerable<ConversionJob> GetRecentJobsAsync(int limit = 50)
    {
        await EnsureLoadedAsync();
        // Return most recent jobs first, up to limit
        foreach (var job in _jobs.OrderByDescending(j => j.StartedAt).Take(limit))
            yield return job;
    }

    public async Task<ConversionJob?> GetByIdAsync(Guid id)
    {
        await EnsureLoadedAsync();
        return _jobs.FirstOrDefault(j => j.Id == id);
    }

    public async Task<Guid> CreateJobAsync(string sourcePath, string targetPath, string sourceFormat, string targetFormat)
    {
        await EnsureLoadedAsync();
        var job = new ConversionJob
        {
            Id = Guid.NewGuid(),
            Name = $"Convert {Path.GetFileName(sourcePath)} to {targetFormat}",
            Status = "pending",
            SourcePath = sourcePath,
            TargetPath = targetPath,
            SourceFormat = sourceFormat,
            TargetFormat = targetFormat,
            StartedAt = DateTime.UtcNow
        };
        _jobs.Add(job);
        await SaveAsync();
        return job.Id;
    }

    public async Task CompleteJobAsync(Guid id, long outputSize)
    {
        await EnsureLoadedAsync();
        var job = _jobs.FirstOrDefault(j => j.Id == id);
        if (job != null)
        {
            job.Status = "completed";
            job.CompletedAt = DateTime.UtcNow;
            job.OutputSize = outputSize;
            await SaveAsync();
        }
    }

    public async Task FailJobAsync(Guid id, string errorMessage)
    {
        await EnsureLoadedAsync();
        var job = _jobs.FirstOrDefault(j => j.Id == id);
        if (job != null)
        {
            job.Status = "failed";
            job.CompletedAt = DateTime.UtcNow;
            job.ErrorMessage = errorMessage;
            await SaveAsync();
        }
    }
}
