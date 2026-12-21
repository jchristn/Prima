namespace Prima.Tui.Services
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using Prima.Workbench.Services;
    using TUIKit.Content;
    using TUIKit.Terminal;

    /// <summary>
    /// Copies text through the terminal (OSC 52), which also works over SSH.
    /// </summary>
    public sealed class TuiClipboardService : IClipboardService
    {
        private readonly ITerminalBackend _Backend;

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiClipboardService"/> class.
        /// </summary>
        /// <param name="backend">The terminal.</param>
        public TuiClipboardService(ITerminalBackend backend)
        {
            ArgumentNullException.ThrowIfNull(backend);
            _Backend = backend;
        }

        /// <inheritdoc/>
        public Task<bool> TrySetTextAsync(string text, CancellationToken token = default)
        {
            ArgumentNullException.ThrowIfNull(text);
            token.ThrowIfCancellationRequested();
            if (!_Backend.IsInteractive)
            {
                return Task.FromResult(false);
            }

            _Backend.Write(SystemClipboard.BuildWriteSequence(text));
            _Backend.Flush();
            return Task.FromResult(true);
        }
    }
}
