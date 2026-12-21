namespace Prima.Tui.Screens
{
    using System;
    using System.IO;
    using Prima.Tui.Pages;
    using Prima.Tui.Text;
    using Prima.Workbench.Data;
    using Prima.Workbench.ViewModels;

    /// <summary>
    /// Exports models to other formats.
    /// </summary>
    public sealed class ConversionScreen : Page
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ConversionScreen"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="vm">The view model.</param>
        public ConversionScreen(UiContext ui, ConversionViewModel vm)
            : base(ui, "conversion", vm)
        {
            ArgumentNullException.ThrowIfNull(vm);
            AddSetup(vm);
            AddQueue(vm);
            AddHistory(vm);
        }

        private void AddSetup(ConversionViewModel vm)
        {
            Section(null);
            Note("convert.intro");
            Section("convert.source");
            PickRow<ModelEntry> model = Pick("convert.model", () => vm.FilteredModels, () => vm.SelectedLibraryModel, chosen => vm.SelectedLibraryModel = chosen, chosen => chosen.Name);
            model.Placeholder = Ui.Text["tuning.model.none"];
            model.EmptyText = Ui.Text["library.nomodels"];
            Text("convert.file", () => vm.SourcePath, value => vm.SourcePath = value).Placeholder = Ui.Text["convert.file.none"];
            Buttons(Command("action.browsefile", vm.BrowseSourceCommand));
            Message(() => vm.SourceInfo, Tone.Muted);

            Section("convert.output");
            Pick("convert.format", () => vm.TargetFormats, () => vm.TargetFormat, value => vm.TargetFormat = value);
            Pick("convert.quantization", () => vm.Quantizations, () => vm.Quantization, value => vm.Quantization = value).Visible = () => vm.IsGgufTarget;
            Number("convert.opset", () => vm.OnnxOpset, value => vm.OnnxOpset = (int)value, 13, 21).Visible = () => vm.IsOnnxTarget;
            Text("convert.target", () => vm.TargetPath, value => vm.TargetPath = value).Placeholder = Ui.Text["convert.target.none"];
            Buttons(Command("convert.choosetarget", vm.BrowseTargetCommand));
            Toggle("convert.addtolibrary", () => vm.AddToLibrary, on => vm.AddToLibrary = on);
            Message(() => Ui.Text.Format("convert.estimate", vm.EstimatedOutputSizeDisplay, vm.EstimatedTimeDisplay), Tone.Muted, () => !string.IsNullOrEmpty(vm.SourcePath));
            Add(new ProgressRow(Ui, Ui.Text["convert.progress"], () => vm.Progress, () => vm.Progress.ToString("0", Ui.Text.Culture) + "%") { Visible = () => vm.IsConverting });
            Message(() => vm.ProgressText, Tone.Accent, () => vm.IsConverting);
            Gap();
            Buttons(
                Command("convert.now", vm.ConvertNowCommand).On("f9").AsPrimary().When(() => !vm.IsConverting),
                Command("convert.queue", vm.AddToQueueCommand).When(() => !vm.IsConverting),
                Command("convert.cancel", vm.CancelConversionCommand).On("f8").When(() => vm.IsConverting),
                Command("convert.openfile", vm.OpenCompletedFileCommand).When(() => vm.ShowCompletionActions),
                Command("action.showfolder", vm.ShowInFolderCommand).When(() => vm.ShowCompletionActions));
        }

        private void AddQueue(ConversionViewModel vm)
        {
            Section("convert.queued", null, true);
            Note("convert.queue.text", Tone.Muted, () => !vm.HasQueueItems);
            Message(() => vm.QueueProgressText, Tone.Muted, () => vm.HasQueueItems);
            ListRow<ConversionQueueItem> list = new ListRow<ConversionQueueItem>(
                Ui,
                () => vm.ConversionQueue,
                new ListColumn<ConversionQueueItem>[]
                {
                    new ListColumn<ConversionQueueItem>(Ui.Text["column.name"], 0, item => item.Name),
                    new ListColumn<ConversionQueueItem>(Ui.Text["column.status"], 11, item => item.IsProcessing ? item.Progress.ToString("0", Ui.Text.Culture) + "%" : item.Status) { Tone = item => item.IsFailed ? Tone.Error : item.IsCompleted ? Tone.Success : Tone.Normal }
                })
            {
                Visible = () => vm.HasQueueItems,
                Key = "convert.list"
            };
            Add(list);
            Message(() => list.Selected?.StatusMessage, Tone.Muted, () => vm.HasQueueItems);
            Buttons(
                Command("convert.runqueue", vm.StartQueueCommand).When(() => !vm.IsQueueProcessing && vm.HasPendingItems),
                Command("convert.pausequeue", vm.PauseQueueCommand).When(() => vm.IsQueueProcessing && !vm.IsQueuePaused),
                Command("convert.resumequeue", vm.ResumeQueueCommand).When(() => vm.IsQueueProcessing && vm.IsQueuePaused),
                Command("convert.up", vm.MoveQueueItemUpCommand, () => list.Selected).When(() => list.Selected?.IsPending == true),
                Command("convert.down", vm.MoveQueueItemDownCommand, () => list.Selected).When(() => list.Selected?.IsPending == true),
                Command("convert.remove", vm.RemoveQueueItemCommand, () => list.Selected).When(() => list.Selected != null && !list.Selected.IsProcessing),
                Command("convert.clearqueue", vm.ClearQueueCommand).When(() => vm.HasQueueItems));
        }

        private void AddHistory(ConversionViewModel vm)
        {
            Section("convert.history", () => vm.HasConversionHistory, true);
            ListRow<ConversionJob> list = new ListRow<ConversionJob>(
                Ui,
                () => vm.ConversionHistory,
                new ListColumn<ConversionJob>[]
                {
                    new ListColumn<ConversionJob>(Ui.Text["column.name"], 0, job => string.IsNullOrEmpty(job.Name) ? Path.GetFileName(job.TargetPath) : job.Name),
                    new ListColumn<ConversionJob>(Ui.Text["column.format"], 6, job => job.TargetFormat),
                    new ListColumn<ConversionJob>(Ui.Text["column.status"], 10, job => job.Status) { Tone = job => string.IsNullOrEmpty(job.ErrorMessage) ? Tone.Normal : Tone.Error }
                });
            Add(list);
            Message(() => list.Selected == null ? null : string.IsNullOrEmpty(list.Selected.ErrorMessage) ? list.Selected.TargetPath : list.Selected.ErrorMessage, Tone.Muted);
        }
    }
}
