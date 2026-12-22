namespace Prima.Desktop.Utilities
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using Avalonia;
    using Avalonia.Controls;
    using Avalonia.Controls.ApplicationLifetimes;
    using Avalonia.Input;
    using Microsoft.Extensions.DependencyInjection;
    using Prima.Desktop.Views;
    using Prima.Workbench.Data;
    using Prima.Workbench.Models;
    using Prima.Workbench.Services;
    using Prima.Workbench.Utilities;
    using Prima.Workbench.ViewModels;

    /// <summary>
    /// Builds Prima's menus: the macOS application menu (the bold "Prima" menu) and the window menus
    /// (File, Edit, View, Window, Help) that macOS shows in its menu bar. Each window gets its own items,
    /// because a native menu item can belong to only one menu.
    /// </summary>
    public sealed class AppMenu
    {
        private readonly App _App;
        private readonly bool _IsMacOS = OperatingSystem.IsMacOS();
        private readonly List<KeyValuePair<NativeMenuItem, string>> _ThemeItems = new List<KeyValuePair<NativeMenuItem, string>>();
        private string _Theme = "Default";

        /// <summary>
        /// Initializes a new instance of the <see cref="AppMenu"/> class.
        /// </summary>
        /// <param name="app">The application, which applies themes.</param>
        public AppMenu(App app)
        {
            _App = app ?? throw new ArgumentNullException(nameof(app));
        }

        /// <summary>
        /// The application menu. macOS adds Services, Hide, Show All and Quit after these.
        /// </summary>
        /// <returns>The menu.</returns>
        public NativeMenu BuildApplicationMenu()
        {
            NativeMenu menu = new NativeMenu();
            menu.Items.Add(Item("About Prima", ShowAbout));
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(Item("Settings...", () => Navigate("settings"), Key.OemComma));
            return menu;
        }

        /// <summary>
        /// The menu bar of a window.
        /// </summary>
        /// <param name="window">The window, closed and minimized by the Window menu.</param>
        /// <returns>The menu.</returns>
        public NativeMenu BuildWindowMenu(Window window)
        {
            ArgumentNullException.ThrowIfNull(window);
            NativeMenu bar = new NativeMenu();

            NativeMenu file = new NativeMenu();
            file.Items.Add(Item("New Training Run", () => Navigate("training"), Key.N));
            file.Items.Add(Item("Add Data Folder...", () => Run<DataLibraryViewModel>("data", vm => vm.AddFolderCommand.ExecuteAsync(null))));
            file.Items.Add(Item("Load Model...", () => Run<InferenceViewModel>("inference", vm => vm.BrowseModelCommand.ExecuteAsync(null)), Key.O));
            file.Items.Add(new NativeMenuItemSeparator());
            file.Items.Add(Item("Close Window", window.Close, Key.W));
            bar.Items.Add(new NativeMenuItem("File") { Menu = file });

            NativeMenu edit = new NativeMenu();
            edit.Items.Add(Item("Undo", () => WithTextBox(window, box => box.Undo()), Key.Z));
            edit.Items.Add(Item("Redo", () => WithTextBox(window, box => box.Redo()), Key.Z, true));
            edit.Items.Add(new NativeMenuItemSeparator());
            edit.Items.Add(Item("Cut", () => WithTextBox(window, box => box.Cut()), Key.X));
            edit.Items.Add(Item("Copy", () => WithTextBox(window, box => box.Copy()), Key.C));
            edit.Items.Add(Item("Paste", () => WithTextBox(window, box => box.Paste()), Key.V));
            edit.Items.Add(Item("Select All", () => WithTextBox(window, box => box.SelectAll()), Key.A));
            bar.Items.Add(new NativeMenuItem("Edit") { Menu = edit });

            NativeMenu view = new NativeMenu();
            view.Items.Add(Item("Home", () => Navigate("home"), Key.D0));
            view.Items.Add(new NativeMenuItemSeparator());
            view.Items.Add(Item("Training", () => Navigate("training"), Key.D1));
            view.Items.Add(Item("Fine-Tuning", () => Navigate("finetuning"), Key.D2));
            view.Items.Add(Item("Inference", () => Navigate("inference"), Key.D3));
            view.Items.Add(Item("Models", () => Navigate("models"), Key.D4));
            view.Items.Add(Item("Data", () => Navigate("data"), Key.D5));
            view.Items.Add(Item("Convert", () => Navigate("conversion"), Key.D6));
            view.Items.Add(new NativeMenuItemSeparator());
            NativeMenu themes = new NativeMenu();
            foreach (string theme in ThemePalettes.ThemeNames)
            {
                if (theme == ThemePalettes.All[0].Name)
                {
                    themes.Items.Add(new NativeMenuItemSeparator());
                }

                string name = theme;
                NativeMenuItem item = Item(name, () => _ = ChooseThemeAsync(name));
                item.ToggleType = MenuItemToggleType.Radio;
                item.IsChecked = string.Equals(name, _Theme, StringComparison.OrdinalIgnoreCase);
                _ThemeItems.Add(new KeyValuePair<NativeMenuItem, string>(item, name));
                themes.Items.Add(item);
            }

            view.Items.Add(new NativeMenuItem("Theme") { Menu = themes });
            bar.Items.Add(new NativeMenuItem("View") { Menu = view });

            if (_IsMacOS)
            {
                NativeMenu windows = new NativeMenu();
                windows.Items.Add(Item("Minimize", () => window.WindowState = WindowState.Minimized, Key.M));
                windows.Items.Add(Item("Zoom", () => window.WindowState = window.WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized));
                windows.Items.Add(new NativeMenuItemSeparator());
                windows.Items.Add(Item("Bring All to Front", BringAllToFront));
                bar.Items.Add(new NativeMenuItem("Window") { Menu = windows });
            }

            NativeMenu help = new NativeMenu();
            help.Items.Add(Item("Prima Documentation", () => WebLinks.Open(WebLinks.Documentation)));
            help.Items.Add(Item("What's New", () => WebLinks.Open(WebLinks.Changelog)));
            help.Items.Add(new NativeMenuItemSeparator());
            help.Items.Add(Item("Prima on GitHub", () => WebLinks.Open(WebLinks.Repository)));
            help.Items.Add(Item("Join the Discord Community", () => WebLinks.Open(WebLinks.Discord)));
            help.Items.Add(Item("Report an Issue", () => WebLinks.Open(WebLinks.Issues)));
            if (!_IsMacOS)
            {
                help.Items.Add(new NativeMenuItemSeparator());
                help.Items.Add(Item("About Prima", ShowAbout));
            }

            bar.Items.Add(new NativeMenuItem("Help") { Menu = help });
            return bar;
        }

        /// <summary>
        /// Marks the theme in use in every Theme menu.
        /// </summary>
        /// <param name="theme">The theme name.</param>
        public void ShowTheme(string theme)
        {
            _Theme = theme ?? "Default";
            foreach (KeyValuePair<NativeMenuItem, string> pair in _ThemeItems)
            {
                pair.Key.IsChecked = string.Equals(pair.Value, _Theme, StringComparison.OrdinalIgnoreCase);
            }
        }

        private NativeMenuItem Item(string header, Action run, Key? key = null, bool shift = false)
        {
            NativeMenuItem item = new NativeMenuItem(header);
            if (key.HasValue)
            {
                // Command on macOS, Control elsewhere.
                KeyModifiers modifiers = _IsMacOS ? KeyModifiers.Meta : KeyModifiers.Control;
                if (shift)
                {
                    modifiers |= KeyModifiers.Shift;
                }

                item.Gesture = new KeyGesture(key.Value, modifiers);
            }

            item.Click += (sender, args) =>
            {
                try
                {
                    run();
                }
                catch (Exception ex)
                {
                    AppLog.Problem($"Menu command '{header}' failed", ex);
                }
            };
            return item;
        }

        private static void Navigate(string key)
        {
            App.Services?.GetService<INavigationService>()?.NavigateTo(key);
        }

        private static void Run<T>(string key, Func<T, Task> action) where T : class
        {
            INavigationService? navigation = App.Services?.GetService<INavigationService>();
            if (navigation == null)
            {
                return;
            }

            navigation.NavigateTo(key);
            if (navigation.CurrentWorkspace is T vm)
            {
                _ = action(vm);
            }
        }

        private static void WithTextBox(Window window, Action<TextBox> action)
        {
            if (TopLevel.GetTopLevel(window)?.FocusManager?.GetFocusedElement() is TextBox box)
            {
                action(box);
            }
        }

        private async Task ChooseThemeAsync(string theme)
        {
            _App.SetTheme(theme);
            ShowTheme(theme);
            INavigationService? navigation = App.Services?.GetService<INavigationService>();
            if (navigation?.CurrentWorkspace is SettingsViewModel settings)
            {
                // The open Settings screen shows the choice; saving it is left to its Save button, as for its own list.
                settings.Theme = theme;
                return;
            }

            ISettingsRepository? repository = App.Services?.GetService<ISettingsRepository>();
            if (repository != null)
            {
                await repository.UpdateAsync(settings => settings.Theme = theme);
            }
        }

        private static void ShowAbout()
        {
            SplashScreen about = new SplashScreen(true);
            Window? owner = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
            about.WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            if (owner != null)
            {
                about.Show(owner);
            }
            else
            {
                about.Show();
            }
        }

        private static void BringAllToFront()
        {
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                foreach (Window window in desktop.Windows)
                {
                    window.Activate();
                }

                desktop.MainWindow?.Activate();
            }
        }
    }
}
