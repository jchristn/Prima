namespace Prima.Cli
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.Linq;
    using System.Text.RegularExpressions;
    using Prima.Core;

    /// <summary>
    /// Turns the progress messages emitted by <see cref="LanguageModel.Train(TextDataLoader, Action{string}, System.Threading.CancellationToken, int)"/>
    /// into a readable display: a live bar with rate, ETA and GPU temperature on terminals, and
    /// newline-only, low-frequency lines when output is redirected.
    /// </summary>
    internal sealed class TrainingProgress
    {
        private static readonly Regex FileProgress = new Regex(
            @"^\s*\[(?<i>\d+)/(?<n>\d+)\]\s+(?<name>.+?)\s+\|(?:\s+(?<bytes>[\d,]+)\s+bytes\s+\|)?\s+(?<seq>[\d,]+)\s+seq\s+\|\s+(?<b>[\d,]+)/(?<t>[\d,]+)\s+\((?<p>[^)]*)\)(?:\s+\|\s+loss:\s+(?<loss>[-\d.]+))?",
            RegexOptions.Compiled);

        private static readonly Regex EpochStart = new Regex(@"^Epoch (?<e>\d+)/(?<n>\d+)$", RegexOptions.Compiled);
        private static readonly Regex EpochDone = new Regex(@"^\s*Epoch (?<e>\d+) complete - Average Loss: (?<loss>[-\d.]+)", RegexOptions.Compiled);
        private static readonly Regex Found = new Regex(@"^Found (?<n>\d+) (?<what>.+)$", RegexOptions.Compiled);

        private readonly int _batchSize;
        private readonly int _contextSize;
        private readonly GpuMonitor? _monitor;
        private readonly SafetySettings? _safety;
        private readonly Stopwatch _run = Stopwatch.StartNew();
        private readonly Stopwatch _epoch = new Stopwatch();
        private readonly Stopwatch _file = new Stopwatch();
        private readonly List<double> _epochLosses = new List<double>();
        private readonly List<TimeSpan> _epochDurations = new List<TimeSpan>();

        private bool _inInitBlock;
        private int _totalEpochs;
        private int _currentEpoch;
        private string? _currentFileKey;
        private long _fileStart;
        private TimeSpan _lastPlainEmit;
        private long _totalBatches;

        public TrainingProgress(int batchSize, int contextSize, int totalEpochs, GpuMonitor? monitor, SafetySettings? safety)
        {
            _batchSize = Math.Max(1, batchSize);
            _contextSize = Math.Max(1, contextSize);
            _totalEpochs = totalEpochs;
            _monitor = monitor != null && monitor.IsSupported ? monitor : null;
            _safety = safety;
        }

        public IReadOnlyList<double> EpochLosses => _epochLosses;

        public bool Cancelled { get; private set; }

        public TimeSpan Elapsed => _run.Elapsed;

        public long TotalBatches => _totalBatches;

        /// <summary>True when Prima.Core reported that the safety governor stopped training.</summary>
        public bool SafetyStopped { get; private set; }

        /// <summary>
        /// Optional safety governor; when set, the live line shows its latest reading (GPU/CPU temperature or
        /// thermal pressure) instead of polling nvidia-smi separately.
        /// </summary>
        public SafetyGovernor? Governor { get; set; }

        /// <summary>Callback to pass to LanguageModel.Train.</summary>
        public void Handle(string message)
        {
            if (message == null)
            {
                return;
            }

            if (message.StartsWith("\r", StringComparison.Ordinal))
            {
                HandleFileProgress(message.Substring(1).TrimEnd('\n'), message.EndsWith("\n", StringComparison.Ordinal));
                return;
            }

            if (message.StartsWith("Initializing training", StringComparison.Ordinal))
            {
                _inInitBlock = true;
                return;
            }

            if (_inInitBlock)
            {
                if (message.Length == 0)
                {
                    _inInitBlock = false;
                }

                return;
            }

            if (message.Length == 0 || message == "Training complete.")
            {
                return;
            }

            if (message.StartsWith("Training stopped for safety", StringComparison.Ordinal))
            {
                // The governor's events already explained what happened.
                SafetyStopped = true;
                return;
            }

            if (message == "Training canceled.")
            {
                // The Ctrl-C handler already told the user; the final summary reports the outcome.
                Cancelled = true;
                return;
            }

            Match match = Found.Match(message);
            if (match.Success)
            {
                Ui.Line($"{Ui.Dim(Ui.Arrow)} Found {match.Groups["n"].Value} {match.Groups["what"].Value}");
                return;
            }

            match = EpochStart.Match(message);
            if (match.Success)
            {
                _currentEpoch = int.Parse(match.Groups["e"].Value, CultureInfo.InvariantCulture);
                _totalEpochs = int.Parse(match.Groups["n"].Value, CultureInfo.InvariantCulture);
                _epoch.Restart();
                string eta = string.Empty;
                if (_epochDurations.Count > 0)
                {
                    TimeSpan average = TimeSpan.FromTicks((long)_epochDurations.ConvertAll(d => d.Ticks).Average());
                    TimeSpan remaining = TimeSpan.FromTicks(average.Ticks * (_totalEpochs - _currentEpoch + 1));
                    eta = Ui.Dim($"  {Ui.Dot} elapsed {Ui.Duration(_run.Elapsed)} {Ui.Dot} about {Ui.Duration(remaining)} left");
                }

                Ui.Line();
                Ui.Line($"{Ui.Bold($"Epoch {_currentEpoch}/{_totalEpochs}")}{eta}");
                return;
            }

            match = EpochDone.Match(message);
            if (match.Success)
            {
                double loss = double.Parse(match.Groups["loss"].Value, CultureInfo.InvariantCulture);
                _epoch.Stop();
                _epochDurations.Add(_epoch.Elapsed);
                string delta = string.Empty;
                if (_epochLosses.Count > 0)
                {
                    double change = loss - _epochLosses[_epochLosses.Count - 1];
                    delta = change <= 0
                        ? "  " + Ui.Green($"{Ui.Down} {Math.Abs(change):F4}")
                        : "  " + Ui.Yellow($"{Ui.Up} {change:F4}");
                }

                _epochLosses.Add(loss);
                Ui.Line($"  {Ui.Dim("epoch loss")} {Ui.Bold(loss.ToString("F4", CultureInfo.InvariantCulture))}{delta}  {Ui.Dim(Ui.Dot + " " + Ui.Duration(_epoch.Elapsed))}");
                return;
            }

            if (message.Contains("skipped (too short)", StringComparison.Ordinal))
            {
                Ui.Line(Ui.Dim("  " + message.Trim() + " (shorter than one context window)"));
                return;
            }

            Ui.Line(message);
        }

        /// <summary>Removes the live line, if any.</summary>
        public void Finish() => Ui.ClearLive();

        private void HandleFileProgress(string body, bool completed)
        {
            Match match = FileProgress.Match(body);
            if (!match.Success)
            {
                if (completed)
                {
                    Ui.Line(body);
                }
                else
                {
                    Ui.Live(body);
                }

                return;
            }

            string index = match.Groups["i"].Value;
            string count = match.Groups["n"].Value;
            string name = match.Groups["name"].Value;
            long done = ParseLong(match.Groups["b"].Value);
            long total = Math.Max(1, ParseLong(match.Groups["t"].Value));
            string key = $"{_currentEpoch}:{index}:{name}";

            if (key != _currentFileKey)
            {
                _currentFileKey = key;
                _fileStart = done; // Above 0 when a resumed run starts partway through a file.
                _file.Restart();
                _lastPlainEmit = TimeSpan.Zero;
            }

            double seconds = Math.Max(0.001, _file.Elapsed.TotalSeconds);
            double batchesPerSecond = (done - _fileStart) / seconds;
            double tokensPerSecond = batchesPerSecond * _batchSize * _contextSize;
            string fileLabel = $"[{index}/{count}] {name}";

            if (completed)
            {
                _totalBatches += done - _fileStart;
                string loss = match.Groups["loss"].Success ? match.Groups["loss"].Value : "-";
                Ui.Line(
                    $"  {Ui.Green(Ui.Check)} {fileLabel}  {Ui.Dim($"{done - _fileStart:N0} batches")}  loss {Ui.Bold(loss)}  " +
                    Ui.Dim($"{Ui.Duration(_file.Elapsed)} {Ui.Dot} {Ui.Count(tokensPerSecond)} tok/s"));
                return;
            }

            double fraction = Math.Min(1.0, done / (double)total);
            string liveLoss = match.Groups["loss"].Success ? $"loss {match.Groups["loss"].Value} {Ui.Dot} " : string.Empty;
            string eta = batchesPerSecond > 0 && done > 0
                ? Ui.Duration(TimeSpan.FromSeconds(Math.Max(0, total - done) / batchesPerSecond))
                : "--:--";
            string counts = $"{done:N0}/{total:N0}";
            string gpu = GpuReading();

            if (Ui.Interactive)
            {
                Ui.Live(
                    $"  {Ui.Cyan(fileLabel)}  {Ui.Bar(fraction, 24)} {fraction * 100,3:0}%  " +
                    Ui.Dim($"{liveLoss}{counts} {Ui.Dot} {batchesPerSecond:0.0} batch/s {Ui.Dot} {Ui.Count(tokensPerSecond)} tok/s {Ui.Dot} ETA {eta}") + gpu);
                return;
            }

            // Redirected output: no carriage returns; emit a plain line at most every 30 seconds per file.
            if (done > 0 && _file.Elapsed - _lastPlainEmit >= TimeSpan.FromSeconds(30))
            {
                _lastPlainEmit = _file.Elapsed;
                Ui.Line($"    {fileLabel} {fraction * 100:0}% {liveLoss}{counts} {Ui.Dot} {batchesPerSecond:0.0} batch/s {Ui.Dot} ETA {eta}{Ui.StripAnsi(gpu)}");
            }
        }

        private string GpuReading()
        {
            HardwareTelemetrySnapshot? snapshot = Governor?.LastSnapshot;
            if (snapshot != null)
            {
                string reading = snapshot.HasTemperature
                    ? $"{snapshot.DeviceLabel} {snapshot.TemperatureCelsius!.Value:0}°C"
                    : $"{snapshot.DeviceLabel} {snapshot.ThermalPressure.ToString().ToLowerInvariant()}";
                string colored = Governor!.State switch
                {
                    ThermalState.Shutdown or ThermalState.Critical or ThermalState.Throttling => Ui.Red(reading),
                    ThermalState.Warning => Ui.Yellow(reading),
                    _ => Ui.Green(reading),
                };
                if (Governor.State == ThermalState.Throttling)
                {
                    colored += Ui.Red(" throttled");
                }

                return Ui.Dim($" {Ui.Dot} ") + colored;
            }

            if (_monitor == null)
            {
                return string.Empty;
            }

            GpuMetrics? metrics = _monitor.CurrentMetrics;
            if (!metrics.HasValue)
            {
                return string.Empty;
            }

            int temperature = metrics.Value.TemperatureCelsius;
            string text = $"GPU {temperature}°C";
            if (_safety != null && _safety.ThermalProtectionEnabled)
            {
                if (temperature >= _safety.ThrottleTemperature)
                {
                    text = Ui.Red(text);
                }
                else if (temperature >= _safety.WarningTemperature)
                {
                    text = Ui.Yellow(text);
                }
                else
                {
                    text = Ui.Green(text);
                }
            }

            return Ui.Dim($" {Ui.Dot} ") + text;
        }

        private static long ParseLong(string value)
        {
            return long.TryParse(value.Replace(",", string.Empty), NumberStyles.Integer, CultureInfo.InvariantCulture, out long result) ? result : 0;
        }
    }
}
