using System;
using System.Threading;
using System.Threading.Tasks;

namespace Prima.Workbench.Utilities;

/// <summary>
/// Helper class for debouncing rapid function calls.
/// Useful for search inputs and other user-triggered events that should not fire on every keystroke.
/// </summary>
public sealed class DebounceHelper : IDisposable
{
    private CancellationTokenSource? _cts;
    private readonly object _lock = new();

    /// <summary>
    /// Debounce an action with the specified delay.
    /// If called again before the delay expires, the previous call is cancelled.
    /// </summary>
    /// <param name="action">The action to execute after the delay.</param>
    /// <param name="delayMs">Delay in milliseconds (default: 300ms).</param>
    public async Task DebounceAsync(Func<Task> action, int delayMs = 300)
    {
        CancellationToken token;

        lock (_lock)
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = new CancellationTokenSource();
            token = _cts.Token;
        }

        try
        {
            await Task.Delay(delayMs, token);
            if (!token.IsCancellationRequested)
            {
                await action();
            }
        }
        catch (TaskCanceledException)
        {
            // Expected when debounce is triggered again
        }
    }

    /// <summary>
    /// Debounce a synchronous action with the specified delay.
    /// </summary>
    public async Task DebounceAsync(Action action, int delayMs = 300)
    {
        await DebounceAsync(() =>
        {
            action();
            return Task.CompletedTask;
        }, delayMs);
    }

    /// <summary>
    /// Cancel any pending debounced action.
    /// </summary>
    public void Cancel()
    {
        lock (_lock)
        {
            _cts?.Cancel();
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
        }
    }
}

/// <summary>
/// Throttle helper that limits how often an action can be executed.
/// Unlike debounce, throttle executes immediately and then ignores subsequent calls for the specified duration.
/// </summary>
public sealed class ThrottleHelper
{
    private DateTime _lastExecuted = DateTime.MinValue;
    private readonly object _lock = new();

    /// <summary>
    /// Execute an action if enough time has passed since the last execution.
    /// </summary>
    /// <param name="action">The action to execute.</param>
    /// <param name="minIntervalMs">Minimum interval between executions in milliseconds.</param>
    /// <returns>True if the action was executed, false if it was throttled.</returns>
    public bool TryExecute(Action action, int minIntervalMs = 100)
    {
        lock (_lock)
        {
            var now = DateTime.UtcNow;
            if ((now - _lastExecuted).TotalMilliseconds >= minIntervalMs)
            {
                _lastExecuted = now;
                action();
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// Execute an async action if enough time has passed since the last execution.
    /// </summary>
    public async Task<bool> TryExecuteAsync(Func<Task> action, int minIntervalMs = 100)
    {
        bool shouldExecute;
        lock (_lock)
        {
            var now = DateTime.UtcNow;
            shouldExecute = (now - _lastExecuted).TotalMilliseconds >= minIntervalMs;
            if (shouldExecute)
            {
                _lastExecuted = now;
            }
        }

        if (shouldExecute)
        {
            await action();
            return true;
        }
        return false;
    }

    /// <summary>
    /// Reset the throttle, allowing the next call to execute immediately.
    /// </summary>
    public void Reset()
    {
        lock (_lock)
        {
            _lastExecuted = DateTime.MinValue;
        }
    }
}
