using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Material.Icons;
using Prima.Desktop.Data;
using Prima.Desktop.Services;
using System;
using System.Collections.ObjectModel;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;

namespace Prima.Desktop.ViewModels;

public partial class ModelLibraryViewModel : WorkspaceViewModel
{
    private readonly IModelRepository _modelRepository;
    private readonly IDialogService _dialogService;
    private readonly INavigationService _navigationService;
    private readonly INotificationService _notificationService;
    private readonly IPrimaDatabase _database;
    private FileSystemWatcher? _modelFolderWatcher;

    public override string Title => "Model Library";
    public override MaterialIconKind Icon => MaterialIconKind.Database;
    public override string NavigationKey => "models";

    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private string _selectedFormat = "All";
    [ObservableProperty] private string _selectedStatus = "All";
    [ObservableProperty] private string _selectedSort = "Name";
    [ObservableProperty] private ModelEntry? _selectedModel;
    [ObservableProperty] private bool _isLoading;

    // Rename dialog
    [ObservableProperty] private bool _isRenameDialogOpen;
    [ObservableProperty] private string _renameNewName = string.Empty;
    [ObservableProperty] private ModelEntry? _modelBeingRenamed;

    // Details panel
    [ObservableProperty] private bool _isDetailsOpen;
    [ObservableProperty] private ModelEntry? _detailsModel;
    [ObservableProperty] private string _detailsMetadata = string.Empty;
    [ObservableProperty] private string _detailsLineage = string.Empty;
    [ObservableProperty] private string _detailsTrainingInfo = string.Empty;

    // Import options
    [ObservableProperty] private bool _copyToLibraryOnImport = true;
    [ObservableProperty] private bool _extractMetadataOnImport = true;

    // Batch export
    [ObservableProperty] private bool _isBatchExportMode;
    [ObservableProperty] private bool _isExporting;
    [ObservableProperty] private float _exportProgress;
    [ObservableProperty] private string _exportProgressText = string.Empty;
    [ObservableProperty] private int _exportedCount;
    [ObservableProperty] private int _exportTotalCount;

    // File system watcher
    [ObservableProperty] private bool _isFileWatcherEnabled = true;

    public ObservableCollection<ModelEntry> Models { get; } = new();
    public ObservableCollection<ModelEntry> SelectedModelsForExport { get; } = new();
    public ObservableCollection<string> FormatOptions { get; } = new() { "All", "PrimaBinary", "GGUF", "ONNX" };
    public ObservableCollection<string> StatusOptions { get; } = new() { "All", "Ready", "Training", "Failed", "Converting" };
    public ObservableCollection<string> SortOptions { get; } = new() { "Name", "Date (Newest)", "Date (Oldest)", "Size (Largest)", "Size (Smallest)" };

    public ModelLibraryViewModel(
        IModelRepository modelRepository,
        IDialogService dialogService,
        INavigationService navigationService,
        INotificationService notificationService,
        IPrimaDatabase database)
    {
        _modelRepository = modelRepository;
        _dialogService = dialogService;
        _navigationService = navigationService;
        _notificationService = notificationService;
        _database = database;
    }

    public override async void OnNavigatedTo()
    {
        await LoadModels();
        SetupFileWatcher();
    }

    public override void OnNavigatedFrom()
    {
        DisposeFileWatcher();
    }

    private void SetupFileWatcher()
    {
        if (!IsFileWatcherEnabled) return;

        var modelsPath = Path.Combine(_database.DataPath, "Models");
        if (!Directory.Exists(modelsPath))
        {
            Directory.CreateDirectory(modelsPath);
        }

        try
        {
            _modelFolderWatcher = new FileSystemWatcher(modelsPath)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime,
                Filter = "*.*",
                IncludeSubdirectories = false,
                EnableRaisingEvents = true
            };

            _modelFolderWatcher.Created += OnModelFileCreated;
            _modelFolderWatcher.Deleted += OnModelFileDeleted;
            _modelFolderWatcher.Renamed += OnModelFileRenamed;
        }
        catch
        {
            // File watcher may not be supported on all systems
        }
    }

    private void DisposeFileWatcher()
    {
        if (_modelFolderWatcher != null)
        {
            _modelFolderWatcher.EnableRaisingEvents = false;
            _modelFolderWatcher.Created -= OnModelFileCreated;
            _modelFolderWatcher.Deleted -= OnModelFileDeleted;
            _modelFolderWatcher.Renamed -= OnModelFileRenamed;
            _modelFolderWatcher.Dispose();
            _modelFolderWatcher = null;
        }
    }

    private async void OnModelFileCreated(object sender, FileSystemEventArgs e)
    {
        var ext = Path.GetExtension(e.FullPath).ToLowerInvariant();
        if (ext != ".bin" && ext != ".gguf" && ext != ".onnx") return;

        // Check if already in library
        var existing = false;
        await foreach (var model in _modelRepository.GetAllAsync())
        {
            if (string.Equals(model.FilePath, e.FullPath, StringComparison.OrdinalIgnoreCase))
            {
                existing = true;
                break;
            }
        }

        if (!existing)
        {
            _notificationService.ShowInfo("Model Detected", $"New model detected: {e.Name}");
            // Refresh the list on the UI thread
            Avalonia.Threading.Dispatcher.UIThread.Post(async () => await LoadModels());
        }
    }

    private void OnModelFileDeleted(object sender, FileSystemEventArgs e)
    {
        _notificationService.ShowWarning("Model Deleted", $"Model file deleted: {e.Name}");
        Avalonia.Threading.Dispatcher.UIThread.Post(async () => await LoadModels());
    }

    private void OnModelFileRenamed(object sender, RenamedEventArgs e)
    {
        _notificationService.ShowInfo("Model Renamed", $"Model file renamed: {e.OldName} → {e.Name}");
        Avalonia.Threading.Dispatcher.UIThread.Post(async () => await LoadModels());
    }

    partial void OnIsFileWatcherEnabledChanged(bool value)
    {
        if (value)
            SetupFileWatcher();
        else
            DisposeFileWatcher();
    }

    [RelayCommand]
    private async Task LoadModels()
    {
        IsLoading = true;
        Models.Clear();

        try
        {
            ModelFormat? formatFilter = SelectedFormat != "All"
                ? Enum.Parse<ModelFormat>(SelectedFormat)
                : null;

            ModelStatus? statusFilter = SelectedStatus != "All"
                ? Enum.Parse<ModelStatus>(SelectedStatus)
                : null;

            var models = new List<ModelEntry>();
            await foreach (var model in _modelRepository.SearchAsync(
                nameFilter: string.IsNullOrWhiteSpace(SearchText) ? null : SearchText,
                formatFilter: formatFilter))
            {
                // Validate file existence
                var fileExists = !string.IsNullOrEmpty(model.FilePath) && File.Exists(model.FilePath);
                var expectedStatus = fileExists ? ModelStatus.Ready : ModelStatus.Missing;

                // Update status if changed
                if (model.Status != expectedStatus && model.Status != ModelStatus.Error)
                {
                    model.Status = expectedStatus;
                    await _modelRepository.UpdateAsync(model);
                }

                // Apply status filter
                if (statusFilter.HasValue && model.Status != statusFilter.Value)
                    continue;

                models.Add(model);
            }

            // Apply sorting
            var sorted = SelectedSort switch
            {
                "Date (Newest)" => models.OrderByDescending(m => m.CreatedAt),
                "Date (Oldest)" => models.OrderBy(m => m.CreatedAt),
                "Size (Largest)" => models.OrderByDescending(m => m.FileSize),
                "Size (Smallest)" => models.OrderBy(m => m.FileSize),
                _ => models.OrderBy(m => m.Name) // "Name" is default
            };

            foreach (var model in sorted)
            {
                Models.Add(model);
            }
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task ImportModel()
    {
        var path = await _dialogService.PickOpenFileAsync(
            "Import Model",
            new[] { "Model Files|*.bin;*.gguf;*.onnx", "All Files|*.*" });

        if (path == null) return;

        await ImportModelFromPath(path);
    }

    private async Task ImportModelFromPath(string path)
    {
        var format = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".gguf" => ModelFormat.GGUF,
            ".onnx" => ModelFormat.ONNX,
            _ => ModelFormat.PrimaBinary
        };

        var finalPath = path;
        var modelName = Path.GetFileNameWithoutExtension(path);

        // Copy to library if enabled
        if (CopyToLibraryOnImport)
        {
            var libraryPath = Path.Combine(_database.DataPath, "Models");
            if (!Directory.Exists(libraryPath))
            {
                Directory.CreateDirectory(libraryPath);
            }

            var destFileName = Path.GetFileName(path);
            var destPath = Path.Combine(libraryPath, destFileName);

            // Handle name conflicts
            int counter = 1;
            while (File.Exists(destPath))
            {
                var baseName = Path.GetFileNameWithoutExtension(path);
                var ext = Path.GetExtension(path);
                destPath = Path.Combine(libraryPath, $"{baseName}_{counter}{ext}");
                counter++;
            }

            try
            {
                IsLoading = true;
                await Task.Run(() => File.Copy(path, destPath));

                // Also copy metadata sidecar if it exists
                var metadataPath = Path.ChangeExtension(path, ".json");
                if (File.Exists(metadataPath))
                {
                    var destMetadataPath = Path.ChangeExtension(destPath, ".json");
                    await Task.Run(() => File.Copy(metadataPath, destMetadataPath));
                }

                finalPath = destPath;
                _notificationService.ShowInfo("Model Copied", $"Copied to library: {Path.GetFileName(destPath)}");
            }
            catch (Exception ex)
            {
                await _dialogService.ShowErrorAsync("Copy Failed",
                    $"Could not copy model to library:\n{ex.Message}\n\nThe model will be referenced from its original location.");
                finalPath = path;
            }
            finally
            {
                IsLoading = false;
            }
        }

        var model = new ModelEntry
        {
            Name = modelName,
            FilePath = finalPath,
            Format = format,
            Status = ModelStatus.Ready,
            FileSize = new FileInfo(finalPath).Length
        };

        // Extract metadata if enabled
        if (ExtractMetadataOnImport)
        {
            await ExtractModelMetadata(model);
        }

        await _modelRepository.CreateAsync(model);
        await LoadModels();

        _notificationService.ShowSuccess("Model Added", $"Model '{model.Name}' added to library.");
    }

    /// <summary>
    /// Extract metadata from a model file or its sidecar JSON.
    /// </summary>
    private async Task ExtractModelMetadata(ModelEntry model)
    {
        try
        {
            // Try to read sidecar JSON metadata first
            var metadataPath = Path.ChangeExtension(model.FilePath, ".json");
            if (File.Exists(metadataPath))
            {
                var json = await File.ReadAllTextAsync(metadataPath);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                if (root.TryGetProperty("Architecture", out var arch) ||
                    root.TryGetProperty("architecture", out arch))
                {
                    model.Architecture = arch.GetString();
                }

                if (root.TryGetProperty("TokenizerType", out var tok) ||
                    root.TryGetProperty("tokenizer", out tok) ||
                    root.TryGetProperty("tokenizerType", out tok))
                {
                    model.TokenizerType = tok.GetString();
                }

                if (root.TryGetProperty("Description", out var desc) ||
                    root.TryGetProperty("description", out desc))
                {
                    model.Description = desc.GetString();
                }

                if (root.TryGetProperty("TrainingLoss", out var loss) ||
                    root.TryGetProperty("trainingLoss", out loss) ||
                    root.TryGetProperty("final_loss", out loss))
                {
                    if (loss.TryGetSingle(out var lossValue))
                    {
                        model.TrainingLoss = lossValue;
                    }
                }

                // Try to extract layer/head/embedding info
                if (root.TryGetProperty("Layers", out var layers) ||
                    root.TryGetProperty("layers", out layers) ||
                    root.TryGetProperty("n_layers", out layers))
                {
                    if (layers.TryGetInt32(out var layerCount))
                    {
                        var archParts = new List<string>();
                        if (layerCount > 0) archParts.Add($"{layerCount}L");

                        if ((root.TryGetProperty("Heads", out var heads) ||
                             root.TryGetProperty("heads", out heads) ||
                             root.TryGetProperty("n_heads", out heads)) &&
                            heads.TryGetInt32(out var headCount))
                        {
                            archParts.Add($"{headCount}H");
                        }

                        if ((root.TryGetProperty("EmbeddingDim", out var emb) ||
                             root.TryGetProperty("embeddingDim", out emb) ||
                             root.TryGetProperty("d_model", out emb)) &&
                            emb.TryGetInt32(out var embDim))
                        {
                            archParts.Add($"{embDim}D");
                        }

                        if (archParts.Count > 0 && string.IsNullOrEmpty(model.Architecture))
                        {
                            model.Architecture = string.Join(", ", archParts);
                        }
                    }
                }

                return;
            }

            // For GGUF files, try to extract basic info from the file header
            if (model.Format == ModelFormat.GGUF)
            {
                await ExtractGgufMetadata(model);
            }
        }
        catch
        {
            // Metadata extraction is optional, don't fail import
        }
    }

    private async Task ExtractGgufMetadata(ModelEntry model)
    {
        try
        {
            await Task.Run(() =>
            {
                using var fs = File.OpenRead(model.FilePath);
                using var reader = new BinaryReader(fs);

                // Read GGUF magic number (4 bytes)
                var magic = reader.ReadUInt32();
                if (magic != 0x46554747) // "GGUF" in little-endian
                    return;

                // Read version (4 bytes)
                var version = reader.ReadUInt32();
                if (version < 2)
                    return;

                // Read tensor count (8 bytes)
                var tensorCount = reader.ReadUInt64();

                // Read metadata kv count (8 bytes)
                var kvCount = reader.ReadUInt64();

                model.Architecture = $"GGUF v{version}, {tensorCount} tensors";
            });
        }
        catch
        {
            // GGUF metadata extraction failed, use defaults
        }
    }

    [RelayCommand]
    private void OpenInInference(ModelEntry model)
    {
        // Navigate to inference with the model pre-selected
        _navigationService.NavigateTo("inference");
        // The inference view would need to pick this up - could use a messaging system
    }

    [RelayCommand]
    private void OpenInFineTuning(ModelEntry model)
    {
        _navigationService.NavigateTo("finetuning");
    }

    [RelayCommand]
    private void OpenInConversion(ModelEntry model)
    {
        _navigationService.NavigateTo("conversion");
    }

    [RelayCommand]
    private async Task DeleteModel(ModelEntry model)
    {
        var confirmed = await _dialogService.ShowDeleteConfirmAsync(
            "Model",
            $"'{model.Name}' will be removed from the library.\nThe file will not be deleted from disk.");

        if (confirmed)
        {
            await _modelRepository.DeleteAsync(model.Id);
            Models.Remove(model);
        }
    }

    [RelayCommand]
    private async Task ShowInExplorer(ModelEntry model)
    {
        if (string.IsNullOrEmpty(model.FilePath) || !File.Exists(model.FilePath))
        {
            await _dialogService.ShowWarningAsync("File Not Found",
                $"The model file could not be found at:\n{model.FilePath}");
            return;
        }

        try
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                // On Windows, use explorer with /select to highlight the file
                Process.Start("explorer.exe", $"/select,\"{model.FilePath}\"");
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                // On macOS, use 'open' with -R to reveal in Finder
                Process.Start("open", $"-R \"{model.FilePath}\"");
            }
            else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                // On Linux, open the containing directory
                var dir = Path.GetDirectoryName(model.FilePath);
                if (dir != null)
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = "xdg-open",
                        Arguments = $"\"{dir}\"",
                        UseShellExecute = false
                    });
                }
            }
        }
        catch (Exception ex)
        {
            await _dialogService.ShowErrorAsync("Error",
                $"Could not open file explorer:\n{ex.Message}");
        }
    }

    [RelayCommand]
    private async Task RefreshList()
    {
        await LoadModels();
    }

    [RelayCommand]
    private void StartRename(ModelEntry model)
    {
        ModelBeingRenamed = model;
        RenameNewName = model.Name;
        IsRenameDialogOpen = true;
    }

    [RelayCommand]
    private async Task ConfirmRename()
    {
        if (ModelBeingRenamed == null || string.IsNullOrWhiteSpace(RenameNewName))
            return;

        // Validate name
        var trimmedName = RenameNewName.Trim();
        if (string.IsNullOrEmpty(trimmedName))
        {
            await _dialogService.ShowErrorAsync("Invalid Name", "Model name cannot be empty.");
            return;
        }

        // Check for invalid characters
        var invalidChars = Path.GetInvalidFileNameChars();
        if (trimmedName.Any(c => invalidChars.Contains(c)))
        {
            await _dialogService.ShowErrorAsync("Invalid Name", "Model name contains invalid characters.");
            return;
        }

        ModelBeingRenamed.Name = trimmedName;
        await _modelRepository.UpdateAsync(ModelBeingRenamed);

        IsRenameDialogOpen = false;
        ModelBeingRenamed = null;
        RenameNewName = string.Empty;

        await LoadModels();
    }

    [RelayCommand]
    private void CancelRename()
    {
        IsRenameDialogOpen = false;
        ModelBeingRenamed = null;
        RenameNewName = string.Empty;
    }

    [RelayCommand]
    private async Task ViewDetails(ModelEntry model)
    {
        DetailsModel = model;

        // Build metadata information
        var metadataLines = new List<string>
        {
            $"Name: {model.Name}",
            $"Format: {model.Format}",
            $"Status: {model.Status}",
            $"File Path: {model.FilePath}",
            $"File Size: {FormatFileSize(model.FileSize)}",
            $"Architecture: {model.Architecture ?? "Unknown"}",
            $"Tokenizer: {model.TokenizerType ?? "Unknown"}",
            $"Created: {model.CreatedAt:yyyy-MM-dd HH:mm:ss}",
        };

        if (model.TrainingLoss.HasValue)
        {
            metadataLines.Add($"Training Loss: {model.TrainingLoss.Value:F4}");
        }

        DetailsMetadata = string.Join("\n", metadataLines);

        // Build lineage information
        var lineageLines = new List<string>();
        if (model.BaseModelId.HasValue)
        {
            var baseModel = await _modelRepository.GetByIdAsync(model.BaseModelId.Value);
            if (baseModel != null)
            {
                lineageLines.Add($"Based on: {baseModel.Name}");
            }
            else
            {
                lineageLines.Add("Based on: [Model not in library]");
            }
        }
        else
        {
            lineageLines.Add("This is a base model (not fine-tuned)");
        }

        // Find derived models
        var derivedModels = new List<string>();
        await foreach (var child in _modelRepository.GetDerivedModelsAsync(model.Id))
        {
            derivedModels.Add(child.Name);
        }

        if (derivedModels.Count > 0)
        {
            lineageLines.Add($"\nDerived models ({derivedModels.Count}):");
            foreach (var name in derivedModels.Take(5))
            {
                lineageLines.Add($"  • {name}");
            }
            if (derivedModels.Count > 5)
            {
                lineageLines.Add($"  ... and {derivedModels.Count - 5} more");
            }
        }

        DetailsLineage = string.Join("\n", lineageLines);

        // Training information (placeholder - would come from training run repository)
        DetailsTrainingInfo = model.TrainingLoss.HasValue
            ? $"Final Loss: {model.TrainingLoss.Value:F4}"
            : "No training information available";

        IsDetailsOpen = true;
    }

    [RelayCommand]
    private void CloseDetails()
    {
        IsDetailsOpen = false;
        DetailsModel = null;
    }

    [RelayCommand]
    private async Task DuplicateModel(ModelEntry model)
    {
        if (string.IsNullOrEmpty(model.FilePath) || !File.Exists(model.FilePath))
        {
            await _dialogService.ShowErrorAsync("Cannot Duplicate",
                "The model file could not be found. Please relocate the model first.");
            return;
        }

        // Get the directory and generate a new name
        var directory = Path.GetDirectoryName(model.FilePath) ?? ".";
        var extension = Path.GetExtension(model.FilePath);
        var baseName = Path.GetFileNameWithoutExtension(model.FilePath);

        // Find a unique name
        var newFileName = $"{baseName}_copy{extension}";
        var newFilePath = Path.Combine(directory, newFileName);
        int counter = 1;
        while (File.Exists(newFilePath))
        {
            newFileName = $"{baseName}_copy{counter}{extension}";
            newFilePath = Path.Combine(directory, newFileName);
            counter++;
        }

        try
        {
            IsLoading = true;

            // Copy the model file
            File.Copy(model.FilePath, newFilePath);

            // Copy metadata file if it exists
            var metadataPath = Path.ChangeExtension(model.FilePath, ".json");
            if (File.Exists(metadataPath))
            {
                var newMetadataPath = Path.ChangeExtension(newFilePath, ".json");
                File.Copy(metadataPath, newMetadataPath);
            }

            // Create a new library entry
            var newModel = new ModelEntry
            {
                Name = $"{model.Name} (Copy)",
                FilePath = newFilePath,
                Format = model.Format,
                Status = ModelStatus.Ready,
                Architecture = model.Architecture,
                TokenizerType = model.TokenizerType,
                FileSize = new FileInfo(newFilePath).Length,
                TrainingLoss = model.TrainingLoss,
                BaseModelId = model.BaseModelId // Preserve lineage reference
            };

            await _modelRepository.CreateAsync(newModel);
            await LoadModels();

            await _dialogService.ShowInfoAsync("Model Duplicated",
                $"Created copy: {newModel.Name}\nLocation: {newFilePath}");
        }
        catch (Exception ex)
        {
            await _dialogService.ShowErrorAsync("Duplication Failed",
                $"Could not duplicate the model:\n{ex.Message}");
        }
        finally
        {
            IsLoading = false;
        }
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
    private async Task RelocateModel(ModelEntry model)
    {
        var filter = model.Format switch
        {
            ModelFormat.PrimaBinary => "Prima Binary|*.bin",
            ModelFormat.GGUF => "GGUF Files|*.gguf",
            ModelFormat.ONNX => "ONNX Files|*.onnx",
            _ => "All Files|*.*"
        };

        var path = await _dialogService.PickOpenFileAsync(
            $"Locate {model.Name}",
            new[] { filter, "All Files|*.*" });

        if (path == null) return;

        // Verify the file exists
        if (!File.Exists(path))
        {
            await _dialogService.ShowErrorAsync("File Not Found", "The selected file does not exist.");
            return;
        }

        // Update the model
        model.FilePath = path;
        model.Status = ModelStatus.Ready;
        model.FileSize = new FileInfo(path).Length;
        await _modelRepository.UpdateAsync(model);

        await _dialogService.ShowInfoAsync("Model Located",
            $"Model '{model.Name}' has been updated to point to:\n{path}");

        await LoadModels();
    }

    #region Batch Export

    [RelayCommand]
    private void ToggleBatchExportMode()
    {
        IsBatchExportMode = !IsBatchExportMode;
        if (!IsBatchExportMode)
        {
            SelectedModelsForExport.Clear();
        }
    }

    [RelayCommand]
    private void ToggleModelSelection(ModelEntry model)
    {
        if (SelectedModelsForExport.Contains(model))
        {
            SelectedModelsForExport.Remove(model);
        }
        else
        {
            SelectedModelsForExport.Add(model);
        }
    }

    [RelayCommand]
    private void SelectAllModels()
    {
        SelectedModelsForExport.Clear();
        foreach (var model in Models.Where(m => m.Format == ModelFormat.PrimaBinary && m.Status == ModelStatus.Ready))
        {
            SelectedModelsForExport.Add(model);
        }
    }

    [RelayCommand]
    private void ClearSelection()
    {
        SelectedModelsForExport.Clear();
    }

    [RelayCommand]
    private async Task BatchExport()
    {
        if (SelectedModelsForExport.Count == 0)
        {
            await _dialogService.ShowWarningAsync("No Models Selected",
                "Please select at least one model to export.");
            return;
        }

        // Only Prima Binary models can be exported
        var exportableModels = SelectedModelsForExport
            .Where(m => m.Format == ModelFormat.PrimaBinary && m.Status == ModelStatus.Ready)
            .ToList();

        if (exportableModels.Count == 0)
        {
            await _dialogService.ShowWarningAsync("No Exportable Models",
                "Only Prima Binary (.bin) models can be exported to GGUF/ONNX format.");
            return;
        }

        // Ask for export format
        var formatChoice = await _dialogService.ShowChoiceAsync(
            "Export Format",
            "Select the target format for batch export:",
            new[] { "GGUF (llama.cpp compatible)", "ONNX (cross-platform inference)" });

        if (formatChoice < 0) return;

        var targetFormat = formatChoice == 0 ? "gguf" : "onnx";

        // Ask for quantization if GGUF
        string? quantization = null;
        if (targetFormat == "gguf")
        {
            var quantChoice = await _dialogService.ShowChoiceAsync(
                "Quantization",
                "Select quantization level:",
                new[] { "F32 (Full precision)", "F16 (Half precision)", "Q8_0 (8-bit)", "Q4_0 (4-bit, smallest)" });

            if (quantChoice < 0) return;
            quantization = quantChoice switch
            {
                0 => "F32",
                1 => "F16",
                2 => "Q8_0",
                _ => "Q4_0"
            };
        }

        // Ask for output directory
        var outputDir = await _dialogService.PickFolderAsync("Select Output Directory");
        if (outputDir == null) return;

        IsExporting = true;
        ExportProgress = 0;
        ExportedCount = 0;
        ExportTotalCount = exportableModels.Count;

        var successCount = 0;
        var failedModels = new List<string>();

        try
        {
            for (int i = 0; i < exportableModels.Count; i++)
            {
                var model = exportableModels[i];
                ExportProgressText = $"Exporting {model.Name}... ({i + 1}/{ExportTotalCount})";
                ExportProgress = (float)i / ExportTotalCount * 100;

                try
                {
                    var outputPath = Path.Combine(outputDir, $"{model.Name}.{targetFormat}");

                    // Check if file exists and create unique name if needed
                    int counter = 1;
                    while (File.Exists(outputPath))
                    {
                        outputPath = Path.Combine(outputDir, $"{model.Name}_{counter}.{targetFormat}");
                        counter++;
                    }

                    await Task.Run(() =>
                    {
                        var metadataPath = Path.ChangeExtension(model.FilePath, ".json");
                        Prima.Core.LanguageModel langModel;

                        if (File.Exists(metadataPath))
                        {
                            var metadata = Prima.Core.ModelSerializer.LoadMetadata(metadataPath);
                            langModel = Prima.Core.ModelSerializer.CreateModelFromMetadata(metadata);
                        }
                        else
                        {
                            var modelConfig = new Prima.Core.ModelConfiguration
                            {
                                DevicePreference = Prima.Core.DeviceManager.DevicePreference.Auto
                            };
                            langModel = new Prima.Core.LanguageModel(modelConfig);
                        }

                        langModel.Load(model.FilePath);

                        if (targetFormat == "gguf")
                        {
                            var ggmlType = quantization switch
                            {
                                "F32" => Prima.Core.Export.GgufConstants.GgmlType.F32,
                                "F16" => Prima.Core.Export.GgufConstants.GgmlType.F16,
                                "Q8_0" => Prima.Core.Export.GgufConstants.GgmlType.Q8_0,
                                _ => Prima.Core.Export.GgufConstants.GgmlType.Q4_0
                            };
                            langModel.ExportToGguf(outputPath, ggmlType);
                        }
                        else
                        {
                            langModel.ExportToOnnx(outputPath, 14);
                        }

                        langModel.Dispose();
                    });

                    successCount++;
                    ExportedCount = successCount;
                }
                catch (Exception ex)
                {
                    failedModels.Add($"{model.Name}: {ex.Message}");
                }
            }

            ExportProgress = 100;
            ExportProgressText = "Export complete";

            if (failedModels.Count == 0)
            {
                _notificationService.ShowSuccess("Export Complete", $"Successfully exported {successCount} model(s) to {outputDir}");
            }
            else
            {
                await _dialogService.ShowWarningAsync("Batch Export Complete",
                    $"Exported {successCount} of {ExportTotalCount} models.\n\nFailed:\n{string.Join("\n", failedModels.Take(5))}" +
                    (failedModels.Count > 5 ? $"\n... and {failedModels.Count - 5} more" : ""));
            }
        }
        finally
        {
            IsExporting = false;
            ExportProgress = 0;
            ExportProgressText = string.Empty;
        }
    }

    #endregion

    partial void OnSearchTextChanged(string value)
    {
        _ = LoadModels();
    }

    partial void OnSelectedFormatChanged(string value)
    {
        _ = LoadModels();
    }

    partial void OnSelectedStatusChanged(string value)
    {
        _ = LoadModels();
    }

    partial void OnSelectedSortChanged(string value)
    {
        _ = LoadModels();
    }

    protected override void OnDispose()
    {
        DisposeFileWatcher();
    }
}
