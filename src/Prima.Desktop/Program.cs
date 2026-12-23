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
        // Before anything touches libtorch: use the NVIDIA GPU support pack when it is installed.
        Prima.Core.Gpu.GpuSupport.Activate();
        AppLog.Verbose = args.Contains("--verbose");
        if (!AppLog.Verbose)
        {
            Console.WriteLine("Starting Prima Desktop...");
        }

        try
        {
            BuildAvaloniaApp()
                .StartWithClassicDesktopLifetime(args);

            // Normally nothing runs any more here. If something does, stop it before the process ends under it.
            App.StopWorkBeforeExit();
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
