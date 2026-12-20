# Fine-Tuning Guide

**What this covers:** what fine-tuning is, when to use it instead of training from scratch, how Prima's fine-tuning works step by step, how to pick settings, and how to avoid "catastrophic forgetting".
**Who it's for:** anyone with a trained model who wants to adapt it to a style, domain or task. To run it straight away, see [`Prima.FineTuning`](CLI.md#primafinetuning) or the desktop **Fine-Tuning** screen ([guide](src/Prima.Desktop/README.md#fine-tuning)).

---

## Contents

1. [What Is Fine-Tuning?](#what-is-fine-tuning)
2. [Training vs Fine-Tuning](#training-vs-fine-tuning)
3. [When to Use Fine-Tuning](#when-to-use-fine-tuning)
4. [The Fine-Tuning Process](#the-fine-tuning-process)
5. [Key Differences in Parameters](#key-differences-in-parameters)
6. [Step-by-Step Walkthrough](#step-by-step-walkthrough)
7. [What Changes During Fine-Tuning](#what-changes-during-fine-tuning)
8. [Catastrophic Forgetting](#catastrophic-forgetting)
9. [Best Practices](#best-practices)
10. [Concrete Example](#concrete-example)
11. [Running Fine-Tuning](#running-fine-tuning)

---

## What Is Fine-Tuning?

Fine-tuning takes a **pre-trained model** (one that already learned general patterns) and further trains it on **specialized data** to adapt it for a specific domain or task.

### Analogy

Think of it like this:
- **Training from scratch**: Teaching someone English from birth
- **Fine-tuning**: Teaching an English speaker medical terminology

The person already knows grammar, vocabulary, and how sentences work. You're just adding specialized knowledge on top.

---

## Training vs Fine-Tuning

| Aspect | Training | Fine-Tuning |
|--------|----------|-------------|
| Starting point | Random weights | Pre-trained weights |
| Default learning rate | 0.001 | 0.0001 (10× smaller) |
| Default epochs | 10 | 5 |
| Default batch size | 32 | 16 |
| Data required | Large amount | Small amount |
| Time required | Long | Shorter |
| Goal | Learn everything | Adapt existing knowledge |

### Why Different Parameters?

**Lower learning rate (0.0001 vs 0.001):**
- Pre-trained weights are already "good" - we don't want to destroy them
- Small adjustments preserve general knowledge while adding specialization
- Large learning rate would cause "catastrophic forgetting"

**Fewer epochs (5 vs 10):**
- Model already knows the basics
- Over-training on small specialized data causes overfitting
- Less data needs fewer passes

**Smaller batch size (16 vs 32):**
- Fine-tuning datasets are usually smaller
- More frequent weight updates = more learning signal from limited data
- Reduces memory usage

---

## When to Use Fine-Tuning

### Good Use Cases

1. **Domain adaptation**: Make a general model understand medical, legal, or technical text
2. **Style transfer**: Adapt the model to write in a specific author's style
3. **Task specialization**: Improve performance on a specific type of content
4. **Limited data**: When you only have a small dataset for your domain

### When NOT to Fine-Tune

1. **Completely different task**: Fine-tuning won't help if the base model is fundamentally wrong
2. **Very large dataset**: Might be better to train from scratch or continue pre-training
3. **Base model is poor quality**: Can't fix a bad foundation

---

## The Fine-Tuning Process

### Overview

```text
┌─────────────────┐
│  Pre-trained    │
│  Model (.bin)   │
└────────┬────────┘
         │
         ▼
┌─────────────────┐
│  Load weights   │
│  into memory    │
└────────┬────────┘
         │
         ▼
┌─────────────────┐     ┌─────────────────┐
│  Load fine-     │ ◄── │  Specialized    │
│  tuning data    │     │  text files     │
└────────┬────────┘     └─────────────────┘
         │
         ▼
┌─────────────────┐
│  Continue       │
│  training loop  │
│  (same as       │
│   regular       │
│   training)     │
└────────┬────────┘
         │
         ▼
┌─────────────────┐
│  Fine-tuned     │
│  Model (.bin)   │
└─────────────────┘
```

### Key Insight

**Fine-tuning uses the exact same training loop as regular training.** The only differences are:

1. Weights start from pre-trained values instead of random
2. Different hyperparameters (lower LR, fewer epochs, smaller batch)
3. Specialized data instead of general data

---

## Key Differences in Parameters

### Default Fine-Tuning Configuration

```csharp
// Prima.FineTuning/Program.cs: defaults when the option is not given
int epochs = args.GetInt("--epochs", 1) ?? 5;                              // vs 10 for training
float learningRate = args.GetFloat("--learning-rate", 0, exclusiveMin: true) ?? 0.0001f;  // vs 0.001
int batchSize = args.GetInt("--batch", 1) ?? 16;                           // vs 32 for training
```

### Why These Values?

| Parameter | Training | Fine-Tuning | Reason |
|-----------|----------|-------------|--------|
| Learning rate | 0.001 | 0.0001 | Preserve existing knowledge |
| Epochs | 10 | 5 | Prevent overfitting on small data |
| Batch size | 32 | 16 | More updates per epoch |

### The Learning Rate Effect

Shown as a plain gradient step (`weight - learning rate × gradient`). Prima actually uses AdamW, whose steps are roughly the learning rate in size whatever the gradient, but the 10× difference works the same way.

```text
Learning Rate = 0.001 (training):
  Before: weights = [0.5, -0.3, 0.8, ...]
  Gradient: [0.1, -0.2, 0.05, ...]
  After:  weights = [0.4999, -0.2998, 0.79995, ...]
  Change: Large jumps, fast learning, potential instability

Learning Rate = 0.0001 (fine-tuning):
  Before: weights = [0.5, -0.3, 0.8, ...]
  Gradient: [0.1, -0.2, 0.05, ...]
  After:  weights = [0.49999, -0.29998, 0.799995, ...]
  Change: Tiny nudges, preserve knowledge, stable
```

---

## Step-by-Step Walkthrough

### Step 1: Load Metadata

**Code**: `Prima.FineTuning/Program.cs`

```csharp
string metadataPath = PrimaCli.RequireModelFiles(modelPath, "model-path");   // <model>.json beside <model>.bin
ModelMetadata metadata = ModelSerializer.LoadMetadata(metadataPath);
```

The metadata file contains (abridged; the full `Configuration` also holds tokenizer, device and safety settings):
```json
{
  "Configuration": {
    "ModelName": "PrimaGPT",
    "VocabularySize": 259,
    "EmbeddingDimension": 128,
    "NumberOfHeads": 4,
    "NumberOfLayers": 4,
    "FeedForwardDimension": 512,
    "ContextSize": 128,
    "DropoutRate": 0.1,
    "Epochs": 10,
    "LearningRate": 0.001,
    "BatchSize": 32,
    "TokenizerType": 0
  },
  "Version": "1.1",
  "Architecture": "Transformer",
  "TokenizerType": 0,
  "Tokenizer": { "Characters": null, "Vocabulary": null, "Merges": null, "MergePairs": null, "CharacterList": null }
}
```

If the `.json` file is missing, `Prima.FineTuning` stops with exit code 3.

**Why load metadata?**
- Must create a model with the exact same architecture as the saved weights
- Can't load 4-layer weights into a 6-layer model

### Step 2: Override Training Parameters

**Code**: `Prima.FineTuning/Program.cs`

```csharp
ModelConfiguration configuration = metadata.Configuration;
configuration.Epochs = epochs;              // 5
configuration.LearningRate = learningRate;  // 0.0001
configuration.BatchSize = batchSize;        // 16
```

The architecture and tokenizer stay the same, but training behavior changes. Streaming settings and the device also come from the command line, and safety switches such as `--eco-mode` start from their defaults rather than being inherited from the base model.

### Step 3: Create Model from Metadata

**Code**: `Prima.FineTuning/Program.cs`

```csharp
using LanguageModel model = ModelSerializer.CreateModelFromMetadata(metadata);
```

This creates:
1. A new `LanguageModel` instance
2. With the exact same architecture as the base model
3. Weights are randomly initialized (will be replaced in next step)

### Step 4: Load Pre-trained Weights

**Code**: `Prima.FineTuning/Program.cs`

```csharp
model.Load(modelPath);
```

**What happens:**
```text
Random weights in new model:    [0.12, -0.45, 0.78, ...]
Pre-trained weights from file:  [0.52, -0.33, 0.81, ...]

After load:
Model weights become:           [0.52, -0.33, 0.81, ...]
```

All ~900,000 parameters are loaded from the `.bin` file.

### Step 5: Load Fine-Tuning Data

**Code**: `Prima.FineTuning/Program.cs`

```csharp
new TextDataLoader(inputDirectory)          // *.txt files
new StructuredDataLoader(inputDirectory)    // *.jsonl files, with --jsonl
```

The fine-tuning data should be:
- Text files directly inside the specified directory
- Domain-specific content you want the model to learn
- Typically smaller than original training data

### JSONL with Metadata and Features

If you fine-tune from JSONL (`--jsonl`), each record can include `metadata`,
`features` and `annotations` alongside `text`. Prima injects them as tagged
lines before the text: metadata (plus the record's `id` and `source`) by
default, features only with `--jsonl-features`, and annotations only with
`--jsonl-annotations` (`--jsonl-no-metadata` turns the metadata lines off).
Only records whose split is `train` are used unless you pass `--jsonl-split`.
For example:

```text
<META:author=Mark Twain>
<FEAT:language=en>
<ANN:instruction=Rewrite in a single sentence.>
Actual text starts here...
```

This lets the model learn conditional behavior. At inference time, you can
include the same tags in your prompt to steer outputs toward a specific author,
style, or task.

### Step 6: Run Training Loop

**Code**: `Prima.FineTuning/Program.cs`

```csharp
model.Train(new TextDataLoader(inputDirectory), progress.Handle, cancel.Token,
            progressIntervalMs: progressIntervalMs);
```

Pressing Ctrl-C once stops after the current batch and still saves the model (exit code 130).

**This is the exact same training loop used for initial training:**
1. Tokenize text
2. Create sequences (sliding window)
3. Shuffle and batch
4. Forward pass
5. Loss calculation
6. Backward pass
7. Weight update (but with smaller learning rate!)

See [TRAINING.md](TRAINING.md) for full details on each step.

### Step 7: Save Fine-Tuned Model

**Code**: `Prima.FineTuning/Program.cs`

```csharp
model.Save(outputModelPath);
ModelSerializer.SaveMetadata(model, outputMetadataPath);
```

Creates two files:
- `finetuned.bin` - The fine-tuned weights
- `finetuned.json` - Updated metadata

---

## What Changes During Fine-Tuning

### All Parameters Change

Every single parameter in the model gets updated:
- Token embeddings (259 × 128)
- Position embeddings (128 × 128)
- All attention weights (Q, K, V, output projections)
- All feed-forward weights
- All layer normalization parameters
- Output projection

### But Changes Are Small

Because of the low learning rate, changes are subtle:

```text
Example weight evolution:

After pre-training:     0.523456
After fine-tuning:      0.524123
Difference:             0.000667

The weight moved slightly toward the fine-tuning domain
while preserving most of its original knowledge.
```

### Visualization

```text
Before Fine-Tuning (General Model):
┌─────────────────────────────────────────────────┐
│  "The" → common words like "cat", "dog", "man"  │
│  General language patterns                      │
│  Diverse vocabulary                             │
└─────────────────────────────────────────────────┘

After Fine-Tuning on Medical Text:
┌─────────────────────────────────────────────────┐
│  "The" → "patient", "diagnosis", "treatment"    │
│  Still knows general language patterns          │
│  Medical vocabulary weighted more heavily       │
└─────────────────────────────────────────────────┘
```

---

## Catastrophic Forgetting

### The Problem

If you fine-tune too aggressively (high learning rate, many epochs), the model can "forget" what it learned during pre-training.

```text
Aggressive Fine-Tuning:
┌─────────────────────────────────────────────────┐
│  Before: Knows "cat", "dog", "patient", "car"   │
│  After:  Only knows "patient", "diagnosis"      │
│          Forgot general vocabulary!             │
└─────────────────────────────────────────────────┘
```

### How Prima Prevents This

1. **Low learning rate (0.0001)**: Small weight updates
2. **Few epochs (5)**: Limited exposure to fine-tuning data
3. **Smaller batch size (16)**: More frequent but gentler updates

### Signs of Catastrophic Forgetting

- Model only generates text similar to fine-tuning data
- Loss on general text increases significantly
- Output becomes repetitive or limited

### Prevention Strategies

1. Use even lower learning rate (0.00001) for very small datasets
2. Early stopping if validation loss increases (not built in yet; validation and early stopping are on the [Roadmap](ROADMAP.md#phase-2-evaluation-and-model-selection))
3. Mix some original training data with fine-tuning data

---

## Best Practices

### Data Preparation

```text
Good Fine-Tuning Data:
├── Clean, well-formatted text
├── Representative of target domain
├── Not too repetitive
├── At least 10-50KB minimum
└── Similar quality to pre-training data

Bad Fine-Tuning Data:
├── Noisy or poorly formatted
├── Too short (<1KB)
├── Single repeated phrase
└── Completely different language/format
```

### Learning Rate Selection

| Dataset Size | Recommended LR | Epochs |
|--------------|---------------|--------|
| < 10KB | 0.00005 | 2-3 |
| 10-100KB | 0.0001 | 3-5 |
| 100KB-1MB | 0.0002 | 5-10 |
| > 1MB | 0.0005 | 10+ |

### Monitoring

Watch these metrics during fine-tuning:
- **Training loss**: Should decrease gradually
- **Sample generation**: Should incorporate new domain
- **General capability**: Test on general prompts too

---

## Concrete Example

Let's trace through fine-tuning a model trained on general text to understand Shakespeare.

### Setup

```text
Base model: trained on general English text (news, books, etc.)
Fine-tuning data: shakespeare.txt (100KB)

Directory: ./shakespeare/
└── shakespeare.txt  (100,000 bytes of plays and sonnets)
```

### Configuration

```text
Base model architecture:
  - 4 layers, 4 heads, 128 embedding, 128 context

Fine-tuning parameters:
  - Learning rate: 0.0001
  - Epochs: 5
  - Batch size: 16
```

### Process

**Step 1: Load base model**
```text
Weights loaded: 876,032 parameters
All weights reflect general English patterns
```

**Step 2: Tokenize Shakespeare**
```text
100,000 bytes → 100,002 tokens (one per byte, plus <BOS> and <EOS>)
Example: "To be, or not to be" → [1, 87, 114, 35, 101, 104, ...]   (1 = <BOS>, then byte + 3)
```

**Step 3: Create sequences**
```text
Number of sequences = 100,002 - 128 = 99,874 sequences
```

**Step 4: Training loop**
```text
Sequences per epoch: 99,874
Batches per epoch: ceil(99,874 / 16) = 6,243 batches
Total batches (5 epochs): 31,215 batches

Each batch:
  - Forward pass through 4 transformer blocks
  - Compute cross-entropy loss
  - Backward pass to compute gradients
  - Update weights with LR=0.0001
```

**Step 5: Weight changes**

Before fine-tuning, the embedding for "thou" (bytes: 116, 104, 111, 117):
```text
Embedding[119] (letter 't' shifted): [0.23, -0.15, 0.87, ..., 0.42]
These values encode general patterns about 't'
```

After fine-tuning:
```text
Embedding[119]: [0.24, -0.14, 0.88, ..., 0.43]
Now also encodes "t often followed by h-o-u in this domain"
```

### Results

**Before fine-tuning (prompt: "To be"):**
```text
To be a good person is important. We should always try to help others...
```

**After fine-tuning (prompt: "To be"):**
```text
To be, or not to be, that is the question. Whether 'tis nobler in the mind...
```

The model learned:
- Shakespeare's vocabulary ("thou", "thy", "'tis", "hath")
- Iambic pentameter rhythm
- Dramatic sentence structures
- Character speech patterns

While preserving:
- Basic English grammar
- Word relationships
- Sentence coherence

---

## Running Fine-Tuning

### Command Line

```bash
# Defaults: 5 epochs, batch 16, learning rate 0.0001
Prima.FineTuning ./models/base.bin ./fine-tune-data ./models/finetuned.bin

# Custom parameters (aliases --lr and --batch-size also work)
Prima.FineTuning ./models/base.bin ./shakespeare ./models/shakespeare.bin \
    --epochs=3 \
    --learning-rate=0.00005 \
    --batch=8
```

From a source checkout, run it as `dotnet run --project src/Prima.FineTuning -f net10.0 -- <arguments>`. All options are in the [Command-Line Reference](CLI.md#primafinetuning).

### Required Files

```text
./models/
├── base.bin      # Pre-trained weights (required)
└── base.json     # Metadata file (required, must match the .bin name)

./shakespeare/
└── *.txt         # Fine-tuning text files (or *.jsonl with --jsonl)
```

### Desktop App

Open **Fine-Tuning** (<kbd>Ctrl</kbd>+<kbd>2</kbd>), or click **Fine-tune** on a model in the **Models** library. Choose the base model and data, keep **Use recommended settings** on for the gentle defaults, choose where to save, and press **Start fine-tuning**. The base model is never changed. See the [desktop guide](src/Prima.Desktop/README.md#fine-tuning).

---

## Summary

Fine-tuning in Prima:

1. **Loads pre-trained weights** instead of starting random
2. **Uses the same training loop** as initial training
3. **Uses gentler parameters** (lower LR, fewer epochs) to preserve knowledge
4. **Adapts the model** to a specific domain or style
5. **Avoids catastrophic forgetting** through careful hyperparameter selection

The key insight: fine-tuning is just continued training with different data and more careful settings. The model architecture and training algorithm are identical.

---

**Next:** [Exporting Models](MODEL_EXPORT.md) · **See also:** [How Training Works](TRAINING.md) · [Command-Line Reference](CLI.md#primafinetuning)
