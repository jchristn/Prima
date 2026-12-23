namespace Prima.Workbench.ViewModels
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using CommunityToolkit.Mvvm.ComponentModel;
    using CommunityToolkit.Mvvm.Input;
    using Prima.Core.Gpu;
    using Prima.Workbench.Services;

    /// <summary>
    /// NVIDIA GPU support in Settings: the Windows and Linux x64 installers carry the CPU build of libtorch, and this
    /// downloads PyTorch's CUDA build of it (see <see cref="GpuSupport"/>).
    /// </summary>
    public partial class SettingsViewModel
    {
        private readonly IUiDispatcher _dispatcher;
        private CancellationTokenSource? _gpuSupportStop;

        /// <summary>Whether this system can have GPU support installed (Windows or Linux x64, not built with CUDA).</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanInstallGpuSupport), nameof(CanRemoveGpuSupport))]
        private bool _isGpuSupportOffered;

        /// <summary>One sentence on where GPU support stands, or how far an install has got.</summary>
        [ObservableProperty]
        private string _gpuSupportStatus = string.Empty;

        /// <summary>Whether GPU support is downloading or installing now.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanInstallGpuSupport), nameof(CanRemoveGpuSupport))]
        [NotifyCanExecuteChangedFor(nameof(InstallGpuSupportCommand), nameof(CancelGpuSupportCommand), nameof(RemoveGpuSupportCommand))]
        private bool _isGpuSupportInstalling;

        /// <summary>How far the current step is, from 0 to 100.</summary>
        [ObservableProperty]
        private double _gpuSupportProgress;

        /// <summary>The state found last.</summary>
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(CanInstallGpuSupport), nameof(CanRemoveGpuSupport), nameof(GpuSupportNeedsRestart))]
        [NotifyCanExecuteChangedFor(nameof(InstallGpuSupportCommand), nameof(RemoveGpuSupportCommand))]
        private GpuSupportState _gpuSupportState = GpuSupportState.NotApplicable;

        /// <summary>The download and installed sizes, such as "2.9 GB download, 4.4 GB once installed".</summary>
        public string GpuSupportSize
        {
            get
            {
                GpuPackInfo? pack = GpuSupport.Pack;
                return pack == null
                    ? string.Empty
                    : GpuSupport.FormatBytes(pack.DownloadBytes) + " download, " + GpuSupport.FormatBytes(pack.InstalledBytes) + " once installed";
            }
        }

        /// <summary>The install button's text, with the download size.</summary>
        public string GpuSupportInstallLabel
        {
            get
            {
                GpuPackInfo? pack = GpuSupport.Pack;
                return pack == null ? "Download GPU support" : "Download GPU support (" + GpuSupport.FormatBytes(pack.DownloadBytes) + ")";
            }
        }

        /// <summary>Whether the install button applies.</summary>
        public bool CanInstallGpuSupport
        {
            get { return IsGpuSupportOffered && !IsGpuSupportInstalling && GpuSupportState == GpuSupportState.NotInstalled; }
        }

        /// <summary>Whether the remove button applies.</summary>
        public bool CanRemoveGpuSupport
        {
            get
            {
                return IsGpuSupportOffered && !IsGpuSupportInstalling
                    && GpuSupportState != GpuSupportState.NotInstalled
                    && GpuSupportState != GpuSupportState.NotApplicable
                    && GpuSupportState != GpuSupportState.BuiltIn;
            }
        }

        /// <summary>Whether GPU support is installed but Prima must restart to use it.</summary>
        public bool GpuSupportNeedsRestart
        {
            get { return GpuSupportState == GpuSupportState.Installed || GpuSupportState == GpuSupportState.TooLate; }
        }

        /// <summary>
        /// Finds where GPU support stands again.
        /// </summary>
        public void RefreshGpuSupport()
        {
            GpuSupportState state = GpuSupport.Check();
            IsGpuSupportOffered = state != GpuSupportState.NotApplicable && state != GpuSupportState.BuiltIn;
            GpuSupportState = state;
            if (!IsGpuSupportInstalling) GpuSupportStatus = GpuSupport.Describe(state);
        }

        [RelayCommand(CanExecute = nameof(CanInstallGpuSupport))]
        private async Task InstallGpuSupport()
        {
            GpuPackInfo? pack = GpuSupport.Pack;
            if (pack == null) return;

            using (CancellationTokenSource stop = new CancellationTokenSource())
            {
                _gpuSupportStop = stop;
                IsGpuSupportInstalling = true;
                GpuSupportProgress = 0;
                GpuSupportStatus = "Starting the download...";
                Progress<GpuPackProgress> progress = new Progress<GpuPackProgress>(value => _dispatcher.Post(() =>
                {
                    if (!IsGpuSupportInstalling) return;
                    GpuSupportProgress = value.Fraction * 100;
                    GpuSupportStatus = value.ToString();
                }));

                string? failure = null;
                try
                {
                    GpuPackInstaller installer = new GpuPackInstaller(pack, GpuSupport.Root);
                    await Task.Run(() => installer.InstallAsync(progress, stop.Token), stop.Token);
                }
                catch (OperationCanceledException)
                {
                    failure = "Stopped. Download GPU support again to resume where it stopped.";
                }
                catch (GpuPackException ex)
                {
                    failure = ex.Message;
                }
                catch (System.IO.IOException ex)
                {
                    failure = "GPU support could not be installed: " + ex.Message;
                }
                catch (UnauthorizedAccessException ex)
                {
                    failure = "GPU support could not be installed: " + ex.Message;
                }
                finally
                {
                    _gpuSupportStop = null;
                }

                _dispatcher.Post(() =>
                {
                    IsGpuSupportInstalling = false;
                    GpuSupportProgress = 0;
                    RefreshGpuSupport();
                    if (failure != null) GpuSupportStatus = failure;
                });
            }
        }

        private bool CanCancelGpuSupport()
        {
            return IsGpuSupportInstalling;
        }

        [RelayCommand(CanExecute = nameof(CanCancelGpuSupport))]
        private void CancelGpuSupport()
        {
            _gpuSupportStop?.Cancel();
        }

        [RelayCommand(CanExecute = nameof(CanRemoveGpuSupport))]
        private async Task RemoveGpuSupport()
        {
            GpuPackInfo? pack = GpuSupport.Pack;
            if (pack == null) return;
            bool sure = await _dialogService.ShowConfirmAsync(
                "Remove GPU support?",
                "Prima will train on the CPU after it restarts. You can download GPU support again at any time.");
            if (!sure) return;

            try
            {
                long freed = new GpuPackInstaller(pack, GpuSupport.Root).Remove();
                RefreshGpuSupport();
                GpuSupportStatus = "Removed; " + GpuSupport.FormatBytes(freed) + " freed. Restart Prima to go back to the CPU build.";
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException)
            {
                // On Windows the files of the pack in use stay locked until Prima closes.
                GpuSupportStatus = "GPU support could not be removed while Prima is using it: " + ex.Message
                    + ". Close Prima and run 'prima gpu remove'.";
            }
        }
    }
}
