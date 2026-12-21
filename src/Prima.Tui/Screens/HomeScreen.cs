namespace Prima.Tui.Screens
{
    using System;
    using System.Collections.Generic;
    using Prima.Tui.Pages;
    using Prima.Tui.Shell;
    using Prima.Workbench.Models;
    using Prima.Workbench.ViewModels;

    /// <summary>
    /// What Prima does and where to start.
    /// </summary>
    public sealed class HomeScreen : Page
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="HomeScreen"/> class.
        /// </summary>
        /// <param name="ui">Theme, text and loop.</param>
        /// <param name="vm">The view model.</param>
        /// <param name="library">Supplies the library.</param>
        /// <param name="data">Supplies the datasets.</param>
        public HomeScreen(UiContext ui, HomeViewModel vm, ModelLibraryViewModel library, DataLibraryViewModel data)
            : base(ui, "home", vm)
        {
            ArgumentNullException.ThrowIfNull(vm);
            ArgumentNullException.ThrowIfNull(library);
            ArgumentNullException.ThrowIfNull(data);

            IReadOnlyList<string> logo = SplashView.ReadLogo(ui.Ascii);
            Section(null);
            Note("home.intro", Tone.Normal);

            Section("home.start");
            Note("home.start.text");
            Gap();
            Buttons(Command("home.data", vm.GoToCommand, () => "data").AsPrimary());
            Note("home.data.text");
            Gap();
            Buttons(Command("home.train", vm.GoToCommand, () => "training"));
            Note("home.train.text");
            Gap();
            Buttons(Command("home.tune", vm.GoToCommand, () => "finetuning"));
            Note("home.tune.text");
            Gap();
            Buttons(Command("home.chat", vm.GoToCommand, () => "inference"));
            Note("home.chat.text");
            Gap();
            Buttons(Do("home.sample", () => vm.GoToCommand.Execute("tools")));
            Note("home.sample.text");

            Section("home.library", null, true);
            Facts(() => new LabeledValue[]
            {
                Fact("screen.models", library.Models.Count.ToString(ui.Text.Culture)),
                Fact("screen.data", data.Datasets.Count.ToString(ui.Text.Culture))
            });
            Buttons(
                Command("home.models", vm.GoToCommand, () => "models"),
                Command("home.settings", vm.GoToCommand, () => "settings"));

            Section("home.about", null, true);
            Message(() => string.Join("\n", logo), Tone.Accent, () => HasTwoColumns);
            Gap(() => HasTwoColumns);
            Note("home.about.text");
            Gap();
            Buttons(
                Command("home.source", vm.OpenRepositoryCommand),
                Command("home.license", vm.OpenLicenseCommand));
            Message(() => vm.RepositoryUrl, Tone.Accent);
            Message(() => vm.Copyright + "  " + CommandLine.Version, Tone.Muted);
        }
    }
}
