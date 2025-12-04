# Prima Transformer Reference Guide

A beginner-friendly explanation of the core concepts in this GPT-style transformer language model.

---

## Table of Contents

1. [Bytes vs Sequences](#1-bytes-vs-sequences)
2. [Heads and Layers](#2-heads-and-layers)
3. [Context Size](#3-context-size)
4. [Embedding Dimensionality](#4-embedding-dimensionality)
5. [Feed Forward Network](#5-feed-forward-network)
6. [Learning Rate](#6-learning-rate)
7. [Dropout Rate](#7-dropout-rate)
8. [Quick Reference Table](#quick-reference-table)
9. [Model Architecture Overview](#model-architecture-overview)
10. [Configuration Parameters](#configuration-parameters)

---

## 1) Bytes vs Sequences

**Bytes** are like individual LEGO bricks - each character in text gets broken into tiny pieces (0-255). The letter "A" is byte 65, "B" is 66, etc.

**Sequences** are like a train of LEGO bricks snapped together. In Prima, sequences are 128 bytes long (the context size).

**For training:**
- Total bytes = all the text in your training data
- Sequences = bytes chunked into 128-byte pieces that the model learns from one at a time

If you have 12,800 bytes of text, that's 100 sequences of 128 bytes each.

### Tokenization in Prima

Prima uses **byte-level tokenization**:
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
- Head dimension = embedding_dimension / number_of_heads (e.g., 128 / 4 = 32)
- Attention formula: `Attention(Q,K,V) = softmax(QK^T / sqrt(d_k)) * V`
- Causal masking prevents the model from "seeing the future" during training

---

## 3) Context Size

**Context size** (default: 128 bytes) is the model's "memory window" - how many bytes it can see at once when predicting the next byte.

Think of it like reading through a tiny window that only shows 128 characters. The model can't see anything before or after that window.

### Trade-offs

| Larger Context | Smaller Context |
|----------------|-----------------|
| Understands longer passages | Limited memory |
| More memory usage | Faster training |
| Slower training | Less coherent long text |
| Better for complex tasks | Good for simple patterns |

---

## 4) Embedding Dimensionality

**Embedding dimension** (default: 128) is how many numbers describe each byte.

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

Attention says "these bytes are related." The FFN then processes that information:

```
Input (128 dims) → Expand to 512 dims → Apply GELU activation → Shrink back to 128 dims
```

It's like:
1. Take notes (128 bullet points)
2. Elaborate on each point (expand to 512)
3. Filter out the unimportant stuff
4. Summarize back to 128 bullet points

### Structure in Code

```
Linear(embedding_dim → ff_dim) → GELU → Dropout → Linear(ff_dim → embedding_dim)
```

The FFN dimension is typically 4x the embedding dimension (128 × 4 = 512).

---

## 6) Learning Rate

**Learning rate** (default: 0.001) is how big of steps the model takes when learning.

Imagine searching for the lowest point in a valley while blindfolded:
- **High learning rate**: Big jumps - might overshoot the bottom, bounce around
- **Low learning rate**: Tiny steps - very slow but precise
- **Just right**: Gets to the bottom efficiently

0.001 means "adjust weights by 0.1% of the error each step."

### Guidelines

| Learning Rate | Behavior |
|---------------|----------|
| Too high (>0.01) | Unstable training, loss explodes |
| High (0.001-0.01) | Fast but potentially unstable |
| Medium (0.0001-0.001) | Balanced speed and stability |
| Low (<0.0001) | Very stable but slow |

Prima uses the **AdamW optimizer**, which adapts the learning rate per-parameter.

---

## 7) Dropout Rate

**Dropout** (default: 0.1 = 10%) is like randomly covering your eyes during practice.

During training, 10% of neurons are randomly "turned off" each step. This forces the model to not rely too heavily on any single neuron - like a team where everyone needs to know everyone else's job.

Result: The model generalizes better and doesn't just memorize the training data.

### Where Dropout is Applied

- After attention layers
- Inside the feed-forward network
- Helps prevent overfitting on small datasets

### Guidelines

| Dropout Rate | Use Case |
|--------------|----------|
| 0.0 | Large datasets, no overfitting |
| 0.1 | Default, balanced regularization |
| 0.2-0.3 | Small datasets, high overfitting risk |
| >0.5 | Usually too aggressive |

---

## Quick Reference Table

| Concept | Default | Simple Analogy |
|---------|---------|----------------|
| Bytes | - | Individual LEGO bricks |
| Sequences | 128 bytes | A train of 128 bricks |
| Layers | 4 | Floors in a building |
| Heads | 4 | People reading the same text |
| Context Size | 128 | Size of your reading window |
| Embedding Dim | 128 | How many traits describe each byte |
| FFN Dimension | 512 | Scratch space for thinking |
| Learning Rate | 0.001 | Step size when learning |
| Dropout | 0.1 | Practice with random blindfolds |
| Batch Size | 32 | Examples learned together |
| Epochs | 10 | Times through all data |
| Vocabulary | 259 | 256 bytes + 3 special tokens |

---

## Model Architecture Overview

```
Input Text
    ↓
[Byte-Level Tokenizer] → Token IDs (0-258)
    ↓
[Token Embeddings] → (batch, seq_len, embedding_dim)
    +
[Position Embeddings] → (batch, seq_len, embedding_dim)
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
│  │   (128 → 512 → 128)         │    │
│  │           ↓                 │    │
│  │   Residual Connection       │    │
│  └─────────────────────────────┘    │
└─────────────────────────────────────┘
    ↓
[Layer Normalization]
    ↓
[Output Projection] → (batch, seq_len, vocab_size)
    ↓
[Softmax] → Probabilities for next token
    ↓
[Sample] → Next token
```

---

## Configuration Parameters

### Full Parameter List

| Parameter | Type | Default | Description |
|-----------|------|---------|-------------|
| `VocabularySize` | int | 259 | 256 bytes + 3 special tokens (PAD, BOS, EOS) |
| `EmbeddingDimension` | int | 128 | Size of token embeddings |
| `NumberOfHeads` | int | 4 | Attention heads per layer |
| `NumberOfLayers` | int | 4 | Number of transformer blocks |
| `FeedForwardDimension` | int | 512 | Hidden size in FFN |
| `ContextSize` | int | 128 | Maximum sequence length |
| `DropoutRate` | float | 0.1 | Dropout probability |
| `LearningRate` | float | 0.001 | AdamW optimizer learning rate |
| `BatchSize` | int | 32 | Training batch size |
| `Epochs` | int | 10 | Number of training epochs |
| `ModelName` | string | "PrimaGPT" | Model identifier |

### Command-Line Usage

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
| `Prima.Core/ModelConfiguration.cs` | Configuration parameters |
| `Prima.Core/TransformerModel.cs` | Main transformer architecture |
| `Prima.Core/TransformerBlock.cs` | Single transformer block |
| `Prima.Core/MultiHeadAttention.cs` | Attention mechanism |
| `Prima.Core/FeedForward.cs` | Feed-forward network |
| `Prima.Core/Tokenizer.cs` | Byte-level tokenization |
| `Prima.Core/LanguageModel.cs` | High-level training/generation API |
| `Prima.Core/TextDataLoader.cs` | Data loading and batching |
| `Prima.Core/ModelSerializer.cs` | Model save/load |

---

## Generation Process

Text generation uses **autoregressive sampling**:

1. Encode prompt into byte tokens
2. Feed tokens through transformer to get logits
3. Apply temperature scaling: `logits = logits / temperature`
4. Convert logits to probabilities via softmax
5. Sample from probability distribution
6. Append new token and repeat until done

### Temperature

| Temperature | Effect |
|-------------|--------|
| 0.0-0.5 | More deterministic, repetitive |
| 0.7-0.9 | Balanced creativity |
| 1.0+ | More random, creative, potentially incoherent |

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
| **Token** | Basic unit of text (in Prima, a single byte) |
| **Transformer** | Neural network architecture based on attention |
