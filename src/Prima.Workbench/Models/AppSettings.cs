using System;
using System.Collections.Generic;

namespace Prima.Workbench.Models;

/// <summary>
/// Application settings persisted across sessions.
/// Includes appearance, paths, device preferences, and safety configurations.
/// </summary>
public class AppSettings
{
    /// <summary>
    /// Settings schema version for migration support.
    /// </summary>
    public string Version { get; set; } = "1.0";

    #region Appearance Settings

    /// <summary>
    /// UI theme. Options: "Default" (system), "Light", "Dark", or a palette name from <see cref="ThemePalettes"/>.
    /// </summary>
    public string Theme { get; set; } = "Default";

    /// <summary>
    /// Accent color for UI elements. Options: "Blue", "Green", "Purple", "Orange", "Red".
    /// </summary>
    public string AccentColor { get; set; } = "Blue";

    /// <summary>
    /// Font size preference. Options: "Small", "Medium", "Large".
    /// </summary>
    public string FontSize { get; set; } = "Medium";

    #endregion

    #region Path Settings

    /// <summary>
    /// Custom path for the model library. Uses default if null.
    /// </summary>
    public string? ModelLibraryPath { get; set; }

    /// <summary>
    /// Custom path for training data. Uses default if null.
    /// </summary>
    public string? DataLibraryPath { get; set; }

    /// <summary>
    /// Default path for exported files. Uses default if null.
    /// </summary>
    public string? ExportPath { get; set; }

    #endregion

    #region Device Settings

    /// <summary>
    /// Preferred compute device. Options: "Auto", "GPU", "CPU" (older settings files may contain "CUDA", which is treated as "GPU").
    /// </summary>
    public string DefaultDevice { get; set; } = "Auto";

    /// <summary>
    /// Minimum GPU memory required in megabytes before falling back to CPU.
    /// </summary>
    public int MinimumGpuMemoryMb { get; set; } = 512;

    /// <summary>
    /// Force CPU-only mode regardless of GPU availability.
    /// </summary>
    public bool ForceCpu { get; set; } = false;

    #endregion

    #region GPU Safety Settings

    /// <summary>
    /// Default GPU safety mode. Options: "Conservative", "Balanced", "Performance", "Unrestricted".
    /// </summary>
    public string DefaultSafetyMode { get; set; } = "Balanced";

    /// <summary>
    /// Temperature (°C) that triggers warning status.
    /// </summary>
    public int WarningTemperature { get; set; } = 75;

    /// <summary>
    /// Temperature (°C) that triggers thermal throttling.
    /// </summary>
    public int ThrottleTemperature { get; set; } = 80;

    /// <summary>
    /// Temperature (°C) that triggers critical status and pauses operations.
    /// </summary>
    public int CriticalTemperature { get; set; } = 85;

    /// <summary>
    /// Temperature (°C) that triggers emergency shutdown of GPU operations.
    /// </summary>
    public int ShutdownTemperature { get; set; } = 90;

    /// <summary>
    /// Enable eco mode to reduce power consumption (70% power limit).
    /// </summary>
    public bool EnableEcoMode { get; set; } = false;

    /// <summary>
    /// Enable logging of thermal events.
    /// </summary>
    public bool EnableThermalLogging { get; set; } = true;

    #endregion

    #region Inference Safety Settings

    /// <summary>
    /// Maximum tokens generated per second for rate limiting.
    /// </summary>
    public int MaxTokensPerSecond { get; set; } = 100;

    /// <summary>
    /// Maximum seconds before a generation request times out.
    /// </summary>
    public int GenerationTimeoutSeconds { get; set; } = 300;

    /// <summary>
    /// Enable rate limiting during inference.
    /// </summary>
    public bool EnableRateLimiting { get; set; } = true;

    #endregion

    #region Training Safety Settings

    /// <summary>
    /// Interval in minutes between automatic checkpoints.
    /// </summary>
    public int CheckpointIntervalMinutes { get; set; } = 15;

    /// <summary>
    /// Automatically save checkpoint when training is paused due to thermal issues.
    /// </summary>
    public bool AutoCheckpointOnThermalPause { get; set; } = true;

    /// <summary>
    /// Automatically resume from latest checkpoint on restart.
    /// </summary>
    public bool ResumeFromCheckpoint { get; set; } = true;

    /// <summary>
    /// Custom path for checkpoints. Uses model output folder if null.
    /// </summary>
    public string? CheckpointPath { get; set; }

    #endregion

    #region Thermal Log Retention

    /// <summary>
    /// Number of days to retain thermal event logs. Events older than this are deleted.
    /// </summary>
    public int ThermalLogRetentionDays { get; set; } = 30;

    /// <summary>
    /// Automatically apply retention policy on application startup.
    /// </summary>
    public bool AutoApplyRetentionPolicy { get; set; } = true;

    #endregion

    #region Recent Files

    /// <summary>
    /// Recently accessed models for quick access.
    /// </summary>
    public List<RecentItem> RecentModels { get; set; } = new();

    /// <summary>
    /// Recently accessed data folders for quick access.
    /// </summary>
    public List<RecentItem> RecentDataFolders { get; set; } = new();

    #endregion

    #region Workspace State

    /// <summary>
    /// Last active workspace for session restoration.
    /// </summary>
    public string? LastWorkspace { get; set; }

    /// <summary>
    /// Whether the first-run welcome wizard has been shown.
    /// </summary>
    public bool HasShownWelcomeWizard { get; set; } = false;

    #endregion

    #region Window State

    /// <summary>
    /// Last window X position. -1 means use system default.
    /// </summary>
    public int WindowX { get; set; } = -1;

    /// <summary>
    /// Last window Y position. -1 means use system default.
    /// </summary>
    public int WindowY { get; set; } = -1;

    /// <summary>
    /// Last window width.
    /// </summary>
    public int WindowWidth { get; set; } = 1280;

    /// <summary>
    /// Last window height.
    /// </summary>
    public int WindowHeight { get; set; } = 800;

    /// <summary>
    /// Whether the window was maximized.
    /// </summary>
    public bool WindowMaximized { get; set; } = false;

    #endregion

    private const int MaxRecentItems = 10;

    /// <summary>
    /// Creates a new AppSettings instance with default values.
    /// </summary>
    public static AppSettings CreateDefaults() => new();

    /// <summary>
    /// Records a recently accessed model.
    /// </summary>
    /// <param name="path">Full path to the model file.</param>
    /// <param name="name">Display name for the model.</param>
    public void AddRecentModel(string path, string name)
    {
        AddRecentItem(RecentModels, path, name);
    }

    /// <summary>
    /// Records a recently accessed data folder.
    /// </summary>
    /// <param name="path">Full path to the data folder.</param>
    /// <param name="name">Display name for the folder.</param>
    public void AddRecentDataFolder(string path, string name)
    {
        AddRecentItem(RecentDataFolders, path, name);
    }

    private static void AddRecentItem(List<RecentItem> list, string path, string name)
    {
        // Remove existing entry for the same path
        list.RemoveAll(r => r.Path == path);

        // Add to the beginning
        list.Insert(0, new RecentItem
        {
            Path = path,
            Name = name,
            AccessedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        });

        // Trim to max items
        while (list.Count > MaxRecentItems)
        {
            list.RemoveAt(list.Count - 1);
        }
    }
}
