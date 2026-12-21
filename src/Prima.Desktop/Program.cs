using Avalonia;
using Prima.Desktop.Utilities;
using Prima.Workbench.Utilities;
using System;
using System.Linq;

namespace Prima.Desktop;

sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        AppLog.Verbose = args.Contains("--verbose");
        if (!AppLog.Verbose)
        {
            Console.WriteLine("Starting Prima Desktop...");
        }

        try
        {
            BuildAvaloniaApp()
                .StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            // Log fatal errors
            Console.Error.WriteLine($"Fatal error: {ex}");
            throw;
        }
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
