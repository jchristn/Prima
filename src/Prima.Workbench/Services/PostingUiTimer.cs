namespace Prima.Workbench.Services
{
    using System;
    using System.Threading;

    /// <summary>
    /// A timer that posts its callback to a dispatcher.
    /// </summary>
    public sealed class PostingUiTimer : IUiTimer
    {
        private readonly Timer _Timer;
        private volatile bool _Stopped;

        /// <summary>
        /// Initializes a new instance of the <see cref="PostingUiTimer"/> class and starts it.
        /// </summary>
        /// <param name="dispatcher">Where the callback runs.</param>
        /// <param name="interval">The time between callbacks.</param>
        /// <param name="tick">The callback.</param>
        public PostingUiTimer(IUiDispatcher dispatcher, TimeSpan interval, Action tick)
        {
            ArgumentNullException.ThrowIfNull(dispatcher);
            ArgumentNullException.ThrowIfNull(tick);
            ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero);

            _Timer = new Timer(_ => dispatcher.Post(() => RunIfActive(tick)), null, interval, interval);
        }

        /// <inheritdoc/>
        public void Stop()
        {
            _Stopped = true;
            _Timer.Dispose();
        }

        private void RunIfActive(Action tick)
        {
            if (!_Stopped)
            {
                tick();
            }
        }
    }
}
