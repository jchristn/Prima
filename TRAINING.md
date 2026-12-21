# How Training Works

**What this covers:** exactly what happens when Prima trains a model, step by step (data loading, tokenization, sequences, batches, the forward pass, loss, backpropagation and the weight update), with concrete examples, tensor shapes and parameter counts.
**Who it's for:** anyone who wants to understand why training takes as long as it does and what the numbers on the progress line mean. To simply run training, see the [Quick Start](README.md#quick-start), the [`Prima.Training` reference](CLI.md#primatraining) or the [desktop app](src/Prima.Desktop/README.md#training).

The examples use the default configuration: byte tokenizer, 4 layers, 4 heads, 128 embedding, 512 feed-forward, 128 context and batch size 32.

---

## Contents

1. [Overview](#overview)
2. [Why Training Is Slow](#why-training-is-slow)
3. [Phase 1: Data Loading](#phase-1-data-loading)
4. [Phase 2: Tokenization](#phase-2-tokenization)
5. [Phase 3: Sequence Creation](#phase-3-sequence-creation)
6. [Phase 4: Batch Assembly](#phase-4-batch-assembly)
7. [Phase 5: Forward Pass](#phase-5-forward-pass)
8. [Phase 6: Loss Calculation](#phase-6-loss-calculation)
9. [Phase 7: Backward Pass](#phase-7-backward-pass)
10. [Phase 8: Weight Update](#phase-8-weight-update)
11. [Complete Training Loop](#complete-training-loop)
12. [Hardware Safety During Training](#hardware-safety-during-training)
13. [Concrete Example](#concrete-example)
14. [Parameter Count](#parameter-count)
15. [Summary](#summary)

---

## Overview

Training teaches the model to predict "what token comes next?" given a sequence of tokens (with the default byte tokenizer, each token is one byte). The model sees millions of examples and gradually adjusts its weights to make better predictions.

```text
Input:  "The cat sa"  →  Model  →  Prediction: "t" (hopefully!)
Target: "he cat sat"
```

---

## Why Training Is Slow

Even with tiny files, training is computationally expensive because:

### 1. Matrix Multiplications Are Expensive

Every forward pass involves many large matrix multiplications:

| Operation | Matrix Sizes (default config) | Multiplications |
|-----------|-------------------------------|-----------------|
| Token embedding lookup | 259 × 128 | - |
| Q, K, V projections (×3) | [batch × seq × 128] × [128 × 128] | 3 × batch × 128 × 128 × 128 |
| Attention scores | [batch × 4 × seq × 32] × [batch × 4 × 32 × seq] | batch × 4 × seq × 32 × seq |
| Attention × values | [batch × 4 × seq × seq] × [batch × 4 × seq × 32] | batch × 4 × seq × seq × 32 |
| Output projection | [batch × seq × 128] × [128 × 128] | batch × 128 × 128 × 128 |
| Feed-forward layer 1 | [batch × seq × 128] × [128 × 512] | batch × 128 × 128 × 512 |
| Feed-forward layer 2 | [batch × seq × 512] × [512 × 128] | batch × 128 × 512 × 128 |

**Per transformer block**: ~0.94 billion multiply-adds (~1.9 billion floating-point operations) for batch=32, seq=128
**With 4 layers plus the final vocabulary projection**: ~3.9 billion multiply-adds (~8 billion operations) per forward pass
**Plus backward pass**: ~12 billion multiply-adds (~24 billion operations) per batch (backward is ~2x forward)

### 2. Many Sequences Per File

A 10KB file creates ~10,000 training sequences (sliding window). Each sequence requires a full forward and backward pass.

### 3. Multiple Epochs

You repeat this entire process multiple times (default: 10 epochs).

### 4. CPU vs GPU

Without a GPU, all these operations run on your CPU, which is much slower for matrix operations. Prima uses an NVIDIA GPU (CUDA) or an Apple silicon Mac's GPU (Metal) automatically when one is available; see [GPUs and Hardware Safety](GPU_DETECTION.md).

---

## Phase 1: Data Loading

**Code**: `TextDataLoader.cs`

```text
Directory: ./data/
├── story1.txt  (1,000 bytes)
├── story2.txt  (2,500 bytes)
└── story3.txt  (500 bytes)
```

**What happens**:
1. Find all `.txt`, `.md` and `.text` files directly inside the directory, in name order (subfolders are not searched)
2. Process each file one at a time (sequentially, so only one file is in memory at once)
3. Read file contents as a string

```csharp
// TextDataLoader.cs
public string LoadFile(string filePath)
{
    if (!File.Exists(filePath))
    {
        throw new FileNotFoundException($"File not found: {filePath}");
    }

    return File.ReadAllText(filePath);
}
```

### JSONL with Metadata and Features

**Code**: `StructuredDataLoader.cs`

If you train from JSONL (`--jsonl`), each record has `text` plus optional `metadata`, `features`,
and `annotations`. Prima converts these fields into lines that are prepended to the
record text before tokenization. Metadata is included by default; features and annotations
are added with `--jsonl-features` and `--jsonl-annotations` (see the [JSONL options](CLI.md#jsonl-data-options)).
The record's top-level `id` and `source` fields, when present, also become metadata lines.
The lines look like this:

```text
<META:author=Mark Twain>
<META:source=book>
<FEAT:language=en>
<ANN:instruction=Summarize in one sentence.>
Actual text starts here...
```

This means metadata and features become part of the token stream. The model learns
associations between those tags and the following text.

### Using Metadata During Inference

To condition generation, include the same tags in your prompt:

```text
<META:author=Mark Twain>
<FEAT:language=en>
Write a paragraph about the Mississippi River.
```

If you omit tags at inference time, the model behaves like a plain language model.

---

## Phase 2: Tokenization

**Code**: `ByteTokenizer.cs` (default; see [Tokenization](TOKENIZATION.md#tokenizers-in-prima) for the character, word and BPE tokenizers)

Each character in the text is converted to UTF-8 bytes, then each byte becomes a token. During training, each file's tokens are also wrapped in BOS (1) and EOS (2).

### Example

```text
Input text: "Hello"

Step 1 - UTF-8 encoding:
  'H' → byte 72
  'e' → byte 101
  'l' → byte 108
  'l' → byte 108
  'o' → byte 111

Step 2 - Add byte offset (3) to avoid special tokens:
  72  + 3 = 75
  101 + 3 = 104
  108 + 3 = 111
  108 + 3 = 111
  111 + 3 = 114

Final tokens: [75, 104, 111, 111, 114]
```

### Special Tokens

| Token ID | Meaning |
|----------|---------|
| 0 | PAD (padding) |
| 1 | BOS (beginning of sequence) |
| 2 | EOS (end of sequence) |
| 3-258 | Actual bytes (0-255) |

### Unicode Example

```text
Input text: "é" (e with accent)

UTF-8 encoding: [195, 169] (2 bytes)

Tokens: [195 + 3, 169 + 3] = [198, 172]
```

The model learns that token 198 followed by certain other tokens represents accented characters.

---

## Phase 3: Sequence Creation

**Code**: `TextDataLoader.cs` (`CreateTrainingBatches`)

This is where training sequences are created using a **sliding window** approach.

### The Sliding Window

Given tokens and a context size of 128:

```text
All tokens: [t0, t1, t2, t3, t4, t5, t6, t7, ...]  (say 1000 tokens)

Sequence 0:
  Input:  [t0,   t1,   t2,   ..., t127]  (positions 0-127)
  Target: [t1,   t2,   t3,   ..., t128]  (positions 1-128)

Sequence 1:
  Input:  [t1,   t2,   t3,   ..., t128]  (positions 1-128)
  Target: [t2,   t3,   t4,   ..., t129]  (positions 2-129)

Sequence 2:
  Input:  [t2,   t3,   t4,   ..., t129]  (positions 2-129)
  Target: [t3,   t4,   t5,   ..., t130]  (positions 3-130)

... and so on
```

### Number of Sequences

```text
Number of sequences = Total tokens - Context size

Example:
  File with 1,000 bytes = 1,002 tokens (1,000 bytes plus BOS and EOS)
  Context size = 128
  Sequences = 1,002 - 128 = 874 sequences
```

A file with no more tokens than the context size yields no sequences; it is reported as `skipped (too short)` and contributes nothing to training.

With `--streaming`, the window instead advances by `context - overlap` tokens each time (in order, not shuffled), giving `(tokens - context - 1) / (context - overlap) + 1` sequences (rounded down): far fewer, at the cost of seeing each position in fewer contexts.

The batch total on the progress line (the `28` in `[1/2] story.txt … 43%  12/28`) is exactly `ceil(sequences / batch size)` for the mode in use. It comes from `TextDataLoader.CountSequences` / `CountBatches` (also exposed as `TextDataLoader.GetBatchCount`), the same arithmetic the batch iterators use, so it is right for text files, JSONL records, streaming and fine-tuning alike.

### Why This Works

Each input position learns to predict its corresponding target:

```text
Input:   [T, h, e, _, c, a, t, _, s, a, ...]
Target:  [h, e, _, c, a, t, _, s, a, t, ...]
          ↑  ↑  ↑  ↑  ↑  ↑  ↑  ↑  ↑  ↑
          Position 0 predicts 'h'
             Position 1 predicts 'e'
                Position 2 predicts ' '
                   ... and so on
```

---

## Phase 4: Batch Assembly

**Code**: `TextDataLoader.cs` (`CreateTrainingBatches`)

Sequences are shuffled and grouped into batches for efficient processing.

### Shuffling

```csharp
Random random = new Random(42);  // Fixed seed for reproducibility
int[] indices = Enumerable.Range(0, numSequences).ToArray();
random.Shuffle(indices);
```

**Why shuffle?** Prevents the model from learning patterns based on sequence order rather than content.

**Repeatability:** because the shuffle seed is fixed, every run sees the same batches in the same order. Weight initialization and dropout draw from TorchSharp's random number generator, which the CLIs and the desktop app do not seed, so two runs of the same command still end with slightly different models. From code, call `RngUtilities.SeedAll(seed)` before the model is initialized (before `Initialize()` or the first `Train` call) to make CPU and Apple Metal runs repeatable; GPU kernels on CUDA are not guaranteed to be deterministic.

### Batch Creation

```text
Total sequences: 874
Batch size: 32

Batch 0: sequences at shuffled indices [0-31]   → 32 sequences
Batch 1: sequences at shuffled indices [32-63]  → 32 sequences
...
Batch 27: sequences at shuffled indices [864-873] → 10 sequences (remainder)

Total batches: ceil(874 / 32) = 28 batches
```

### Tensor Shapes

```text
batchInputs:  [batch_size, context_size] = [32, 128]
batchTargets: [batch_size, context_size] = [32, 128]
```

Each batch contains 32 × 128 = 4,096 individual predictions to make.

---

## Phase 5: Forward Pass

**Code**: `TransformerModel.cs`, `TransformerBlock.cs`, `MultiHeadAttention.cs`, `FeedForward.cs`

This is where the magic happens. Let's trace a batch through the entire model.

### Step 5.1: Input

```text
Input tensor shape: [32, 128] (batch_size, sequence_length)
Contains: Integer token IDs (0-258)
```

### Step 5.2: Token Embedding

**Code**: `TransformerModel.cs`

Each token ID is converted to a 128-dimensional vector by looking up a row in the embedding matrix.

```text
Embedding matrix: [259, 128] (vocabulary_size × embedding_dim)

Token 75 ('H') → Row 75 of embedding matrix → [0.23, -0.15, 0.87, ..., 0.42]

Output shape: [32, 128, 128] (batch, seq_len, embedding_dim)
```

### Step 5.3: Position Embedding

**Code**: `TransformerModel.cs`

Each position (0-127) gets its own learned embedding added.

```text
Position embedding matrix: [128, 128] (context_size × embedding_dim)

Position 0 → Row 0 → [0.11, 0.22, -0.33, ..., 0.44]
Position 1 → Row 1 → [0.55, -0.66, 0.77, ..., -0.88]
...

Output shape: [32, 128, 128]
```

### Step 5.4: Combine Embeddings

**Code**: `TransformerModel.cs`

```text
x = dropout(token_embedding + position_embedding)

Shape: [32, 128, 128]
```

### Step 5.5: Transformer Blocks (×4)

Each block performs attention and feed-forward operations.

#### 5.5.1: Layer Normalization 1

```text
Normalize across the embedding dimension (last axis)
Input:  [32, 128, 128]
Output: [32, 128, 128]
```

#### 5.5.2: Multi-Head Attention

**Code**: `MultiHeadAttention.cs`

**Project to Q, K, V:**
```text
Q = x @ W_q    Shape: [32, 128, 128]
K = x @ W_k    Shape: [32, 128, 128]
V = x @ W_v    Shape: [32, 128, 128]
```

**Reshape for multi-head:**
```text
Q: [32, 128, 128] → [32, 128, 4, 32] → [32, 4, 128, 32]
                    (batch, seq, heads, head_dim) → (batch, heads, seq, head_dim)
```

**Compute attention scores:**
```text
scores = Q @ K.transpose(-2, -1) / sqrt(32)
Shape: [32, 4, 128, 128]

Each position attends to all positions (128 × 128 attention matrix per head)
```

**Apply causal mask:**
```text
Mask upper triangle with -infinity (can't attend to future positions)

Position 0 can only see position 0
Position 1 can see positions 0, 1
Position 2 can see positions 0, 1, 2
...
Position 127 can see all positions 0-127

Before softmax:
[  0,  -∞,  -∞,  -∞, ...]
[0.5, 0.3,  -∞,  -∞, ...]
[0.2, 0.4, 0.1,  -∞, ...]
...
```

**Softmax (then dropout during training):**
```text
attention_weights = dropout(softmax(scores, dim=-1))
Shape: [32, 4, 128, 128]

Each row sums to 1.0 (probability distribution over which positions to attend to)
```

**Apply attention to values:**
```text
output = attention_weights @ V
Shape: [32, 4, 128, 32]
```

**Reshape back and project:**
```text
output: [32, 4, 128, 32] → [32, 128, 128]
output = output @ W_out
Shape: [32, 128, 128]
```

#### 5.5.3: Residual Connection 1

```text
x = x + attention_output
Shape: [32, 128, 128]
```

#### 5.5.4: Layer Normalization 2

```text
Shape: [32, 128, 128]
```

#### 5.5.5: Feed-Forward Network

**Code**: `FeedForward.cs`

```text
x = Linear1(x)      [32, 128, 128] → [32, 128, 512]  (expand)
x = GELU(x)         [32, 128, 512]                    (activation)
x = Dropout(x)      [32, 128, 512]                    (regularization)
x = Linear2(x)      [32, 128, 512] → [32, 128, 128]  (contract)
```

#### 5.5.6: Residual Connection 2

```text
x = x + feedforward_output
Shape: [32, 128, 128]
```

### Step 5.6: Final Layer Norm

```text
Shape: [32, 128, 128]
```

### Step 5.7: Output Projection

**Code**: `TransformerModel.cs`

```text
logits = x @ W_output
W_output shape: [128, 259]
Output shape: [32, 128, 259]

Each position outputs 259 scores (one per possible token)
```

---

## Phase 6: Loss Calculation

**Code**: `LanguageModel.cs` (`TrainStep`, called by `Train` for each batch)

### Reshape for Cross-Entropy

```text
logits:  [32, 128, 259] → [4096, 259]  (batch × seq_len predictions)
targets: [32, 128]      → [4096]       (batch × seq_len targets)
```

### Cross-Entropy Loss

For each of the 4,096 predictions:

```text
1. Apply softmax to logits → probabilities
2. Look up probability assigned to the correct target token
3. Take negative log: loss = -log(probability)
4. Average across all 4,096 predictions
```

**Example for one position:**
```text
Logits:     [1.2, -0.5, 0.8, ..., 2.1]  (259 values)
Softmax:    [0.15, 0.03, 0.10, ..., 0.37]
Target:     token 104 (letter 'e')
Probability of correct answer: 0.08
Loss: -log(0.08) = 2.53

Lower loss = higher probability assigned to correct answer = better!
```

---

## Phase 7: Backward Pass

**Code**: `LanguageModel.cs` (`TrainStep`, called by `Train` for each batch)

```csharp
loss.backward();
```

This computes gradients for ALL parameters using automatic differentiation (backpropagation).

### What Happens

1. Start from the loss value
2. For each operation in reverse order, compute how much each input contributed to the loss
3. Chain rule: multiply gradients together through the computation graph
4. Result: every weight has a gradient indicating "how much would the loss decrease if I changed this weight?"

### Memory Usage

The forward pass must store intermediate values (activations) for the backward pass:
- All attention scores
- All intermediate tensors
- This is why training uses more memory than inference

---

## Phase 8: Weight Update

**Code**: `LanguageModel.cs` (`TrainStep`, called by `Train` for each batch)

```csharp
optimizer.step();
```

### AdamW Optimizer

For each parameter:

```text
1. Get gradient g
2. Update momentum:      m = β1 × m + (1 - β1) × g
3. Update velocity:      v = β2 × v + (1 - β2) × g²
4. Bias correction:      m̂ = m / (1 - β1^t), v̂ = v / (1 - β2^t)
5. Update weight:        w = w - learning_rate × m̂ / (√v̂ + ε) - weight_decay × w
```

Prima creates the optimizer with `optim.AdamW(parameters, lr: LearningRate)`, so the other values are TorchSharp's defaults:
- β1 = 0.9 (momentum decay)
- β2 = 0.999 (velocity decay)
- ε = 1e-8 (numerical stability)
- learning_rate = 0.001 (default)
- weight_decay = 0.01 (AdamW regularization)

### Why AdamW?

- **Momentum (m)**: Smooths out noisy gradients, builds up speed in consistent directions
- **Velocity (v)**: Adapts learning rate per-parameter (smaller steps for frequently updated params)
- **Weight decay**: Prevents weights from growing too large (regularization)

---

## Complete Training Loop

```text
For each epoch (1 to 10):
    For each file in data directory:
        Load file text
        Tokenize text → [token0, token1, token2, ...]
        Create sequences (sliding window)
        Shuffle sequences

        For each batch of 32 sequences:
            safety_governor.check_step()   # Throttle, pause, checkpoint or stop (see below)
            zero_grad()                    # Clear previous gradients

            inputs  = batch[:, 0:128]      # Shape: [32, 128]
            targets = batch[:, 1:129]      # Shape: [32, 128]

            logits = model.forward(inputs) # Shape: [32, 128, 259]

            loss = cross_entropy(logits, targets)

            loss.backward()                # Compute gradients

            optimizer.step()               # Update weights

            # The progress line refreshes every --progress-interval-ms (1 s by default)

        print(f"File average loss: {file_loss}")

    print(f"Epoch {epoch} average loss: {epoch_loss}")
    safety_governor.complete_epoch()   # Garbage collection, then cool down (not after the last epoch)

Save model to disk
```

---

## Hardware Safety During Training

`LanguageModel.Train` consults a `SafetyGovernor` before every batch, on the GPU and the CPU alike. It reads the device temperature (or, on macOS, the OS thermal-pressure level) at most every 2 seconds and, using the safety mode's limits:

- **throttles**: sleeps 100 ms (balanced) before each batch above the throttle temperature, more when hotter, until 3 °C below it;
- **pauses** at the critical temperature until the device cools to the cool-down target, then carries on where it left off;
- **checkpoints and stops** at the shutdown temperature: the weights, optimizer and RNG state go to `<output>-checkpoints/<model>-epoch<E>-step<S>-safety-stop/`, the partial model is saved, and the CLI exits with code 75;
- saves a **periodic checkpoint** every 15 minutes (balanced), keeping the three newest, so an interrupted run can be continued with [`--resume`](CLI.md#resuming-a-run);
- **cools down between epochs** for up to 30 s (balanced), stopping early once the device is cool.

Throttling and pauses add wall-clock time but do not change what is learned: the same batches run in the same order. Details, per-platform sensors and every option: [GPUs and Hardware Safety](GPU_DETECTION.md#hardware-safety).

---

## Concrete Example

Let's trace through training with a tiny example.

### Setup

```text
File: "The cat sat."  (12 characters = 12 bytes)
Context size: 4 (tiny for illustration)
Batch size: 2
```

For readability this example leaves out the BOS and EOS tokens that wrap each file during real training; with them the file is 14 tokens and yields 10 sequences.

### Tokenization

```text
Text:   T   h   e   _   c   a   t   _   s   a   t   .
Bytes:  84  104 101 32  99  97  116 32  115 97  116 46
Tokens: 87  107 104 35  102 100 119 35  118 100 119 49
```

### Sequence Creation

```text
Number of sequences = 12 - 4 = 8

Seq 0: Input [87, 107, 104, 35]   Target [107, 104, 35, 102]   "The "  → "he c"
Seq 1: Input [107, 104, 35, 102]  Target [104, 35, 102, 100]   "he c"  → "e ca"
Seq 2: Input [104, 35, 102, 100]  Target [35, 102, 100, 119]   "e ca"  → " cat"
Seq 3: Input [35, 102, 100, 119]  Target [102, 100, 119, 35]   " cat"  → "cat "
Seq 4: Input [102, 100, 119, 35]  Target [100, 119, 35, 118]   "cat "  → "at s"
Seq 5: Input [100, 119, 35, 118]  Target [119, 35, 118, 100]   "at s"  → "t sa"
Seq 6: Input [119, 35, 118, 100]  Target [35, 118, 100, 119]   "t sa"  → " sat"
Seq 7: Input [35, 118, 100, 119]  Target [118, 100, 119, 49]   " sat"  → "sat."
```

### Batching

```text
Shuffle order: [3, 7, 1, 5, 0, 4, 2, 6]

Batch 0: sequences 3 and 7
  Inputs:  [[35, 102, 100, 119],   # " cat"
            [35, 118, 100, 119]]   # " sat"
  Targets: [[102, 100, 119, 35],   # "cat "
            [118, 100, 119, 49]]   # "sat."

Batch 1: sequences 1 and 5
  ...

Batch 2: sequences 0 and 4
  ...

Batch 3: sequences 2 and 6
  ...
```

### One Forward Pass (Batch 0)

```text
Input shape: [2, 4]
After embeddings: [2, 4, 128]
After 4 transformer blocks: [2, 4, 128]
After output projection: [2, 4, 259]

Logits contain 2 × 4 × 259 = 2,072 values
Loss computed over 2 × 4 = 8 predictions
```

---

## Parameter Count

Understanding why even tiny models have many parameters:

### Default Configuration

| Component | Parameters | Calculation |
|-----------|------------|-------------|
| Token embeddings | 33,152 | 259 × 128 |
| Position embeddings | 16,384 | 128 × 128 |
| **Per transformer block:** | | |
| - Q projection | 16,512 | 128 × 128 + 128 |
| - K projection | 16,512 | 128 × 128 + 128 |
| - V projection | 16,512 | 128 × 128 + 128 |
| - Output projection | 16,512 | 128 × 128 + 128 |
| - LayerNorm 1 | 256 | 128 × 2 |
| - FF Linear 1 | 66,048 | 128 × 512 + 512 |
| - FF Linear 2 | 65,664 | 512 × 128 + 128 |
| - LayerNorm 2 | 256 | 128 × 2 |
| **Block total:** | 198,272 | |
| **× 4 blocks:** | 793,088 | |
| Final LayerNorm | 256 | 128 × 2 |
| Output projection | 33,152 | 128 × 259 (no bias) |
| **Total:** | **~876,032** | |

Even this "tiny" model has nearly **900,000 parameters** that all need to be updated every batch!

---

## Summary

1. **Load** text file
2. **Tokenize** to bytes (add offset of 3)
3. **Create sequences** via sliding window (generates many sequences per file)
4. **Shuffle** sequences for better learning
5. **Batch** sequences together (32 at a time)
6. **Forward pass**: Embeddings → Attention → FFN → Output logits
7. **Loss**: Cross-entropy between predictions and targets
8. **Backward pass**: Compute gradients via backpropagation
9. **Update**: AdamW adjusts ~900,000 parameters
10. **Repeat** for all batches, all files, all epochs

Training is slow because steps 6-9 involve billions of floating-point operations, and you repeat them thousands of times (batches × epochs).

---

**Next:** [Fine-Tuning Guide](FINE_TUNING.md) · **See also:** [Model Concepts](REFERENCE.md) · [Tokenization](TOKENIZATION.md) · [Troubleshooting → Training is slow](TROUBLESHOOTING.md#training-is-slow)
