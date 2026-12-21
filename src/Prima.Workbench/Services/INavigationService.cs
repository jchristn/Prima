using Prima.Workbench.ViewModels;
using System;

namespace Prima.Workbench.Services;

/// <summary>
/// Service for navigating between workspaces.
/// </summary>
public interface INavigationService
{
    /// <summary>
    /// The currently active workspace.
    /// </summary>
    WorkspaceViewModel? CurrentWorkspace { get; }

    /// <summary>
    /// Event raised when navigation occurs.
    /// </summary>
    event Action<WorkspaceViewModel?>? NavigationChanged;

    /// <summary>
    /// Navigate to a workspace by its navigation key.
    /// </summary>
    void NavigateTo(string navigationKey);

    /// <summary>
    /// Navigate to a specific workspace instance.
    /// </summary>
    void NavigateTo(WorkspaceViewModel workspace);

    /// <summary>
    /// Register a workspace for navigation.
    /// </summary>
    void RegisterWorkspace(WorkspaceViewModel workspace);

    /// <summary>
    /// Go back to the previous workspace if available.
    /// </summary>
    bool GoBack();

    /// <summary>
    /// Check if back navigation is available.
    /// </summary>
    bool CanGoBack { get; }
}
