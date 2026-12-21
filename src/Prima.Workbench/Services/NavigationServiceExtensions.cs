namespace Prima.Workbench.Services;

/// <summary>
/// Navigation helpers.
/// </summary>
public static class NavigationServiceExtensions
{
    /// <summary>
    /// Navigates to a workspace and hands it an item to work on (see <see cref="ViewModels.WorkspaceViewModel.ApplyNavigationParameter"/>).
    /// </summary>
    /// <param name="navigationService">The navigation service.</param>
    /// <param name="navigationKey">The workspace key, for example "inference".</param>
    /// <param name="parameter">The item to pass, for example a model or dataset.</param>
    public static void NavigateTo(this INavigationService navigationService, string navigationKey, object? parameter)
    {
        navigationService.NavigateTo(navigationKey);

        if (parameter != null &&
            navigationService.CurrentWorkspace is { } workspace &&
            workspace.NavigationKey == navigationKey)
        {
            workspace.ApplyNavigationParameter(parameter);
        }
    }
}
