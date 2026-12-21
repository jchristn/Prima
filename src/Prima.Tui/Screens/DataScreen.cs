namespace Prima.Tui.Screens
{
    using System;
    using System.Collections.Generic;
    using Prima.Tui.Pages;
    using Prima.Tui.Text;
    using Prima.Workbench.Data;
    using Prima.Workbench.Models;
    using Prima.Workbench.ViewModels;

    /// <summary>
    /// The data library.
    /// </summary>
    public sealed class DataScreen : Page
    {
        private readonly DataLibraryViewModel _Library;

        /// <summary>
        /// Initializes a new instance of the <see cref="DataScreen"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="vm">The view model.</param>
        public DataScreen(UiContext ui, DataLibraryViewModel vm)
            : base(ui, "data", vm)
        {
            ArgumentNullException.ThrowIfNull(vm);
            _Library = vm;
            InitialFocus = Key + ".list";
            AddList(vm);
            AddPreview(vm);
            AddModels(vm);
        }

        /// <inheritdoc/>
        public override bool GoBack()
        {
            if (_Library.ShowPreview)
            {
                _Library.ClosePreviewCommand.Execute(null);
                return true;
            }

            if (_Library.IsFilteringByTrainedModels)
            {
                _Library.ClearModelFilterCommand.Execute(null);
                return true;
            }

            return false;
        }

        private void AddList(DataLibraryViewModel vm)
        {
            Func<bool> listing = () => !vm.ShowPreview && !vm.IsFilteringByTrainedModels;
            Section(null, listing);
            Text("data.search", () => vm.SearchText, value => vm.SearchText = value).Placeholder = Ui.Text["data.search.none"];
            Pick("data.format", () => vm.FormatOptions, () => vm.SelectedFormat, value => vm.SelectedFormat = value);
            Pick("data.used", () => vm.TrainingDataFilterOptions, () => vm.SelectedTrainingDataFilter, value => vm.SelectedTrainingDataFilter = value);
            Buttons(
                Command("data.addfolder", vm.AddFolderCommand).On("ctrl+o").When(listing),
                Command("data.addfile", vm.AddFileCommand),
                Command("action.refresh", vm.RefreshListCommand).On("f5").When(listing));
            Do("action.search", () => FocusKey("data.search")).On("/").When(listing);

            Section("data.datasets", listing);
            ListRow<DatasetEntry> list = new ListRow<DatasetEntry>(
                Ui,
                () => vm.Datasets,
                new ListColumn<DatasetEntry>[]
                {
                    new ListColumn<DatasetEntry>(Ui.Text["column.name"], 0, dataset => dataset.Name),
                    new ListColumn<DatasetEntry>(Ui.Text["column.format"], 9, dataset => dataset.Format.ToString()) { MinimumListWidth = 74 },
                    new ListColumn<DatasetEntry>(Ui.Text["column.files"], 6, dataset => dataset.FileCount.ToString("N0", Ui.Text.Culture)) { AlignRight = true, MinimumListWidth = 64 },
                    new ListColumn<DatasetEntry>(Ui.Text["column.size"], 9, dataset => DisplayFormat.Bytes(Ui.Text, dataset.TotalSize)) { AlignRight = true },
                    new ListColumn<DatasetEntry>(Ui.Text["column.tokens"], 12, dataset => "~" + dataset.EstimatedTokens.ToString("N0", Ui.Text.Culture)) { AlignRight = true, MinimumListWidth = 76 },
                    new ListColumn<DatasetEntry>(Ui.Text["column.status"], 9, dataset => Ui.Text[StatusKey(dataset)]) { Tone = dataset => dataset.Status == DatasetStatus.Valid ? Tone.Success : dataset.Status == DatasetStatus.Warning ? Tone.Warning : Tone.Error },
                    new ListColumn<DatasetEntry>(Ui.Text["column.added"], 11, dataset => DisplayFormat.Ago(Ui.Text, dataset.AddedAt)) { MinimumListWidth = 92 }
                })
            {
                Fill = true,
                MaxHeight = 6,
                Key = "data.list",
                Help = Ui.Text["data.list.help"],
                SelectionChanged = dataset => vm.SelectedDataset = dataset,
                EmptyText = () => Ui.Text[vm.IsLoading ? "data.loading" : IsFiltered(vm) ? "data.nomatch" : "data.empty"]
            };
            Add(list);
            Message(() => DescribeSelected(list.Selected), Tone.Muted, () => list.Selected != null);

            Func<object?> selected = () => list.Selected;
            Func<bool> any = () => listing() && list.Selected != null;
            ButtonsRow actions = Buttons(
                Command("data.train", vm.UseForTrainingCommand, selected).When(any),
                Command("data.tune", vm.UseForFineTuningCommand, selected).When(any),
                Command("data.preview", vm.PreviewDatasetCommand, selected).When(any),
                Command("data.check", vm.ValidateDatasetCommand, selected).When(any),
                Command("data.recount", vm.RefreshStatisticsCommand, selected).When(any),
                Command("data.models", vm.FilterModelsByDatasetCommand, selected).When(any),
                Command("data.trained", vm.ViewTrainedModelsCommand, selected).When(any),
                Command("action.showfolder", vm.ShowInExplorerCommand, selected).When(any),
                Command("data.remove", vm.RemoveDatasetCommand, selected).On("delete").When(any));
            list.Open = dataset => OpenMenu(dataset.Name, actions);
            list.OpenHint = Ui.Text["hint.actions"];

            Section("data.import", listing);
            Toggle("data.copy", () => vm.CopyToLibraryOnImport, on => vm.CopyToLibraryOnImport = on);
            Toggle("data.askname", () => vm.PromptForNameOnImport, on => vm.PromptForNameOnImport = on);
        }

        private void AddPreview(DataLibraryViewModel vm)
        {
            Func<bool> open = () => vm.ShowPreview;
            Section("data.previewof", open);
            Message(() => vm.PreviewTitle, Tone.Accent);
            Facts(() => new LabeledValue[]
            {
                Fact("model.file", vm.PreviewFileName),
                Fact("column.files", vm.PreviewFileCount.ToString("N0", Ui.Text.Culture)),
                Fact("column.size", vm.PreviewTotalSize),
                Fact("data.records", vm.PreviewRecordCount > 0 ? vm.PreviewRecordCount.ToString("N0", Ui.Text.Culture) : string.Empty)
            });
            Add(new OutputRow(Ui, () => vm.PreviewContent, false) { Lines = 8, Fill = true });
            Buttons(Command("action.close", vm.ClosePreviewCommand).When(open));
            Section("data.filelist", () => vm.ShowPreview && vm.PreviewFileList.Count > 0, true);
            Add(new OutputRow(Ui, () => string.Join("\n", vm.PreviewFileList), false) { Lines = 8 });
        }

        private void AddModels(DataLibraryViewModel vm)
        {
            Func<bool> open = () => vm.IsFilteringByTrainedModels && !vm.ShowPreview;
            Section("data.trainedon", open);
            ListRow<TrainedModelInfo> list = new ListRow<TrainedModelInfo>(
                Ui,
                () => vm.TrainedModels,
                new ListColumn<TrainedModelInfo>[]
                {
                    new ListColumn<TrainedModelInfo>(Ui.Text["column.name"], 0, model => model.ModelName),
                    new ListColumn<TrainedModelInfo>(Ui.Text["column.loss"], 8, model => model.FinalLoss?.ToString("0.000", Ui.Text.Culture) ?? string.Empty) { AlignRight = true },
                    new ListColumn<TrainedModelInfo>(Ui.Text["column.trained"], 12, model => DisplayFormat.Ago(Ui.Text, model.TrainedAt))
                })
            {
                Fill = true,
                EmptyText = () => Ui.Text["data.notrained"],
                OpenHint = Ui.Text["data.gotomodel"],
                Open = model => vm.NavigateToModelCommand.Execute(model)
            };
            Add(list);
            Buttons(
                Command("data.gotomodel", vm.NavigateToModelCommand, () => list.Selected).When(() => open() && list.Selected != null),
                Command("action.close", vm.ClearModelFilterCommand).When(open));
        }

        private static bool IsFiltered(DataLibraryViewModel vm)
        {
            return !string.IsNullOrWhiteSpace(vm.SearchText) || vm.SelectedFormat != "All" || vm.SelectedTrainingDataFilter != "All";
        }

        private static string StatusKey(DatasetEntry dataset)
        {
            switch (dataset.Status)
            {
                case DatasetStatus.Valid:
                    return "status.ready";
                case DatasetStatus.Warning:
                    return "status.check";
                default:
                    return "status.problem";
            }
        }

        private string DescribeSelected(DatasetEntry? dataset)
        {
            if (dataset == null)
            {
                return string.Empty;
            }

            List<string> parts = new List<string> { dataset.Path };
            if (dataset.TrainRecordCount > 0)
            {
                parts.Add(Ui.Text.Format("data.splits", dataset.TrainRecordCount, dataset.ValidationRecordCount, dataset.TestRecordCount));
            }

            if (!string.IsNullOrEmpty(dataset.ValidationMessage))
            {
                parts.Add(dataset.ValidationMessage);
            }

            return string.Join("\n", parts);
        }
    }
}
