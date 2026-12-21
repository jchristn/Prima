using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Prima.Desktop.Data;
using Prima.Desktop.Services;
using Prima.Desktop.Utilities;
using Prima.Desktop.ViewModels;
using Prima.Desktop.Views;
using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace Prima.Desktop;

public partial class App : Application
{
    private static readonly TimeSpan MinimumSplashTime = TimeSpan.FromSeconds(2);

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

    private static readonly System.Collections.Generic.Dictionary<string, (string Base, string DarkText, string LightSubtle, string DarkSubtle)> AccentPalettes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Blue"] = ("#0F6CBD", "#6CB4F2", "#E8F1FB", "#1E3448"),
        ["Green"] = ("#107C41", "#6CCB8F", "#E6F4EC", "#1B3326"),
        ["Purple"] = ("#6B3FA0", "#B79AF0", "#F0EAF8", "#2E2440"),
        ["Orange"] = ("#B85A00", "#F5A55A", "#FCEFE3", "#3A2A1A"),
        ["Red"] = ("#C42B1C", "#FF8F84", "#FBEAE8", "#3D1F1D"),
    };

    /// <summary>
    /// Applies one of the named accent colors (Blue, Green, Purple, Orange, Red) to the
    /// app's brand brushes and to FluentTheme's SystemAccentColor family.
    /// </summary>
    public void SetAccentColor(string? accent)
    {
        if (string.IsNullOrEmpty(accent) || !AccentPalettes.TryGetValue(accent, out var palette))
        {
            palette = AccentPalettes["Blue"];
        }

        var baseColor = Color.Parse(palette.Base);
        var resources = Resources;

        resources["SystemAccentColor"] = baseColor;
        resources["SystemAccentColorDark1"] = Shade(baseColor, -0.15);
        resources["SystemAccentColorDark2"] = Shade(baseColor, -0.30);
        resources["SystemAccentColorDark3"] = Shade(baseColor, -0.45);
        resources["SystemAccentColorLight1"] = Shade(baseColor, 0.15);
        resources["SystemAccentColorLight2"] = Shade(baseColor, 0.35);
        resources["SystemAccentColorLight3"] = Shade(baseColor, 0.55);

        resources["PrimaryColor"] = baseColor;
        resources["PrimaryBrush"] = new SolidColorBrush(baseColor);
        resources["AccentBrush"] = new SolidColorBrush(baseColor);
        resources["InfoBrush"] = new SolidColorBrush(baseColor);
        resources["PrimaryDarkBrush"] = new SolidColorBrush(Shade(baseColor, -0.15));
        resources["PrimaryLightBrush"] = new SolidColorBrush(Shade(baseColor, 0.15));

        SetThemeResource(ThemeVariant.Light, "AccentTextBrush", baseColor);
        SetThemeResource(ThemeVariant.Light, "AccentSubtleBrush", Color.Parse(palette.LightSubtle));
        SetThemeResource(ThemeVariant.Light, "NavRailSelectedBrush", Color.Parse(palette.LightSubtle));
        SetThemeResource(ThemeVariant.Dark, "AccentTextBrush", Color.Parse(palette.DarkText));
        SetThemeResource(ThemeVariant.Dark, "AccentSubtleBrush", Color.Parse(palette.DarkSubtle));
        SetThemeResource(ThemeVariant.Dark, "NavRailSelectedBrush", Color.Parse(palette.DarkSubtle));
    }

    private Style? _fontSizeStyle;

    /// <summary>
    /// Applies the base text size ("Small", "Medium", "Large") to every window and Fluent control.
    /// </summary>
    public void SetFontSize(string? size)
    {
        double value = size switch
        {
            "Small" => 13,
            "Large" => 16,
            _ => 14
        };

        Resources["ControlContentThemeFontSize"] = value;

        if (_fontSizeStyle != null)
        {
            Styles.Remove(_fontSizeStyle);
        }

        _fontSizeStyle = new Style(x => x.OfType<Window>())
        {
            Setters = { new Setter(TemplatedControl.FontSizeProperty, value) }
        };
        Styles.Add(_fontSizeStyle);
    }

    private void SetThemeResource(ThemeVariant variant, string key, Color color)
    {
        if (!Resources.ThemeDictionaries.TryGetValue(variant, out var provider) || provider is not ResourceDictionary dictionary)
        {
            dictionary = new ResourceDictionary();
            Resources.ThemeDictionaries[variant] = dictionary;
        }

        dictionary[key] = new SolidColorBrush(color);
    }

    private static Color Shade(Color color, double amount)
    {
        static byte Mix(byte channel, double amt) => amt >= 0
            ? (byte)Math.Round(channel + (255 - channel) * amt)
            : (byte)Math.Round(channel * (1 + amt));

        return Color.FromArgb(color.A, Mix(color.R, amount), Mix(color.G, amount), Mix(color.B, amount));
    }

    public override async void OnFrameworkInitializationCompleted()
    {
        try
        {
            PerformanceMonitor.MarkStartupBegin();
            AppLog.Detail("OnFrameworkInitializationCompleted starting...");

            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                AppLog.Detail("Desktop lifetime detected");

                // Show splash screen
                var splash = new SplashScreen();
                splash.Show();
                var splashShown = Stopwatch.StartNew();
                ApplyDockIcon();

                // Initialize in background
                await Task.Run(() =>
                {
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => splash.UpdateMessage("Loading services..."));

                    // Configure services
                    var services = new ServiceCollection();
                    ConfigureServices(services);
                    Services = services.BuildServiceProvider();
                    AppLog.Detail("Services configured");

                    Avalonia.Threading.Dispatcher.UIThread.Post(() => splash.UpdateMessage("Checking database..."));

                    // Run database migrations
                    PerformMigrations();
                    AppLog.Detail("Migrations complete");

                    Avalonia.Threading.Dispatcher.UIThread.Post(() => splash.UpdateMessage("Creating backup..."));

                    // Create startup backup
                    CreateStartupBackup();
                    AppLog.Detail("Startup backup complete");

                    Avalonia.Threading.Dispatcher.UIThread.Post(() => splash.UpdateMessage("Applying settings..."));

                    // Apply saved theme (must be done on UI thread)
                    Avalonia.Threading.Dispatcher.UIThread.Invoke(() => ApplyStartupTheme());
                    AppLog.Detail("Theme applied");

                    // Loading the native engine can take seconds; done here, the splash screen stays responsive
                    Avalonia.Threading.Dispatcher.UIThread.Post(() => splash.UpdateMessage("Checking your hardware..."));
                    AppLog.Detail($"Apple Metal available: {Prima.Core.RngUtilities.IsMpsAvailable}");
                });

                splash.UpdateMessage("Starting application...");

                AppLog.Detail("Creating MainWindow...");
                var mainWindow = new MainWindow
                {
                    DataContext = Services.GetRequiredService<MainWindowViewModel>(),
                };
                AppLog.Detail("MainWindow created");

                // Restore window position and size
                RestoreWindowState(mainWindow);
                AppLog.Detail("Window state restored");

                // Keep the splash up long enough to read
                var remaining = MinimumSplashTime - splashShown.Elapsed;
                if (remaining > TimeSpan.Zero)
                {
                    await Task.Delay(remaining);
                }

                desktop.MainWindow = mainWindow;
                mainWindow.Show();
                AppLog.Detail("MainWindow shown");

                // Close splash screen
                splash.Close();
                AppLog.Detail("Splash screen closed");

                // Mark startup complete and log timing
                PerformanceMonitor.MarkStartupComplete();
            }

            base.OnFrameworkInitializationCompleted();
            AppLog.Detail("OnFrameworkInitializationCompleted done");
        }
        catch (Exception ex)
        {
            AppLog.Detail($"Startup failed: {ex}"); // Reported by Program.Main
            throw;
        }
    }

    private static void ApplyDockIcon()
    {
        if (OperatingSystem.IsMacOS())
        {
            using var png = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Prima.Desktop/Assets/prima-dock.png"));
            AppLog.Detail($"Dock icon applied: {MacDockIcon.TryApply(png)}");
        }
    }

    private void PerformMigrations()
    {
        try
        {
            var migrationService = Services.GetRequiredService<IDatabaseMigrationService>();
            if (migrationService.IsMigrationNeededAsync().GetAwaiter().GetResult())
            {
                AppLog.Detail("Migration needed, running migrations...");
                var result = migrationService.MigrateAsync().GetAwaiter().GetResult();
                if (result.Success)
                {
                    AppLog.Detail($"Migrated from {result.FromVersion} to {result.ToVersion}");
                }
                else
                {
                    AppLog.Problem($"Migration failed: {result.ErrorMessage}");
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Problem("Migration check failed", ex);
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
                AppLog.Detail($"Created backup at: {backupPath}");
            }
            // Clean up old backups (keep last 7)
            migrationService.CleanupBackupsAsync(7).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            AppLog.Problem("Backup creation failed", ex);
        }
    }

    private void ApplyStartupTheme()
    {
        try
        {
            AppLog.Detail("ApplyStartupTheme: Getting settings repo...");
            var settingsRepo = Services.GetRequiredService<ISettingsRepository>();
            AppLog.Detail("ApplyStartupTheme: Loading settings...");
            var settings = settingsRepo.LoadAsync().GetAwaiter().GetResult();
            AppLog.Detail($"ApplyStartupTheme: Setting theme to {settings.Theme}...");
            SetTheme(settings.Theme);
            SetAccentColor(settings.AccentColor);
            SetFontSize(settings.FontSize);
            AppLog.Detail("ApplyStartupTheme: Done");
        }
        catch (Exception ex)
        {
            AppLog.Problem("Could not apply the saved theme", ex);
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
                    AppLog.Detail($"Saved position ({settings.WindowX}, {settings.WindowY}) is off-screen, using default");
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
        AppLog.Detail("ConfigureServices starting...");

        // Get application data path
        var appDataPath = GetAppDataPath();
        AppLog.Detail($"App data path: {appDataPath}");
        Directory.CreateDirectory(appDataPath);

        // Database
        var dbPath = Path.Combine(appDataPath, "prima.db");
        AppLog.Detail($"Database path: {dbPath}");
        AppLog.Detail("Initializing database...");
        services.AddSingleton<IPrimaDatabase>(sp =>
        {
            AppLog.Detail("IPrimaDatabase factory called");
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

}
