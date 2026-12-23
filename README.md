<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="assets/brand/Logo/Prima-Logo-Light-Grey.svg">
    <img src="assets/brand/Logo/Prima-Logo-Purple.svg" alt="Prima logo" width="140">
  </picture>
</p>

<p align="center">
  <strong>Train, fine-tune and run your own language models, entirely on your own computer.</strong><br>
  No cloud account. No Python. No GPU required. Your data never leaves your machine.
</p>

<p align="center">
  <a href="#download">Download</a> ·
  <a href="#quick-start">Quick start</a> ·
  <a href="#why-prima">Why Prima</a> ·
  <a href="#documentation">Documentation</a> ·
  <a href="COMPATIBILITY.md">Platform support</a> ·
  <a href="src/Prima.Desktop/README.md">Desktop app</a> ·
  <a href="TUI.md">Terminal app</a> ·
  <a href="CLI.md">Command line</a> ·
  <a href="CHANGELOG.md">Changelog</a>
</p>

Prima turns a folder of text into a working language model. Point it at your documents, press **Start training**, and later you have a GPT-style model that writes in the style of what it read: one you own outright, can fine-tune, chat with, and export to the standard GGUF and ONNX formats.

It comes four ways, all built on the same engine:

- a **desktop app** that walks newcomers through data, model, training and chat step by step;
- a **terminal app** with the same screens, opened by typing `prima`, that also works over SSH;
- three scriptable **command-line tools** for training, fine-tuning and generation;
- a **.NET library** (`Prima.Core`) for putting model training inside your own application.

<p align="center">
  <img src="assets/screenshots/training-light.png" alt="The Prima desktop app's Training screen, with numbered steps for data, model, settings and save location" width="820">
</p>

## Why Prima

Most "train your own model" paths assume a Python environment, a cloud GPU and a lot of patience. Prima is built for everyone else.

- **Private by design.** Everything runs locally: training data, checkpoints, models and prompts stay on your disk. That makes it usable for material you can't or won't upload, such as internal documents, client records or unpublished writing.
- **Runs on the computer you already have.** Native builds for Windows, Linux and macOS on both x64 and ARM64. NVIDIA GPUs are used through CUDA and Apple silicon GPUs through Metal, picked automatically; everything also runs on the CPU. See [Platform support](#platform-support).
- **One `git clone`, one `dotnet build`.** No Python, no conda, no CUDA toolkit install, no C++ compiler. The PyTorch engine (libtorch) is downloaded for your platform on the first build.
- **Safe to leave running.** A hardware safety governor watches GPU and CPU temperature (and macOS thermal pressure), and throttles, pauses, checkpoints or stops training before your machine overheats. Checkpoints let you stop a run, or lose power, and continue where it left off.
- **Models you can take anywhere.** Export to **GGUF** (F32, F16, Q8_0, Q4_0) for llama.cpp and to standard **ONNX** for ONNX Runtime. Both have been verified to load and generate in those runtimes, and the test suite checks the file layouts they depend on.
- **Repeatable.** From code, `RngUtilities.SeedAll` makes seeded runs reproducible on the CPU and on Apple Metal alike.
- **Readable, so you can learn from it.** The transformer, tokenizers and training loop are compact, plain C#, and the guides explain each piece in plain language, from [what a layer is](REFERENCE.md) to [a batch's journey through training](TRAINING.md) with tensor shapes.
- **.NET native.** Embed training and generation in a .NET 8 or .NET 10 app in a few lines of code ([example below](#use-it-from-net)), with no Python service to deploy beside it.

### Who it's for

| You are… | Prima gives you… |
|---|---|
| **Curious about how language models work** | A model you train yourself in minutes on a laptop, a desktop app that shows every setting, and guides that explain what each one does |
| **A teacher or student** | A hands-on lab for transformers, tokenization, overfitting and fine-tuning that runs on classroom hardware, offline |
| **A writer, researcher or hobbyist** | A model trained only on the texts you choose, such as an author, an archive, or your own notes, with nothing uploaded |
| **A .NET developer** | Training, fine-tuning, generation and export as a library, with streaming generation, cancellation and safety limits built in |
| **A team with private data** | Small domain models trained on-premises, exported to standard formats for your own serving stack |

Prima trains small models from scratch, from thousands to tens of millions of parameters. That is the right size for learning, for style and domain models, and for experiments; it is not a way to build a general-purpose assistant like ChatGPT.

## What You Can Do

- **Train** a model from scratch on plain text, Markdown or JSONL files, with live loss, speed and time-remaining readouts.
- **Stop and resume** a run from its last checkpoint, in the desktop app, the terminal app or with `--resume`.
- **Fine-tune** an existing model on a smaller, focused dataset to teach it a style or task.
- **Generate** text from a prompt in the chat screen of either app or with one command, with temperature, top-k, top-p and repetition controls.
- **Choose a tokenizer:** byte (the default, works for any language), or character, word or BPE learned from your data.
- **Export** to GGUF for llama.cpp or to ONNX for ONNX Runtime *(see [Exporting Models](MODEL_EXPORT.md))*.
- **Use your GPU** automatically (NVIDIA CUDA, or Metal on Apple silicon Macs), or run anywhere on the CPU.
- **Stay within safe limits:** thermal throttling and shutdown, checkpoints, epoch cool-downs, thermal logs, power limits, and generation rate limits and timeouts. These apply in both apps, the CLIs and the library.
- **Make it yours:** Light, Dark or one of 14 color palettes, the same in the desktop app and the terminal app.
- **Script it:** every CLI has `--help`, meaningful exit codes, and a `--device-info` check, so runs fit into batch jobs and pipelines.

<p align="center">
  <img src="assets/screenshots/training-dark-progress.png" alt="Training in progress in the desktop app's dark theme, with the file being trained on, loss, speed and time remaining" width="49%">
  <img src="assets/screenshots/tui-training.png" alt="The terminal app training a model, with epoch and batch progress, loss, speed, time remaining and a loss chart" width="49%">
</p>

<p align="center"><em>The same kind of run in the desktop app and in the terminal app.</em></p>

## Platform Support

| Platform | Training and inference | GPU acceleration |
|---|---|---|
| Windows x64 | ✅ | ✅ NVIDIA CUDA |
| Linux x64 | ✅ | ✅ NVIDIA CUDA |
| macOS on Apple silicon | ✅ | ✅ Apple Metal |
| Windows on ARM64 | ✅ CPU (native ARM64 build; not yet run on hardware) | — |
| Linux on ARM64 | ✅ CPU (native ARM64 build; tested in containers, not yet on physical hardware) | — |
| Intel Macs | ❌ not today | — |

AMD, Intel and Qualcomm GPUs are not used. The full OS × CPU × GPU matrix, and what it would take to support more, is in **[COMPATIBILITY.md](COMPATIBILITY.md)**.

**Requirements:** the [.NET 10 SDK](https://dotnet.microsoft.com/download) (projects target `net8.0` and `net10.0`). For GPU training, an NVIDIA GPU with a recent driver on Windows or Linux x64, or any Apple silicon Mac.

## Download

**[Get the latest release](https://github.com/jchristn/Prima/releases/latest)**: a Windows installer (x64 and ARM64), a macOS `.pkg` or `.dmg` (Apple silicon), Linux `.deb`, `.rpm` and AppImage packages (x64 and ARM64), or a portable `.zip` / `.tar.gz`. Nothing else to install: each includes the desktop app, the `prima` terminal app and the three command-line tools.

The builds are not code-signed, so Windows and macOS ask before the first launch; [INSTALL.md](INSTALL.md) shows the two clicks that get past it. The macOS build trains on the Apple GPU. On Windows and Linux x64, NVIDIA GPU support is an optional download from PyTorch that the Windows installer offers when it finds an NVIDIA driver; you can also add it later from Settings or with `prima gpu install` ([INSTALL.md](INSTALL.md#nvidia-gpu-support-windows-and-linux-x64)).

## Quick Start

To build from source instead, get the code and build it. The first build downloads libtorch for your platform, which takes a few minutes: several GB with CUDA on Windows and Linux x64, a few hundred MB elsewhere.

```bash
git clone https://github.com/jchristn/Prima.git
cd Prima
```

### Desktop App

```bash
dotnet run --project src/Prima.Desktop -f net10.0
```

1. **Data → Add folder…** and pick `sample/Text/Childrens Books`.
2. **Training**: choose that dataset, pick the **Small (Fast)** preset, and press **Start training**.
3. When it finishes, click **Try it in Inference**, type a prompt and press <kbd>Ctrl</kbd>+<kbd>Enter</kbd>.

<p align="center">
  <img src="assets/screenshots/data-light.png" alt="The desktop app's Data screen, listing four datasets with their size, tokens and status" width="49%">
  <img src="assets/screenshots/models-light-details.png" alt="The desktop app's Models screen, listing two trained models and a GGUF export, with the details of one open" width="49%">
  <img src="assets/screenshots/inference-light.png" alt="The desktop app's Inference screen with a prompt and the generated text across the full width" width="49%">
  <img src="assets/screenshots/conversion-light.png" alt="The desktop app's Convert screen, ready to export a model to GGUF" width="49%">
</p>

The [desktop guide](src/Prima.Desktop/README.md) tours every screen.

### Terminal App

Install it once, then type `prima` in any terminal:

```bash
scripts/macos/install-tool.sh          # or scripts/linux, scripts/wsl, scripts/wsl2
prima
```

On Windows, run `scripts\windows\install-tool.bat`. The app has the desktop app's screens and shares its models, data and settings. Each folder also has `reinstall-tool` (after `git pull`) and `remove-tool`. The tool takes about half a GB on disk, or up to 10 GB with CUDA for an NVIDIA GPU.

<p align="center">
  <img src="assets/screenshots/tui-home.png" alt="The terminal app's Home screen with the numbered menu and the steps to get started" width="49%">
  <img src="assets/screenshots/tui-models.png" alt="The terminal app's Models screen, listing two trained models and a GGUF export" width="49%">
  <img src="assets/screenshots/tui-data.png" alt="The terminal app's Data screen, listing four datasets and the actions for the selected one" width="49%">
  <img src="assets/screenshots/tui-inference.png" alt="The terminal app's Inference screen with a prompt and the generated text" width="49%">
</p>

The [terminal app guide](TUI.md) covers the screens, keys, options and fixes for common problems.

### Command Line

Train a tiny model on one book (about a minute on a laptop CPU), then generate text with it:

```bash
# 1. Put some text in a folder (the CLI reads the .txt and .md files directly inside it; add --jsonl for JSONL)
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

A one-epoch tiny model writes word-like fragments. Drop `--device=cpu` to use your GPU, raise `--epochs`, `--layers` and `--embedding`, and give it more text to get real sentences. [Model Concepts](REFERENCE.md) suggests sizes for your hardware, every option is in the **[Command-Line Reference](CLI.md)**, and each tool explains itself with `--help`.

Longer runs with the default model size look like this:

<p align="center">
  <img src="assets/screenshots/cli-training.png" alt="Prima.Training in a terminal: the run settings, hardware, safety limits, loss for each epoch and the commands to try next" width="49%">
  <img src="assets/screenshots/cli-finetuning.png" alt="Prima.FineTuning teaching the trained model a second book, with the loss falling from 2.31 to 1.83" width="49%">
</p>

<p align="center">
  <img src="assets/screenshots/cli-inference.png" alt="Prima.Inference continuing a prompt with a trained model" width="720">
</p>

To try things step by step instead, the interactive console trains, loads, prompts and shows tokens from one prompt. Start it with `dotnet run --project src/Test -f net10.0`:

<p align="center">
  <img src="assets/screenshots/console.png" alt="The interactive console loading a model, listing the tokens of a text and generating from a prompt" width="620">
</p>

> [!TIP]
> Not sure what your machine will use? Run `dotnet run --project src/Prima.Training -f net10.0 -- --device-info`.

### Use It from .NET

Reference `src/Prima.Core` and train, save, reload and generate:

```csharp
using Prima.Core;

var config = new ModelConfiguration
{
    ModelName = "MyModel",
    Epochs = 10,
    NumberOfLayers = 4,
    NumberOfHeads = 4,
    EmbeddingDimension = 128,   // must be divisible by NumberOfHeads
    ContextSize = 128,
    TokenizerType = TokenizerType.Byte,
};

using (var model = new LanguageModel(config))
{
    model.Train(new TextDataLoader("./training-data"), Console.WriteLine);
    model.Save("./models/mymodel.bin");
    ModelSerializer.SaveMetadata(model, "./models/mymodel.json");
}

ModelMetadata metadata = ModelSerializer.LoadMetadata("./models/mymodel.json");
using LanguageModel loaded = ModelSerializer.CreateModelFromMetadata(metadata);
loaded.Load("./models/mymodel.bin");

foreach (string token in loaded.GenerateStreaming("Once upon a time", maxLength: 200, temperature: 0.8f))
{
    Console.Write(token);
}
```

The [Developer Guide](DEVELOPER_GUIDE.md) covers JSONL data, fine-tuning, safety settings, export and the rest of the API.

## Documentation

| Guide | Read it when you want to… |
|---|---|
| [Installing Prima](INSTALL.md) | Pick the right download, get past the unsigned-app prompts, and uninstall |
| [Desktop App](src/Prima.Desktop/README.md) | Use Prima without a terminal: every screen, setting and shortcut |
| [Terminal App](TUI.md) | Install `prima`, find your way around it, and look up its keys and options |
| [Command-Line Reference](CLI.md) | Look up an option, default, exit code or scripting recipe for the three CLIs and the test console |
| [Model Concepts](REFERENCE.md) | Understand layers, heads, context, embeddings and learning rate in plain language, and pick model sizes |
| [How Training Works](TRAINING.md) | Follow a batch through training step by step, with tensor shapes and parameter counts |
| [Fine-Tuning Guide](FINE_TUNING.md) | Adapt an existing model, choose settings, and avoid catastrophic forgetting |
| [Tokenization Guide](TOKENIZATION.md) | Choose between Prima's byte, character, word and BPE tokenizers, and learn how tokenizers compare |
| [Exporting Models](MODEL_EXPORT.md) | Export to GGUF or ONNX, pick a quantization, and understand current compatibility limits |
| [GPUs and Hardware Safety](GPU_DETECTION.md) | Get CUDA or Metal working, choose a device, and see what the hardware-safety governor does |
| [Platform Compatibility](COMPATIBILITY.md) | Check OS / CPU / GPU support today and what's possible next |
| [Troubleshooting](TROUBLESHOOTING.md) | Fix errors, slow training, out-of-memory and poor output |
| [Developer Guide](DEVELOPER_GUIDE.md) | Build from source, embed `Prima.Core` in your own app, browse the API, and run the tests |
| [Building the Installers](BUILDING_INSTALLERS.md) | Build the installers yourself, or publish a release |
| [TorchSharp in Prima](eng/torchsharp/README.md) | Change the bundled TorchSharp, rebuild its package, and send patches upstream |
| [Roadmap](ROADMAP.md) | See what's planned for the engine and for platform support |
| [Changelog](CHANGELOG.md) | See what changed and when |

## How It's Built

Prima is a decoder-only transformer (GPT-style: token and position embeddings, multi-head causal self-attention, feed-forward blocks, layer norm) written in C# on [TorchSharp](https://github.com/dotnet/TorchSharp), .NET's binding to PyTorch's libtorch. The desktop app uses [Avalonia](https://avaloniaui.net/), so the same UI runs on Windows, Linux and macOS. The terminal app uses [TUIKit](https://www.nuget.org/packages/TUIKit). Both apps run on the same data, services and view models, in `Prima.Workbench`.

TorchSharp is included as source in `third_party/TorchSharp`, with a prebuilt package committed in `eng/packages`, so Prima can carry fixes (such as Linux ARM64 support and Metal seeding) before they ship upstream. A normal build needs no C++ toolchain; see [TorchSharp in Prima](eng/torchsharp/README.md).

```text
Prima/
├── assets/                 # Brand kit (logo, icons, palette) and screenshots
├── archive/                # Finished plans
├── docs/design/            # Historical design plans
├── eng/                    # TorchSharp build: package, version, scripts, Linux ARM64 libtorch
├── scripts/                # Install, reinstall and remove the terminal app, per operating system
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
    ├── Prima.Workbench/    # Data, services and view models shared by the two apps
    ├── Prima.Desktop/      # Avalonia desktop app
    ├── Prima.Tui/          # Terminal app, installed as the tool `prima`
    ├── Test/               # Interactive test console
    └── Test.Shared/, Test.Automated/, Test.Xunit/, Test.Nunit/   # Automated tests (Touchstone)
```

A file-by-file tour is in the [Developer Guide](DEVELOPER_GUIDE.md#project-structure).

## Running the Tests

```bash
dotnet run --project src/Test.Automated -f net10.0
```

The suite covers the model, tokenizers, training, safety, device selection, export formats and every screen of the terminal app, on both target frameworks. xUnit and NUnit adapters are also available; see [Developer Guide → Automated Tests](DEVELOPER_GUIDE.md#automated-tests).

## AOT Support

Native AOT compilation is not supported. TorchSharp loads its native engine at run time and relies on reflection, and so do the JSON settings files and both apps. Everything runs on the regular .NET runtime.

## Contributing

Issues and pull requests are welcome. Start with the [Developer Guide](DEVELOPER_GUIDE.md) for building, testing and code layout, and the [Roadmap](ROADMAP.md) for where help is most useful. Platform reports are especially valuable: if you run Prima on Windows on ARM, physical Linux ARM64 hardware, or a GPU setup not listed above, please open an issue with the output of `--device-info`.

## License

Prima is licensed under the MIT License; see [LICENSE.md](LICENSE.md). `third_party/TorchSharp` is TorchSharp's source, MIT licensed under its own license (`third_party/TorchSharp/LICENSE.txt`).

**Why TorchSharp is in this repository.** Prima runs on [TorchSharp](https://github.com/dotnet/TorchSharp), the .NET bindings for PyTorch's libtorch. Prima needs changes to TorchSharp that are not in a TorchSharp release yet: Linux ARM64 support, Apple Metal fixes, a fix for a crash during training, and loading the NVIDIA GPU support download. Each one has been sent to the TorchSharp project as a pull request. Until they are merged and released, Prima keeps a copy of TorchSharp's source in `third_party/TorchSharp`, so one clone of this repository builds everything, with no second repository to fetch and build first. When the changes ship in a TorchSharp release, Prima can go back to the regular package. [eng/torchsharp/README.md](eng/torchsharp/README.md) lists each change and its pull request.
