# Exporting Models

**What this covers:** the file formats Prima can write, how to export from the desktop app and from .NET code, what each quantization option does, and which runtimes can (and cannot yet) read the results.
**Who it's for:** anyone who has trained a model and wants a smaller file or wants to use it outside Prima.

> [!WARNING]
> **Export is experimental.** Prima writes GGUF and "ONNX" files, but neither has been verified to load in a third-party runtime yet, and the ONNX exporter does not produce a standard ONNX model. Read [Compatibility and Known Gaps](#compatibility-and-known-gaps) before you plan a deployment around an exported file. For running a model today, use Prima's own format with `Prima.Inference` or the desktop app.

## Contents

- [Formats at a Glance](#formats-at-a-glance)
- [Export from the Desktop App](#export-from-the-desktop-app)
- [Export from .NET Code](#export-from-net-code)
- [Quantization Options](#quantization-options)
- [Compatibility and Known Gaps](#compatibility-and-known-gaps)
- [What's in an Exported File](#whats-in-an-exported-file)
- [Design Notes](#design-notes)

## Formats at a Glance

| Format | Files | Written by | Read by | Status |
|---|---|---|---|---|
| **Prima native** | `name.bin` (weights) + `name.json` (configuration and tokenizer) | `Prima.Training`, `Prima.FineTuning`, the desktop app, `LanguageModel.Save` | `Prima.Inference`, `Prima.FineTuning`, the desktop app, `LanguageModel.Load` | ✅ Supported |
| **GGUF** | `name.gguf` | Desktop **Convert**, `LanguageModel.ExportToGguf` | Intended for llama.cpp-style runtimes | 🧪 Experimental (see [gaps](#gguf)) |
| **"ONNX"** | `name.onnx` | Desktop **Convert**, `LanguageModel.ExportToOnnx` | Prima's own `OnnxExporter.ReadConfiguration` / `ValidateExport` | 🧪 Prima-specific container, not loadable by ONNX Runtime (see [gaps](#onnx)) |

> [!NOTE]
> There is **no command-line export** today. `Prima.Training`, `Prima.FineTuning` and `Prima.Inference` have no `--export-*` options; use the desktop app or a few lines of C#. Importing GGUF or ONNX back into Prima is also not implemented yet (the desktop Convert screen offers it but reports "not yet supported").

## Export from the Desktop App

<img src="assets/screenshots/conversion-light.png" alt="The Convert screen with a source model, GGUF output and Q4_0 quantization selected" width="720">

1. Open **Convert** in the sidebar (<kbd>Ctrl</kbd>+<kbd>6</kbd>), or click the **Export / convert** button on a model in the **Models** library.
2. **Source model**: leave the format as **PrimaBinary** and choose your `.bin` file. Keep its `.json` metadata next to it so the architecture and tokenizer are read correctly.
3. **Output**: pick **GGUF** or **ONNX** and where to save the file.
   - GGUF: choose a **Quantization** (F32, F16, Q8_0, Q4_0). See [Quantization Options](#quantization-options).
   - ONNX: choose an **opset** (default 14). The value is recorded in the file header. The optimization level shown in the UI is not applied by the exporter yet.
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

// GGUF: F16 is the default; F32, Q8_0 and Q4_0 are also implemented
model.ExportToGguf("./exports/mygpt-f16.gguf");
model.ExportToGguf("./exports/mygpt-q8.gguf", GgufConstants.GgmlType.Q8_0);
model.ExportToGguf("./exports/mygpt-q4.gguf", GgufConstants.GgmlType.Q4_0);

// Prima "ONNX" container (opset is recorded in the header; default 14)
model.ExportToOnnx("./exports/mygpt.onnx");
model.ExportToOnnx("./exports/mygpt.onnx", opsetVersion: 14);

// Check and read back an ONNX container
bool ok = OnnxExporter.ValidateExport("./exports/mygpt.onnx");
ModelConfiguration? shape = OnnxExporter.ReadConfiguration("./exports/mygpt.onnx");
```

Output directories are created automatically. For lower-level control (for example, quantizing raw float arrays), use `GgufExporter` and `OnnxExporter` directly; their signatures are in the [Developer Guide](DEVELOPER_GUIDE.md#export-api).

## Quantization Options

GGUF export stores every tensor at the precision you choose. Lower precision means a smaller file and a small loss of accuracy.

| Option | Storage | Approx. size vs F32 | Measured round-trip error* | When to use |
|---|---|---|---|---|
| `F32` | 32-bit float | 1× | none | Reference copies, debugging |
| `F16` (default) | 16-bit float | ~½ | negligible | Best general choice |
| `Q8_0` | 8-bit blocks of 32, one float32 scale per block (36 bytes / 32 values) | ~0.28× | ≤ 2% | Smaller files, little quality loss |
| `Q4_0` | 4-bit blocks of 32, one float16 scale per block (18 bytes / 32 values) | ~0.14× | ≤ 20% | Smallest files; expect visible quality loss on small models |

\* Relative-error bounds asserted by the automated export tests in `src/Test.Shared/PrimaExportSuites.cs`. `GgufConstants.GgmlType` lists more types (Q4_1, Q5_x, K-quants, BF16, …), but only the four above are implemented; any other value throws `NotSupportedException`.

## Compatibility and Known Gaps

The tables in [COMPATIBILITY.md → Running Exported Models Elsewhere](COMPATIBILITY.md#running-exported-models-elsewhere) describe what llama.cpp and ONNX Runtime support in general. Whether a Prima export loads in them depends on the gaps below.

### GGUF

The file follows the GGUF v3 container layout (magic, version, metadata key/values, tensor table, 32-byte-aligned data) and declares `general.architecture = gpt2`. It has **not** been verified in llama.cpp, and there are concrete reasons it may not load:

- **Q8_0 block layout differs from ggml.** Prima writes a float32 scale per block (36 bytes); ggml's Q8_0 uses a float16 scale (34 bytes). F32, F16 and Q4_0 use the standard block sizes.
- **No vocabulary in the file.** Only token IDs for BOS/EOS/PAD and `tokenizer.ggml.model = gpt2` are written; `tokenizer.ggml.tokens` is missing, and non-byte tokenizers (character, word, BPE) are not exported.
- **Separate Q/K/V tensors** (`blk.N.attn_q/k/v`). llama.cpp's GPT-2 loader expects a fused `attn_qkv` tensor.
- **Every tensor is quantized**, including 1-D layer-norm weights and biases, which llama.cpp normally keeps in F32. Tensor offsets after the first are not individually aligned, and dimensions are written in PyTorch order.

### ONNX

`ExportToOnnx` writes a **Prima-specific binary container** (header `PRIMA_ONNX`, input/output descriptions, architecture numbers and float32 weights). It is **not** an ONNX protobuf model, so ONNX Runtime, Netron and other ONNX tools cannot open it. It is useful today for archiving weights with their shape, or as input to your own converter. `OnnxExporter.ExportParameters` writes a similar `PRIMA_ONNX_PARAMS` weights-only file.

> [!TIP]
> Until these gaps are closed, the reliable way to run a Prima model is Prima itself: `Prima.Inference` on the command line, the desktop **Inference** screen, or `LanguageModel.Generate` in your own .NET app. See [Platform Compatibility](COMPATIBILITY.md) for where those run.

## What's in an Exported File

**GGUF metadata keys** written by `GgufExporter`:

| Key | Value |
|---|---|
| `general.architecture` | `gpt2` |
| `general.name` | the model name |
| `general.author` / `general.version` / `general.description` | `Prima` / `1.0` / `Prima GPT model exported to GGUF` |
| `general.file_type` | the numeric `GgmlType` used |
| `gpt2.context_length`, `gpt2.embedding_length`, `gpt2.block_count`, `gpt2.feed_forward_length` | from the model configuration |
| `gpt2.attention.head_count`, `gpt2.attention.head_count_kv` | number of heads |
| `gpt2.attention.layer_norm_epsilon` | `1e-5` |
| `gpt2.vocab_size` | vocabulary size |
| `tokenizer.ggml.model` | `gpt2` |
| `tokenizer.ggml.bos_token_id` / `eos_token_id` / `padding_token_id` | `1` / `2` / `0` |

**Tensor names** are mapped from TorchSharp parameter names by `GgufExporter.ConvertTensorName`:

| Prima parameter | GGUF tensor |
|---|---|
| `_tokenEmbedding` | `token_embd` |
| `_positionEmbedding` | `position_embd` |
| `_blocks.N._attention._queryProjection` / `_keyProjection` / `_valueProjection` | `blk.N.attn_q` / `attn_k` / `attn_v` |
| `_blocks.N._attention._outputProjection` | `blk.N.attn_output` |
| `_blocks.N._feedForward._linear1` / `_linear2` | `blk.N.ffn_up` / `ffn_down` |
| `_blocks.N._layerNorm1` / `_layerNorm2` | `blk.N.attn_norm` / `ffn_norm` |
| `_layerNorm` | `output_norm` |
| `_outputProjection` | `output` |

Each name keeps its `.weight` / `.bias` suffix.

## Design Notes

The original pre-implementation plan for this feature (ONNX graph construction, GGUF writer design, test strategy and future enhancements such as K-quants, safetensors export and model sharding) lives in [docs/design/MODEL_EXPORT_PLAN.md](docs/design/MODEL_EXPORT_PLAN.md). It describes intended behavior, not the shipped code.

---

**Next:** [Platform Compatibility](COMPATIBILITY.md) · **See also:** [Desktop app](src/Prima.Desktop/README.md#convert) · [Developer Guide](DEVELOPER_GUIDE.md)
