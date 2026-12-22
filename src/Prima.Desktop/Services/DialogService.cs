using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Prima.Desktop.Views;
using Prima.Workbench.Services;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Prima.Desktop.Services;

public class DialogService : IDialogService
{
    private Window? MainWindow =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    public Task ShowInfoAsync(string title, string message)
    {
        return ShowAsync(ConfirmationDialogViewModel.CreateInfo(title, message));
    }

    public Task ShowWarningAsync(string title, string message)
    {
        return ShowAsync(ConfirmationDialogViewModel.CreateNotice(title, message));
    }

    public Task ShowErrorAsync(string title, string message)
    {
        return ShowAsync(ConfirmationDialogViewModel.CreateError(title, message));
    }

    public Task<bool> ShowConfirmAsync(string title, string message)
    {
        return ShowAsync(ConfirmationDialogViewModel.CreateConfirm(title, message));
    }

    /// <summary>
    /// Shows one of Prima's own dialogs, which follow the theme, over the main window.
    /// </summary>
    /// <param name="vm">What the dialog says.</param>
    /// <returns>True when the confirm button was pressed.</returns>
    private async Task<bool> ShowAsync(ConfirmationDialogViewModel vm)
    {
        if (MainWindow == null) return false;
        ConfirmationDialog dialog = new ConfirmationDialog { DataContext = vm };
        await dialog.ShowDialog(MainWindow);
        return dialog.Result;
    }

    public async Task<bool> ShowDeleteConfirmAsync(string itemName, string? detail = null)
    {
        if (MainWindow == null) return false;

        var vm = ConfirmationDialogViewModel.CreateDelete(itemName, detail);
        var dialog = new ConfirmationDialog { DataContext = vm };
        await dialog.ShowDialog(MainWindow);
        return dialog.Result;
    }

    public async Task<bool> ShowWarningConfirmAsync(string title, string message, string? detail = null)
    {
        if (MainWindow == null) return false;

        var vm = ConfirmationDialogViewModel.CreateWarning(title, message, detail);
        var dialog = new ConfirmationDialog { DataContext = vm };
        await dialog.ShowDialog(MainWindow);
        return dialog.Result;
    }

    public async Task<string?> PickFolderAsync(string? title = null, string? startLocation = null)
    {
        if (MainWindow == null) return null;

        var options = new FolderPickerOpenOptions
        {
            Title = title ?? "Select Folder",
            AllowMultiple = false
        };

        if (!string.IsNullOrEmpty(startLocation))
        {
            options.SuggestedStartLocation = await MainWindow.StorageProvider.TryGetFolderFromPathAsync(startLocation);
        }

        var result = await MainWindow.StorageProvider.OpenFolderPickerAsync(options);
        return result.Count > 0 ? result[0].Path.LocalPath : null;
    }

    public async Task<string?> PickOpenFileAsync(string? title = null, string[]? filters = null, string? startLocation = null)
    {
        if (MainWindow == null) return null;

        var options = new FilePickerOpenOptions
        {
            Title = title ?? "Open File",
            AllowMultiple = false,
            FileTypeFilter = CreateFileFilters(filters)
        };

        if (!string.IsNullOrEmpty(startLocation))
        {
            options.SuggestedStartLocation = await MainWindow.StorageProvider.TryGetFolderFromPathAsync(startLocation);
        }

        var result = await MainWindow.StorageProvider.OpenFilePickerAsync(options);
        return result.Count > 0 ? result[0].Path.LocalPath : null;
    }

    public async Task<string?> PickSaveFileAsync(string? title = null, string? defaultFileName = null, string[]? filters = null, string? startLocation = null)
    {
        if (MainWindow == null) return null;

        var options = new FilePickerSaveOptions
        {
            Title = title ?? "Save File",
            SuggestedFileName = defaultFileName,
            FileTypeChoices = CreateFileFilters(filters)
        };

        if (!string.IsNullOrEmpty(startLocation))
        {
            options.SuggestedStartLocation = await MainWindow.StorageProvider.TryGetFolderFromPathAsync(startLocation);
        }

        var result = await MainWindow.StorageProvider.SaveFilePickerAsync(options);
        return result?.Path.LocalPath;
    }

    public async Task<string[]?> PickFilesAsync(string? title = null, string[]? filters = null, string? startLocation = null)
    {
        if (MainWindow == null) return null;

        var options = new FilePickerOpenOptions
        {
            Title = title ?? "Select Files",
            AllowMultiple = true,
            FileTypeFilter = CreateFileFiltersFromExtensions(filters)
        };

        if (!string.IsNullOrEmpty(startLocation))
        {
            options.SuggestedStartLocation = await MainWindow.StorageProvider.TryGetFolderFromPathAsync(startLocation);
        }

        var result = await MainWindow.StorageProvider.OpenFilePickerAsync(options);
        if (result.Count == 0) return null;

        var paths = new string[result.Count];
        for (int i = 0; i < result.Count; i++)
            paths[i] = result[i].Path.LocalPath;

        return paths;
    }

    public async Task<int> ShowChoiceAsync(string title, string message, string[] options)
    {
        if (MainWindow == null || options.Length == 0) return -1;

        // Every option is a button with its own label
        ChoiceDialogViewModel vm = new ChoiceDialogViewModel(title, message, options);
        ChoiceDialog dialog = new ChoiceDialog { DataContext = vm };
        await dialog.ShowDialog(MainWindow);
        return vm.SelectedIndex;
    }

    public async Task<string?> ShowInputAsync(string title, string message, string? defaultValue = null)
    {
        if (MainWindow == null) return null;

        var vm = new InputDialogViewModel(title, message, defaultValue);
        var dialog = new InputDialog { DataContext = vm };
        await dialog.ShowDialog(MainWindow);
        return vm.Confirmed ? vm.InputText : null;
    }

    private static List<FilePickerFileType>? CreateFileFiltersFromExtensions(string[]? extensions)
    {
        if (extensions == null || extensions.Length == 0)
            return null;

        // Convert simple extensions like [".txt", ".jsonl"] to FilePickerFileType
        var patterns = new List<string>();
        foreach (var ext in extensions)
        {
            patterns.Add(ext.StartsWith('.') ? $"*{ext}" : $"*.{ext}");
        }

        return new List<FilePickerFileType>
        {
            new("Data Files") { Patterns = patterns }
        };
    }

    private static List<FilePickerFileType>? CreateFileFilters(string[]? filters)
    {
        if (filters == null || filters.Length == 0)
            return null;

        var result = new List<FilePickerFileType>();
        foreach (var filter in filters)
        {
            var parts = filter.Split('|');
            if (parts.Length >= 2)
            {
                result.Add(new FilePickerFileType(parts[0]) { Patterns = parts[1].Split(';') });
            }
        }
        return result;
    }
}
