namespace Prima.Workbench.ViewModels
{
    using System;
    using System.Collections.Generic;
    using System.Collections.ObjectModel;
    using System.IO;
    using System.Linq;
    using System.Runtime.InteropServices;
    using System.Threading;
    using System.Threading.Tasks;
    using CommunityToolkit.Mvvm.ComponentModel;
    using CommunityToolkit.Mvvm.Input;
    using Prima.Cli;
    using Prima.Core;
    using Prima.Workbench.Data;
    using Prima.Workbench.Models;
    using Prima.Workbench.Services;
    using Prima.Workbench.Utilities;

    /// <summary>
    /// Small helpers around training: how text becomes tokens, sample data to start with, and what hardware was found.
    /// </summary>
    public partial class ToolsViewModel : WorkspaceViewModel
    {
        /// <summary>
        /// How many vocabulary entries are listed.
        /// </summary>
        public const int VocabularyPreviewCount = 50;

        private const int _MaxTokenRows = 5000;

        private readonly IDialogService _DialogService;
        private readonly IModelRepository _ModelRepository;
        private readonly IDatasetRepository _DatasetRepository;

        [ObservableProperty] private string _inputText = "Hello, world!";
        [ObservableProperty] private string _tokenizerType = "Byte";
        [ObservableProperty] private ModelEntry? _selectedModel;
        [ObservableProperty] private string _tokenizerSummary = string.Empty;
        [ObservableProperty] private string _reconstructed = string.Empty;
        [ObservableProperty] private string _vocabularyPreview = string.Empty;
        [ObservableProperty] private bool _hasResult;
        [ObservableProperty] private bool _roundTrips;
        [ObservableProperty] private int _tokenCount;
        [ObservableProperty] private bool _isReadingHardware;

        /// <summary>
        /// Initializes a new instance of the <see cref="ToolsViewModel"/> class.
        /// </summary>
        /// <param name="dialogService">Shows messages and pickers.</param>
        /// <param name="modelRepository">Supplies models whose tokenizer can be inspected.</param>
        /// <param name="datasetRepository">Receives generated sample data.</param>
        public ToolsViewModel(IDialogService dialogService, IModelRepository modelRepository, IDatasetRepository datasetRepository)
        {
            ArgumentNullException.ThrowIfNull(dialogService);
            ArgumentNullException.ThrowIfNull(modelRepository);
            ArgumentNullException.ThrowIfNull(datasetRepository);

            _DialogService = dialogService;
            _ModelRepository = modelRepository;
            _DatasetRepository = datasetRepository;
        }

        /// <inheritdoc/>
        public override string Title
        {
            get { return "Tools"; }
        }

        /// <inheritdoc/>
        public override string NavigationKey
        {
            get { return "tools"; }
        }

        /// <summary>
        /// Tokenizers that can be tried without a model.
        /// </summary>
        public string[] TokenizerTypes { get; } = new string[] { "Byte", "Character", "Word", "BPE" };

        /// <summary>
        /// Library models whose own tokenizer can be used instead.
        /// </summary>
        public ObservableCollection<ModelEntry> AvailableModels { get; } = new ObservableCollection<ModelEntry>();

        /// <summary>
        /// The tokens of the inspected text.
        /// </summary>
        public ObservableCollection<TokenRow> Tokens { get; } = new ObservableCollection<TokenRow>();

        /// <summary>
        /// What was found out about the hardware.
        /// </summary>
        public ObservableCollection<LabeledValue> HardwareDetails { get; } = new ObservableCollection<LabeledValue>();

        /// <inheritdoc/>
        public override async void OnNavigatedTo()
        {
            await AvailableModels.ReplaceWithAsync(_ModelRepository.GetByFormatAsync(ModelFormat.PrimaBinary));
            if (HardwareDetails.Count == 0)
            {
                await ReadHardware();
            }
        }

        [RelayCommand]
        private async Task Tokenize()
        {
            if (string.IsNullOrEmpty(InputText))
            {
                await _DialogService.ShowWarningAsync("Nothing to split", "Type some text first.");
                return;
            }

            try
            {
                string text = InputText;
                ITokenizer tokenizer = CreateTokenizer(text);
                long[] ids = tokenizer.Encode(text);

                Tokens.ReplaceWith(ids.Take(_MaxTokenRows).Select((id, index) => new TokenRow(index, id, Escape(tokenizer.DecodeToken(id)))));
                TokenCount = ids.Length;
                Reconstructed = tokenizer.Decode(ids);
                RoundTrips = string.Equals(text, Reconstructed, StringComparison.Ordinal);
                TokenizerSummary = $"{tokenizer.Type}, {tokenizer.VocabularySize:N0} tokens, PAD {tokenizer.PadToken}, BOS {tokenizer.BosToken}, EOS {tokenizer.EosToken}";
                VocabularyPreview = DescribeVocabulary(tokenizer);
                HasResult = true;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException or System.Text.Json.JsonException)
            {
                HasResult = false;
                await _DialogService.ShowErrorAsync("Tokenizer", ex.Message);
            }
        }

        [RelayCommand]
        private Task CreateTrainingSamples()
        {
            return WriteSamplesAsync(SampleData.TrainingFiles, "prima-sample-training", "Sample training data");
        }

        [RelayCommand]
        private Task CreateFineTuningSamples()
        {
            return WriteSamplesAsync(SampleData.FineTuningFiles, "prima-sample-finetuning", "Sample fine-tuning data");
        }

        [RelayCommand]
        private async Task ReadHardware()
        {
            IsReadingHardware = true;
            try
            {
                List<LabeledValue> details = await Task.Run(DescribeHardware);
                HardwareDetails.ReplaceWith(details);
            }
            finally
            {
                IsReadingHardware = false;
            }
        }

        private static string Escape(string text)
        {
            return text.Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal).Replace("\t", "\\t", StringComparison.Ordinal);
        }

        private static string DescribeVocabulary(ITokenizer tokenizer)
        {
            switch (tokenizer)
            {
                case CharacterTokenizer characters:
                    return Escape(characters.GetVocabulary());
                case WordTokenizer words:
                    return string.Join(" ", words.GetVocabularyList().Take(VocabularyPreviewCount));
                case BpeTokenizer pieces:
                    return string.Join(" ", pieces.GetVocabularyList().Take(VocabularyPreviewCount));
                default:
                    return "256 byte values and 3 special tokens";
            }
        }

        private static List<LabeledValue> DescribeHardware()
        {
            List<LabeledValue> rows = new List<LabeledValue>();
            using (GpuMonitor monitor = new GpuMonitor())
            {
                if (monitor.IsSupported)
                {
                    rows.Add(new LabeledValue("GPU", string.IsNullOrWhiteSpace(monitor.DeviceName) ? "NVIDIA GPU" : monitor.DeviceName));
                }
                else
                {
                    rows.Add(new LabeledValue("GPU", RngUtilities.IsMpsAvailable ? "Apple GPU, shares system memory" : "none detected"));
                }
            }

            bool cuda = TorchSharp.torch.cuda.is_available();
            rows.Add(new LabeledValue("GPU backend", cuda
                ? $"NVIDIA CUDA, {TorchSharp.torch.cuda.device_count()} device(s)"
                : RngUtilities.IsMpsAvailable ? "Apple Metal (MPS)" : "none, training runs on the CPU"));
            rows.Add(new LabeledValue("CPU", $"{Environment.ProcessorCount} logical processors"));
            rows.Add(new LabeledValue("System", $"{RuntimeInformation.OSDescription} {RuntimeInformation.OSArchitecture}"));
            rows.Add(new LabeledValue("Runtime", $"{RuntimeInformation.FrameworkDescription}, libtorch {TorchSharp.torch.__version__}"));

            foreach (IHardwareTelemetryProvider provider in HardwareTelemetry.CreateAll())
            {
                using (provider)
                {
                    HardwareTelemetrySnapshot? reading = provider.IsAvailable ? provider.Read() : null;
                    rows.Add(new LabeledValue(provider.Name, !provider.IsAvailable ? "not available" : reading == null ? "available" : $"available, {reading}"));
                }
            }

            return rows;
        }

        private ITokenizer CreateTokenizer(string text)
        {
            if (SelectedModel != null)
            {
                ModelMetadata metadata = ModelSerializer.LoadMetadata(Path.ChangeExtension(SelectedModel.FilePath, ".json"));
                return TokenizerFactory.Create(metadata);
            }

            TokenizerBuildOptions options = new TokenizerBuildOptions { MinWordFrequency = 1 };
            switch (TokenizerType)
            {
                case "Character":
                    return TokenizerBuilder.BuildCharacter(new string[] { text }, options);
                case "Word":
                    return TokenizerBuilder.BuildWord(new string[] { text }, options);
                case "BPE":
                    return TokenizerBuilder.BuildBpe(new string[] { text }, options);
                default:
                    return new ByteTokenizer();
            }
        }

        private async Task WriteSamplesAsync(IReadOnlyDictionary<string, string> files, string folderName, string datasetName)
        {
            string? parent = await _DialogService.PickFolderAsync("Choose where to create the sample folder", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            if (string.IsNullOrEmpty(parent))
            {
                return;
            }

            string folder = Path.Combine(parent, folderName);
            try
            {
                if (Directory.Exists(folder) && files.Keys.Any(name => File.Exists(Path.Combine(folder, name)))
                    && !await _DialogService.ShowWarningConfirmAsync("Replace sample data?", $"{folder} already contains sample files. They will be written again.", null))
                {
                    return;
                }

                Directory.CreateDirectory(folder);
                foreach (KeyValuePair<string, string> file in files)
                {
                    await File.WriteAllTextAsync(Path.Combine(folder, file.Key), file.Value, CancellationToken.None);
                }

                await AddToLibraryAsync(folder, datasetName);
                await _DialogService.ShowInfoAsync("Sample data created", $"{files.Count} files were written to:\n{folder}\n\nThe folder is in your Data library as \"{datasetName}\".");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                await _DialogService.ShowErrorAsync("Sample data", $"The files could not be written:\n{ex.Message}");
            }
        }

        private async Task AddToLibraryAsync(string folder, string datasetName)
        {
            await foreach (DatasetEntry existing in _DatasetRepository.GetAllAsync())
            {
                if (string.Equals(existing.Path, folder, StringComparison.OrdinalIgnoreCase))
                {
                    await _DatasetRepository.RefreshStatisticsAsync(existing.Id);
                    return;
                }
            }

            string[] paths = Directory.GetFiles(folder);
            long size = paths.Sum(path => new FileInfo(path).Length);
            DatasetEntry created = await _DatasetRepository.CreateAsync(new DatasetEntry
            {
                Name = datasetName,
                Path = folder,
                Format = DatasetFormat.PlainText,
                Status = DatasetStatus.Valid,
                FileCount = paths.Length,
                TotalSize = size,
                CharacterCount = size,
                EstimatedTokens = size / 4
            });
            await _DatasetRepository.RefreshStatisticsAsync(created.Id);
        }
    }
}
