using System;

namespace Prima.Workbench.Services;

public class NotificationService : INotificationService
{
    private static readonly TimeSpan DefaultDuration = TimeSpan.FromSeconds(5);

    public event Action<Notification>? NotificationShown;

    public void ShowInfo(string title, string message, Action? onClick = null)
    {
        Show(new Notification(title, message, NotificationSeverity.Info, DefaultDuration, onClick));
    }

    public void ShowSuccess(string title, string message, Action? onClick = null)
    {
        Show(new Notification(title, message, NotificationSeverity.Success, DefaultDuration, onClick));
    }

    public void ShowWarning(string title, string message, Action? onClick = null)
    {
        Show(new Notification(title, message, NotificationSeverity.Warning, DefaultDuration, onClick));
    }

    public void ShowError(string title, string message, Action? onClick = null)
    {
        Show(new Notification(title, message, NotificationSeverity.Error, TimeSpan.FromSeconds(10), onClick));
    }

    public void Show(Notification notification)
    {
        NotificationShown?.Invoke(notification);
    }
}
