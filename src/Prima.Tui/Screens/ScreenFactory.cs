namespace Prima.Tui.Screens
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Microsoft.Extensions.DependencyInjection;
    using Prima.Tui.Pages;
    using Prima.Tui.Services;
    using Prima.Workbench.Data;
    using Prima.Workbench.ViewModels;

    /// <summary>
    /// Creates all screens.
    /// </summary>
    public static class ScreenFactory
    {
        /// <summary>
        /// Creates the screens for the view models of the window.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="shell">The window's view model, which holds the view models of the screens.</param>
        /// <param name="tools">The view model of the tools screen.</param>
        /// <param name="services">Supplies the library and the appearance service.</param>
        /// <returns>The screens.</returns>
        public static IReadOnlyList<Page> Create(UiContext ui, ShellViewModel shell, ToolsViewModel tools, IServiceProvider services)
        {
            ArgumentNullException.ThrowIfNull(ui);
            ArgumentNullException.ThrowIfNull(shell);
            ArgumentNullException.ThrowIfNull(tools);
            ArgumentNullException.ThrowIfNull(services);

            TWorkspace Find<TWorkspace>()
                where TWorkspace : WorkspaceViewModel
            {
                return shell.NavigationItems.Select(item => item.Workspace).OfType<TWorkspace>().First();
            }

            ModelLibraryViewModel models = Find<ModelLibraryViewModel>();
            DataLibraryViewModel data = Find<DataLibraryViewModel>();
            return new Page[]
            {
                new HomeScreen(ui, Find<HomeViewModel>(), models, data),
                new TrainingScreen(ui, Find<TrainingViewModel>()),
                new FineTuningScreen(ui, Find<FineTuningViewModel>()),
                new InferenceScreen(ui, Find<InferenceViewModel>(), services.GetRequiredService<IModelRepository>()),
                new ModelsScreen(ui, models),
                new DataScreen(ui, data),
                new ConversionScreen(ui, Find<ConversionViewModel>()),
                new MonitorScreen(ui, shell.GpuMonitor),
                new ToolsScreen(ui, tools),
                new SettingsScreen(ui, Find<SettingsViewModel>(), services.GetRequiredService<TuiAppearanceService>())
            };
        }
    }
}
