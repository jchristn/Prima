using CommunityToolkit.Mvvm.ComponentModel;
using Prima.Core;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Prima.Workbench.ViewModels;

/// <summary>
/// One choice in the JSONL "Records to use" list.
/// </summary>
/// <param name="Split">The split value to filter on, or null for every record.</param>
/// <param name="Label">Text shown in the list.</param>
public record JsonlSplitOption(string? Split, string Label)
{
    public override string ToString() => Label;
}

/// <summary>
/// What Training and Fine-Tuning will read from the chosen file or folder, plus the JSONL options.
/// Discovery uses <see cref="TrainingDataSource"/>, the same rules as the training engine: .txt, .md and .jsonl
/// files directly inside the folder (subfolders are not searched), or a single file.
/// </summary>
public partial class TrainingDataSelectionViewModel : ObservableObject
{
    /// <summary>
    /// Explains which files are read; shown under the data picker.
    /// </summary>
    public const string DiscoveryHelpText =
        "Prima reads .txt, .md and .jsonl files directly inside the folder (not its subfolders), or a single file added to the Data Library.";

    private int _analysisVersion;

    [ObservableProperty] private string? _path;
    [ObservableProperty] private bool _isAnalyzing;
    [ObservableProperty] private TrainingDataSource? _source;
    [ObservableProperty] private int _fileCount;
    [ObservableProperty] private long _totalSize;
    [ObservableProperty] private string _formatLabel = "";
    [ObservableProperty] private string? _error;
    [ObservableProperty] private string? _note;
    [ObservableProperty] private bool _isJsonl;

    // JSONL options
    [ObservableProperty] private JsonlSplitOption? _selectedSplit;
    [ObservableProperty] private bool _includeMetadata = true;
    [ObservableProperty] private bool _includeFeatures;
    [ObservableProperty] private bool _includeAnnotations;
    [ObservableProperty] private string _recordSummary = "";
    [ObservableProperty] private string _jsonlContentSummary = "";

    private int _totalRecords;
    private Dictionary<string, int> _splitCounts = new(StringComparer.OrdinalIgnoreCase);

    public ObservableCollection<JsonlSplitOption> SplitOptions { get; } = new();

    public bool HasData => Source != null && Source.Kind != TrainingDataKind.None && string.IsNullOrEmpty(Error);
    public bool HasError => !string.IsNullOrEmpty(Error);
    public bool HasNote => !string.IsNullOrEmpty(Note);
    public string HelpText => DiscoveryHelpText;

    /// <summary>
    /// The files that will be used for training, in order.
    /// </summary>
    public IReadOnlyList<string> TrainingFiles =>
        Source?.TrainingFiles.Select(f => f.FullName).ToList() ?? (IReadOnlyList<string>)Array.Empty<string>();

    /// <summary>
    /// Raised after an analysis finishes.
    /// </summary>
    public event Action? Analyzed;

    partial void OnErrorChanged(string? value)
    {
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(HasData));
    }

    partial void OnNoteChanged(string? value) => OnPropertyChanged(nameof(HasNote));
    partial void OnSourceChanged(TrainingDataSource? value) => OnPropertyChanged(nameof(HasData));
    partial void OnSelectedSplitChanged(JsonlSplitOption? value) => UpdateRecordSummary();

    /// <summary>
    /// Clears the selection.
    /// </summary>
    public void Clear()
    {
        _analysisVersion++;
        Path = null;
        Source = null;
        FileCount = 0;
        TotalSize = 0;
        FormatLabel = "";
        Error = null;
        Note = null;
        IsJsonl = false;
        SplitOptions.Clear();
        SelectedSplit = null;
        RecordSummary = "";
        JsonlContentSummary = "";
    }

    /// <summary>
    /// Examines a file or folder (off the UI thread) and updates the summary, notes and JSONL options.
    /// </summary>
    /// <param name="path">The file or folder.</param>
    public async Task AnalyzeAsync(string? path)
    {
        int version = ++_analysisVersion;
        Path = path;

        if (string.IsNullOrWhiteSpace(path))
        {
            Clear();
            Error = "Training data is required";
            return;
        }

        IsAnalyzing = true;
        try
        {
            var result = await Task.Run(() => Analyze(path));
            if (version != _analysisVersion)
            {
                return; // A newer selection replaced this one.
            }

            Apply(result);
        }
        finally
        {
            if (version == _analysisVersion)
            {
                IsAnalyzing = false;
            }
        }

        Analyzed?.Invoke();
    }

    /// <summary>
    /// Builds the JSONL options for the training engine, or null when the data is not JSONL.
    /// </summary>
    public StructuredTrainingOptions? BuildJsonlOptions()
    {
        if (!IsJsonl)
        {
            return null;
        }

        return new StructuredTrainingOptions
        {
            Split = SelectedSplit?.Split,
            IncludeMetadata = IncludeMetadata,
            IncludeFeatures = IncludeFeatures,
            IncludeAnnotations = IncludeAnnotations,
        };
    }

    /// <summary>
    /// Returns a problem that would stop training (for example a split with no records), or null.
    /// </summary>
    public string? ValidateForTraining()
    {
        if (!HasData)
        {
            return Error ?? "Choose training data first.";
        }

        if (IsJsonl && SelectedSplit?.Split is { } split && _splitCounts.GetValueOrDefault(split) == 0)
        {
            return $"No JSONL records have split \"{split}\". Choose another option under JSONL options.";
        }

        return null;
    }

    private sealed record AnalysisResult(
        TrainingDataSource? Source,
        string? Error,
        string? Note,
        int TotalRecords,
        Dictionary<string, int> SplitCounts,
        int WithMetadata,
        int WithFeatures,
        int WithAnnotations);

    private static AnalysisResult Analyze(string path)
    {
        var empty = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        TrainingDataSource source;
        try
        {
            source = TrainingDataSource.Discover(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException or IOException)
        {
            return new AnalysisResult(null, File.Exists(path) || Directory.Exists(path)
                ? $"Could not read the training data: {ex.Message}"
                : "The selected file or folder does not exist.", null, 0, empty, 0, 0, 0);
        }

        var notes = new List<string>();
        if (source.SubfolderCount > 0 && source.Kind != TrainingDataKind.None)
        {
            notes.Add(source.SubfolderCount == 1
                ? "1 subfolder is not included. To train on its files, choose that folder instead."
                : $"{source.SubfolderCount} subfolders are not included. To train on their files, choose one of them instead.");
        }

        if (source.Kind == TrainingDataKind.Jsonl && source.TextFiles.Count > 0)
        {
            notes.Add($"{Plural(source.TextFiles.Count, "text file")} {(source.TextFiles.Count == 1 ? "is" : "are")} skipped because this folder also has JSONL files. Put text and JSONL data in separate folders to train on the text.");
        }

        var otherFiles = source.IgnoredFiles.Where(f => !TrainingDataSource.TextExtensions.Contains(f.Extension.ToLowerInvariant())).ToList();
        if (otherFiles.Count > 0)
        {
            var extensions = otherFiles.Select(f => string.IsNullOrEmpty(f.Extension) ? "(no extension)" : f.Extension.ToLowerInvariant()).Distinct().Take(4);
            string hint = otherFiles.Any(f => string.Equals(f.Extension, ".json", StringComparison.OrdinalIgnoreCase))
                ? " A .json file is not read; save one record per line as .jsonl."
                : string.Empty;
            notes.Add($"{Plural(otherFiles.Count, "file")} with other types ({string.Join(", ", extensions)}) {(otherFiles.Count == 1 ? "is" : "are")} not used.{hint}");
        }

        string? note = notes.Count > 0 ? string.Join(" ", notes) : null;

        if (source.Kind == TrainingDataKind.None)
        {
            string error = source.IsSingleFile
                ? "This file type can't be used for training. Use a .txt, .md or .jsonl file."
                : source.SubfolderCount > 0
                    ? "No .txt, .md or .jsonl files directly inside this folder. Its subfolders are not searched; choose the subfolder that holds your files."
                    : "No .txt, .md or .jsonl files in this folder.";
            return new AnalysisResult(source, error, source.IsSingleFile ? null : note, 0, empty, 0, 0, 0);
        }

        if (source.Kind != TrainingDataKind.Jsonl)
        {
            return new AnalysisResult(source, null, note, 0, empty, 0, 0, 0);
        }

        // JSONL: count records, splits and which optional sections they carry.
        int total = 0, withMetadata = 0, withFeatures = 0, withAnnotations = 0;
        var splits = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var record in source.CreateStructuredLoader().EnumerateRecords())
            {
                total++;
                if (!string.IsNullOrWhiteSpace(record.Split))
                {
                    splits[record.Split] = splits.GetValueOrDefault(record.Split) + 1;
                }

                if (record.Metadata is { Count: > 0 } || !string.IsNullOrWhiteSpace(record.Id) || !string.IsNullOrWhiteSpace(record.Source))
                {
                    withMetadata++;
                }

                if (record.Features is { Count: > 0 })
                {
                    withFeatures++;
                }

                if (record.Annotations is { Count: > 0 })
                {
                    withAnnotations++;
                }
            }
        }
        catch (Exception ex)
        {
            return new AnalysisResult(source, $"A JSONL record could not be read: {ex.Message} Each line must be a JSON object with a \"text\" field.", note, 0, empty, 0, 0, 0);
        }

        if (total == 0)
        {
            return new AnalysisResult(source, "The JSONL files contain no records.", note, 0, empty, 0, 0, 0);
        }

        return new AnalysisResult(source, null, note, total, splits, withMetadata, withFeatures, withAnnotations);
    }

    private void Apply(AnalysisResult result)
    {
        Source = result.Source;
        Error = result.Error;
        Note = result.Note;
        FileCount = result.Source?.TrainingFiles.Count ?? 0;
        TotalSize = result.Source?.TotalBytes ?? 0;
        IsJsonl = result.Source?.Kind == TrainingDataKind.Jsonl && result.Error == null;
        FormatLabel = result.Source?.Kind switch
        {
            TrainingDataKind.Jsonl => "JSONL records",
            TrainingDataKind.Text => "Plain text",
            _ => "No usable files",
        };

        _totalRecords = result.TotalRecords;
        _splitCounts = result.SplitCounts;

        SplitOptions.Clear();
        if (IsJsonl)
        {
            SplitOptions.Add(new JsonlSplitOption(null, $"All records ({_totalRecords:N0})"));
            foreach (var (split, count) in _splitCounts.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase))
            {
                SplitOptions.Add(new JsonlSplitOption(split, $"Only \"{split}\" ({count:N0})"));
            }

            // Like the CLI, default to the "train" split when the data has one.
            SelectedSplit = SplitOptions.FirstOrDefault(o => string.Equals(o.Split, "train", StringComparison.OrdinalIgnoreCase))
                            ?? SplitOptions[0];

            var parts = new List<string>();
            if (result.WithMetadata > 0) parts.Add($"{result.WithMetadata:N0} with metadata");
            if (result.WithFeatures > 0) parts.Add($"{result.WithFeatures:N0} with features");
            if (result.WithAnnotations > 0) parts.Add($"{result.WithAnnotations:N0} with annotations");
            JsonlContentSummary = parts.Count > 0
                ? $"{_totalRecords:N0} records: {string.Join(", ", parts)}."
                : $"{_totalRecords:N0} records, text only.";
        }
        else
        {
            SelectedSplit = null;
            JsonlContentSummary = "";
        }

        UpdateRecordSummary();
        OnPropertyChanged(nameof(TrainingFiles));
    }

    private void UpdateRecordSummary()
    {
        if (!IsJsonl)
        {
            RecordSummary = "";
            return;
        }

        int used = SelectedSplit?.Split is { } split ? _splitCounts.GetValueOrDefault(split) : _totalRecords;
        RecordSummary = $"{used:N0} of {_totalRecords:N0} records will be used.";
    }

    private static string Plural(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";
}
