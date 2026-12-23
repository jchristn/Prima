namespace Test.Shared
{
    using System;

    /// <summary>
    /// Reports progress on the thread that reports it, unlike <see cref="Progress{T}"/>, so a test sees every report
    /// before the work finishes.
    /// </summary>
    /// <typeparam name="T">The progress value.</typeparam>
    internal sealed class ImmediateProgress<T> : IProgress<T>
    {
        private readonly Action<T> _Handler;

        /// <summary>
        /// Creates the reporter.
        /// </summary>
        /// <param name="handler">Called with each report.</param>
        internal ImmediateProgress(Action<T> handler)
        {
            _Handler = handler ?? throw new ArgumentNullException(nameof(handler));
        }

        /// <inheritdoc />
        public void Report(T value)
        {
            lock (_Handler)
            {
                _Handler(value);
            }
        }
    }
}
