using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Material.Icons;
using Prima.Desktop.Data;
using Prima.Desktop.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Prima.Desktop.ViewModels;

public partial class DataLibraryViewModel : WorkspaceViewModel
{
    private readonly IDatasetRepository _datasetRepository;
    private readonly IDialogService _dialogService;
    private readonly INavigationService _navigationService;
    private readonly ITrainingRunRepository _trainingRunRepository;
    private readonly IModelRepository _modelRepository;
    private readonly INotificationService _notificationService;
    private readonly IPrimaDatabase _database;

    public override string Title => "Training Data Library";
    public override MaterialIconKind Icon => MaterialIconKind.Folder;
    public override string NavigationKey => "data";

    // Size warning thresholds
    private const long MinRecommendedSize = 10_000; // 10KB minimum recommended
    private const long MaxRecommendedSize = 10_000_000_000; // 10GB maximum recommended
    private const int MinRecommendedTokens = 1_000; // 1K tokens minimum
    private const int MaxRecommendedTokens = 100_000_000; // 100M tokens max

    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private string _selectedFormat = "All";
    [ObservableProperty] private DatasetEntry? _selectedDataset;
    [ObservableProperty] private bool _isLoading;

    // Import options
    [ObservableProperty] private bool _copyToLibraryOnImport = false;
    [ObservableProperty] private bool _promptForNameOnImport = true;

    // Filter by training data
    [ObservableProperty] private string _selectedTrainingDataFilter = "All";
    [ObservableProperty] private bool _isFilteringByTrainedModels;

    // Preview Panel
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPreview))]
    private bool _showPreview;

    [ObservableProperty] private string _previewTitle = "";
    [ObservableProperty] private string _previewContent = "";
    [ObservableProperty] private string _previewFileName = "";
    [ObservableProperty] private int _previewFileCount;
    [ObservableProperty] private int _previewRecordCount;
    [ObservableProperty] private string _previewTotalSize = "";

    public bool HasPreview => ShowPreview;

    public ObservableCollection<string> PreviewFileList { get; } = new();

    public ObservableCollection<DatasetEntry> Datasets { get; } = new();
    public ObservableCollection<string> FormatOptions { get; } = new() { "All", "PlainText", "JSONL" };
    public ObservableCollection<string> TrainingDataFilterOptions { get; } = new() { "All", "Used in Training", "Never Used" };

    /// <summary>
    /// Cache of usage counts for datasets (DatasetId -> UsageCount).
    /// </summary>
    public Dictionary<Guid, int> DatasetUsageCounts { get; } = new();

    /// <summary>
    /// List of models trained on specific datasets, for filtering.
    /// </summary>
    public ObservableCollection<TrainedModelInfo> TrainedModels { get; } = new();

    public DataLibraryViewModel(
        IDatasetRepository datasetRepository,
        IDialogService dialogService,
        INavigationService navigationService,
        ITrainingRunRepository trainingRunRepository,
        IModelRepository modelRepository,
        INotificationService notificationService,
        IPrimaDatabase database)
    {
        _datasetRepository = datasetRepository;
        _dialogService = dialogService;
        _navigationService = navigationService;
        _trainingRunRepository = trainingRunRepository;
        _modelRepository = modelRepository;
        _notificationService = notificationService;
        _database = database;
    }

    public override async void OnNavigatedTo()
    {
        await LoadDatasets();
    }

    [RelayCommand]
    private async Task LoadDatasets()
    {
        IsLoading = true;
        Datasets.Clear();
        DatasetUsageCounts.Clear();

        try
        {
            DatasetFormat? formatFilter = SelectedFormat != "All"
                ? Enum.Parse<DatasetFormat>(SelectedFormat)
                : null;

            var allDatasets = new List<DatasetEntry>();

            await foreach (var dataset in _datasetRepository.SearchAsync(
                nameFilter: string.IsNullOrWhiteSpace(SearchText) ? null : SearchText,
                formatFilter: formatFilter))
            {
                // Fetch usage count for each dataset
                var usageCount = await _datasetRepository.GetUsageCountAsync(dataset.Id);
                DatasetUsageCounts[dataset.Id] = usageCount;

                // Apply training data filter
                if (SelectedTrainingDataFilter == "Used in Training" && usageCount == 0)
                    continue;
                if (SelectedTrainingDataFilter == "Never Used" && usageCount > 0)
                    continue;

                allDatasets.Add(dataset);
            }

            foreach (var dataset in allDatasets)
            {
                Datasets.Add(dataset);
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>
    /// Get the usage count for a dataset.
    /// </summary>
    public int GetUsageCount(Guid datasetId)
    {
        return DatasetUsageCounts.TryGetValue(datasetId, out var count) ? count : 0;
    }

    [RelayCommand]
    private async Task AddFolder()
    {
        var path = await _dialogService.PickFolderAsync("Add Training Data Folder");
        if (path == null) return;

        await AddDatasetFromPath(path, isFile: false);
    }

    [RelayCommand]
    private async Task AddFile()
    {
        var files = await _dialogService.PickFilesAsync(
            "Add Training Data File",
            new[] { ".txt", ".md", ".jsonl", ".json" });

        if (files == null || files.Length == 0) return;

        foreach (var file in files)
        {
            await AddDatasetFromPath(file, isFile: true);
        }
    }

    /// <summary>
    /// Import data by copying files to the library location.
    /// </summary>
    [RelayCommand]
    private async Task ImportData()
    {
        var sourcePath = await _dialogService.PickFolderAsync("Select Data to Import");
        if (sourcePath == null) return;

        // Prompt for friendly name
        string? friendlyName = null;
        if (PromptForNameOnImport)
        {
            friendlyName = await _dialogService.ShowInputAsync(
                "Dataset Name",
                "Enter a friendly name for this dataset:",
                Path.GetFileName(sourcePath));

            if (friendlyName == null) return; // Cancelled
        }
        else
        {
            friendlyName = Path.GetFileName(sourcePath);
        }

        // Create destination in library
        var libraryPath = Path.Combine(_database.DataPath, "Data");
        if (!Directory.Exists(libraryPath))
        {
            Directory.CreateDirectory(libraryPath);
        }

        var destPath = Path.Combine(libraryPath, friendlyName);
        int counter = 1;
        while (Directory.Exists(destPath))
        {
            destPath = Path.Combine(libraryPath, $"{friendlyName}_{counter}");
            counter++;
        }

        try
        {
            IsLoading = true;
            _notificationService.ShowInfo("Importing Data", "Importing data to library...");

            // Copy directory
            await Task.Run(() => CopyDirectory(sourcePath, destPath));

            // Add to library
            await AddDatasetFromPath(destPath, isFile: false, customName: friendlyName);

            _notificationService.ShowSuccess("Import Complete", $"Data imported to: {destPath}");
        }
        catch (Exception ex)
        {
            await _dialogService.ShowErrorAsync("Import Failed", $"Could not import data:\n{ex.Message}");
        }
        finally
        {
            IsLoading = false;
        }
    }

    /// <summary>
    /// Handle files dropped onto the data library.
    /// </summary>
    public async Task HandleDroppedFiles(string[] paths)
    {
        foreach (var path in paths)
        {
            var isFile = File.Exists(path);
            var isFolder = Directory.Exists(path);

            if (!isFile && !isFolder) continue;

            await AddDatasetFromPath(path, isFile: isFile);
        }
    }

    private static void CopyDirectory(string sourceDir, string destDir)
    {
        Directory.CreateDirectory(destDir);

        foreach (var file in Directory.GetFiles(sourceDir))
        {
            var destFile = Path.Combine(destDir, Path.GetFileName(file));
            File.Copy(file, destFile);
        }

        foreach (var dir in Directory.GetDirectories(sourceDir))
        {
            var destSubDir = Path.Combine(destDir, Path.GetFileName(dir));
            CopyDirectory(dir, destSubDir);
        }
    }

    private async Task AddDatasetFromPath(string path, bool isFile, string? customName = null)
    {
        var stats = isFile ? AnalyzeFile(path) : AnalyzeFolder(path);
        var format = _datasetRepository.DetectFormat(path, isFile);

        // Prompt for friendly name if enabled and not already provided
        string name;
        if (customName != null)
        {
            name = customName;
        }
        else if (PromptForNameOnImport)
        {
            var defaultName = isFile ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path);
            var input = await _dialogService.ShowInputAsync(
                "Dataset Name",
                "Enter a friendly name for this dataset:",
                defaultName);

            if (input == null) return; // Cancelled
            name = input;
        }
        else
        {
            name = isFile ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path);
        }

        var dataset = new DatasetEntry
        {
            Name = name,
            Path = path,
            IsFile = isFile,
            Format = format,
            Status = DatasetStatus.Valid,
            FileCount = stats.FileCount,
            TotalSize = stats.TotalSize,
            CharacterCount = stats.CharacterCount,
            EstimatedTokens = stats.CharacterCount / 4,
            FileTypeBreakdown = stats.FileTypeBreakdown,
            TrainRecordCount = stats.TrainRecordCount,
            ValidationRecordCount = stats.ValidationRecordCount,
            TestRecordCount = stats.TestRecordCount,
            LastRefreshed = DateTime.UtcNow
        };

        await _datasetRepository.CreateAsync(dataset);
        await LoadDatasets();

        // Check for size warnings
        await CheckDatasetSizeWarnings(dataset);

        _notificationService.ShowSuccess("Dataset Added", $"Dataset '{dataset.Name}' added to library.");
    }

    /// <summary>
    /// Check if dataset is too small or too large and show appropriate warnings.
    /// </summary>
    private async Task CheckDatasetSizeWarnings(DatasetEntry dataset)
    {
        var warnings = new List<string>();

        // Check for very small dataset
        if (dataset.TotalSize < MinRecommendedSize)
        {
            warnings.Add($"This dataset is very small ({FormatFileSize(dataset.TotalSize)}). Training results may be poor.");
        }

        if (dataset.EstimatedTokens < MinRecommendedTokens)
        {
            warnings.Add($"This dataset has very few tokens (~{dataset.EstimatedTokens:N0}). Consider using more training data.");
        }

        // Check for very large dataset
        if (dataset.TotalSize > MaxRecommendedSize)
        {
            warnings.Add($"This dataset is very large ({FormatFileSize(dataset.TotalSize)}). Training may take a long time and require significant resources.");
        }

        if (dataset.EstimatedTokens > MaxRecommendedTokens)
        {
            warnings.Add($"This dataset has many tokens (~{dataset.EstimatedTokens:N0}). Training may take a very long time.");
        }

        // Check for empty files
        if (dataset.EmptyFileCount > 0)
        {
            warnings.Add($"Dataset contains {dataset.EmptyFileCount} empty file(s).");
        }

        // Check for invalid files
        if (dataset.InvalidFileCount > 0)
        {
            warnings.Add($"Dataset contains {dataset.InvalidFileCount} invalid file(s).");
        }

        if (warnings.Count > 0)
        {
            // Update status to warning
            dataset.Status = DatasetStatus.Warning;
            dataset.ValidationMessage = string.Join(" ", warnings);
            await _datasetRepository.UpdateAsync(dataset);

            await _dialogService.ShowWarningAsync("Dataset Warning",
                $"The dataset '{dataset.Name}' has the following warnings:\n\n" +
                string.Join("\n", warnings.Select(w => $"- {w}")));
        }
    }

    [RelayCommand]
    private void UseForTraining(DatasetEntry dataset)
    {
        _navigationService.NavigateTo("training", dataset);
    }

    [RelayCommand]
    private void UseForFineTuning(DatasetEntry dataset)
    {
        _navigationService.NavigateTo("finetuning", dataset);
    }

    [RelayCommand]
    private void PreviewDataset(DatasetEntry dataset)
    {
        try
        {
            PreviewFileList.Clear();

            var files = Directory.GetFiles(dataset.Path, "*.*", SearchOption.AllDirectories)
                .Where(f => !Path.GetFileName(f).StartsWith("."))
                .ToArray();

            if (files.Length == 0)
            {
                PreviewTitle = dataset.Name;
                PreviewContent = "No files found in this dataset.";
                PreviewFileName = "";
                PreviewFileCount = 0;
                PreviewRecordCount = 0;
                PreviewTotalSize = "0 B";
                ShowPreview = true;
                return;
            }

            // Populate file list
            foreach (var file in files.Take(20))
            {
                PreviewFileList.Add(Path.GetFileName(file));
            }

            if (files.Length > 20)
            {
                PreviewFileList.Add($"... and {files.Length - 20} more files");
            }

            // Load first file preview
            var firstFile = files[0];
            var content = File.ReadAllText(firstFile);

            PreviewTitle = dataset.Name;
            PreviewFileName = Path.GetFileName(firstFile);
            PreviewFileCount = files.Length;
            PreviewTotalSize = FormatFileSize(files.Sum(f => new FileInfo(f).Length));

            // For JSONL, count records
            if (dataset.Format == DatasetFormat.JSONL)
            {
                var recordCount = files.Sum(f => File.ReadLines(f).Count(line => !string.IsNullOrWhiteSpace(line)));
                PreviewRecordCount = recordCount;
                PreviewContent = content.Length > 2000 ? content[..2000] + "\n\n... (truncated)" : content;
            }
            else
            {
                PreviewRecordCount = 0;
                PreviewContent = content.Length > 2000 ? content[..2000] + "\n\n... (truncated)" : content;
            }

            ShowPreview = true;
        }
        catch (Exception ex)
        {
            PreviewTitle = "Error";
            PreviewContent = $"Failed to load preview: {ex.Message}";
            ShowPreview = true;
        }
    }

    [RelayCommand]
    private void ClosePreview()
    {
        ShowPreview = false;
        PreviewContent = "";
        PreviewFileList.Clear();
    }

    private static string FormatFileSize(long bytes)
    {
        string[] suffixes = ["B", "KB", "MB", "GB", "TB"];
        int suffixIndex = 0;
        double size = bytes;

        while (size >= 1024 && suffixIndex < suffixes.Length - 1)
        {
            size /= 1024;
            suffixIndex++;
        }

        return $"{size:F1} {suffixes[suffixIndex]}";
    }

    [RelayCommand]
    private async Task RemoveDataset(DatasetEntry dataset)
    {
        var usageCount = GetUsageCount(dataset.Id);

        string message;
        if (usageCount > 0)
        {
            message = $"Remove '{dataset.Name}' from the library?\n\n" +
                      $"WARNING: This dataset was used to train {usageCount} model(s).\n" +
                      $"The relationship data will be lost.\n\n" +
                      $"The files will not be deleted.";
        }
        else
        {
            message = $"Remove '{dataset.Name}' from the library?\n\nThe files will not be deleted.";
        }

        var confirmed = await _dialogService.ShowDeleteConfirmAsync("Dataset", message);

        if (confirmed)
        {
            await _datasetRepository.DeleteAsync(dataset.Id);
            Datasets.Remove(dataset);
            DatasetUsageCounts.Remove(dataset.Id);
        }
    }

    [RelayCommand]
    private async Task ViewTrainedModels(DatasetEntry dataset)
    {
        var usageCount = GetUsageCount(dataset.Id);
        if (usageCount == 0)
        {
            await _dialogService.ShowInfoAsync("No Models",
                $"No models have been trained using '{dataset.Name}' yet.");
            return;
        }

        // Get the models trained on this dataset
        var modelNames = new List<string>();
        await foreach (var run in _trainingRunRepository.GetRunsForDatasetAsync(dataset.Id))
        {
            if (run.OutputModelId.HasValue)
            {
                var model = await _modelRepository.GetByIdAsync(run.OutputModelId.Value);
                if (model != null)
                {
                    modelNames.Add($"- {model.Name} (trained {run.StartedAt:g})");
                }
            }
        }

        if (modelNames.Count == 0)
        {
            await _dialogService.ShowInfoAsync("Models Trained on This Data",
                $"This dataset was used in {usageCount} training run(s), but no models are currently linked.");
        }
        else
        {
            await _dialogService.ShowInfoAsync("Models Trained on This Data",
                $"Models trained using '{dataset.Name}':\n\n{string.Join("\n", modelNames)}");
        }
    }

    [RelayCommand]
    private async Task ShowInExplorer(DatasetEntry dataset)
    {
        if (string.IsNullOrEmpty(dataset.Path) || !Directory.Exists(dataset.Path))
        {
            await _dialogService.ShowWarningAsync("Folder Not Found",
                $"The dataset folder could not be found at:\n{dataset.Path}");
            return;
        }

        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                // On Windows, use explorer to open the folder
                Process.Start("explorer.exe", $"\"{dataset.Path}\"");
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                // On macOS, use 'open' to reveal in Finder
                Process.Start("open", $"\"{dataset.Path}\"");
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                // On Linux, use xdg-open
                Process.Start(new ProcessStartInfo
                {
                    FileName = "xdg-open",
                    Arguments = $"\"{dataset.Path}\"",
                    UseShellExecute = false
                });
            }
        }
        catch (Exception ex)
        {
            await _dialogService.ShowErrorAsync("Error",
                $"Could not open file explorer:\n{ex.Message}");
        }
    }

    [RelayCommand]
    private async Task ValidateDataset(DatasetEntry dataset)
    {
        if (string.IsNullOrEmpty(dataset.Path))
        {
            dataset.Status = DatasetStatus.Error;
            dataset.ValidationMessage = "Dataset path is empty.";
            await _datasetRepository.UpdateAsync(dataset);
            await LoadDatasets();
            return;
        }

        if (!Directory.Exists(dataset.Path))
        {
            dataset.Status = DatasetStatus.Error;
            dataset.ValidationMessage = "Dataset folder not found.";
            await _datasetRepository.UpdateAsync(dataset);
            await LoadDatasets();
            return;
        }

        var result = await Task.Run(() => ValidateDatasetFiles(dataset.Path, dataset.Format));

        dataset.FileCount = result.FileCount;
        dataset.TotalSize = result.TotalSize;
        dataset.CharacterCount = result.CharacterCount;
        dataset.EstimatedTokens = result.CharacterCount / 4; // Rough estimate
        dataset.EmptyFileCount = result.EmptyFileCount;
        dataset.InvalidFileCount = result.InvalidFileCount;

        var warnings = new List<string>();

        if (result.EmptyFileCount > 0)
            warnings.Add($"{result.EmptyFileCount} empty file(s)");

        if (result.InvalidFileCount > 0)
            warnings.Add($"{result.InvalidFileCount} invalid file(s)");

        if (result.EncodingIssueCount > 0)
            warnings.Add($"{result.EncodingIssueCount} file(s) with encoding issues");

        if (result.FileCount == 0)
        {
            dataset.Status = DatasetStatus.Error;
            dataset.ValidationMessage = "No valid files found in dataset.";
        }
        else if (warnings.Count > 0)
        {
            dataset.Status = DatasetStatus.Warning;
            dataset.ValidationMessage = string.Join("; ", warnings);
        }
        else
        {
            dataset.Status = DatasetStatus.Valid;
            dataset.ValidationMessage = null;
        }

        await _datasetRepository.UpdateAsync(dataset);

        var statusMessage = dataset.Status switch
        {
            DatasetStatus.Valid => $"Dataset '{dataset.Name}' is valid.\n\n{result.FileCount} files, {FormatFileSize(result.TotalSize)}, ~{result.CharacterCount / 4:N0} tokens",
            DatasetStatus.Warning => $"Dataset '{dataset.Name}' has warnings:\n\n{dataset.ValidationMessage}",
            DatasetStatus.Error => $"Dataset '{dataset.Name}' has errors:\n\n{dataset.ValidationMessage}",
            _ => "Validation complete."
        };

        await _dialogService.ShowInfoAsync("Validation Complete", statusMessage);
        await LoadDatasets();
    }

    private record ValidationResult(
        int FileCount,
        long TotalSize,
        long CharacterCount,
        int EmptyFileCount,
        int InvalidFileCount,
        int EncodingIssueCount);

    private static ValidationResult ValidateDatasetFiles(string path, DatasetFormat format)
    {
        int fileCount = 0;
        long totalSize = 0;
        long characterCount = 0;
        int emptyFileCount = 0;
        int invalidFileCount = 0;
        int encodingIssueCount = 0;

        var extensions = format == DatasetFormat.JSONL
            ? new[] { ".jsonl", ".json" }
            : new[] { ".txt", ".md", ".text" };

        try
        {
            var files = Directory.GetFiles(path, "*.*", SearchOption.AllDirectories)
                .Where(f => extensions.Any(ext => f.EndsWith(ext, StringComparison.OrdinalIgnoreCase)))
                .ToArray();

            foreach (var file in files)
            {
                try
                {
                    var info = new FileInfo(file);
                    totalSize += info.Length;

                    if (info.Length == 0)
                    {
                        emptyFileCount++;
                        continue;
                    }

                    // Check encoding and content
                    var content = ReadFileWithEncodingCheck(file, out bool hasEncodingIssue);
                    if (hasEncodingIssue)
                        encodingIssueCount++;

                    characterCount += content.Length;
                    fileCount++;

                    // For JSONL, validate each line is valid JSON
                    if (format == DatasetFormat.JSONL)
                    {
                        var lines = content.Split('\n', StringSplitOptions.RemoveEmptyEntries);
                        bool hasInvalidLine = false;
                        foreach (var line in lines)
                        {
                            var trimmed = line.Trim();
                            if (string.IsNullOrEmpty(trimmed)) continue;

                            try
                            {
                                using var doc = JsonDocument.Parse(trimmed);
                            }
                            catch
                            {
                                hasInvalidLine = true;
                                break;
                            }
                        }
                        if (hasInvalidLine)
                            invalidFileCount++;
                    }
                }
                catch
                {
                    invalidFileCount++;
                }
            }
        }
        catch
        {
            // Error accessing directory
        }

        return new ValidationResult(fileCount, totalSize, characterCount, emptyFileCount, invalidFileCount, encodingIssueCount);
    }

    private static string ReadFileWithEncodingCheck(string path, out bool hasEncodingIssue)
    {
        hasEncodingIssue = false;
        try
        {
            // Try to read as UTF-8
            var bytes = File.ReadAllBytes(path);

            // Check for UTF-8 BOM
            if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            {
                return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            }

            // Try UTF-8 without BOM
            try
            {
                var utf8 = new UTF8Encoding(false, true); // Throw on invalid bytes
                return utf8.GetString(bytes);
            }
            catch
            {
                // Fallback to default encoding but mark as having issues
                hasEncodingIssue = true;
                return Encoding.Default.GetString(bytes);
            }
        }
        catch
        {
            hasEncodingIssue = true;
            return string.Empty;
        }
    }

    [RelayCommand]
    private async Task RefreshList()
    {
        await LoadDatasets();
    }

    [RelayCommand]
    private async Task RefreshStatistics(DatasetEntry dataset)
    {
        try
        {
            IsLoading = true;
            await _datasetRepository.RefreshStatisticsAsync(dataset.Id);
            await LoadDatasets();
            await _dialogService.ShowInfoAsync("Refreshed",
                $"Statistics for '{dataset.Name}' have been refreshed.");
        }
        catch (Exception ex)
        {
            await _dialogService.ShowErrorAsync("Error",
                $"Failed to refresh statistics: {ex.Message}");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private record DatasetAnalysis(
        int FileCount,
        long TotalSize,
        long CharacterCount,
        Dictionary<string, int> FileTypeBreakdown,
        int TrainRecordCount,
        int ValidationRecordCount,
        int TestRecordCount);

    private static DatasetAnalysis AnalyzeFile(string path)
    {
        var breakdown = new Dictionary<string, int>();
        int trainCount = 0, valCount = 0, testCount = 0;

        if (!File.Exists(path))
            return new DatasetAnalysis(0, 0, 0, breakdown, 0, 0, 0);

        var info = new FileInfo(path);
        var ext = info.Extension.ToLowerInvariant();
        breakdown[ext] = 1;

        // For JSONL, analyze records
        if (ext == ".jsonl" || ext == ".json")
        {
            try
            {
                var lines = File.ReadLines(path).Where(l => !string.IsNullOrWhiteSpace(l));
                foreach (var line in lines)
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(line);
                        var root = doc.RootElement;

                        if (root.TryGetProperty("split", out var splitProp))
                        {
                            var split = splitProp.GetString()?.ToLowerInvariant();
                            switch (split)
                            {
                                case "train":
                                case "training":
                                    trainCount++;
                                    break;
                                case "val":
                                case "validation":
                                case "valid":
                                    valCount++;
                                    break;
                                case "test":
                                case "testing":
                                    testCount++;
                                    break;
                                default:
                                    trainCount++;
                                    break;
                            }
                        }
                        else
                        {
                            trainCount++;
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        return new DatasetAnalysis(1, info.Length, info.Length, breakdown, trainCount, valCount, testCount);
    }

    private static DatasetAnalysis AnalyzeFolder(string path)
    {
        var breakdown = new Dictionary<string, int>();
        int fileCount = 0;
        long totalSize = 0;
        long characterCount = 0;
        int trainCount = 0, valCount = 0, testCount = 0;

        try
        {
            var files = Directory.GetFiles(path, "*.*", SearchOption.AllDirectories);
            foreach (var file in files)
            {
                var info = new FileInfo(file);
                fileCount++;
                totalSize += info.Length;
                characterCount += info.Length;

                var ext = info.Extension.ToLowerInvariant();
                if (breakdown.TryGetValue(ext, out int count))
                    breakdown[ext] = count + 1;
                else
                    breakdown[ext] = 1;

                // For JSONL files, count records
                if (ext == ".jsonl" || ext == ".json")
                {
                    try
                    {
                        var lines = File.ReadLines(file).Where(l => !string.IsNullOrWhiteSpace(l));
                        foreach (var line in lines)
                        {
                            try
                            {
                                using var doc = JsonDocument.Parse(line);
                                var root = doc.RootElement;

                                if (root.TryGetProperty("split", out var splitProp))
                                {
                                    var split = splitProp.GetString()?.ToLowerInvariant();
                                    switch (split)
                                    {
                                        case "train":
                                        case "training":
                                            trainCount++;
                                            break;
                                        case "val":
                                        case "validation":
                                        case "valid":
                                            valCount++;
                                            break;
                                        case "test":
                                        case "testing":
                                            testCount++;
                                            break;
                                        default:
                                            trainCount++;
                                            break;
                                    }
                                }
                                else
                                {
                                    trainCount++;
                                }
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
            }
        }
        catch { }

        return new DatasetAnalysis(fileCount, totalSize, characterCount, breakdown, trainCount, valCount, testCount);
    }

    partial void OnSearchTextChanged(string value)
    {
        _ = LoadDatasets();
    }

    partial void OnSelectedFormatChanged(string value)
    {
        _ = LoadDatasets();
    }

    partial void OnSelectedTrainingDataFilterChanged(string value)
    {
        _ = LoadDatasets();
    }

    /// <summary>
    /// Filter models by the dataset they were trained on.
    /// </summary>
    [RelayCommand]
    private async Task FilterModelsByDataset(DatasetEntry dataset)
    {
        IsFilteringByTrainedModels = true;
        TrainedModels.Clear();

        await foreach (var run in _trainingRunRepository.GetRunsForDatasetAsync(dataset.Id))
        {
            if (run.OutputModelId.HasValue)
            {
                var model = await _modelRepository.GetByIdAsync(run.OutputModelId.Value);
                if (model != null)
                {
                    TrainedModels.Add(new TrainedModelInfo
                    {
                        ModelId = model.Id,
                        ModelName = model.Name,
                        DatasetName = dataset.Name,
                        TrainedAt = run.StartedAt,
                        FinalLoss = model.TrainingLoss
                    });
                }
            }
        }

        if (TrainedModels.Count == 0)
        {
            await _dialogService.ShowInfoAsync("No Models Found",
                $"No models have been trained using '{dataset.Name}'.");
            IsFilteringByTrainedModels = false;
        }
        else
        {
            _notificationService.ShowInfo("Models Found", $"Found {TrainedModels.Count} model(s) trained on '{dataset.Name}'");
        }
    }

    [RelayCommand]
    private void ClearModelFilter()
    {
        IsFilteringByTrainedModels = false;
        TrainedModels.Clear();
    }

    [RelayCommand]
    private void NavigateToModel(TrainedModelInfo modelInfo)
    {
        _navigationService.NavigateTo("models");
        // TODO: Pass the model ID to the model library view for highlighting
    }
}

/// <summary>
/// Information about a model trained on a dataset.
/// </summary>
public class TrainedModelInfo
{
    public Guid ModelId { get; set; }
    public string ModelName { get; set; } = string.Empty;
    public string DatasetName { get; set; } = string.Empty;
    public DateTime TrainedAt { get; set; }
    public float? FinalLoss { get; set; }
}
