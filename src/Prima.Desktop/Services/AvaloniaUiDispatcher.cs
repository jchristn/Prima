namespace Prima.Desktop.Services
{
    using System;
    using Avalonia.Threading;
    using Prima.Workbench.Services;

    /// <summary>
    /// Runs view model work on the Avalonia UI thread.
    /// </summary>
    public sealed class AvaloniaUiDispatcher : IUiDispatcher
    {
        /// <inheritdoc/>
        public bool CheckAccess()
        {
            return Dispatcher.UIThread.CheckAccess();
        }

        /// <inheritdoc/>
        public void Post(Action action)
        {
            Dispatcher.UIThread.Post(action);
        }

        /// <inheritdoc/>
        public IUiTimer StartTimer(TimeSpan interval, Action tick)
        {
            return new PostingUiTimer(this, interval, tick);
        }
    }
}
