# Prima Desktop

**What this covers:** a tour of the Prima desktop app (Home, Training, Fine-Tuning, Inference, the Model and Data libraries, Convert and Settings), its keyboard shortcuts, and how to build it.
**Who it's for:** anyone who prefers buttons to command lines. Nothing here requires machine-learning experience; every setting has a short hint beneath it and a ⓘ tooltip with more detail.

<img src="../../assets/screenshots/home-light.png" alt="Prima's Home screen with four numbered Get started cards" width="820">

## Contents

- [Getting Started](#getting-started)
- [Home](#home)
- [Training](#training)
- [Fine-Tuning](#fine-tuning)
- [Inference](#inference)
- [Model Library](#model-library)
- [Data Library](#data-library)
- [Convert](#convert)
- [Settings](#settings)
- [Device Status and Hardware Safety](#device-status-and-hardware-safety)
- [Keyboard Shortcuts](#keyboard-shortcuts)
- [How Safety Settings Apply](#how-safety-settings-apply)
- [Troubleshooting](#troubleshooting)
- [Building from Source](#building-from-source)

## Getting Started

From the repository root, with the [.NET 10 SDK](https://dotnet.microsoft.com/download) installed:

```bash
dotnet run --project src/Prima.Desktop -f net10.0
```

Add `--verbose` to print startup details (data folder, database, backup, timing), for example `./Prima.Desktop --verbose` or `dotnet run --project src/Prima.Desktop -f net10.0 -- --verbose`. Problems are always printed.

The first time, a short **Welcome to Prima** wizard explains what the app does and how its hardware safety works (tick **Don't show this again** to skip it next time). The app then opens on **Home**.

A first model in four steps:

1. **Data → Add folder…** and choose a folder of `.txt` or `.md` files (try `sample/Text/Childrens Books` from this repository). A single file, or JSONL records (`sample/JSONL`), work too.
2. **Training**: pick that dataset, choose the **Small (Fast)** size preset, and press **Start training**.
3. Watch the loss go down; when it finishes, click **Try it in Inference**.
4. Type the start of a sentence and press <kbd>Ctrl</kbd>+<kbd>Enter</kbd>.

> [!NOTE]
> Prima uses an NVIDIA GPU (CUDA) or an Apple silicon Mac's GPU (Metal) automatically. On any other machine everything runs on the CPU. That works fine for small models; it is just slower. See [GPUs and Hardware Safety](../../GPU_DETECTION.md).

## Home

The sidebar groups the app into **Workspaces** (Training, Fine-Tuning, Inference) and **Library** (Models, Data, Convert), with **Settings** at the bottom. Its footer has **GitHub** and **Discord** links and the [device status](#device-status-and-hardware-safety).

On macOS, Prima has a full menu bar: **Prima** (About, Settings), **File** (New Training Run, Add Data Folder, Load Model, Close Window), **Edit**, **View** (every screen, and **Theme** with all the palettes), **Window** and **Help** (documentation, what's new, GitHub, Discord, report an issue).

Home's **Get started** cards follow the usual order. Click any card to jump there:

1. **Add training data**: point Prima at a folder of text.
2. **Train a new model**: pick a size preset and start.
3. **Fine-tune (optional)**: teach an existing model a new style or task.
4. **Chat and test**: load a model, type a prompt, export it when you're happy.

## Training

Create a brand-new model from your own text. The page is a numbered form; the defaults work, so in most cases you only pick data and press **Start training** (top right, or <kbd>Ctrl</kbd>+<kbd>Enter</kbd>).

<img src="../../assets/screenshots/training-light.png" alt="The Training screen: numbered steps for training data, model, training settings and save location" width="820">

| Step | What you choose |
|---|---|
| **1 · Training data** | A dataset from your Data Library, or **Browse folder…**. Prima reads the `.txt`, `.md` and `.jsonl` files directly inside the folder (subfolders are not searched, as in the CLI; the screen tells you if it skipped any), or a single file added to the Data Library. If the data includes JSONL files, only they are used and **JSONL options** appears (see below). **Preview the data** shows what will be read. |
| **2 · Model** | A **Model name** and a **Size preset**: Small (Fast), Medium (Balanced), Large (Quality) or Custom. *Not sure? Start with Small.* |
| **3 · Training settings** | **Epochs** (full passes over your data). |
| **4 · Save location** | The output file (named automatically from the model name and time by default), **Add to Model Library when finished**, or **Replace an existing model instead**. A `.json` file with the model's settings and tokenizer is always written beside it; keep the two together. |
| **5 · Device and safety** | **Device** (Auto, GPU, CPU), **Safety mode**, **Pause if the GPU overheats**, and **Temperature limits…** |

Expert settings are tucked into collapsed **Advanced** sections, so the page stays short:

- **JSONL options** (step 1, only for JSONL data): which records to use (all records, or one `split` such as `train`, the default when present) and which extra fields to add to the training text (**Metadata**, **Features**, **Annotations**). These match the CLI's `--split`, `--include-metadata`, `--include-features` and `--include-annotations`.
- **Customize architecture and tokenizer** (step 2): layers, attention heads, embedding size, feed-forward size, context length, and the tokenizer. Choosing a preset fills these in.
  - **Byte** (default) needs no vocabulary. **Character** learns its characters from your data (plus printable ASCII).
  - **Word** learns up to **Vocabulary size** of the most frequent words from your data, or uses a **Word list** file (one word per line) if you pick one.
  - **BPE** learns word pieces from your data up to **Vocabulary size** (4,000 by default; it stops early on small datasets).
  - The learned vocabulary is saved in the model's `.json` file, so Inference and Fine-Tuning use exactly the same tokenizer.
- **Batch size, learning rate and dropout** (step 3).

The size presets set:

| Preset | Layers | Heads | Embedding | Feed-forward | Context | Epochs | Batch | Learning rate |
|---|---|---|---|---|---|---|---|---|
| Small (Fast) | 4 | 4 | 128 | 512 | 256 | 5 | 64 | 0.001 |
| Medium (Balanced) | 6 | 8 | 256 | 1024 | 512 | 10 | 32 | 0.001 |
| Large (Quality) | 12 | 8 | 512 | 2048 | 1024 | 20 | 16 | 0.0005 |

**While training**, the form is replaced by a progress card: epoch and batch progress bars, the file being trained on (for example *jack-and-jill.txt (2 of 3)*), **Current loss**, **Average loss**, **Tokens / sec**, **Elapsed** and **Time remaining**, a live loss chart, and an expandable **Training log**. **Pause**, **Resume** and **Stop** (<kbd>Esc</kbd>) are always available.

**Stopping keeps your progress.** Stop saves a checkpoint, and checkpoints are also saved while training runs. Start training again with the same model name, settings and data and Prima offers to **Continue** the interrupted run or **Start over**. Fine-tuning works the same way.

<img src="../../assets/screenshots/training-dark-progress.png" alt="Training in progress in the dark theme, showing epoch 2 of 3, the loss chart and the speed" width="820">

**When it finishes**, you see the final loss, duration and file path, with **Try it in Inference**, **Open in Model Library** and **Train another model**.

What the settings mean: [Model Concepts](../../REFERENCE.md). What happens during training: [How Training Works](../../TRAINING.md).

## Fine-Tuning

Teach an existing model a new style or task with a smaller, focused dataset. It's much faster than training from scratch, and the base model is never changed.

| Step | What you choose |
|---|---|
| **1 · Base model** | From your Model Library, or **Browse file…**. Its name, size, tokenizer, context length and architecture are shown. |
| **2 · Fine-tuning data** | A dataset, folder or single file, read the same way as in Training, with the same **JSONL options**. *A few hundred good examples go a long way.* The base model's tokenizer is reused. |
| **3 · Training settings** | **Use recommended settings** (on by default: lower learning rate, fewer epochs). Turn it off to edit **Epochs** (1–5 is usually best), **Learning rate** (0.00001–0.0001) and **Batch size** (4–16). |
| **4 · Save location** | The output file (a new file, `<base>_finetuned.bin` by default) and **Add to Model Library when finished**. |

Press **Start fine-tuning** (<kbd>Ctrl</kbd>+<kbd>Enter</kbd>). Progress and completion look the same as Training. More guidance: [Fine-Tuning Guide](../../FINE_TUNING.md).

## Inference

Load a model, give it a prompt, and see what it writes.

<img src="../../assets/screenshots/inference-light.png" alt="The Inference screen with a prompt and the generated text across the full width" width="820">

- **Model**: **Load model…** opens a `.bin` file (or use **Chat** from the Model Library, or **Try it in Inference** after training, which load the model for you). The card shows the file, architecture, tokenizer, context length and parameter count. **Unload** frees memory.
- **Prompt**: type the start of some text. **Insert a template…** offers starting points, and the ▲/▼ buttons step through earlier prompts. The line under it shows the temperature and length in use. **Generate** (<kbd>Ctrl</kbd>+<kbd>Enter</kbd>); **Stop** (<kbd>Esc</kbd>).
- **Output**: the generated text with a token count, plus **Copy**, **Save…** and **Clear**.
- **Settings** (<kbd>Ctrl</kbd>+<kbd>G</kbd>) opens the generation settings in a small window of their own, so the prompt and output keep the full width. Leave it open while you try prompts: changes apply to the next generation. It has **Style** (Creative = 1.0, Balanced = 0.7, Precise = 0.3 temperature), **Temperature**, **Max length**, **Show text as it is generated** and **Show special tokens**. **Advanced sampling** has Top-K (0 = off), Top-P (1 = off) and Repetition penalty (1 = off); they apply when the section is open.
- **History** drops down past prompts and results. Start a new session, save or open a history file, and **Reuse selected prompt**.

## Model Library

Every model you've trained, fine-tuned or imported, with **search**, **Format** / **Status** filters and **Sort**.

<img src="../../assets/screenshots/models-light-details.png" alt="The Model Library listing two trained models and a GGUF export, with the details panel open" width="820">

Each row shows the format, file size, architecture, tokenizer, final loss and badges (**Ready**, **Fine-tuned**, **File missing**). Row actions:

| Action | What it does |
|---|---|
| **Chat** | Open the model in Inference, loaded |
| **Fine-tune** | Open it as the base model in Fine-Tuning |
| **Export / convert** | Open it as the source in [Convert](#convert) |
| **Details** | Side panel with metadata, lineage and training summary |
| **Rename** | Change the name shown in Prima (the file on disk is not renamed) |
| **Show in folder** | Reveal the file in Explorer / Finder |
| **Locate file…** | Re-link a model whose file has moved (shown when the file is missing) |
| **Delete** | Remove from the library (the file stays on disk) |

**Import model…** adds an existing `.bin`, `.gguf` or `.onnx` file. Only Prima `.bin` models can be used for Inference, Fine-Tuning and Convert.

## Data Library

<img src="../../assets/screenshots/data-light.png" alt="The Data Library listing four datasets with their size, tokens and status" width="820">

Folders and files of text to train or fine-tune on. Prima reads them in place; nothing is copied.

- **Add folder…** for a folder of plain-text files (`.txt`, `.md`) or JSONL files, or **Add file…** for a single file such as a JSONL file (`.jsonl`).
- Each dataset shows its format, file count, size and record count, plus a status: **Ready**, **Check warnings** or **Problem found**.
- Expand a dataset to see its files and a preview. **Train** opens it in Training (and **Fine-tune** in Fine-Tuning) with the dataset selected.

> [!IMPORTANT]
> Training and fine-tuning read the `.txt`, `.md` and `.jsonl` files **directly inside** a dataset folder; subfolders are not searched. (The CLI reads the same files, with `--jsonl` for JSONL.) If a folder has both text and JSONL files, only the JSONL records are used. A `.json` file (a single JSON document) is not read: save one record per line as `.jsonl`.

## Convert

Export a Prima model to **GGUF** (with F32, F16, Q8_0 or Q4_0 quantization) for llama.cpp, or to a standard **ONNX** model for ONNX Runtime.

<img src="../../assets/screenshots/conversion-light.png" alt="The Convert screen with GGUF output and Q4_0 quantization" width="820">

1. **Source model**: format **PrimaBinary** and the `.bin` file.
2. **Output**: the target format, **Save as** location, and **Quantization** (GGUF) or **ONNX opset**.
3. **Convert now**, or **Add to queue** and **Run queue** for several jobs.

> [!WARNING]
> Exports load in ONNX Runtime and llama.cpp, with some limits (for example, word-tokenizer models can't be exported to GGUF). Converting GGUF or ONNX back into Prima isn't implemented yet, even though the source **Format** list offers them. Read [Exporting Models](../../MODEL_EXPORT.md#known-limitations) first.

## Settings

| Section | Settings |
|---|---|
| **Appearance** | **Theme**: Default follows your OS, Light, Dark, or one of 14 palettes that set every color (dark: Midnight, Forest, Ember, Lagoon, Amethyst, Graphite, Rosewood, Nightfall; light: Paper, Sky, Mint, Lavender, Sandstone, Blossom). **Accent color** (Blue, Green, Purple, Orange, Red) applies to Default, Light and Dark; a palette brings its own. **Text size** (Small, Medium, Large) |
| **Storage** | Model library folder, data library folder; under **Advanced**, the export folder (or **Ask each time**) and checkpoint folder |
| **Compute device** | Detected device, memory and GPU availability; **Run test**; **Preferred device** (Auto, GPU, CPU); **Minimum GPU memory (MB)**; **Always use the CPU**. Changes apply to the next model you load or train |
| **Hardware safety** | **Default safety mode**, **Eco mode**, **Log thermal events**; under **Advanced**, the four **Temperature limits** (warn, slow down, pause, stop) with **Check limits** |
| **Training and inference** | Checkpoint interval, **Checkpoint when paused for heat** and **Resume from checkpoints** (offer to continue an interrupted run); under **Generation limits**, a tokens-per-second limit and a generation timeout |
| **Backup and transfer** | **Export settings…**, **Import settings…**, **Open settings folder** |
| **About** | App version, runtime, operating system and the settings file location |

Click **Save settings** to apply changes, or **Reset to defaults**. Prima keeps its library database, default `Models` and `Data` folders and `settings.json` in a `Prima` folder inside your user application-data directory; **About** shows the exact path.

## Device Status and Hardware Safety

The sidebar footer always shows where work runs: the NVIDIA GPU name with its temperature and utilization, **Apple GPU (Metal)** with the caption *Apple Metal · shares system memory* on an Apple silicon Mac, or **Running on CPU**. A colored dot reflects the thermal status. Click it to open the **device monitor**. On a Mac, the device monitor and the **Settings** device card show the Apple GPU with memory *Shared with system* and temperature N/A (macOS reports thermal pressure instead, which the safety governor uses).

During training (on a GPU or the CPU), the shared safety governor slows training when the device runs hot, **pauses it automatically at the critical temperature** and resumes when it has cooled down, and saves a checkpoint and stops at the shutdown temperature; the app shows each step in the banner and log. Safety modes and thresholds are explained in [GPUs and Hardware Safety](../../GPU_DETECTION.md#hardware-safety).

## Keyboard Shortcuts

| Shortcut | Action |
|---|---|
| <kbd>Ctrl</kbd>+<kbd>H</kbd> | Home |
| <kbd>Ctrl</kbd>+<kbd>1</kbd> | Training |
| <kbd>Ctrl</kbd>+<kbd>2</kbd> | Fine-Tuning |
| <kbd>Ctrl</kbd>+<kbd>3</kbd> | Inference |
| <kbd>Ctrl</kbd>+<kbd>4</kbd> | Models |
| <kbd>Ctrl</kbd>+<kbd>5</kbd> | Data |
| <kbd>Ctrl</kbd>+<kbd>6</kbd> | Convert |
| <kbd>Ctrl</kbd>+<kbd>,</kbd> | Settings |
| <kbd>Ctrl</kbd>+<kbd>Enter</kbd> | Start training / start fine-tuning / generate (on that screen) |
| <kbd>Ctrl</kbd>+<kbd>G</kbd> | Generation settings (on the Inference screen) |
| <kbd>Esc</kbd> | Stop training / stop fine-tuning / stop generating |

Shortcuts use <kbd>Ctrl</kbd> on every platform, including macOS. On macOS the menu bar adds the usual <kbd>Cmd</kbd> shortcuts as well: <kbd>Cmd</kbd>+<kbd>0</kbd> to <kbd>Cmd</kbd>+<kbd>6</kbd> for the screens, <kbd>Cmd</kbd>+<kbd>,</kbd> for Settings, <kbd>Cmd</kbd>+<kbd>N</kbd> for a new training run, <kbd>Cmd</kbd>+<kbd>O</kbd> to load a model and <kbd>Cmd</kbd>+<kbd>W</kbd> to close the window. Hover over a sidebar item to see its shortcut.

## How Safety Settings Apply

- **Training and fine-tuning** use the run's **Safety mode** and **Thermal protection** choice (fine-tuning uses the default mode from **Settings**). Temperature limits you change in **Settings** override the mode's presets; limits left at their defaults keep the preset.
- **Checkpoints** go to `<output>-checkpoints` next to the model, or to `<checkpoint folder>/<model name>` if you set a checkpoint folder in **Settings**, at the interval set there.
- **Log thermal events** writes `<output>-thermal.log` next to the model. **Eco mode** lowers every temperature limit by 10 °C and caps GPU power where the driver allows it.
- **Inference** enforces the tokens-per-second cap (when **Limit generation speed** is on) and the generation timeout from **Settings → Training and inference → Generation limits**. Generation runs off the UI thread, so streamed text appears as it is produced.

The rules behind these settings are described in [Hardware Safety](../../GPU_DETECTION.md#what-is-enforced).

## Troubleshooting

**"No GPU detected"**
- On an Apple silicon Mac the GPU is used through Metal and the sidebar shows **Apple GPU (Metal)**; **Settings → Compute device → Run test** runs a 256×256 matrix multiply on it. Intel Macs are not supported.
- Ensure NVIDIA drivers are installed and `nvidia-smi` works, then use **Settings → Compute device → Run test**.
- Make sure **Always use the CPU** is off.

**Training is very slow**
- Check the sidebar: if it says **Running on CPU**, see above.
- Use the **Small (Fast)** preset or reduce context length.
- Close other GPU-intensive applications.

**Model output is repetitive**
- Raise **Temperature** slightly (0.8–1.0), or train on more varied data.

**"Out of memory" errors**
- Reduce batch size (under **Advanced** in step 3).
- Reduce context length, or use a smaller preset (fewer layers/heads).
- Close other applications using GPU memory.

**Thermal warnings appear**
- Ensure proper ventilation.
- Turn on **Eco mode**, or choose the **Conservative** safety mode.
- Lower the temperature limits if your hardware runs hot.

More fixes: [Troubleshooting](../../TROUBLESHOOTING.md).

## Building from Source

**Prerequisites:** the .NET 10 SDK (the project targets `net8.0` and `net10.0`); optionally Visual Studio 2022+, Rider, or VS Code with the C# extension.

```bash
# Build (from the repository root)
dotnet build src/Prima.Desktop

# Run
dotnet run --project src/Prima.Desktop -f net10.0

# Publish a self-contained app (pick the runtime of the machine it will run on: win-x64, linux-x64, osx-arm64,
# or win-arm64 / linux-arm64 for CPU-only ARM64 builds; see Platform Compatibility)
dotnet publish src/Prima.Desktop -c Release -f net10.0 -r win-x64 --self-contained
```

The libtorch backend (CUDA, CPU + Metal, or CPU) is chosen for the runtime given with `-r`, or for the build machine when there is none, so you can publish for another platform (see [Package selection by target platform](../../COMPATIBILITY.md#package-selection-by-target-platform)).

### Project Structure

```text
Prima.Desktop/
├── App.axaml(.cs)      # Application entry, theme and services
├── Program.cs          # Process entry point
├── Assets/             # Window and app icons (from assets/brand)
├── Views/              # XAML views: ShellView (sidebar + workspace), HomeView, TrainingView,
│                       #   FineTuningView, InferenceView, ModelLibraryView, DataLibraryView,
│                       #   ConversionView, SettingsView, GpuMonitorView, WelcomeWizard, dialogs
├── Services/           # What needs Avalonia: dialogs, clipboard, appearance, UI thread
├── Controls/           # Reusable controls (loss chart, toasts, tooltips, lineage view)
├── Behaviors/          # File drop and list reordering
├── Converters/         # Value converters
├── Utilities/          # Chart optimization, debouncing, virtualization
└── Styles/             # Colors, base styles, animations, accessibility
```

The view models, services, models and data access are in `src/Prima.Workbench`, which the [terminal app](../../TUI.md) uses too.

### Dependencies

- **Avalonia 12.1** (+ Fluent theme, Inter font): cross-platform UI
- **CommunityToolkit.Mvvm**: MVVM infrastructure
- **LiveChartsCore (SkiaSharp)**: loss charts
- **Material.Icons.Avalonia**: icons
- **Xaml.Behaviors.Interactivity**: XAML behaviors
- **Microsoft.Extensions.DependencyInjection**: service wiring
- **Prima.Core**: the model, training and export engine

## License

MIT. See [LICENSE.md](../../LICENSE.md).

---

**Next:** [Command-Line Reference](../../CLI.md) · **See also:** [Prima README](../../README.md) · [Troubleshooting](../../TROUBLESHOOTING.md)
