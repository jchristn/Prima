using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Prima.Desktop.Services;
using Prima.Workbench.Services;
using System;
using System.Collections.ObjectModel;
using System.Timers;

namespace Prima.Desktop.Controls;

public partial class ToastNotificationHost : UserControl
{
    public static readonly StyledProperty<ObservableCollection<ToastNotificationItem>> NotificationsProperty =
        AvaloniaProperty.Register<ToastNotificationHost, ObservableCollection<ToastNotificationItem>>(
            nameof(Notifications),
            defaultValue: new ObservableCollection<ToastNotificationItem>());

    public ObservableCollection<ToastNotificationItem> Notifications
    {
        get => GetValue(NotificationsProperty);
        set => SetValue(NotificationsProperty, value);
    }

    private INotificationService? _notificationService;

    public ToastNotificationHost()
    {
        InitializeComponent();
        Notifications = new ObservableCollection<ToastNotificationItem>();
    }

    protected override void OnAttachedToVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // Get the notification service from DI
        if (App.Services != null)
        {
            _notificationService = App.Services.GetService(typeof(INotificationService)) as INotificationService;
            if (_notificationService != null)
            {
                _notificationService.NotificationShown += OnNotificationShown;
            }
        }
    }

    protected override void OnDetachedFromVisualTree(Avalonia.VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);

        if (_notificationService != null)
        {
            _notificationService.NotificationShown -= OnNotificationShown;
        }
    }

    private void OnNotificationShown(Notification notification)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var item = new ToastNotificationItem(notification, RemoveNotification);
            Notifications.Add(item);

            // Set up auto-dismiss timer
            if (notification.Duration.HasValue)
            {
                var timer = new System.Timers.Timer(notification.Duration.Value.TotalMilliseconds);
                timer.Elapsed += (s, e) =>
                {
                    timer.Stop();
                    timer.Dispose();
                    Dispatcher.UIThread.Post(() => RemoveNotification(item));
                };
                timer.Start();
            }
        });
    }

    private void RemoveNotification(ToastNotificationItem item)
    {
        if (Notifications.Contains(item))
        {
            Notifications.Remove(item);
        }
    }
}

public partial class ToastNotificationItem : ObservableObject
{
    private readonly Action<ToastNotificationItem> _removeAction;

    public string Title { get; }
    public string Message { get; }
    public NotificationSeverity Severity { get; }
    public Action? OnClick { get; }

    public bool IsInfo => Severity == NotificationSeverity.Info;
    public bool IsSuccess => Severity == NotificationSeverity.Success;
    public bool IsWarning => Severity == NotificationSeverity.Warning;
    public bool IsError => Severity == NotificationSeverity.Error;

    public ToastNotificationItem(Notification notification, Action<ToastNotificationItem> removeAction)
    {
        Title = notification.Title;
        Message = notification.Message;
        Severity = notification.Severity;
        OnClick = notification.OnClick;
        _removeAction = removeAction;
    }

    [RelayCommand]
    private void Close()
    {
        _removeAction(this);
    }

    [RelayCommand]
    private void Click()
    {
        OnClick?.Invoke();
        _removeAction(this);
    }
}
