using Prima.Desktop.Data;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Prima.Desktop.Tests.Data;

public class ModelRepositoryTests : IDisposable
{
    private readonly string _testDataPath;
    private readonly PrimaDatabaseStub _database;
    private readonly ModelRepository _repository;

    public ModelRepositoryTests()
    {
        _testDataPath = Path.Combine(Path.GetTempPath(), $"PrimaTest_{Guid.NewGuid()}");
        Directory.CreateDirectory(_testDataPath);
        _database = new PrimaDatabaseStub(_testDataPath);
        _repository = new ModelRepository(_database);
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDataPath))
        {
            Directory.Delete(_testDataPath, recursive: true);
        }
    }

    [Fact]
    public async Task CreateAsync_ShouldCreateModel()
    {
        // Arrange
        var model = new ModelEntry
        {
            Name = "TestModel",
            FilePath = "/path/to/model.bin",
            Format = ModelFormat.PrimaBinary,
            Status = ModelStatus.Ready
        };

        // Act
        var created = await _repository.CreateAsync(model);

        // Assert
        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.Equal("TestModel", created.Name);
        Assert.True(created.CreatedAt > DateTime.MinValue);
    }

    [Fact]
    public async Task GetByIdAsync_ShouldReturnModel()
    {
        // Arrange
        var model = await _repository.CreateAsync(new ModelEntry
        {
            Name = "TestModel",
            FilePath = "/path/to/model.bin",
            Format = ModelFormat.PrimaBinary
        });

        // Act
        var found = await _repository.GetByIdAsync(model.Id);

        // Assert
        Assert.NotNull(found);
        Assert.Equal(model.Id, found.Id);
        Assert.Equal("TestModel", found.Name);
    }

    [Fact]
    public async Task GetByIdAsync_ShouldReturnNullForUnknownId()
    {
        // Act
        var found = await _repository.GetByIdAsync(Guid.NewGuid());

        // Assert
        Assert.Null(found);
    }

    [Fact]
    public async Task DeleteAsync_ShouldRemoveModel()
    {
        // Arrange
        var model = await _repository.CreateAsync(new ModelEntry
        {
            Name = "TestModel",
            FilePath = "/path/to/model.bin"
        });

        // Act
        await _repository.DeleteAsync(model.Id);
        var found = await _repository.GetByIdAsync(model.Id);

        // Assert
        Assert.Null(found);
    }

    [Fact]
    public async Task AddTagAsync_ShouldAddTag()
    {
        // Arrange
        var model = await _repository.CreateAsync(new ModelEntry
        {
            Name = "TestModel",
            FilePath = "/path/to/model.bin"
        });

        // Act
        await _repository.AddTagAsync(model.Id, "experimental");
        var updated = await _repository.GetByIdAsync(model.Id);

        // Assert
        Assert.NotNull(updated);
        Assert.Contains("experimental", updated.Tags);
    }

    [Fact]
    public async Task RemoveTagAsync_ShouldRemoveTag()
    {
        // Arrange
        var model = await _repository.CreateAsync(new ModelEntry
        {
            Name = "TestModel",
            FilePath = "/path/to/model.bin",
            Tags = new List<string> { "experimental", "draft" }
        });

        // Act
        await _repository.RemoveTagAsync(model.Id, "experimental");
        var updated = await _repository.GetByIdAsync(model.Id);

        // Assert
        Assert.NotNull(updated);
        Assert.DoesNotContain("experimental", updated.Tags);
        Assert.Contains("draft", updated.Tags);
    }

    [Fact]
    public async Task GetAllTagsAsync_ShouldReturnUniqueTags()
    {
        // Arrange
        await _repository.CreateAsync(new ModelEntry
        {
            Name = "Model1",
            FilePath = "/path/1.bin",
            Tags = new List<string> { "experimental", "v1" }
        });
        await _repository.CreateAsync(new ModelEntry
        {
            Name = "Model2",
            FilePath = "/path/2.bin",
            Tags = new List<string> { "production", "v1" }
        });

        // Act
        var tags = await _repository.GetAllTagsAsync();

        // Assert
        Assert.Equal(3, tags.Count);
        Assert.Contains("experimental", tags);
        Assert.Contains("production", tags);
        Assert.Contains("v1", tags);
    }

    [Fact]
    public async Task GetByTagAsync_ShouldReturnModelsWithTag()
    {
        // Arrange
        await _repository.CreateAsync(new ModelEntry
        {
            Name = "Model1",
            FilePath = "/path/1.bin",
            Tags = new List<string> { "experimental" }
        });
        await _repository.CreateAsync(new ModelEntry
        {
            Name = "Model2",
            FilePath = "/path/2.bin",
            Tags = new List<string> { "production" }
        });
        await _repository.CreateAsync(new ModelEntry
        {
            Name = "Model3",
            FilePath = "/path/3.bin",
            Tags = new List<string> { "experimental" }
        });

        // Act
        var experimental = await _repository.GetByTagAsync("experimental").ToListAsync();

        // Assert
        Assert.Equal(2, experimental.Count);
        Assert.All(experimental, m => Assert.Contains("experimental", m.Tags));
    }

    [Fact]
    public async Task GetDerivedModelsAsync_ShouldReturnChildModels()
    {
        // Arrange
        var baseModel = await _repository.CreateAsync(new ModelEntry
        {
            Name = "BaseModel",
            FilePath = "/path/base.bin"
        });

        await _repository.CreateAsync(new ModelEntry
        {
            Name = "DerivedModel1",
            FilePath = "/path/derived1.bin",
            BaseModelId = baseModel.Id
        });
        await _repository.CreateAsync(new ModelEntry
        {
            Name = "DerivedModel2",
            FilePath = "/path/derived2.bin",
            BaseModelId = baseModel.Id
        });

        // Act
        var derived = await _repository.GetDerivedModelsAsync(baseModel.Id).ToListAsync();

        // Assert
        Assert.Equal(2, derived.Count);
        Assert.All(derived, m => Assert.Equal(baseModel.Id, m.BaseModelId));
    }

    private class PrimaDatabaseStub : IPrimaDatabase
    {
        public string DataPath { get; }
        public string DefaultModelPath => Path.Combine(DataPath, "Models");
        public string DefaultDataPath => Path.Combine(DataPath, "Data");

        public PrimaDatabaseStub(string dataPath)
        {
            DataPath = dataPath;
        }

        public Task SaveAsync() => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
