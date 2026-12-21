namespace Prima.Tui.Screens
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using Prima.Tui.Pages;
    using Prima.Tui.Text;
    using Prima.Workbench.Data;
    using Prima.Workbench.Models;
    using Prima.Workbench.ViewModels;

    /// <summary>
    /// The device and its temperature history.
    /// </summary>
    public sealed class MonitorScreen : Page
    {
        private readonly GpuMonitorViewModel _Monitor;
        private string _From = string.Empty;
        private string _To = string.Empty;

        /// <summary>
        /// Initializes a new instance of the <see cref="MonitorScreen"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="vm">The view model.</param>
        public MonitorScreen(UiContext ui, GpuMonitorViewModel vm)
            : base(ui, "monitor", vm)
        {
            ArgumentNullException.ThrowIfNull(vm);
            _Monitor = vm;
            AddDevice(vm);
            AddLog(vm);
        }

        /// <inheritdoc/>
        public override bool GoBack()
        {
            if (!_Monitor.IsFullLogOpen)
            {
                return false;
            }

            _Monitor.CloseFullLogCommand.Execute(null);
            return true;
        }

        private void AddDevice(GpuMonitorViewModel vm)
        {
            Func<bool> overview = () => !vm.IsFullLogOpen;
            Section("monitor.device", overview);
            Facts(() => new LabeledValue[]
            {
                Fact("monitor.name", vm.DeviceName),
                Fact("monitor.status", vm.IsGpuAvailable ? vm.Status : vm.DeviceCaption),
                Fact("monitor.cpu", vm.IsGpuAvailable ? string.Empty : Ui.Text.Format("monitor.cpu.value", vm.CpuUsagePercent, vm.CpuThreadCount)),
                Fact("monitor.safety", vm.ActiveSafetyMode),
                Fact("monitor.safety.text", vm.SafetyModeDescription)
            });
            Message(() => vm.CpuModeWarning, Tone.Warning, () => vm.IsCpuOnlyMode);
            Note("monitor.apple", Tone.Muted, () => vm.IsAppleGpu);
            Func<bool> gpu = () => vm.IsGpuAvailable;
            Add(new ProgressRow(Ui, Ui.Text["monitor.temperature"], () => vm.TemperaturePercent, () => $"{vm.Temperature}°C") { Visible = gpu, BarTone = () => vm.Temperature >= 80 ? Tone.Error : vm.Temperature >= 70 ? Tone.Warning : Tone.Success });
            Add(new ProgressRow(Ui, Ui.Text["monitor.utilization"], () => vm.Utilization, () => $"{vm.Utilization}%") { Visible = gpu });
            Add(new ProgressRow(Ui, Ui.Text["monitor.memory"], () => vm.MemoryUsagePercent, () => DisplayFormat.Bytes(Ui.Text, vm.MemoryUsed) + " / " + DisplayFormat.Bytes(Ui.Text, vm.MemoryTotal)) { Visible = gpu });
            Add(new ProgressRow(Ui, Ui.Text["monitor.power"], () => vm.PowerLimit > 0 ? 100.0 * vm.PowerDraw / vm.PowerLimit : 0, () => $"{vm.PowerDraw} W") { Visible = () => vm.IsGpuAvailable && vm.PowerDraw > 0 });
            Section("monitor.history", () => overview() && vm.IsGpuAvailable);
            Add(new ChartRow(Ui, () => vm.MetricsHistory.Select(metrics => (double)metrics.TemperatureCelsius).ToList(), "0") { Placeholder = Ui.Text["monitor.history.none"] });

            Section("monitor.events", overview);
            AddEvents(() => vm.RecentEvents, "monitor.events.none");
            Buttons(
                Command("action.refresh", vm.LoadRecentEventsCommand).On("f5").When(overview),
                Command("monitor.log", vm.ViewFullLogCommand).When(overview),
                Command("monitor.settings", vm.NavigateToSettingsCommand).When(overview));
        }

        private void AddLog(GpuMonitorViewModel vm)
        {
            Func<bool> open = () => vm.IsFullLogOpen;
            Section("monitor.fulllog", open);
            Pick("monitor.severity", () => vm.SeverityFilterOptions, () => vm.SelectedSeverityFilter, value => vm.SelectedSeverityFilter = value);
            TextRow from = Text("monitor.from", () => _From, value => { _From = value; vm.StartDateFilter = Parse(value); }, "vm.StartDateFilter");
            from.Placeholder = Ui.Text["monitor.date.none"];
            from.Problem = () => Problem(_From);
            TextRow to = Text("monitor.to", () => _To, value => { _To = value; vm.EndDateFilter = Parse(value); }, "vm.EndDateFilter");
            to.Placeholder = Ui.Text["monitor.date.none"];
            to.Problem = () => Problem(_To);
            Buttons(
                Command("monitor.apply", vm.ApplyLogFiltersCommand).When(open),
                Do("monitor.reset", () =>
                {
                    _From = string.Empty;
                    _To = string.Empty;
                    vm.ClearLogFiltersCommand.Execute(null);
                }).When(open),
                Command("monitor.export", vm.ExportLogCommand).When(open),
                Command("action.close", vm.CloseFullLogCommand).When(open));
            Message(() => Ui.Text.Format("monitor.count", vm.FullLogCount), Tone.Muted);
            AddEvents(() => vm.FullLogEvents, "monitor.events.none").Fill = true;
        }

        private ListRow<ThermalEvent> AddEvents(Func<IReadOnlyList<ThermalEvent>> events, string emptyKey)
        {
            return Add(new ListRow<ThermalEvent>(
                Ui,
                events,
                new ListColumn<ThermalEvent>[]
                {
                    new ListColumn<ThermalEvent>(Ui.Text["column.time"], 17, item => Local(item.Timestamp).ToString("g", Ui.Text.Culture)),
                    new ListColumn<ThermalEvent>(Ui.Text["column.severity"], 11, item => item.Severity) { Tone = item => item.Severity == "critical" ? Tone.Error : item.Severity == "normal" ? Tone.Success : Tone.Warning },
                    new ListColumn<ThermalEvent>(Ui.Text["column.temperature"], 6, item => $"{item.Temperature}°C") { AlignRight = true },
                    new ListColumn<ThermalEvent>(Ui.Text["column.event"], 0, item => item.Action)
                })
            {
                EmptyText = () => Ui.Text[emptyKey]
            });
        }

        private static DateTime Local(DateTime time)
        {
            return time.Kind == DateTimeKind.Local ? time : DateTime.SpecifyKind(time, DateTimeKind.Utc).ToLocalTime();
        }

        private static DateTime? Parse(string text)
        {
            return DateTime.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date) ? date : null;
        }

        private string? Problem(string text)
        {
            return text.Length == 0 || Parse(text) != null ? null : Ui.Text["monitor.date.problem"];
        }
    }
}
