using Avalonia.Input;
using System;
using System.Collections.Generic;

namespace Prima.Desktop.Services;

/// <summary>
/// Service for managing global keyboard shortcuts.
/// </summary>
public interface IKeyboardShortcutService
{
    /// <summary>
    /// Register a keyboard shortcut with an action.
    /// </summary>
    void Register(KeyGesture gesture, string name, Action action);

    /// <summary>
    /// Unregister a keyboard shortcut.
    /// </summary>
    void Unregister(string name);

    /// <summary>
    /// Handle a key event and execute matching shortcuts.
    /// </summary>
    /// <returns>True if a shortcut was executed.</returns>
    bool HandleKeyDown(KeyEventArgs e);

    /// <summary>
    /// Get all registered shortcuts for display.
    /// </summary>
    IReadOnlyDictionary<string, KeyGesture> GetShortcuts();

    /// <summary>
    /// Get the gesture string for a named shortcut (e.g., "Ctrl+S").
    /// </summary>
    string? GetShortcutText(string name);
}

public class KeyboardShortcutService : IKeyboardShortcutService
{
    private readonly Dictionary<string, (KeyGesture Gesture, Action Action)> _shortcuts = new();

    public KeyboardShortcutService()
    {
        // Register common default shortcuts
        // These can be overridden by views that handle their own shortcuts
    }

    public void Register(KeyGesture gesture, string name, Action action)
    {
        _shortcuts[name] = (gesture, action);
    }

    public void Unregister(string name)
    {
        _shortcuts.Remove(name);
    }

    public bool HandleKeyDown(KeyEventArgs e)
    {
        foreach (var (name, (gesture, action)) in _shortcuts)
        {
            if (gesture.Matches(e))
            {
                action();
                e.Handled = true;
                return true;
            }
        }
        return false;
    }

    public IReadOnlyDictionary<string, KeyGesture> GetShortcuts()
    {
        var result = new Dictionary<string, KeyGesture>();
        foreach (var (name, (gesture, _)) in _shortcuts)
        {
            result[name] = gesture;
        }
        return result;
    }

    public string? GetShortcutText(string name)
    {
        if (_shortcuts.TryGetValue(name, out var shortcut))
        {
            return FormatGesture(shortcut.Gesture);
        }
        return null;
    }

    private static string FormatGesture(KeyGesture gesture)
    {
        var parts = new List<string>();

        if (gesture.KeyModifiers.HasFlag(KeyModifiers.Control))
            parts.Add("Ctrl");
        if (gesture.KeyModifiers.HasFlag(KeyModifiers.Alt))
            parts.Add("Alt");
        if (gesture.KeyModifiers.HasFlag(KeyModifiers.Shift))
            parts.Add("Shift");

        parts.Add(gesture.Key.ToString());

        return string.Join("+", parts);
    }
}

/// <summary>
/// Common keyboard shortcut definitions for the application.
/// </summary>
public static class AppShortcuts
{
    // Global shortcuts
    public static readonly KeyGesture Save = new(Key.S, KeyModifiers.Control);
    public static readonly KeyGesture Undo = new(Key.Z, KeyModifiers.Control);
    public static readonly KeyGesture Redo = new(Key.Y, KeyModifiers.Control);
    public static readonly KeyGesture Delete = new(Key.Delete);
    public static readonly KeyGesture Escape = new(Key.Escape);
    public static readonly KeyGesture Enter = new(Key.Enter);

    // Training shortcuts
    public static readonly KeyGesture StartTraining = new(Key.Enter, KeyModifiers.Control);
    public static readonly KeyGesture StopTraining = new(Key.Escape);

    // Inference shortcuts
    public static readonly KeyGesture Generate = new(Key.Enter, KeyModifiers.Control);
    public static readonly KeyGesture CancelGeneration = new(Key.Escape);

    // Navigation shortcuts
    public static readonly KeyGesture GoToTraining = new(Key.D1, KeyModifiers.Control);
    public static readonly KeyGesture GoToFineTuning = new(Key.D2, KeyModifiers.Control);
    public static readonly KeyGesture GoToInference = new(Key.D3, KeyModifiers.Control);
    public static readonly KeyGesture GoToModels = new(Key.D4, KeyModifiers.Control);
    public static readonly KeyGesture GoToData = new(Key.D5, KeyModifiers.Control);
    public static readonly KeyGesture GoToSettings = new(Key.OemComma, KeyModifiers.Control);
}
