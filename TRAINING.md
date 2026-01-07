# Prima Training Process: A Deep Dive

This document explains exactly what happens when you train a Prima transformer model, step by step, with concrete examples and tensor shapes.

---

## Table of Contents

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
12. [Concrete Example](#concrete-example)
13. [Parameter Count](#parameter-count)

---

## Overview

Training teaches the model to predict "what byte comes next?" given a sequence of bytes. The model sees millions of examples and gradually adjusts its weights to make better predictions.

```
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
| Output projection | [batch × seq × 128] × [128 × 128] | batch × 128 × 128 × 128 |
| Feed-forward layer 1 | [batch × seq × 128] × [128 × 512] | batch × 128 × 128 × 512 |
| Feed-forward layer 2 | [batch × seq × 512] × [512 × 128] | batch × 128 × 512 × 128 |

**Per transformer block**: ~500 million floating-point operations for batch=32, seq=128
**With 4 layers**: ~2 billion operations per forward pass
**Plus backward pass**: ~6 billion operations per batch (backward is ~2x forward)

### 2. Many Sequences Per File

A 10KB file creates ~10,000 training sequences (sliding window). Each sequence requires a full forward and backward pass.

### 3. Multiple Epochs

You repeat this entire process multiple times (default: 10 epochs).

### 4. CPU vs GPU

Without a GPU, all these operations run on your CPU, which is orders of magnitude slower for matrix operations.

---

## Phase 1: Data Loading

**Code**: `TextDataLoader.cs`

```
Directory: ./data/
├── story1.txt  (1,000 bytes)
├── story2.txt  (2,500 bytes)
└── story3.txt  (500 bytes)
```

**What happens**:
1. Find all `.txt` files in the directory
2. Process each file one at a time (sequential, not all loaded into memory)
3. Read file contents as a string

```csharp
// TextDataLoader.cs:61-68
public string LoadFile(string filePath)
{
    return File.ReadAllText(filePath);
}
```

### JSONL with Metadata/Features (Optional)

If you train from JSONL, each record has `text` plus optional `metadata`, `features`,
and `annotations`. Prima converts these fields into lines that are prepended to the
record text before tokenization. The lines look like this:

```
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

```
<META:author=Mark Twain>
<FEAT:language=en>
Write a paragraph about the Mississippi River.
```

If you omit tags at inference time, the model behaves like a plain language model.

---

## Phase 2: Tokenization

**Code**: `Tokenizer.cs`

Each character in the text is converted to UTF-8 bytes, then each byte becomes a token.

### Example

```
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

```
Input text: "é" (e with accent)

UTF-8 encoding: [195, 169] (2 bytes)

Tokens: [195 + 3, 169 + 3] = [198, 172]
```

The model learns that token 198 followed by certain other tokens represents accented characters.

---

## Phase 3: Sequence Creation

**Code**: `TextDataLoader.cs:94-151`

This is where training sequences are created using a **sliding window** approach.

### The Sliding Window

Given tokens and a context size of 128:

```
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

```
Number of sequences = Total tokens - Context size

Example:
  File with 1,000 bytes = 1,000 tokens
  Context size = 128
  Sequences = 1,000 - 128 = 872 sequences
```

### Why This Works

Each input position learns to predict its corresponding target:

```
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

**Code**: `TextDataLoader.cs:126-151`

Sequences are shuffled and grouped into batches for efficient processing.

### Shuffling

```csharp
Random random = new Random(42);  // Fixed seed for reproducibility
int[] indices = Enumerable.Range(0, numSequences).ToArray();
random.Shuffle(indices);
```

**Why shuffle?** Prevents the model from learning patterns based on sequence order rather than content.

### Batch Creation

```
Total sequences: 872
Batch size: 32

Batch 0: sequences at shuffled indices [0-31]   → 32 sequences
Batch 1: sequences at shuffled indices [32-63]  → 32 sequences
...
Batch 27: sequences at shuffled indices [864-871] → 8 sequences (remainder)

Total batches: ceil(872 / 32) = 28 batches
```

### Tensor Shapes

```
batchInputs:  [batch_size, context_size] = [32, 128]
batchTargets: [batch_size, context_size] = [32, 128]
```

Each batch contains 32 × 128 = 4,096 individual predictions to make.

---

## Phase 5: Forward Pass

**Code**: `TransformerModel.cs`, `TransformerBlock.cs`, `MultiHeadAttention.cs`, `FeedForward.cs`

This is where the magic happens. Let's trace a batch through the entire model.

### Step 5.1: Input

```
Input tensor shape: [32, 128] (batch_size, sequence_length)
Contains: Integer token IDs (0-258)
```

### Step 5.2: Token Embedding

**Code**: `TransformerModel.cs:80`

Each token ID is converted to a 128-dimensional vector by looking up a row in the embedding matrix.

```
Embedding matrix: [259, 128] (vocabulary_size × embedding_dim)

Token 75 ('H') → Row 75 of embedding matrix → [0.23, -0.15, 0.87, ..., 0.42]

Output shape: [32, 128, 128] (batch, seq_len, embedding_dim)
```

### Step 5.3: Position Embedding

**Code**: `TransformerModel.cs:81`

Each position (0-127) gets its own learned embedding added.

```
Position embedding matrix: [128, 128] (context_size × embedding_dim)

Position 0 → Row 0 → [0.11, 0.22, -0.33, ..., 0.44]
Position 1 → Row 1 → [0.55, -0.66, 0.77, ..., -0.88]
...

Output shape: [32, 128, 128]
```

### Step 5.4: Combine Embeddings

**Code**: `TransformerModel.cs:84`

```
x = dropout(token_embedding + position_embedding)

Shape: [32, 128, 128]
```

### Step 5.5: Transformer Blocks (×4)

Each block performs attention and feed-forward operations.

#### 5.5.1: Layer Normalization 1

```
Normalize across the embedding dimension (last axis)
Input:  [32, 128, 128]
Output: [32, 128, 128]
```

#### 5.5.2: Multi-Head Attention

**Code**: `MultiHeadAttention.cs:54-88`

**Project to Q, K, V:**
```
Q = x @ W_q    Shape: [32, 128, 128]
K = x @ W_k    Shape: [32, 128, 128]
V = x @ W_v    Shape: [32, 128, 128]
```

**Reshape for multi-head:**
```
Q: [32, 128, 128] → [32, 128, 4, 32] → [32, 4, 128, 32]
                    (batch, seq, heads, head_dim) → (batch, heads, seq, head_dim)
```

**Compute attention scores:**
```
scores = Q @ K.transpose(-2, -1) / sqrt(32)
Shape: [32, 4, 128, 128]

Each position attends to all positions (128 × 128 attention matrix per head)
```

**Apply causal mask:**
```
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

**Softmax:**
```
attention_weights = softmax(scores, dim=-1)
Shape: [32, 4, 128, 128]

Each row sums to 1.0 (probability distribution over which positions to attend to)
```

**Apply attention to values:**
```
output = attention_weights @ V
Shape: [32, 4, 128, 32]
```

**Reshape back and project:**
```
output: [32, 4, 128, 32] → [32, 128, 128]
output = output @ W_out
Shape: [32, 128, 128]
```

#### 5.5.3: Residual Connection 1

```
x = x + attention_output
Shape: [32, 128, 128]
```

#### 5.5.4: Layer Normalization 2

```
Shape: [32, 128, 128]
```

#### 5.5.5: Feed-Forward Network

**Code**: `FeedForward.cs:37-43`

```
x = Linear1(x)      [32, 128, 128] → [32, 128, 512]  (expand)
x = GELU(x)         [32, 128, 512]                    (activation)
x = Dropout(x)      [32, 128, 512]                    (regularization)
x = Linear2(x)      [32, 128, 512] → [32, 128, 128]  (contract)
```

#### 5.5.6: Residual Connection 2

```
x = x + feedforward_output
Shape: [32, 128, 128]
```

### Step 5.6: Final Layer Norm

```
Shape: [32, 128, 128]
```

### Step 5.7: Output Projection

**Code**: `TransformerModel.cs:94`

```
logits = x @ W_output
W_output shape: [128, 259]
Output shape: [32, 128, 259]

Each position outputs 259 scores (one per possible token)
```

---

## Phase 6: Loss Calculation

**Code**: `LanguageModel.cs:119-130`

### Reshape for Cross-Entropy

```
logits:  [32, 128, 259] → [4096, 259]  (batch × seq_len predictions)
targets: [32, 128]      → [4096]       (batch × seq_len targets)
```

### Cross-Entropy Loss

For each of the 4,096 predictions:

```
1. Apply softmax to logits → probabilities
2. Look up probability assigned to the correct target token
3. Take negative log: loss = -log(probability)
4. Average across all 4,096 predictions
```

**Example for one position:**
```
Logits:     [1.2, -0.5, 0.8, ..., 2.1]  (259 values)
Softmax:    [0.15, 0.03, 0.10, ..., 0.37]
Target:     token 104 (letter 'e')
Probability of correct answer: 0.08
Loss: -log(0.08) = 2.53

Lower loss = higher probability assigned to correct answer = better!
```

---

## Phase 7: Backward Pass

**Code**: `LanguageModel.cs:133`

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

**Code**: `LanguageModel.cs:134`

```csharp
optimizer.step();
```

### AdamW Optimizer

For each parameter:

```
1. Get gradient g
2. Update momentum:      m = β1 × m + (1 - β1) × g
3. Update velocity:      v = β2 × v + (1 - β2) × g²
4. Bias correction:      m̂ = m / (1 - β1^t), v̂ = v / (1 - β2^t)
5. Update weight:        w = w - learning_rate × m̂ / (√v̂ + ε) - weight_decay × w
```

Where:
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

```
For each epoch (1 to 10):
    For each file in data directory:
        Load file text
        Tokenize text → [token0, token1, token2, ...]
        Create sequences (sliding window)
        Shuffle sequences

        For each batch of 32 sequences:
            zero_grad()                    # Clear previous gradients

            inputs  = batch[:, 0:128]      # Shape: [32, 128]
            targets = batch[:, 1:129]      # Shape: [32, 128]

            logits = model.forward(inputs) # Shape: [32, 128, 259]

            loss = cross_entropy(logits, targets)

            loss.backward()                # Compute gradients

            optimizer.step()               # Update weights

            print(f"Batch loss: {loss}")

    print(f"Epoch {epoch} complete")

Save model to disk
```

---

## Concrete Example

Let's trace through training with a tiny example.

### Setup

```
File: "The cat sat."  (12 characters = 12 bytes)
Context size: 4 (tiny for illustration)
Batch size: 2
```

### Tokenization

```
Text:   T   h   e   _   c   a   t   _   s   a   t   .
Bytes:  84  104 101 32  99  97  116 32  115 97  116 46
Tokens: 87  107 104 35  102 100 119 35  118 100 119 49
```

### Sequence Creation

```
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

```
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

```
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
