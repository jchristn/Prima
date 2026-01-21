using Prima.Desktop.Services;
using System;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Prima.Desktop.Tests.Services;

public class BackgroundTaskServiceTests : IDisposable
{
    private readonly BackgroundTaskService _service;

    public BackgroundTaskServiceTests()
    {
        _service = new BackgroundTaskService();
    }

    public void Dispose()
    {
        _service.Dispose();
    }

    [Fact]
    public void QueueTask_ShouldReturnTaskId()
    {
        // Arrange & Act
        var taskId = _service.QueueTask(
            "Test Task",
            "Test Description",
            TaskPriority.Normal,
            (ct, progress) => Task.CompletedTask);

        // Assert
        Assert.NotEqual(Guid.Empty, taskId);
    }

    [Fact]
    public void GetTask_ShouldReturnTaskInfo()
    {
        // Arrange
        var taskId = _service.QueueTask(
            "Test Task",
            "Test Description",
            TaskPriority.Normal,
            (ct, progress) => Task.CompletedTask);

        // Act
        var task = _service.GetTask(taskId);

        // Assert
        Assert.NotNull(task);
        Assert.Equal("Test Task", task.Name);
        Assert.Equal("Test Description", task.Description);
        Assert.Equal(TaskPriority.Normal, task.Priority);
    }

    [Fact]
    public void CancelTask_ShouldCancelPendingTask()
    {
        // Arrange
        _service.PauseQueue(); // Pause to prevent task from running
        var taskId = _service.QueueTask(
            "Test Task",
            "Test Description",
            TaskPriority.Normal,
            async (ct, progress) =>
            {
                await Task.Delay(10000, ct);
            });

        // Act
        var cancelled = _service.CancelTask(taskId);

        // Assert
        Assert.True(cancelled);
        var task = _service.GetTask(taskId);
        Assert.NotNull(task);
        Assert.Equal(BackgroundTaskStatus.Cancelled, task.Status);
    }

    [Fact]
    public void MoveTaskUp_ShouldIncreasePriority()
    {
        // Arrange
        _service.PauseQueue();
        var taskId = _service.QueueTask(
            "Test Task",
            "Test Description",
            TaskPriority.Low,
            (ct, progress) => Task.CompletedTask);

        // Act
        var moved = _service.MoveTaskUp(taskId);

        // Assert
        Assert.True(moved);
        var task = _service.GetTask(taskId);
        Assert.NotNull(task);
        Assert.Equal(TaskPriority.Normal, task.Priority);
    }

    [Fact]
    public void MoveTaskDown_ShouldDecreasePriority()
    {
        // Arrange
        _service.PauseQueue();
        var taskId = _service.QueueTask(
            "Test Task",
            "Test Description",
            TaskPriority.High,
            (ct, progress) => Task.CompletedTask);

        // Act
        var moved = _service.MoveTaskDown(taskId);

        // Assert
        Assert.True(moved);
        var task = _service.GetTask(taskId);
        Assert.NotNull(task);
        Assert.Equal(TaskPriority.Normal, task.Priority);
    }

    [Fact]
    public void QueuedTaskCount_ShouldReflectPendingTasks()
    {
        // Arrange
        _service.PauseQueue();

        // Act
        _service.QueueTask("Task1", "Desc", TaskPriority.Normal, (ct, p) => Task.CompletedTask);
        _service.QueueTask("Task2", "Desc", TaskPriority.Normal, (ct, p) => Task.CompletedTask);
        _service.QueueTask("Task3", "Desc", TaskPriority.Normal, (ct, p) => Task.CompletedTask);

        // Assert
        Assert.Equal(3, _service.QueuedTaskCount);
    }

    [Fact]
    public void CancelAllPending_ShouldCancelAllQueuedTasks()
    {
        // Arrange
        _service.PauseQueue();
        _service.QueueTask("Task1", "Desc", TaskPriority.Normal, (ct, p) => Task.CompletedTask);
        _service.QueueTask("Task2", "Desc", TaskPriority.Normal, (ct, p) => Task.CompletedTask);
        _service.QueueTask("Task3", "Desc", TaskPriority.Normal, (ct, p) => Task.CompletedTask);

        // Act
        _service.CancelAllPending();

        // Assert
        Assert.Equal(0, _service.QueuedTaskCount);
        foreach (var task in _service.GetAllTasks())
        {
            Assert.Equal(BackgroundTaskStatus.Cancelled, task.Status);
        }
    }

    [Fact]
    public async Task ExecuteTask_ShouldCompleteSuccessfully()
    {
        // Arrange
        var completed = false;
        var taskId = _service.QueueTask(
            "Test Task",
            "Test Description",
            TaskPriority.Normal,
            async (ct, progress) =>
            {
                await Task.Delay(50, ct);
                completed = true;
            });

        // Act
        await Task.Delay(500); // Wait for task to complete

        // Assert
        Assert.True(completed);
        var task = _service.GetTask(taskId);
        Assert.NotNull(task);
        Assert.Equal(BackgroundTaskStatus.Completed, task.Status);
    }

    [Fact]
    public async Task ExecuteTask_ShouldReportProgress()
    {
        // Arrange
        float reportedProgress = 0;
        var taskId = _service.QueueTask(
            "Test Task",
            "Test Description",
            TaskPriority.Normal,
            async (ct, progress) =>
            {
                progress.Report((0.5f, "Halfway"));
                await Task.Delay(50, ct);
                progress.Report((1.0f, "Done"));
            },
            (p, m) => reportedProgress = p);

        // Act
        await Task.Delay(500); // Wait for task to complete

        // Assert
        Assert.Equal(1.0f, reportedProgress);
    }
}
