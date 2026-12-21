using CommunityToolkit.Mvvm.ComponentModel;
using System;

namespace Prima.Workbench.ViewModels;

/// <summary>
/// Base class for all ViewModels in the application.
/// Uses CommunityToolkit.Mvvm for MVVM infrastructure.
/// </summary>
public abstract partial class ViewModelBase : ObservableObject, IDisposable
{
    private bool _disposed;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string? _errorMessage;

    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);

    protected void ClearError() => ErrorMessage = null;

    protected void SetError(string message) => ErrorMessage = message;

    protected void SetError(Exception ex) => ErrorMessage = ex.Message;

    public virtual void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        OnDispose();
        GC.SuppressFinalize(this);
    }

    protected virtual void OnDispose() { }
}
