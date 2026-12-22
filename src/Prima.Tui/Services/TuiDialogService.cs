namespace Prima.Tui.Services
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Threading.Tasks;
    using Prima.Tui.Dialogs;
    using Prima.Tui.Pages;
    using Prima.Workbench.Services;
    using TUIKit.Hosting;
    using TUIKit.Modals;

    /// <summary>
    /// Shows the dialogs that view models ask for.
    /// </summary>
    public sealed class TuiDialogService : IDialogService
    {
        private readonly TuiApplication _App;
        private readonly UiContext _Ui;

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiDialogService"/> class.
        /// </summary>
        /// <param name="app">The application.</param>
        /// <param name="ui">Theme, text and loop.</param>
        public TuiDialogService(TuiApplication app, UiContext ui)
        {
            ArgumentNullException.ThrowIfNull(app);
            ArgumentNullException.ThrowIfNull(ui);
            _App = app;
            _Ui = ui;
            _Ui.ShowAsync = ShowAsync;
            _Ui.PickAsync = (title, options, current) => ShowListAsync(title, string.Empty, options.Select(option => new ListEntry(option)).ToList(), current);
        }

        /// <summary>
        /// Shows a dialog and waits for its result. Works from any thread.
        /// </summary>
        /// <param name="dialog">The dialog.</param>
        /// <returns>The result, or null when it was dismissed.</returns>
        public Task<object?> ShowAsync(Modal dialog)
        {
            ArgumentNullException.ThrowIfNull(dialog);
            if (_Ui.Loop.IsCurrent)
            {
                return _App.ShowAsync(dialog);
            }

            TaskCompletionSource<object?> done = new TaskCompletionSource<object?>(TaskCreationOptions.RunContinuationsAsynchronously);
            _Ui.Loop.Post(
                async _ =>
                {
                    try
                    {
                        done.SetResult(await _App.ShowAsync(dialog));
                    }
                    catch (InvalidOperationException ex)
                    {
                        done.SetException(ex);
                    }
                },
                null);
            return done.Task;
        }

        /// <summary>
        /// Shows a list to choose from.
        /// </summary>
        /// <param name="title">The title.</param>
        /// <param name="message">Text above the list. Empty for none.</param>
        /// <param name="entries">The entries.</param>
        /// <param name="selected">The index that is selected first, or -1.</param>
        /// <returns>The index of the choice, or -1.</returns>
        public async Task<int> ShowListAsync(string title, string message, IReadOnlyList<ListEntry> entries, int selected)
        {
            return await ShowAsync(new ListDialog(_Ui, title, message, entries, selected)) as int? ?? -1;
        }

        /// <summary>
        /// Shows text to read.
        /// </summary>
        /// <param name="title">The title.</param>
        /// <param name="text">The text.</param>
        /// <returns>A task that completes when the dialog closes.</returns>
        public Task ShowTextAsync(string title, string text)
        {
            return ShowAsync(new TextDialog(_Ui, title, text));
        }

        /// <inheritdoc/>
        public Task ShowInfoAsync(string title, string message)
        {
            return ShowMessageAsync(title, message, Tone.Accent);
        }

        /// <inheritdoc/>
        public Task ShowWarningAsync(string title, string message)
        {
            return ShowMessageAsync(title, message, Tone.Warning);
        }

        /// <inheritdoc/>
        public Task ShowErrorAsync(string title, string message)
        {
            return ShowMessageAsync(title, message, Tone.Error);
        }

        /// <summary>
        /// Asks a question with two answers.
        /// </summary>
        /// <param name="title">The title.</param>
        /// <param name="message">The question.</param>
        /// <param name="yes">The button that agrees.</param>
        /// <param name="no">The button that does not. Escape means the same.</param>
        /// <param name="selected">The button that is selected at first: 0 agrees, 1 does not.</param>
        /// <param name="tone">The color.</param>
        /// <returns>True when the user agreed.</returns>
        public async Task<bool> AskAsync(string title, string message, string yes, string no, int selected, Tone tone)
        {
            return await ShowAsync(new MessageDialog(_Ui, title, message, new string[] { yes, no }, selected, tone)) is int choice && choice == 0;
        }

        /// <inheritdoc/>
        public Task<bool> ShowConfirmAsync(string title, string message)
        {
            return AskAsync(title, message, _Ui.Text["dialog.yes"], _Ui.Text["dialog.no"], 0, Tone.Accent);
        }

        /// <inheritdoc/>
        public Task<bool> ShowDeleteConfirmAsync(string itemName, string? detail = null)
        {
            string message = string.IsNullOrEmpty(detail) ? _Ui.Text.Format("dialog.delete.message", itemName) : detail;
            return AskAsync(_Ui.Text["dialog.delete.title"], message, _Ui.Text["dialog.delete.confirm"], _Ui.Text["dialog.cancel"], 1, Tone.Error);
        }

        /// <inheritdoc/>
        public Task<bool> ShowWarningConfirmAsync(string title, string message, string? detail = null)
        {
            string text = message + (string.IsNullOrEmpty(detail) ? string.Empty : "\n\n" + detail);
            return AskAsync(title, text, _Ui.Text["dialog.continue"], _Ui.Text["dialog.cancel"], 1, Tone.Warning);
        }

        /// <inheritdoc/>
        public async Task<int> ShowChoiceAsync(string title, string message, string[] options)
        {
            ArgumentNullException.ThrowIfNull(options);
            return await ShowAsync(new MessageDialog(_Ui, title, message, options, 0, Tone.Accent)) as int? ?? -1;
        }

        /// <inheritdoc/>
        public async Task<string?> ShowInputAsync(string title, string message, string? defaultValue = null)
        {
            return await ShowAsync(new InputDialog(_Ui, title, message, defaultValue ?? string.Empty)) as string;
        }

        /// <inheritdoc/>
        public async Task<string?> PickFolderAsync(string? title = null, string? startLocation = null)
        {
            string? folder = await PickAsync(title ?? _Ui.Text["dialog.path.folder"], PathMode.Folder, startLocation, string.Empty, null);
            if (folder != null && !Directory.Exists(folder))
            {
                try
                {
                    Directory.CreateDirectory(folder);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    await ShowErrorAsync(_Ui.Text["dialog.path.folder"], ex.Message);
                    return null;
                }
            }

            return folder;
        }

        /// <inheritdoc/>
        public Task<string?> PickOpenFileAsync(string? title = null, string[]? filters = null, string? startLocation = null)
        {
            return PickAsync(title ?? _Ui.Text["dialog.path.file"], PathMode.OpenFile, startLocation, string.Empty, filters);
        }

        /// <inheritdoc/>
        public async Task<string?> PickSaveFileAsync(string? title = null, string? defaultFileName = null, string[]? filters = null, string? startLocation = null)
        {
            string? folder = startLocation;
            string name = defaultFileName ?? string.Empty;
            while (true)
            {
                string? path = await PickAsync(title ?? _Ui.Text["dialog.path.saveas"], PathMode.SaveFile, folder, name, filters);
                if (path == null || !File.Exists(path)
                    || await AskAsync(_Ui.Text["dialog.replace.title"], _Ui.Text.Format("dialog.replace.message", path), _Ui.Text["dialog.replace.confirm"], _Ui.Text["dialog.cancel"], 1, Tone.Warning))
                {
                    return path;
                }

                folder = Path.GetDirectoryName(path);
                name = Path.GetFileName(path);
            }
        }

        /// <inheritdoc/>
        public async Task<string[]?> PickFilesAsync(string? title = null, string[]? filters = null, string? startLocation = null)
        {
            return await ShowAsync(new PathDialog(_Ui, title ?? _Ui.Text["dialog.path.files"], PathMode.OpenFiles, startLocation, string.Empty, PathDialog.ParseFilters(filters))) as string[];
        }

        private async Task<string?> PickAsync(string title, PathMode mode, string? folder, string name, IEnumerable<string>? filters)
        {
            // A start location can also be a file, which then means its folder.
            string? start = File.Exists(folder) ? Path.GetDirectoryName(folder) : folder;
            string[]? paths = await ShowAsync(new PathDialog(_Ui, title, mode, start, name, PathDialog.ParseFilters(filters))) as string[];
            return paths == null || paths.Length == 0 ? null : paths[0];
        }

        private Task ShowMessageAsync(string title, string message, Tone tone)
        {
            return ShowAsync(new MessageDialog(_Ui, title, message, new string[] { _Ui.Text["dialog.ok"] }, 0, tone));
        }

    }
}
