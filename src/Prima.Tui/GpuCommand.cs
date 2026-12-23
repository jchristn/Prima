namespace Prima.Tui
{
    using System;
    using System.Collections.Generic;
    using System.ComponentModel;
    using System.Diagnostics;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Prima.Core.Gpu;
    using Prima.Tui.Text;

    /// <summary>
    /// The "prima gpu" commands, which show, install and remove NVIDIA GPU support on Windows and Linux x64.
    /// </summary>
    public static class GpuCommand
    {
        private const int _LabelWidth = 14;

        /// <summary>
        /// Runs a gpu command.
        /// </summary>
        /// <param name="args">The arguments after "gpu": status (the default), install, remove or --help.</param>
        /// <param name="output">Where results go.</param>
        /// <param name="error">Where problems go.</param>
        /// <returns>0 when it worked, 1 when it failed, 2 when the command line was wrong.</returns>
        public static async Task<int> RunAsync(IReadOnlyList<string> args, TextWriter output, TextWriter error)
        {
            ArgumentNullException.ThrowIfNull(args);
            ArgumentNullException.ThrowIfNull(output);
            ArgumentNullException.ThrowIfNull(error);
            Localizer text = new Localizer();

            // The Windows installer passes --pause-on-error, so a problem stays on screen before its console closes.
            List<string> rest = new List<string>(args);
            bool pauseOnError = rest.Remove(PauseOnErrorOption);
            string verb = rest.Count > 0 ? rest[0] : "status";
            int code = await RunVerbAsync(text, verb, rest, output, error).ConfigureAwait(false);
            if (pauseOnError && code != Program.Success && !Console.IsInputRedirected)
            {
                await error.WriteLineAsync(text["gpu.pause"]).ConfigureAwait(false);
                Console.ReadLine();
            }

            return code;
        }

        /// <summary>The option that waits for Enter after a failure.</summary>
        public const string PauseOnErrorOption = "--pause-on-error";

        private static async Task<int> RunVerbAsync(Localizer text, string verb, List<string> args, TextWriter output, TextWriter error)
        {
            if (args.Count > 1)
            {
                await error.WriteLineAsync("prima: " + text.Format("gpu.argument", args[1])).ConfigureAwait(false);
                await error.WriteLineAsync(text["gpu.tryhelp"]).ConfigureAwait(false);
                return Program.BadUsage;
            }

            switch (verb)
            {
                case "status":
                    return Status(text, output);
                case "install":
                    return await InstallAsync(text, output, error).ConfigureAwait(false);
                case "remove":
                    return Remove(text, output, error);
                case "help":
                case "--help":
                case "-h":
                case "-?":
                    output.Write(Help(text));
                    return Program.Success;
                default:
                    await error.WriteLineAsync("prima: " + text.Format("gpu.unknown", verb)).ConfigureAwait(false);
                    await error.WriteLineAsync(text["gpu.tryhelp"]).ConfigureAwait(false);
                    return Program.BadUsage;
            }
        }

        /// <summary>
        /// The help for the gpu commands.
        /// </summary>
        /// <param name="text">The text catalog.</param>
        /// <returns>The text.</returns>
        public static string Help(Localizer text)
        {
            ArgumentNullException.ThrowIfNull(text);
            return text["gpu.usage"] + Environment.NewLine + Environment.NewLine
                + "  " + text["gpu.help.status"] + Environment.NewLine
                + "  " + text["gpu.help.install"] + Environment.NewLine
                + "  " + text["gpu.help.remove"] + Environment.NewLine + Environment.NewLine
                + text.Format("gpu.help.about", GpuSupport.Root) + Environment.NewLine;
        }

        private static int Status(Localizer text, TextWriter output)
        {
            GpuPackInfo? pack = GpuSupport.Pack;
            GpuSupportState state = GpuSupport.Check();
            NvidiaGpu? gpu = pack != null ? NvidiaGpu.Detect() : null;
            if (pack != null)
            {
                Row(output, text["gpu.row.gpu"], gpu != null ? text.Format("gpu.found", gpu.Name, gpu.DriverVersion) : text["gpu.none"]);
            }

            Row(output, text["gpu.row.support"], GpuSupport.Describe(state));
            if (pack != null && state != GpuSupportState.BuiltIn)
            {
                Row(output, text["gpu.row.folder"], GpuSupport.FolderFor(pack));
                Row(output, text["gpu.row.size"], text.Format("gpu.size", GpuSupport.FormatBytes(pack.DownloadBytes), GpuSupport.FormatBytes(pack.InstalledBytes)));
            }

            bool cudaWorks = false;
            if (state == GpuSupportState.Active || state == GpuSupportState.BuiltIn)
            {
                string cuda;
                try
                {
                    cudaWorks = TorchSharp.torch.cuda.is_available();
                    cuda = cudaWorks ? text.Format("gpu.cuda.yes", TorchSharp.torch.cuda.device_count()) : text["gpu.cuda.no"];
                }
                catch (Exception ex) when (ex is DllNotFoundException || ex is TypeInitializationException || ex is InvalidOperationException || ex is NotSupportedException)
                {
                    cuda = text.Format("gpu.cuda.failed", ex.Message);
                }

                if (GpuSupport.VerifyLoaded() == GpuSupportState.Failed && GpuSupport.Problem != null)
                {
                    cudaWorks = false;
                    cuda = text.Format("gpu.cuda.failed", GpuSupport.Problem);
                }

                Row(output, text["gpu.row.cuda"], cuda);
                string? loaded = GpuSupport.LoadedLibtorchPath();
                if (loaded != null) Row(output, text["gpu.row.libtorch"], loaded);
            }

            string? hint = null;
            if (gpu != null && state == GpuSupportState.NotInstalled) hint = text["gpu.hint.install"];
            else if (state == GpuSupportState.Installed || state == GpuSupportState.TooLate) hint = text["gpu.hint.restart"];
            else if (state == GpuSupportState.Active && !cudaWorks && gpu != null) hint = text.Format("gpu.hint.driver", GpuPackCatalog.CudaVersion);
            if (hint != null)
            {
                output.WriteLine();
                output.WriteLine(hint);
            }

            return Program.Success;
        }

        private static async Task<int> InstallAsync(Localizer text, TextWriter output, TextWriter error)
        {
            GpuPackInfo? pack = GpuSupport.Pack;
            GpuSupportState state = GpuSupport.Check();
            if (pack == null)
            {
                await error.WriteLineAsync("prima: " + GpuSupport.Describe(GpuSupportState.NotApplicable)).ConfigureAwait(false);
                return Program.Failure;
            }

            if (state == GpuSupportState.BuiltIn)
            {
                await output.WriteLineAsync(text["gpu.builtin"]).ConfigureAwait(false);
                return Program.Success;
            }

            GpuPackInstaller installer = new GpuPackInstaller(pack, GpuSupport.Root);
            if (installer.IsInstalled)
            {
                await output.WriteLineAsync(text.Format("gpu.already", installer.Folder)).ConfigureAwait(false);
                return Program.Success;
            }

            if (NvidiaGpu.Detect() == null)
            {
                await output.WriteLineAsync(text["gpu.nogpu"]).ConfigureAwait(false);
            }

            string source = Uri.TryCreate(pack.Url, UriKind.Absolute, out Uri? uri) && !uri.IsFile ? uri.Host : pack.Url;
            await output.WriteLineAsync(text.Format(
                "gpu.installing",
                GpuSupport.FormatBytes(pack.DownloadBytes),
                source,
                GpuSupport.FormatBytes(pack.InstalledBytes),
                installer.Folder)).ConfigureAwait(false);

            using (CancellationTokenSource stop = new CancellationTokenSource())
            {
                void OnCancel(object? sender, ConsoleCancelEventArgs e)
                {
                    e.Cancel = true;
                    stop.Cancel();
                }

                Console.CancelKeyPress += OnCancel;
                GpuProgressPrinter printer = new GpuProgressPrinter(output, !Console.IsOutputRedirected);
                try
                {
                    await installer.InstallAsync(printer, stop.Token).ConfigureAwait(false);
                    printer.Finish();
                }
                catch (OperationCanceledException)
                {
                    printer.Finish();
                    await error.WriteLineAsync(text["gpu.stopped"]).ConfigureAwait(false);
                    return Program.Failure;
                }
                catch (GpuPackException ex)
                {
                    printer.Finish();
                    await error.WriteLineAsync("prima: " + ex.Message).ConfigureAwait(false);
                    return Program.Failure;
                }
                catch (IOException ex)
                {
                    printer.Finish();
                    await error.WriteLineAsync("prima: " + ex.Message).ConfigureAwait(false);
                    return Program.Failure;
                }
                catch (UnauthorizedAccessException ex)
                {
                    printer.Finish();
                    await error.WriteLineAsync("prima: " + ex.Message).ConfigureAwait(false);
                    return Program.Failure;
                }
                finally
                {
                    Console.CancelKeyPress -= OnCancel;
                }
            }

            await output.WriteLineAsync(text["gpu.installed"]).ConfigureAwait(false);
            await CheckInNewProcessAsync(text, output).ConfigureAwait(false);
            return Program.Success;
        }

        private static async Task CheckInNewProcessAsync(Localizer text, TextWriter output)
        {
            // This process loaded no libtorch, but a new one is the honest test: it starts the way Prima will.
            string? self = Environment.ProcessPath;
            if (self == null || !Path.GetFileNameWithoutExtension(self).Equals("prima", StringComparison.OrdinalIgnoreCase)) return;
            ProcessStartInfo start = new ProcessStartInfo(self)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            };
            start.ArgumentList.Add("gpu");
            start.ArgumentList.Add("status");
            try
            {
                using (Process? process = Process.Start(start))
                {
                    if (process == null) return;
                    await output.WriteLineAsync().ConfigureAwait(false);
                    await output.WriteLineAsync(text["gpu.checking"]).ConfigureAwait(false);
                    string result = await process.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
                    await process.WaitForExitAsync().ConfigureAwait(false);
                    await output.WriteAsync(result).ConfigureAwait(false);
                }
            }
            catch (Win32Exception)
            {
                // The check is a courtesy; the install itself succeeded.
            }
        }

        private static int Remove(Localizer text, TextWriter output, TextWriter error)
        {
            GpuPackInfo? pack = GpuSupport.Pack;
            if (pack == null)
            {
                output.WriteLine(text["gpu.notinstalled"]);
                return Program.Success;
            }

            try
            {
                long freed = new GpuPackInstaller(pack, GpuSupport.Root).Remove();
                output.WriteLine(freed > 0 ? text.Format("gpu.removed", GpuSupport.FormatBytes(freed)) : text["gpu.notinstalled"]);
                return Program.Success;
            }
            catch (IOException ex)
            {
                error.WriteLine("prima: " + text.Format("gpu.removefailed", ex.Message));
                return Program.Failure;
            }
            catch (UnauthorizedAccessException ex)
            {
                error.WriteLine("prima: " + text.Format("gpu.removefailed", ex.Message));
                return Program.Failure;
            }
        }

        private static void Row(TextWriter output, string label, string value)
        {
            output.WriteLine(label.PadRight(_LabelWidth) + value);
        }
    }
}
