using Prima.Workbench.ViewModels;
using System;
using System.Collections.Generic;

namespace Prima.Workbench.Services;

public class NavigationService : INavigationService
{
    private readonly Dictionary<string, WorkspaceViewModel> _workspaces = new();
    private readonly Stack<WorkspaceViewModel> _history = new();
    private WorkspaceViewModel? _currentWorkspace;

    public WorkspaceViewModel? CurrentWorkspace => _currentWorkspace;

    public event Action<WorkspaceViewModel?>? NavigationChanged;

    public bool CanGoBack => _history.Count > 0;

    public void RegisterWorkspace(WorkspaceViewModel workspace)
    {
        _workspaces[workspace.NavigationKey] = workspace;
    }

    public void NavigateTo(string navigationKey)
    {
        if (_workspaces.TryGetValue(navigationKey, out var workspace))
        {
            NavigateTo(workspace);
        }
    }

    public void NavigateTo(WorkspaceViewModel workspace)
    {
        if (_currentWorkspace == workspace) return;

        _currentWorkspace?.OnNavigatedFrom();

        if (_currentWorkspace != null)
        {
            _history.Push(_currentWorkspace);
        }

        _currentWorkspace = workspace;
        _currentWorkspace.OnNavigatedTo();

        NavigationChanged?.Invoke(_currentWorkspace);
    }

    public bool GoBack()
    {
        if (!CanGoBack) return false;

        _currentWorkspace?.OnNavigatedFrom();
        _currentWorkspace = _history.Pop();
        _currentWorkspace.OnNavigatedTo();

        NavigationChanged?.Invoke(_currentWorkspace);
        return true;
    }
}
