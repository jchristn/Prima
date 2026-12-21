namespace Prima.Workbench.Services
{
    /// <summary>
    /// A repeating timer started by <see cref="IUiDispatcher.StartTimer"/>.
    /// </summary>
    public interface IUiTimer
    {
        /// <summary>
        /// Stops the timer. Stopping it twice does nothing.
        /// </summary>
        void Stop();
    }
}
