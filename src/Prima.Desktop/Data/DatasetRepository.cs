using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace Prima.Desktop.Data;

public class DatasetRepository : IDatasetRepository
{
    private readonly string _filePath;
    private readonly ITrainingRunRepository _trainingRunRepository;
    private List<DatasetEntry> _datasets = new();
    private bool _loaded;

    public DatasetRepository(IPrimaDatabase db, ITrainingRunRepository trainingRunRepository)
    {
        _filePath = Path.Combine(db.DataPath, "datasets.json");
        _trainingRunRepository = trainingRunRepository;
    }

    private async Task EnsureLoadedAsync()
    {
        if (_loaded) return;
        if (File.Exists(_filePath))
        {
            var json = await File.ReadAllTextAsync(_filePath);
            _datasets = JsonSerializer.Deserialize<List<DatasetEntry>>(json) ?? new();
        }
        _loaded = true;
    }

    private async Task SaveAsync()
    {
        var json = JsonSerializer.Serialize(_datasets, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(_filePath, json);
    }

    public async IAsyncEnumerable<DatasetEntry> GetAllAsync()
    {
        await EnsureLoadedAsync();
        foreach (var ds in _datasets)
            yield return ds;
    }

    public async Task<DatasetEntry?> GetByIdAsync(Guid id)
    {
        await EnsureLoadedAsync();
        return _datasets.FirstOrDefault(d => d.Id == id);
    }

    public async IAsyncEnumerable<DatasetEntry> SearchAsync(string? nameFilter = null, DatasetFormat? formatFilter = null)
    {
        await EnsureLoadedAsync();
        var query = _datasets.AsEnumerable();

        if (!string.IsNullOrEmpty(nameFilter))
            query = query.Where(d => d.Name.Contains(nameFilter, StringComparison.OrdinalIgnoreCase));

        if (formatFilter.HasValue)
            query = query.Where(d => d.Format == formatFilter.Value);

        foreach (var ds in query)
            yield return ds;
    }

    public async Task<DatasetEntry> CreateAsync(DatasetEntry dataset)
    {
        await EnsureLoadedAsync();
        dataset.Id = Guid.NewGuid();
        dataset.AddedAt = DateTime.UtcNow;
        _datasets.Add(dataset);
        await SaveAsync();
        return dataset;
    }

    public async Task<DatasetEntry> UpdateAsync(DatasetEntry dataset)
    {
        await EnsureLoadedAsync();
        var index = _datasets.FindIndex(d => d.Id == dataset.Id);
        if (index < 0) throw new InvalidOperationException($"Dataset with ID {dataset.Id} not found");
        _datasets[index] = dataset;
        await SaveAsync();
        return dataset;
    }

    public async Task DeleteAsync(Guid id)
    {
        await EnsureLoadedAsync();
        _datasets.RemoveAll(d => d.Id == id);
        await SaveAsync();
    }

    public async Task<int> GetUsageCountAsync(Guid datasetId)
    {
        int count = 0;
        await foreach (var _ in _trainingRunRepository.GetRunsForDatasetAsync(datasetId))
        {
            count++;
        }
        return count;
    }

    public async Task<DatasetEntry> RefreshStatisticsAsync(Guid datasetId)
    {
        await EnsureLoadedAsync();
        var dataset = _datasets.FirstOrDefault(d => d.Id == datasetId)
            ?? throw new InvalidOperationException($"Dataset with ID {datasetId} not found");

        var stats = AnalyzePath(dataset.Path, dataset.IsFile);
        dataset.FileCount = stats.FileCount;
        dataset.TotalSize = stats.TotalSize;
        dataset.CharacterCount = stats.CharacterCount;
        dataset.EstimatedTokens = stats.CharacterCount / 4;
        dataset.FileTypeBreakdown = stats.FileTypeBreakdown;
        dataset.TrainRecordCount = stats.TrainRecordCount;
        dataset.ValidationRecordCount = stats.ValidationRecordCount;
        dataset.TestRecordCount = stats.TestRecordCount;
        dataset.LastRefreshed = DateTime.UtcNow;

        // Auto-detect format if needed
        if (stats.HasJsonl && !stats.HasPlainText)
            dataset.Format = DatasetFormat.JSONL;
        else if (stats.HasPlainText && !stats.HasJsonl)
            dataset.Format = DatasetFormat.PlainText;

        await SaveAsync();
        return dataset;
    }

    public DatasetFormat DetectFormat(string path, bool isFile)
    {
        if (isFile)
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".jsonl" || ext == ".json" ? DatasetFormat.JSONL : DatasetFormat.PlainText;
        }

        // For folders, check contents
        var files = Directory.GetFiles(path, "*.*", SearchOption.AllDirectories);
        int jsonlCount = files.Count(f =>
        {
            var ext = Path.GetExtension(f).ToLowerInvariant();
            return ext == ".jsonl" || ext == ".json";
        });
        int textCount = files.Count(f =>
        {
            var ext = Path.GetExtension(f).ToLowerInvariant();
            return ext == ".txt" || ext == ".md" || ext == ".text";
        });

        return jsonlCount > textCount ? DatasetFormat.JSONL : DatasetFormat.PlainText;
    }

    private static DatasetStats AnalyzePath(string path, bool isFile)
    {
        var stats = new DatasetStats();

        if (isFile)
        {
            if (!File.Exists(path)) return stats;

            var info = new FileInfo(path);
            stats.FileCount = 1;
            stats.TotalSize = info.Length;
            stats.CharacterCount = info.Length; // Approximate

            var ext = info.Extension.ToLowerInvariant();
            stats.FileTypeBreakdown[ext] = 1;

            if (ext == ".jsonl" || ext == ".json")
            {
                stats.HasJsonl = true;
                AnalyzeJsonlFile(path, stats);
            }
            else
            {
                stats.HasPlainText = true;
            }
        }
        else
        {
            if (!Directory.Exists(path)) return stats;

            var files = Directory.GetFiles(path, "*.*", SearchOption.AllDirectories)
                .Where(f => !Path.GetFileName(f).StartsWith("."))
                .ToArray();

            foreach (var file in files)
            {
                var info = new FileInfo(file);
                stats.FileCount++;
                stats.TotalSize += info.Length;
                stats.CharacterCount += info.Length;

                var ext = info.Extension.ToLowerInvariant();
                if (stats.FileTypeBreakdown.TryGetValue(ext, out int count))
                    stats.FileTypeBreakdown[ext] = count + 1;
                else
                    stats.FileTypeBreakdown[ext] = 1;

                if (ext == ".jsonl" || ext == ".json")
                {
                    stats.HasJsonl = true;
                    AnalyzeJsonlFile(file, stats);
                }
                else if (ext == ".txt" || ext == ".md" || ext == ".text")
                {
                    stats.HasPlainText = true;
                }
            }
        }

        return stats;
    }

    private static void AnalyzeJsonlFile(string path, DatasetStats stats)
    {
        try
        {
            var lines = File.ReadLines(path).Where(l => !string.IsNullOrWhiteSpace(l)).ToArray();
            foreach (var line in lines)
            {
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    var root = doc.RootElement;

                    // Check for split field
                    if (root.TryGetProperty("split", out var splitProp))
                    {
                        var split = splitProp.GetString()?.ToLowerInvariant();
                        switch (split)
                        {
                            case "train":
                            case "training":
                                stats.TrainRecordCount++;
                                break;
                            case "val":
                            case "validation":
                            case "valid":
                                stats.ValidationRecordCount++;
                                break;
                            case "test":
                            case "testing":
                                stats.TestRecordCount++;
                                break;
                            default:
                                stats.TrainRecordCount++; // Default to train
                                break;
                        }
                    }
                    else
                    {
                        stats.TrainRecordCount++; // No split field, count as train
                    }
                }
                catch
                {
                    // Invalid JSON line, skip
                }
            }
        }
        catch
        {
            // Error reading file
        }
    }

    private class DatasetStats
    {
        public int FileCount { get; set; }
        public long TotalSize { get; set; }
        public long CharacterCount { get; set; }
        public Dictionary<string, int> FileTypeBreakdown { get; set; } = new();
        public bool HasJsonl { get; set; }
        public bool HasPlainText { get; set; }
        public int TrainRecordCount { get; set; }
        public int ValidationRecordCount { get; set; }
        public int TestRecordCount { get; set; }
    }
}
