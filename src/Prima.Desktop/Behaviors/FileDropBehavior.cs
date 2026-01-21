using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Xaml.Interactivity;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace Prima.Desktop.Behaviors;

/// <summary>
/// Behavior that enables file drag-and-drop onto a control.
/// Supports filtering by file extensions and executes a command with the dropped file paths.
/// </summary>
public class FileDropBehavior : Behavior<Control>
{
    /// <summary>
    /// Defines the <see cref="Command"/> property.
    /// </summary>
    public static readonly StyledProperty<ICommand?> CommandProperty =
        AvaloniaProperty.Register<FileDropBehavior, ICommand?>(nameof(Command));

    /// <summary>
    /// Defines the <see cref="AllowedExtensions"/> property.
    /// </summary>
    public static readonly StyledProperty<string?> AllowedExtensionsProperty =
        AvaloniaProperty.Register<FileDropBehavior, string?>(nameof(AllowedExtensions));

    /// <summary>
    /// Defines the <see cref="AllowFolders"/> property.
    /// </summary>
    public static readonly StyledProperty<bool> AllowFoldersProperty =
        AvaloniaProperty.Register<FileDropBehavior, bool>(nameof(AllowFolders), defaultValue: false);

    /// <summary>
    /// Defines the <see cref="DropIndicatorClass"/> property.
    /// </summary>
    public static readonly StyledProperty<string?> DropIndicatorClassProperty =
        AvaloniaProperty.Register<FileDropBehavior, string?>(nameof(DropIndicatorClass), defaultValue: "drag-over");

    /// <summary>
    /// Gets or sets the command to execute when files are dropped.
    /// The command parameter will be an IEnumerable&lt;string&gt; of file paths.
    /// </summary>
    public ICommand? Command
    {
        get => GetValue(CommandProperty);
        set => SetValue(CommandProperty, value);
    }

    /// <summary>
    /// Gets or sets the allowed file extensions (comma-separated, e.g., ".bin,.gguf,.onnx").
    /// If null or empty, all files are accepted.
    /// </summary>
    public string? AllowedExtensions
    {
        get => GetValue(AllowedExtensionsProperty);
        set => SetValue(AllowedExtensionsProperty, value);
    }

    /// <summary>
    /// Gets or sets whether folders can be dropped.
    /// </summary>
    public bool AllowFolders
    {
        get => GetValue(AllowFoldersProperty);
        set => SetValue(AllowFoldersProperty, value);
    }

    /// <summary>
    /// Gets or sets the CSS class applied to the control during drag-over.
    /// </summary>
    public string? DropIndicatorClass
    {
        get => GetValue(DropIndicatorClassProperty);
        set => SetValue(DropIndicatorClassProperty, value);
    }

    /// <inheritdoc/>
    protected override void OnAttached()
    {
        base.OnAttached();
        if (AssociatedObject == null) return;

        DragDrop.SetAllowDrop(AssociatedObject, true);
        AssociatedObject.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AssociatedObject.AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AssociatedObject.AddHandler(DragDrop.DropEvent, OnDrop);
    }

    /// <inheritdoc/>
    protected override void OnDetaching()
    {
        base.OnDetaching();
        if (AssociatedObject == null) return;

        AssociatedObject.RemoveHandler(DragDrop.DragOverEvent, OnDragOver);
        AssociatedObject.RemoveHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AssociatedObject.RemoveHandler(DragDrop.DropEvent, OnDrop);
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
#pragma warning disable CS0618 // DragEventArgs.Data is obsolete
        var files = GetValidFiles(e.Data);
#pragma warning restore CS0618
        if (files.Any())
        {
            e.DragEffects = DragDropEffects.Copy;
            if (!string.IsNullOrEmpty(DropIndicatorClass))
            {
                AssociatedObject?.Classes.Add(DropIndicatorClass);
            }
        }
        else
        {
            e.DragEffects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void OnDragLeave(object? sender, DragEventArgs e)
    {
        if (!string.IsNullOrEmpty(DropIndicatorClass))
        {
            AssociatedObject?.Classes.Remove(DropIndicatorClass);
        }
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (!string.IsNullOrEmpty(DropIndicatorClass))
        {
            AssociatedObject?.Classes.Remove(DropIndicatorClass);
        }

#pragma warning disable CS0618 // DragEventArgs.Data is obsolete
        var files = GetValidFiles(e.Data);
#pragma warning restore CS0618
        if (files.Any() && Command?.CanExecute(files) == true)
        {
            Command.Execute(files);
        }
        e.Handled = true;
    }

#pragma warning disable CS0618 // IDataObject is obsolete
    private IEnumerable<string> GetValidFiles(IDataObject? data)
#pragma warning restore CS0618
    {
        if (data == null) return Enumerable.Empty<string>();

        var files = data.GetFiles();
        if (files == null) return Enumerable.Empty<string>();

        var paths = files
            .Select(f => f.Path.LocalPath)
            .Where(p => !string.IsNullOrEmpty(p));

        // Filter by allowed extensions if specified
        var allowedExts = AllowedExtensions?
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(e => e.Trim().ToLowerInvariant())
            .ToHashSet();

        if (allowedExts?.Count > 0)
        {
            paths = paths.Where(p =>
            {
                var ext = System.IO.Path.GetExtension(p)?.ToLowerInvariant();
                var isDirectory = System.IO.Directory.Exists(p);

                if (isDirectory)
                    return AllowFolders;

                return !string.IsNullOrEmpty(ext) && allowedExts.Contains(ext);
            });
        }
        else if (!AllowFolders)
        {
            paths = paths.Where(p => !System.IO.Directory.Exists(p));
        }

        return paths.ToList();
    }
}
