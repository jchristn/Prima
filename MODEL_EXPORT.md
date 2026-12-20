# Exporting Models

**What this covers:** the file formats Prima can write, how to export from the desktop app and from .NET code, how to run the exported files in ONNX Runtime and llama.cpp, what each quantization option does, and the remaining limits.
**Who it's for:** anyone who has trained a model and wants a smaller file or wants to use it outside Prima.

## Contents

- [Formats at a Glance](#formats-at-a-glance)
- [Export from the Desktop App](#export-from-the-desktop-app)
- [Export from .NET Code](#export-from-net-code)
- [Run an ONNX Export in ONNX Runtime](#run-an-onnx-export-in-onnx-runtime)
- [Run a GGUF Export in llama.cpp](#run-a-gguf-export-in-llamacpp)
- [Tokenizer Support](#tokenizer-support)
- [Quantization Options](#quantization-options)
- [Verified Accuracy](#verified-accuracy)
- [Known Limitations](#known-limitations)
- [What's in an Exported File](#whats-in-an-exported-file)
- [Design Notes](#design-notes)

## Formats at a Glance

| Format | Files | Written by | Read by | Status |
|---|---|---|---|---|
| **Prima native** | `name.bin` (weights) + `name.json` (configuration and tokenizer) | `Prima.Training`, `Prima.FineTuning`, the desktop app, `LanguageModel.Save` | `Prima.Inference`, `Prima.FineTuning`, the desktop app, `LanguageModel.Load` | ✅ Supported |
| **ONNX** | `name.onnx` (standard `onnx.ModelProto`, opset 13 to 21) | Desktop **Convert**, `LanguageModel.ExportToOnnx` | ONNX Runtime, `onnx.checker`, Netron and other ONNX tools | ✅ Verified in ONNX Runtime (all tokenizers) |
| **GGUF** | `name.gguf` (GGUF v3, llama.cpp `gpt2` architecture) | Desktop **Convert**, `LanguageModel.ExportToGguf` | llama.cpp and other GGUF runtimes; the `gguf` Python package | ✅ Verified in llama.cpp (byte, character and BPE tokenizers) |

> [!NOTE]
> There is **no command-line export** today. `Prima.Training`, `Prima.FineTuning` and `Prima.Inference` have no `--export-*` options; use the desktop app or a few lines of C#. Importing GGUF or ONNX back into Prima is also not implemented yet (the desktop Convert screen offers it but reports "not yet supported").

## Export from the Desktop App

<img src="assets/screenshots/conversion-light.png" alt="The Convert screen with a source model, GGUF output and Q4_0 quantization selected" width="720">

1. Open **Convert** in the sidebar (<kbd>Ctrl</kbd>+<kbd>6</kbd>), or click the **Export / convert** icon on a model in the **Models** library.
2. **Source model**: leave the format as **PrimaBinary** and choose your `.bin` file. Keep its `.json` metadata next to it so the architecture and tokenizer are read correctly.
3. **Output**: pick **GGUF** or **ONNX** and where to save the file.
   - GGUF: choose a **Quantization** (F32, F16, Q8_0, Q4_0; the screen starts on Q4_0, while the .NET API defaults to F16). See [Quantization Options](#quantization-options). Models trained with the word tokenizer cannot be exported to GGUF; the conversion fails with an explanation (see [Tokenizer Support](#tokenizer-support)).
   - ONNX: choose an **opset** from 13 to 21 (default 17). Opset 17 and later use ONNX's native `LayerNormalization`; 13 to 16 use an equivalent decomposition for older runtimes.
4. Optionally keep **Add the converted model to the Model Library** checked.
5. Click **Convert now**, or **Add to queue** to line up several conversions and then **Run queue**.

The default destination folder can be set in **Settings → Storage → Export folder**.

## Export from .NET Code

Both exporters hang off `LanguageModel`. Load a model the same way `Prima.Inference` does, then export:

```csharp
using Prima.Core;
using Prima.Core.Export;

// Load a trained model (the .json must sit next to the .bin)
ModelMetadata metadata = ModelSerializer.LoadMetadata("./models/mygpt.json");
using LanguageModel model = ModelSerializer.CreateModelFromMetadata(metadata);
model.Load("./models/mygpt.bin");

// GGUF for llama.cpp: F16 is the default; F32, Q8_0 and Q4_0 are also implemented
model.ExportToGguf("./exports/mygpt-f16.gguf");
model.ExportToGguf("./exports/mygpt-q8.gguf", GgufConstants.GgmlType.Q8_0);
model.ExportToGguf("./exports/mygpt-q4.gguf", GgufConstants.GgmlType.Q4_0);

// ONNX for ONNX Runtime: opset 17 by default (13 to 21 accepted)
model.ExportToOnnx("./exports/mygpt.onnx");
model.ExportToOnnx("./exports/mygpt-opset14.onnx", opsetVersion: 14);

// Check an ONNX file and read back the configuration and tokenizer metadata
bool ok = OnnxExporter.ValidateExport("./exports/mygpt.onnx");
ModelConfiguration? shape = OnnxExporter.ReadConfiguration("./exports/mygpt.onnx");
Dictionary<string, string> onnxMetadata = OnnxExporter.ReadMetadata("./exports/mygpt.onnx");
```

Output directories are created automatically. `ExportToGguf` throws `NotSupportedException` before writing anything if the tokenizer can't be represented in llama.cpp. For lower-level control (for example, quantizing raw float arrays with `GgufExporter.QuantizeQ8_0`), use `GgufExporter` and `OnnxExporter` directly and pass the model's tokenizer to their constructors.

## Run an ONNX Export in ONNX Runtime

The graph has one input and one output:

| Name | Type | Shape |
|---|---|---|
| `input_ids` | int64 | `[batch, sequence]`, where `sequence` is at most the model's context size |
| `logits` | float32 | `[batch, sequence, vocabulary]` |

Batch and sequence are dynamic. There is no KV cache: to generate, feed the last *context* tokens each step, as Prima does. Tokenizer details are in the model's metadata (see [ONNX metadata](#onnx-metadata)).

Install the runtime (`pip install onnxruntime numpy`) and run greedy generation for a byte-tokenizer model:

```python
import numpy as np
import onnxruntime as ort

session = ort.InferenceSession("mygpt.onnx", providers=["CPUExecutionProvider"])
meta = session.get_modelmeta().custom_metadata_map
context = int(meta["prima.context_size"])
eos = int(meta["prima.tokenizer.eos_token_id"])

# Byte tokenizer: token = UTF-8 byte + 3 (0 = <PAD>, 1 = <BOS>, 2 = <EOS>)
tokens = [b + 3 for b in "The Scarecrow said".encode("utf-8")]
for _ in range(40):
    window = np.array([tokens[-context:]], dtype=np.int64)
    logits = session.run(["logits"], {"input_ids": window})[0]
    next_token = int(logits[0, -1].argmax())
    if next_token == eos:
        break
    tokens.append(next_token)

print(bytes(t - 3 for t in tokens if t >= 3).decode("utf-8", errors="replace"))
```

On the small test model this prints the same continuation as Prima's own greedy generation. To check a file with the reference tooling, run `python -c "import onnx; onnx.checker.check_model(onnx.load('mygpt.onnx'), full_check=True)"` (`pip install onnx`). Other ONNX Runtime bindings (C# via `Microsoft.ML.OnnxRuntime`, C++, JavaScript) read the same file; only the Python path above was verified.

## Run a GGUF Export in llama.cpp

The GGUF file uses llama.cpp's built-in `gpt2` architecture and carries its own vocabulary, so stock llama.cpp loads it with no extra files. Build llama.cpp ([build docs](https://github.com/ggml-org/llama.cpp/blob/master/docs/build.md)):

```bash
git clone --depth 1 https://github.com/ggml-org/llama.cpp
cd llama.cpp
cmake -B build -DCMAKE_BUILD_TYPE=Release
cmake --build build -j --target llama-completion llama-simple
```

Generate text (set `-c` to the model's context size and keep the prompt plus `-n` within it; see [Known Limitations](#known-limitations)):

```bash
# Greedy completion, no chat template
build/bin/llama-completion -m mygpt-f16.gguf -p "Dorothy" -n 40 -c 64 --temp 0 -no-cnv

# Minimal example program (greedy)
build/bin/llama-simple -m mygpt-q8.gguf -n 40 "The Scarecrow said"
```

Inspect a file with the `gguf` Python package (`pip install gguf`): `gguf-dump mygpt-q4.gguf` lists every metadata key and tensor.

These commands were verified with llama.cpp at commit `ddf6990` (December 2026), `gguf` 0.19.0, `onnx` 1.24.0 and `onnxruntime` 1.32.0.

## Tokenizer Support

| Tokenizer | ONNX | GGUF / llama.cpp |
|---|---|---|
| Byte (default) | ✅ Type and token layout in metadata | ✅ Exact: 256 byte tokens in GPT-2's byte-level BPE form, no merges |
| Character | ✅ Vocabulary in metadata | ✅ Each character (any Unicode) is a token; merges rebuild multi-byte characters from bytes. Identical tokenization to Prima on LF text. See limitations for CRLF and unknown characters |
| BPE | ✅ Vocabulary, merges and split pattern in metadata | ✅ Prima's merges in order, after merges that rebuild multi-byte characters. Identical tokenization to Prima on the test texts. Vocabularies containing half of a UTF-16 surrogate pair (from emoji in BPE training text) are rejected |
| Word | ✅ Vocabulary and split pattern in metadata | ❌ Rejected with `NotSupportedException`: llama.cpp has no whole-word, case-insensitive tokenizer |

In GGUF, `<PAD>` (0), `<BOS>` (1), `<EOS>` (2) and, for character/BPE, `<UNK>` (3) are control tokens; `<EOS>` ends generation as it does in Prima. `add_bos_token` is false because Prima generates from the raw prompt.

ONNX Runtime only runs the network; your application tokenizes. The metadata gives everything needed: for byte models, `token = byte + 3`; for the others, the vocabulary as a JSON array indexed by token id (and, for BPE, the merges and pre-tokenizer pattern).

## Quantization Options

GGUF export stores the 2-D weight matrices at the precision you choose. Layer-norm weights, all biases and (in quantized files) the position embedding stay F32, as llama.cpp's own converter does. Quantized blocks are byte-identical to the reference quantizer in the `gguf` Python package.

| Option | Weight storage | Approx. size vs F32 | When to use |
|---|---|---|---|
| `F32` | 32-bit float | 1× | Reference copies, debugging |
| `F16` (default) | 16-bit float | ~½ | Best general choice |
| `Q8_0` | blocks of 32 values: one fp16 scale + 32 int8 (34 bytes) | ~0.3× | Smaller files, little quality loss |
| `Q4_0` | blocks of 32 values: one fp16 scale + 16 bytes of 4-bit values (18 bytes); the output projection is kept at Q8_0 | ~0.2× | Smallest files; expect visible quality loss on small models |

A weight matrix whose rows aren't a multiple of 32 values (for example, an embedding width of 48) is stored as F16 instead, matching llama.cpp. `GgufConstants.GgmlType` lists more types (Q4_1, Q5_x, K-quants, BF16, …), but only the four above are implemented; any other value throws `NotSupportedException`.

## Verified Accuracy

Measured on a small byte-tokenizer model (2 layers, 64-wide, context 64) trained with `Prima.Training` on two books from `sample/Text`, comparing logits for three prompts against Prima's TorchSharp forward pass (Prima's logits have a standard deviation of about 7.6):

| Export | Max logit difference | Greedy 40-token generation |
|---|---|---|
| ONNX (opsets 14, 17, 21) in ONNX Runtime | 1.7e-5 | Identical to Prima for all prompts |
| GGUF F32 in llama.cpp | 0.012 | Identical to Prima for all prompts |
| GGUF F16 in llama.cpp | 0.015 | Identical to Prima for all prompts |
| GGUF Q8_0 in llama.cpp | 0.43 | Identical for 1 of 3 prompts; same style otherwise |
| GGUF Q4_0 in llama.cpp | 3.9 | Diverges after a few tokens; same style |

Example: for the prompt `The Scarecrow said`, Prima, ONNX Runtime and llama.cpp F32/F16 all continue with ` to the Wicked Witch of the West, and th`; Q4_0 gives ` to the Witch of the West, and the Witch`.

The F32/F16 difference is almost entirely activation: llama.cpp's `gpt2` graph uses the tanh approximation of GELU, while Prima trains with the exact (erf) GELU. Swapping only the GELU accounts for 0.011 of the 0.012. For Q8_0, part of the difference comes from llama.cpp also quantizing activations to 8 bits inside its matrix multiplies.

<a id="compatibility-and-known-gaps"></a>

## Known Limitations

- **llama.cpp context length.** GPT-2-style models have one learned position per context slot, and llama.cpp does not slide the window the way Prima does. Keep prompt tokens plus generated tokens within the model's context size; past it, llama.cpp stops with an assertion (`GGML_ASSERT(i01 >= 0 && i01 < ne01)`). ONNX callers control the window themselves, as in the example above.
- **GELU approximation in llama.cpp** (see [Verified Accuracy](#verified-accuracy)): small logit differences even at F32.
- **Unknown characters.** For character and BPE models, Prima maps a character outside the vocabulary to `<UNK>`, while llama.cpp drops it.
- **Character tokenizer and Windows line endings.** .NET treats `\r\n` as one character, but llama.cpp splits whitespace runs before merging, so in runs of blank lines with CRLF endings llama.cpp can drop a line break (about 1.6% of tokens differed on CRLF test text; none on LF text).
- **BPE pre-tokenizer.** llama.cpp uses GPT-2's split pattern (`\p{L}`/`\p{N}`); Prima's uses `\w`. Words that mix letters with digits or underscores can split differently.
- **No ONNX KV cache.** Each ONNX call recomputes the whole window. Fine for small models; for long generations a KV-cache export would be faster.
- **ONNX files are single-file protobufs**, limited to 2 GB (far above Prima's model sizes).

## What's in an Exported File

### GGUF metadata

| Key | Value |
|---|---|
| `general.architecture` | `gpt2` |
| `general.name` / `general.description` | the model name / `Prima GPT model exported to GGUF` |
| `general.file_type` | llama.cpp file type: 0 = F32, 1 = F16, 7 = Q8_0, 2 = Q4_0 |
| `general.alignment` | `32` (every tensor's data starts on a 32-byte boundary) |
| `general.quantization_version` | `2` (Q8_0 and Q4_0 only) |
| `gpt2.context_length`, `gpt2.embedding_length`, `gpt2.block_count`, `gpt2.feed_forward_length` | from the model configuration |
| `gpt2.attention.head_count`, `gpt2.attention.head_count_kv` | number of heads |
| `gpt2.attention.layer_norm_epsilon` | `1e-5` |
| `gpt2.vocab_size` | vocabulary size |
| `tokenizer.ggml.model` / `tokenizer.ggml.pre` | `gpt2` / `gpt-2` (byte-level BPE) |
| `tokenizer.ggml.tokens`, `tokenizer.ggml.token_type`, `tokenizer.ggml.merges` | the vocabulary in GPT-2 byte-to-unicode form, token types (1 normal, 3 control) and merges |
| `tokenizer.ggml.bos_token_id` / `eos_token_id` / `padding_token_id` / `unknown_token_id` | `1` / `2` / `0` / `3` (unknown: character and BPE only) |
| `tokenizer.ggml.add_bos_token`, `add_eos_token`, `clean_spaces` | `false` |

### GGUF tensors

Dimensions are listed innermost first, as GGUF requires (a TorchSharp `[out, in]` weight is stored as `[in, out]`). `GgufExporter.ConvertTensorName` gives the mapping:

| Prima parameter | GGUF tensor |
|---|---|
| `_tokenEmbedding` | `token_embd` |
| `_positionEmbedding` | `position_embd` |
| `_blocks.N._attention._queryProjection` + `_keyProjection` + `_valueProjection` | `blk.N.attn_qkv` (fused, Q then K then V) |
| `_blocks.N._attention._outputProjection` | `blk.N.attn_output` |
| `_blocks.N._feedForward._linear1` / `_linear2` | `blk.N.ffn_up` / `ffn_down` |
| `_blocks.N._layerNorm1` / `_layerNorm2` | `blk.N.attn_norm` / `ffn_norm` |
| `_layerNorm` | `output_norm` |
| `_outputProjection` | `output` |

Each name keeps its `.weight` / `.bias` suffix.

### ONNX graph

The graph mirrors Prima's forward pass: token and position `Gather`, then per layer `LayerNormalization` (or its decomposition below opset 17), Q/K/V `MatMul` + `Add`, multi-head attention with a causal mask sliced to the sequence length, `Softmax`, output projection, residual, a second layer norm, and the feed-forward network with exact GELU (`Erf`), then a final layer norm and the output projection. All weights are float32 initializers; linear weights are stored transposed (`[in, out]`) for `MatMul`. The IR version is the lowest one that supports the chosen opset (7 for opset 13 and 14, 8 for 15 to 18, 9 for 19 and 20, 10 for 21).

### ONNX metadata

| Key | Value |
|---|---|
| `prima.format_version` | `1` |
| `prima.model_name`, `prima.architecture` | model name, `gpt2-prenorm` |
| `prima.vocabulary_size`, `prima.embedding_dimension`, `prima.head_count`, `prima.layer_count`, `prima.feed_forward_dimension`, `prima.context_size`, `prima.layer_norm_epsilon`, `prima.opset` | from the model configuration |
| `prima.tokenizer.type` | `byte`, `character`, `word` or `bpe` |
| `prima.tokenizer.pad_token_id`, `bos_token_id`, `eos_token_id`, `unk_token_id` | special token ids (`unk` for character, word and BPE) |
| `prima.tokenizer.byte_offset` | `3` (byte tokenizer) |
| `prima.tokenizer.vocabulary` | JSON array of token strings indexed by id (character, word, BPE) |
| `prima.tokenizer.merges` | JSON array of `"left right"` merges in priority order (BPE) |
| `prima.tokenizer.pattern`, `prima.tokenizer.description` | the split pattern (word, BPE) and a one-line description of the encoding |

## Design Notes

The original pre-implementation plan for this feature (ONNX graph construction, GGUF writer design, test strategy and future enhancements such as K-quants, safetensors export and model sharding) lives in [docs/design/MODEL_EXPORT_PLAN.md](docs/design/MODEL_EXPORT_PLAN.md). It describes intended behavior, not the shipped code.

---

**Next:** [Platform Compatibility](COMPATIBILITY.md) · **See also:** [Desktop app](src/Prima.Desktop/README.md#convert) · [Developer Guide](DEVELOPER_GUIDE.md)
