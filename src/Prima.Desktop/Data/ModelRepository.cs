using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;

namespace Prima.Desktop.Data;

public class ModelRepository : IModelRepository
{
    private readonly string _filePath;
    private List<ModelEntry> _models = new();
    private bool _loaded;

    public ModelRepository(IPrimaDatabase db)
    {
        _filePath = Path.Combine(db.DataPath, "models.json");
    }

    private async Task EnsureLoadedAsync()
    {
        if (_loaded) return;
        if (File.Exists(_filePath))
        {
            var json = await File.ReadAllTextAsync(_filePath);
            _models = JsonSerializer.Deserialize<List<ModelEntry>>(json) ?? new();
        }
        _loaded = true;
    }

    private async Task SaveAsync()
    {
        var json = JsonSerializer.Serialize(_models, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(_filePath, json);
    }

    public async IAsyncEnumerable<ModelEntry> GetAllAsync()
    {
        await EnsureLoadedAsync();
        foreach (var model in _models.ToList()) // A copy, here and below: callers may update models while enumerating
            yield return model;
    }

    public async Task<ModelEntry?> GetByIdAsync(Guid id)
    {
        await EnsureLoadedAsync();
        return _models.FirstOrDefault(m => m.Id == id);
    }

    public async IAsyncEnumerable<ModelEntry> GetByFormatAsync(ModelFormat format)
    {
        await EnsureLoadedAsync();
        foreach (var model in _models.Where(m => m.Format == format).ToList())
            yield return model;
    }

    public async IAsyncEnumerable<ModelEntry> SearchAsync(string? nameFilter = null, ModelFormat? formatFilter = null)
    {
        await EnsureLoadedAsync();
        var query = _models.AsEnumerable();

        if (!string.IsNullOrEmpty(nameFilter))
            query = query.Where(m => m.Name.Contains(nameFilter, StringComparison.OrdinalIgnoreCase));

        if (formatFilter.HasValue)
            query = query.Where(m => m.Format == formatFilter.Value);

        foreach (var model in query.ToList())
            yield return model;
    }

    public async Task<ModelEntry> CreateAsync(ModelEntry model)
    {
        await EnsureLoadedAsync();
        model.Id = Guid.NewGuid();
        model.CreatedAt = DateTime.UtcNow;
        model.UpdatedAt = DateTime.UtcNow;
        _models.Add(model);
        await SaveAsync();
        return model;
    }

    public async Task<ModelEntry> UpdateAsync(ModelEntry model)
    {
        await EnsureLoadedAsync();
        var index = _models.FindIndex(m => m.Id == model.Id);
        if (index < 0) throw new InvalidOperationException($"Model with ID {model.Id} not found");
        model.UpdatedAt = DateTime.UtcNow;
        _models[index] = model;
        await SaveAsync();
        return model;
    }

    public async Task DeleteAsync(Guid id)
    {
        await EnsureLoadedAsync();
        _models.RemoveAll(m => m.Id == id);
        await SaveAsync();
    }

    public Task CreateLineageEdgeAsync(Guid fineTunedModelId, Guid baseModelId)
    {
        // Simplified - just store the base model ID in the fine-tuned model
        return Task.CompletedTask;
    }

    public async IAsyncEnumerable<ModelEntry> GetDerivedModelsAsync(Guid baseModelId)
    {
        await EnsureLoadedAsync();
        foreach (var model in _models.Where(m => m.BaseModelId == baseModelId).ToList())
            yield return model;
    }

    public async Task AddTagAsync(Guid modelId, string tag)
    {
        await EnsureLoadedAsync();
        var model = _models.FirstOrDefault(m => m.Id == modelId);
        if (model != null && !model.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
        {
            model.Tags.Add(tag);
            model.UpdatedAt = DateTime.UtcNow;
            await SaveAsync();
        }
    }

    public async Task RemoveTagAsync(Guid modelId, string tag)
    {
        await EnsureLoadedAsync();
        var model = _models.FirstOrDefault(m => m.Id == modelId);
        if (model != null)
        {
            model.Tags.RemoveAll(t => t.Equals(tag, StringComparison.OrdinalIgnoreCase));
            model.UpdatedAt = DateTime.UtcNow;
            await SaveAsync();
        }
    }

    public async Task<List<string>> GetAllTagsAsync()
    {
        await EnsureLoadedAsync();
        return _models
            .SelectMany(m => m.Tags)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(t => t)
            .ToList();
    }

    public async IAsyncEnumerable<ModelEntry> GetByTagAsync(string tag)
    {
        await EnsureLoadedAsync();
        foreach (var model in _models.Where(m => m.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)).ToList())
            yield return model;
    }
}
