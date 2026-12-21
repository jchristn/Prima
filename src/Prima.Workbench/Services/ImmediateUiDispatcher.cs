namespace Prima.Workbench.Services
{
    using System;

    /// <summary>
    /// The dispatcher used when there is no user interface: work runs at once on the calling thread.
    /// </summary>
    public sealed class ImmediateUiDispatcher : IUiDispatcher
    {
        /// <summary>
        /// The shared instance.
        /// </summary>
        public static ImmediateUiDispatcher Instance { get; } = new ImmediateUiDispatcher();

        private ImmediateUiDispatcher()
        {
        }

        /// <inheritdoc/>
        public bool CheckAccess()
        {
            return true;
        }

        /// <inheritdoc/>
        public void Post(Action action)
        {
            ArgumentNullException.ThrowIfNull(action);
            action();
        }

        /// <inheritdoc/>
        public IUiTimer StartTimer(TimeSpan interval, Action tick)
        {
            return new PostingUiTimer(this, interval, tick);
        }
    }
}
