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
    /// Tokenizer inspector, sample data and hardware details.
    /// </summary>
    public sealed class ToolsScreen : Page
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="ToolsScreen"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="vm">The view model.</param>
        public ToolsScreen(UiContext ui, ToolsViewModel vm)
            : base(ui, "tools", vm)
        {
            ArgumentNullException.ThrowIfNull(vm);
            Section("tools.samples");
            Note("tools.samples.text");
            Buttons(
                Command("tools.training", vm.CreateTrainingSamplesCommand),
                Command("tools.tuning", vm.CreateFineTuningSamplesCommand));

            Section("tools.tokenizer");
            Note("tools.tokenizer.text");
            Text("tools.input", () => vm.InputText, value => vm.InputText = value).Submit = () => vm.TokenizeCommand.Execute(null);
            Pick("tools.type", () => vm.TokenizerTypes, () => vm.TokenizerType, value => vm.TokenizerType = value).Enabled = () => vm.SelectedModel == null;
            PickRow<ModelEntry?> model = Pick<ModelEntry?>("tools.model", () => new ModelEntry?[] { null }.Concat(vm.AvailableModels), () => vm.SelectedModel, chosen => vm.SelectedModel = chosen, chosen => chosen?.Name ?? ui.Text["tools.model.none"]);
            model.Placeholder = ui.Text["tools.model.none"];
            Buttons(Command("tools.split", vm.TokenizeCommand).On("f9").AsPrimary());
            Func<bool> has = () => vm.HasResult;
            Facts(
                () => new LabeledValue[]
                {
                    Fact("model.tokenizer", vm.TokenizerSummary),
                    Fact("tools.count", vm.TokenCount.ToString("N0", ui.Text.Culture)),
                    Fact("tools.reconstructed", vm.Reconstructed),
                    Fact("tools.roundtrip", ui.Text[vm.RoundTrips ? "tools.roundtrip.yes" : "tools.roundtrip.no"]),
                    Fact("tools.vocabulary", vm.VocabularyPreview)
                },
                has);
            Add(new ListRow<TokenRow>(
                ui,
                () => vm.Tokens,
                new ListColumn<TokenRow>[]
                {
                    new ListColumn<TokenRow>("#", 6, token => token.Index.ToString(ui.Text.Culture)) { AlignRight = true },
                    new ListColumn<TokenRow>(ui.Text["tools.id"], 8, token => token.Id.ToString(ui.Text.Culture)) { AlignRight = true },
                    new ListColumn<TokenRow>(ui.Text["tools.token"], 0, token => "\"" + token.Text + "\"")
                })
            {
                Visible = has,
                MaxHeight = 10,
                Key = "tools.tokens"
            });

            Section("tools.hardware", null, true);
            Note("tools.reading", Tone.Accent, () => vm.IsReadingHardware);
            Facts(() => vm.HardwareDetails);
            Buttons(Command("tools.detect", vm.ReadHardwareCommand).On("f5"));
        }
    }
}
