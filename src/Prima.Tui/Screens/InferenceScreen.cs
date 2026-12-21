namespace Prima.Tui.Screens
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using Prima.Tui.Pages;
    using Prima.Tui.Text;
    using Prima.Workbench.Data;
    using Prima.Workbench.Models;
    using Prima.Workbench.ViewModels;

    /// <summary>
    /// Gives a prompt to a model and shows what it writes.
    /// </summary>
    public sealed class InferenceScreen : Page
    {
        private readonly IModelRepository _Models;

        /// <summary>
        /// Initializes a new instance of the <see cref="InferenceScreen"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="vm">The view model.</param>
        /// <param name="models">Supplies the models to choose from.</param>
        public InferenceScreen(UiContext ui, InferenceViewModel vm, IModelRepository models)
            : base(ui, "inference", vm)
        {
            ArgumentNullException.ThrowIfNull(vm);
            ArgumentNullException.ThrowIfNull(models);
            _Models = models;
            AddMain(vm);
            AddSettings(vm);
            AddHistory(vm);
            vm.PropertyChanged += (sender, change) =>
            {
                if (change.PropertyName == nameof(InferenceViewModel.IsModelLoaded) && vm.IsModelLoaded)
                {
                    FocusKey("inference.prompt");
                }
            };
        }

        private void AddMain(InferenceViewModel vm)
        {
            Section("inference.model");
            Message(() => vm.ModelInfo, Tone.Normal);
            Message(() => Ui.Text.Format("inference.hot", vm.GpuTemperature) + (vm.IsThrottling ? " " + Ui.Text["inference.throttling"] : string.Empty), Tone.Warning, () => vm.ShowThermalWarning);
            Note("inference.loading", Tone.Accent, () => vm.IsLoadingModel);
            Buttons(
                Do("inference.library", () => ChooseModel(vm), () => !vm.IsLoadingModel && !vm.IsGenerating).On("ctrl+o"),
                Command("inference.file", vm.BrowseModelCommand),
                Command("inference.details", vm.ToggleModelDetailsCommand).When(() => vm.IsModelLoaded),
                Command("inference.unload", vm.UnloadModelCommand).When(() => vm.IsModelLoaded));
            Cover("vm.LoadModelCommand");
            Facts(
                () => new LabeledValue[]
                {
                    Fact("model.file", vm.ModelFileName),
                    Fact("model.size", vm.ModelFileSize),
                    Fact("model.architecture", vm.ModelArchitecture),
                    Fact("model.tokenizer", vm.ModelTokenizer),
                    Fact("model.context", vm.ModelContextSize),
                    Fact("model.parameters", vm.ModelParameters),
                    Fact("model.trainedon", vm.ModelTrainedOn)
                },
                () => vm.ShowModelDetails);

            Section("inference.prompt");
            Add(new EditorRow(Ui, () => vm.Prompt, value => vm.Prompt = value) { Key = "inference.prompt", Placeholder = Ui.Text["inference.prompt.none"], Help = Ui.Text["inference.prompt.help"], Lines = 4 });
            Cover("vm.Prompt");
            Pick("inference.template", () => vm.PromptTemplates, () => vm.SelectedTemplate, chosen => vm.SelectedTemplate = chosen, chosen => chosen.Name).Placeholder = Ui.Text["inference.template.none"];
            Buttons(
                Command("inference.generate", vm.GenerateCommand).On("f9").AsPrimary().When(() => vm.IsModelLoaded && !vm.IsGenerating),
                Command("inference.stop", vm.StopGenerationCommand).On("f8").When(() => vm.IsGenerating),
                Command("inference.previous", vm.PreviousPromptCommand).On("alt+up"),
                Command("inference.next", vm.NextPromptCommand).On("alt+down"));

            Section("inference.output");
            Add(new OutputRow(Ui, () => vm.DisplayOutput, true) { Key = "inference.output", Placeholder = Ui.Text["inference.output.none"], Lines = 6, Fill = true });
            Message(() => DescribeOutput(vm), Tone.Muted, () => vm.TokenCount > 0 || vm.IsGenerating);
            Note("inference.limit", Tone.Warning, () => vm.ShowRateLimitWarning);
            Note("inference.timeout", Tone.Warning, () => vm.ShowTimeoutWarning);
            Func<bool> hasOutput = () => !string.IsNullOrEmpty(vm.Output);
            Buttons(
                Command("inference.copy", vm.CopyOutputCommand).When(hasOutput).On("ctrl+y"),
                Command("inference.save", vm.SaveOutputCommand).When(hasOutput),
                Command("inference.clear", vm.ClearOutputCommand).When(hasOutput));
        }

        private void AddSettings(InferenceViewModel vm)
        {
            Section("inference.settings", null, true);
            Pick("inference.style", () => vm.TemperaturePresets, () => vm.SelectedTemperaturePreset, value => vm.SelectedTemperaturePreset = value);
            Number("inference.temperature", () => (decimal)vm.Temperature, value => vm.Temperature = (float)value, 0, 2, 0.1m);
            Number("inference.length", () => vm.MaxLength, value => vm.MaxLength = (int)value, 1, 2048, 50);
            Toggle("inference.stream", () => vm.StreamTokens, on => vm.StreamTokens = on);
            Toggle("inference.special", () => vm.IncludeSpecialTokens, on => vm.IncludeSpecialTokens = on);
            Toggle("inference.sampling", () => vm.UseAdvancedSettings, on => vm.UseAdvancedSettings = on).Expander = true;
            Func<bool> advanced = () => vm.UseAdvancedSettings;
            Number("inference.topk", () => vm.TopK, value => vm.TopK = (int)value, 0, 200, 5).Visible = advanced;
            Number("inference.topp", () => (decimal)vm.TopP, value => vm.TopP = (float)value, 0, 1, 0.05m).Visible = advanced;
            Number("inference.repetition", () => (decimal)vm.RepetitionPenalty, value => vm.RepetitionPenalty = (float)value, 0.5m, 2, 0.1m).Visible = advanced;
        }

        private void AddHistory(InferenceViewModel vm)
        {
            Section("inference.history", null, true);
            ListRow<ConversationEntry> list = Add(new ListRow<ConversationEntry>(
                Ui,
                () => vm.ConversationHistory,
                new ListColumn<ConversationEntry>[]
                {
                    new ListColumn<ConversationEntry>(Ui.Text["column.time"], 8, entry => entry.Timestamp.ToString("HH:mm:ss", Ui.Text.Culture)),
                    new ListColumn<ConversationEntry>(Ui.Text["column.prompt"], 0, entry => entry.Prompt)
                })
            {
                EmptyText = () => Ui.Text["inference.history.none"],
                SelectionChanged = entry => vm.SelectedConversation = entry,
                OpenHint = Ui.Text["inference.reuse"],
                Key = "inference.history"
            });
            list.Open = entry =>
            {
                vm.SelectedConversation = entry;
                vm.UseSelectedConversationCommand.Execute(null);
                FocusKey("inference.prompt");
            };
            Cover("vm.SelectedConversation");
            Func<bool> any = () => vm.ConversationHistory.Count > 0;
            Buttons(
                Command("inference.reuse", vm.UseSelectedConversationCommand).When(any),
                Command("inference.new", vm.NewConversationCommand).When(any),
                Command("inference.saveas", vm.SaveConversationCommand).When(any),
                Command("inference.open", vm.LoadConversationCommand));
        }

        private string DescribeOutput(InferenceViewModel vm)
        {
            List<string> parts = new List<string> { Ui.Text.Format("inference.tokens", vm.TokenCount) };
            if (vm.HasTokensPerSecond)
            {
                parts.Add(vm.RateLimitStatus);
            }

            if (vm.IsGenerating)
            {
                parts.Add(vm.TimeoutStatus);
            }

            return string.Join("  ", parts.Where(part => !string.IsNullOrEmpty(part)));
        }

        private async void ChooseModel(InferenceViewModel vm)
        {
            List<ModelEntry> models = new List<ModelEntry>();
            await foreach (ModelEntry model in _Models.GetByFormatAsync(ModelFormat.PrimaBinary))
            {
                if (System.IO.File.Exists(model.FilePath))
                {
                    models.Add(model);
                }
            }

            if (models.Count == 0)
            {
                vm.BrowseModelCommand.Execute(null);
                return;
            }

            int chosen = Ui.PickAsync == null ? -1 : await Ui.PickAsync(Ui.Text["inference.library"], models.Select(model => SafeText.OneLine(model.Name)).ToList(), -1);
            if (chosen >= 0)
            {
                await vm.LoadModelCommand.ExecuteAsync(models[chosen].FilePath);
                FocusKey("inference.prompt");
            }
        }
    }
}
