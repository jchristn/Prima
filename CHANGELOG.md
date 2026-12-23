# Changelog

All notable changes to Prima are recorded here, newest first. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/). Releases are numbered from 0.1.0; the changes before it are grouped by date. Installers for each release are on the [Releases page](https://github.com/jchristn/Prima/releases).

## [Unreleased]

### NVIDIA GPU support for the installers
- **Train on an NVIDIA GPU with the Windows and Linux x64 installers.** The installers still carry the CPU build of libtorch, so they stay a few hundred MB. GPU support, PyTorch's own CUDA 12.8 build of the same libtorch 2.10.0, is a separate download (2.9 GB on Windows, 3.9 GB on Linux) installed for your user. Get it with the Windows installer's *Download NVIDIA GPU support* box, which is shown and checked when an NVIDIA driver is present, from **Settings > Compute device > Download GPU support** in the desktop app, from Settings > Device in the terminal app, or with `prima gpu install`. Then start Prima again. See [INSTALL.md](INSTALL.md#nvidia-gpu-support-windows-and-linux-x64).
- **`prima gpu status`, `install` and `remove`.** Status shows the NVIDIA GPU, whether GPU support is installed and in use, whether CUDA works, and which libtorch was loaded. Downloads resume after an interruption or Ctrl+C, are checked against a pinned SHA-256 before anything is installed, and check for free disk space first. Uninstalling Prima on Windows removes GPU support too.
- **`--device-info` says when GPU support would help:** on an NVIDIA computer without it, the Hardware block says to run `prima gpu install`.
- `PRIMA_GPU_DIR` installs GPU support in another folder, `PRIMA_GPU_PACK_URL` installs it from a mirror or a copy on disk, and `PRIMA_GPU_SUPPORT=0` leaves it installed but unused.
- Tested on Linux x64 without a GPU: the CUDA build installs, loads in place of the CPU build, trains, and removes cleanly. Training on an actual NVIDIA GPU through it, and the Windows side, have not been run yet.

### Desktop app
- **Quitting during training no longer crashes the app.** Closing the window or pressing Cmd+Q while a model trained ended the app under the running training, which lost the progress and, on macOS and Linux, crashed with "Prima quit unexpectedly". Now Prima asks first, as the terminal app does, then stops the training, which saves a checkpoint, and waits for it before closing.

### Developers
- Prima's TorchSharp gains `NativeLibraryLocation.LibTorchDirectory`, which loads libtorch from a given folder; the package is now `0.107.1-prima.4`. `eng/torchsharp/build.sh` builds the managed assembly on Linux again without trying the native build.
- The Windows installer can offer optional steps: the `inno` channel's `optionalSteps` option in `publisher.json` adds a checkbox that runs a bundled command after setup (and optionally on uninstall), shown only when a given file exists.

## [0.1.0] - 2026-12-22

The first numbered release, and the first with installers.

### Installers
- **Download and install, no .NET SDK or build needed.** Each release has a Windows installer (x64 and ARM64), a macOS `.pkg` and `.dmg` (Apple silicon), Linux `.deb`, `.rpm` and AppImage packages (x64 and ARM64), and portable `.zip` and `.tar.gz` archives, with one `SHA256SUMS`. Each holds the desktop app, the `prima` terminal app and the `Prima.Training`, `Prima.FineTuning` and `Prima.Inference` commands, which share one copy of the .NET runtime and libtorch. The Windows installer, the `.pkg` and the Linux packages put the commands on your PATH. See [INSTALL.md](INSTALL.md).
- **The macOS build trains on the GPU (Metal).** The Windows and Linux installers use the CPU build of libtorch, because the CUDA build is larger than a release download can be. For NVIDIA GPUs, build from source or use the scripts in `scripts/`. There is no Intel Mac build.
- **Builds are not code-signed.** The app is ad-hoc signed on macOS. [INSTALL.md](INSTALL.md) and the release notes show how to get past the first-launch prompts.
- **`build-installers.sh` and `build-installers.bat`** build the installers. On a Mac, `./build-installers.sh --all` also builds the Linux packages and the Windows installers in Docker. Tagging `v<version>` runs `.github/workflows/release.yml`, which builds and tests them on all three systems and publishes the release. See [BUILDING_INSTALLERS.md](BUILDING_INSTALLERS.md).

### Desktop app
- **A macOS menu bar.** The app menu is called Prima (it said "Avalonia Application") and has About and Settings. File, Edit, View, Window and Help follow, with the usual Cmd shortcuts. View lists every screen and every theme; Help links to the documentation, the changelog, GitHub, Discord and the issue tracker.
- **GitHub and Discord links** in the sidebar. On the splash screen they are now labeled buttons instead of two small icons.
- **14 color palettes** under Settings, Theme, besides Default, Light and Dark: Midnight, Forest, Ember, Lagoon, Amethyst, Graphite, Rosewood and Nightfall (dark), and Paper, Sky, Mint, Lavender, Sandstone and Blossom (light). Each sets every color, including its own accent, and keeps text readable. The theme list shows a swatch of each, and the loss chart follows the theme.
- **Inference gives the prompt and output the full width.** Generation settings open in their own window (**Settings**, or Ctrl+G), which can stay open while you try prompts. History is a drop-down. The line under the prompt shows the temperature and length in use.
- **Every screen uses the whole window.** Pages stopped growing at 1,000 to 1,280 pixels wide, and the loss chart in Training and Fine-Tuning was always 200 pixels tall. Cards, fields and the chart now widen with the window, and the chart grows into the height the window leaves free.
- **Training shows the file it is learning from**, for example *jack-and-jill.txt (2 of 3)*.
- Every message and question uses Prima's own dialog, with icons in the theme's colors. The stock message boxes, with their "?" icon, are gone, and so is the MessageBox.Avalonia package. Choices with two or three options show their own labels again instead of Yes and No.

### Terminal app
- **The training log opens in a window over the screen** (**Log**, or `F6`) instead of taking a column of the screen. It keeps the newest lines in view until you scroll up.
- The training screen shows the file being trained on.
- **The same 14 color palettes** as the desktop app, under Settings, Theme, or with `--theme`, for example `prima --theme Midnight`.
- **New: `prima`, a terminal app with the desktop app's screens.** Train, fine-tune, chat, manage models and data, convert and monitor from the keyboard or mouse, from 80 by 24 characters up and over SSH. It shares models, data, settings and run history with the desktop app. See the [terminal app guide](TUI.md).
- Its Tools screen shows how text is split into tokens, writes sample data and lists the hardware sensors found.
- Quitting, closing the terminal window or stopping the process during training saves a checkpoint first.
- `scripts/` installs, reinstalls and removes it on macOS, Linux, WSL 1, WSL 2 and Windows. It is built on your machine for your GPU, as the global .NET tool `prima`.
- The code behind the desktop app's screens moved to a new library, `Prima.Workbench`, which both apps use.

### Reliability
- **Training no longer crashes at random in Release builds.** The garbage collector could free tensors and numbers that libtorch was still using, which ended the process without a message. This affected the desktop app and the CLIs too. Generation and export are protected the same way.

### Fixed
- **Stopping a run no longer reports "Training Failed".** Stop, confirmed, ended the run as asked and then showed an error that it was cancelled. Fine-tuning did the same.
- In the desktop app, **Generate**, **Convert now** and the conversion queue's buttons become available as soon as a model or file is chosen. They could stay gray.
- Lists no longer come up empty at times when two screens load at the same moment. The terminal app's Models screen did this when Prima was started on it.
- The terminal app's Home screen counts the models and data in the library from the start.
- Every app, tool and library shows the same version, 0.1.0. The command-line tools and the terminal app said 1.0.0. It is set in one place, `src/Directory.Build.props`.
- The terminal app's default accent color is cyan when it uses the terminal's own colors. Blue was hard to read on dark backgrounds.

### Documentation
- The README and the guides have new screenshots of the desktop app, the terminal app, the command-line tools and the interactive console, all taken from real runs.

### Continuous integration
- GitHub Actions runs the test suite on Linux for every push. Started by hand, it also covers Windows and macOS and tries the install scripts.

### Platforms
- **Macs without Homebrew's `libomp` work.** libtorch looks for it in Homebrew's folder, so on other Macs no Prima app could train or generate. Prima now loads the copy that comes with libtorch.
- The TorchSharp library for macOS runs on macOS 11 and later. It needed macOS 26 before.
- **Apple Metal GPU support.** Training, fine-tuning and generation run on the GPU of any Apple silicon Mac. `--device=mps` selects Metal, `--device=gpu` selects whichever GPU is present, and `auto` (the default) prefers CUDA, then Metal, then CPU. The desktop app and the interactive console pick it up too.
- **Native Windows on ARM64 builds** run on the ARM64 CPU, with no x64 emulation. They are built but not yet run on hardware.
- **Native Linux on ARM64 builds** run on the ARM64 CPU, for example on Graviton, Ampere, Grace or Raspberry Pi 5 machines. libtorch comes from PyTorch's official CPU wheel, which is downloaded once and checked against a pinned SHA-256 hash. Cross-publishing with `dotnet publish -r linux-arm64` from another machine works. So far this is tested in ARM64 Linux containers, not on physical hardware.
- **Seeded runs are now repeatable on Metal:** `torch.manual_seed` also seeds the Metal generator. The earlier workaround that sampled tokens on the CPU is gone.
- Each build gets the libtorch package for its target platform only, so a Mac or ARM build no longer downloads the multi-GB CUDA packages. Unsupported targets get a clear build warning (`PRIMA001`).
- `--device-info` explains, for each platform, which GPU backend is available and why.

### TorchSharp built from source
- TorchSharp 0.107.0's source is now included as a git subtree in `third_party/TorchSharp`, with Prima's patches applied. The package built from it is committed in `eng/packages` and restored through `nuget.config`. A normal clone and `dotnet build` still need no C++ toolchain.
- `eng/torchsharp/build.sh` rebuilds the package. `eng/torchsharp/upstream.sh` turns Prima commits into upstream TorchSharp pull requests. Four have been submitted so far: Linux ARM64 support ([dotnet/TorchSharp#1587](https://github.com/dotnet/TorchSharp/pull/1587)), Metal seeding ([dotnet/TorchSharp#1588](https://github.com/dotnet/TorchSharp/pull/1588)), the crash fix for numbers passed to libtorch ([dotnet/TorchSharp#1589](https://github.com/dotnet/TorchSharp/pull/1589)) and loading the packaged `libomp` on macOS ([dotnet/TorchSharp#1590](https://github.com/dotnet/TorchSharp/pull/1590)).

### Hardware safety
- A new vendor-neutral **safety governor** applies to all training, fine-tuning and generation: the desktop app, the CLIs and the library. As temperatures rise it warns, throttles, pauses until the hardware cools, and finally saves a checkpoint and stops (exit code 75).
- Telemetry comes from NVIDIA (`nvidia-smi`), AMD (`amd-smi`/`rocm-smi`), Linux sysfs, macOS thermal pressure (no root needed) and Windows thermal zones.
- Other safety features: periodic checkpoints with pruning, epoch cool-downs, a thermal log, NVIDIA power limits and an eco mode, a tokens-per-second cap and a generation timeout.
- Fixes: unrestricted mode really turns thermal protection off in the CLIs; performance mode skips garbage collection between epochs; one `--allow-*` option no longer waives the other startup checks; and disabled protection is no longer inherited from a model file.
- The desktop app passes its safety settings and generation limits through to the governor, and generation runs on a background thread.

### Stop and resume
- **Interrupted training and fine-tuning can be continued.** Add `--resume` to the same CLI command, or choose **Continue** when the desktop app offers it. Weights, optimizer, CPU random state and position in the data are restored; on the CPU the result is identical to an uninterrupted run. A run is only resumed with matching settings and data.
- Stopping a run (Ctrl-C, or **Stop** in the desktop app) now saves a checkpoint, and the desktop's **Checkpoint when paused for heat** setting works.
- Pruning keeps the most recently saved checkpoints. It used to keep the highest step numbers, which could delete a new run's checkpoints when an older, longer run shared the folder.

### Tokenizers and data
- The CLIs read `.txt`, `.md` and `.text` files (or one file), like the desktop app, always in name order.
- `Prima.Training` learns character, word and BPE vocabularies from the data; `--vocab-size` limits their size. **Changed:** `--tokenizer=character` without `--charset` now learns its characters from the data; pass `--charset=ascii` for the old behavior.
- BPE files written by `BpeTokenizer.Save` load back exactly.
- Word models put spaces after punctuation, and streamed word output has spaces.
- A literal `--charset` can contain emoji.

### Export
- **GGUF exports load in llama.cpp.** They use llama.cpp's `gpt2` architecture, with fused Q/K/V and the byte tokenizer mapped to llama.cpp's byte-level BPE. Supported types are F32, F16, Q8_0 and Q4_0.
- **ONNX exports are standard ONNX** and run in ONNX Runtime.

### Brand
- New Prima logo in the README and the desktop app (sidebar, Home, splash screen, window and executable icons), adapting to light and dark themes. The full brand kit is in `assets/brand`.

### Desktop app
- Every screen has been redesigned on a shared light/dark design system: numbered steps, progressive disclosure, and empty and loading states.
- Training and fine-tuning work end to end:
  - They accept a folder or a single file of `.txt`, `.md` or `.jsonl` data.
  - JSONL options appear only for JSONL data.
  - Character, word and BPE vocabularies are learned from the training data and saved exactly with the model.
- Inference exposes temperature, top-k, top-p and repetition penalty.
- Fixes:
  - Training and fine-tuning screens no longer appear blank.
  - The Large preset is valid again.
  - Number parsing now accepts thousands separators.
  - The **Compute device** settings (preferred device, minimum GPU memory, always use the CPU) now apply to training, fine-tuning, inference and conversion.
  - Opening the Models screen no longer crashes when a model file has been moved or deleted.
  - Starting the app from a terminal prints one line; `--verbose` shows the startup details.
  - The Training screen recognizes Apple GPUs. It said training would use the CPU, although it ran on Metal.
  - The Training screen fills in the automatic file name as soon as it opens, and **Train another model** picks a new name instead of overwriting the model just trained.
  - The splash screen stays for at least two seconds and shows the logo, tagline, copyright, and GitHub and Discord links.
  - On macOS the Dock and app switcher show the Prima icon when the app is run without an app bundle.
  - The loss, its chart and the average change while an epoch is running. They changed only at the end of a file or epoch, so the chart was mostly flat.
  - Tokens per second, time remaining and the overall progress bar are correct. They counted messages instead of batches.
  - The final loss is the average of the last epoch.
  - Settings, and the model and data lists, no longer lose changes when both apps are open.
  - Data status filters and duplicated list entries are fixed.
  - The Convert screen offers only the conversions that work: Prima to GGUF and Prima to ONNX.

### Command line
- The three CLIs and the interactive console share one console layer: consistent `--help`, color that respects `NO_COLOR`, live progress, errors on stderr with hints, and validation of unknown options.
- Exit codes are documented: 0 success, 1 failure, 2 usage, 3 input not found, 4 device, 5 safety check refused to start, 75 safety stop, 130 cancelled.
- Training ends with a summary, a text sample and suggested next commands.
- Batch counts in progress readouts are now correct for every data path, and the live line shows the current loss.
- In the console, `config device=gpu` means any GPU.

### Library
- Additive generation API: `GenerationOptions`, `TokenSampler`, `LanguageModel.Generate(prompt, options)` and `GenerateTokens`.
- `TrainingDataSource` discovers training files; `TokenizerBuilder` learns vocabularies; `DeviceManager` selects devices with a `DevicePreference`.
- Progress text is culture-invariant.

### Documentation
- New guides: [COMPATIBILITY.md](COMPATIBILITY.md), [CLI.md](CLI.md), [DEVELOPER_GUIDE.md](DEVELOPER_GUIDE.md), [TROUBLESHOOTING.md](TROUBLESHOOTING.md), [TorchSharp in Prima](eng/torchsharp/README.md) and this changelog.
- The README is rewritten as the front door, and the design plans moved to `docs/design`.

## 2026-08-15

### Changed
- Updated dependencies: Avalonia 12.1.1, LiveChartsCore 2.0.5, Microsoft.Extensions.DependencyInjection 10.0.11, Microsoft.NET.Test.Sdk 18.9.0 and xunit.runner.visualstudio 4.0.0.

### Added
- Edge-case tokenizer tests: null and empty input, multibyte UTF-8 round-trips, and handling of out-of-vocabulary characters and words.

## 2026-06-16

### Changed
- The automated tests moved to Touchstone. One shared suite (`Test.Shared`) runs from a console runner (`Test.Automated`) and from xUnit and NUnit adapters, with expanded coverage.

## 2026-01-20

### Added
- **Prima Desktop**, an Avalonia app for Windows, Linux and macOS, with Home, Data, Training, Fine-tuning, Inference, Models, Conversion, GPU monitor and Settings screens, plus a welcome wizard.
- GPU monitoring and the first inference safety limits.
- Dataset hashing helpers (not yet wired into training).
- Seed utilities for repeatable runs.
- A roadmap.

### Fixed
- Desktop startup issues and build warnings.

## 2026-01-06 to 2026-01-08

### Added
- **JSONL training data** for training and fine-tuning, with split, metadata, feature and annotation options.
- Beginning- and end-of-sequence tokens.
- Streaming generation.
- Sample datasets of public-domain children's books, Mark Twain and JSONL examples.
- Live training progress for training and fine-tuning.

## 2025-12-03 to 2025-12-04

### Added
- First code: a GPT-style transformer in C# on TorchSharp, with the training, fine-tuning and inference CLIs and an interactive test console.
- **Four tokenizers:** byte, character, word and BPE.
- **Model export** to GGUF and ONNX, with a test project.
- Guides for training, fine-tuning, tokenization, model concepts and GPU detection.
- The console prompts for epochs and learning rate.
