namespace Prima.Core
{
    using System;

    /// <summary>
    /// Metadata captured for a training checkpoint.
    /// </summary>
    public class TrainingCheckpointMetadata
    {
        /// <summary>
        /// Gets or sets the checkpoint format version.
        /// </summary>
        public string Version { get; set; } = "1.0";

        /// <summary>
        /// Gets or sets the model name.
        /// </summary>
        public string ModelName { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the epoch the checkpoint was taken in (1-based).
        /// </summary>
        public int Epoch { get; set; }

        /// <summary>
        /// Gets or sets the total number of epochs configured.
        /// </summary>
        public int TotalEpochs { get; set; }

        /// <summary>
        /// Gets or sets the global batch step count.
        /// </summary>
        public long GlobalStep { get; set; }

        /// <summary>
        /// Gets or sets the identifier shared by every checkpoint of one training run, including after it is resumed.
        /// </summary>
        public string? RunId { get; set; }

        /// <summary>
        /// Gets or sets whether the run can still be continued from this checkpoint. Cleared once the run finishes.
        /// </summary>
        public bool Resumable { get; set; } = true;

        /// <summary>
        /// Gets or sets a hash of the training text, used to check that a run is resumed on the same data.
        /// </summary>
        public string? DataFingerprint { get; set; }

        /// <summary>
        /// Gets or sets the sum of batch losses so far in the current epoch.
        /// </summary>
        public double EpochLossSum { get; set; }

        /// <summary>
        /// Gets or sets the number of batches trained so far in the current epoch.
        /// </summary>
        public int EpochBatchCount { get; set; }

        /// <summary>
        /// Gets or sets the random seed used for the run.
        /// </summary>
        public int? Seed { get; set; }

        /// <summary>
        /// Gets or sets the checkpoint creation time (UTC).
        /// </summary>
        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

        /// <summary>
        /// Gets or sets the model configuration snapshot.
        /// </summary>
        public ModelConfiguration Configuration { get; set; } = new ModelConfiguration();

        /// <summary>
        /// Gets or sets the model weights file name.
        /// </summary>
        public string ModelFile { get; set; } = "model.bin";

        /// <summary>
        /// Gets or sets the optimizer state file name.
        /// </summary>
        public string OptimizerFile { get; set; } = "optimizer.pt";

        /// <summary>
        /// Gets or sets the CPU RNG state file name.
        /// </summary>
        public string CpuRngStateFile { get; set; } = "rng_cpu.pt";

        // ========== Thermal Data ==========

        /// <summary>
        /// Gets or sets the GPU temperature at checkpoint creation.
        /// </summary>
        public int? LastGpuTemperature { get; set; }

        /// <summary>
        /// Gets or sets the peak GPU temperature observed during training.
        /// </summary>
        public int? PeakGpuTemperature { get; set; }

        /// <summary>
        /// Gets or sets the number of thermal throttle events.
        /// </summary>
        public int ThermalThrottleCount { get; set; }

        /// <summary>
        /// Gets or sets the total time spent throttling in seconds.
        /// </summary>
        public double TotalThrottleTimeSeconds { get; set; }

        /// <summary>
        /// Gets or sets the average power draw in watts.
        /// </summary>
        public float? AveragePowerDraw { get; set; }

        /// <summary>
        /// Gets or sets the peak power draw in watts.
        /// </summary>
        public float? PeakPowerDraw { get; set; }

        /// <summary>
        /// Gets or sets the abort reason if training was aborted.
        /// </summary>
        public string? AbortReason { get; set; }

        /// <summary>
        /// Gets or sets whether this checkpoint was created due to a thermal event.
        /// </summary>
        public bool IsThermalCheckpoint { get; set; }

        /// <summary>
        /// Gets or sets the thermal state at checkpoint creation.
        /// </summary>
        public string? ThermalState { get; set; }

        /// <summary>
        /// Gets or sets the total training warnings count.
        /// </summary>
        public int ThermalWarningCount { get; set; }

        /// <summary>
        /// Gets or sets the total critical thermal events.
        /// </summary>
        public int ThermalCriticalCount { get; set; }

        /// <summary>
        /// Updates thermal statistics from a ThermalStatistics object.
        /// </summary>
        /// <param name="stats">The thermal statistics to copy.</param>
        /// <param name="currentTemperature">Optional current temperature.</param>
        /// <param name="isThermalCheckpoint">Whether this is a thermal-triggered checkpoint.</param>
        /// <param name="thermalState">Current thermal state name.</param>
        /// <param name="abortReason">Reason for abort if applicable.</param>
        public void UpdateFromThermalStats(
            ThermalStatistics? stats,
            int? currentTemperature = null,
            bool isThermalCheckpoint = false,
            string? thermalState = null,
            string? abortReason = null)
        {
            if (stats != null)
            {
                if (stats.MaxTemperature != int.MinValue)
                {
                    PeakGpuTemperature = stats.MaxTemperature;
                }

                ThermalThrottleCount = stats.ThrottleCount;
                TotalThrottleTimeSeconds = stats.TotalThrottleTimeSeconds;
                ThermalWarningCount = stats.WarningCount;
                ThermalCriticalCount = stats.CriticalCount;

                if (stats.PeakPowerDrawWatts > 0)
                {
                    PeakPowerDraw = stats.PeakPowerDrawWatts;
                }

                if (stats.AveragePowerDraw > 0)
                {
                    AveragePowerDraw = stats.AveragePowerDraw;
                }
            }

            LastGpuTemperature = currentTemperature;
            IsThermalCheckpoint = isThermalCheckpoint;
            ThermalState = thermalState;
            AbortReason = abortReason;
        }
    }
}
