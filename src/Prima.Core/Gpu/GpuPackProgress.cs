namespace Prima.Core.Gpu
{
    using System;

    /// <summary>
    /// How far an install has got.
    /// </summary>
    public sealed class GpuPackProgress
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="GpuPackProgress"/> class.
        /// </summary>
        /// <param name="stage">The current step.</param>
        /// <param name="done">Bytes done in this step.</param>
        /// <param name="total">Bytes in this step, or 0 when unknown.</param>
        /// <param name="bytesPerSecond">The download speed, or 0 outside the download.</param>
        public GpuPackProgress(GpuPackStage stage, long done, long total, double bytesPerSecond)
        {
            Stage = stage;
            Done = Math.Max(0, done);
            Total = Math.Max(0, total);
            BytesPerSecond = Math.Max(0, bytesPerSecond);
        }

        /// <summary>The current step.</summary>
        public GpuPackStage Stage { get; }

        /// <summary>Bytes done in this step.</summary>
        public long Done { get; }

        /// <summary>Bytes in this step, or 0 when unknown.</summary>
        public long Total { get; }

        /// <summary>The download speed in bytes per second, or 0 outside the download.</summary>
        public double BytesPerSecond { get; }

        /// <summary>How much of this step is done, from 0 to 1.</summary>
        public double Fraction
        {
            get { return Total > 0 ? Math.Min(1.0, (double)Done / Total) : 0.0; }
        }

        /// <summary>
        /// Describes the progress in a few words, such as "Downloading 1.2 of 2.9 GB (48 MB/s)".
        /// </summary>
        /// <returns>The description.</returns>
        public override string ToString()
        {
            switch (Stage)
            {
                case GpuPackStage.Checking:
                    return "Checking free disk space";
                case GpuPackStage.Downloading:
                    string speed = BytesPerSecond > 0 ? " (" + GpuSupport.FormatBytes((long)BytesPerSecond) + "/s)" : string.Empty;
                    return "Downloading " + GpuSupport.FormatGigabytes(Done) + " of " + GpuSupport.FormatBytes(Total) + speed;
                case GpuPackStage.Verifying:
                    return "Checking the download (" + (int)(Fraction * 100) + "%)";
                case GpuPackStage.Extracting:
                    return "Extracting " + GpuSupport.FormatGigabytes(Done) + " of " + GpuSupport.FormatBytes(Total);
                default:
                    return "Installed";
            }
        }
    }
}
