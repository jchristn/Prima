namespace Prima.Tui.Hosting
{
    using System;
    using Prima.Workbench.Services;

    /// <summary>
    /// Runs view model work in the terminal loop.
    /// </summary>
    public sealed class TuiUiDispatcher : IUiDispatcher
    {
        private readonly LoopSynchronizationContext _Loop;

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiUiDispatcher"/> class.
        /// </summary>
        /// <param name="loop">The terminal loop.</param>
        public TuiUiDispatcher(LoopSynchronizationContext loop)
        {
            ArgumentNullException.ThrowIfNull(loop);
            _Loop = loop;
        }

        /// <inheritdoc/>
        public bool CheckAccess()
        {
            return _Loop.IsCurrent;
        }

        /// <inheritdoc/>
        public void Post(Action action)
        {
            ArgumentNullException.ThrowIfNull(action);
            _Loop.Post(_ => action(), null);
        }

        /// <inheritdoc/>
        public IUiTimer StartTimer(TimeSpan interval, Action tick)
        {
            return new PostingUiTimer(this, interval, tick);
        }
    }
}
