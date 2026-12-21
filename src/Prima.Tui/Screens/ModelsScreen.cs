namespace Prima.Tui.Screens
{
    using System;
    using Prima.Tui.Pages;
    using Prima.Tui.Text;
    using Prima.Workbench.Data;
    using Prima.Workbench.ViewModels;

    /// <summary>
    /// The model library.
    /// </summary>
    public sealed class ModelsScreen : Page
    {
        private readonly ModelLibraryViewModel _Library;

        /// <summary>
        /// Initializes a new instance of the <see cref="ModelsScreen"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="vm">The view model.</param>
        public ModelsScreen(UiContext ui, ModelLibraryViewModel vm)
            : base(ui, "models", vm)
        {
            ArgumentNullException.ThrowIfNull(vm);
            _Library = vm;
            InitialFocus = Key + ".list";
            AddList(vm);
            AddRename(vm);
            AddDetails(vm);
        }

        /// <inheritdoc/>
        public override bool GoBack()
        {
            if (_Library.IsRenameDialogOpen)
            {
                _Library.CancelRenameCommand.Execute(null);
                return true;
            }

            if (_Library.IsDetailsOpen)
            {
                _Library.CloseDetailsCommand.Execute(null);
                return true;
            }

            return false;
        }

        private void AddList(ModelLibraryViewModel vm)
        {
            Func<bool> listing = () => !vm.IsDetailsOpen && !vm.IsRenameDialogOpen;
            Section(null, listing);
            Text("models.search", () => vm.SearchText, value => vm.SearchText = value).Placeholder = Ui.Text["models.search.none"];
            Pick("models.format", () => vm.FormatOptions, () => vm.SelectedFormat, value => vm.SelectedFormat = value);
            Pick("models.status", () => vm.StatusOptions, () => vm.SelectedStatus, value => vm.SelectedStatus = value);
            Pick("models.sort", () => vm.SortOptions, () => vm.SelectedSort, value => vm.SelectedSort = value);
            Buttons(
                Command("models.import", vm.ImportModelCommand).On("ctrl+o").When(listing),
                Command("action.refresh", vm.RefreshListCommand).On("f5").When(listing));
            Do("action.search", () => FocusKey("models.search")).On("/").When(listing);

            Section("screen.models", listing);
            ListRow<ModelEntry> list = new ListRow<ModelEntry>(
                Ui,
                () => vm.Models,
                new ListColumn<ModelEntry>[]
                {
                    new ListColumn<ModelEntry>(Ui.Text["column.name"], 0, model => model.Name),
                    new ListColumn<ModelEntry>(Ui.Text["column.format"], 11, model => model.Format.ToString()) { MinimumListWidth = 64 },
                    new ListColumn<ModelEntry>(Ui.Text["column.size"], 9, model => DisplayFormat.Bytes(Ui.Text, model.FileSize)) { AlignRight = true },
                    new ListColumn<ModelEntry>(Ui.Text["column.loss"], 7, model => model.TrainingLoss?.ToString("0.000", Ui.Text.Culture) ?? string.Empty) { AlignRight = true, MinimumListWidth = 92 },
                    new ListColumn<ModelEntry>(Ui.Text["column.status"], 12, model => Ui.Text[StatusKey(model)]) { Tone = model => model.Status == ModelStatus.Ready ? Tone.Success : Tone.Warning },
                    new ListColumn<ModelEntry>(Ui.Text["column.added"], 11, model => DisplayFormat.Ago(Ui.Text, model.CreatedAt)) { MinimumListWidth = 76 }
                })
            {
                Fill = true,
                MaxHeight = 6,
                Key = "models.list",
                Help = Ui.Text["models.list.help"],
                SelectionChanged = model => vm.SelectedModel = model,
                EmptyText = () => Ui.Text[vm.IsLoading ? "models.loading" : IsFiltered(vm) ? "models.nomatch" : "models.empty"]
            };
            Add(list);

            Func<object?> selected = () => list.Selected;
            Func<bool> any = () => listing() && list.Selected != null;
            Func<bool> ready = () => any() && list.Selected!.Status == ModelStatus.Ready;
            Func<bool> usable = () => ready() && list.Selected!.Format == ModelFormat.PrimaBinary;
            ButtonsRow actions = Buttons(
                Command("models.chat", vm.OpenInInferenceCommand, selected).When(usable),
                Command("models.tune", vm.OpenInFineTuningCommand, selected).When(usable),
                Command("models.convert", vm.OpenInConversionCommand, selected).When(usable),
                Command("models.locate", vm.RelocateModelCommand, selected).When(() => any() && list.Selected!.Status == ModelStatus.Missing),
                Command("models.details", vm.ViewDetailsCommand, selected).When(any),
                Command("models.rename", vm.StartRenameCommand, selected).On("f2").When(any),
                Command("models.duplicate", vm.DuplicateModelCommand, selected).When(ready),
                Command("action.showfolder", vm.ShowInExplorerCommand, selected).When(ready),
                Command("models.remove", vm.DeleteModelCommand, selected).On("delete").When(any));
            list.Open = model => OpenMenu(model.Name, actions);
            list.OpenHint = Ui.Text["hint.actions"];
        }

        private void AddRename(ModelLibraryViewModel vm)
        {
            Section("models.renaming", () => vm.IsRenameDialogOpen);
            Note("models.renaming.text");
            Text("models.newname", () => vm.RenameNewName, value => vm.RenameNewName = value).Submit = () => vm.ConfirmRenameCommand.Execute(null);
            Buttons(
                Command("models.rename", vm.ConfirmRenameCommand).When(() => vm.IsRenameDialogOpen),
                Command("dialog.cancel", vm.CancelRenameCommand).When(() => vm.IsRenameDialogOpen));
        }

        private void AddDetails(ModelLibraryViewModel vm)
        {
            Func<bool> open = () => vm.IsDetailsOpen && !vm.IsRenameDialogOpen;
            Section("models.detailsof", open);
            Message(() => vm.DetailsModel?.Name, Tone.Accent);
            Message(() => vm.DetailsModel?.FilePath, Tone.Muted);
            Gap();
            Message(() => vm.DetailsMetadata);
            Section("models.lineage", () => open() && !string.IsNullOrEmpty(vm.DetailsLineage), true);
            Message(() => vm.DetailsLineage);
            Section("models.training", () => open() && !string.IsNullOrEmpty(vm.DetailsTrainingInfo), true);
            Message(() => vm.DetailsTrainingInfo);
            Section(null, open);
            Gap();
            Buttons(Command("action.close", vm.CloseDetailsCommand).When(open));
        }

        private static bool IsFiltered(ModelLibraryViewModel vm)
        {
            return !string.IsNullOrWhiteSpace(vm.SearchText) || vm.SelectedFormat != "All" || vm.SelectedStatus != "All";
        }

        private static string StatusKey(ModelEntry model)
        {
            switch (model.Status)
            {
                case ModelStatus.Ready:
                    return "status.ready";
                case ModelStatus.Missing:
                    return "status.missing";
                default:
                    return "status.error";
            }
        }
    }
}
