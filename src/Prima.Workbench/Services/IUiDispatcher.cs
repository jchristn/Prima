namespace Prima.Workbench.Services
{
    using System;

    /// <summary>
    /// Runs work on the thread, or in the loop, that owns the user interface.
    /// </summary>
    public interface IUiDispatcher
    {
        /// <summary>
        /// Tells whether the caller may touch user interface state directly.
        /// </summary>
        /// <returns>True when no <see cref="Post"/> is needed.</returns>
        bool CheckAccess();

        /// <summary>
        /// Queues work for the user interface and returns immediately.
        /// </summary>
        /// <param name="action">The work.</param>
        void Post(Action action);

        /// <summary>
        /// Starts a timer whose callback runs on the user interface.
        /// </summary>
        /// <param name="interval">The time between callbacks.</param>
        /// <param name="tick">The callback.</param>
        /// <returns>The running timer.</returns>
        IUiTimer StartTimer(TimeSpan interval, Action tick);
    }
}
