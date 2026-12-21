namespace Prima.Tui.Screens
{
    using System;
    using Prima.Tui.Pages;
    using Prima.Workbench.Data;
    using Prima.Workbench.Models;
    using Prima.Workbench.ViewModels;

    /// <summary>
    /// Teaches an existing model something new.
    /// </summary>
    public sealed class FineTuningScreen : RunScreen
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="FineTuningScreen"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="vm">The view model.</param>
        public FineTuningScreen(UiContext ui, FineTuningViewModel vm)
            : base(ui, "finetuning", vm)
        {
            ArgumentNullException.ThrowIfNull(vm);
            AddSetup(vm);
            AddRun(vm);
        }

        private void AddSetup(FineTuningViewModel vm)
        {
            Func<bool> setup = () => vm.ShowConfiguration;
            Section(null, setup);
            Note("tuning.intro");

            Section("tuning.base", setup);
            PickRow<ModelEntry> model = Pick("tuning.model", () => vm.AvailableModels, () => vm.SelectedLibraryModel, chosen => vm.SelectedLibraryModel = chosen, chosen => chosen.Name);
            model.Placeholder = Ui.Text["tuning.model.none"];
            model.EmptyText = Ui.Text["library.nomodels"];
            Buttons(Command("action.browsefile", vm.BrowseBaseModelCommand));
            Facts(
                () => new LabeledValue[]
                {
                    Fact("model.name", vm.BaseModelName),
                    Fact("model.size", vm.BaseModelFileSize),
                    Fact("model.architecture", vm.BaseModelArchitecture),
                    Fact("model.tokenizer", vm.BaseModelTokenizer),
                    Fact("model.context", vm.BaseModelContextSize)
                },
                () => vm.IsBaseModelLoaded);
            Message(() => vm.BaseModelInfo, Tone.Muted, () => !vm.IsBaseModelLoaded);

            Section("tuning.data", setup);
            Note("tuning.data.text");
            PickRow<DatasetEntry> dataset = Pick("training.dataset", () => vm.AvailableDatasets, () => vm.SelectedDataset, chosen => vm.SelectedDataset = chosen, chosen => chosen.Name);
            dataset.Placeholder = Ui.Text["training.dataset.none"];
            dataset.EmptyText = Ui.Text["training.dataset.empty"];
            Buttons(Command("action.browsefolder", vm.BrowseDataFolderCommand));
            AddData(vm.Data);
            Message(() => vm.DataCompatibilityWarning, Tone.Warning, () => vm.HasDataCompatibilityWarning);

            Section("training.settings", setup);
            Note("tuning.settings.text");
            Toggle("tuning.recommended", () => vm.UseRecommendedSettings, on => vm.UseRecommendedSettings = on);
            Func<bool> custom = () => !vm.UseRecommendedSettings;
            Number("tuning.epochs", () => vm.Epochs, value => vm.Epochs = (int)value, 1, 100).Enabled = custom;
            Number("tuning.rate", () => (decimal)vm.LearningRate, value => vm.LearningRate = (float)value, 0.000001m, 0.01m, 0.00001m).Enabled = custom;
            Number("tuning.batch", () => vm.BatchSize, value => vm.BatchSize = (int)value, 1, 256).Enabled = custom;

            Section("training.save", setup);
            Note("tuning.save.text");
            Text("training.output", () => vm.OutputPath, value => vm.OutputPath = value).Placeholder = Ui.Text["training.output.none"];
            Buttons(Command("action.browse", vm.BrowseOutputPathCommand));
            Toggle("training.addtolibrary", () => vm.AddToLibrary, on => vm.AddToLibrary = on);
            Gap();
            Note("tuning.needsmodel", Tone.Warning, () => !vm.IsBaseModelLoaded);
            Buttons(Command("tuning.start", vm.StartFineTuningCommand).On("f9").AsPrimary().When(() => vm.ShowConfiguration && vm.IsBaseModelLoaded));
        }

        private void AddRun(FineTuningViewModel vm)
        {
            Func<bool> running = () => vm.IsTraining;
            Section("run.tuning", running);
            Note("run.paused", Tone.Warning, () => vm.IsPaused);
            Note("run.tuning.text");
            Buttons(
                Command("run.pause", vm.PauseTrainingCommand).On("f7").When(() => vm.IsTraining && !vm.IsPaused),
                Command("run.resume", vm.ResumeTrainingCommand).On("f7").When(() => vm.IsTraining && vm.IsPaused),
                Command("run.stop", vm.StopFineTuningCommand).On("f8").When(running));
            Gap();
            AddProgress(() => new LiveRun
            {
                Epoch = vm.CurrentEpoch,
                Epochs = vm.Epochs,
                Batch = vm.CurrentBatch,
                Batches = vm.TotalBatches,
                Loss = vm.CurrentLoss,
                AverageLoss = vm.AverageLoss,
                TokensPerSecond = vm.TokensPerSecond,
                Elapsed = vm.ElapsedTime,
                Remaining = vm.EstimatedRemaining,
                Losses = vm.LossHistory
            });
            Sections[Sections.Count - 1].Visible = running;

            Func<bool> finished = () => vm.TrainingComplete;
            Section("run.tuned", finished);
            Note("run.tuned.text", Tone.Success);
            Gap();
            AddResult(() => vm.FinalLoss, () => vm.CompletionDuration, () => vm.CompletedModelPath);
            Buttons(
                Command("run.try", vm.TestWithInferenceCommand).When(finished).AsPrimary().On("f9"),
                Command("run.library", vm.OpenInModelLibraryCommand).When(finished),
                Command("run.tuneagain", vm.FineTuneAnotherCommand).When(finished));
        }
    }
}
