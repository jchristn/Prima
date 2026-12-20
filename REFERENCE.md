# Model Concepts Reference

**What this covers:** what each model setting means (layers, heads, context, embedding size, feed-forward size, learning rate, dropout), how Prima's transformer is put together, and what happens to text on its way through the model.
**Who it's for:** beginners who want plain-language explanations with analogies, and anyone choosing model sizes. For the step-by-step training math, see [How Training Works](TRAINING.md).

## Contents

1. [Bytes vs Sequences](#1-bytes-vs-sequences)
2. [Heads and Layers](#2-heads-and-layers)
3. [Context Size](#3-context-size)
4. [Embedding Dimensionality](#4-embedding-dimensionality)
5. [Feed Forward Network](#5-feed-forward-network)
6. [Learning Rate](#6-learning-rate)
7. [Dropout Rate](#7-dropout-rate)
8. [Quick Reference Table](#quick-reference-table)
9. [Scaling Guidelines](#scaling-guidelines)
10. [Model Architecture Overview](#model-architecture-overview)
11. [How It Works Under the Hood](#how-it-works-under-the-hood)
12. [Generation Process](#generation-process)
13. [Configuration Parameters](#configuration-parameters)
14. [Key Source Files](#key-source-files)
15. [Glossary](#glossary)

The examples on this page use the default **byte tokenizer**, where one token is one byte of UTF-8 text. Prima also supports character, word and BPE tokenizers; see [Tokenization](TOKENIZATION.md#tokenizers-in-prima).

---

## 1) Bytes vs Sequences

**Bytes** are like individual LEGO bricks: each character in text gets broken into tiny pieces (0-255). The letter "A" is byte 65, "B" is 66, and so on.

**Sequences** are like a train of LEGO bricks snapped together. With the default settings, a sequence is 128 tokens long (the context size).

**For training:**
- Total bytes = all the text in your training data
- Sequences = overlapping 128-token windows over that text. Prima slides the window forward **one token at a time**, so every position in the text starts a new sequence.

If you have a 12,800-byte file, that's 12,802 tokens (Prima adds a BOS and an EOS token to each file) and 12,802 − 128 = 12,674 sequences, not 100. That is why even small files produce a lot of training work (see [Why Training Is Slow](TRAINING.md#why-training-is-slow)). The `--streaming` option instead steps the window by `context − overlap` tokens, which produces far fewer sequences.

### Tokenization in Prima

With the default **byte-level tokenization**:
- Each UTF-8 byte (0-255) maps directly to a token
- Special tokens: PAD (0), BOS (1), EOS (2)
- Byte offset: 3
- Total vocabulary: 259 tokens

This approach means Prima can handle any text without "unknown token" errors.

---

## 2) Heads and Layers

**Layers** (default: 4) are like floors in a building. Each floor does the same type of work, but learns different things. More floors = deeper understanding, but slower and needs more data.

**Heads** (default: 4) are like having multiple people read the same sentence at once. Each "head" pays attention to different relationships:
- Head 1 might notice "the cat sat" (subject-verb)
- Head 2 might notice "sat on the mat" (location)
- Head 3 might notice "the...the" (articles)

More heads = more perspectives on the same text.

### Technical Details

- Each transformer block contains one multi-head attention layer and one feed-forward network
- Head dimension = embedding_dimension / number_of_heads (e.g., 128 / 4 = 32), so the embedding size must divide evenly by the number of heads
- Attention formula: `Attention(Q,K,V) = softmax(QK^T / sqrt(d_k)) * V`
- Causal masking prevents the model from "seeing the future" during training

---

## 3) Context Size

**Context size** (default: 128 tokens) is the model's "memory window": how many tokens it can see at once when predicting the next one.

Think of it like reading through a tiny window that only shows 128 characters. The model can't see anything before or after that window.

### Trade-offs

| Larger Context | Smaller Context |
|----------------|-----------------|
| Understands longer passages | Limited memory |
| More memory usage | Faster training |
| Slower training | Less coherent long text |
| Better for complex tasks | Good for simple patterns |

On an NVIDIA GPU with monitoring available, Prima warns above 512 and requires `--allow-large-context` above 1024 (see [Hardware Safety](GPU_DETECTION.md#what-is-enforced)).

---

## 4) Embedding Dimensionality

**Embedding dimension** (default: 128) is how many numbers describe each token.

Imagine describing a person:
- 2 dimensions: tall/short, heavy/light
- 128 dimensions: height, weight, hair color, eye color, age, mood, ...

### Impact of Changing

| Higher Dimensions | Lower Dimensions |
|-------------------|------------------|
| Richer representations | Simpler representations |
| More memory usage | Less memory usage |
| Slower training | Faster training |
| Needs more training data | Works with less data |
| Captures more nuance | May miss subtle patterns |

### In the Architecture

- Token embeddings: vocabulary_size × embedding_dim (259 × 128)
- Position embeddings: context_size × embedding_dim (128 × 128)

---

## 5) Feed Forward Network

The **FFN** (512 hidden units by default) is the "thinking" part after attention.

Attention says "these tokens are related." The FFN then processes that information:

```text
Input (128 dims) → Expand to 512 dims → Apply GELU activation → Shrink back to 128 dims
```

It's like:
1. Take notes (128 bullet points)
2. Elaborate on each point (expand to 512)
3. Filter out the unimportant stuff
4. Summarize back to 128 bullet points

### Structure in Code

```text
Linear(embedding_dim → ff_dim) → GELU → Dropout → Linear(ff_dim → embedding_dim)
```

The FFN dimension is typically 4× the embedding dimension (128 × 4 = 512).

---

## 6) Learning Rate

**Learning rate** (default: 0.001 for training, 0.0001 for fine-tuning) is how big a step the model takes when learning.

Imagine searching for the lowest point in a valley while blindfolded:
- **High learning rate**: Big jumps; might overshoot the bottom and bounce around
- **Low learning rate**: Tiny steps; very slow but precise
- **Just right**: Gets to the bottom efficiently

Roughly, 0.001 means "adjust weights by about 0.1% of the error signal each step."

### Guidelines

| Learning Rate | Behavior |
|---------------|----------|
| Too high (>0.01) | Unstable training, loss explodes |
| High (0.001-0.01) | Fast but potentially unstable |
| Medium (0.0001-0.001) | Balanced speed and stability |
| Low (<0.0001) | Very stable but slow |

Prima uses the **AdamW optimizer**, which adapts the step size per parameter.

---

## 7) Dropout Rate

**Dropout** (default: 0.1 = 10%) is like randomly covering your eyes during practice.

During training, 10% of values are randomly "turned off" each step. This forces the model not to rely too heavily on any single neuron, like a team where everyone needs to know everyone else's job.

Result: the model generalizes better and doesn't just memorize the training data.

### Where Dropout Is Applied

- On the combined token + position embeddings
- On the attention weights inside each attention layer
- Inside the feed-forward network (after GELU)

Dropout is only active during training; generation runs with it switched off.

### Guidelines

| Dropout Rate | Use Case |
|--------------|----------|
| 0.0 | Large datasets, no overfitting |
| 0.1 | Default, balanced regularization |
| 0.2-0.3 | Small datasets, high overfitting risk |
| >0.5 | Usually too aggressive |

---

## Quick Reference Table

| Concept | Default | CLI option | Simple Analogy |
|---------|---------|------------|----------------|
| Bytes | - | - | Individual LEGO bricks |
| Sequences | 128 tokens | - | A train of 128 bricks |
| Layers | 4 | `--layers` | Floors in a building |
| Heads | 4 | `--heads` | People reading the same text |
| Context Size | 128 | `--context` | Size of your reading window |
| Embedding Dim | 128 | `--embedding` | How many traits describe each token |
| FFN Dimension | 512 | `--ff-dim` | Scratch space for thinking |
| Learning Rate | 0.001 | `--learning-rate` / `--lr` | Step size when learning |
| Dropout | 0.1 | `--dropout` | Practice with random blindfolds |
| Batch Size | 32 | `--batch` / `--batch-size` | Examples learned together |
| Epochs | 10 | `--epochs` | Times through all data |
| Vocabulary | 259 (byte) | `--tokenizer` | 256 bytes + 3 special tokens |

---

## Scaling Guidelines

For larger models, keep these relationships in mind:

- `EmbeddingDimension` must be divisible by `NumberOfHeads`
- `FeedForwardDimension` is typically 4× `EmbeddingDimension`
- More layers = deeper understanding but slower training
- Larger context = more memory but better long-range dependencies

Some starting points. Small, Medium and Large match the desktop app's **Small (Fast)**, **Medium (Balanced)** and **Large (Quality)** size presets (Large uses 8 heads there).

| Size | Layers | Heads | Embedding | Feed-forward | Context | Notes |
|---|---|---|---|---|---|---|
| Tiny (quick test) | 2 | 4 | 64 | 512 | 64 | Trains in about a minute on a CPU with ~100 KB of text |
| Small | 4 | 4 | 128 | 512 | 256 | A good first real model |
| Medium | 6 | 8 | 256 | 1024 | 512 | Wants a GPU |
| Large | 12 | 8 or 16 | 512 | 2048 | 1024 | Needs a capable GPU; 1024 is the largest context allowed without `--allow-large-context` |

---

## Model Architecture Overview

Prima implements a decoder-only transformer similar to GPT:

```text
Input Text
    ↓
[Tokenizer] → Token IDs (0-258 for the byte tokenizer)
    ↓
[Token Embeddings] → (batch, seq_len, embedding_dim)
    +
[Position Embeddings] → (batch, seq_len, embedding_dim)
    ↓
[Dropout]
    ↓
┌─────────────────────────────────────┐
│         Transformer Block           │  ×4 (num_layers)
│  ┌─────────────────────────────┐    │
│  │   Layer Normalization       │    │
│  │           ↓                 │    │
│  │   Multi-Head Attention      │    │
│  │   (4 heads, causal mask)    │    │
│  │           ↓                 │    │
│  │   Residual Connection       │    │
│  └─────────────────────────────┘    │
│  ┌─────────────────────────────┐    │
│  │   Layer Normalization       │    │
│  │           ↓                 │    │
│  │   Feed-Forward Network      │    │
│  │   (128 → 512 → 128, GELU)   │    │
│  │           ↓                 │    │
│  │   Residual Connection       │    │
│  └─────────────────────────────┘    │
└─────────────────────────────────────┘
    ↓
[Layer Normalization]
    ↓
[Output Projection] → (batch, seq_len, vocab_size), no bias
    ↓
[Softmax] → Probabilities for next token
    ↓
[Sample] → Next token
```

### Multi-Head Attention

The attention mechanism lets each position attend to all previous positions (causal masking prevents attending to future tokens):

```text
Attention(Q, K, V) = softmax(QK^T / √d_k) × V
```

Where:
- Q (Query), K (Key), V (Value) are separate linear projections of the input
- d_k is the dimension of each attention head
- The softmax is masked to prevent attending to future positions

Multiple attention heads let the model attend to different aspects of the input simultaneously.

### Feed-Forward Network

Each transformer block contains a position-wise feed-forward network:

```text
FFN(x) = Linear(Dropout(GELU(Linear(x))))
```

### Training Pipeline

1. **Data loading:** text files are loaded from a directory and processed one at a time
2. **Tokenization:** text is converted to tokens using the configured tokenizer
3. **Batching:** tokens are split into overlapping sequences of `context_size`, shuffled, and grouped into batches
4. **Forward pass:** input sequences are fed through the transformer
5. **Loss calculation:** cross-entropy loss between predictions and targets
6. **Backpropagation:** gradients are computed via automatic differentiation
7. **Optimization:** the AdamW optimizer updates the weights

The cross-entropy loss measures how well the predicted probability distribution matches the actual next token:

```text
Loss = -Σ log(P(correct_token))
```

A random model has a loss of about ln(vocabulary_size) (about 5.6 for the byte tokenizer). As training progresses, the loss should decrease. Each step is traced in detail in [How Training Works](TRAINING.md).

---

## How It Works Under the Hood

### 1. Text to Tokens

The tokenizer converts text into a sequence of token IDs. The exact result depends on the configured tokenizer:

**Byte tokenizer (default):**
```text
"Hello" → [72, 101, 108, 108, 111] (UTF-8 bytes)
        → [75, 104, 111, 111, 114] (with offset +3 for special tokens)
```

**Character tokenizer:**
```text
"Hello" → ['H', 'e', 'l', 'l', 'o'] (characters)
        → [4, 5, 6, 6, 7] (vocabulary indices + 4 special tokens)
```

**Word tokenizer:**
```text
"Hello world" → ["Hello", "world"] (words)
             → [4, 5] (vocabulary indices)
```

**BPE tokenizer:**
```text
"Hello" → ["Hel", "lo"] (subword tokens)
        → [4, 5] (merge-based vocabulary indices)
```

(The character, word and BPE IDs are illustrative; real IDs depend on the vocabulary.)

### 2. Embedding Lookup

Each token ID indexes into an embedding matrix to get a dense vector:

```text
Token 75 → [0.12, -0.34, 0.56, ...] (128-dimensional vector)
```

Position embeddings are added to give the model information about token order:

```text
Final Embedding = Token Embedding + Position Embedding
```

### 3. Attention Mechanism

For each position, the model computes:
1. **Query**: "What am I looking for?"
2. **Key**: "What do I contain?"
3. **Value**: "What information do I provide?"

Attention scores determine how much each position attends to every other position:

```text
Position 4 might attend strongly to positions 0, 2 (high scores)
and weakly to positions 1, 3 (low scores)
```

The causal mask ensures position 4 cannot see positions 5, 6, etc.

### 4. Layer Processing

Each transformer layer refines the representations:
- **Attention**: gathers information from other positions
- **FFN**: processes each position independently
- **Residual connections**: help gradients flow during training
- **Layer norm**: stabilizes training

### 5. Output Projection

The final layer-norm output is projected to the vocabulary size:

```text
[embedding_dim vector] → Linear → [vocabulary_size logits]
```

### 6. Sampling

Logits are converted to probabilities and sampled:

```text
logits = [2.1, -0.5, 1.3, ...]
probs = softmax(logits / temperature)
next_token = sample(probs)  # e.g., token 42
```

### 7. Decoding

The sampled token is converted back to text using the tokenizer's vocabulary:

```text
Byte tokenizer:      Token 114 → Byte 111 → 'o'
Character tokenizer: Token 7   → Character 'o'
Word tokenizer:      Token 42  → Word "world"
BPE tokenizer:       Token 15  → Subword "ing"
```

### Training: Backpropagation

During training:
1. **Forward pass**: compute predictions for all positions
2. **Loss**: compare predictions to the actual next tokens
3. **Backward pass**: compute gradients via the chain rule
4. **Update**: AdamW adjusts weights to reduce the loss

The model learns to predict the next token given all previous tokens, which teaches it patterns in language.

---

## Generation Process

Text generation uses **autoregressive sampling**:

1. Encode the prompt into tokens
2. Feed tokens through the transformer to get logits for the next token (once the text is longer than the context size, only the most recent `context_size` tokens are fed in)
3. Apply temperature scaling: `logits = logits / temperature`
4. Convert logits to probabilities via softmax
5. Sample from the probability distribution
6. Append the new token and repeat until the length limit or an end-of-sequence token

The command-line tool exposes only temperature and length. The desktop app's **Advanced sampling** and the library's `GenerationOptions` add a repetition penalty (applied to the logits before step 3), and top-k and top-p (nucleus) filtering (applied before sampling); `GenerationOptions` also takes a `Seed` for repeatable sampling. A temperature of 0 there means greedy decoding (always the most likely token); the command line requires a temperature above 0.

### Temperature

| Temperature | Effect |
|-------------|--------|
| 0.0-0.5 | More deterministic, repetitive (peaks become sharper) |
| 0.7-0.9 | Balanced creativity |
| 1.0 | Sample from the unmodified distribution (CLI default) |
| above 1.0 | More random, potentially incoherent (distribution flattens) |

The desktop app's **Style** presets set Creative = 1.0, Balanced = 0.7 and Precise = 0.3.

---

## Configuration Parameters

The most-used parameters are below. The complete list, including tokenizer, device and safety settings, is in the [Developer Guide](DEVELOPER_GUIDE.md#configuration-reference); every command-line option is in the [Command-Line Reference](CLI.md).

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `ModelName` | string | "PrimaGPT" | Model identifier |
| `VocabularySize` | int | set by tokenizer | 259 for the byte tokenizer (256 bytes + PAD, BOS, EOS) |
| `EmbeddingDimension` | int | 128 | Size of token embeddings |
| `NumberOfHeads` | int | 4 | Attention heads per layer |
| `NumberOfLayers` | int | 4 | Number of transformer blocks |
| `FeedForwardDimension` | int | 512 | Hidden size in FFN |
| `ContextSize` | int | 128 | Maximum sequence length |
| `DropoutRate` | float | 0.1 | Dropout probability |
| `LearningRate` | float | 0.001 | AdamW optimizer learning rate |
| `BatchSize` | int | 32 | Training batch size |
| `Epochs` | int | 10 | Number of training epochs |

### Command-Line Examples

**Training:**
```bash
Prima.Training MyGPT ./data ./models/mygpt.bin \
    --epochs=20 \
    --layers=6 \
    --embedding=256 \
    --heads=8 \
    --context=256 \
    --ff-dim=1024 \
    --batch=16 \
    --learning-rate=0.0005 \
    --dropout=0.15
```

**Inference:**
```bash
Prima.Inference ./models/mygpt.bin "Once upon a time" \
    --length=200 \
    --temperature=0.8
```

**Fine-Tuning:**
```bash
Prima.FineTuning ./models/base.bin ./fine-tune-data ./models/finetuned.bin \
    --epochs=5 \
    --learning-rate=0.0001
```

---

## Key Source Files

| File | Purpose |
|------|---------|
| `src/Prima.Core/ModelConfiguration.cs` | Configuration parameters |
| `src/Prima.Core/TransformerModel.cs` | Main transformer architecture |
| `src/Prima.Core/TransformerBlock.cs` | Single transformer block |
| `src/Prima.Core/MultiHeadAttention.cs` | Attention mechanism |
| `src/Prima.Core/FeedForward.cs` | Feed-forward network |
| `src/Prima.Core/ByteTokenizer.cs` | Byte-level tokenization (also `CharacterTokenizer.cs`, `WordTokenizer.cs`, `BpeTokenizer.cs`) |
| `src/Prima.Core/LanguageModel.cs` | High-level training/generation API |
| `src/Prima.Core/TextDataLoader.cs` | Data loading and batching |
| `src/Prima.Core/ModelSerializer.cs` | Model metadata save/load |

---

## Glossary

| Term | Definition |
|------|------------|
| **Attention** | Mechanism that lets the model focus on relevant parts of the input |
| **Autoregressive** | Generating one token at a time, using previous tokens as context |
| **Batch** | Group of training examples processed together |
| **Causal Mask** | Prevents attention from seeing future tokens |
| **Embedding** | Dense vector representation of a token |
| **Epoch** | One complete pass through all training data |
| **GELU** | Activation function (Gaussian Error Linear Unit) |
| **Logits** | Raw model outputs before softmax |
| **Residual Connection** | Adding input directly to output (skip connection) |
| **Softmax** | Converts logits to probabilities (0-1, sum to 1) |
| **Token** | Basic unit of text (with the default byte tokenizer, a single byte) |
| **Transformer** | Neural network architecture based on attention |

---

**Next:** [How Training Works](TRAINING.md) · **See also:** [Tokenization](TOKENIZATION.md) · [Command-Line Reference](CLI.md)
