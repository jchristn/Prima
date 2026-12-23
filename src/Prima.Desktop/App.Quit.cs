namespace Prima.Desktop
{
    using System;
    using System.ComponentModel;
    using System.Threading.Tasks;
    using Avalonia.Controls;
    using Avalonia.Controls.ApplicationLifetimes;
    using Microsoft.Extensions.DependencyInjection;
    using Prima.Desktop.Utilities;
    using Prima.Workbench.Hosting;
    using Prima.Workbench.Services;
    using Prima.Workbench.Utilities;

    /// <summary>
    /// Quitting while a model trains: Prima asks first, then stops the training, which saves a checkpoint, and waits
    /// for it before the app ends. Ending while training still runs would lose the progress, and on macOS and Linux
    /// crashes the app, because libtorch shuts down while the training thread still uses it.
    /// </summary>
    public partial class App
    {
        private static readonly TimeSpan _StopLimit = TimeSpan.FromSeconds(30);
        private static bool _QuitConfirmed;
        private static bool _QuitAsking;

        /// <summary>
        /// Stops any work still running once the window loop has ended, so the process does not end under it.
        /// Program.Main calls this after the app closes.
        /// </summary>
        public static void StopWorkBeforeExit()
        {
            if (Services == null) return;
            bool stopped = WorkbenchHost.StopWorkAsync(Services, _StopLimit).GetAwaiter().GetResult();
            if (!stopped)
            {
                AppLog.Detail("Work was still running when Prima closed; ending without libtorch's shutdown.");
                NativeExit.WithoutCleanup(0);
            }
        }

        private void GuardQuit(IClassicDesktopStyleApplicationLifetime desktop, Window mainWindow)
        {
            // Cmd+Q, Quit in the app or Dock menu, and signing out.
            desktop.ShutdownRequested += (sender, e) => Hold(e, () => desktop.Shutdown());

            // Closing the main window ends the app.
            mainWindow.Closing += (sender, e) => Hold(e, () => mainWindow.Close());
        }

        private static void Hold(CancelEventArgs e, Action quit)
        {
            if (_QuitConfirmed || Services == null || !WorkbenchHost.IsWorking(Services)) return;
            e.Cancel = true;
            _ = ConfirmQuitAsync(quit);
        }

        private static async Task ConfirmQuitAsync(Action quit)
        {
            if (_QuitAsking) return;
            _QuitAsking = true;
            try
            {
                bool training = Services.GetRequiredService<ITrainingService>().IsTraining;
                string message = training
                    ? "A model is being trained. Prima stops it and saves a checkpoint first, so you can continue later by starting it again with the same settings and data."
                    : "A conversion or text generation is running. It will be stopped.";
                bool quitNow = await Services.GetRequiredService<IDialogService>().ShowWarningConfirmAsync("Quit Prima?", message);
                if (!quitNow) return;

                _QuitConfirmed = true;
                await WorkbenchHost.StopWorkAsync(Services, _StopLimit);
                quit();
            }
            finally
            {
                _QuitAsking = false;
            }
        }
    }
}
