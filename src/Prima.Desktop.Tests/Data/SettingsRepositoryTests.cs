using Prima.Desktop.Data;
using Prima.Desktop.Models;
using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;

namespace Prima.Desktop.Tests.Data;

public class SettingsRepositoryTests : IDisposable
{
    private readonly string _testDataPath;
    private readonly PrimaDatabaseStub _database;
    private readonly SettingsRepository _repository;

    public SettingsRepositoryTests()
    {
        _testDataPath = Path.Combine(Path.GetTempPath(), $"PrimaTest_{Guid.NewGuid()}");
        Directory.CreateDirectory(_testDataPath);
        _database = new PrimaDatabaseStub(_testDataPath);
        _repository = new SettingsRepository(_database);
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDataPath))
        {
            Directory.Delete(_testDataPath, recursive: true);
        }
    }

    [Fact]
    public async Task LoadAsync_ShouldReturnDefaultsWhenNoFile()
    {
        // Act
        var settings = await _repository.LoadAsync();

        // Assert
        Assert.NotNull(settings);
        Assert.Equal("Default", settings.Theme);
        Assert.Equal("Blue", settings.AccentColor);
        Assert.Equal("Balanced", settings.DefaultSafetyMode);
    }

    [Fact]
    public async Task SaveAsync_ShouldPersistSettings()
    {
        // Arrange
        var settings = new AppSettings
        {
            Theme = "Dark",
            AccentColor = "Purple",
            DefaultDevice = "GPU"
        };

        // Act
        await _repository.SaveAsync(settings);
        var loaded = await _repository.LoadAsync();

        // Assert
        Assert.Equal("Dark", loaded.Theme);
        Assert.Equal("Purple", loaded.AccentColor);
        Assert.Equal("GPU", loaded.DefaultDevice);
    }

    [Fact]
    public async Task LoadAsync_ShouldMigrateOldSettings()
    {
        // Arrange - write a settings file with old version
        var settingsPath = Path.Combine(_testDataPath, "settings.json");
        await File.WriteAllTextAsync(settingsPath, @"{
            ""Version"": ""1.0"",
            ""Theme"": ""Light"",
            ""WarningTemperature"": 0,
            ""ThrottleTemperature"": 0,
            ""CriticalTemperature"": 0
        }");

        // Act
        var settings = await _repository.LoadAsync();

        // Assert - should have migrated to defaults
        Assert.Equal("1.1", settings.Version);
        Assert.Equal(75, settings.WarningTemperature);
        Assert.Equal(80, settings.ThrottleTemperature);
        Assert.Equal(85, settings.CriticalTemperature);
        Assert.True(settings.EnableThermalLogging);
    }

    [Fact]
    public async Task AddRecentModel_ShouldTrackRecentModels()
    {
        // Arrange
        var settings = await _repository.LoadAsync();

        // Act
        settings.AddRecentModel("/path/to/model1.bin", "Model 1");
        settings.AddRecentModel("/path/to/model2.bin", "Model 2");
        await _repository.SaveAsync(settings);

        var loaded = await _repository.LoadAsync();

        // Assert
        Assert.Equal(2, loaded.RecentModels.Count);
        Assert.Equal("/path/to/model2.bin", loaded.RecentModels[0].Path); // Most recent first
    }

    [Fact]
    public async Task AddRecentModel_ShouldNotDuplicate()
    {
        // Arrange
        var settings = await _repository.LoadAsync();

        // Act - add same path twice
        settings.AddRecentModel("/path/to/model.bin", "Model");
        settings.AddRecentModel("/path/to/model.bin", "Model Updated");
        await _repository.SaveAsync(settings);

        var loaded = await _repository.LoadAsync();

        // Assert - should only have one entry
        Assert.Single(loaded.RecentModels);
        Assert.Equal("Model Updated", loaded.RecentModels[0].Name);
    }

    [Fact]
    public async Task Settings_ShouldRespectMaxRecentItems()
    {
        // Arrange
        var settings = await _repository.LoadAsync();

        // Act - add more than max items
        for (int i = 0; i < 15; i++)
        {
            settings.AddRecentModel($"/path/to/model{i}.bin", $"Model {i}");
        }
        await _repository.SaveAsync(settings);

        var loaded = await _repository.LoadAsync();

        // Assert - should be limited to 10 (MaxRecentItems)
        Assert.Equal(10, loaded.RecentModels.Count);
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
