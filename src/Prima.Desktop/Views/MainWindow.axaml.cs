using Avalonia.Controls;
using Avalonia.Platform;
using Microsoft.Extensions.DependencyInjection;
using Prima.Desktop.Data;
using System;

namespace Prima.Desktop.Views;

public partial class MainWindow : Window
{
    private bool _isClosing;

    public MainWindow()
    {
        InitializeComponent();

        // The taskbar follows the system theme, not the app's: purple would disappear on a dark one
        if (Avalonia.Application.Current?.PlatformSettings is { } platform)
        {
            ApplyWindowIcon(platform.GetColorValues());
            platform.ColorValuesChanged += OnSystemColorsChanged;
            Closed += (_, _) => platform.ColorValuesChanged -= OnSystemColorsChanged;
        }

        // Subscribe to window events for saving state
        PositionChanged += OnPositionChanged;
        PropertyChanged += OnWindowPropertyChanged;
        Closing += OnWindowClosing;
    }

    private void OnSystemColorsChanged(object? sender, PlatformColorValues colors) => ApplyWindowIcon(colors);

    private void ApplyWindowIcon(PlatformColorValues colors)
    {
        var file = colors.ThemeVariant == PlatformThemeVariant.Dark ? "prima-light.ico" : "prima.ico";
        using var stream = AssetLoader.Open(new Uri($"avares://Prima.Desktop/Assets/{file}"));
        Icon = new WindowIcon(stream);
    }

    private void OnPositionChanged(object? sender, PixelPointEventArgs e)
    {
        // Save position only when not maximized and not closing
        if (WindowState != WindowState.Maximized && !_isClosing)
        {
            SaveWindowStateDebounced();
        }
    }

    private void OnWindowPropertyChanged(object? sender, Avalonia.AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property.Name == nameof(Width) || e.Property.Name == nameof(Height))
        {
            // Save size only when not maximized and not closing
            if (WindowState != WindowState.Maximized && !_isClosing)
            {
                SaveWindowStateDebounced();
            }
        }
        else if (e.Property.Name == nameof(WindowState))
        {
            // Always save maximized state
            SaveWindowStateDebounced();
        }
    }

    private void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        _isClosing = true;
        SaveWindowStateNow();
    }

    private DateTime _lastSave = DateTime.MinValue;

    private void SaveWindowStateDebounced()
    {
        // Debounce saves to avoid excessive I/O during resize
        if ((DateTime.UtcNow - _lastSave).TotalMilliseconds < 500)
            return;

        _lastSave = DateTime.UtcNow;
        SaveWindowStateNow();
    }

    private async void SaveWindowStateNow()
    {
        try
        {
            var settingsRepo = App.Services.GetRequiredService<ISettingsRepository>();
            var settings = await settingsRepo.LoadAsync();

            // Save maximized state
            settings.WindowMaximized = WindowState == WindowState.Maximized;

            // Only save position/size if not maximized
            if (WindowState != WindowState.Maximized)
            {
                settings.WindowX = Position.X;
                settings.WindowY = Position.Y;
                settings.WindowWidth = (int)Width;
                settings.WindowHeight = (int)Height;
            }

            await settingsRepo.SaveAsync(settings);
        }
        catch
        {
            // Ignore save errors
        }
    }
}