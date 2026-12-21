namespace Test.Shared
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using Prima.Tui;
    using Prima.Tui.Dialogs;
    using Prima.Tui.Hosting;
    using Prima.Tui.Pages;
    using Prima.Tui.Text;
    using TUIKit;
    using TUIKit.Input;
    using TUIKit.Terminal;

    /// <summary>
    /// Runs the real terminal app on a terminal that exists only in memory, one frame at a time.
    /// </summary>
    public sealed class TuiDriver : IDisposable
    {
        private const int _DefaultTimeoutMilliseconds = 20000;

        private readonly CancellationToken _Token;

        private TuiDriver(TuiHost host, HeadlessBackend backend, CancellationToken token)
        {
            Host = host;
            Backend = backend;
            _Token = token;
        }

        /// <summary>
        /// The app.
        /// </summary>
        public TuiHost Host { get; }

        /// <summary>
        /// The terminal.
        /// </summary>
        public HeadlessBackend Backend { get; }

        /// <summary>
        /// The page that is shown.
        /// </summary>
        public Page Page
        {
            get { return Host.Shell.CurrentPage ?? throw new InvalidOperationException("No page is shown yet."); }
        }

        /// <summary>
        /// The dialog on top, or null.
        /// </summary>
        public PrimaDialog? Dialog
        {
            get { return Host.App.Modals.Top as PrimaDialog; }
        }

        /// <summary>
        /// Starts the app and waits until the first screen is there.
        /// </summary>
        /// <param name="dataPath">The data folder.</param>
        /// <param name="token">Cancels the test.</param>
        /// <param name="width">The terminal width.</param>
        /// <param name="height">The terminal height.</param>
        /// <param name="configure">Changes the options.</param>
        /// <param name="welcome">True to keep the introduction that a new data folder shows.</param>
        /// <returns>The driver.</returns>
        public static TuiDriver Start(string dataPath, CancellationToken token, int width = 80, int height = 24, Action<TuiOptions>? configure = null, bool welcome = false)
        {
            TuiOptions options = new TuiOptions { DataPath = dataPath, ShowSplash = false };
            configure?.Invoke(options);
            if (!welcome)
            {
                Directory.CreateDirectory(dataPath);
                string settings = Path.Combine(dataPath, "settings.json");
                if (!File.Exists(settings))
                {
                    File.WriteAllText(settings, "{ \"HasShownWelcomeWizard\": true }");
                }
            }

            HeadlessBackend backend = new HeadlessBackend(width, height);
            TuiHost host = new TuiHost(backend, options, new Localizer(options.Locale));
            TuiDriver driver = new TuiDriver(host, backend, token);
            host.App.Start();
            Task loading = host.LoadAsync();
            driver.WaitUntil(() => loading.IsCompleted, "the app to load");
            loading.GetAwaiter().GetResult();
            driver.Settle();
            return driver;
        }

        /// <summary>
        /// Runs one frame.
        /// </summary>
        public void Step()
        {
            _Token.ThrowIfCancellationRequested();
            Host.App.PumpInputOnce();
            Host.App.RenderOnce();
        }

        /// <summary>
        /// Runs frames until quick background work has come back.
        /// </summary>
        /// <param name="milliseconds">How long to keep going.</param>
        public void Settle(int milliseconds = 60)
        {
            Stopwatch watch = Stopwatch.StartNew();
            do
            {
                Step();
                Thread.Sleep(2);
            }
            while (watch.ElapsedMilliseconds < milliseconds);
        }

        /// <summary>
        /// Runs frames until something is true.
        /// </summary>
        /// <param name="condition">The condition.</param>
        /// <param name="what">What is waited for, for the failure message.</param>
        /// <param name="timeout">The most milliseconds to wait.</param>
        public void WaitUntil(Func<bool> condition, string what, int timeout = _DefaultTimeoutMilliseconds)
        {
            ArgumentNullException.ThrowIfNull(condition);
            Stopwatch watch = Stopwatch.StartNew();
            while (!condition())
            {
                if (watch.ElapsedMilliseconds > timeout)
                {
                    throw new TimeoutException($"Waited {timeout} ms for {what}. The screen shows:\n{Screen()}");
                }

                Step();
                Thread.Sleep(2);
            }

            Step();
        }

        /// <summary>
        /// Presses keys one after another.
        /// </summary>
        /// <param name="chords">Keys such as "tab" or "ctrl+k".</param>
        public void Press(params string[] chords)
        {
            ArgumentNullException.ThrowIfNull(chords);
            foreach (string chord in chords)
            {
                Backend.FeedKey(chord);
                Step();
                Step();
            }
        }

        /// <summary>
        /// Types text.
        /// </summary>
        /// <param name="text">The text.</param>
        public void Type(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            foreach (Rune rune in text.EnumerateRunes())
            {
                Backend.FeedKey(KeyEvent.Char(rune.Value));
                Step();
            }

            Step();
        }

        /// <summary>
        /// Opens a screen and waits until it is shown.
        /// </summary>
        /// <param name="key">The navigation key.</param>
        public void Open(string key)
        {
            Host.Ui.Loop.Post(_ => Host.Navigate(key), null);
            WaitUntil(() => Page.Key == key, "the screen " + key);
            Settle();
        }

        /// <summary>
        /// Puts the focus on a field or button.
        /// </summary>
        /// <param name="key">Its catalog key.</param>
        public void Focus(string key)
        {
            if (!Page.FocusKey(key))
            {
                throw new InvalidOperationException($"'{key}' cannot take the focus on the screen {Page.Key}. The screen shows:\n{Screen()}");
            }

            Step();
        }

        /// <summary>
        /// Runs an action of the page the way its key or the palette does.
        /// </summary>
        /// <param name="key">The catalog key of its label.</param>
        public void Run(string key)
        {
            ScreenAction action = Page.Actions.FirstOrDefault(candidate => candidate.Key == key && candidate.IsEnabled)
                ?? throw new InvalidOperationException($"'{key}' is not available on the screen {Page.Key}. The screen shows:\n{Screen()}");
            Host.Ui.Loop.Post(_ => action.TryRun(), null);
            Settle();
        }

        /// <summary>
        /// Waits for a dialog.
        /// </summary>
        /// <typeparam name="TDialog">The dialog type.</typeparam>
        /// <returns>The dialog.</returns>
        public TDialog WaitForDialog<TDialog>()
            where TDialog : PrimaDialog
        {
            WaitUntil(() => Dialog is TDialog, typeof(TDialog).Name);
            return (TDialog)Dialog!;
        }

        /// <summary>
        /// The screen as text.
        /// </summary>
        /// <returns>One line per row, without spaces at the end.</returns>
        public string Screen()
        {
            CellBuffer? frame = Host.App.CaptureFrame();
            if (frame == null)
            {
                return string.Empty;
            }

            StringBuilder text = new StringBuilder();
            for (int y = 0; y < frame.Height; y++)
            {
                StringBuilder line = new StringBuilder();
                for (int x = 0; x < frame.Width; x++)
                {
                    Cell cell = frame.Get(x, y);
                    if (!cell.IsContinuation)
                    {
                        line.Append(string.IsNullOrEmpty(cell.Grapheme) ? " " : cell.Grapheme);
                    }
                }

                text.Append(line.ToString().TrimEnd()).Append('\n');
            }

            return text.ToString();
        }

        /// <summary>
        /// True when the screen shows a text.
        /// </summary>
        /// <param name="text">The text.</param>
        /// <returns>True when it does.</returns>
        public bool Shows(string text)
        {
            return Screen().Contains(text, StringComparison.Ordinal);
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            Host.App.Stop();
            Host.Dispose();
            Backend.Dispose();
        }
    }
}
