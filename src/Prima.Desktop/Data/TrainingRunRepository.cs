using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace Prima.Desktop.Data;

public class TrainingRunRepository : ITrainingRunRepository
{
    private readonly string _filePath;
    private List<TrainingRun> _runs = new();
    private bool _loaded;

    public TrainingRunRepository(IPrimaDatabase db)
    {
        _filePath = Path.Combine(db.DataPath, "training_runs.json");
    }

    private async Task EnsureLoadedAsync()
    {
        if (_loaded) return;
        if (File.Exists(_filePath))
        {
            var json = await File.ReadAllTextAsync(_filePath);
            _runs = JsonSerializer.Deserialize<List<TrainingRun>>(json) ?? new();
        }
        _loaded = true;
    }

    private async Task SaveAsync()
    {
        var json = JsonSerializer.Serialize(_runs, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(_filePath, json);
    }

    public async IAsyncEnumerable<TrainingRun> GetAllAsync()
    {
        await EnsureLoadedAsync();
        foreach (var run in _runs)
            yield return run;
    }

    public async IAsyncEnumerable<TrainingRun> GetRecentAsync(int count = 10)
    {
        await EnsureLoadedAsync();
        foreach (var run in _runs.OrderByDescending(r => r.StartedAt).Take(count))
            yield return run;
    }

    public async Task<TrainingRun?> GetByIdAsync(Guid id)
    {
        await EnsureLoadedAsync();
        return _runs.FirstOrDefault(r => r.Id == id);
    }

    public async Task<Guid> CreateRunAsync(string name, string type, object? configuration = null)
    {
        await EnsureLoadedAsync();
        var run = new TrainingRun
        {
            Id = Guid.NewGuid(),
            Name = name,
            Type = type,
            Status = "in_progress",
            StartedAt = DateTime.UtcNow,
            Configuration = configuration
        };
        _runs.Add(run);
        await SaveAsync();
        return run.Id;
    }

    public async Task UpdateLossHistoryAsync(Guid id, float loss)
    {
        await EnsureLoadedAsync();
        var run = _runs.FirstOrDefault(r => r.Id == id);
        if (run != null)
        {
            run.LossHistory.Add(loss);
            await SaveAsync();
        }
    }

    public async Task CompleteRunAsync(Guid id, float finalLoss)
    {
        await EnsureLoadedAsync();
        var run = _runs.FirstOrDefault(r => r.Id == id);
        if (run != null)
        {
            run.Status = "completed";
            run.FinalLoss = finalLoss;
            run.CompletedAt = DateTime.UtcNow;
            run.Duration = run.CompletedAt - run.StartedAt;
            await SaveAsync();
        }
    }

    public async Task FailRunAsync(Guid id, string errorMessage)
    {
        await EnsureLoadedAsync();
        var run = _runs.FirstOrDefault(r => r.Id == id);
        if (run != null)
        {
            run.Status = "failed";
            run.ErrorMessage = errorMessage;
            run.CompletedAt = DateTime.UtcNow;
            run.Duration = run.CompletedAt - run.StartedAt;
            await SaveAsync();
        }
    }

    public async Task LinkToDatasetAsync(Guid runId, Guid datasetId)
    {
        await EnsureLoadedAsync();
        var run = _runs.FirstOrDefault(r => r.Id == runId);
        if (run != null)
        {
            run.DatasetId = datasetId;
            await SaveAsync();
        }
    }

    public async Task LinkToOutputModelAsync(Guid runId, Guid modelId)
    {
        await EnsureLoadedAsync();
        var run = _runs.FirstOrDefault(r => r.Id == runId);
        if (run != null)
        {
            run.OutputModelId = modelId;
            await SaveAsync();
        }
    }

    public async IAsyncEnumerable<TrainingRun> GetRunsForDatasetAsync(Guid datasetId)
    {
        await EnsureLoadedAsync();
        foreach (var run in _runs.Where(r => r.DatasetId == datasetId))
            yield return run;
    }

    public async IAsyncEnumerable<TrainingRun> GetRunsForModelAsync(Guid modelId)
    {
        await EnsureLoadedAsync();
        foreach (var run in _runs.Where(r => r.OutputModelId == modelId))
            yield return run;
    }
}
