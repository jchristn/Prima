using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data.Core.Plugins;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Prima.Desktop.Data;
using Prima.Desktop.Services;
using Prima.Desktop.Utilities;
using Prima.Desktop.ViewModels;
using Prima.Desktop.Views;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Prima.Desktop;

public partial class App : Application
{
    public static IServiceProvider Services { get; private set; } = null!;
    public static App? Instance { get; private set; }

    public override void Initialize()
    {
        Instance = this;
        AvaloniaXamlLoader.Load(this);
    }

    /// <summary>
    /// Sets the application theme variant.
    /// </summary>
    /// <param name="theme">Theme name: "Light", "Dark", or "Default" (system)</param>
    public void SetTheme(string theme)
    {
        RequestedThemeVariant = theme switch
        {
            "Light" => ThemeVariant.Light,
            "Dark" => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };
    }

    public override async void OnFrameworkInitializationCompleted()
    {
        try
        {
            PerformanceMonitor.MarkStartupBegin();
            Console.WriteLine("[Prima] OnFrameworkInitializationCompleted starting...");

            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                Console.WriteLine("[Prima] Desktop lifetime detected");

                // Show splash screen
                var splash = new SplashScreen();
                splash.Show();

                // Initialize in background
                await Task.Run(() =>
                {
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => splash.UpdateMessage("Loading services..."));

                    // Configure services
                    var services = new ServiceCollection();
                    ConfigureServices(services);
                    Services = services.BuildServiceProvider();
                    Console.WriteLine("[Prima] Services configured");

                    Avalonia.Threading.Dispatcher.UIThread.Post(() => splash.UpdateMessage("Checking database..."));

                    // Run database migrations
                    PerformMigrations();
                    Console.WriteLine("[Prima] Migrations complete");

                    Avalonia.Threading.Dispatcher.UIThread.Post(() => splash.UpdateMessage("Creating backup..."));

                    // Create startup backup
                    CreateStartupBackup();
                    Console.WriteLine("[Prima] Startup backup complete");

                    Avalonia.Threading.Dispatcher.UIThread.Post(() => splash.UpdateMessage("Applying settings..."));

                    // Apply saved theme (must be done on UI thread)
                    Avalonia.Threading.Dispatcher.UIThread.Invoke(() => ApplyStartupTheme());
                    Console.WriteLine("[Prima] Theme applied");
                });

                // Avoid duplicate validations from both Avalonia and the CommunityToolkit.
                DisableAvaloniaDataAnnotationValidation();

                splash.UpdateMessage("Starting application...");

                // Brief delay to show final message
                await Task.Delay(300);

                Console.WriteLine("[Prima] Creating MainWindow...");
                var mainWindow = new MainWindow
                {
                    DataContext = Services.GetRequiredService<MainWindowViewModel>(),
                };
                Console.WriteLine("[Prima] MainWindow created");

                // Restore window position and size
                RestoreWindowState(mainWindow);
                Console.WriteLine("[Prima] Window state restored");

                desktop.MainWindow = mainWindow;
                mainWindow.Show();
                Console.WriteLine("[Prima] MainWindow shown");

                // Close splash screen
                splash.Close();
                Console.WriteLine("[Prima] Splash screen closed");

                // Mark startup complete and log timing
                PerformanceMonitor.MarkStartupComplete();
            }

            base.OnFrameworkInitializationCompleted();
            Console.WriteLine("[Prima] OnFrameworkInitializationCompleted done");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Prima] FATAL: {ex}");
            throw;
        }
    }

    private void PerformMigrations()
    {
        try
        {
            var migrationService = Services.GetRequiredService<IDatabaseMigrationService>();
            if (migrationService.IsMigrationNeededAsync().GetAwaiter().GetResult())
            {
                Console.WriteLine("[Prima] Migration needed, running migrations...");
                var result = migrationService.MigrateAsync().GetAwaiter().GetResult();
                if (result.Success)
                {
                    Console.WriteLine($"[Prima] Migrated from {result.FromVersion} to {result.ToVersion}");
                }
                else
                {
                    Console.WriteLine($"[Prima] Migration failed: {result.ErrorMessage}");
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Prima] Migration check failed: {ex}");
        }
    }

    private void CreateStartupBackup()
    {
        try
        {
            var migrationService = Services.GetRequiredService<IDatabaseMigrationService>();
            var backupPath = migrationService.CreateBackupAsync().GetAwaiter().GetResult();
            if (backupPath != null)
            {
                Console.WriteLine($"[Prima] Created backup at: {backupPath}");
            }
            // Clean up old backups (keep last 7)
            migrationService.CleanupBackupsAsync(7).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Prima] Backup creation failed: {ex}");
        }
    }

    private void ApplyStartupTheme()
    {
        try
        {
            Console.WriteLine("[Prima] ApplyStartupTheme: Getting settings repo...");
            var settingsRepo = Services.GetRequiredService<ISettingsRepository>();
            Console.WriteLine("[Prima] ApplyStartupTheme: Loading settings...");
            var settings = settingsRepo.LoadAsync().GetAwaiter().GetResult();
            Console.WriteLine($"[Prima] ApplyStartupTheme: Setting theme to {settings.Theme}...");
            SetTheme(settings.Theme);
            Console.WriteLine("[Prima] ApplyStartupTheme: Done");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Prima] ApplyStartupTheme failed: {ex}");
            // Use default theme if settings can't be loaded
            SetTheme("Default");
        }
    }

    private void RestoreWindowState(MainWindow window)
    {
        try
        {
            var settingsRepo = Services.GetRequiredService<ISettingsRepository>();
            var settings = settingsRepo.LoadAsync().GetAwaiter().GetResult();

            // Set window size
            if (settings.WindowWidth > 0 && settings.WindowHeight > 0)
            {
                window.Width = settings.WindowWidth;
                window.Height = settings.WindowHeight;
            }

            // Set window position (only if valid and on a visible screen)
            if (settings.WindowX >= 0 && settings.WindowY >= 0)
            {
                var savedPosition = new Avalonia.PixelPoint(settings.WindowX, settings.WindowY);
                var isOnScreen = false;

                // Check if the saved position is within any connected screen
                foreach (var screen in window.Screens.All)
                {
                    if (screen.Bounds.Contains(savedPosition))
                    {
                        isOnScreen = true;
                        break;
                    }
                }

                if (isOnScreen)
                {
                    window.Position = savedPosition;
                }
                else
                {
                    Console.WriteLine($"[Prima] Saved position ({settings.WindowX}, {settings.WindowY}) is off-screen, using default");
                }
            }

            // Set maximized state
            if (settings.WindowMaximized)
            {
                window.WindowState = Avalonia.Controls.WindowState.Maximized;
            }
        }
        catch
        {
            // Use defaults if settings can't be loaded
        }
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        Console.WriteLine("[Prima] ConfigureServices starting...");

        // Get application data path
        var appDataPath = GetAppDataPath();
        Console.WriteLine($"[Prima] App data path: {appDataPath}");
        Directory.CreateDirectory(appDataPath);

        // Database
        var dbPath = Path.Combine(appDataPath, "prima.db");
        Console.WriteLine($"[Prima] Database path: {dbPath}");
        Console.WriteLine("[Prima] Initializing database...");
        services.AddSingleton<IPrimaDatabase>(sp =>
        {
            Console.WriteLine("[Prima] IPrimaDatabase factory called");
            return PrimaDatabase.InitializeAsync(dbPath).GetAwaiter().GetResult();
        });

        // Repositories
        services.AddSingleton<ISettingsRepository, SettingsRepository>();
        services.AddSingleton<IModelRepository, ModelRepository>();
        services.AddSingleton<IDatasetRepository, DatasetRepository>();
        services.AddSingleton<ITrainingRunRepository, TrainingRunRepository>();
        services.AddSingleton<IConversionJobRepository, ConversionJobRepository>();
        services.AddSingleton<IThermalEventRepository, ThermalEventRepository>();

        // Migration service
        services.AddSingleton<IDatabaseMigrationService, DatabaseMigrationService>();

        // Services
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<INotificationService, NotificationService>();
        services.AddSingleton<IGpuMonitorService, GpuMonitorService>();
        services.AddSingleton<IBackgroundTaskService, BackgroundTaskService>();
        services.AddSingleton<ITrainingService, TrainingService>();
        services.AddSingleton<IInferenceService, InferenceService>();
        services.AddSingleton<IConversionService, ConversionService>();
        services.AddSingleton<IKeyboardShortcutService, KeyboardShortcutService>();

        // ViewModels
        services.AddSingleton<MainWindowViewModel>();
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
    }

    private static string GetAppDataPath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(appData, "Prima");
    }

    private void DisableAvaloniaDataAnnotationValidation()
    {
        var dataValidationPluginsToRemove =
            BindingPlugins.DataValidators.OfType<DataAnnotationsValidationPlugin>().ToArray();

        foreach (var plugin in dataValidationPluginsToRemove)
        {
            BindingPlugins.DataValidators.Remove(plugin);
        }
    }
}
