namespace Prima.Tui
{
    using System;
    using System.IO;
    using System.Linq;
    using System.Runtime.InteropServices;
    using System.Threading;
    using System.Threading.Tasks;
    using Prima.Core.Gpu;
    using Prima.Tui.Hosting;
    using Prima.Tui.Text;
    using TUIKit.Terminal;

    /// <summary>
    /// The entry point of the "prima" tool.
    /// </summary>
    public static class Program
    {
        /// <summary>The app ended normally.</summary>
        public const int Success = 0;

        /// <summary>The app could not start or failed.</summary>
        public const int Failure = 1;

        /// <summary>The command line was wrong.</summary>
        public const int BadUsage = 2;

        /// <summary>
        /// Runs the app.
        /// </summary>
        /// <param name="args">The command line.</param>
        /// <returns>0 when it ended normally, 1 when it failed, 2 when the command line was wrong.</returns>
        public static async Task<int> Main(string[] args)
        {
            ArgumentNullException.ThrowIfNull(args);

            // Before anything touches libtorch: use the NVIDIA GPU support pack when it is installed.
            GpuSupport.Activate();
            if (args.Length > 0 && string.Equals(args[0], "gpu", StringComparison.Ordinal))
            {
                return await GpuCommand.RunAsync(args.Skip(1).ToList(), Console.Out, Console.Error).ConfigureAwait(false);
            }
            TuiOptions options = CommandLine.Parse(args, new Localizer(), out string? problem);
            Localizer text = new Localizer(options.Locale);
            if (problem != null)
            {
                await Console.Error.WriteLineAsync("prima: " + problem).ConfigureAwait(false);
                await Console.Error.WriteLineAsync(text["cli.tryhelp"]).ConfigureAwait(false);
                return BadUsage;
            }

            if (options.ShowHelp || options.ShowVersion)
            {
                Console.Out.Write(options.ShowHelp ? CommandLine.Help(text) : CommandLine.Version + Environment.NewLine);
                return Success;
            }

            using (ConsoleBackend backend = new ConsoleBackend())
            {
                if (!backend.IsInteractive)
                {
                    await Console.Error.WriteLineAsync("prima: " + text["cli.noterminal"]).ConfigureAwait(false);
                    return Failure;
                }

                return await RunAsync(backend, options, text).ConfigureAwait(false);
            }
        }

        private static async Task<int> RunAsync(ConsoleBackend backend, TuiOptions options, Localizer text)
        {
            TextWriter output = Console.Out;
            TextWriter error = Console.Error;
            Exception? failure = null;
            int signal = 0;

            // Closing the terminal window or stopping the process must not lose a running training. So these signals end
            // the app like quitting does, which saves a checkpoint, instead of ending the process at once.
            using CancellationTokenSource ended = new CancellationTokenSource();
            void OnSignal(PosixSignalContext context)
            {
                context.Cancel = true;
                signal = context.Signal == PosixSignal.SIGHUP ? 1 : 15;
                ended.Cancel();
            }

            using PosixSignalRegistration hangup = PosixSignalRegistration.Create(PosixSignal.SIGHUP, OnSignal);
            using PosixSignalRegistration terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, OnSignal);
            try
            {
                using (TuiHost host = new TuiHost(backend, options, text))
                {
                    // Libraries that print would draw over the screen.
                    Console.SetOut(host.Log);
                    Console.SetError(host.Log);
                    await host.RunAsync(ended.Token).ConfigureAwait(false);
                    failure = host.Failure;
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                failure = ex;
            }
            finally
            {
                Console.SetOut(output);
                Console.SetError(error);
            }

            if (signal != 0)
            {
                // The terminal may be gone, so there is nobody to tell anything.
                return 128 + signal;
            }

            if (failure == null)
            {
                return Success;
            }

            backend.Stop();
            await error.WriteLineAsync("prima: " + text.Format("crash.message", failure.Message)).ConfigureAwait(false);
            string? report = CrashReport.Write(options.DataPath, failure);
            if (report != null)
            {
                await error.WriteLineAsync(text.Format("crash.report", report)).ConfigureAwait(false);
            }

            return Failure;
        }
    }
}
