using Prima.Desktop.Data;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Prima.Desktop.Tests.Data;

public class ConversionJobRepositoryTests : IDisposable
{
    private readonly string _testDataPath;
    private readonly PrimaDatabaseStub _database;
    private readonly ConversionJobRepository _repository;

    public ConversionJobRepositoryTests()
    {
        _testDataPath = Path.Combine(Path.GetTempPath(), $"PrimaTest_{Guid.NewGuid()}");
        Directory.CreateDirectory(_testDataPath);
        _database = new PrimaDatabaseStub(_testDataPath);
        _repository = new ConversionJobRepository(_database);
    }

    public void Dispose()
    {
        if (Directory.Exists(_testDataPath))
        {
            Directory.Delete(_testDataPath, recursive: true);
        }
    }

    [Fact]
    public async Task CreateJobAsync_ShouldCreateJob()
    {
        // Act
        var jobId = await _repository.CreateJobAsync(
            "/path/source.bin",
            "/path/target.gguf",
            "PrimaBinary",
            "GGUF");

        // Assert
        Assert.NotEqual(Guid.Empty, jobId);

        var job = await _repository.GetByIdAsync(jobId);
        Assert.NotNull(job);
        Assert.Equal("pending", job.Status);
        Assert.Equal("/path/source.bin", job.SourcePath);
        Assert.Equal("/path/target.gguf", job.TargetPath);
        Assert.Equal("PrimaBinary", job.SourceFormat);
        Assert.Equal("GGUF", job.TargetFormat);
    }

    [Fact]
    public async Task CompleteJobAsync_ShouldUpdateStatus()
    {
        // Arrange
        var jobId = await _repository.CreateJobAsync(
            "/path/source.bin",
            "/path/target.gguf",
            "PrimaBinary",
            "GGUF");

        // Act
        await _repository.CompleteJobAsync(jobId, 1024 * 1024);

        // Assert
        var job = await _repository.GetByIdAsync(jobId);
        Assert.NotNull(job);
        Assert.Equal("completed", job.Status);
        Assert.Equal(1024 * 1024, job.OutputSize);
        Assert.NotNull(job.CompletedAt);
    }

    [Fact]
    public async Task FailJobAsync_ShouldUpdateStatusWithError()
    {
        // Arrange
        var jobId = await _repository.CreateJobAsync(
            "/path/source.bin",
            "/path/target.gguf",
            "PrimaBinary",
            "GGUF");

        // Act
        await _repository.FailJobAsync(jobId, "Conversion failed: out of memory");

        // Assert
        var job = await _repository.GetByIdAsync(jobId);
        Assert.NotNull(job);
        Assert.Equal("failed", job.Status);
        Assert.Equal("Conversion failed: out of memory", job.ErrorMessage);
        Assert.NotNull(job.CompletedAt);
    }

    [Fact]
    public async Task GetPendingAsync_ShouldReturnOnlyPendingJobs()
    {
        // Arrange
        var job1 = await _repository.CreateJobAsync("/a.bin", "/a.gguf", "PrimaBinary", "GGUF");
        var job2 = await _repository.CreateJobAsync("/b.bin", "/b.gguf", "PrimaBinary", "GGUF");
        var job3 = await _repository.CreateJobAsync("/c.bin", "/c.gguf", "PrimaBinary", "GGUF");

        await _repository.CompleteJobAsync(job1, 1000);
        await _repository.FailJobAsync(job3, "Error");

        // Act
        var pending = await _repository.GetPendingAsync().ToListAsync();

        // Assert
        Assert.Single(pending);
        Assert.Equal(job2, pending[0].Id);
    }

    [Fact]
    public async Task GetRecentJobsAsync_ShouldReturnMostRecentFirst()
    {
        // Arrange
        await _repository.CreateJobAsync("/a.bin", "/a.gguf", "PrimaBinary", "GGUF");
        await Task.Delay(10);
        await _repository.CreateJobAsync("/b.bin", "/b.gguf", "PrimaBinary", "GGUF");
        await Task.Delay(10);
        await _repository.CreateJobAsync("/c.bin", "/c.gguf", "PrimaBinary", "GGUF");

        // Act
        var recent = await _repository.GetRecentJobsAsync(2).ToListAsync();

        // Assert
        Assert.Equal(2, recent.Count);
        Assert.Equal("/c.bin", recent[0].SourcePath);
        Assert.Equal("/b.bin", recent[1].SourcePath);
    }

    [Fact]
    public async Task GetAllAsync_ShouldReturnAllJobs()
    {
        // Arrange
        await _repository.CreateJobAsync("/a.bin", "/a.gguf", "PrimaBinary", "GGUF");
        await _repository.CreateJobAsync("/b.bin", "/b.gguf", "PrimaBinary", "GGUF");
        await _repository.CreateJobAsync("/c.bin", "/c.gguf", "PrimaBinary", "GGUF");

        // Act
        var all = await _repository.GetAllAsync().ToListAsync();

        // Assert
        Assert.Equal(3, all.Count);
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
