using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Avalonia.Xaml.Interactivity;
using System;
using System.Collections;
using System.Windows.Input;

namespace Prima.Desktop.Behaviors;

/// <summary>
/// Behavior that enables drag-and-drop reordering of items within a ListBox or ItemsControl.
/// </summary>
public class ReorderableListBehavior : Behavior<ItemsControl>
{
    private sealed record ReorderIndex(int Value);

    private static readonly DataFormat<object> ReorderItemFormat =
        DataFormat.CreateInProcessFormat<object>("Prima.ReorderItem");

    private static readonly DataFormat<ReorderIndex> ReorderIndexFormat =
        DataFormat.CreateInProcessFormat<ReorderIndex>("Prima.ReorderIndex");

    private object? _draggedItem;
    private int _draggedIndex = -1;
    private Control? _draggedControl;
    private PointerPressedEventArgs? _dragStartEvent;

    /// <summary>
    /// Defines the <see cref="ReorderCommand"/> property.
    /// </summary>
    public static readonly StyledProperty<ICommand?> ReorderCommandProperty =
        AvaloniaProperty.Register<ReorderableListBehavior, ICommand?>(nameof(ReorderCommand));

    /// <summary>
    /// Defines the <see cref="DragIndicatorClass"/> property.
    /// </summary>
    public static readonly StyledProperty<string?> DragIndicatorClassProperty =
        AvaloniaProperty.Register<ReorderableListBehavior, string?>(nameof(DragIndicatorClass), defaultValue: "dragging");

    /// <summary>
    /// Defines the <see cref="DropTargetClass"/> property.
    /// </summary>
    public static readonly StyledProperty<string?> DropTargetClassProperty =
        AvaloniaProperty.Register<ReorderableListBehavior, string?>(nameof(DropTargetClass), defaultValue: "drop-target");

    /// <summary>
    /// Gets or sets the command to execute when items are reordered.
    /// Command parameter is a tuple of (int fromIndex, int toIndex).
    /// </summary>
    public ICommand? ReorderCommand
    {
        get => GetValue(ReorderCommandProperty);
        set => SetValue(ReorderCommandProperty, value);
    }

    /// <summary>
    /// Gets or sets the CSS class applied to the item being dragged.
    /// </summary>
    public string? DragIndicatorClass
    {
        get => GetValue(DragIndicatorClassProperty);
        set => SetValue(DragIndicatorClassProperty, value);
    }

    /// <summary>
    /// Gets or sets the CSS class applied to the drop target.
    /// </summary>
    public string? DropTargetClass
    {
        get => GetValue(DropTargetClassProperty);
        set => SetValue(DropTargetClassProperty, value);
    }

    /// <inheritdoc/>
    protected override void OnAttached()
    {
        base.OnAttached();
        if (AssociatedObject == null) return;

        AssociatedObject.AddHandler(InputElement.PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel);
        AssociatedObject.AddHandler(InputElement.PointerMovedEvent, OnPointerMoved);
        AssociatedObject.AddHandler(InputElement.PointerReleasedEvent, OnPointerReleased);
        AssociatedObject.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AssociatedObject.AddHandler(DragDrop.DropEvent, OnDrop);
    }

    /// <inheritdoc/>
    protected override void OnDetaching()
    {
        base.OnDetaching();
        if (AssociatedObject == null) return;

        AssociatedObject.RemoveHandler(InputElement.PointerPressedEvent, OnPointerPressed);
        AssociatedObject.RemoveHandler(InputElement.PointerMovedEvent, OnPointerMoved);
        AssociatedObject.RemoveHandler(InputElement.PointerReleasedEvent, OnPointerReleased);
        AssociatedObject.RemoveHandler(DragDrop.DragOverEvent, OnDragOver);
        AssociatedObject.RemoveHandler(DragDrop.DropEvent, OnDrop);
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (AssociatedObject == null) return;
        if (!e.GetCurrentPoint(AssociatedObject).Properties.IsLeftButtonPressed) return;

        // Find the item container under the pointer
        var control = e.Source as Control;
        var container = FindContainer(control);

        if (container != null)
        {
            _draggedControl = container;
            _draggedItem = container.DataContext;
            _draggedIndex = GetIndexOfContainer(container);
            _dragStartEvent = e;
        }
    }

    private async void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_draggedItem == null || _draggedControl == null || _dragStartEvent == null || AssociatedObject == null) return;
        if (!e.GetCurrentPoint(AssociatedObject).Properties.IsLeftButtonPressed)
        {
            ResetDragState();
            return;
        }

        // Check if we've moved enough to start drag
        var point = e.GetPosition(AssociatedObject);
        if (point.X < 0 || point.Y < 0) return;

        var data = new DataTransfer();
        var item = new DataTransferItem();
        item.Set(ReorderItemFormat, _draggedItem);
        item.Set(ReorderIndexFormat, new ReorderIndex(_draggedIndex));
        data.Add(item);

        if (!string.IsNullOrEmpty(DragIndicatorClass))
        {
            _draggedControl.Classes.Add(DragIndicatorClass);
        }

        _ = await DragDrop.DoDragDropAsync(_dragStartEvent, data, DragDropEffects.Move);

        if (!string.IsNullOrEmpty(DragIndicatorClass))
        {
            _draggedControl?.Classes.Remove(DragIndicatorClass);
        }

        ResetDragState();
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        ResetDragState();
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        if (!e.DataTransfer.Contains(ReorderItemFormat))
        {
            e.DragEffects = DragDropEffects.None;
            return;
        }

        e.DragEffects = DragDropEffects.Move;

        // Highlight drop target
        var control = e.Source as Control;
        var container = FindContainer(control);
        if (container != null && !string.IsNullOrEmpty(DropTargetClass))
        {
            // Remove class from all other items
            ClearDropTargetClass();
            container.Classes.Add(DropTargetClass);
        }

        e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        ClearDropTargetClass();

        if (!e.DataTransfer.Contains(ReorderItemFormat) || !e.DataTransfer.Contains(ReorderIndexFormat)) return;

        var reorderIndex = e.DataTransfer.TryGetValue(ReorderIndexFormat);
        if (reorderIndex == null) return;

        var fromIndex = reorderIndex.Value;

        // Find drop target index
        var control = e.Source as Control;
        var container = FindContainer(control);
        if (container == null) return;

        var toIndex = GetIndexOfContainer(container);
        if (toIndex < 0 || fromIndex == toIndex) return;

        // Execute reorder command
        var param = (fromIndex, toIndex);
        if (ReorderCommand?.CanExecute(param) == true)
        {
            ReorderCommand.Execute(param);
        }

        e.Handled = true;
    }

    private Control? FindContainer(Control? control)
    {
        while (control != null)
        {
            if (control is ListBoxItem || control.Parent == AssociatedObject)
                return control;
            control = control.Parent as Control;
        }
        return null;
    }

    private int GetIndexOfContainer(Control container)
    {
        if (AssociatedObject?.ItemsSource is IList list)
        {
            return list.IndexOf(container.DataContext);
        }
        return -1;
    }

    private void ClearDropTargetClass()
    {
        if (string.IsNullOrEmpty(DropTargetClass) || AssociatedObject == null) return;

        foreach (var item in AssociatedObject.GetVisualDescendants())
        {
            if (item is Control c)
            {
                c.Classes.Remove(DropTargetClass);
            }
        }
    }

    private void ResetDragState()
    {
        _draggedItem = null;
        _draggedIndex = -1;
        _draggedControl = null;
        _dragStartEvent = null;
    }
}
