namespace Prima.Workbench.Hosting
{
    using System;
    using System.IO;
    using Microsoft.Extensions.DependencyInjection;
    using Prima.Workbench.Data;
    using Prima.Workbench.Services;
    using Prima.Workbench.Utilities;
    using Prima.Workbench.ViewModels;

    /// <summary>
    /// Startup steps the desktop app and the terminal app have in common.
    /// </summary>
    public static class WorkbenchHost
    {
        private const int _BackupsToKeep = 7;

        /// <summary>
        /// The folder both apps keep their data in, unless told otherwise.
        /// </summary>
        public static string DefaultDataPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Prima"); }
        }

        /// <summary>
        /// Registers the data access, services and view models. The caller adds its own <see cref="IDialogService"/>,
        /// and optionally <see cref="IUiDispatcher"/>, <see cref="IClipboardService"/> and <see cref="IAppearanceService"/>.
        /// </summary>
        /// <param name="services">The service collection.</param>
        /// <param name="dataPath">The data folder. It is created when missing.</param>
        /// <returns>The same service collection.</returns>
        public static IServiceCollection AddWorkbench(this IServiceCollection services, string dataPath)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentException.ThrowIfNullOrEmpty(dataPath);

            AppLog.Detail($"App data path: {dataPath}");
            Directory.CreateDirectory(dataPath);
            string dbPath = Path.Combine(dataPath, "prima.db");
            services.AddSingleton<IPrimaDatabase>(_ => PrimaDatabase.InitializeAsync(dbPath).GetAwaiter().GetResult());

            services.AddSingleton<ISettingsRepository, SettingsRepository>();
            services.AddSingleton<IModelRepository, ModelRepository>();
            services.AddSingleton<IDatasetRepository, DatasetRepository>();
            services.AddSingleton<ITrainingRunRepository, TrainingRunRepository>();
            services.AddSingleton<IConversionJobRepository, ConversionJobRepository>();
            services.AddSingleton<IThermalEventRepository, ThermalEventRepository>();
            services.AddSingleton<IDatabaseMigrationService, DatabaseMigrationService>();

            services.AddSingleton<INavigationService, NavigationService>();
            services.AddSingleton<INotificationService, NotificationService>();
            services.AddSingleton<IGpuMonitorService, GpuMonitorService>();
            services.AddSingleton<IBackgroundTaskService, BackgroundTaskService>();
            services.AddSingleton<ITrainingService, TrainingService>();
            services.AddSingleton<IInferenceService, InferenceService>();
            services.AddSingleton<IConversionService, ConversionService>();

            services.AddSingleton<ShellViewModel>();
            services.AddTransient<HomeViewModel>();
            services.AddTransient<TrainingViewModel>();
            services.AddTransient<FineTuningViewModel>();
            services.AddTransient<InferenceViewModel>();
            services.AddTransient<ModelLibraryViewModel>();
            services.AddTransient<DataLibraryViewModel>();
            services.AddTransient<ConversionViewModel>();
            services.AddTransient<SettingsViewModel>();
            services.AddTransient<GpuMonitorViewModel>();
            services.AddTransient<ToolsViewModel>();
            return services;
        }

        /// <summary>
        /// Migrates the data folder when it was written by an older version. Problems are logged, not thrown.
        /// </summary>
        /// <param name="services">The service provider.</param>
        public static void Migrate(IServiceProvider services)
        {
            ArgumentNullException.ThrowIfNull(services);
            try
            {
                IDatabaseMigrationService migrationService = services.GetRequiredService<IDatabaseMigrationService>();
                if (!migrationService.IsMigrationNeededAsync().GetAwaiter().GetResult())
                {
                    return;
                }

                MigrationResult result = migrationService.MigrateAsync().GetAwaiter().GetResult();
                if (result.Success)
                {
                    AppLog.Detail($"Migrated from {result.FromVersion} to {result.ToVersion}");
                }
                else
                {
                    AppLog.Problem($"Migration failed: {result.ErrorMessage}");
                }
            }
            catch (Exception ex)
            {
                AppLog.Problem("Migration check failed", ex);
            }
        }

        /// <summary>
        /// Backs up the data folder and removes old backups. Problems are logged, not thrown.
        /// </summary>
        /// <param name="services">The service provider.</param>
        public static void CreateStartupBackup(IServiceProvider services)
        {
            ArgumentNullException.ThrowIfNull(services);
            try
            {
                IDatabaseMigrationService migrationService = services.GetRequiredService<IDatabaseMigrationService>();
                string? backupPath = migrationService.CreateBackupAsync().GetAwaiter().GetResult();
                if (backupPath != null)
                {
                    AppLog.Detail($"Created backup at: {backupPath}");
                }

                migrationService.CleanupBackupsAsync(_BackupsToKeep).GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                AppLog.Problem("Backup creation failed", ex);
            }
        }
    }
}
