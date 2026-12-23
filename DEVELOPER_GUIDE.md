# Developer Guide

**What this covers:** building Prima from source, how the repository is organized, using `Prima.Core` from your own .NET code, the public API, and running the automated tests.
**Who it's for:** developers embedding Prima in an application or contributing to it. If you just want to train a model, the [Quick Start](README.md#quick-start) is enough.

## Contents

- [Building from Source](#building-from-source)
  - [TorchSharp Build](#torchsharp-build)
- [Project Structure](#project-structure)
- [Using Prima.Core in Your Code](#using-primacore-in-your-code)
  - [Train a Model](#train-a-model)
  - [Generate Text](#generate-text)
  - [Export a Model](#export-a-model)
- [Configuration Reference](#configuration-reference)
- [API Reference](#api-reference)
- [Automated Tests](#automated-tests)
- [Design Documents](#design-documents)

## Building from Source

**Requirements:** the [.NET 10 SDK](https://dotnet.microsoft.com/download) (every project targets both `net8.0` and `net10.0`) on 64-bit Windows or Linux (x64 or ARM64) or an Apple silicon Mac. No C++ toolchain is needed. See [Platform Compatibility](COMPATIBILITY.md) for the full matrix.

```bash
git clone <repository-url>
cd Prima

# Build everything (both target frameworks)
dotnet build src/Prima.sln

# Or build one project for one framework
dotnet build src/Prima.Core -f net10.0
```

The libtorch backend is selected for the **target** platform: the runtime identifier passed with `-r`, otherwise the machine you build on. `win-x64` and `linux-x64` get `libtorch-cuda-12.8-win-x64` / `libtorch-cuda-12.8-linux-x64` (CUDA 12.8 + CPU), `osx-arm64` gets `libtorch-cpu-osx-arm64` (CPU + Apple Metal), `win-arm64` gets `libtorch-cpu-win-arm64` (CPU), and `linux-arm64` gets libtorch from PyTorch's official CPU wheel, downloaded on the first build (see [Linux on ARM64](COMPATIBILITY.md#linux-on-arm64)). Other targets (`osx-x64`, 32-bit) build with warning `PRIMA001` and cannot run models. Override the choice with `-p:PrimaTorchRid=<rid>`; the full table is in [Package selection by target platform](COMPATIBILITY.md#package-selection-by-target-platform).

Cross-publishing works, for example a Windows ARM64 build from a Mac (verified to produce native ARM64 binaries; not yet run on Windows ARM64 hardware) or a Linux ARM64 build (verified to run and train in a .NET 10 runtime container):

```bash
dotnet publish src/Prima.Training -f net10.0 -r win-arm64 --self-contained false -o ./publish/win-arm64
dotnet publish src/Prima.Training -f net10.0 -r linux-arm64 --self-contained false -o ./publish/linux-arm64

# Check which native backend a target gets
dotnet msbuild src/Prima.Core -p:RuntimeIdentifier=win-arm64 -getProperty:PrimaTorchBackend
```

Because projects are multi-targeted, `dotnet run` needs `-f`:

```bash
dotnet run --project src/Prima.Desktop  -f net10.0
dotnet run --project src/Prima.Training -f net10.0 -- --help
```

### TorchSharp Build

Prima builds TorchSharp from source in the repository instead of using the nuget.org package, so TorchSharp fixes can ship without waiting for an upstream release:

- `third_party/TorchSharp/` is a `git subtree` of [dotnet/TorchSharp](https://github.com/dotnet/TorchSharp) at the 0.107.0 release commit (`c20b6a1c`), plus Prima's patches: Linux ARM64 CPU support ([dotnet/TorchSharp#1587](https://github.com/dotnet/TorchSharp/pull/1587)), `torch.manual_seed` seeding the Apple Metal generator ([dotnet/TorchSharp#1588](https://github.com/dotnet/TorchSharp/pull/1588)), and keeping numbers passed to libtorch alive until the call is over ([dotnet/TorchSharp#1589](https://github.com/dotnet/TorchSharp/pull/1589)). All are open upstream.
- The built package, `eng/packages/TorchSharp.0.107.1-prima.3.nupkg` (about 4 MB), is committed. The repository-root `nuget.config` maps the `TorchSharp` package to that folder; everything else comes from nuget.org. The version is `PrimaTorchSharpVersion` in `eng/TorchSharp.props`.
- A plain clone and `dotnet build` need neither a C++ toolchain nor a second repository. The libtorch binaries are not rebuilt; they come from PyTorch's official builds.
- After changing `third_party/TorchSharp`, rebuild the package with `eng/torchsharp/build.sh`; send the change upstream with `eng/torchsharp/upstream.sh`.

Layout, prerequisites, the rebuild steps and updating to a new TorchSharp release are in **[TorchSharp in Prima](eng/torchsharp/README.md)**.

## Project Structure

```text
Prima/
├── README.md, *.md               # Documentation (see the index in README.md)
├── LICENSE.md                    # MIT license
├── assets/                       # brand/ (logo, icons, palette; see its README) and screenshots used by the docs
├── docs/design/                  # Historical design plans (export, GPU detection)
├── nuget.config                  # Package sources: TorchSharp from eng/packages, the rest from nuget.org
├── eng/                          # TorchSharp build (see eng/torchsharp/README.md)
│   ├── TorchSharp.props              # TorchSharp and libtorch versions, pinned Linux ARM64 wheel
│   ├── LinuxArm64Libtorch.targets    # Downloads and copies libtorch for linux-arm64 apps
│   ├── packages/                     # The committed TorchSharp package
│   └── torchsharp/                   # build.sh, upstream.sh, their helpers and the README
├── third_party/
│   ├── TorchSharp/               #   TorchSharp 0.107.0 source + Prima's patches (MIT, own license)
│   └── libtorch-cpu/             #   Downloaded Linux ARM64 libtorch (git-ignored)
├── sample/                       # Sample training data
│   ├── Text/                     #   Plain-text books (one folder per collection)
│   ├── JSONL/                    #   JSONL records with metadata/features
│   └── Pdf/                      #   Source PDFs (not read by the trainers)
└── src/
    ├── Prima.sln                 # Solution file
    ├── Directory.Build.props     # The version of Prima, for every project
    ├── Directory.Build.targets   # Adds Linux ARM64 libtorch to application projects
    ├── Prima.Core/               # The library: model, tokenizers, training, safety, export
    │   ├── LanguageModel.cs          # High-level API: train, generate, save, load, export
    │   ├── TransformerModel.cs       # Decoder-only transformer
    │   ├── TransformerBlock.cs       # One attention + feed-forward block
    │   ├── MultiHeadAttention.cs     # Causal multi-head self-attention
    │   ├── FeedForward.cs            # Position-wise feed-forward network
    │   ├── ModelConfiguration.cs     # Hyperparameters and safety settings
    │   ├── ModelSerializer.cs        # Metadata (.json) save/load
    │   ├── ModelMetadata.cs          # Metadata and tokenizer data records
    │   ├── TextDataLoader.cs         # Plain-text loading and batching
    │   ├── StructuredDataLoader.cs   # *.jsonl loading (StructuredRecord)
    │   ├── TrainingDataSource.cs     # Finds .txt/.md/.text or .jsonl files in a folder, or a single file
    │   ├── ITokenizer.cs, TokenizerType.cs, TokenizerFactory.cs
    │   ├── ByteTokenizer.cs, CharacterTokenizer.cs, WordTokenizer.cs, BpeTokenizer.cs
    │   ├── TokenizerBuilder.cs       # Learns Character/Word/BPE vocabularies from training text
    │   ├── GenerationOptions.cs, TokenSampler.cs   # Top-k, top-p, repetition penalty, seeded sampling
    │   ├── DeviceManager.cs          # CUDA/Metal/CPU selection
    │   ├── GpuMonitor.cs             # nvidia-smi metrics
    │   ├── SafetyGovernor.cs         # Enforces hardware safety in training and generation
    │   ├── SafetyMode.cs, SafetyPolicy.cs        # Safety modes, SafetySettings, threshold decisions
    │   ├── HardwareTelemetry.cs, TelemetryProviders.cs,
    │   │   *TelemetryProvider.cs     # NVIDIA, AMD, Linux sysfs, macOS, Windows telemetry
    │   ├── TrainingCheckpoint*.cs    # Checkpoints: weights, optimizer state, CPU RNG state, metadata; finding and resuming
    │   ├── TrainingDataFingerprint.cs   # Hash of the training text, checked when resuming
    │   ├── ThermalThrottleController.cs, TrainingSafetyManager.cs,
    │   │   InferenceSafetyManager.cs, ThermalLogger.cs   # Earlier safety classes; the CLIs use the controller
    │   │                             #   to validate settings, enforcement is SafetyGovernor's
    │   ├── DatasetHasher.cs, SeedUtilities.cs, RngUtilities.cs, TrainingRun*.cs   # Reproducibility helpers
    │   └── Export/
    │       ├── GgufExporter.cs       # GGUF writer and Q8_0/Q4_0 quantization
    │       ├── GgufConstants.cs      # GGUF magic, version and type enums
    │       ├── ExportTokenizer.cs    # Tokenizer → GGUF/ONNX vocabulary
    │       ├── OnnxExporter.cs       # Standard ONNX model writer (opset 13-21) + metadata reader
    │       └── OnnxProto.cs          # Minimal ONNX protobuf encoder
    ├── Shared/                   # Code compiled into all three CLIs
    │   ├── CliArgs.cs                # Option parser, --help renderer, exit codes
    │   ├── PrimaCli.cs               # Shared options, hardware/safety blocks, error handling
    │   ├── ConsoleUi.cs              # Colors, quiet mode, stderr errors, live lines
    │   └── TrainingProgress.cs       # Progress line for training/fine-tuning
    ├── Prima.Training/           # CLI: train a new model
    ├── Prima.FineTuning/         # CLI: fine-tune an existing model
    ├── Prima.Inference/          # CLI: generate text
    ├── Prima.Workbench/          # Shared by both apps: data, models, services, view models. No UI framework
    │   └── Hosting/WorkbenchHost.cs  # Service registration, backup and migration at startup
    ├── Prima.Desktop/            # Avalonia desktop app (see its README)
    ├── Prima.Tui/                # Terminal app on TUIKit, packed as the global tool `prima` (see TUI.md)
    │   ├── Hosting/                  # Runs the app and moves background work onto its loop
    │   ├── Shell/, Pages/, Dialogs/  # Frame, scrolling form pages, dialogs
    │   ├── Screens/                  # One class per screen
    │   └── Locales/en.json           # All text the terminal app owns
    ├── Prima.Publisher/          # Builds the installers from publisher.json (see BUILDING_INSTALLERS.md)
    ├── Test/                     # Interactive test console (REPL)
    ├── Test.Shared/              # Touchstone test descriptors (all automated tests)
    ├── Test.Automated/           # Touchstone console runner
    ├── Test.Xunit/               # xUnit adapter
    └── Test.Nunit/               # NUnit adapter
```

## Using Prima.Core in Your Code

Reference `src/Prima.Core/Prima.Core.csproj` from your project. The three CLIs are thin wrappers around the calls below, so their `Program.cs` files are good worked examples.

### Train a Model

```csharp
using Prima.Core;

var config = new ModelConfiguration
{
    ModelName = "MyModel",
    Epochs = 10,
    NumberOfLayers = 4,
    NumberOfHeads = 4,
    EmbeddingDimension = 128,   // must be divisible by NumberOfHeads
    ContextSize = 128,
    TokenizerType = TokenizerType.Byte,   // Word and Bpe need a vocabulary; see below
};

using var model = new LanguageModel(config);
var data = new TextDataLoader("./training-data");   // top-level .txt, .md and .text files

using var cancel = new CancellationTokenSource();
model.Train(data, message => Console.WriteLine(message), cancel.Token);

model.Save("./models/mymodel.bin");
ModelSerializer.SaveMetadata(model, "./models/mymodel.json");   // required to load it again
```

For JSONL data, use `new StructuredDataLoader(dir)` with a `StructuredTrainingOptions` (`Split`, `IncludeMetadata`, `IncludeFeatures`, `IncludeAnnotations`):

```csharp
model.Train(new StructuredDataLoader("./sample/JSONL"),
            new StructuredTrainingOptions { Split = "train", IncludeFeatures = true },
            Console.WriteLine);
```

If the token is cancelled, `Train` returns after the current batch and the model can still be saved. With `CheckpointDirectory` set it also saves a checkpoint, and a later run with the same settings and data can continue from it:

```csharp
config.CheckpointDirectory = "./models/mymodel-checkpoints";
using var model = new LanguageModel(config);
model.ResumeFromCheckpoint = TrainingCheckpoint.FindLatest(config.CheckpointDirectory, config.ModelName)?.Directory;   // null starts fresh
model.Train(data, Console.WriteLine, cancel.Token);   // throws InvalidOperationException if settings or data differ
```

`new LanguageModel(config)` builds the tokenizer with `TokenizerFactory.Create`: `Byte` needs nothing, `Character` uses `CharacterSet` (ASCII by default), and `Word` and `Bpe` throw unless `TokenizerVocabularyPath` (and, for BPE, `TokenizerMergesPath`) point at vocabulary files. To learn the vocabulary from your data instead, as the desktop app and CLIs do, build the tokenizer first and pass it in:

```csharp
var source = TrainingDataSource.Discover("./training-data");   // top-level .txt/.md/.text, or .jsonl
var config = new ModelConfiguration { ModelName = "MyModel", TokenizerType = TokenizerType.Bpe };

ITokenizer tokenizer = TokenizerBuilder.CreateForTraining(config, () => source.EnumerateTrainingTexts());
using var model = new LanguageModel(config, tokenizer);
model.Train(source.CreateTextLoader(), Console.WriteLine);   // CreateStructuredLoader() for JSONL data
```

Training applies hardware safety automatically (throttle, pause, checkpoint and stop; see [How the Safety Governor Works](GPU_DETECTION.md#how-the-safety-governor-works)). Afterwards, `model.SafetyStopReason` says why the run was stopped early, if it was, and `model.LastCheckpointPath` gives the latest checkpoint. Set `model.SafetyGovernor` to your own `SafetyGovernor` to subscribe to its `SafetyEvent` or supply a custom telemetry provider.

### Generate Text

```csharp
using Prima.Core;

ModelMetadata metadata = ModelSerializer.LoadMetadata("./models/mymodel.json");
using LanguageModel model = ModelSerializer.CreateModelFromMetadata(metadata);
model.Load("./models/mymodel.bin");

// Whole result at once (includes the prompt)
string text = model.Generate("Once upon a time", maxLength: 500, temperature: 0.8f);

// Streaming, token by token
foreach (string token in model.GenerateStreaming("Once upon a time", maxLength: 200))
{
    Console.Write(token);
}

// Streaming with a callback; returns the full text (includes the prompt)
model.GenerateWithCallback("Once upon a time", token => Console.Write(token), maxLength: 500);

// Full sampling control: top-k, top-p, repetition penalty, a fixed seed
var options = new GenerationOptions
{
    MaxNewTokens = 200,
    Temperature = 0.8f,
    TopK = 40,                 // 0 = off
    TopP = 0.9f,               // 1 = off
    RepetitionPenalty = 1.2f,  // 1 = off
    Seed = 1234,               // same seed, same output
};
string sampled = model.Generate("Once upon a time", options);               // includes the prompt
foreach (GeneratedToken token in model.GenerateTokens("Once upon a time", options))
{
    Console.Write(token.Text);                                              // token.TokenId is the ID
}
```

`Generate`, `GenerateStreaming` and `GenerateWithCallback` also have overloads that take a `CancellationToken`. Generation honors the configuration's timeout and tokens-per-second limit; if output ends early, `model.LastGenerationStopReason` says why.

### Export a Model

```csharp
using Prima.Core.Export;

model.ExportToGguf("./exports/model-f16.gguf");                          // F16 (default)
model.ExportToGguf("./exports/model-q8.gguf", GgufConstants.GgmlType.Q8_0);
model.ExportToGguf("./exports/model-q4.gguf", GgufConstants.GgmlType.Q4_0);
model.ExportToOnnx("./exports/model.onnx");                               // opset 17 (default)
```

Read [Exporting Models](MODEL_EXPORT.md) before relying on exported files; both formats have known compatibility gaps.

## Configuration Reference

`ModelConfiguration` (`src/Prima.Core/ModelConfiguration.cs`). The whole object is saved in the model's `.json` metadata.

**Model and training**

| Property | Type | Default | Description |
|---|---|---|---|
| `ModelName` | `string` | `"PrimaGPT"` | Name stored with the model |
| `VocabularySize` | `int` | set by the tokenizer | 259 for the byte tokenizer |
| `EmbeddingDimension` | `int` | `128` | Size of token embeddings |
| `NumberOfHeads` | `int` | `4` | Attention heads per layer |
| `NumberOfLayers` | `int` | `4` | Transformer blocks |
| `FeedForwardDimension` | `int` | `512` | Hidden size of the feed-forward network |
| `ContextSize` | `int` | `128` | Maximum sequence length |
| `DropoutRate` | `float` | `0.1` | Dropout probability |
| `LearningRate` | `float` | `0.001` | AdamW learning rate |
| `BatchSize` | `int` | `32` | Sequences per optimizer step |
| `Epochs` | `int` | `10` | Passes over the data |
| `UseStreamingBatches` | `bool` | `false` | Sliding-window streaming batches (`--streaming`) |
| `SlidingWindowOverlap` | `int` | `0` | Overlap between streaming windows (`--overlap`) |

**Tokenizer**

| Property | Type | Default | Description |
|---|---|---|---|
| `TokenizerType` | `TokenizerType` | `Byte` | `Byte`, `Character`, `Word` or `Bpe` |
| `TokenizerVocabularyPath` | `string?` | `null` | Vocabulary file (Word, BPE) |
| `TokenizerMergesPath` | `string?` | `null` | Merges file (BPE) |
| `CharacterSet` | `string?` | `null` (ASCII) | `ascii`, `extended` or literal characters (Character) |

**Device and safety** (see [GPUs and Hardware Safety](GPU_DETECTION.md))

| Property | Type | Default | Description |
|---|---|---|---|
| `DevicePreference` | `DeviceManager.DevicePreference` | `Auto` | `Auto` (CUDA, then Metal, then CPU), `Gpu` (any supported GPU), `Cuda`, `Mps` or `Cpu` |
| `MinimumGpuMemoryMb` | `int` | `512` | Below this, `Auto` skips the CUDA GPU (not checked on Apple Metal, whose memory is shared) |
| `SafetyMode` | `SafetyMode` | `Balanced` | `Conservative`, `Balanced`, `Performance`, `Unrestricted` |
| `GpuWarningTemperature`, `GpuThrottleTemperature`, `GpuCriticalTemperature`, `GpuShutdownTemperature` | `int?` | `null` (from the mode) | Per-threshold overrides, °C |
| `ThrottleDelayMs`, `EpochCooldownSeconds`, `CheckpointIntervalMinutes` | `int?` | `null` (from the mode) | Overrides |
| `CheckpointDirectory`, `ThermalLogPath` | `string?` | `null` | Paths |
| `CheckpointOnPause` | `bool` | `false` | Save a checkpoint before pausing for heat |
| `DisableThermalProtection`, `EcoMode`, `AllowMemoryOverflow`, `AllowLargeContext` | `bool` | `false` | Switches |
| `GcBetweenEpochs` | `bool` | `true` | Garbage-collect between epochs; performance and unrestricted modes always skip it |
| `PowerLimitWatts` | `int` | `0` | 0 keeps the GPU default |
| `MaxTokensPerSecond` | `int` | `0` | Inference rate limit; 0 is unlimited |
| `GenerationTimeoutSeconds` | `int` | `300` | Inference timeout |
| `InferenceThermalCheckInterval` | `int` | `100` | Tokens between temperature checks |

`configuration.BuildSafetySettings()` combines the mode with any overrides into a `SafetySettings` object. Guidance on choosing sizes is in [Model Concepts → Scaling Guidelines](REFERENCE.md#scaling-guidelines).

## API Reference

Signatures of the main public types. Doc comments in the source have the details.

### LanguageModel

```csharp
public class LanguageModel : IDisposable
{
    public LanguageModel(ModelConfiguration configuration);
    public LanguageModel(ModelConfiguration configuration, ITokenizer tokenizer);

    public ModelConfiguration Configuration { get; }
    public ITokenizer Tokenizer { get; }   // Configuration.VocabularySize is set from it
    public bool IsInitialized { get; }
    public void Initialize();   // called automatically by Train

    // Hardware safety
    public SafetyGovernor? SafetyGovernor { get; set; }   // null: one is created per call from Configuration
    public bool AutomaticSafety { get; set; } = true;     // false (with no governor): no safety checks
    public string? SafetyStopReason { get; }              // why the last training run was stopped, or null
    public string? LastCheckpointPath { get; }
    public string? ResumeFromCheckpoint { get; set; }   // checkpoint folder for the next Train call
    public string? LastGenerationStopReason { get; }      // timeout, thermal stop, or null

    // Training
    public void Train(TextDataLoader dataLoader, Action<string>? progressCallback = null,
                      CancellationToken cancellationToken = default, int progressIntervalMs = 1000);
    public void Train(StructuredDataLoader dataLoader, StructuredTrainingOptions options,
                      Action<string>? progressCallback = null,
                      CancellationToken cancellationToken = default, int progressIntervalMs = 1000);

    // Generation (each of the first three also has an overload ending in CancellationToken)
    public string Generate(string prompt, int maxLength = 1024, float temperature = 1.0f);
    public IEnumerable<string> GenerateStreaming(string prompt, int maxLength = 1024, float temperature = 1.0f);
    public string GenerateWithCallback(string prompt, Action<string> onToken, int maxLength = 1024, float temperature = 1.0f);
    public string Generate(string prompt, GenerationOptions options);
    public IEnumerable<GeneratedToken> GenerateTokens(string prompt, GenerationOptions options);

    // Persistence
    public void Save(string filePath);
    public void Load(string filePath);

    // Export
    public void ExportToGguf(string outputPath, GgufConstants.GgmlType quantization = GgufConstants.GgmlType.F16);
    public void ExportToOnnx(string outputPath, int opsetVersion = 17);
    public TransformerModel GetTransformerModel();
}
```

### ModelSerializer

```csharp
public static class ModelSerializer
{
    public static void SaveMetadata(LanguageModel model, string metadataPath);
    public static ModelMetadata LoadMetadata(string metadataPath);
    public static LanguageModel CreateModelFromMetadata(ModelMetadata metadata);
}
```

`ModelMetadata` holds `Configuration`, `Version` (`"1.1"`), `Architecture` (`"Transformer"`), `TokenizerType` and `Tokenizer` (`TokenizerData`: `Characters`, `Vocabulary`, `Merges`), so a model carries everything needed to rebuild its tokenizer.

### TokenizerFactory

```csharp
public static class TokenizerFactory
{
    public static ITokenizer Create(ModelConfiguration config);
    public static ITokenizer Create(ModelMetadata metadata);
    public static TokenizerData CreateData(ITokenizer tokenizer);
}
```

Building vocabularies yourself: `TokenizerBuilder.Build(type, texts, options)` (or `CreateForTraining(config, () => texts)`, which uses configured files when present) with a `TokenizerBuildOptions` (`VocabularySize`, defaults 20,000 for Word and 4,000 for BPE; `MinWordFrequency`; `MinPairFrequency`; `IncludeAsciiInCharacterVocabulary`). Lower-level: `CharacterTokenizer.FromText(text)`, `WordTokenizer.FromText(text, maxVocabularySize: 50000, minFrequency: 2)` + `SaveVocabulary(path)`, and `BpeTokenizer.Train(text, vocabSize: 8000)` + `Save(vocabPath, mergesPath)`. See [Tokenization](TOKENIZATION.md#tokenizers-in-prima).

### GenerationOptions

```csharp
public sealed class GenerationOptions
{
    public int MaxNewTokens { get; set; } = 1024;
    public float Temperature { get; set; } = 1.0f;      // 0 = greedy
    public int TopK { get; set; }                       // 0 = off
    public float TopP { get; set; } = 1.0f;             // 1 = off
    public float RepetitionPenalty { get; set; } = 1.0f; // 1 = off
    public int RepetitionPenaltyWindow { get; set; }    // 0 = whole context
    public int? Seed { get; set; }
    public bool StopAtEndOfSequence { get; set; } = true;
    public bool IncludeSpecialTokens { get; set; }
}

public readonly record struct GeneratedToken(long TokenId, string Text);
```

### TextDataLoader and StructuredDataLoader

```csharp
public class TextDataLoader
{
    public TextDataLoader(string dataDirectory);           // top-level .txt/.md/.text, by name
    public TextDataLoader(IEnumerable<string> filePaths);  // explicit files (any extension), in order
    public FileInfo[] GetTextFiles();                      // throws if a directory has none
    public string LoadFile(string filePath);
    public IEnumerable<(FileInfo File, string Content)> EnumerateFiles();
    public IEnumerable<TrainingBatch> CreateTrainingBatches(string text, ITokenizer tokenizer, int contextSize, int batchSize);
    public IEnumerable<TrainingBatch> CreateStreamingTrainingBatches(string text, ITokenizer tokenizer, int contextSize, int batchSize, int overlap);
    public int GetSequenceCount(string text, ITokenizer tokenizer, int contextSize);
    public int GetSequenceCount(string text, ITokenizer tokenizer, int contextSize, int overlap);
}

public class StructuredDataLoader
{
    public StructuredDataLoader(string dataDirectory);              // top-level *.jsonl
    public StructuredDataLoader(IEnumerable<string> jsonlFilePaths);
    public IEnumerable<StructuredRecord> EnumerateRecords(string? split = null);
    public int GetRecordCount(string? split = null);
    public string BuildTrainingText(StructuredRecord record, StructuredTrainingOptions options);
    // plus CreateTrainingBatchesForRecord(...) and GetSequenceCount(...)
}

public sealed class TrainingDataSource   // reads a folder or a single file
{
    public static TrainingDataSource Discover(string path);   // .txt/.md/.text, or .jsonl (JSONL wins if both)
    public TrainingDataKind Kind { get; }                     // None, Text or Jsonl
    public IReadOnlyList<FileInfo> TrainingFiles { get; }
    public IReadOnlyList<FileInfo> IgnoredFiles { get; }
    public int SubfolderCount { get; }                        // subfolders are not read
    public TextDataLoader CreateTextLoader();
    public StructuredDataLoader CreateStructuredLoader();
    public IEnumerable<string> EnumerateTrainingTexts(StructuredTrainingOptions? jsonlOptions = null);
}
```

`StructuredTrainingOptions`: `Split` (default `"train"`; null for all records), `IncludeMetadata` (default `true`), `IncludeFeatures`, `IncludeAnnotations`, and the `MetadataPrefix`/`FeaturePrefix`/`AnnotationPrefix` labels (`META`, `FEAT`, `ANN`).

### DeviceManager and GpuMonitor

```csharp
public static class DeviceManager
{
    // Auto: CUDA, then Apple Metal, then CPU. Gpu: require any supported GPU. Mps: require Apple Metal.
    public enum DevicePreference { Auto, Cuda, Cpu, Mps, Gpu }
    public static bool Initialize(DevicePreference preference = DevicePreference.Auto, int minMemoryMb = 512); // true if a GPU is used
    public static Device CurrentDevice { get; }
    public static bool IsCudaAvailable { get; }
    public static bool IsMpsAvailable { get; }
    public static bool IsGpu { get; }               // CUDA or Apple Metal
    public static bool IsCuda { get; }
    public static bool IsMps { get; }
    public static string? GpuBackendName { get; }   // "NVIDIA CUDA", "Apple Metal", or null on the CPU
    public static string DeviceDescription { get; }
    public static long GpuMemoryBytes { get; }      // 0 on the CPU and on Apple Metal (shared memory)
    public static string OperatingSystem { get; }
    public static string Architecture { get; }      // e.g. x64 or arm64
    public static void PrintDeviceInfo();
    public static void Reset();
}

public sealed class GpuMonitor : IDisposable   // nvidia-smi based
{
    public bool IsSupported { get; }
    public string DeviceName { get; }
    public GpuMetrics? CurrentMetrics { get; }
    public event EventHandler<GpuMetrics>? MetricsUpdated;
    public void StartPolling();
    public void StopPolling();
    public GpuMetrics? QueryMetrics(bool forceRefresh = false);
    public static long EstimateMemoryUsageMb(int batchSize, int contextSize, int embeddingDim, int numLayers);
}
```

`DeviceManager.Initialize` runs once per process; call `Reset()` before choosing a different device.

### SafetyGovernor

`LanguageModel` creates one per call unless you assign your own. The full behavior is in [How the Safety Governor Works](GPU_DETECTION.md#how-the-safety-governor-works).

```csharp
public sealed class SafetyGovernor : IDisposable
{
    public SafetyGovernor(SafetySettings settings, IHardwareTelemetryProvider? provider = null,
                          SafetyGovernorOptions? options = null, bool ownsProvider = false);
    public static SafetyGovernor CreateForConfiguration(ModelConfiguration configuration,
                          SafetyGovernorOptions? options = null, bool useConfiguredPaths = true);

    public event EventHandler<SafetyEventArgs>? SafetyEvent;   // Kind, Message, Snapshot, ...
    public ThermalState State { get; }
    public HardwareTelemetrySnapshot? LastSnapshot { get; }
    public SafetyStatistics Statistics { get; }
    public string? StopReason { get; }
}

public sealed class SafetyGovernorOptions
{
    public string? ThermalLogPath { get; set; }
    public string? CheckpointDirectory { get; set; }
    public int CheckpointsToKeep { get; set; } = 3;
    public bool ApplyPowerLimit { get; set; } = true;
    public ISafetyClock? Clock { get; set; }          // replaceable for tests
    // plus PausePollInterval and PauseReportInterval
}
```

`IHardwareTelemetryProvider` (`Name`, `DeviceKind`, `IsAvailable`, `Read()`) is the extension point for new hardware; `ScriptedTelemetryProvider.FromTemperatures(...)` feeds fixed readings for tests.

### Export API

```csharp
public class GgufExporter
{
    public GgufExporter(TransformerModel model, ModelConfiguration config,
                        GgufConstants.GgmlType quantizationType = GgufConstants.GgmlType.F16,  // F32, F16, Q8_0 or Q4_0
                        ITokenizer? tokenizer = null);   // null: recreated from config if possible
    public void Export(string outputPath);   // throws NotSupportedException for word tokenizers

    public static byte[] QuantizeQ8_0(float[] data);
    public static float[] DequantizeQ8_0(byte[] data, int originalLength);
    public static byte[] QuantizeQ4_0(float[] data);
    public static float[] DequantizeQ4_0(byte[] data, int originalLength);
    public static string ConvertTensorName(string torchName);
    public static uint GetFileType(GgufConstants.GgmlType type);
}

public class OnnxExporter
{
    public const int DefaultOpsetVersion = 17;
    public OnnxExporter(TransformerModel model, ModelConfiguration config, ITokenizer? tokenizer = null);
    public void Export(string outputPath, int opsetVersion = DefaultOpsetVersion);   // opset 13-21
    public Dictionary<string, ParameterData> ExtractParameters();

    public static bool ValidateExport(string filePath);
    public static Dictionary<string, string> ReadMetadata(string filePath);
    public static ModelConfiguration? ReadConfiguration(string filePath);
}

public static class GgufConstants
{
    public const uint Magic = 0x46554747;   // "GGUF"
    public const uint Version = 3;

    public enum GgmlType : uint
    {
        F32 = 0, F16 = 1, Q4_0 = 2, Q8_0 = 8,
        // also declared (not implemented by GgufExporter): Q4_1, Q5_0, Q5_1, Q8_1,
        // Q2_K..Q8_K, I8, I16, I32, I64, F64, BF16
    }

    public static float GetBytesPerElement(GgmlType type);
    public static int GetBlockSize(GgmlType type);
}
```

## Automated Tests

All automated coverage lives in `src/Test.Shared` as Touchstone descriptors (306 cases) and runs through three front ends:

```bash
dotnet run  --project src/Test.Automated -f net10.0   # console runner, one framework
dotnet test src/Test.Xunit                            # xUnit adapter, net8.0 and net10.0
dotnet test src/Test.Nunit                            # NUnit adapter, net8.0 and net10.0
```

Each front end runs the same 306 cases per target framework. The suite trains and exports tiny models on whatever device is available; checks that need a particular GPU (such as Apple Metal seeding) return early on machines without one.

The shared descriptors cover:

- core data loading, data discovery (`TrainingDataSource`), JSONL parsing, hashing, tokenizer factories, learned vocabularies and serializer edge cases;
- device selection (CUDA/Metal/CPU preferences, Metal seeding) and sampling (top-k, top-p, repetition penalty, seeds);
- GPU/device safety, inference safety, training safety and thermal logging and the safety governor, policy and telemetry providers (fake telemetry and a fake clock; see [Hardware Safety](GPU_DETECTION.md#how-the-safety-governor-works));
- training, fine-tuning, metadata and model reload workflows;
- GGUF export with every implemented quantization (F32, F16, Q8_0, Q4_0), file-size ordering (F32 > F16 > Q8_0 > Q4_0), tensor names and shapes, and metadata;
- standard ONNX export (protobuf structure, opsets, metadata) and configuration round-trip; GGUF block sizes, alignment and required llama.cpp metadata;
- quantization accuracy bounds (Q8_0 ≤ 2%, Q4_0 ≤ 20% error) and forward-pass determinism;
- desktop repositories (models, datasets, conversion jobs, settings, training runs, thermal events), database migrations, background tasks, value converters, safety-setting mapping and infrastructure helpers (notifications, shortcuts, debouncing, throttling, chart optimization);
- the install scripts: complete set, matching options, line endings and shell syntax;
- native memory: training and export leave no tensor to the garbage collector, and training works while it runs all the time;
- the terminal app: every screen at several sizes, focus, dialogs, keys, text catalog and command line, and training, generating, fine-tuning and converting a model through the screens. These run on TUIKit's headless terminal.

`src/Test.Shared/parity.json` lists the commands and settings of the shared view models that the terminal app leaves out on purpose, each with a reason. A test fails when any other one has no place in the terminal app, so add new features to both apps or add a reason there.

> [!IMPORTANT]
> Wrap code that chains tensor operations in `using DisposeScope scope = NewDisposeScope();`. A tensor in the middle of a chain has no variable that keeps it alive. In Release builds the garbage collector can free it while libtorch still reads it, which crashes the process.

GitHub Actions (`.github/workflows/tests.yml`) runs the suite on Linux for every push that changes more than documentation. To cover Windows and macOS and try the install scripts too, start it by hand: `gh workflow run tests.yml`.

`src/Test` is a separate interactive console for poking at a model by hand; it is not part of the automated run.

## Design Documents

Historical, pre-implementation plans. They describe intended designs and are kept for context; the user guides describe current behavior.

| Document | Topic | Current guide |
|---|---|---|
| [docs/design/MODEL_EXPORT_PLAN.md](docs/design/MODEL_EXPORT_PLAN.md) | ONNX and GGUF export | [MODEL_EXPORT.md](MODEL_EXPORT.md) |
| [docs/design/GPU_DETECTION_PLAN.md](docs/design/GPU_DETECTION_PLAN.md) | GPU detection and CPU fallback | [GPU_DETECTION.md](GPU_DETECTION.md) |

The forward-looking plan is the [Roadmap](ROADMAP.md).

---

**Next:** [Model Concepts](REFERENCE.md) · **See also:** [Command-Line Reference](CLI.md) · [Desktop app](src/Prima.Desktop/README.md#building-from-source)
