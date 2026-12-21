namespace Prima.Tui.Hosting
{
    using System;
    using System.Collections.Concurrent;
    using System.Threading;
    using TUIKit.Hosting;

    /// <summary>
    /// Brings code back to the terminal loop after an await. TUIKit's loop moves between thread pool threads, so the loop
    /// is recognized by this context and not by a thread.
    /// </summary>
    public sealed class LoopSynchronizationContext : SynchronizationContext
    {
        private readonly TuiApplication _App;
        private readonly Action<Exception> _OnError;
        private readonly ConcurrentQueue<Action> _Queue = new ConcurrentQueue<Action>();
        private readonly object _Leftovers = new object();
        private volatile bool _Closed;

        /// <summary>
        /// Initializes a new instance of the <see cref="LoopSynchronizationContext"/> class.
        /// </summary>
        /// <param name="app">The application whose loop runs the work.</param>
        /// <param name="onError">Receives exceptions from posted work, so that they do not end the loop.</param>
        public LoopSynchronizationContext(TuiApplication app, Action<Exception> onError)
        {
            ArgumentNullException.ThrowIfNull(app);
            ArgumentNullException.ThrowIfNull(onError);

            _App = app;
            _OnError = onError;
        }

        /// <summary>
        /// True when the caller runs in the terminal loop, inside <see cref="Run"/>.
        /// </summary>
        public bool IsCurrent
        {
            get { return ReferenceEquals(Current, this); }
        }

        /// <summary>
        /// Runs work that is already in the loop, so that its awaits come back to the loop.
        /// </summary>
        /// <param name="action">The work.</param>
        public void Run(Action action)
        {
            ArgumentNullException.ThrowIfNull(action);

            SynchronizationContext? previous = Current;
            SetSynchronizationContext(this);
            try
            {
                action();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                _OnError(ex);
            }
            finally
            {
                SetSynchronizationContext(previous);
                _App.RequestRender();
            }
        }

        /// <inheritdoc/>
        public override void Post(SendOrPostCallback d, object? state)
        {
            ArgumentNullException.ThrowIfNull(d);
            _Queue.Enqueue(() => d(state));
            if (_Closed)
            {
                ThreadPool.QueueUserWorkItem(_ => RunLeftovers());
            }
            else
            {
                _App.Post(RunNext);
            }
        }

        /// <summary>
        /// Tells the context that the loop has ended. Waiting and later work then runs on other threads, one after
        /// another, so that for example a training that is being stopped can still finish.
        /// </summary>
        public void Close()
        {
            _Closed = true;
            ThreadPool.QueueUserWorkItem(_ => RunLeftovers());
        }

        /// <inheritdoc/>
        public override void Send(SendOrPostCallback d, object? state)
        {
            ArgumentNullException.ThrowIfNull(d);
            if (!IsCurrent)
            {
                throw new NotSupportedException("Waiting for the terminal loop is not supported. Use Post.");
            }

            d(state);
        }

        /// <inheritdoc/>
        public override SynchronizationContext CreateCopy()
        {
            return this;
        }

        private void RunNext()
        {
            if (_Queue.TryDequeue(out Action? action))
            {
                Run(action);
            }
        }

        private void RunLeftovers()
        {
            lock (_Leftovers)
            {
                while (_Queue.TryDequeue(out Action? action))
                {
                    Run(action);
                }
            }
        }
    }
}
