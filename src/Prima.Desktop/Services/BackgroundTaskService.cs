using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Prima.Desktop.Services;

/// <summary>
/// Implementation of background task service with priority queue.
/// </summary>
public class BackgroundTaskService : IBackgroundTaskService, IDisposable
{
    private readonly ConcurrentDictionary<Guid, TaskEntry> _tasks = new();
    private readonly SemaphoreSlim _queueSemaphore = new(1, 1);
    private readonly CancellationTokenSource _shutdownCts = new();
    private volatile bool _isQueuePaused;
    private volatile bool _isProcessing;
    private Task? _processingTask;

    public bool HasRunningTasks => _tasks.Values.Any(t => t.Status == BackgroundTaskStatus.Running);
    public int QueuedTaskCount => _tasks.Values.Count(t => t.Status == BackgroundTaskStatus.Pending);
    public bool IsQueuePaused => _isQueuePaused;

    public event Action<BackgroundTaskInfo>? TaskStatusChanged;
    public event Action? QueueChanged;

    public BackgroundTaskService()
    {
        // Start the processing loop
        _processingTask = ProcessQueueAsync();
    }

    public Guid QueueTask(
        string name,
        string description,
        TaskPriority priority,
        Func<CancellationToken, IProgress<(float progress, string? message)>, Task> taskFunc,
        Action<float, string?>? progressCallback = null)
    {
        var entry = new TaskEntry
        {
            Id = Guid.NewGuid(),
            Name = name,
            Description = description,
            Priority = priority,
            Status = BackgroundTaskStatus.Pending,
            Progress = 0,
            StatusMessage = "Queued",
            QueuedAt = DateTime.UtcNow,
            TaskFunc = taskFunc,
            ProgressCallback = progressCallback,
            CancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(_shutdownCts.Token)
        };

        _tasks[entry.Id] = entry;
        QueueChanged?.Invoke();
        TaskStatusChanged?.Invoke(entry.ToInfo());

        // Signal the processing loop
        _queueSemaphore.Release();

        return entry.Id;
    }

    public BackgroundTaskInfo[] GetAllTasks()
    {
        return _tasks.Values
            .OrderByDescending(t => t.Status == BackgroundTaskStatus.Running)
            .ThenByDescending(t => t.Priority)
            .ThenBy(t => t.QueuedAt)
            .Select(t => t.ToInfo())
            .ToArray();
    }

    public BackgroundTaskInfo? GetTask(Guid taskId)
    {
        return _tasks.TryGetValue(taskId, out var entry) ? entry.ToInfo() : null;
    }

    public bool CancelTask(Guid taskId)
    {
        if (!_tasks.TryGetValue(taskId, out var entry))
            return false;

        if (entry.Status == BackgroundTaskStatus.Completed || entry.Status == BackgroundTaskStatus.Failed)
            return false;

        entry.CancellationTokenSource?.Cancel();

        if (entry.Status == BackgroundTaskStatus.Pending)
        {
            entry.Status = BackgroundTaskStatus.Cancelled;
            entry.CompletedAt = DateTime.UtcNow;
            entry.StatusMessage = "Cancelled";
            TaskStatusChanged?.Invoke(entry.ToInfo());
            QueueChanged?.Invoke();
        }

        return true;
    }

    public void CancelAllPending()
    {
        foreach (var entry in _tasks.Values.Where(t => t.Status == BackgroundTaskStatus.Pending))
        {
            entry.CancellationTokenSource?.Cancel();
            entry.Status = BackgroundTaskStatus.Cancelled;
            entry.CompletedAt = DateTime.UtcNow;
            entry.StatusMessage = "Cancelled";
            TaskStatusChanged?.Invoke(entry.ToInfo());
        }
        QueueChanged?.Invoke();
    }

    public bool MoveTaskUp(Guid taskId)
    {
        if (!_tasks.TryGetValue(taskId, out var entry))
            return false;

        if (entry.Status != BackgroundTaskStatus.Pending)
            return false;

        // Increase priority or adjust queue position
        if (entry.Priority < TaskPriority.Critical)
        {
            entry.Priority++;
            QueueChanged?.Invoke();
            TaskStatusChanged?.Invoke(entry.ToInfo());
            return true;
        }

        return false;
    }

    public bool MoveTaskDown(Guid taskId)
    {
        if (!_tasks.TryGetValue(taskId, out var entry))
            return false;

        if (entry.Status != BackgroundTaskStatus.Pending)
            return false;

        // Decrease priority
        if (entry.Priority > TaskPriority.Low)
        {
            entry.Priority--;
            QueueChanged?.Invoke();
            TaskStatusChanged?.Invoke(entry.ToInfo());
            return true;
        }

        return false;
    }

    public bool RemoveTask(Guid taskId)
    {
        if (!_tasks.TryGetValue(taskId, out var entry))
            return false;

        if (entry.Status == BackgroundTaskStatus.Running)
            return false;

        _tasks.TryRemove(taskId, out _);
        entry.CancellationTokenSource?.Dispose();
        QueueChanged?.Invoke();
        return true;
    }

    public void ClearHistory()
    {
        var completedTasks = _tasks.Values
            .Where(t => t.Status == BackgroundTaskStatus.Completed ||
                       t.Status == BackgroundTaskStatus.Failed ||
                       t.Status == BackgroundTaskStatus.Cancelled)
            .ToList();

        foreach (var entry in completedTasks)
        {
            _tasks.TryRemove(entry.Id, out _);
            entry.CancellationTokenSource?.Dispose();
        }
        QueueChanged?.Invoke();
    }

    public void PauseQueue()
    {
        _isQueuePaused = true;
    }

    public void ResumeQueue()
    {
        _isQueuePaused = false;
        // Signal the processing loop
        try { _queueSemaphore.Release(); } catch { }
    }

    private async Task ProcessQueueAsync()
    {
        while (!_shutdownCts.Token.IsCancellationRequested)
        {
            try
            {
                // Wait for a signal or timeout
                await _queueSemaphore.WaitAsync(1000, _shutdownCts.Token);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (_isQueuePaused || _isProcessing)
                continue;

            // Find the next task to process
            var nextTask = _tasks.Values
                .Where(t => t.Status == BackgroundTaskStatus.Pending)
                .OrderByDescending(t => t.Priority)
                .ThenBy(t => t.QueuedAt)
                .FirstOrDefault();

            if (nextTask == null)
                continue;

            _isProcessing = true;

            try
            {
                await ExecuteTaskAsync(nextTask);
            }
            finally
            {
                _isProcessing = false;
            }
        }
    }

    private async Task ExecuteTaskAsync(TaskEntry entry)
    {
        entry.Status = BackgroundTaskStatus.Running;
        entry.StartedAt = DateTime.UtcNow;
        entry.StatusMessage = "Running...";
        TaskStatusChanged?.Invoke(entry.ToInfo());
        QueueChanged?.Invoke();

        var progress = new Progress<(float progress, string? message)>(p =>
        {
            entry.Progress = p.progress;
            entry.StatusMessage = p.message ?? $"{p.progress * 100:F0}%";
            entry.ProgressCallback?.Invoke(p.progress, p.message);
            TaskStatusChanged?.Invoke(entry.ToInfo());
        });

        try
        {
            await entry.TaskFunc!(entry.CancellationTokenSource!.Token, progress);

            entry.Status = BackgroundTaskStatus.Completed;
            entry.Progress = 1;
            entry.StatusMessage = "Completed";
            entry.CompletedAt = DateTime.UtcNow;
        }
        catch (OperationCanceledException)
        {
            entry.Status = BackgroundTaskStatus.Cancelled;
            entry.StatusMessage = "Cancelled";
            entry.CompletedAt = DateTime.UtcNow;
        }
        catch (Exception ex)
        {
            entry.Status = BackgroundTaskStatus.Failed;
            entry.StatusMessage = ex.Message;
            entry.CompletedAt = DateTime.UtcNow;
        }

        TaskStatusChanged?.Invoke(entry.ToInfo());
        QueueChanged?.Invoke();
    }

    public void Dispose()
    {
        _shutdownCts.Cancel();
        try { _processingTask?.Wait(5000); } catch { }
        _shutdownCts.Dispose();
        _queueSemaphore.Dispose();

        foreach (var entry in _tasks.Values)
        {
            entry.CancellationTokenSource?.Dispose();
        }
    }

    private class TaskEntry
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public TaskPriority Priority { get; set; }
        public BackgroundTaskStatus Status { get; set; }
        public float Progress { get; set; }
        public string? StatusMessage { get; set; }
        public DateTime QueuedAt { get; set; }
        public DateTime? StartedAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public Func<CancellationToken, IProgress<(float progress, string? message)>, Task>? TaskFunc { get; set; }
        public Action<float, string?>? ProgressCallback { get; set; }
        public CancellationTokenSource? CancellationTokenSource { get; set; }

        public BackgroundTaskInfo ToInfo() => new(
            Id, Name, Description, Priority, Status, Progress, StatusMessage,
            QueuedAt, StartedAt, CompletedAt);
    }
}
