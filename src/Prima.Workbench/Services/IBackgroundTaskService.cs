using System;
using System.Threading;
using System.Threading.Tasks;

namespace Prima.Workbench.Services;

/// <summary>
/// Priority levels for background tasks.
/// </summary>
public enum TaskPriority
{
    Low = 0,
    Normal = 1,
    High = 2,
    Critical = 3
}

/// <summary>
/// Status of a background task.
/// </summary>
public enum BackgroundTaskStatus
{
    Pending,
    Running,
    Completed,
    Failed,
    Cancelled
}

/// <summary>
/// Information about a queued background task.
/// </summary>
public record BackgroundTaskInfo(
    Guid Id,
    string Name,
    string Description,
    TaskPriority Priority,
    BackgroundTaskStatus Status,
    float Progress,
    string? StatusMessage,
    DateTime QueuedAt,
    DateTime? StartedAt,
    DateTime? CompletedAt
);

/// <summary>
/// Service for managing background tasks with priority queue.
/// </summary>
public interface IBackgroundTaskService
{
    /// <summary>
    /// Whether there are any tasks currently running.
    /// </summary>
    bool HasRunningTasks { get; }

    /// <summary>
    /// Number of tasks in the queue.
    /// </summary>
    int QueuedTaskCount { get; }

    /// <summary>
    /// Event raised when a task's status changes.
    /// </summary>
    event Action<BackgroundTaskInfo>? TaskStatusChanged;

    /// <summary>
    /// Event raised when the queue changes (task added, removed, or reordered).
    /// </summary>
    event Action? QueueChanged;

    /// <summary>
    /// Queue a task for execution.
    /// </summary>
    /// <param name="name">Short name for the task</param>
    /// <param name="description">Detailed description</param>
    /// <param name="priority">Task priority</param>
    /// <param name="taskFunc">The async function to execute</param>
    /// <param name="progressCallback">Optional callback for progress updates (0-1)</param>
    /// <returns>The task ID</returns>
    Guid QueueTask(
        string name,
        string description,
        TaskPriority priority,
        Func<CancellationToken, IProgress<(float progress, string? message)>, Task> taskFunc,
        Action<float, string?>? progressCallback = null);

    /// <summary>
    /// Get information about all queued and running tasks.
    /// </summary>
    BackgroundTaskInfo[] GetAllTasks();

    /// <summary>
    /// Get information about a specific task.
    /// </summary>
    BackgroundTaskInfo? GetTask(Guid taskId);

    /// <summary>
    /// Cancel a specific task.
    /// </summary>
    /// <returns>True if the task was cancelled, false if not found or already completed</returns>
    bool CancelTask(Guid taskId);

    /// <summary>
    /// Cancel all pending tasks (does not cancel running tasks).
    /// </summary>
    void CancelAllPending();

    /// <summary>
    /// Move a task up in the queue (higher priority).
    /// </summary>
    bool MoveTaskUp(Guid taskId);

    /// <summary>
    /// Move a task down in the queue (lower priority).
    /// </summary>
    bool MoveTaskDown(Guid taskId);

    /// <summary>
    /// Remove a completed or failed task from history.
    /// </summary>
    bool RemoveTask(Guid taskId);

    /// <summary>
    /// Clear all completed and failed tasks from history.
    /// </summary>
    void ClearHistory();

    /// <summary>
    /// Pause queue processing (finish current task but don't start new ones).
    /// </summary>
    void PauseQueue();

    /// <summary>
    /// Resume queue processing.
    /// </summary>
    void ResumeQueue();

    /// <summary>
    /// Whether queue processing is paused.
    /// </summary>
    bool IsQueuePaused { get; }
}
