namespace Prima.Core
{
    using System;
    using System.IO;
    using System.Text;

    /// <summary>
    /// Types of thermal events that can be logged.
    /// </summary>
    public enum ThermalEventType
    {
        /// <summary>Warning temperature reached.</summary>
        Warning,
        /// <summary>Throttling started.</summary>
        ThrottleStart,
        /// <summary>Throttling ended.</summary>
        ThrottleEnd,
        /// <summary>Critical temperature reached, pausing.</summary>
        Critical,
        /// <summary>Emergency shutdown triggered.</summary>
        Shutdown,
        /// <summary>Cooldown started.</summary>
        CooldownStart,
        /// <summary>Cooldown ended.</summary>
        CooldownEnd,
        /// <summary>Checkpoint saved due to thermal event.</summary>
        ThermalCheckpoint,
        /// <summary>Information message.</summary>
        Info
    }

    /// <summary>
    /// A thermal event record.
    /// </summary>
    public readonly struct ThermalEvent
    {
        /// <summary>Gets the timestamp of the event.</summary>
        public DateTime Timestamp { get; }
        /// <summary>Gets the event type.</summary>
        public ThermalEventType EventType { get; }
        /// <summary>Gets the GPU temperature at the time of the event.</summary>
        public int TemperatureCelsius { get; }
        /// <summary>Gets the power draw at the time of the event.</summary>
        public float PowerDrawWatts { get; }
        /// <summary>Gets the action taken in response to the event.</summary>
        public string ActionTaken { get; }
        /// <summary>Gets the current epoch number.</summary>
        public int Epoch { get; }
        /// <summary>Gets the current batch number.</summary>
        public int Batch { get; }

        /// <summary>
        /// Creates a new thermal event.
        /// </summary>
        public ThermalEvent(
            ThermalEventType eventType,
            int temperatureCelsius,
            float powerDrawWatts,
            string actionTaken,
            int epoch = 0,
            int batch = 0)
        {
            Timestamp = DateTime.UtcNow;
            EventType = eventType;
            TemperatureCelsius = temperatureCelsius;
            PowerDrawWatts = powerDrawWatts;
            ActionTaken = actionTaken;
            Epoch = epoch;
            Batch = batch;
        }

        /// <summary>
        /// Formats the event as a log line.
        /// </summary>
        public string ToLogLine()
        {
            return $"[{Timestamp:yyyy-MM-dd HH:mm:ss}] [{EventType}] {TemperatureCelsius}°C {PowerDrawWatts:F1}W E{Epoch}B{Batch} {ActionTaken}";
        }
    }

    /// <summary>
    /// Statistics for thermal events during a training run.
    /// </summary>
    public class ThermalStatistics
    {
        /// <summary>Gets or sets the minimum temperature observed.</summary>
        public int MinTemperature { get; set; } = int.MaxValue;
        /// <summary>Gets or sets the maximum temperature observed.</summary>
        public int MaxTemperature { get; set; } = int.MinValue;
        /// <summary>Gets or sets the sum of temperatures for averaging.</summary>
        public long TemperatureSum { get; set; }
        /// <summary>Gets or sets the count of temperature readings.</summary>
        public int TemperatureCount { get; set; }
        /// <summary>Gets or sets the number of warning events.</summary>
        public int WarningCount { get; set; }
        /// <summary>Gets or sets the number of throttle events.</summary>
        public int ThrottleCount { get; set; }
        /// <summary>Gets or sets the number of critical events.</summary>
        public int CriticalCount { get; set; }
        /// <summary>Gets or sets the total time spent throttling in seconds.</summary>
        public double TotalThrottleTimeSeconds { get; set; }
        /// <summary>Gets or sets the peak power draw observed.</summary>
        public float PeakPowerDrawWatts { get; set; }
        /// <summary>Gets or sets the sum of power readings for averaging.</summary>
        public double PowerSum { get; set; }
        /// <summary>Gets or sets the count of power readings.</summary>
        public int PowerCount { get; set; }
        /// <summary>Gets or sets the timestamp when throttling started.</summary>
        public DateTime? ThrottleStartTime { get; set; }

        /// <summary>Gets the average temperature.</summary>
        public float AverageTemperature =>
            TemperatureCount > 0 ? (float)TemperatureSum / TemperatureCount : 0;

        /// <summary>Gets the average power draw.</summary>
        public float AveragePowerDraw =>
            PowerCount > 0 ? (float)(PowerSum / PowerCount) : 0;

        /// <summary>
        /// Records a temperature reading.
        /// </summary>
        public void RecordTemperature(int temperature)
        {
            if (temperature < MinTemperature)
            {
                MinTemperature = temperature;
            }

            if (temperature > MaxTemperature)
            {
                MaxTemperature = temperature;
            }

            TemperatureSum += temperature;
            TemperatureCount++;
        }

        /// <summary>
        /// Records a power reading.
        /// </summary>
        public void RecordPower(float power)
        {
            if (power > PeakPowerDrawWatts)
            {
                PeakPowerDrawWatts = power;
            }

            PowerSum += power;
            PowerCount++;
        }

        /// <summary>
        /// Marks the start of throttling.
        /// </summary>
        public void StartThrottling()
        {
            if (ThrottleStartTime == null)
            {
                ThrottleStartTime = DateTime.UtcNow;
                ThrottleCount++;
            }
        }

        /// <summary>
        /// Marks the end of throttling and records the duration.
        /// </summary>
        public void EndThrottling()
        {
            if (ThrottleStartTime.HasValue)
            {
                TotalThrottleTimeSeconds += (DateTime.UtcNow - ThrottleStartTime.Value).TotalSeconds;
                ThrottleStartTime = null;
            }
        }

        /// <summary>
        /// Gets a summary of the thermal statistics.
        /// </summary>
        public string GetSummary()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Thermal Statistics:");
            sb.AppendLine($"  Temperature: Min={MinTemperature}°C Max={MaxTemperature}°C Avg={AverageTemperature:F1}°C");
            sb.AppendLine($"  Power: Peak={PeakPowerDrawWatts:F1}W Avg={AveragePowerDraw:F1}W");
            sb.AppendLine($"  Events: Warnings={WarningCount} Throttles={ThrottleCount} Critical={CriticalCount}");
            sb.AppendLine($"  Time throttled: {TotalThrottleTimeSeconds:F1} seconds");
            return sb.ToString();
        }

        /// <summary>
        /// Resets all statistics.
        /// </summary>
        public void Reset()
        {
            MinTemperature = int.MaxValue;
            MaxTemperature = int.MinValue;
            TemperatureSum = 0;
            TemperatureCount = 0;
            WarningCount = 0;
            ThrottleCount = 0;
            CriticalCount = 0;
            TotalThrottleTimeSeconds = 0;
            PeakPowerDrawWatts = 0;
            PowerSum = 0;
            PowerCount = 0;
            ThrottleStartTime = null;
        }
    }

    /// <summary>
    /// Logs thermal events to a file and tracks statistics.
    /// </summary>
    public sealed class ThermalLogger : IDisposable
    {
        private readonly string? _logFilePath;
        private readonly Action<string>? _consoleCallback;
        private readonly object _lock = new();
        private StreamWriter? _logWriter;
        private bool _disposed;

        /// <summary>
        /// Gets the thermal statistics for this logger.
        /// </summary>
        public ThermalStatistics Statistics { get; } = new ThermalStatistics();

        /// <summary>
        /// Gets the path to the thermal log file.
        /// </summary>
        public string? LogFilePath => _logFilePath;

        /// <summary>
        /// Initializes a new instance of the ThermalLogger class.
        /// </summary>
        /// <param name="logFilePath">Optional path for the thermal log file.</param>
        /// <param name="consoleCallback">Optional callback for console output.</param>
        public ThermalLogger(string? logFilePath = null, Action<string>? consoleCallback = null)
        {
            _logFilePath = logFilePath;
            _consoleCallback = consoleCallback;

            if (!string.IsNullOrEmpty(_logFilePath))
            {
                string? directory = Path.GetDirectoryName(_logFilePath);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                _logWriter = new StreamWriter(_logFilePath, append: true, Encoding.UTF8)
                {
                    AutoFlush = true
                };

                _logWriter.WriteLine($"# Thermal Log Started: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
            }
        }

        /// <summary>
        /// Logs a thermal event.
        /// </summary>
        /// <param name="thermalEvent">The event to log.</param>
        public void LogEvent(ThermalEvent thermalEvent)
        {
            if (_disposed)
            {
                return;
            }

            lock (_lock)
            {
                Statistics.RecordTemperature(thermalEvent.TemperatureCelsius);
                Statistics.RecordPower(thermalEvent.PowerDrawWatts);

                switch (thermalEvent.EventType)
                {
                    case ThermalEventType.Warning:
                        Statistics.WarningCount++;
                        break;
                    case ThermalEventType.ThrottleStart:
                        Statistics.StartThrottling();
                        break;
                    case ThermalEventType.ThrottleEnd:
                        Statistics.EndThrottling();
                        break;
                    case ThermalEventType.Critical:
                        Statistics.CriticalCount++;
                        break;
                }

                string logLine = thermalEvent.ToLogLine();
                _logWriter?.WriteLine(logLine);
                _consoleCallback?.Invoke(logLine);
            }
        }

        /// <summary>
        /// Logs a warning event.
        /// </summary>
        public void LogWarning(GpuMetrics metrics, string action, int epoch = 0, int batch = 0)
        {
            LogEvent(new ThermalEvent(
                ThermalEventType.Warning,
                metrics.TemperatureCelsius,
                metrics.PowerDrawWatts,
                action,
                epoch,
                batch));
        }

        /// <summary>
        /// Logs a throttle start event.
        /// </summary>
        public void LogThrottleStart(GpuMetrics metrics, string action, int epoch = 0, int batch = 0)
        {
            LogEvent(new ThermalEvent(
                ThermalEventType.ThrottleStart,
                metrics.TemperatureCelsius,
                metrics.PowerDrawWatts,
                action,
                epoch,
                batch));
        }

        /// <summary>
        /// Logs a throttle end event.
        /// </summary>
        public void LogThrottleEnd(GpuMetrics metrics, string action, int epoch = 0, int batch = 0)
        {
            LogEvent(new ThermalEvent(
                ThermalEventType.ThrottleEnd,
                metrics.TemperatureCelsius,
                metrics.PowerDrawWatts,
                action,
                epoch,
                batch));
        }

        /// <summary>
        /// Logs a critical temperature event.
        /// </summary>
        public void LogCritical(GpuMetrics metrics, string action, int epoch = 0, int batch = 0)
        {
            LogEvent(new ThermalEvent(
                ThermalEventType.Critical,
                metrics.TemperatureCelsius,
                metrics.PowerDrawWatts,
                action,
                epoch,
                batch));
        }

        /// <summary>
        /// Logs an emergency shutdown event.
        /// </summary>
        public void LogShutdown(GpuMetrics metrics, string action, int epoch = 0, int batch = 0)
        {
            LogEvent(new ThermalEvent(
                ThermalEventType.Shutdown,
                metrics.TemperatureCelsius,
                metrics.PowerDrawWatts,
                action,
                epoch,
                batch));
        }

        /// <summary>
        /// Logs an info message.
        /// </summary>
        public void LogInfo(GpuMetrics metrics, string action, int epoch = 0, int batch = 0)
        {
            LogEvent(new ThermalEvent(
                ThermalEventType.Info,
                metrics.TemperatureCelsius,
                metrics.PowerDrawWatts,
                action,
                epoch,
                batch));
        }

        /// <summary>
        /// Writes the epoch summary to the log.
        /// </summary>
        public void WriteEpochSummary(int epoch, ThermalStatistics epochStats)
        {
            if (_disposed)
            {
                return;
            }

            lock (_lock)
            {
                string summary = $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}] [EPOCH_SUMMARY] Epoch {epoch}: " +
                                $"Temp Min/Max/Avg: {epochStats.MinTemperature}/{epochStats.MaxTemperature}/{epochStats.AverageTemperature:F1}°C | " +
                                $"Throttle time: {epochStats.TotalThrottleTimeSeconds:F1}s | " +
                                $"Events: W{epochStats.WarningCount} T{epochStats.ThrottleCount} C{epochStats.CriticalCount}";
                _logWriter?.WriteLine(summary);
                _consoleCallback?.Invoke(summary);
            }
        }

        /// <summary>
        /// Writes the final training summary to the log.
        /// </summary>
        public void WriteFinalSummary()
        {
            if (_disposed)
            {
                return;
            }

            lock (_lock)
            {
                _logWriter?.WriteLine();
                _logWriter?.WriteLine("# Final Thermal Summary");
                _logWriter?.WriteLine(Statistics.GetSummary());
                _logWriter?.WriteLine($"# Thermal Log Ended: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
            }
        }

        /// <summary>
        /// Disposes the thermal logger.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            lock (_lock)
            {
                _logWriter?.Dispose();
                _logWriter = null;
            }
        }
    }
}
