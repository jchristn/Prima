# Prima

A from-scratch GPT-style transformer language model implementation in C# using TorchSharp. Prima provides a complete pipeline for training, fine-tuning, and running inference with multiple tokenization strategies (byte-level, character-level, word-level, and BPE).

## Table of Contents

- [Overview](#overview)
- [Features](#features)
- [Requirements](#requirements)
- [Project Structure](#project-structure)
- [Getting Started](#getting-started)
  - [Building the Project](#building-the-project)
  - [Quick Start with Test Console](#quick-start-with-test-console)
- [Usage](#usage)
  - [Training a Model](#training-a-model)
  - [Running Inference](#running-inference)
  - [Fine-Tuning](#fine-tuning)
  - [Exporting Models](#exporting-models)
  - [Interactive Test Console](#interactive-test-console)
- [Architecture](#architecture)
  - [Transformer Model](#transformer-model)
  - [Tokenizers](#tokenizers)
  - [Training Pipeline](#training-pipeline)
  - [Generation](#generation)
- [Configuration](#configuration)
- [GPU Safety](#gpu-safety)
- [API Reference](#api-reference)
- [How It Works Under the Hood](#how-it-works-under-the-hood)
- [License](#license)

## Overview

Prima is an educational and practical implementation of a GPT-style transformer language model. It demonstrates the core concepts of modern language models including:

- Multi-head self-attention
- Positional embeddings
- Layer normalization
- Feed-forward networks
- Autoregressive text generation

The project is written entirely in C# and uses [TorchSharp](https://github.com/dotnet/TorchSharp) as the underlying tensor computation library, providing GPU acceleration when available.

## Features

- **Complete Training Pipeline**: Train models from scratch on your own text data
- **Fine-Tuning Support**: Adapt pre-trained models to new domains
- **Streaming Generation**: Real-time token-by-token output during inference
- **Interactive Console**: Test and experiment with models interactively
- **Model Serialization**: Save and load trained models with metadata
- **Model Export**: Export to GGUF (llama.cpp compatible) and ONNX formats with quantization support
- **Configurable Architecture**: Adjust layers, heads, embedding dimensions, and more
- **Multiple Tokenization Strategies**: Byte-level, character-level, word-level, and BPE subword tokenization
- **GPU Acceleration**: Automatic CUDA detection with safe CPU fallback
- **Cross-Platform**: Works on Windows, Linux, and macOS with platform-specific optimizations

## Requirements

- .NET 9.0 SDK or later
- Windows, Linux, or macOS
- (Optional) CUDA-capable GPU for accelerated training

## Project Structure

```
Prima/
├── README.md                 # This file
├── LICENSE.md                # MIT license
├── .gitignore                # Git ignore rules
└── src/                      # Source code directory
    ├── Prima.sln             # Visual Studio solution file
    ├── Prima.Core/           # Core library with model implementation
    │   ├── LanguageModel.cs      # High-level API for training and inference
    │   ├── TransformerModel.cs   # Transformer architecture implementation
    │   ├── ModelConfiguration.cs # Model hyperparameters
    │   ├── ModelSerializer.cs    # Save/load functionality
    │   ├── DeviceManager.cs      # GPU/CPU detection and management
    │   ├── TextDataLoader.cs     # Training data loading and batching
    │   ├── ITokenizer.cs         # Tokenizer interface
    │   ├── TokenizerType.cs      # Tokenizer type enumeration
    │   ├── TokenizerFactory.cs   # Factory for creating tokenizers
    │   ├── ByteTokenizer.cs      # Byte-level tokenizer
    │   ├── CharacterTokenizer.cs # Character-level tokenizer
    │   ├── WordTokenizer.cs      # Word-level tokenizer
    │   ├── BpeTokenizer.cs       # BPE subword tokenizer
    │   └── Export/               # Model export functionality
    │       ├── GgufExporter.cs   # GGUF format export with quantization
    │       ├── GgufConstants.cs  # GGUF format constants and types
    │       └── OnnxExporter.cs   # ONNX format export
    ├── Prima.Training/       # Command-line training application
    │   └── Program.cs
    ├── Prima.Inference/      # Command-line inference application
    │   └── Program.cs
    ├── Prima.FineTuning/     # Command-line fine-tuning application
    │   └── Program.cs
    ├── Test/                 # Interactive test console
    │   └── Program.cs
    ├── Test.Shared/          # Touchstone shared test descriptors
    ├── Test.Automated/       # Touchstone console test runner
    ├── Test.Xunit/           # Touchstone xUnit adapter project
    └── Test.Nunit/           # Touchstone NUnit adapter project
```

Current automated test infrastructure uses `Test.Shared` as the central Touchstone descriptor library, with `Test.Automated` as the console runner and `Test.Xunit` / `Test.Nunit` as framework adapter projects.

## Getting Started

### Building the Project

```bash
# Clone the repository
git clone <repository-url>
cd Prima/src

# Build the entire solution
dotnet build

# Or build a specific project
dotnet build Prima.Core
dotnet build Test
```

### Quick Start with Test Console

The fastest way to get started is with the interactive test console:

```bash
# Run the test console (from src directory)
dotnet run --project Test

# Inside the console:
# 1. Generate sample training data
Command [? for help]: gendata
Output directory for training data: ./training-data

# 2. Train a model
Command [? for help]: train
Training data directory: ./training-data
Output model path [./models/PrimaGPT.bin]:

# 3. Send prompts to the model
Command [? for help]: prompt Once upon a time
```

## Usage

### Training a Model

#### Using the Training Application

```bash
dotnet run --project Prima.Training -- <model-name> <input-directory> <output-path> [options]

# Example (from src directory)
dotnet run --project Prima.Training -- MyGPT ./data ./models/mygpt.bin --epochs=20 --layers=6
```

#### JSONL / ND-JSON (Optional)

Prima can train from JSONL (ND-JSON) where each line is a JSON object with `text`
and optional `metadata`, `features`, and `annotations`. These fields are injected as
tag lines before the text, which allows conditioning the model later.

Example JSONL line:

```json
{"id":"doc-001","split":"train","text":"The river was quiet at dusk.","metadata":{"author":"Mark Twain"},"features":{"language":"en"}}
```

CLI example:

```bash
dotnet run --project Prima.Training -- MyGPT ./sample/JSONL ./models/mygpt.bin --jsonl --jsonl-features
```

Prompt conditioning example:

```text
<META:author=Mark Twain>
<FEAT:language=en>
Write a paragraph about a river town.
```

**Options:**
| Option | Description | Default |
|--------|-------------|---------|
| `--epochs=N` | Number of training epochs | 10 |
| `--context=N` | Context window size | 128 |
| `--embedding=N` | Embedding dimension | 128 |
| `--heads=N` | Number of attention heads | 4 |
| `--layers=N` | Number of transformer layers | 4 |
| `--ff-dim=N` | Feed-forward hidden dimension | 512 |
| `--batch=N` | Batch size | 32 |
| `--learning-rate=F` | Learning rate | 0.001 |
| `--dropout=F` | Dropout rate | 0.1 |
| `--tokenizer=TYPE` | Tokenizer type: byte, character, word, bpe | byte |
| `--vocab=PATH` | Vocabulary file path (for word/bpe) | - |
| `--merges=PATH` | Merges file path (for bpe) | - |
| `--charset=SET` | Character set: ascii, extended, or custom chars | - |
| `--device=TYPE` | Device: auto, cuda, cpu | auto |
| `--device-info` | Display hardware info and exit | - |

#### Using the API

```csharp
using Prima.Core;

// Configure the model
var config = new ModelConfiguration
{
    ModelName = "MyModel",
    Epochs = 10,
    NumberOfLayers = 4,
    NumberOfHeads = 4,
    EmbeddingDimension = 128,
    ContextSize = 128,
    TokenizerType = TokenizerType.Byte  // Default; also supports Character, Word, Bpe
};

// Create and train the model
using var model = new LanguageModel(config);
var dataLoader = new TextDataLoader("./training-data");

model.Train(dataLoader, message => Console.WriteLine(message));

// Save the model
model.Save("./models/mymodel.bin");
ModelSerializer.SaveMetadata(model, "./models/mymodel.json");
```

### Running Inference

#### Using the Inference Application

```bash
dotnet run --project Prima.Inference -- <model-path> <prompt> [options]

# Example (from src directory)
dotnet run --project Prima.Inference -- ./models/mygpt.bin "Once upon a time" --length=200
```

**Options:**
| Option | Description | Default |
|--------|-------------|---------|
| `--length=N` | Maximum tokens to generate | 100 |
| `--temperature=F` | Sampling temperature | 1.0 |
| `--device=TYPE` | Device: auto, cuda, cpu | auto |
| `--device-info` | Display hardware info and exit | - |

#### Using the API

```csharp
using Prima.Core;

// Load the model
var metadata = ModelSerializer.LoadMetadata("./models/mymodel.json");
using var model = ModelSerializer.CreateModelFromMetadata(metadata);
model.Load("./models/mymodel.bin");

// Generate text (non-streaming)
string result = model.Generate("Once upon a time", maxLength: 500, temperature: 0.8f);
Console.WriteLine(result);

// Generate text (streaming)
Console.Write("Once upon a time");
model.GenerateWithCallback("Once upon a time", token => Console.Write(token), maxLength: 500);
```

### Fine-Tuning

```bash
dotnet run --project Prima.FineTuning -- <model-path> <input-directory> <output-path> [options]

# Example (from src directory)
dotnet run --project Prima.FineTuning -- ./models/base.bin ./finetune-data ./models/finetuned.bin --epochs=5
```

**Options:**
| Option | Description | Default |
|--------|-------------|---------|
| `--epochs=N` | Number of fine-tuning epochs | 5 |
| `--learning-rate=F` | Learning rate (lower for fine-tuning) | 0.0001 |
| `--batch=N` | Batch size | 16 |
| `--device=TYPE` | Device: auto, cuda, cpu | auto |
| `--device-info` | Display hardware info and exit | - |

### Exporting Models

Prima supports exporting trained models to GGUF and ONNX formats for use with external inference engines.

#### GGUF Export (llama.cpp compatible)

GGUF is the format used by llama.cpp and compatible inference engines. Prima supports multiple quantization levels:

| Quantization | Description | Size Reduction |
|--------------|-------------|----------------|
| F32 | Full 32-bit float | 1x (baseline) |
| F16 | 16-bit float | ~2x smaller |
| Q8_0 | 8-bit quantization | ~4x smaller |
| Q4_0 | 4-bit quantization | ~8x smaller |

**Using the API:**

```csharp
using Prima.Core;
using Prima.Core.Export;

// Load or train a model
using var model = new LanguageModel(config);
model.Load("./models/mymodel.bin");

// Export to GGUF with different quantization levels
model.ExportToGguf("./exports/model-f16.gguf", GgufConstants.GgmlType.F16);
model.ExportToGguf("./exports/model-q8.gguf", GgufConstants.GgmlType.Q8_0);
model.ExportToGguf("./exports/model-q4.gguf", GgufConstants.GgmlType.Q4_0);
```

#### ONNX Export

Export models for use with ONNX Runtime and other ONNX-compatible inference engines:

```csharp
// Export to ONNX format
model.ExportToOnnx("./exports/model.onnx");

// With specific opset version
model.ExportToOnnx("./exports/model.onnx", opsetVersion: 14);
```

#### Running Automated Tests

Automated coverage lives in `Test.Shared` and runs through the Touchstone runners:

```bash
# From src directory
dotnet run --project Test.Automated
dotnet test Test.Xunit
dotnet test Test.Nunit
```

The shared descriptors include:
- Core data loading, JSONL parsing, hashing, tokenizer factories, and serializer edge cases
- GPU/device safety, inference safety, training safety, and thermal logging
- Training, fine-tuning, metadata, and model reload workflows
- GGUF export with all quantization types (F32, F16, Q8_0, Q4_0)
- File size ordering validation (F32 > F16 > Q8 > Q4)
- Tensor name and shape validation
- Metadata correctness
- ONNX export and configuration round-trip
- Quantization accuracy bounds (Q8: <2% error, Q4: <15% error)
- Forward pass determinism
- Desktop repositories for models, datasets, conversion jobs, settings, training runs, and thermal events
- Desktop infrastructure helpers for notifications, shortcuts, debouncing, throttling, and chart optimization

### Interactive Test Console

The test console provides a REPL-style interface for experimenting with models:

```bash
# From the src directory
dotnet run --project Test
```

**Available Commands:**

| Command | Description |
|---------|-------------|
| `?` | Show help menu |
| `q` | Quit (also CTRL-C) |
| `cls` | Clear screen |
| `debug` | Toggle debug mode |
| `config` | Show model configuration |
| `config <key>=<value>` | Set configuration value |
| `status` | Show model status |
| `train` | Train a new model |
| `finetune` | Fine-tune loaded model |
| `load` | Load a saved model |
| `save` | Save current model |
| `reset` | Reset/dispose model |
| `prompt` | Enter prompt interactively |
| `prompt <text>` | Send prompt directly (streaming) |
| `generate` | Generate with options |
| `gendata` | Generate sample training data |
| `genfinetune` | Generate sample fine-tuning data |
| `tokenize` | Test tokenization |
| `vocab` | Show vocabulary info |
| `device` | Select device (CPU/GPU) |
| `deviceinfo` | Show hardware information |

**Configuration Keys:**
- `name` - Model name
- `epochs` - Training epochs
- `context` - Context window size
- `embedding` - Embedding dimension
- `heads` - Number of attention heads
- `layers` - Number of transformer layers
- `ff-dim` - Feed-forward dimension
- `batch` - Batch size
- `learning-rate` - Learning rate
- `dropout` - Dropout rate
- `tokenizer` - Tokenizer type (byte, character, word, bpe)
- `device` - Device preference (auto, cuda, cpu)

## Architecture

### Transformer Model

Prima implements a decoder-only transformer architecture similar to GPT. The model consists of:

```
Input Tokens
     │
     ▼
┌─────────────────┐
│ Token Embedding │ (vocabulary_size × embedding_dim)
└────────┬────────┘
         │
         ▼
┌──────────────────────┐
│ Position Embedding   │ (context_size × embedding_dim)
└──────────┬───────────┘
           │
           ▼
      ┌─────────┐
      │ Dropout │
      └────┬────┘
           │
           ▼
┌─────────────────────────────────┐
│     Transformer Block × N       │
│  ┌───────────────────────────┐  │
│  │      Layer Norm           │  │
│  └─────────────┬─────────────┘  │
│                │                │
│                ▼                │
│  ┌───────────────────────────┐  │
│  │  Multi-Head Attention     │  │
│  │  (Causal Masked)          │  │
│  └─────────────┬─────────────┘  │
│                │                │
│         ┌──────┴──────┐         │
│         │  Residual   │         │
│         └──────┬──────┘         │
│                │                │
│                ▼                │
│  ┌───────────────────────────┐  │
│  │      Layer Norm           │  │
│  └─────────────┬─────────────┘  │
│                │                │
│                ▼                │
│  ┌───────────────────────────┐  │
│  │    Feed-Forward Network   │  │
│  │    (Linear → GELU →       │  │
│  │     Dropout → Linear)     │  │
│  └─────────────┬─────────────┘  │
│                │                │
│         ┌──────┴──────┐         │
│         │  Residual   │         │
│         └──────┬──────┘         │
└────────────────┼────────────────┘
                 │
                 ▼
        ┌────────────────┐
        │   Layer Norm   │
        └───────┬────────┘
                │
                ▼
        ┌────────────────┐
        │ Output Linear  │ (embedding_dim × vocabulary_size)
        └───────┬────────┘
                │
                ▼
            Logits
```

#### Multi-Head Attention

The attention mechanism allows each position in the sequence to attend to all previous positions (causal masking prevents attending to future tokens):

```
Attention(Q, K, V) = softmax(QK^T / √d_k) × V
```

Where:
- Q (Query), K (Key), V (Value) are linear projections of the input
- d_k is the dimension of each attention head
- The softmax is masked to prevent attending to future positions

Multiple attention heads allow the model to attend to different aspects of the input simultaneously.

#### Feed-Forward Network

Each transformer block contains a position-wise feed-forward network:

```
FFN(x) = Linear(GELU(Linear(x)))
```

The hidden dimension is typically 4× the embedding dimension.

### Tokenizers

Prima supports multiple tokenization strategies through the `ITokenizer` interface. Select a tokenizer via `ModelConfiguration.TokenizerType`.

#### Byte Tokenizer (Default)

Maps each UTF-8 byte (0-255) to a token. No vocabulary training required.

| Token ID | Meaning |
|----------|---------|
| 0 | PAD (padding) |
| 1 | BOS (beginning of sequence) |
| 2 | EOS (end of sequence) |
| 3-258 | Byte values 0-255 |

**Vocabulary size**: 259 tokens

**Pros**: Handles any text, no OOV tokens, works with any language
**Cons**: Multi-byte characters (e.g., emoji, CJK) become multiple tokens

#### Character Tokenizer

Maps each Unicode grapheme to a token. Vocabulary is built from training data or a predefined set.

| Token ID | Meaning |
|----------|---------|
| 0 | PAD (padding) |
| 1 | BOS (beginning of sequence) |
| 2 | EOS (end of sequence) |
| 3 | UNK (unknown character) |
| 4+ | Characters from vocabulary |

**Vocabulary size**: 4 + number of unique characters

**Options**:
- `--charset=ascii` - ASCII printable characters (95 chars)
- `--charset=extended` - Extended ASCII (256 chars)
- `--charset=<chars>` - Custom character set

**Pros**: One token per visual character, handles emoji correctly
**Cons**: Out-of-vocabulary characters become UNK

#### Word Tokenizer

Maps each word to a token. Requires a vocabulary file.

| Token ID | Meaning |
|----------|---------|
| 0 | PAD (padding) |
| 1 | BOS (beginning of sequence) |
| 2 | EOS (end of sequence) |
| 3 | UNK (unknown word) |
| 4+ | Words from vocabulary |

**Vocabulary size**: 4 + vocabulary file word count

**Required**: `--vocab=<path>` to vocabulary file (one word per line)

**Pros**: Semantic tokens, compact sequences
**Cons**: Large vocabulary, OOV words become UNK

#### BPE Tokenizer

Byte Pair Encoding for subword tokenization. Balances vocabulary size with coverage.

| Token ID | Meaning |
|----------|---------|
| 0 | PAD (padding) |
| 1 | BOS (beginning of sequence) |
| 2 | EOS (end of sequence) |
| 3 | UNK (unknown token) |
| 4+ | Subword tokens |

**Vocabulary size**: Configurable (typically 8,000-50,000)

**Required**: `--vocab=<path>` and `--merges=<path>` files

**Pros**: Good balance of vocabulary size and coverage, handles rare words
**Cons**: Requires training or pre-trained vocabulary/merges files

### Training Pipeline

1. **Data Loading**: Text files are loaded from a directory and processed sequentially
2. **Tokenization**: Text is converted to tokens using the configured tokenizer
3. **Batching**: Tokens are split into overlapping sequences of `context_size`
4. **Forward Pass**: Input sequences are fed through the transformer
5. **Loss Calculation**: Cross-entropy loss between predictions and targets
6. **Backpropagation**: Gradients are computed via automatic differentiation
7. **Optimization**: AdamW optimizer updates model weights

**Loss Function:**

The model uses cross-entropy loss, which measures how well the predicted probability distribution matches the actual next token:

```
Loss = -Σ log(P(correct_token))
```

A random model would have loss ≈ ln(vocabulary_size). As training progresses, loss should decrease.

### Generation

Text generation uses autoregressive sampling:

1. Encode the prompt into tokens
2. Feed tokens through the model to get logits for next token
3. Apply temperature scaling: `logits = logits / temperature`
4. Convert logits to probabilities via softmax
5. Sample from the probability distribution
6. Append the new token and repeat

**Temperature:**
- `temperature = 1.0`: Sample from the unmodified distribution
- `temperature < 1.0`: More deterministic (peaks become sharper)
- `temperature > 1.0`: More random (distribution flattens)

## Configuration

### ModelConfiguration Properties

| Property | Type | Default | Description |
|----------|------|---------|-------------|
| `ModelName` | string | "PrimaGPT" | Name identifier for the model |
| `VocabularySize` | int | - | Set automatically by tokenizer |
| `EmbeddingDimension` | int | 128 | Size of token embeddings |
| `NumberOfHeads` | int | 4 | Attention heads per layer |
| `NumberOfLayers` | int | 4 | Number of transformer blocks |
| `FeedForwardDimension` | int | 512 | Hidden size in FFN |
| `ContextSize` | int | 128 | Maximum sequence length |
| `DropoutRate` | float | 0.1 | Dropout probability |
| `LearningRate` | float | 0.001 | AdamW learning rate |
| `BatchSize` | int | 32 | Training batch size |
| `Epochs` | int | 10 | Number of training epochs |
| `TokenizerType` | TokenizerType | Byte | Tokenization strategy |
| `TokenizerVocabularyPath` | string? | null | Path to vocabulary file (Word/BPE) |
| `TokenizerMergesPath` | string? | null | Path to merges file (BPE only) |
| `CharacterSet` | string? | null | Character set for Character tokenizer |
| `DevicePreference` | DevicePreference | Auto | Device selection: Auto, Cuda, Cpu |
| `MinimumGpuMemoryMb` | int | 512 | Minimum GPU memory required (MB) |

### Scaling Guidelines

For larger models, consider these relationships:
- `EmbeddingDimension` should be divisible by `NumberOfHeads`
- `FeedForwardDimension` is typically 4× `EmbeddingDimension`
- More layers = deeper understanding but slower training
- Larger context = more memory but better long-range dependencies

## GPU Safety

Prima includes comprehensive GPU safety features to protect hardware during training, fine-tuning, and inference operations.

### Temperature Monitoring

Real-time GPU temperature monitoring with configurable thresholds:

| Threshold | Default | Behavior |
|-----------|---------|----------|
| Warning | 75°C | Log warnings |
| Throttle | 80°C | Reduce batch size, insert delays |
| Critical | 85°C | Pause until cooled |
| Shutdown | 90°C | Save checkpoint and abort |

**CLI flags:** `--gpu-warning-temp`, `--gpu-throttle-temp`, `--gpu-critical-temp`, `--gpu-shutdown-temp`, `--disable-thermal-protection`

### Automatic Throttling

When temperatures rise, Prima automatically:
- Reduces effective batch size via gradient accumulation
- Inserts configurable delays between batches (`--throttle-delay-ms`)
- Pauses between epochs for cooldown (`--epoch-cooldown-seconds`)

### Memory Protection

- Validates batch size against available GPU memory before training
- Warns when estimated VRAM usage exceeds 80%, errors above 95%
- Tracks VRAM utilization and logs usage per epoch
- Context length validation (warns for >512, requires `--allow-large-context` for >1024)

### Power Management

- Monitors and logs power draw per epoch
- `--power-limit-watts` to cap consumption
- `--eco-mode` limits GPU to 70% power target (useful for overnight training)

### Progress Persistence

- Time-based checkpointing (`--checkpoint-interval-minutes`, default: 15)
- Automatic checkpoints on thermal events (throttle, critical, shutdown)
- Checkpoint metadata includes thermal history (peak temperature, throttle counts, power stats)
- Resume with thermal history display and parameter suggestions

### Safety Modes

Pre-configured profiles via `--safety-mode`:

| Mode | Warning | Throttle | Critical | Shutdown | Use Case |
|------|---------|----------|----------|----------|----------|
| Conservative | 70°C | 75°C | 80°C | 85°C | Consumer GPUs |
| Balanced | 75°C | 80°C | 85°C | 90°C | Default |
| Performance | 80°C | 85°C | 88°C | 92°C | Datacenter GPUs |
| Unrestricted | - | - | - | - | Requires `--i-accept-the-risk` |

### Inference Safeguards

- Generation rate limiting (`--max-tokens-per-second`)
- Generation timeout (`--generation-timeout-seconds`, default: 300)
- Thermal checks during streaming generation
- Separate batch size for inference (`--inference-batch`)

### Cross-Platform Support

GPU monitoring works identically on Windows and Linux via `nvidia-smi`. macOS runs in CPU-only mode (no thermal risk). AMD GPU support via `rocm-smi` is planned.

## API Reference

### LanguageModel

```csharp
public class LanguageModel : IDisposable
{
    // Constructors
    public LanguageModel(ModelConfiguration configuration);
    public LanguageModel(ModelConfiguration configuration, ITokenizer tokenizer);

    // Properties
    public ModelConfiguration Configuration { get; }
    public ITokenizer Tokenizer { get; }
    public bool IsInitialized { get; }

    // Training
    public void Train(TextDataLoader dataLoader, Action<string>? progressCallback = null);

    // Generation (non-streaming)
    public string Generate(string prompt, int maxLength = 1024, float temperature = 1.0f);

    // Generation (streaming)
    public IEnumerable<string> GenerateStreaming(string prompt, int maxLength = 1024, float temperature = 1.0f);
    public string GenerateWithCallback(string prompt, Action<string> onToken, int maxLength = 1024, float temperature = 1.0f);

    // Persistence
    public void Save(string filePath);
    public void Load(string filePath);

    // Export
    public void ExportToGguf(string outputPath, GgufConstants.GgmlType quantization = GgufConstants.GgmlType.F16);
    public void ExportToOnnx(string outputPath, int opsetVersion = 14);
    public TransformerModel GetTransformerModel();
}
```

### ModelSerializer

```csharp
public static class ModelSerializer
{
    public static void SaveMetadata(LanguageModel model, string filePath);
    public static ModelMetadata LoadMetadata(string filePath);
    public static LanguageModel CreateModelFromMetadata(ModelMetadata metadata);
}
```

### TokenizerFactory

```csharp
public static class TokenizerFactory
{
    public static ITokenizer Create(ModelConfiguration config);
    public static ITokenizer Create(ModelMetadata metadata);
    public static TokenizerData CreateData(ITokenizer tokenizer);
}
```

### TextDataLoader

```csharp
public class TextDataLoader
{
    public TextDataLoader(string directory);
    public FileInfo[] GetTextFiles();
    public string LoadFile(string filePath);
    public IEnumerable<(FileInfo File, string Content)> EnumerateFiles();
    public int GetSequenceCount(string text, ITokenizer tokenizer, int contextSize);
    public IEnumerable<TrainingBatch> CreateTrainingBatches(string text, ITokenizer tokenizer, int contextSize, int batchSize);
}
```

### GgufExporter

```csharp
public class GgufExporter
{
    public GgufExporter(TransformerModel model, ModelConfiguration config, GgufConstants.GgmlType quantizationType = GgufConstants.GgmlType.F16);
    public void Export(string outputPath);

    // Static quantization utilities
    public static byte[] QuantizeQ8_0(float[] data);
    public static float[] DequantizeQ8_0(byte[] data, int originalLength);
    public static byte[] QuantizeQ4_0(float[] data);
    public static float[] DequantizeQ4_0(byte[] data, int originalLength);
    public static string ConvertTensorName(string torchName);
}
```

### OnnxExporter

```csharp
public class OnnxExporter
{
    public OnnxExporter(TransformerModel model, ModelConfiguration config);
    public void Export(string outputPath, int opsetVersion = 14);
    public void ExportParameters(string outputPath);
    public Dictionary<string, ParameterData> ExtractParameters();

    public static bool ValidateExport(string filePath);
    public static ModelConfiguration? ReadConfiguration(string filePath);
}
```

### GgufConstants

```csharp
public static class GgufConstants
{
    public const uint Magic = 0x46554747;  // "GGUF"
    public const uint Version = 3;

    public enum GgmlType : uint
    {
        F32 = 0,
        F16 = 1,
        Q4_0 = 2,
        Q8_0 = 8,
        // ... additional types
    }

    public static float GetBytesPerElement(GgmlType type);
    public static int GetBlockSize(GgmlType type);
}
```

## How It Works Under the Hood

### 1. Text to Tokens

The tokenizer converts text into a sequence of token IDs. The exact tokenization depends on the configured tokenizer:

**Byte tokenizer (default):**
```
"Hello" → [72, 101, 108, 108, 111] (UTF-8 bytes)
        → [75, 104, 111, 111, 114] (with offset +3 for special tokens)
```

**Character tokenizer:**
```
"Hello" → ['H', 'e', 'l', 'l', 'o'] (characters)
        → [4, 5, 6, 6, 7] (vocabulary indices + 4 special tokens)
```

**Word tokenizer:**
```
"Hello world" → ["Hello", "world"] (words)
             → [4, 5] (vocabulary indices)
```

**BPE tokenizer:**
```
"Hello" → ["Hel", "lo"] (subword tokens)
        → [4, 5] (merge-based vocabulary indices)
```

### 2. Embedding Lookup

Each token ID indexes into an embedding matrix to get a dense vector representation:

```
Token 75 → [0.12, -0.34, 0.56, ...] (128-dimensional vector)
```

Position embeddings are added to give the model information about token order:

```
Final Embedding = Token Embedding + Position Embedding
```

### 3. Attention Mechanism

For each position, the model computes:
1. **Query**: "What am I looking for?"
2. **Key**: "What do I contain?"
3. **Value**: "What information do I provide?"

Attention scores determine how much each position attends to every other position:

```
Position 4 might attend strongly to positions 0, 2 (high scores)
and weakly to positions 1, 3 (low scores)
```

The causal mask ensures position 4 cannot see positions 5, 6, etc.

### 4. Layer Processing

Each transformer layer refines the representations:
- **Attention**: Gathers information from other positions
- **FFN**: Processes each position independently
- **Residual connections**: Help gradient flow during training
- **Layer norm**: Stabilizes training

### 5. Output Projection

The final layer norm output is projected to the vocabulary size:

```
[embedding_dim vector] → Linear → [vocabulary_size logits]
```

### 6. Sampling

Logits are converted to probabilities and sampled:

```
logits = [2.1, -0.5, 1.3, ...]
probs = softmax(logits / temperature)
next_token = sample(probs)  # e.g., token 42
```

### 7. Decoding

The sampled token is converted back to text using the tokenizer's vocabulary:

```
Byte tokenizer:    Token 114 → Byte 111 → 'o'
Character tokenizer: Token 7 → Character 'o'
Word tokenizer:    Token 42 → Word "world"
BPE tokenizer:     Token 15 → Subword "ing"
```

### Training: Backpropagation

During training:
1. **Forward pass**: Compute predictions for all positions
2. **Loss**: Compare predictions to actual next tokens
3. **Backward pass**: Compute gradients via chain rule
4. **Update**: AdamW adjusts weights to reduce loss

The model learns to predict the next token given all previous tokens, which teaches it patterns in language.

## Performance Tips

1. **GPU Acceleration**: Prima automatically detects CUDA GPUs. Use `--device-info` to verify:
   ```bash
   dotnet run --project Prima.Training -- --device-info
   ```
2. **Force CPU**: Use `--device=cpu` if GPU causes issues or for testing
3. **Batch Size**: Larger batches = faster training but more memory
4. **Context Size**: Smaller context = less memory, faster training
5. **Gradient Accumulation**: Simulate larger batches on limited memory
6. **Learning Rate**: Start with 0.001, reduce if training is unstable

## Troubleshooting

**High Loss After Training:**
- Need more training data
- Try more epochs
- Increase model size (layers, embedding dimension)

**Repetitive Output:**
- Lower the temperature (try 0.7-0.9)
- Train on more diverse data
- Increase context size

**Out of Memory:**
- Reduce batch size
- Reduce context size
- Reduce model size

**Slow Training:**
- Check if GPU is being used with `--device-info`
- Reduce context size
- Use smaller model for experimentation

**GPU Not Detected:**
- Run `--device-info` to check CUDA availability
- Verify NVIDIA drivers are installed
- On Windows: Ensure TorchSharp-cuda-windows package is restored
- On Linux: Ensure TorchSharp-cuda-linux package is restored
- Try `--device=cuda` to force GPU (will show error if unavailable)

**GPU Out of Memory:**
- Reduce batch size with `--batch=16` or smaller
- Reduce context size with `--context=64`
- Use `--device=cpu` as fallback

## License

This project is licensed under the MIT License. See [LICENSE.md](LICENSE.md) for details.
