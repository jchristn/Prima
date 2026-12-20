<p align="center">
  <img src="assets/logo.png" alt="Prima logo" width="128">
</p>

<h1 align="center">Prima</h1>

<p align="center">
  <strong>Train, fine-tune and run your own small language models, entirely on your own computer.</strong><br>
  <a href="#quick-start">Quick start</a> ·
  <a href="#documentation">Documentation</a> ·
  <a href="COMPATIBILITY.md">Platform support</a> ·
  <a href="src/Prima.Desktop/README.md">Desktop app</a> ·
  <a href="CLI.md">Command line</a>
</p>

Prima is a from-scratch GPT-style transformer written in C# on [TorchSharp](https://github.com/dotnet/TorchSharp). Point it at a folder of text and it trains a language model that writes in the same style; then fine-tune it, chat with it, and export it. It comes as a friendly **desktop app** for non-experts, three scriptable **command-line tools**, and a **.NET library** for developers. No cloud account is needed, and your data never leaves your machine. The code is small and readable, so Prima doubles as a hands-on way to learn how language models work.

<p align="center">
  <img src="assets/screenshots/training-light.png" alt="The Prima desktop app's Training screen, with numbered steps for data, model, settings and save location" width="820">
</p>

## What You Can Do

- **Train** a model from scratch on your own `.txt` or JSONL files, with live loss, speed and time-remaining readouts.
- **Fine-tune** an existing model on a smaller, focused dataset to teach it a style or task.
- **Generate** text from a prompt in the desktop chat screen or with one command.
- **Choose a tokenizer**: byte (default, works for any language), character, word or BPE.
- **Export** to GGUF (F32, F16, Q8_0, Q4_0) for llama.cpp or to standard ONNX for ONNX Runtime, both verified against those runtimes *(see [Exporting Models](MODEL_EXPORT.md))*.
- **Use your GPU** automatically (NVIDIA CUDA, or Apple Metal on Apple silicon Macs), or run anywhere on the CPU.
- **Hardware safety that acts:** training, fine-tuning and generation throttle, pause, checkpoint and stop when the GPU or CPU runs hot (or, on macOS, when the OS reports thermal pressure), with periodic checkpoints, epoch cool-downs, thermal logs, power limits and generation rate limits/timeouts.

## Platform Support

| Platform | Training and inference | GPU acceleration |
|---|---|---|
| Windows x64 | ✅ | ✅ NVIDIA CUDA |
| Linux x64 | ✅ | ✅ NVIDIA CUDA |
| macOS on Apple silicon | ✅ | ✅ Apple Metal |
| Windows on ARM64 | ✅ CPU (native ARM64 build; not yet run on hardware) | — |
| Linux on ARM64 | ✅ CPU (native ARM64 build; not yet run on physical hardware) | — |
| Intel Macs | ❌ not today | — |

AMD, Intel and Qualcomm GPUs are not used. The full OS × CPU × GPU matrix, and what it would take to support more, is in **[COMPATIBILITY.md](COMPATIBILITY.md)**.

**Requirements:** the [.NET 10 SDK](https://dotnet.microsoft.com/download) (projects target `net8.0` and `net10.0`). For GPU training, an NVIDIA GPU with a recent driver on x64 Windows or Linux, or an Apple silicon Mac.

## Quick Start

Get the code. The first build downloads libtorch (PyTorch's native library), which takes a few minutes (several GB with CUDA on Windows and Linux x64; on Linux ARM64, PyTorch's CPU wheel). TorchSharp itself is built from source in `third_party/TorchSharp` and committed as a package, so no C++ toolchain is needed; see [TorchSharp in Prima](eng/torchsharp/README.md).

```bash
git clone <repository-url>
cd Prima
```

### Desktop App

```bash
dotnet run --project src/Prima.Desktop -f net10.0
```

1. **Data → Add folder…** and pick `sample/Text/Childrens Books`.
2. **Training**: choose that dataset, pick the **Small (Fast)** preset, and press **Start training**.
3. When it finishes, click **Try it in Inference**, type a prompt and press <kbd>Ctrl</kbd>+<kbd>Enter</kbd>.

The [desktop guide](src/Prima.Desktop/README.md) tours every screen.

### Command Line

Train a tiny model on one book (about a minute on a laptop CPU), then generate text with it:

```bash
# 1. Put some text in a folder (Prima reads the .txt files directly inside it)
mkdir -p data
cp "sample/Text/Childrens Books/legend-of-sleepy-hollow.txt" data/

# 2. Train
dotnet run --project src/Prima.Training -f net10.0 -- Tiny ./data ./models/tiny.bin \
    --epochs=1 --layers=2 --embedding=64 --context=64 --device=cpu

# 3. Generate
dotnet run --project src/Prima.Inference -f net10.0 -- ./models/tiny.bin "Once upon a time" --temp 0.8
```

<details>
<summary>Windows PowerShell version of step 1</summary>

```powershell
New-Item -ItemType Directory -Force data | Out-Null
Copy-Item "sample\Text\Childrens Books\legend-of-sleepy-hollow.txt" data\
```

Steps 2 and 3 are the same; put each command on one line or replace the trailing `\` with a backtick (`` ` ``).
</details>

Training ends with a summary and the commands to try next:

```text
✓ Training complete in 1:08
  Model      ./models/tiny.bin  (795.9 KB)
  Metadata   ./models/tiny.json
  Loss       2.0366 (1 epoch)
  Sample     "The were learreright, readack to you custry-tory pows "
```

A one-epoch tiny model writes word-like fragments. Drop `--device=cpu` to use your GPU (NVIDIA or Apple silicon), raise `--epochs`, `--layers` and `--embedding`, and give it more text to get real sentences. Every option is in the **[Command-Line Reference](CLI.md)**, and each tool explains itself with `--help`.

> [!TIP]
> Not sure what your machine will use? Run `dotnet run --project src/Prima.Training -f net10.0 -- --device-info`.

## Documentation

| Guide | Read it when you want to… |
|---|---|
| [Desktop App](src/Prima.Desktop/README.md) | Use Prima without a terminal: every screen, setting and shortcut |
| [Command-Line Reference](CLI.md) | Look up an option, default, exit code or scripting recipe for the three CLIs and the test console |
| [Model Concepts](REFERENCE.md) | Understand layers, heads, context, embeddings and learning rate in plain language, and pick model sizes |
| [How Training Works](TRAINING.md) | Follow a batch through training step by step, with tensor shapes and parameter counts |
| [Fine-Tuning Guide](FINE_TUNING.md) | Adapt an existing model, choose settings, and avoid catastrophic forgetting |
| [Tokenization Guide](TOKENIZATION.md) | Choose between Prima's byte, character, word and BPE tokenizers, and learn how tokenizers compare |
| [Exporting Models](MODEL_EXPORT.md) | Export to GGUF or ONNX, pick a quantization, and understand current compatibility limits |
| [GPUs and Hardware Safety](GPU_DETECTION.md) | Get CUDA working, choose a device, and see what the hardware-safety governor does |
| [Platform Compatibility](COMPATIBILITY.md) | Check OS / CPU / GPU support today and what's possible next |
| [Troubleshooting](TROUBLESHOOTING.md) | Fix errors, slow training, out-of-memory and poor output |
| [Developer Guide](DEVELOPER_GUIDE.md) | Build from source, embed `Prima.Core` in your own app, browse the API, and run the tests |
| [Roadmap](ROADMAP.md) | See what's planned for the engine and for platform support |

## Project Structure

```text
Prima/
├── assets/                 # Logo and screenshots
├── docs/design/            # Historical design plans
├── eng/                    # TorchSharp build: package, version, scripts, Linux ARM64 libtorch
├── sample/                 # Sample training data (Text/, JSONL/)
├── third_party/TorchSharp/ # TorchSharp source (0.107.0 + Prima's patches)
├── nuget.config            # Restores TorchSharp from eng/packages
└── src/
    ├── Prima.sln
    ├── Prima.Core/         # The library: transformer, tokenizers, training, safety, export
    ├── Shared/             # Argument parsing and console UI shared by the three CLIs
    ├── Prima.Training/     # CLI: train a new model
    ├── Prima.FineTuning/   # CLI: fine-tune an existing model
    ├── Prima.Inference/    # CLI: generate text
    ├── Prima.Desktop/      # Avalonia desktop app
    ├── Test/               # Interactive test console
    └── Test.Shared/, Test.Automated/, Test.Xunit/, Test.Nunit/   # Automated tests (Touchstone)
```

A file-by-file tour is in the [Developer Guide](DEVELOPER_GUIDE.md#project-structure).

## Running the Tests

```bash
dotnet run --project src/Test.Automated -f net10.0
```

xUnit and NUnit adapters are also available; see [Developer Guide → Automated Tests](DEVELOPER_GUIDE.md#automated-tests).

## License

Prima is licensed under the MIT License. See [LICENSE.md](LICENSE.md). `third_party/TorchSharp` is TorchSharp's source, MIT licensed under its own license (`third_party/TorchSharp/LICENSE.txt`).
