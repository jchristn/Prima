using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Prima.Workbench.Data;
using Prima.Workbench.Hosting;
using Prima.Workbench.Models;
using Prima.Desktop.Services;
using Prima.Workbench.Services;
using Prima.Desktop.Utilities;
using Prima.Workbench.Utilities;
using Prima.Workbench.ViewModels;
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

    private AppMenu? _Menu;

    public override void Initialize()
    {
        Instance = this;
        AvaloniaXamlLoader.Load(this);

        // The macOS application menu must be in place before the first window opens.
        if (OperatingSystem.IsMacOS())
        {
            _Menu = new AppMenu(this);
            NativeMenu.SetMenu(this, _Menu.BuildApplicationMenu());
        }
    }

    /// <summary>
    /// Gives a window the menu bar (File, Edit, View, Window, Help), which macOS shows while the window is in front.
    /// </summary>
    /// <param name="window">The window.</param>
    public void AttachMenu(Window window)
    {
        if (_Menu != null && NativeMenu.GetMenu(window) == null)
        {
            NativeMenu.SetMenu(window, _Menu.BuildWindowMenu(window));
        }
    }

    /// <summary>
    /// Resource keys a palette theme sets. They live in the app's own theme dictionaries, in front of
    /// Styles/Colors.axaml, so removing them brings the stock Light and Dark colors back.
    /// </summary>
    private static readonly string[] PaletteKeys =
    {
        "BrandBrush", "PageBackgroundBrush", "WindowBackgroundBrush", "CardBackgroundBrush", "CardBorderBrush", "BorderBrush",
        "DividerBrush", "SurfaceSubtleBrush", "SurfaceHoverBrush", "NavRailBackgroundBrush", "NavRailHoverBrush", "ChromeBorderBrush",
        "TextPrimaryBrush", "TextSecondaryBrush", "TextTertiaryBrush", "TextDisabledBrush", "NeutralSubtleBrush",
        "ButtonBackground", "ButtonBackgroundPointerOver", "ButtonBackgroundPressed", "ButtonBackgroundDisabled",
        "ButtonBorderBrush", "ButtonBorderBrushPointerOver", "ButtonBorderBrushPressed", "ButtonBorderBrushDisabled",
        "ButtonForeground", "ButtonForegroundPointerOver", "ButtonForegroundPressed",
        "TextControlBackgroundFocused", "ComboBoxDropDownBackground", "FlyoutPresenterBackground", "MenuFlyoutPresenterBackground",
        "SystemControlBackgroundChromeMediumLowBrush"
    };

    private ThemePalette? _ActivePalette;
    private string _AccentName = "Blue";

    /// <summary>
    /// Sets the theme: "Default" (system), "Light", "Dark", or a palette name from <see cref="ThemePalettes"/>.
    /// </summary>
    /// <param name="theme">The theme name.</param>
    public void SetTheme(string theme)
    {
        ThemePalette? palette = ThemePalettes.Find(theme);
        ClearPalette();
        _ActivePalette = palette;
        if (palette != null)
        {
            ApplyPalette(palette);
            RequestedThemeVariant = palette.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;
        }
        else
        {
            RequestedThemeVariant = theme switch
            {
                "Light" => ThemeVariant.Light,
                "Dark" => ThemeVariant.Dark,
                _ => ThemeVariant.Default
            };
        }

        SetAccentColor(_AccentName);
        _Menu?.ShowTheme(theme);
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
    /// app's brand brushes and to FluentTheme's SystemAccentColor family. While a palette theme
    /// is in use, its own accent wins; the name is kept for when a basic theme is chosen again.
    /// </summary>
    public void SetAccentColor(string? accent)
    {
        _AccentName = string.IsNullOrEmpty(accent) ? "Blue" : accent;
        if (_ActivePalette != null)
        {
            ThemePalette palette = _ActivePalette;
            Color text = ToColor(palette.AccentText);
            Color subtle = ToColor(ThemePalette.Mix(palette.Surface, palette.AccentText, palette.IsDark ? 0.18 : 0.12));
            ApplyAccent(ToColor(palette.AccentFill), text, text, subtle, subtle);
            return;
        }

        if (!AccentPalettes.TryGetValue(_AccentName, out (string Base, string DarkText, string LightSubtle, string DarkSubtle) named))
        {
            named = AccentPalettes["Blue"];
        }

        Color baseColor = Color.Parse(named.Base);
        ApplyAccent(baseColor, baseColor, Color.Parse(named.DarkText), Color.Parse(named.LightSubtle), Color.Parse(named.DarkSubtle));
    }

    private void ApplyAccent(Color baseColor, Color lightText, Color darkText, Color lightSubtle, Color darkSubtle)
    {
        IResourceDictionary resources = Resources;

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

        SetThemeResource(ThemeVariant.Light, "AccentTextBrush", lightText);
        SetThemeResource(ThemeVariant.Light, "AccentSubtleBrush", lightSubtle);
        SetThemeResource(ThemeVariant.Light, "NavRailSelectedBrush", lightSubtle);
        SetThemeResource(ThemeVariant.Dark, "AccentTextBrush", darkText);
        SetThemeResource(ThemeVariant.Dark, "AccentSubtleBrush", darkSubtle);
        SetThemeResource(ThemeVariant.Dark, "NavRailSelectedBrush", darkSubtle);
    }

    private void ApplyPalette(ThemePalette palette)
    {
        ThemeVariant variant = palette.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;
        int button = palette.IsDark ? palette.SurfaceAlt : palette.Surface;
        int field = palette.IsDark ? ThemePalette.Mix(palette.Background, palette.Surface, 0.5) : palette.Surface;
        void Set(string key, int color) => SetThemeResource(variant, key, ToColor(color));

        Set("BrandBrush", palette.IsDark ? palette.Text : palette.AccentText);
        Set("PageBackgroundBrush", palette.Background);
        Set("WindowBackgroundBrush", palette.Background);
        Set("CardBackgroundBrush", palette.Surface);
        Set("CardBorderBrush", palette.Border);
        Set("BorderBrush", palette.Border);
        Set("ChromeBorderBrush", palette.Border);
        Set("DividerBrush", ThemePalette.Mix(palette.Border, palette.Surface, 0.4));
        Set("SurfaceSubtleBrush", palette.IsDark ? ThemePalette.Mix(palette.Background, palette.Surface, 0.5) : palette.Background);
        Set("SurfaceHoverBrush", palette.SurfaceAlt);
        Set("NavRailBackgroundBrush", palette.Surface);
        Set("NavRailHoverBrush", palette.SurfaceAlt);
        Set("NeutralSubtleBrush", palette.SurfaceAlt);
        Set("TextPrimaryBrush", palette.Text);
        Set("TextSecondaryBrush", palette.MutedText);
        Set("TextTertiaryBrush", ThemePalette.Mix(palette.MutedText, palette.Surface, 0.2));
        Set("TextDisabledBrush", ThemePalette.Mix(palette.MutedText, palette.Surface, 0.45));
        Set("ButtonBackground", button);
        Set("ButtonBackgroundPointerOver", ThemePalette.Mix(button, palette.Text, 0.06));
        Set("ButtonBackgroundPressed", ThemePalette.Mix(button, palette.Text, 0.10));
        Set("ButtonBackgroundDisabled", ThemePalette.Mix(button, palette.Background, 0.5));
        Set("ButtonBorderBrush", palette.Border);
        Set("ButtonBorderBrushPointerOver", ThemePalette.Mix(palette.Border, palette.Text, 0.15));
        Set("ButtonBorderBrushPressed", ThemePalette.Mix(palette.Border, palette.Text, 0.15));
        Set("ButtonBorderBrushDisabled", palette.Border);
        Set("ButtonForeground", palette.Text);
        Set("ButtonForegroundPointerOver", palette.Text);
        Set("ButtonForegroundPressed", palette.Text);
        Set("TextControlBackgroundFocused", field);
        Set("ComboBoxDropDownBackground", palette.Surface);
        Set("FlyoutPresenterBackground", palette.Surface);
        Set("MenuFlyoutPresenterBackground", palette.Surface);
        Set("SystemControlBackgroundChromeMediumLowBrush", palette.Surface);
    }

    private void ClearPalette()
    {
        foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            if (Resources.ThemeDictionaries.TryGetValue(variant, out IThemeVariantProvider? provider) && provider is ResourceDictionary dictionary)
            {
                foreach (string key in PaletteKeys)
                {
                    dictionary.Remove(key);
                }
            }
        }
    }

    private static Color ToColor(int rgb)
    {
        return Color.FromRgb((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));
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
                    WorkbenchHost.Migrate(Services);
                    AppLog.Detail("Migrations complete");

                    Avalonia.Threading.Dispatcher.UIThread.Post(() => splash.UpdateMessage("Creating backup..."));

                    // Create startup backup
                    WorkbenchHost.CreateStartupBackup(Services);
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

                AttachMenu(mainWindow);
                GuardQuit(desktop, mainWindow);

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
        services.AddWorkbench(WorkbenchHost.DefaultDataPath);
        services.AddSingleton<IUiDispatcher, AvaloniaUiDispatcher>();
        services.AddSingleton<IClipboardService, AvaloniaClipboardService>();
        services.AddSingleton<IAppearanceService, DesktopAppearanceService>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<IKeyboardShortcutService, KeyboardShortcutService>();
        services.AddSingleton<MainWindowViewModel>();
    }
}
