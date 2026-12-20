# Tokenization Guide

**What this covers:** the four tokenizers built into Prima and how to choose and configure them, followed by a broader tour of tokenization strategies (byte, character, word, BPE, WordPiece, Unigram, SentencePiece) and their trade-offs.
**Who it's for:** anyone choosing a `--tokenizer`, and anyone curious how modern language models turn text into numbers. If you just want results, keep the default (`byte`).

## Contents

1. [Tokenizers in Prima](#tokenizers-in-prima)
2. [What Is Tokenization?](#what-is-tokenization)
3. [Byte-Level Tokenization](#byte-level-tokenization)
4. [Character-Level Tokenization](#character-level-tokenization)
5. [Word-Level Tokenization](#word-level-tokenization)
6. [Subword Tokenization](#subword-tokenization)
   - [Byte Pair Encoding (BPE)](#byte-pair-encoding-bpe)
   - [WordPiece](#wordpiece)
   - [Unigram](#unigram)
   - [SentencePiece](#sentencepiece)
7. [Comparison Matrix](#comparison-matrix)
8. [The Trade-off Spectrum](#the-trade-off-spectrum)
9. [Language and Domain Considerations](#language-and-domain-considerations)
10. [What Modern LLMs Use](#what-modern-llms-use)
11. [Why Byte-Level Is Prima's Default](#why-byte-level-is-primas-default)
12. [Going Further](#going-further)

---

## Tokenizers in Prima

Prima ships four tokenizers behind the `ITokenizer` interface. Choose one with `--tokenizer` when training (CLI), **Training → Model → Advanced → Tokenizer type** (desktop), or `ModelConfiguration.TokenizerType` (API). The tokenizer, including its vocabulary, is saved in the model's `.json` metadata, so inference and fine-tuning always reuse the right one automatically.

| Tokenizer | `--tokenizer` | Vocabulary size | Files needed | Unknown input | Best for |
|---|---|---|---|---|---|
| **Byte** (default) | `byte` | 259 | none | impossible: every byte has a token | Any text, any language; first models |
| **Character** | `character` (or `char`) | 4 + number of characters | none (`--charset` optional) | becomes `UNK` | One token per visible character, emoji-friendly |
| **Word** | `word` | 4 + words in the vocabulary file | `--vocab` | becomes `UNK` | Small, fixed-vocabulary domains |
| **BPE** | `bpe` | entries in the vocabulary file, special tokens included (typically 4,000–50,000) | `--vocab` and `--merges` | becomes `UNK` | Larger datasets; shorter sequences |

```bash
# Character tokenizer with the extended ASCII set
Prima.Training MyGPT ./data ./models/mygpt.bin --tokenizer=char --charset=extended

# BPE with your own vocabulary and merges
Prima.Training MyGPT ./data ./models/mygpt.bin --tokenizer=bpe --vocab=./tok/vocab.txt --merges=./tok/merges.txt
```

> [!NOTE]
> The desktop app needs no tokenizer files: it builds the vocabulary from your training data. **Character** uses every character in the data plus printable ASCII, newline and tab. **Word** keeps the most frequent words (up to **Vocabulary size**, 20,000 by default, words seen at least twice), or uses a word list you pick. **BPE** learns merges up to **Vocabulary size** (4,000 by default). The result is saved in the model's `.json` metadata like any other tokenizer. The same builder is available from the API (see [Creating Vocabulary Files](#creating-vocabulary-files)).

### Byte Tokenizer (Default)

Maps each UTF-8 byte (0-255) to a token. No vocabulary training required. Source: `src/Prima.Core/ByteTokenizer.cs`.

| Token ID | Meaning |
|----------|---------|
| 0 | PAD (padding) |
| 1 | BOS (beginning of sequence) |
| 2 | EOS (end of sequence) |
| 3-258 | Byte values 0-255 |

- **Vocabulary size:** 259 tokens
- **Pros:** handles any text, no out-of-vocabulary tokens, works with any language
- **Cons:** multi-byte characters (e.g., emoji, CJK) become multiple tokens

### Character Tokenizer

Maps each Unicode text element (grapheme, so an emoji with modifiers is one character) to a token. Source: `src/Prima.Core/CharacterTokenizer.cs`.

| Token ID | Meaning |
|----------|---------|
| 0 | PAD (padding) |
| 1 | BOS (beginning of sequence) |
| 2 | EOS (end of sequence) |
| 3 | UNK (unknown character) |
| 4+ | Characters from the character set |

- **Vocabulary size:** 4 + number of characters in the set
- **Character set** (`--charset`):
  - `ascii` (default when `--charset` is omitted): the 95 printable ASCII characters (space through `~`)
  - `extended`: code points 0-255
  - any other value: the literal characters you list, e.g. `--charset="abcdefghijklmnopqrstuvwxyz .,!?"`. The list is read one UTF-16 code unit at a time, so it cannot include emoji or other characters outside the Basic Multilingual Plane; to get those, let the desktop app or `TokenizerBuilder` build the set from your data.
- **Pros:** one token per visual character; handles emoji correctly when the set comes from your data
- **Cons:** characters outside the set become UNK. Note that the `ascii` and literal sets have no newline unless you include one, so with `ascii` every line break in your data becomes UNK (and is dropped on decoding).

### Word Tokenizer

Maps each word or punctuation mark to a token. Text is split with the pattern `\w+|[^\w\s]`, and matching is case-insensitive. Source: `src/Prima.Core/WordTokenizer.cs`.

| Token ID | Meaning |
|----------|---------|
| 0 | PAD (padding) |
| 1 | BOS (beginning of sequence) |
| 2 | EOS (end of sequence) |
| 3 | UNK (unknown word) |
| 4+ | Words from the vocabulary |

- **Vocabulary size:** 4 + number of distinct words in the vocabulary file (blank lines are ignored; words differing only in case count once)
- **Required:** `--vocab=<path>`, a text file with one word per line. Do not list the special tokens; IDs 0-3 are reserved automatically.
- **Decoding:** a space is inserted only between two consecutive words, so `Hello, world!` comes back as `hello,world!` (in the vocabulary file's capitalization); the original spacing and line breaks are not preserved
- **Pros:** semantic tokens, compact sequences
- **Cons:** large vocabulary; words not in the vocabulary become UNK

### BPE Tokenizer

Byte Pair Encoding for subword tokenization; balances vocabulary size against coverage. Source: `src/Prima.Core/BpeTokenizer.cs`.

| Token ID | Meaning |
|----------|---------|
| 0 | PAD (padding) |
| 1 | BOS (beginning of sequence) |
| 2 | EOS (end of sequence) |
| 3 | UNK (unknown token) |
| 4+ | Subword tokens |

- **Vocabulary size:** the number of entries in the vocabulary (the desktop app builds 4,000 by default; 8,000-50,000 is common for larger corpora)
- **Required:** `--vocab=<path>` and `--merges=<path>`:
  - **Vocabulary file:** one token per line, in ID order (line *n* is token ID *n*, counting from 0). The first four lines must be `<PAD>`, `<BOS>`, `<EOS>` and `<UNK>`, because IDs 0-3 are always treated as those special tokens. Blank and whitespace-only lines are skipped.
  - **Merges file:** one merge per line, in the order learned, written as `left right` and split at the first space.
- **Pre-tokenization:** text is first split with a GPT-2-style pattern (contractions, words and numbers with an optional leading space, punctuation runs, whitespace), then merges are applied within each piece. A character with no vocabulary entry becomes UNK.
- **Pros:** good balance of vocabulary size and coverage; handles rare words
- **Cons:** requires training or pre-trained vocabulary/merges files

> [!WARNING]
> The plain-text files cannot represent tokens that contain spaces or line breaks, and Prima's own BPE training produces such tokens (for example ` the`, with a leading space). A vocabulary written with `BpeTokenizer.Save` therefore does not load back with the same IDs through `--vocab` / `--merges`. To train with a BPE vocabulary learned by Prima, build it in the desktop app or pass the tokenizer object to the `LanguageModel` constructor; the model's `.json` metadata stores it losslessly.

### Creating Vocabulary Files

Prima.Core can build vocabularies from your own text. `TokenizerBuilder` is what the desktop app uses; it streams the texts (each text is one document, for example one file or one JSONL record):

```csharp
using Prima.Core;

// Build Character, Word or BPE from the training data, as the desktop app does
TrainingDataSource data = TrainingDataSource.Discover("./data");   // .txt/.md/.text/.jsonl directly inside the folder, or one file
ITokenizer tokenizer = TokenizerBuilder.Build(
    TokenizerType.Bpe,
    data.EnumerateTrainingTexts(),
    new TokenizerBuildOptions { VocabularySize = 4000 });
using var model = new LanguageModel(config, tokenizer);           // saved into the model's .json metadata

// BPE from many documents (deterministic; stops early if no pair occurs MinPairFrequency times)
BpeTokenizer bpeFromFiles = BpeTokenizer.Train(Directory.EnumerateFiles("./data", "*.txt").Select(File.ReadAllText), vocabSize: 8000, minPairFrequency: 2);

string corpus = File.ReadAllText("./data/corpus.txt");

// Word vocabulary: most frequent words, seen at least twice
WordTokenizer words = WordTokenizer.FromText(corpus, maxVocabularySize: 50000, minFrequency: 2);
words.SaveVocabulary("./tok/words.txt");

// BPE: learn merges up to the target vocabulary size
// (Save writes text files; see the warning above before reusing them with --vocab/--merges)
BpeTokenizer bpe = BpeTokenizer.Train(corpus, vocabSize: 8000);
bpe.Save("./tok/vocab.txt", "./tok/merges.txt");

// Character set taken from the corpus
CharacterTokenizer chars = CharacterTokenizer.FromText(corpus);
```

Then pass the files with `--vocab` / `--merges` (the word list round-trips cleanly; for BPE see the warning above). A tokenizer built in code needs no files at all: pass it to the `LanguageModel` constructor and it is saved with the model. The interactive test console's `tokenize` and `vocab` commands are handy for checking the result (see [CLI → Interactive Test Console](CLI.md#interactive-test-console)).

---

## What Is Tokenization?

Tokenization converts raw text into a sequence of integers (token IDs) that a neural network can process.

```text
Text: "Hello, world!"
          ↓
    [Tokenization]
          ↓
Tokens: [15496, 11, 995, 0]  (example token IDs)
          ↓
    [Embedding Lookup]
          ↓
Vectors: [[0.1, -0.2, ...], [0.3, 0.1, ...], ...]
```

### Why It Matters

The tokenization strategy directly affects:

| Aspect | Impact |
|--------|--------|
| **Sequence length** | Longer sequences = more computation (attention is O(n²)) |
| **Vocabulary size** | Larger vocabulary = bigger embedding matrix = more memory |
| **Out-of-vocabulary handling** | Can the model handle words it's never seen? |
| **Cross-lingual fairness** | Are all languages tokenized equally efficiently? |
| **Semantic meaning** | Do tokens correspond to meaningful units? |

---

## Byte-Level Tokenization

**Prima's default.**

### Algorithm

```text
1. Convert text to UTF-8 bytes
2. Each byte (0-255) becomes a token
3. Add offset for special tokens (PAD, BOS, EOS)

Text: "Hello"
UTF-8 bytes: [72, 101, 108, 108, 111]
With offset 3: [75, 104, 111, 111, 114]
```

### Implementation (Prima's `ByteTokenizer.cs`)

```csharp
public long[] Encode(string text)
{
    byte[] bytes = Encoding.UTF8.GetBytes(text);
    long[] tokens = new long[bytes.Length];

    for (int i = 0; i < bytes.Length; i++)
    {
        tokens[i] = bytes[i] + ByteOffset;  // ByteOffset = 3
    }

    return tokens;
}
```

### Examples

| Text | UTF-8 Bytes | Tokens | Count |
|------|-------------|--------|-------|
| "Hi" | [72, 105] | [75, 108] | 2 |
| "Hello" | [72, 101, 108, 108, 111] | [75, 104, 111, 111, 114] | 5 |
| "café" | [99, 97, 102, 195, 169] | [102, 100, 105, 198, 172] | 5 |
| "你好" | [228, 189, 160, 229, 165, 189] | [231, 192, 163, 232, 168, 192] | 6 |
| "😀" | [240, 159, 152, 128] | [243, 162, 155, 131] | 4 |

### Advantages

| Advantage | Explanation |
|-----------|-------------|
| **Minimal vocabulary** | Only 259 tokens (256 bytes + 3 special tokens) |
| **Zero unknown tokens** | Any valid UTF-8 sequence can be encoded |
| **Language agnostic** | Same algorithm for all languages, scripts, emoji |
| **Simple implementation** | No tokenizer training, no vocabulary files |
| **Handles anything** | Code, binary data, typos, neologisms all work |
| **Deterministic** | Same input always produces same output |
| **Small embedding matrix** | 259 × embedding_dim (vs 50,000+ for other methods) |

### Disadvantages

| Disadvantage | Explanation |
|--------------|-------------|
| **Long sequences** | "Hello" = 5 tokens (vs 1 with word-level) |
| **Inefficient for non-ASCII** | Chinese: 3 bytes/char, Emoji: 4 bytes/char |
| **Limited effective context** | 128 bytes ≈ 25 English words, or ~42 Chinese characters |
| **Harder learning** | Model must learn [195, 169] = "é" |
| **More computation** | Longer sequences = O(n²) attention cost |
| **No semantic boundaries** | Tokens don't align with meaningful units |

### UTF-8 Encoding Reference

| Character Type | Bytes | Example |
|----------------|-------|---------|
| ASCII (English, digits) | 1 | 'A' = [65] |
| Latin extended (accents) | 2 | 'é' = [195, 169] |
| CJK (Chinese, Japanese, Korean) | 3 | '中' = [228, 184, 173] |
| Emoji, rare scripts | 4 | '😀' = [240, 159, 152, 128] |

---

## Character-Level Tokenization

### Algorithm

```text
1. Split text into individual characters (Unicode code points)
2. Map each character to a token ID via vocabulary lookup
3. Handle unknown characters with <UNK> or fallback

Text: "Hello"
Characters: ['H', 'e', 'l', 'l', 'o']
Token IDs: [42, 15, 22, 22, 25]  (from vocabulary)
```

### Implementation

```python
class CharacterTokenizer:
    def __init__(self, chars):
        self.char_to_id = {c: i for i, c in enumerate(chars)}
        self.id_to_char = {i: c for i, c in enumerate(chars)}
        self.unk_id = len(chars)

    def encode(self, text):
        return [self.char_to_id.get(c, self.unk_id) for c in text]

    def decode(self, ids):
        return ''.join(self.id_to_char.get(i, '<UNK>') for i in ids)
```

### Examples

| Text | Characters | Token Count |
|------|------------|-------------|
| "Hello" | ['H', 'e', 'l', 'l', 'o'] | 5 |
| "café" | ['c', 'a', 'f', 'é'] | 4 |
| "你好" | ['你', '好'] | 2 |
| "😀" | ['😀'] | 1 |

### Advantages

| Advantage | Explanation |
|-----------|-------------|
| **Fairer across languages** | Chinese character = 1 token (vs 3 for byte-level) |
| **Intuitive units** | Each token is a readable character |
| **Handles emoji well** | 1 emoji = 1 token |
| **Moderate vocabulary** | Can limit to common characters |

### Disadvantages

| Disadvantage | Explanation |
|--------------|-------------|
| **Large vocabulary for full Unicode** | ~150,000 assigned code points |
| **Unknown character problem** | Rare characters may not be in vocabulary |
| **Still long sequences** | "Hello" still = 5 tokens |
| **Morphology challenges** | No concept of word boundaries |

### Vocabulary Size Options

| Approach | Vocabulary Size | Handles |
|----------|----------------|---------|
| ASCII only | 128 | English, basic punctuation |
| Extended ASCII | 256 | Western European languages |
| Common Unicode | ~10,000 | Most modern languages |
| Full Unicode | ~150,000 | Everything including ancient scripts |

---

## Word-Level Tokenization

### Algorithm

```text
1. Split text on whitespace and punctuation
2. Look up each word in vocabulary
3. Map unknown words to <UNK>

Text: "Hello, world!"
Words: ["Hello", ",", "world", "!"]
Token IDs: [4523, 2, 8921, 3]  (from vocabulary)
```

### Implementation

```python
import re

class WordTokenizer:
    def __init__(self, vocab):
        self.word_to_id = {w: i for i, w in enumerate(vocab)}
        self.id_to_word = {i: w for i, w in enumerate(vocab)}
        self.unk_id = self.word_to_id.get('<UNK>', 0)

    def tokenize(self, text):
        # Split on whitespace and punctuation
        return re.findall(r'\w+|[^\w\s]', text)

    def encode(self, text):
        words = self.tokenize(text)
        return [self.word_to_id.get(w, self.unk_id) for w in words]
```

### Examples

| Text | Words | Token Count |
|------|-------|-------------|
| "Hello world" | ["Hello", "world"] | 2 |
| "I'm happy!" | ["I", "'", "m", "happy", "!"] | 5 |
| "New York City" | ["New", "York", "City"] | 3 |
| "TorchSharp" | ["TorchSharp"] or \<UNK\> | 1 or \<UNK\> |

### Advantages

| Advantage | Explanation |
|-----------|-------------|
| **Short sequences** | "Hello world" = 2 tokens |
| **Semantically meaningful** | Each token is a complete word |
| **Fast inference** | Fewer tokens to process |
| **Interpretable** | Easy to understand token boundaries |

### Disadvantages

| Disadvantage | Explanation |
|--------------|-------------|
| **Huge vocabulary** | English alone has 170,000+ words |
| **Out-of-vocabulary (OOV)** | New words, typos, names → \<UNK\> |
| **No morphology** | "run", "runs", "running" are separate tokens |
| **Language-specific** | Word boundaries differ by language |
| **Poor for agglutinative languages** | Finnish, Turkish have millions of word forms |
| **Compounds** | "New York" should be one concept but is 2 tokens |

### The OOV Problem

```text
Training vocabulary: ["hello", "world", "the", "cat", ...]

At inference time:
  "Hello" → <UNK>  (case sensitive!)
  "covfefe" → <UNK>  (new word)
  "café" → <UNK>  (accent)
  "TensorFlow" → <UNK>  (technical term)
```

(Prima's `WordTokenizer` matches case-insensitively, so the first case would not happen there; the others would.)

This is why word-level tokenization is rarely used in modern LLMs.

---

## Subword Tokenization

Subword methods split text into pieces that are:
- Larger than characters (more efficient)
- Smaller than words (handles OOV)
- Learned from data (adapts to domain)

### Byte Pair Encoding (BPE)

**Used by: GPT-2, GPT-3, GPT-4, LLaMA, many others**

#### Algorithm

```text
1. Start with character (or byte) vocabulary
2. Count all adjacent pairs in training corpus
3. Merge most frequent pair into new token
4. Repeat until desired vocabulary size

Example training:
  Corpus: "low lower lowest"

  Initial: ['l', 'o', 'w', ' ', 'l', 'o', 'w', 'e', 'r', ' ', 'l', 'o', 'w', 'e', 's', 't']

  Most frequent pair: ('l', 'o') appears 3 times
  After merge: ['lo', 'w', ' ', 'lo', 'w', 'e', 'r', ' ', 'lo', 'w', 'e', 's', 't']

  Most frequent pair: ('lo', 'w') appears 3 times
  After merge: ['low', ' ', 'low', 'e', 'r', ' ', 'low', 'e', 's', 't']

  Most frequent pair: ('low', 'e') appears 2 times
  After merge: ['low', ' ', 'lowe', 'r', ' ', 'lowe', 's', 't']

  ... continue until vocabulary size reached
```

#### Implementation

```python
import re
from collections import Counter

def get_pairs(word):
    """Get all adjacent pairs in a word."""
    return [(word[i], word[i+1]) for i in range(len(word)-1)]

def train_bpe(corpus, num_merges):
    """Train BPE tokenizer."""
    # Start with character vocabulary
    vocab = list(set(corpus))

    # Tokenize corpus into characters
    words = corpus.split()
    word_freqs = Counter(words)
    splits = {word: list(word) for word in word_freqs}

    merges = {}

    for i in range(num_merges):
        # Count pairs
        pair_freqs = Counter()
        for word, freq in word_freqs.items():
            pairs = get_pairs(splits[word])
            for pair in pairs:
                pair_freqs[pair] += freq

        if not pair_freqs:
            break

        # Find most frequent pair
        best_pair = pair_freqs.most_common(1)[0][0]
        merges[best_pair] = ''.join(best_pair)

        # Merge in all words
        for word in splits:
            new_split = []
            i = 0
            while i < len(splits[word]):
                if i < len(splits[word]) - 1:
                    pair = (splits[word][i], splits[word][i+1])
                    if pair == best_pair:
                        new_split.append(merges[pair])
                        i += 2
                        continue
                new_split.append(splits[word][i])
                i += 1
            splits[word] = new_split

        vocab.append(merges[best_pair])

    return vocab, merges
```

#### Encoding with BPE

```python
def encode_bpe(text, merges):
    """Encode text using learned BPE merges."""
    words = text.split()
    encoded = []

    for word in words:
        tokens = list(word)

        # Apply merges in order learned
        for pair, merged in merges.items():
            i = 0
            while i < len(tokens) - 1:
                if (tokens[i], tokens[i+1]) == pair:
                    tokens = tokens[:i] + [merged] + tokens[i+2:]
                else:
                    i += 1

        encoded.extend(tokens)

    return encoded
```

#### Examples (GPT-style BPE)

| Text | Tokens | Count |
|------|--------|-------|
| "Hello" | ["Hello"] | 1 |
| "hello" | ["hello"] | 1 |
| "unhappiness" | ["un", "happiness"] | 2 |
| "transformers" | ["transform", "ers"] | 2 |
| "TorchSharp" | ["Torch", "Sharp"] | 2 |
| "你好" | ["你", "好"] | 2 |

#### Advantages

| Advantage | Explanation |
|-----------|-------------|
| **No OOV** | Falls back to characters/bytes for unknown sequences |
| **Efficient** | Common words = 1 token, rare words = multiple tokens |
| **Learns morphology** | "un-" and "-ing" become tokens |
| **Balanced vocabulary** | Configurable size (typically 32K-100K) |
| **Data-driven** | Adapts to training corpus |

#### Disadvantages

| Disadvantage | Explanation |
|--------------|-------------|
| **Requires training** | Must build vocabulary from representative corpus |
| **Deterministic but complex** | Same input → same output, but rules are learned |
| **Tokenization artifacts** | "Hello" vs "hello" may tokenize differently |
| **Language bias** | Trained mostly on English → inefficient for other languages |

---

### WordPiece

**Used by: BERT, DistilBERT, ELECTRA**

#### Difference from BPE

- BPE merges based on **frequency**
- WordPiece merges based on **likelihood** (which merge increases corpus probability most)

#### Algorithm

```text
1. Start with character vocabulary
2. For each possible merge, compute change in likelihood:
   score = freq(ab) / (freq(a) * freq(b))
3. Perform merge with highest score
4. Repeat until vocabulary size reached
```

#### Special Markers

WordPiece uses `##` to mark continuation tokens:

```text
"playing" → ["play", "##ing"]
"unhappy" → ["un", "##happy"]
```

#### Examples

| Text | Tokens |
|------|--------|
| "Hello" | ["Hello"] |
| "playing" | ["play", "##ing"] |
| "unhappiness" | ["un", "##happi", "##ness"] |
| "embeddings" | ["em", "##bed", "##ding", "##s"] |

#### Advantages over BPE

| Advantage | Explanation |
|-----------|-------------|
| **Linguistically motivated** | Merges that increase model likelihood |
| **Better morphology** | Continuation markers preserve word boundaries |

#### Disadvantages

| Disadvantage | Explanation |
|--------------|-------------|
| **More complex training** | Likelihood computation is expensive |
| **Continuation markers** | Adds complexity to tokenization |

---

### Unigram

**Used by: T5, ALBERT, XLNet (via SentencePiece)**

#### Difference from BPE/WordPiece

- BPE/WordPiece: Start small, add tokens by merging
- Unigram: Start large, remove tokens by pruning

#### Algorithm

```text
1. Start with large vocabulary (all substrings up to length N)
2. Compute probability of each token using EM algorithm
3. For each token, compute loss if removed
4. Remove tokens with smallest loss (keep vocabulary diverse)
5. Repeat until desired vocabulary size
```

#### Probabilistic Tokenization

Unigram can produce multiple valid tokenizations with probabilities:

```text
"hello" could be:
  ["hello"]      probability: 0.7
  ["hel", "lo"]  probability: 0.2
  ["h", "ello"]  probability: 0.1
```

Usually the most probable tokenization is used, but sampling adds regularization.

#### Advantages

| Advantage | Explanation |
|-----------|-------------|
| **Probabilistic** | Can sample different tokenizations (regularization) |
| **Subword regularization** | Improves robustness |
| **Clean algorithm** | Principled statistical approach |

#### Disadvantages

| Disadvantage | Explanation |
|--------------|-------------|
| **Non-deterministic option** | Same input can produce different outputs |
| **Complex training** | EM algorithm is computationally expensive |

---

### SentencePiece

**Library used by: T5, LLaMA, PaLM, many multilingual models**

SentencePiece is not a tokenization algorithm itself, but a library that implements BPE and Unigram with important additions.

#### Key Features

1. **Language-independent**: Treats text as raw bytes/characters, no pre-tokenization
2. **Whitespace handling**: Encodes spaces as ▁ (U+2581)
3. **Reversible**: Can perfectly reconstruct original text
4. **Subword regularization**: Optional probabilistic tokenization

#### Whitespace Encoding

```text
"Hello world" → ["▁Hello", "▁world"]
"New York" → ["▁New", "▁York"]

Note: ▁ marks "start of word", not space character
```

#### Why This Matters

```text
Without ▁ marker:
  "New York" → ["New", "York"]
  "NewYork"  → ["New", "York"]
  These look identical to the model!

With ▁ marker:
  "New York" → ["▁New", "▁York"]
  "NewYork"  → ["▁NewYork"] or ["▁New", "York"]
  Model knows "York" follows a space vs "York" continues "New"
```

#### Training SentencePiece

```python
import sentencepiece as spm

# Train
spm.SentencePieceTrainer.train(
    input='corpus.txt',
    model_prefix='my_tokenizer',
    vocab_size=32000,
    model_type='bpe'  # or 'unigram'
)

# Load and use
sp = spm.SentencePieceProcessor()
sp.load('my_tokenizer.model')

tokens = sp.encode('Hello world', out_type=str)
# ['▁Hello', '▁world']

ids = sp.encode('Hello world', out_type=int)
# [12345, 6789]
```

---

## Comparison Matrix

### Vocabulary and Sequence Length

| Method | Vocabulary Size | "Hello world" | "你好世界" | "unhappiness" |
|--------|----------------|---------------|-----------|---------------|
| Byte | 259 | 11 tokens | 12 tokens | 11 tokens |
| Character | ~100K | 11 tokens | 4 tokens | 11 tokens |
| Word | ~50K+ | 2 tokens | 2-4 tokens | 1 token or OOV |
| BPE (32K) | 32,000 | 2 tokens | 2-4 tokens | 2-3 tokens |
| WordPiece (30K) | 30,000 | 2 tokens | 4-8 tokens | 3-4 tokens |
| Unigram (32K) | 32,000 | 2 tokens | 2-4 tokens | 2-3 tokens |

### Feature Comparison

| Feature | Byte | Char | Word | BPE | WordPiece | Unigram |
|---------|------|------|------|-----|-----------|---------|
| No OOV | ✓ | ✗ | ✗ | ✓ | ✓ | ✓ |
| Small vocabulary | ✓ | ✗ | ✗ | ✗ | ✗ | ✗ |
| Short sequences | ✗ | ✗ | ✓ | ✓ | ✓ | ✓ |
| No training needed | ✓ | ✓ | ✗ | ✗ | ✗ | ✗ |
| Language agnostic | ✓ | ✓ | ✗ | ✗* | ✗* | ✓* |
| Deterministic | ✓ | ✓ | ✓ | ✓ | ✓ | ✗** |
| Simple implementation | ✓ | ✓ | ✓ | ✗ | ✗ | ✗ |

\* With SentencePiece
\** Can be made deterministic by always choosing most probable

### Computational Cost

| Method | Encoding Speed | Vocabulary memory | Vocabulary training |
|--------|---------------|-------------------|---------------------|
| Byte | Fastest | Negligible (fixed 256 entries) | None |
| Character | Fast | Small (grows with the character set) | None, or one pass to collect characters |
| Word | Fast | Large (one entry per word) | One counting pass |
| BPE | Medium | Moderate (vocabulary + merge list) | Seconds to hours, depending on corpus and vocabulary size |
| WordPiece | Slower | Moderate | Seconds to hours |
| Unigram | Medium | Moderate | Seconds to hours |

---

## The Trade-off Spectrum

```text
Vocabulary Size vs Sequence Length

Small Vocab                                    Large Vocab
Long Sequences                                 Short Sequences
     │                                              │
     ▼                                              ▼
   Byte ──── Character ──── BPE/Unigram ──── Word
    259        ~100K          32K-100K         50K+
     │            │               │              │
     │            │               │              │
  Simple      Fair for      Best balance     Fast but
  Universal   all langs     (most common)    OOV problems
```

### The Sweet Spot

Most production LLMs use **BPE or Unigram with 32K-100K vocabulary** because:

1. Common words/phrases → single token (efficient)
2. Rare words → multiple tokens (no OOV)
3. Reasonable vocabulary size (manageable embedding matrix)
4. Learned from data (adapts to domain)

---

## Language and Domain Considerations

### Language Efficiency

Different languages have different tokenization efficiency:

| Language | Avg Characters/Token (BPE 50K) | Notes |
|----------|-------------------------------|-------|
| English | ~4.0 | Baseline (most training data) |
| Spanish | ~3.5 | Similar to English |
| German | ~3.0 | Compound words |
| Chinese | ~1.5 | Each character often = 1 token |
| Japanese | ~1.2 | Mix of scripts |
| Korean | ~1.3 | Syllable blocks |
| Arabic | ~2.5 | Right-to-left, complex morphology |
| Hindi | ~2.0 | Devanagari script |

### The Multilingual Tax

Non-English languages pay a "tax" in token count:

```text
English:  "Hello, how are you?" → 6 tokens
Chinese:  "你好，你怎么样？" → 10 tokens (same meaning, more tokens)
Japanese: "こんにちは、お元気ですか？" → 14 tokens
```

This means:
- More computation per concept for non-English
- Less effective context for non-English
- Potential quality differences

### Domain-Specific Tokenization

Code, math, and technical text benefit from domain-specific tokenizers:

```text
Generic BPE:
  "def function(x):" → ["def", " function", "(", "x", "):", ] 5 tokens
  "∂f/∂x = 2x" → ["∂", "f", "/", "∂", "x", " =", " 2", "x"] 8 tokens

Code-trained BPE:
  "def function(x):" → ["def ", "function", "(x):"] 3 tokens

Math-aware tokenizer:
  "∂f/∂x = 2x" → ["∂f/∂x", " = ", "2x"] 3 tokens
```

---

## What Modern LLMs Use

| Model | Tokenizer | Vocabulary Size |
|-------|-----------|-----------------|
| GPT-2 | BPE | 50,257 |
| GPT-3 | BPE | 50,257 |
| GPT-4 | BPE (tiktoken) | ~100,000 |
| BERT | WordPiece | 30,522 |
| RoBERTa | BPE | 50,265 |
| T5 | SentencePiece (Unigram) | 32,000 |
| LLaMA | SentencePiece (BPE) | 32,000 |
| LLaMA 2 | SentencePiece (BPE) | 32,000 |
| Mistral | SentencePiece (BPE) | 32,000 |
| Claude | BPE variant | ~100,000 |
| PaLM | SentencePiece | 256,000 |
| Gemini | SentencePiece | ~256,000 |

Figures are approximate, based on public information at the time of writing; proprietary models may not document their tokenizers.

### Trend: Larger Vocabularies

Recent models use larger vocabularies (100K+) because:
- Better multilingual coverage
- More efficient tokenization
- Modern hardware handles larger embeddings
- Reduces sequence length (faster inference)

---

## Why Byte-Level Is Prima's Default

Prima defaults to byte-level tokenization for several reasons.

### Educational Value

1. **Simplicity**: no tokenizer training, no vocabulary files
2. **Transparency**: easy to understand what's happening
3. **Debuggability**: you can trace exact bytes through the system

### Practical Benefits

1. **Universal**: works for any language, script, or data type
2. **No OOV**: handles everything from code to emoji
3. **Small embedding**: 259 × 128 = 33,152 parameters (vs about a million for an 8,000-entry BPE vocabulary at the same width)
4. **Deterministic**: the same input always produces the same output

### The Trade-off

```text
Prima (byte-level, defaults):
  Context: 128 bytes ≈ 25 English words ≈ 1-2 sentences
  Embedding matrix: 259 × 128 = 33,152 parameters (~130 KB as float32)

GPT-4 Turbo (BPE, ~100K vocabulary):
  Context: 128K tokens ≈ 96K English words ≈ a novel
  Embedding matrix: ~100,000 rows, each as wide as the model
```

For learning and small experiments, the simplicity outweighs the efficiency loss. When you have more data and want longer effective context, switch to [BPE](#bpe-tokenizer).

### What Changes When You Switch to BPE

| Component | Byte | BPE |
|-----------|------|-----|
| Vocabulary size | 259 | 4,000-32,000 |
| Tokenizer | Simple byte mapping | BPE merges, learned from your data (desktop app or API) or loaded from vocab/merges files |
| Embedding matrix | 259 × 128 | vocabulary × 128 (e.g. 4,000 × 128 = 512,000 parameters) |
| Training data | Any text | Needs a representative corpus for the tokenizer |
| Effective context (128 tokens) | ~25 words | roughly 70-100 English words |

---

## Going Further

Byte, character, word and BPE tokenizers are built in. WordPiece, Unigram and SentencePiece are not; if you want to experiment with them, implement `ITokenizer` (`src/Prima.Core/ITokenizer.cs`), add a `TokenizerType`, and teach `TokenizerFactory` to create and serialize it. Possible routes:

### Option 1: SentencePiece

```csharp
// Would need P/Invoke or a C# wrapper
// Train: sentencepiece_train --input=corpus.txt --model_prefix=prima --vocab_size=8000
// Load: var sp = new SentencePieceProcessor("prima.model");
// Encode: var tokens = sp.Encode("Hello world");
```

### Option 2: Hugging Face Tokenizers

```csharp
// Would need native interop with the Rust library
// Fast, supports BPE, WordPiece and Unigram
```

### Option 3: Port the Algorithm to C#

Prima's own `BpeTokenizer` is a working example of this approach: it loads a vocabulary and merges, pre-tokenizes text, and applies merges in order.

---

## Summary

| Strategy | Best For | In Prima |
|----------|----------|----------|
| **Byte-level** | Simplicity, universality, small projects | ✅ Built in (default) |
| **Character-level** | Multilingual with moderate vocab | ✅ Built in |
| **Word-level** | Fixed vocabulary domains | ✅ Built in |
| **BPE** | Production LLMs, efficiency | ✅ Built in |
| **WordPiece** | BERT-style models | Not built in |
| **Unigram** | Multilingual, regularization | Not built in |

Prima's byte-level default is ideal for learning and small experiments. For larger datasets with longer effective context, BPE is the natural next step.

---

**Next:** [Model Concepts](REFERENCE.md) · **See also:** [How Training Works](TRAINING.md#phase-2-tokenization) · [Command-Line Reference](CLI.md#primatraining)
