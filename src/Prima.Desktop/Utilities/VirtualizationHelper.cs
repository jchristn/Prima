using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using System;

namespace Prima.Desktop.Utilities;

/// <summary>
/// Helper class for configuring virtualization on list controls.
/// </summary>
public static class VirtualizationHelper
{
    /// <summary>
    /// Configure a ListBox for optimal virtualization performance.
    /// </summary>
    /// <param name="listBox">The ListBox to configure.</param>
    /// <param name="estimatedItemHeight">Estimated height of each item in pixels.</param>
    public static void ConfigureVirtualization(ListBox listBox, double estimatedItemHeight = 60)
    {
        // ItemsControl in Avalonia uses virtualization by default with VirtualizingStackPanel
        // but we can configure it for optimal performance

        if (listBox.ItemsPanel is not null)
        {
            // The ItemsPanel template determines the virtualization behavior
            // VirtualizingStackPanel is the default and provides good performance
        }

        // Scroll settings for smooth virtualization
        ScrollViewer.SetHorizontalScrollBarVisibility(listBox, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(listBox, ScrollBarVisibility.Auto);
    }

    /// <summary>
    /// Configure an ItemsControl for virtualization.
    /// </summary>
    /// <param name="itemsControl">The ItemsControl to configure.</param>
    public static void ConfigureVirtualization(ItemsControl itemsControl)
    {
        // Enable scroll viewer
        ScrollViewer.SetHorizontalScrollBarVisibility(itemsControl, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(itemsControl, ScrollBarVisibility.Auto);
    }
}

/// <summary>
/// Performance monitoring utilities for the application.
/// </summary>
public static class PerformanceMonitor
{
    private static DateTime _startupTime;
    private static bool _initialized;

    /// <summary>
    /// Mark the start of application initialization.
    /// </summary>
    public static void MarkStartupBegin()
    {
        _startupTime = DateTime.UtcNow;
    }

    /// <summary>
    /// Mark the end of application initialization and log the time.
    /// </summary>
    public static TimeSpan MarkStartupComplete()
    {
        if (!_initialized)
        {
            _initialized = true;
            var elapsed = DateTime.UtcNow - _startupTime;
            Console.WriteLine($"[Prima] Startup completed in {elapsed.TotalMilliseconds:F0}ms");
            return elapsed;
        }
        return TimeSpan.Zero;
    }

    /// <summary>
    /// Measure the execution time of an action.
    /// </summary>
    public static TimeSpan Measure(Action action, string? label = null)
    {
        var start = DateTime.UtcNow;
        action();
        var elapsed = DateTime.UtcNow - start;

        if (label != null)
        {
            Console.WriteLine($"[Prima] {label}: {elapsed.TotalMilliseconds:F1}ms");
        }

        return elapsed;
    }

    /// <summary>
    /// Measure the execution time of an async action.
    /// </summary>
    public static async System.Threading.Tasks.Task<TimeSpan> MeasureAsync(
        System.Func<System.Threading.Tasks.Task> action, string? label = null)
    {
        var start = DateTime.UtcNow;
        await action();
        var elapsed = DateTime.UtcNow - start;

        if (label != null)
        {
            Console.WriteLine($"[Prima] {label}: {elapsed.TotalMilliseconds:F1}ms");
        }

        return elapsed;
    }
}
