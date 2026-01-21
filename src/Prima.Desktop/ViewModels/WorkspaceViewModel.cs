using CommunityToolkit.Mvvm.ComponentModel;
using Material.Icons;

namespace Prima.Desktop.ViewModels;

/// <summary>
/// Base class for workspace ViewModels that appear in the main content area.
/// Provides common properties for navigation and display.
/// </summary>
public abstract partial class WorkspaceViewModel : ViewModelBase
{
    /// <summary>
    /// Display title for the workspace shown in the header.
    /// </summary>
    public abstract string Title { get; }

    /// <summary>
    /// Icon to display in the navigation rail.
    /// </summary>
    public abstract MaterialIconKind Icon { get; }

    /// <summary>
    /// Unique key for the workspace used in navigation.
    /// </summary>
    public abstract string NavigationKey { get; }

    /// <summary>
    /// Whether this workspace can be closed/navigated away from.
    /// Default is true.
    /// </summary>
    public virtual bool CanClose => true;

    /// <summary>
    /// Called when the workspace is navigated to.
    /// </summary>
    public virtual void OnNavigatedTo() { }

    /// <summary>
    /// Called when the workspace is navigated away from.
    /// </summary>
    public virtual void OnNavigatedFrom() { }
}
