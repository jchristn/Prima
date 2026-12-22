namespace Prima.Tui.Screens
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Prima.Tui.Pages;
    using Prima.Tui.Text;
    using Prima.Workbench.Models;
    using Prima.Workbench.ViewModels;

    /// <summary>
    /// What the training and fine-tuning screens share.
    /// </summary>
    public abstract class RunScreen : Page
    {
        private const int _ChartPoints = 2000;

        private bool _JsonlOpen;

        /// <summary>
        /// Initializes a new instance of the <see cref="RunScreen"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="key">The navigation key.</param>
        /// <param name="viewModel">The view model.</param>
        protected RunScreen(UiContext ui, string key, ViewModelBase viewModel)
            : base(ui, key, viewModel)
        {
        }

        /// <summary>
        /// Adds what is known about the chosen data, and the options for JSONL files.
        /// </summary>
        /// <param name="data">The chosen data.</param>
        protected void AddData(TrainingDataSelectionViewModel data)
        {
            ArgumentNullException.ThrowIfNull(data);
            Facts(
                () => new LabeledValue[]
                {
                    Fact("data.path", data.Path),
                    Fact("data.found", data.HasData ? Ui.Text.Format("data.files", data.FileCount, DisplayFormat.Bytes(Ui.Text, data.TotalSize), data.FormatLabel) : string.Empty),
                    Fact("data.records", data.IsJsonl ? data.RecordSummary : string.Empty)
                },
                () => !string.IsNullOrEmpty(data.Path));
            Note("data.checking", Tone.Accent, () => data.IsAnalyzing);
            Message(() => data.Error, Tone.Error, () => data.HasError);
            Message(() => data.Note, Tone.Warning, () => data.HasNote);
            Toggle("data.jsonl", () => _JsonlOpen, open => _JsonlOpen = open).Expander = true;
            Row toggle = Sections[Sections.Count - 1].Rows[Sections[Sections.Count - 1].Rows.Count - 1];
            toggle.Visible = () => data.IsJsonl;
            Func<bool> options = () => data.IsJsonl && _JsonlOpen;
            Message(() => data.JsonlContentSummary, Tone.Muted, options);
            Pick("data.split", () => data.SplitOptions, () => data.SelectedSplit, split => data.SelectedSplit = split, split => split.Label, "vm.Data.SelectedSplit").Visible = options;
            Toggle("data.metadata", () => data.IncludeMetadata, on => data.IncludeMetadata = on, "vm.Data.IncludeMetadata").Visible = options;
            Toggle("data.features", () => data.IncludeFeatures, on => data.IncludeFeatures = on, "vm.Data.IncludeFeatures").Visible = options;
            Toggle("data.annotations", () => data.IncludeAnnotations, on => data.IncludeAnnotations = on, "vm.Data.IncludeAnnotations").Visible = options;
        }

        /// <summary>
        /// Adds progress, numbers and the loss chart of a run.
        /// </summary>
        /// <param name="state">Supplies the current state.</param>
        protected void AddProgress(Func<LiveRun> state)
        {
            ArgumentNullException.ThrowIfNull(state);
            Add(new ProgressRow(Ui, Ui.Text["run.epoch"], () => OverallPercent(state()), () => Ui.Text.Format("run.of", state().Epoch, state().Epochs)));
            Add(new ProgressRow(Ui, Ui.Text["run.batch"], () => Percent(state().Batch, state().Batches), () => Ui.Text.Format("run.of", state().Batch, state().Batches)));
            Gap();
            Facts(() => Describe(state()));
            Section("run.chart");
            Add(new ChartRow(Ui, () => Thin(state().Losses), "0.00") { Placeholder = Ui.Text["run.chart.empty"], Fill = true });
        }

        /// <summary>
        /// Adds what came out of a finished run.
        /// </summary>
        /// <param name="loss">Supplies the final loss.</param>
        /// <param name="duration">Supplies the duration.</param>
        /// <param name="path">Supplies the path of the model.</param>
        protected void AddResult(Func<float> loss, Func<string> duration, Func<string?> path)
        {
            ArgumentNullException.ThrowIfNull(loss);
            ArgumentNullException.ThrowIfNull(duration);
            ArgumentNullException.ThrowIfNull(path);
            Facts(() => new LabeledValue[]
            {
                Fact("run.finalloss", loss().ToString("0.0000", Ui.Text.Culture)),
                Fact("run.duration", duration()),
                Fact("run.savedto", path())
            });
            Gap();
        }

        // The epoch in progress counts by its batches, so the bar is full only at the end.
        private static double OverallPercent(LiveRun run)
        {
            return run.Epochs > 0 ? (Math.Max(0, run.Epoch - 1) * 100.0 + Percent(run.Batch, run.Batches)) / run.Epochs : 0;
        }

        private static double Percent(int value, int total)
        {
            return total > 0 ? 100.0 * value / total : 0;
        }

        // A long run has far more losses than the chart has columns.
        private static IReadOnlyList<double> Thin(IReadOnlyList<float> losses)
        {
            int step = Math.Max(1, losses.Count / _ChartPoints);
            List<double> values = new List<double>();
            for (int i = 0; i < losses.Count; i += step)
            {
                values.Add(losses[i]);
            }

            return values;
        }

        private IEnumerable<LabeledValue> Describe(LiveRun run)
        {
            if (!string.IsNullOrEmpty(run.File))
            {
                yield return Fact("run.file", run.File);
            }

            yield return Fact("run.loss", run.Loss.ToString("0.0000", Ui.Text.Culture));
            yield return Fact("run.averageloss", run.AverageLoss.ToString("0.0000", Ui.Text.Culture));
            yield return Fact("run.speed", Ui.Text.Format("run.tokens", run.TokensPerSecond));
            yield return Fact("run.elapsed", run.Elapsed);
            yield return Fact("run.remaining", run.Remaining);
        }
    }
}
