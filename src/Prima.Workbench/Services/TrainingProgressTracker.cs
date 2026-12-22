namespace Prima.Workbench.Services
{
    using System;
    using System.Globalization;
    using System.Text.RegularExpressions;
    
    /// <summary>
    /// Follows a training run through the progress messages of Prima.Core and turns them into numbers for the screen.
    /// </summary>
    public sealed class TrainingProgressTracker
    {
        private static readonly Regex _EpochStart = new Regex(@"Epoch\s+(\d+)/(\d+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex _EpochEnd = new Regex(@"Epoch\s+\d+\s+complete - Average Loss:\s*([0-9.]+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex _File = new Regex(@"^\s*\[(\d+)/(\d+)\]\s*([^|\r\n]*?)\s*(?:\||$)", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex _Batches = new Regex(@"(\d[\d,]*)/(\d[\d,]*)\s*\((\d+)%\)(?:\s*\|\s*loss:\s*([0-9.]+))?", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private readonly int _Epochs;
        private readonly int _TokensPerBatch;
        private int _FileNumber = 1;
        private int _Files = 1;
        private bool _FileHasLiveLoss;
        private bool _AtFileStart = true;
        private double _EpochLossSum;
        private long _EpochLossBatches;
        private double _StartFraction = -1;

        /// <summary>
        /// Initializes a new instance of the <see cref="TrainingProgressTracker"/> class.
        /// </summary>
        /// <param name="epochs">The number of epochs of the run.</param>
        /// <param name="batchSize">The number of sequences in a batch.</param>
        /// <param name="contextLength">The number of tokens in a sequence.</param>
        public TrainingProgressTracker(int epochs, int batchSize, int contextLength)
        {
            _Epochs = Math.Max(1, epochs);
            _TokensPerBatch = batchSize * contextLength;
        }

        /// <summary>
        /// The epoch that is running, counted from 1. 0 before the first one.
        /// </summary>
        public int Epoch { get; private set; }

        /// <summary>
        /// The name of the file (or JSONL record) being trained on. Empty before the first one.
        /// </summary>
        public string CurrentFile { get; private set; } = string.Empty;

        /// <summary>
        /// The number of the file being trained on, counted from 1.
        /// </summary>
        public int FileNumber
        {
            get { return _FileNumber; }
        }

        /// <summary>
        /// The number of files (or JSONL records) in the run.
        /// </summary>
        public int FileCount
        {
            get { return _Files; }
        }

        /// <summary>
        /// Batches done in the current file.
        /// </summary>
        public int Batch { get; private set; }

        /// <summary>
        /// Batches in the current file.
        /// </summary>
        public int TotalBatches { get; private set; }

        /// <summary>
        /// Batches trained by this run, over all files and epochs.
        /// </summary>
        public long BatchesTrained { get; private set; }

        /// <summary>
        /// The average loss of the batches since the message before. 0 when none is known yet.
        /// </summary>
        public float Loss { get; private set; }

        /// <summary>
        /// The average loss of the last finished epoch. 0 when there is none.
        /// </summary>
        public float LastEpochLoss { get; private set; }

        /// <summary>
        /// The average loss of the current epoch so far.
        /// </summary>
        public float AverageLoss
        {
            get { return _EpochLossBatches > 0 ? (float)(_EpochLossSum / _EpochLossBatches) : Loss; }
        }

        /// <summary>
        /// The part of the run that is done, from 0 to 1. Files count alike, because the size of later ones is not known.
        /// </summary>
        public double Fraction
        {
            get
            {
                if (Epoch <= 0)
                {
                    return 0;
                }

                double file = TotalBatches > 0 ? Batch / (double)TotalBatches : 0;
                return Math.Clamp((Epoch - 1 + ((_FileNumber - 1 + file) / _Files)) / _Epochs, 0, 1);
            }
        }

        /// <summary>
        /// Reads one message.
        /// </summary>
        /// <param name="message">The message.</param>
        /// <returns>True if it told the loss of batches that were not reported before.</returns>
        public bool Read(string message)
        {
            ArgumentNullException.ThrowIfNull(message);

            Match end = _EpochEnd.Match(message);
            if (end.Success)
            {
                LastEpochLoss = ParseLoss(end.Groups[1].Value);
                return false;
            }

            Match start = _EpochStart.Match(message);
            if (start.Success)
            {
                Epoch = int.Parse(start.Groups[1].Value, CultureInfo.InvariantCulture);
                Batch = 0;
                _FileNumber = 1;
                _AtFileStart = true;
                _EpochLossSum = 0;
                _EpochLossBatches = 0;
                return false;
            }

            Match batches = _Batches.Match(message);
            if (!batches.Success)
            {
                return false;
            }

            int batch = ParseCount(batches.Groups[1].Value);
            bool hasLoss = batches.Groups[4].Success;
            Match file = _File.Match(message);
            int fileNumber = file.Success ? int.Parse(file.Groups[1].Value, CultureInfo.InvariantCulture) : _FileNumber;
            if (_AtFileStart || fileNumber != _FileNumber)
            {
                // The first message of a file says where it starts, which is not 0 when a run is resumed.
                _FileHasLiveLoss = false;
                Batch = hasLoss ? 0 : batch;
            }

            _AtFileStart = false;
            _FileNumber = fileNumber;
            _Files = file.Success ? Math.Max(1, int.Parse(file.Groups[2].Value, CultureInfo.InvariantCulture)) : _Files;
            if (file.Success && file.Groups[3].Value.Length > 0)
            {
                CurrentFile = file.Groups[3].Value;
            }

            TotalBatches = ParseCount(batches.Groups[2].Value);
            int added = Math.Max(0, batch - Batch);
            Batch = Math.Max(batch, Batch);
            BatchesTrained += added;
            if (_StartFraction < 0)
            {
                _StartFraction = Fraction;
            }

            // The last message of a file has the average of the whole file, which would be a step back in the chart.
            bool isFileAverage = message.EndsWith('\n');
            if (!hasLoss || (isFileAverage && _FileHasLiveLoss))
            {
                return false;
            }

            _FileHasLiveLoss = !isFileAverage;
            Loss = ParseLoss(batches.Groups[4].Value);
            _EpochLossSum += (double)Loss * added;
            _EpochLossBatches += added;
            return added > 0;
        }

        /// <summary>
        /// Describes the state of the run for the screen.
        /// </summary>
        /// <param name="elapsed">The time since the start.</param>
        /// <param name="hasNewLoss">Whether the last message told a new loss.</param>
        /// <returns>The progress.</returns>
        public TrainingProgress Describe(TimeSpan elapsed, bool hasNewLoss)
        {
            double done = Fraction - Math.Max(0, _StartFraction);
            TimeSpan? remaining = done > 0 && Fraction < 1 && elapsed.TotalSeconds >= 1
                ? TimeSpan.FromSeconds(elapsed.TotalSeconds * (1 - Fraction) / done)
                : null;
            return new TrainingProgress(
                CurrentEpoch: Epoch,
                TotalEpochs: _Epochs,
                CurrentBatch: Batch,
                TotalBatches: Math.Max(TotalBatches, 1),
                Loss: Loss,
                RunningAverageLoss: AverageLoss,
                TokensPerSecond: elapsed.TotalSeconds > 0 ? (float)(BatchesTrained * (double)_TokensPerBatch / elapsed.TotalSeconds) : 0,
                Elapsed: elapsed,
                EstimatedRemaining: remaining,
                Fraction: Fraction,
                BatchesTrained: BatchesTrained,
                HasNewLoss: hasNewLoss,
                CurrentFile: CurrentFile,
                FileNumber: _FileNumber,
                FileCount: _Files);
        }

        private static int ParseCount(string text)
        {
            return int.Parse(text.Replace(",", string.Empty, StringComparison.Ordinal), CultureInfo.InvariantCulture);
        }

        private static float ParseLoss(string text)
        {
            return float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float loss) ? loss : 0;
        }
    }
}
