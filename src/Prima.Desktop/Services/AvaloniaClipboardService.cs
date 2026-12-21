namespace Prima.Desktop.Services
{
    using System.Threading;
    using System.Threading.Tasks;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Controls.ApplicationLifetimes;
    using Avalonia.Input.Platform;
    using Prima.Workbench.Services;

    /// <summary>
    /// Copies text through the main window's clipboard.
    /// </summary>
    public sealed class AvaloniaClipboardService : IClipboardService
    {
        /// <inheritdoc/>
        public async Task<bool> TrySetTextAsync(string text, CancellationToken token = default)
        {
            Window? window = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
            IClipboard? clipboard = window != null ? TopLevel.GetTopLevel(window)?.Clipboard : null;
            if (clipboard == null)
            {
                return false;
            }

            await clipboard.SetTextAsync(text);
            return true;
        }
    }
}
