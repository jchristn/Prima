using System;
using System.Collections.Generic;
using System.Linq;

namespace Prima.Workbench.Utilities;

/// <summary>
/// Utilities for optimizing chart rendering performance by reducing data points.
/// </summary>
public static class ChartOptimizer
{
    /// <summary>
    /// Default maximum number of data points to display.
    /// </summary>
    public const int DefaultMaxPoints = 500;

    /// <summary>
    /// Downsamples a series of data points to fit within the specified maximum.
    /// Uses the Largest-Triangle-Three-Buckets (LTTB) algorithm to preserve visual shape.
    /// </summary>
    /// <typeparam name="T">The type of data points.</typeparam>
    /// <param name="data">The original data points.</param>
    /// <param name="maxPoints">Maximum number of points in the result.</param>
    /// <param name="xSelector">Function to extract the X value from a data point.</param>
    /// <param name="ySelector">Function to extract the Y value from a data point.</param>
    /// <returns>Downsampled data points that fit within the limit.</returns>
    public static IReadOnlyList<T> Downsample<T>(
        IReadOnlyList<T> data,
        int maxPoints,
        Func<T, double> xSelector,
        Func<T, double> ySelector)
    {
        if (data == null || data.Count <= maxPoints)
            return data ?? Array.Empty<T>();

        if (maxPoints < 3)
            return data.Take(maxPoints).ToList();

        // LTTB algorithm
        var result = new List<T>(maxPoints) { data[0] };
        var bucketSize = (double)(data.Count - 2) / (maxPoints - 2);

        var prevIndex = 0;

        for (int i = 0; i < maxPoints - 2; i++)
        {
            // Calculate bucket range
            var rangeStart = (int)Math.Floor((i + 1) * bucketSize) + 1;
            var rangeEnd = (int)Math.Floor((i + 2) * bucketSize) + 1;
            rangeEnd = Math.Min(rangeEnd, data.Count - 1);

            // Calculate average point in next bucket
            var avgX = 0.0;
            var avgY = 0.0;
            var nextBucketStart = rangeEnd;
            var nextBucketEnd = (int)Math.Floor((i + 3) * bucketSize) + 1;
            nextBucketEnd = Math.Min(nextBucketEnd, data.Count);
            var nextBucketCount = nextBucketEnd - nextBucketStart;

            if (nextBucketCount > 0)
            {
                for (int j = nextBucketStart; j < nextBucketEnd; j++)
                {
                    avgX += xSelector(data[j]);
                    avgY += ySelector(data[j]);
                }
                avgX /= nextBucketCount;
                avgY /= nextBucketCount;
            }

            // Find the point in current bucket with largest triangle area
            var maxArea = -1.0;
            var maxIndex = rangeStart;

            var prevX = xSelector(data[prevIndex]);
            var prevY = ySelector(data[prevIndex]);

            for (int j = rangeStart; j < rangeEnd; j++)
            {
                var currX = xSelector(data[j]);
                var currY = ySelector(data[j]);

                // Triangle area formula
                var area = Math.Abs(
                    (prevX - avgX) * (currY - prevY) -
                    (prevX - currX) * (avgY - prevY)
                ) * 0.5;

                if (area > maxArea)
                {
                    maxArea = area;
                    maxIndex = j;
                }
            }

            result.Add(data[maxIndex]);
            prevIndex = maxIndex;
        }

        result.Add(data[^1]); // Always include last point
        return result;
    }

    /// <summary>
    /// Downsamples a series of double values.
    /// </summary>
    /// <param name="data">The original data points.</param>
    /// <param name="maxPoints">Maximum number of points in the result.</param>
    /// <returns>Downsampled data points.</returns>
    public static IReadOnlyList<double> Downsample(IReadOnlyList<double> data, int maxPoints = DefaultMaxPoints)
    {
        if (data == null || data.Count <= maxPoints)
            return data ?? Array.Empty<double>();

        // Create indexed tuples
        var indexed = data.Select((v, i) => (X: (double)i, Y: v)).ToList();
        var downsampled = Downsample(indexed, maxPoints, p => p.X, p => p.Y);
        return downsampled.Select(p => p.Y).ToList();
    }

    /// <summary>
    /// Creates a sliding window view of data for real-time charts.
    /// Only returns the most recent N points.
    /// </summary>
    /// <typeparam name="T">The type of data points.</typeparam>
    /// <param name="data">The original data points.</param>
    /// <param name="windowSize">Maximum number of points to include.</param>
    /// <returns>The most recent data points within the window.</returns>
    public static IReadOnlyList<T> SlidingWindow<T>(IReadOnlyList<T> data, int windowSize)
    {
        if (data == null || data.Count <= windowSize)
            return data ?? Array.Empty<T>();

        return data.Skip(data.Count - windowSize).ToList();
    }

    /// <summary>
    /// Combines sliding window and downsampling for optimal real-time chart performance.
    /// First applies a sliding window, then downsamples if still too many points.
    /// </summary>
    /// <typeparam name="T">The type of data points.</typeparam>
    /// <param name="data">The original data points.</param>
    /// <param name="windowSize">Maximum points in sliding window.</param>
    /// <param name="maxDisplayPoints">Maximum points to display after downsampling.</param>
    /// <param name="xSelector">Function to extract the X value from a data point.</param>
    /// <param name="ySelector">Function to extract the Y value from a data point.</param>
    /// <returns>Optimized data points for display.</returns>
    public static IReadOnlyList<T> OptimizeForRealTime<T>(
        IReadOnlyList<T> data,
        int windowSize,
        int maxDisplayPoints,
        Func<T, double> xSelector,
        Func<T, double> ySelector)
    {
        var windowed = SlidingWindow(data, windowSize);
        return Downsample(windowed, maxDisplayPoints, xSelector, ySelector);
    }

    /// <summary>
    /// Calculates a recommended update interval based on data rate.
    /// Helps throttle chart updates for better performance.
    /// </summary>
    /// <param name="dataPointsPerSecond">Expected rate of new data points.</param>
    /// <param name="minIntervalMs">Minimum update interval in milliseconds.</param>
    /// <param name="maxIntervalMs">Maximum update interval in milliseconds.</param>
    /// <returns>Recommended update interval in milliseconds.</returns>
    public static int CalculateUpdateInterval(double dataPointsPerSecond, int minIntervalMs = 50, int maxIntervalMs = 1000)
    {
        if (dataPointsPerSecond <= 0)
            return maxIntervalMs;

        // Aim for approximately 20 updates per second at high data rates
        var idealInterval = 1000.0 / Math.Min(dataPointsPerSecond, 20);
        return (int)Math.Clamp(idealInterval, minIntervalMs, maxIntervalMs);
    }
}
