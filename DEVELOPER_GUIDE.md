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

- `third_party/TorchSharp/` is a `git subtree` of [dotnet/TorchSharp](https://github.com/dotnet/TorchSharp) at the 0.107.0 release commit (`c20b6a1c`), plus Prima's patches: Linux ARM64 CPU support ([dotnet/TorchSharp#1587](https://github.com/dotnet/TorchSharp/pull/1587)) and `torch.manual_seed` seeding the Apple Metal generator ([dotnet/TorchSharp#1588](https://github.com/dotnet/TorchSharp/pull/1588)), both open upstream.
- The built package, `eng/packages/TorchSharp.0.107.1-prima.1.nupkg` (3.7 MB), is committed. The repository-root `nuget.config` maps the `TorchSharp` package to that folder; everything else comes from nuget.org. The version is `PrimaTorchSharpVersion` in `eng/TorchSharp.props`.
- A plain clone and `dotnet build` need neither a C++ toolchain nor a second repository. The libtorch binaries are not rebuilt; they come from PyTorch's official builds.
- After changing `third_party/TorchSharp`, rebuild the package with `eng/torchsharp/build.sh`; send the change upstream with `eng/torchsharp/upstream.sh`.

Layout, prerequisites, the rebuild steps and updating to a new TorchSharp release are in **[TorchSharp in Prima](eng/torchsharp/README.md)**.

## Project Structure

```text
Prima/
├── README.md, *.md               # Documentation (see the index in README.md)
├── LICENSE.md                    # MIT license
├── assets/                       # Logo, favicon, screenshots used by the docs
├── docs/design/                  # Historical design plans (export, GPU detection)
├── nuget.config                  # Package sources: TorchSharp from eng/packages, the rest from nuget.org
├── eng/                          # TorchSharp build (see eng/torchsharp/README.md)
│   ├── TorchSharp.props              # TorchSharp and libtorch versions, pinned Linux ARM64 wheel
│   ├── LinuxArm64Libtorch.targets    # Downloads and copies libtorch for linux-arm64 apps
│   ├── packages/                     # The committed TorchSharp package
│   └── torchsharp/                   # build.sh, upstream.sh and the README
├── third_party/
│   ├── TorchSharp/               #   TorchSharp 0.107.0 source + Prima's patches (MIT, own license)
│   └── libtorch-cpu/             #   Downloaded Linux ARM64 libtorch (git-ignored)
├── sample/                       # Sample training data
│   ├── Text/                     #   Plain-text books (one folder per collection)
│   ├── JSONL/                    #   JSONL records with metadata/features
│   └── Pdf/                      #   Source PDFs (not read by the trainers)
└── src/
    ├── Prima.sln                 # Solution file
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
    │   ├── TextDataLoader.cs         # *.txt loading and batching
    │   ├── StructuredDataLoader.cs   # *.jsonl loading (StructuredRecord)
    │   ├── ITokenizer.cs, TokenizerType.cs, TokenizerFactory.cs
    │   ├── ByteTokenizer.cs, CharacterTokenizer.cs, WordTokenizer.cs, BpeTokenizer.cs
    │   ├── DeviceManager.cs          # CUDA/Metal/CPU selection
    │   ├── GpuMonitor.cs             # nvidia-smi telemetry
    │   ├── SafetyMode.cs             # Safety modes and SafetySettings
    │   ├── ThermalThrottleController.cs, TrainingSafetyManager.cs,
    │   │   InferenceSafetyManager.cs, ThermalLogger.cs,
    │   │   TrainingCheckpoint*.cs     # Safety building blocks (see GPU_DETECTION.md)
    │   ├── DatasetHasher.cs, SeedUtilities.cs, RngUtilities.cs, TrainingRun*.cs
    │   └── Export/
    │       ├── GgufExporter.cs       # GGUF writer and Q8_0/Q4_0 quantization
    │       ├── GgufConstants.cs      # GGUF magic, version and type enums
    │       └── OnnxExporter.cs       # Standard ONNX model writer (opset 13-21) + metadata reader
    ├── Shared/                   # Code compiled into all three CLIs
    │   ├── CliArgs.cs                # Option parser, --help renderer, exit codes
    │   ├── PrimaCli.cs               # Shared options, hardware/safety blocks, error handling
    │   ├── ConsoleUi.cs              # Colors, quiet mode, stderr errors, live lines
    │   └── TrainingProgress.cs       # Progress line for training/fine-tuning
    ├── Prima.Training/           # CLI: train a new model
    ├── Prima.FineTuning/         # CLI: fine-tune an existing model
    ├── Prima.Inference/          # CLI: generate text
    ├── Prima.Desktop/            # Avalonia desktop app (see its README)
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
    TokenizerType = TokenizerType.Byte,   // or Character, Word, Bpe
};

using var model = new LanguageModel(config);
var data = new TextDataLoader("./training-data");   // top-level *.txt files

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

If the token is cancelled, `Train` returns after the current batch and the model can still be saved.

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

// Streaming with a callback; returns the full text
model.GenerateWithCallback("Once upon a time", token => Console.Write(token), maxLength: 500);
```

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
| `DisableThermalProtection`, `EcoMode`, `AllowMemoryOverflow`, `AllowLargeContext` | `bool` | `false` | Switches |
| `GcBetweenEpochs` | `bool` | `true` | Garbage-collect between epochs |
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
    public ITokenizer Tokenizer { get; }
    public bool IsInitialized { get; }
    public void Initialize();   // called automatically by Train

    // Training
    public void Train(TextDataLoader dataLoader, Action<string>? progressCallback = null,
                      CancellationToken cancellationToken = default, int progressIntervalMs = 1000);
    public void Train(StructuredDataLoader dataLoader, StructuredTrainingOptions options,
                      Action<string>? progressCallback = null,
                      CancellationToken cancellationToken = default, int progressIntervalMs = 1000);

    // Generation
    public string Generate(string prompt, int maxLength = 1024, float temperature = 1.0f);
    public IEnumerable<string> GenerateStreaming(string prompt, int maxLength = 1024, float temperature = 1.0f);
    public string GenerateWithCallback(string prompt, Action<string> onToken, int maxLength = 1024, float temperature = 1.0f);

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

Building vocabularies yourself: `CharacterTokenizer.FromText(text)`, `WordTokenizer.FromText(text, maxVocabularySize: 50000, minFrequency: 2)` + `SaveVocabulary(path)`, and `BpeTokenizer.Train(text, vocabSize: 8000)` + `Save(vocabPath, mergesPath)`. See [Tokenization](TOKENIZATION.md#tokenizers-in-prima).

### TextDataLoader and StructuredDataLoader

```csharp
public class TextDataLoader
{
    public TextDataLoader(string dataDirectory);
    public FileInfo[] GetTextFiles();   // top-level *.txt; throws if none
    public string LoadFile(string filePath);
    public IEnumerable<(FileInfo File, string Content)> EnumerateFiles();
    public IEnumerable<TrainingBatch> CreateTrainingBatches(string text, ITokenizer tokenizer, int contextSize, int batchSize);
    public IEnumerable<TrainingBatch> CreateStreamingTrainingBatches(string text, ITokenizer tokenizer, int contextSize, int batchSize, int overlap);
    public int GetSequenceCount(string text, ITokenizer tokenizer, int contextSize);
    public int GetSequenceCount(string text, ITokenizer tokenizer, int contextSize, int overlap);
}

public class StructuredDataLoader
{
    public StructuredDataLoader(string dataDirectory);   // *.jsonl
    public IEnumerable<StructuredRecord> EnumerateRecords(string? split = null);
    public int GetRecordCount(string? split = null);
    public string BuildTrainingText(StructuredRecord record, StructuredTrainingOptions options);
    // plus CreateTrainingBatchesForRecord(...) and GetSequenceCount(...)
}
```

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

### Export API

```csharp
public class GgufExporter
{
    public GgufExporter(TransformerModel model, ModelConfiguration config,
                        GgufConstants.GgmlType quantizationType = GgufConstants.GgmlType.F16,
                        ITokenizer? tokenizer = null);   // throws NotSupportedException for word tokenizers
    public void Export(string outputPath);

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

All automated coverage lives in `src/Test.Shared` as Touchstone descriptors and runs through three front ends:

```bash
dotnet run  --project src/Test.Automated -f net10.0   # console runner
dotnet test src/Test.Xunit                            # xUnit adapter
dotnet test src/Test.Nunit                            # NUnit adapter
```

The shared descriptors cover:

- core data loading, JSONL parsing, hashing, tokenizer factories and serializer edge cases;
- GPU/device safety, inference safety, training safety and thermal logging and the safety governor, policy and telemetry providers (fake telemetry and a fake clock; see [Hardware Safety](GPU_DETECTION.md#how-the-safety-governor-works));
- training, fine-tuning, metadata and model reload workflows;
- GGUF export with every implemented quantization (F32, F16, Q8_0, Q4_0), file-size ordering (F32 > F16 > Q8_0 > Q4_0), tensor names and shapes, and metadata;
- standard ONNX export (protobuf structure, opsets, metadata) and configuration round-trip; GGUF block sizes, alignment and required llama.cpp metadata;
- quantization accuracy bounds (Q8_0 ≤ 2%, Q4_0 ≤ 20% error) and forward-pass determinism;
- desktop repositories (models, datasets, conversion jobs, settings, training runs, thermal events) and desktop infrastructure helpers (notifications, shortcuts, debouncing, throttling, chart optimization).

## Design Documents

Historical, pre-implementation plans. They describe intended designs and are kept for context; the user guides describe current behavior.

| Document | Topic | Current guide |
|---|---|---|
| [docs/design/MODEL_EXPORT_PLAN.md](docs/design/MODEL_EXPORT_PLAN.md) | ONNX and GGUF export | [MODEL_EXPORT.md](MODEL_EXPORT.md) |
| [docs/design/GPU_DETECTION_PLAN.md](docs/design/GPU_DETECTION_PLAN.md) | GPU detection and CPU fallback | [GPU_DETECTION.md](GPU_DETECTION.md) |

The forward-looking plan is the [Roadmap](ROADMAP.md).

---

**Next:** [Model Concepts](REFERENCE.md) · **See also:** [Command-Line Reference](CLI.md) · [Desktop app](src/Prima.Desktop/README.md#building-from-source)
