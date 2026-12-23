namespace Prima.Tui.Screens
{
    using System;
    using Prima.Tui.Pages;
    using Prima.Tui.Services;
    using Prima.Workbench.Models;
    using Prima.Workbench.ViewModels;

    /// <summary>
    /// Appearance, folders, device, safety and limits.
    /// </summary>
    public sealed class SettingsScreen : Page
    {
        private bool _Limits;
        private bool _Generation;

        /// <summary>
        /// Initializes a new instance of the <see cref="SettingsScreen"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="vm">The view model.</param>
        /// <param name="appearance">Applies the theme.</param>
        public SettingsScreen(UiContext ui, SettingsViewModel vm, TuiAppearanceService appearance)
            : base(ui, "settings", vm)
        {
            ArgumentNullException.ThrowIfNull(vm);
            ArgumentNullException.ThrowIfNull(appearance);
            ScreenAction save = Command("settings.save", vm.SaveSettingsCommand).On("ctrl+s").AsPrimary();
            Section(null);
            Note("settings.intro");
            Buttons(save, Command("settings.reset", vm.ResetToDefaultsCommand));

            Section("settings.appearance");
            Pick("settings.theme", () => vm.ThemeOptions, () => vm.Theme, value =>
            {
                appearance.ReleaseOverride();
                vm.Theme = value;
                appearance.SetTheme(value);
            });
            Pick("settings.accent", () => vm.AccentColorOptions, () => vm.AccentColor, value => vm.AccentColor = value).Enabled = () => !vm.ThemeHasOwnAccent;
            Message(() => vm.AccentColorDescription, Tone.Muted, () => vm.ThemeHasOwnAccent);
            Pick("settings.fontsize", () => vm.FontSizeOptions, () => vm.FontSize, value => vm.FontSize = value);

            AddStorage(vm);
            AddDevice(vm);
            AddSafety(vm);
            AddWork(vm);

            Section("settings.backup");
            Note("settings.backup.text");
            Buttons(
                Command("settings.export", vm.ExportSettingsCommand),
                Command("settings.import", vm.ImportSettingsCommand),
                Command("settings.folder", vm.OpenSettingsFolderCommand),
                Command("settings.reload", vm.LoadSettingsCommand).On("f5"));

            Section("settings.about");
            Facts(() => new LabeledValue[]
            {
                Fact("settings.version", CommandLine.Version),
                Fact("settings.runtime", vm.DotNetVersion),
                Fact("settings.system", vm.OsDescription),
                Fact("settings.path", vm.SettingsPath)
            });
            Gap();
            Buttons(save);
        }

        private void AddStorage(SettingsViewModel vm)
        {
            Section("settings.storage");
            Text("settings.models", () => vm.ModelLibraryPath, value => vm.ModelLibraryPath = value).Problem = () => vm.IsModelLibraryPathValid ? null : vm.ModelLibraryPathValidation;
            Buttons(Command("settings.models.browse", vm.BrowseModelLibraryPathCommand));
            Text("settings.data", () => vm.DataLibraryPath, value => vm.DataLibraryPath = value).Problem = () => vm.IsDataLibraryPathValid ? null : vm.DataLibraryPathValidation;
            Buttons(Command("settings.data.browse", vm.BrowseDataLibraryPathCommand));
            TextRow export = Text("settings.exports", () => vm.ExportPath, value => vm.ExportPath = value);
            export.Problem = () => vm.IsExportPathValid ? null : vm.ExportPathValidation;
            export.Placeholder = Ui.Text["settings.exports.none"];
            Buttons(Command("settings.exports.browse", vm.BrowseExportPathCommand));
            TextRow checkpoints = Text("settings.checkpoints", () => vm.CheckpointPath, value => vm.CheckpointPath = value);
            checkpoints.Problem = () => vm.IsCheckpointPathValid ? null : vm.CheckpointPathValidation;
            checkpoints.Placeholder = Ui.Text["settings.checkpoints.none"];
            Buttons(
                Command("settings.checkpoints.browse", vm.BrowseCheckpointPathCommand),
                Command("settings.checkpoints.clear", vm.ClearCheckpointPathCommand));
        }

        private void AddDevice(SettingsViewModel vm)
        {
            Section("settings.device");
            Note("settings.detecting", Tone.Accent, () => vm.IsDetectingDevice);
            Facts(
                () => new LabeledValue[]
                {
                    Fact("monitor.name", vm.DetectedDeviceName),
                    Fact("monitor.status", vm.DetectedDeviceStatus),
                    Fact("monitor.memory", vm.DetectedDeviceMemory),
                    Fact("monitor.temperature", vm.DetectedDeviceTemperature),
                    Fact("settings.cuda", Ui.Text[vm.IsCudaAvailable ? "settings.available" : "settings.unavailable"])
                },
                () => !vm.IsDetectingDevice);
            Message(() => vm.DeviceTestResult, Tone.Accent, () => !string.IsNullOrEmpty(vm.DeviceTestResult));
            Buttons(
                Command("training.checkdevices", vm.DetectDevicesCommand),
                Command("settings.test", vm.TestDeviceCommand));
            Facts(
                () => new LabeledValue[] { Fact("settings.gpupack", vm.GpuSupportStatus) },
                () => vm.IsGpuSupportOffered);
            Buttons(
                Command("settings.gpupack.install", vm.InstallGpuSupportCommand),
                Command("settings.gpupack.cancel", vm.CancelGpuSupportCommand),
                Command("settings.gpupack.remove", vm.RemoveGpuSupportCommand)).Visible = () => vm.IsGpuSupportOffered;
            Pick("settings.preferred", () => vm.DeviceOptions, () => vm.DefaultDevice, value => vm.DefaultDevice = value);
            Number("settings.gpumemory", () => vm.MinimumGpuMemoryMb, value => vm.MinimumGpuMemoryMb = (int)value, 256, 32768, 256);
            Toggle("settings.forcecpu", () => vm.ForceCpu, on => vm.ForceCpu = on);
        }

        private void AddSafety(SettingsViewModel vm)
        {
            Section("settings.safety");
            Pick("settings.safetymode", () => vm.SafetyModeOptions, () => vm.DefaultSafetyMode, value => vm.DefaultSafetyMode = value);
            Message(() => vm.SafetyModeDescription, Tone.Muted);
            Toggle("settings.eco", () => vm.EnableEcoMode, on => vm.EnableEcoMode = on);
            Toggle("settings.thermallog", () => vm.EnableThermalLogging, on => vm.EnableThermalLogging = on);
            Toggle("settings.limits", () => _Limits, on => _Limits = on).Expander = true;
            Func<bool> open = () => _Limits;
            Number("settings.warn", () => vm.WarningTemperature, value => vm.WarningTemperature = (int)value, 50, 100).Visible = open;
            Number("settings.slow", () => vm.ThrottleTemperature, value => vm.ThrottleTemperature = (int)value, 50, 100).Visible = open;
            Number("settings.pause", () => vm.CriticalTemperature, value => vm.CriticalTemperature = (int)value, 50, 100).Visible = open;
            Number("settings.stop", () => vm.ShutdownTemperature, value => vm.ShutdownTemperature = (int)value, 50, 105).Visible = open;
            Buttons(Command("settings.checklimits", vm.ValidateTemperaturesCommand)).Visible = open;
        }

        private void AddWork(SettingsViewModel vm)
        {
            Section("settings.work");
            Number("settings.interval", () => vm.CheckpointIntervalMinutes, value => vm.CheckpointIntervalMinutes = (int)value, 1, 120);
            Toggle("settings.checkpointhot", () => vm.AutoCheckpointOnThermalPause, on => vm.AutoCheckpointOnThermalPause = on);
            Toggle("settings.resume", () => vm.ResumeFromCheckpoint, on => vm.ResumeFromCheckpoint = on);
            Toggle("settings.generation", () => _Generation, on => _Generation = on).Expander = true;
            Func<bool> open = () => _Generation;
            Toggle("settings.ratelimit", () => vm.EnableRateLimiting, on => vm.EnableRateLimiting = on).Visible = open;
            Number("settings.maxspeed", () => vm.MaxTokensPerSecond, value => vm.MaxTokensPerSecond = (int)value, 1, 10000, 10).Visible = open;
            Number("settings.timeout", () => vm.GenerationTimeoutSeconds, value => vm.GenerationTimeoutSeconds = (int)value, 10, 3600, 10).Visible = open;
        }
    }
}
