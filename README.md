# Prima

A from-scratch GPT-style transformer language model implementation in C# using TorchSharp. Prima provides a complete pipeline for training, fine-tuning, and running inference on character-level language models.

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
  - [Interactive Test Console](#interactive-test-console)
- [Architecture](#architecture)
  - [Transformer Model](#transformer-model)
  - [Tokenizer](#tokenizer)
  - [Training Pipeline](#training-pipeline)
  - [Generation](#generation)
- [Configuration](#configuration)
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
- **Configurable Architecture**: Adjust layers, heads, embedding dimensions, and more
- **Byte-Level Tokenization**: Simple but effective character-level tokenization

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
    │   ├── TextDataLoader.cs     # Training data loading and batching
    │   └── Tokenizer.cs          # Byte-level tokenizer
    ├── Prima.Training/       # Command-line training application
    │   └── Program.cs
    ├── Prima.Inference/      # Command-line inference application
    │   └── Program.cs
    ├── Prima.FineTuning/     # Command-line fine-tuning application
    │   └── Program.cs
    ├── Test/                 # Interactive test console
    │   └── Program.cs
    └── Test.Automated/       # Automated tests
```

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
    ContextSize = 128
};

// Create and train the model
using var model = new LanguageModel(config);
var dataLoader = new TextDataLoader("./training-data");
string text = dataLoader.LoadAllText();

model.Train(dataLoader, text, message => Console.WriteLine(message));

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

### Tokenizer

Prima uses a byte-level tokenizer that maps each byte (0-255) to a token index. This approach:

- Handles any text without unknown tokens
- Requires no vocabulary training
- Works with any language or binary data

**Token Layout:**
| Token ID | Meaning |
|----------|---------|
| 0 | PAD (padding) |
| 1 | BOS (beginning of sequence) |
| 2 | EOS (end of sequence) |
| 3-258 | Byte values 0-255 |

Total vocabulary size: 259 tokens

### Training Pipeline

1. **Data Loading**: Text files are loaded from a directory and concatenated
2. **Tokenization**: Text is converted to byte-level tokens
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

A random model would have loss ≈ ln(259) ≈ 5.56. As training progresses, loss should decrease.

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
| `VocabularySize` | int | 259 | Set automatically by tokenizer |
| `EmbeddingDimension` | int | 128 | Size of token embeddings |
| `NumberOfHeads` | int | 4 | Attention heads per layer |
| `NumberOfLayers` | int | 4 | Number of transformer blocks |
| `FeedForwardDimension` | int | 512 | Hidden size in FFN |
| `ContextSize` | int | 128 | Maximum sequence length |
| `DropoutRate` | float | 0.1 | Dropout probability |
| `LearningRate` | float | 0.001 | AdamW learning rate |
| `BatchSize` | int | 32 | Training batch size |
| `Epochs` | int | 10 | Number of training epochs |

### Scaling Guidelines

For larger models, consider these relationships:
- `EmbeddingDimension` should be divisible by `NumberOfHeads`
- `FeedForwardDimension` is typically 4× `EmbeddingDimension`
- More layers = deeper understanding but slower training
- Larger context = more memory but better long-range dependencies

## API Reference

### LanguageModel

```csharp
public class LanguageModel : IDisposable
{
    // Constructor
    public LanguageModel(ModelConfiguration configuration);

    // Properties
    public ModelConfiguration Configuration { get; }
    public Tokenizer Tokenizer { get; }
    public bool IsInitialized { get; }

    // Training
    public void Train(TextDataLoader dataLoader, string text, Action<string>? progressCallback = null);

    // Generation (non-streaming)
    public string Generate(string prompt, int maxLength = 1024, float temperature = 1.0f);

    // Generation (streaming)
    public IEnumerable<string> GenerateStreaming(string prompt, int maxLength = 1024, float temperature = 1.0f);
    public string GenerateWithCallback(string prompt, Action<string> onToken, int maxLength = 1024, float temperature = 1.0f);

    // Persistence
    public void Save(string filePath);
    public void Load(string filePath);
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

### TextDataLoader

```csharp
public class TextDataLoader
{
    public TextDataLoader(string directory);
    public string LoadAllText();
    public int GetSequenceCount(string text, Tokenizer tokenizer, int contextSize);
    public IEnumerable<TrainingBatch> CreateTrainingBatches(string text, Tokenizer tokenizer, int contextSize, int batchSize);
}
```

## How It Works Under the Hood

### 1. Text to Tokens

When you provide text like "Hello", the tokenizer converts each character to its UTF-8 byte representation, then adds an offset to avoid special tokens:

```
"Hello" → [72, 101, 108, 108, 111] (UTF-8 bytes)
        → [75, 104, 111, 111, 114] (with offset +3)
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

The final layer norm output is projected to vocabulary size:

```
[128-dim vector] → Linear → [259-dim logits]
```

### 6. Sampling

Logits are converted to probabilities and sampled:

```
logits = [2.1, -0.5, 1.3, ...]
probs = softmax(logits / temperature)
next_token = sample(probs)  # e.g., token 42
```

### 7. Decoding

The sampled token is converted back to text:

```
Token 114 → Byte 111 → 'o'
```

### Training: Backpropagation

During training:
1. **Forward pass**: Compute predictions for all positions
2. **Loss**: Compare predictions to actual next tokens
3. **Backward pass**: Compute gradients via chain rule
4. **Update**: AdamW adjusts weights to reduce loss

The model learns to predict the next token given all previous tokens, which teaches it patterns in language.

## Performance Tips

1. **GPU Acceleration**: Install CUDA-enabled TorchSharp packages for faster training
2. **Batch Size**: Larger batches = faster training but more memory
3. **Context Size**: Smaller context = less memory, faster training
4. **Gradient Accumulation**: Simulate larger batches on limited memory
5. **Learning Rate**: Start with 0.001, reduce if training is unstable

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
- Ensure GPU is being used
- Reduce context size
- Use smaller model for experimentation

## License

This project is licensed under the MIT License. See [LICENSE.md](LICENSE.md) for details.
