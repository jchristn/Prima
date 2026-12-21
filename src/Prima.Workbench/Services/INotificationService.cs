using System;

namespace Prima.Workbench.Services;

/// <summary>
/// Severity level for notifications.
/// </summary>
public enum NotificationSeverity
{
    Info,
    Success,
    Warning,
    Error
}

/// <summary>
/// Represents a notification to display.
/// </summary>
public record Notification(
    string Title,
    string Message,
    NotificationSeverity Severity = NotificationSeverity.Info,
    TimeSpan? Duration = null,
    Action? OnClick = null
);

/// <summary>
/// Service for displaying toast notifications.
/// </summary>
public interface INotificationService
{
    /// <summary>
    /// Event raised when a notification is shown.
    /// </summary>
    event Action<Notification>? NotificationShown;

    /// <summary>
    /// Show an information notification.
    /// </summary>
    void ShowInfo(string title, string message, Action? onClick = null);

    /// <summary>
    /// Show a success notification.
    /// </summary>
    void ShowSuccess(string title, string message, Action? onClick = null);

    /// <summary>
    /// Show a warning notification.
    /// </summary>
    void ShowWarning(string title, string message, Action? onClick = null);

    /// <summary>
    /// Show an error notification.
    /// </summary>
    void ShowError(string title, string message, Action? onClick = null);

    /// <summary>
    /// Show a custom notification.
    /// </summary>
    void Show(Notification notification);
}
