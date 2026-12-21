namespace Prima.Tui.Hosting
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Extensions.DependencyInjection;
    using Prima.Tui.Dialogs;
    using Prima.Tui.Pages;
    using Prima.Tui.Screens;
    using Prima.Tui.Services;
    using Prima.Tui.Shell;
    using Prima.Tui.Text;
    using Prima.Workbench.Data;
    using Prima.Workbench.Hosting;
    using Prima.Workbench.Models;
    using Prima.Workbench.Services;
    using Prima.Workbench.Utilities;
    using Prima.Workbench.ViewModels;
    using TUIKit.Hosting;
    using TUIKit.Input;
    using TUIKit.Terminal;

    /// <summary>
    /// Puts the app together on a terminal. Tests use it with a terminal that exists only in memory.
    /// </summary>
    public sealed class TuiHost : IDisposable
    {
        #region Public-Members

        /// <summary>
        /// How long the start screen stays at least.
        /// </summary>
        public static readonly TimeSpan SplashTime = TimeSpan.FromSeconds(2);

        /// <summary>
        /// The TUIKit application.
        /// </summary>
        public TuiApplication App { get; }

        /// <summary>
        /// The window.
        /// </summary>
        public ShellView Shell { get; }

        /// <summary>
        /// Theme, text and loop.
        /// </summary>
        public UiContext Ui { get; }

        /// <summary>
        /// Shows dialogs.
        /// </summary>
        public TuiDialogService Dialogs { get; }

        /// <summary>
        /// The services. Available once <see cref="LoadAsync"/> has finished.
        /// </summary>
        public IServiceProvider Services
        {
            get { return _Services ?? throw new InvalidOperationException("Prima is still loading."); }
        }

        /// <summary>
        /// What ended the app, or null.
        /// </summary>
        public Exception? Failure { get; private set; }

        /// <summary>
        /// Receives messages for troubleshooting. They go to logs/tui.log in the data folder.
        /// </summary>
        public TextWriter Log { get; }

        #endregion

        #region Private-Members

        private readonly TuiOptions _Options;
        private readonly string _DataPath;
        private readonly TuiAppearanceService _Appearance;
        private readonly LoopSynchronizationContext _Loop;
        private readonly ITerminalBackend _Backend;
        private readonly Stopwatch _Started = Stopwatch.StartNew();
        private ServiceProvider? _Services;
        private ShellViewModel? _ShellModel;
        private IUiTimer? _SplashTimer;
        private bool _Quitting;
        private bool _Stopping;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiHost"/> class.
        /// </summary>
        /// <param name="backend">The terminal.</param>
        /// <param name="options">How to start.</param>
        /// <param name="text">The text catalog.</param>
        public TuiHost(ITerminalBackend backend, TuiOptions options, Localizer text)
        {
            ArgumentNullException.ThrowIfNull(backend);
            ArgumentNullException.ThrowIfNull(options);
            ArgumentNullException.ThrowIfNull(text);

            _Backend = backend;
            _Options = options;
            _DataPath = options.DataPath ?? WorkbenchHost.DefaultDataPath;
            Log = OpenLog(_DataPath);
            AppLog.Sink = message => Log.WriteLine($"{DateTime.Now:s} {message}");

            App = new TuiApplication(backend) { CtrlCPolicy = CtrlCPolicy.Custom, RoutePasteToFocus = true };
            _Loop = new LoopSynchronizationContext(App, OnError);
            _Appearance = new TuiAppearanceService(options.Theme, options.Ascii);
            _Appearance.Changed += OnAppearanceChanged;
            Ui = new UiContext(text, _Appearance, _Loop, options.Ascii);
            Dialogs = new TuiDialogService(App, Ui);
            Shell = new ShellView(Ui, Dialogs) { Navigate = Navigate, Quit = Quit, ShowWelcome = ShowWelcome, Status = DescribeStatus };

            App.Theme = _Appearance.Current;
            App.AddRegion("prima", region => region.FillWidth().FillHeight().NoBorder().WithPadding(0));
            App.Bind("prima", Shell);
            App.HighlightFocusedRegion = false;
            App.Focus("prima");
            App.SetTerminalTitle("Prima");
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Loads the library and shows the first screen.
        /// </summary>
        /// <returns>A task that completes when the first screen is ready.</returns>
        public async Task LoadAsync()
        {
            ServiceProvider services = await Task.Run(BuildServices).ConfigureAwait(false);
            _Services = services;
            AppSettings settings = await services.GetRequiredService<ISettingsRepository>().LoadAsync().ConfigureAwait(false);

            TaskCompletionSource done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _Loop.Post(
                _ =>
                {
                    try
                    {
                        ShowFirstScreen(services, settings);
                        done.SetResult();
                    }
                    catch (Exception ex)
                    {
                        done.SetException(ex);
                    }
                },
                null);
            await done.Task.ConfigureAwait(false);
        }

        /// <summary>
        /// Runs until the user quits.
        /// </summary>
        /// <param name="token">Ends the app.</param>
        /// <returns>A task that completes when the terminal is restored.</returns>
        public async Task RunAsync(CancellationToken token)
        {
            Task loading = Task.Run(
                async () =>
                {
                    try
                    {
                        await LoadAsync().ConfigureAwait(false);
                    }
                    catch (Exception ex)
                    {
                        Failure = ex;
                        App.Quit();
                    }
                },
                token);

            try
            {
                await App.RunAsync(token).ConfigureAwait(false);
            }
            finally
            {
                App.Stop();
                _Loop.Close();
            }

            await loading.ConfigureAwait(false);
            await StopWorkAsync().ConfigureAwait(false);
        }

        /// <summary>
        /// Opens a screen.
        /// </summary>
        /// <param name="key">The navigation key.</param>
        public void Navigate(string key)
        {
            ArgumentNullException.ThrowIfNull(key);
            if (_Services == null)
            {
                return;
            }

            // The device monitor belongs to the window in the desktop app, so navigation does not know it.
            if (key == "monitor")
            {
                Shell.Show(key);
                _ShellModel?.GpuMonitor.LoadRecentEventsCommand.Execute(null);
                return;
            }

            INavigationService navigation = _Services.GetRequiredService<INavigationService>();
            if (navigation.CurrentWorkspace?.NavigationKey == key)
            {
                Shell.Show(key);
                return;
            }

            navigation.NavigateTo(key);
        }

        /// <summary>
        /// Stops a running training, conversion or generation and waits for it, so a checkpoint is complete before the program ends.
        /// </summary>
        /// <returns>A task that completes when nothing runs any more, or after 30 seconds.</returns>
        public async Task StopWorkAsync()
        {
            if (_Services == null)
            {
                return;
            }

            ITrainingService training = _Services.GetRequiredService<ITrainingService>();
            IInferenceService inference = _Services.GetRequiredService<IInferenceService>();
            IConversionService conversion = _Services.GetRequiredService<IConversionService>();
            if (inference.IsGenerating)
            {
                inference.StopGeneration();
            }

            if (conversion.IsConverting)
            {
                conversion.CancelConversion();
            }

            if (training.IsTraining)
            {
                training.CancelTraining();
            }

            Stopwatch waited = Stopwatch.StartNew();
            while ((training.IsTraining || conversion.IsConverting || inference.IsGenerating) && waited.Elapsed < TimeSpan.FromSeconds(30))
            {
                await Task.Delay(50).ConfigureAwait(false);
            }
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            _SplashTimer?.Stop();
            _Loop.Close();
            StopWorkAsync().GetAwaiter().GetResult();
            _Appearance.Changed -= OnAppearanceChanged;
            if (_Services != null)
            {
                Task.Run(async () => await _Services.DisposeAsync().ConfigureAwait(false)).GetAwaiter().GetResult();
            }

            App.Dispose();
            AppLog.Sink = null;
            Log.Dispose();
        }

        #endregion

        #region Private-Methods

        private static TextWriter OpenLog(string dataPath)
        {
            try
            {
                string folder = Path.Combine(dataPath, "logs");
                Directory.CreateDirectory(folder);
                FileStream stream = new FileStream(Path.Combine(folder, "tui.log"), FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                return TextWriter.Synchronized(new StreamWriter(stream) { AutoFlush = true });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return TextWriter.Null;
            }
        }

        private ServiceProvider BuildServices()
        {
            ServiceCollection collection = new ServiceCollection();
            collection.AddSingleton<IUiDispatcher>(new TuiUiDispatcher(_Loop));
            collection.AddSingleton<IDialogService>(Dialogs);
            collection.AddSingleton<IClipboardService>(new TuiClipboardService(_Backend));
            collection.AddSingleton<IAppearanceService>(_Appearance);
            collection.AddSingleton(_Appearance);
            collection.AddWorkbench(_DataPath);
            ServiceProvider services = collection.BuildServiceProvider();
            services.GetRequiredService<IPrimaDatabase>();
            WorkbenchHost.Migrate(services);
            WorkbenchHost.CreateStartupBackup(services);
            return services;
        }

        private void ShowFirstScreen(ServiceProvider services, AppSettings settings)
        {
            _Appearance.Initialize(settings.Theme, settings.AccentColor);
            services.GetRequiredService<INotificationService>().NotificationShown += OnNotification;

            ShellViewModel model = services.GetRequiredService<ShellViewModel>();
            ToolsViewModel tools = services.GetRequiredService<ToolsViewModel>();
            INavigationService navigation = services.GetRequiredService<INavigationService>();
            navigation.RegisterWorkspace(tools);
            _ShellModel = model;

            Shell.Attach(ScreenFactory.Create(Ui, model, tools, services));
            navigation.NavigationChanged += workspace => Shell.Show(workspace?.NavigationKey ?? "home");
            Shell.Show("home");
            if (_Options.Screen != null)
            {
                Navigate(_Options.Screen);
            }

            Shell.Splash!.Loading = false;
            TimeSpan remaining = _Options.ShowSplash ? SplashTime - _Started.Elapsed : TimeSpan.Zero;
            if (remaining <= TimeSpan.Zero)
            {
                FinishSplash(settings);
                return;
            }

            IUiDispatcher dispatcher = services.GetRequiredService<IUiDispatcher>();
            _SplashTimer = dispatcher.StartTimer(TimeSpan.FromMilliseconds(50), () =>
            {
                if (Shell.Splash == null || _Started.Elapsed >= SplashTime)
                {
                    _SplashTimer?.Stop();
                    FinishSplash(settings);
                }
            });
        }

        private void FinishSplash(AppSettings settings)
        {
            Shell.CloseSplash();
            if (!settings.HasShownWelcomeWizard)
            {
                ShowWelcome();
            }
        }

        private async void ShowWelcome()
        {
            string[] pages = new string[] { "welcome.train", "welcome.safety", "welcome.start" };
            for (int i = 0; i < pages.Length; i++)
            {
                bool last = i == pages.Length - 1;
                string[] buttons = last
                    ? new string[] { Ui.Text["welcome.done"], Ui.Text["welcome.back"] }
                    : i == 0 ? new string[] { Ui.Text["welcome.next"], Ui.Text["welcome.skip"] }
                    : new string[] { Ui.Text["welcome.next"], Ui.Text["welcome.back"] };
                object? choice = await Dialogs.ShowAsync(new MessageDialog(Ui, Ui.Text[pages[i]], Ui.Text[pages[i] + ".text"], buttons, 0, Tone.Accent));
                if (choice == null || (i == 0 && choice is 1))
                {
                    break;
                }

                i -= choice is 1 ? 2 : 0;
            }

            await Services.GetRequiredService<ISettingsRepository>().UpdateAsync(settings => settings.HasShownWelcomeWizard = true);
        }

        private string DescribeStatus()
        {
            if (_ShellModel == null)
            {
                return string.Empty;
            }

            if (_Stopping)
            {
                return Ui.Text["status.stopping"];
            }

            List<string> parts = new List<string>();
            foreach (NavigationItem item in _ShellModel.NavigationItems)
            {
                if (item.Workspace is TrainingViewModel training && training.IsTraining)
                {
                    parts.Add(Ui.Text.Format(training.IsPaused ? "status.paused" : "status.training", training.CurrentEpoch, training.Epochs));
                }
                else if (item.Workspace is FineTuningViewModel tuning && tuning.IsTraining)
                {
                    parts.Add(Ui.Text.Format(tuning.IsPaused ? "status.paused" : "status.tuning", tuning.CurrentEpoch, tuning.Epochs));
                }
                else if (item.Workspace is ConversionViewModel conversion && conversion.IsConverting)
                {
                    parts.Add(Ui.Text["status.converting"]);
                }
            }

            GpuMonitorViewModel monitor = _ShellModel.GpuMonitor;
            parts.Add(monitor.DeviceName + (monitor.Temperature > 0 ? $" {monitor.Temperature}°C" : string.Empty));
            return string.Join("  " + Ui.Glyph("·", "-") + "  ", parts);
        }

        private void OnNotification(Notification notification)
        {
            if (!_Loop.IsCurrent)
            {
                _Loop.Post(_ => OnNotification(notification), null);
                return;
            }

            Shell.History.Add(new HistoryEntry(DateTime.Now, notification.Title, notification.Message));
            TUIKit.Modals.NotificationSeverity severity = (TUIKit.Modals.NotificationSeverity)(int)notification.Severity;
            App.Notify(SafeText.OneLine(notification.Message), severity, SafeText.OneLine(notification.Title), (int?)notification.Duration?.TotalMilliseconds ?? 5000);
        }

        private void OnAppearanceChanged(object? sender, EventArgs e)
        {
            App.Theme = _Appearance.Current;
            App.RequestRender();
        }

        private async void OnError(Exception exception)
        {
            Log.WriteLine(exception);
            await Dialogs.ShowErrorAsync(Ui.Text["error.title"], Ui.Text.Format("error.message", exception.Message));
        }

        private async void Quit()
        {
            if (_Quitting)
            {
                return;
            }

            _Quitting = true;
            string? running = DescribeRunningWork();
            if (running == null || await Dialogs.AskAsync(Ui.Text["quit.title"], running, Ui.Text["quit.confirm"], Ui.Text["quit.stay"], 1, Tone.Warning))
            {
                _Stopping = running != null;
                await StopWorkAsync();
                App.Quit();
            }

            _Quitting = false;
        }

        private string? DescribeRunningWork()
        {
            if (_Services == null)
            {
                return null;
            }

            if (_Services.GetRequiredService<ITrainingService>().IsTraining)
            {
                return Ui.Text["quit.training"];
            }

            return _Services.GetRequiredService<IConversionService>().IsConverting ? Ui.Text["quit.converting"] : null;
        }

        // Training saves a checkpoint when it is cancelled. Leaving before that would lose the progress.

        #endregion
    }
}
