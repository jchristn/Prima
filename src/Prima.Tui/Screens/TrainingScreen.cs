namespace Prima.Tui.Screens
{
    using System;
    using System.Linq;
    using Prima.Tui.Pages;
    using Prima.Tui.Text;
    using Prima.Workbench.Models;
    using Prima.Workbench.ViewModels;

    /// <summary>
    /// Trains a new model.
    /// </summary>
    public sealed class TrainingScreen : RunScreen
    {
        private bool _Architecture;
        private bool _Advanced;
        private bool _Replace;

        /// <summary>
        /// Initializes a new instance of the <see cref="TrainingScreen"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="vm">The view model.</param>
        public TrainingScreen(UiContext ui, TrainingViewModel vm)
            : base(ui, "training", vm)
        {
            ArgumentNullException.ThrowIfNull(vm);
            AddSetup(vm);
            AddRun(vm);
            AddFinished(vm);
        }

        private void AddSetup(TrainingViewModel vm)
        {
            Func<bool> setup = () => vm.ShowConfiguration;
            ScreenAction start = Command("training.start", vm.StartTrainingCommand).On("f9").AsPrimary().When(setup);

            Section(null, setup);
            Note("training.intro");

            Section("training.data", setup);
            Note("training.data.text");
            PickRow<Prima.Workbench.Data.DatasetEntry> dataset = Pick("training.dataset", () => vm.AvailableDatasets, () => vm.SelectedDataset, chosen => vm.SelectedDataset = chosen, chosen => chosen.Name);
            dataset.Placeholder = Ui.Text["training.dataset.none"];
            dataset.EmptyText = Ui.Text["training.dataset.empty"];
            Buttons(Command("action.browsefolder", vm.BrowseDataFolderCommand));
            Message(() => vm.DataPathError, Tone.Error, () => vm.HasDataPathError && !vm.Data.HasError);
            AddData(vm.Data);
            ToggleRow preview = Toggle("training.preview", () => vm.IsPreviewExpanded, on => vm.IsPreviewExpanded = on);
            preview.Expander = true;
            preview.Visible = () => vm.HasDataPreview;
            Add(new OutputRow(Ui, () => vm.DataPreviewContent, false) { Lines = 8, Visible = () => vm.HasDataPreview && vm.IsPreviewExpanded });

            Section("training.model", setup);
            Note("training.model.text");
            Text("training.name", () => vm.ModelName, value => vm.ModelName = value).Problem = () => vm.ModelNameError;
            Pick("training.preset", () => vm.ModelPresets, () => vm.SelectedPreset, value => vm.SelectedPreset = value);
            Toggle("training.architecture", () => _Architecture, on => _Architecture = on).Expander = true;
            Func<bool> open = () => _Architecture;
            Number("training.layers", () => vm.Layers, value => vm.Layers = (int)value, 1, 48).Visible = open;
            Number("training.heads", () => vm.Heads, value => vm.Heads = (int)value, 1, 32).Visible = open;
            Number("training.embedding", () => vm.EmbeddingDim, value => vm.EmbeddingDim = (int)value, 64, 4096, 64).Visible = open;
            Number("training.feedforward", () => vm.FeedForwardDim, value => vm.FeedForwardDim = (int)value, 64, 16384, 64).Visible = open;
            Number("training.context", () => vm.ContextLength, value => vm.ContextLength = (int)value, 64, 4096, 64).Visible = open;
            Pick("training.tokenizer", () => vm.TokenizerTypes, () => vm.TokenizerType, value => vm.TokenizerType = value).Visible = open;
            Message(() => vm.TokenizerHelpText + " " + vm.VocabularySizeHelpText, Tone.Muted, open);
            Number("training.vocabulary", () => vm.VocabularySize, value => vm.VocabularySize = (int)value, 64, 100000, 500).Visible = () => _Architecture && vm.IsVocabularySizeEditable;
            TextRow words = Text("training.words", () => vm.VocabularyPath, value => vm.VocabularyPath = value);
            words.Visible = () => _Architecture && vm.IsWordTokenizer;
            words.Placeholder = Ui.Text["training.words.none"];
            Buttons(
                Command("training.words.browse", vm.BrowseVocabularyFileCommand),
                Command("training.words.clear", vm.ClearVocabularyFileCommand).When(() => !string.IsNullOrEmpty(vm.VocabularyPath))).Visible = () => _Architecture && vm.IsWordTokenizer;

            Section("training.settings", setup);
            Note("training.settings.text");
            Number("training.epochs", () => vm.Epochs, value => vm.Epochs = (int)value, 1, 1000);
            Toggle("training.advanced", () => _Advanced, on => _Advanced = on).Expander = true;
            Func<bool> advanced = () => _Advanced;
            Number("training.batch", () => vm.BatchSize, value => vm.BatchSize = (int)value, 1, 512).Visible = advanced;
            Number("training.rate", () => (decimal)vm.LearningRate, value => vm.LearningRate = (float)value, 0.00001m, 1, 0.0001m).Visible = advanced;
            Number("training.dropout", () => (decimal)vm.Dropout, value => vm.Dropout = (float)value, 0, 0.5m, 0.05m).Visible = advanced;

            Section("training.save", setup);
            Note("training.save.text");
            TextRow output = Text("training.output", () => vm.OutputPath, value => vm.OutputPath = value);
            output.Placeholder = Ui.Text["training.output.none"];
            output.Problem = () => vm.OutputPathError;
            Buttons(
                Command("action.browse", vm.BrowseOutputPathCommand),
                Command("training.newname", vm.RegenerateOutputPathCommand).When(() => vm.AutoGenerateOutputPath));
            Toggle("training.autoname", () => vm.AutoGenerateOutputPath, on => vm.AutoGenerateOutputPath = on);
            Toggle("training.addtolibrary", () => vm.AddToLibrary, on => vm.AddToLibrary = on);
            Toggle("training.replace", () => _Replace, on => _Replace = on).Expander = true;
            PickRow<Prima.Workbench.Data.ModelEntry> replace = Pick("training.replacemodel", () => vm.AvailableModels, () => vm.SelectedOutputModel, chosen => vm.SelectedOutputModel = chosen, chosen => chosen.Name + (string.IsNullOrEmpty(chosen.Architecture) ? string.Empty : " (" + chosen.Architecture + ")"));
            replace.Visible = () => _Replace;
            replace.CanStep = false;
            replace.Placeholder = Ui.Text["training.replacemodel.none"];
            replace.EmptyText = Ui.Text["library.nomodels"];
            Note("training.replace.warning", Tone.Warning, () => vm.OverwriteExistingModel);

            Section("training.device", setup);
            Facts(() => new LabeledValue[]
            {
                Fact("training.detected", string.Join(", ", new string[] { vm.CurrentDeviceName, vm.CurrentDeviceMemory }.Where(part => !string.IsNullOrEmpty(part)))),
                Fact("training.devicestatus", vm.CurrentDeviceStatus)
            });
            Pick("training.devicetype", () => vm.DeviceTypes, () => vm.DeviceType, value => vm.DeviceType = value);
            Pick("training.safety", () => vm.SafetyModes, () => vm.SafetyMode, value => vm.SafetyMode = value);
            Toggle("training.thermal", () => vm.ThermalProtectionEnabled, on => vm.ThermalProtectionEnabled = on);
            Buttons(
                Command("training.checkdevices", vm.RefreshDeviceInfoCommand).On("f5").When(setup),
                Command("training.limits", vm.OpenAdvancedSafetySettingsCommand));
            Gap();
            Buttons(start);
        }

        private void AddRun(TrainingViewModel vm)
        {
            Func<bool> running = () => vm.IsTraining;
            Section("run.training", running);
            Message(() => Ui.Text[vm.IsThermalPaused ? "run.hotpaused" : "run.paused"], Tone.Warning, () => vm.IsPaused || vm.IsThermalPaused);
            Message(() => vm.ThermalWarningMessage, Tone.Warning, () => vm.HasThermalIssue);
            Note("run.text");
            Buttons(
                Command("run.pause", vm.PauseTrainingCommand).On("f7").When(() => vm.IsTraining && !vm.IsPaused),
                Command("run.resume", vm.ResumeTrainingCommand).On("f7").When(() => vm.IsTraining && vm.IsPaused),
                Command("run.stop", vm.StopTrainingCommand).On("f8").When(running));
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

            Section("run.log", () => (vm.IsTraining || vm.TrainingComplete) && vm.TrainingLogMessages.Count > 0, true);
            ToggleRow log = Toggle("run.showlog", () => vm.IsLogExpanded, on =>
            {
                if (on != vm.IsLogExpanded)
                {
                    vm.ToggleLogPanelCommand.Execute(null);
                }
            });
            log.Expander = true;
            Cover("vm.ToggleLogPanelCommand");
            Add(new OutputRow(Ui, () => string.Join("\n", vm.TrainingLogMessages), true) { Lines = 6, Visible = () => vm.IsLogExpanded });
            Buttons(Command("run.clearlog", vm.ClearLogCommand).When(() => vm.IsLogExpanded && (vm.IsTraining || vm.TrainingComplete)));
        }

        private void AddFinished(TrainingViewModel vm)
        {
            Func<bool> finished = () => vm.TrainingComplete;
            Section("run.trained", finished);
            Note("run.trained.text", Tone.Success);
            Gap();
            AddResult(() => vm.FinalLoss, () => vm.CompletionDuration, () => vm.CompletedModelPath);
            Buttons(
                Command("run.try", vm.TestWithInferenceCommand).When(finished).AsPrimary().On("f9"),
                Command("run.library", vm.OpenInModelLibraryCommand).When(finished),
                Command("run.trainagain", vm.TrainAnotherCommand).When(finished));
        }
    }
}
