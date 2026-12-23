namespace Prima.Tui
{
    using System;
    using System.IO;
    using Prima.Core.Gpu;

    /// <summary>
    /// Prints install progress: one line that updates in place in a terminal, or a line per step and per tenth
    /// when the output goes to a file or a pipe.
    /// </summary>
    public sealed class GpuProgressPrinter : IProgress<GpuPackProgress>
    {
        private readonly object _Lock = new object();
        private readonly TextWriter _Output;
        private readonly bool _InPlace;
        private int _LastLength;
        private GpuPackStage? _LastStage;
        private int _LastTenth = -1;

        /// <summary>
        /// Initializes a new instance of the <see cref="GpuProgressPrinter"/> class.
        /// </summary>
        /// <param name="output">Where progress goes.</param>
        /// <param name="inPlace">True to update one line in place, as in a terminal.</param>
        public GpuProgressPrinter(TextWriter output, bool inPlace)
        {
            _Output = output ?? throw new ArgumentNullException(nameof(output));
            _InPlace = inPlace;
        }

        /// <summary>
        /// Prints a progress report.
        /// </summary>
        /// <param name="value">The report.</param>
        public void Report(GpuPackProgress value)
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Stage == GpuPackStage.Done) return;
            lock (_Lock)
            {
                string line = "  " + value;
                if (_InPlace)
                {
                    if (_LastStage.HasValue && _LastStage.Value != value.Stage) _Output.WriteLine();
                    else _Output.Write('\r');
                    _Output.Write(line.PadRight(Math.Max(_LastLength, line.Length)));
                    _Output.Flush();
                    _LastLength = line.Length;
                }
                else
                {
                    int tenth = (int)(value.Fraction * 10);
                    if (_LastStage == value.Stage && tenth == _LastTenth) return;
                    _Output.WriteLine(line);
                    _LastTenth = tenth;
                }

                _LastStage = value.Stage;
            }
        }

        /// <summary>
        /// Ends the line updated in place.
        /// </summary>
        public void Finish()
        {
            lock (_Lock)
            {
                if (_InPlace && _LastStage.HasValue) _Output.WriteLine();
                _LastStage = null;
                _LastLength = 0;
            }
        }
    }
}
