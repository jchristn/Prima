# Prima in the terminal

`prima` is the terminal app for Prima. It does what the desktop app does, in any terminal and over SSH: collect data, train a model, fine-tune it, chat with it, convert it and watch the hardware.

It needs a terminal of at least 60 by 18 characters. It uses the same library and settings as the desktop app, and both can be open at once.

![Training a model in the terminal app, with progress and a loss chart](assets/screenshots/tui-training.png)

## Install

From a clone of the repository, with the .NET 10 (or .NET 8) SDK installed:

| System | Install | Replace with a new build | Remove |
| --- | --- | --- | --- |
| macOS (Apple silicon) | `scripts/macos/install-tool.sh` | `scripts/macos/reinstall-tool.sh` | `scripts/macos/remove-tool.sh` |
| Linux | `scripts/linux/install-tool.sh` | `scripts/linux/reinstall-tool.sh` | `scripts/linux/remove-tool.sh` |
| WSL 1 | `scripts/wsl/install-tool.sh` | `scripts/wsl/reinstall-tool.sh` | `scripts/wsl/remove-tool.sh` |
| WSL 2 | `scripts/wsl2/install-tool.sh` | `scripts/wsl2/reinstall-tool.sh` | `scripts/wsl2/remove-tool.sh` |
| Windows | `scripts\windows\install-tool.bat` | `scripts\windows\reinstall-tool.bat` | `scripts\windows\remove-tool.bat` |

Then run:

```
prima
```

If the command is not found, open a new terminal. The scripts say so when `~/.dotnet/tools` is missing from your PATH.

The first build downloads libtorch. On Windows and Linux x64 the scripts look for an NVIDIA GPU: with one, the tool includes CUDA and takes up to 10 GB on disk. Without one it takes about half a GB. Use `--cuda` or `--cpu` to decide yourself, and `--framework net8.0` or `--framework net10.0` to choose the framework. Removing the tool leaves your models, data and settings alone.

You can also run it without installing it:

```
dotnet run --project src/Prima.Tui --framework net10.0
```

## First steps

1. Press `9` in the menu (or `Alt+9`) for **Tools** and choose **Create training samples**, or go to **Data** and add a folder of your own texts.
2. On the **Data** screen, press Enter on the dataset and choose **Train**.
3. On the **Training** screen, choose the size preset **Small (Fast)** and press `F9`.
4. When it is done, press `F9` again to open the model in **Inference**. Type a prompt and press `F9`.

## Screens

| Key | Screen | What it is for |
| --- | --- | --- |
| `Alt+1` | Home | What to do first |
| `Alt+2` | Training | Train a new model, with live progress and a loss chart |
| `Alt+3` | Fine-Tuning | Teach an existing model something new |
| `Alt+4` | Inference | Give prompts to a model and see what it writes |
| `Alt+5` | Models | Everything you trained or imported: details, lineage, rename, remove |
| `Alt+6` | Data | Folders and files to train on: check, preview, statistics |
| `Alt+7` | Convert | Export to GGUF or ONNX, one at a time or as a queue |
| `Alt+8` | Monitor | Temperature, load and the log of thermal events |
| `Alt+9` | Tools | Sample data, tokenizer inspector, hardware details |
| `Alt+0` | Settings | Appearance, folders, device, safety limits |

![The Models screen, listing two trained models and a GGUF export](assets/screenshots/tui-models.png)

![The Inference screen, with a prompt and the generated text](assets/screenshots/tui-inference.png)

## Keys

The bottom line always shows the keys that work right now. `F1` lists all of them.

| Key | What it does |
| --- | --- |
| `Ctrl+K` | Find and run any command |
| `Esc` | Close details, or go to the menu |
| `Tab`, `Shift+Tab` | Next or previous field |
| Arrow keys | Move, or change a value |
| `Enter`, `Space` | Press a button, open a list, switch on or off |
| `F9` | The main action: train, generate, convert |
| `F7`, `F8` | Pause or resume, and stop |
| `F6` | The training log, in a window over the screen. `End` follows the newest lines, `C` clears it |
| `F2`, `Delete`, `F5`, `/` | Rename, remove, refresh and search in lists |
| `Ctrl+S` | Save the settings |
| `Ctrl+B`, `Ctrl+N` | Show the menu, show past notifications |
| `Ctrl+Q`, `Ctrl+C` | Quit. If a model is training, Prima asks first and saves a checkpoint |

The mouse works too. Hold Shift to select text with it (Option in iTerm2, Fn in Terminal on macOS).

In a file dialog, type or paste a path. `Tab` completes it, and `/` or `~` after the suggested folder starts a new path.

## Options

| Option | What it does |
| --- | --- |
| `--screen NAME` | Open a screen, for example `prima --screen training` |
| `--data-dir PATH` | Use another folder for the library and settings |
| `--theme NAME` | `Default` uses the colors of your terminal. `Light`, `Dark` and the palettes (for example `Midnight`, `Forest`, `Paper` or `Lavender`; `prima --theme x` lists them all) set their own |
| `--ascii` | Draw with plain characters, for fonts without line symbols |
| `--no-splash` | Skip the start screen |
| `--lang CODE` | Language. English (`en`) is the only one so far |
| `--version`, `--help` | Print and exit |

### NVIDIA GPU support

On Windows and Linux x64, `prima gpu` manages NVIDIA GPU support, PyTorch's CUDA build of libtorch, which the
installers leave out to stay small. The Settings screen's Device section has the same buttons.

| Command | What it does |
| --- | --- |
| `prima gpu` or `prima gpu status` | Show the NVIDIA GPU, whether GPU support is installed and in use, and whether CUDA works |
| `prima gpu install` | Download GPU support from PyTorch (2.9 GB on Windows, 3.9 GB on Linux), check it and install it. Ctrl+C stops it; running it again resumes the download |
| `prima gpu remove` | Delete GPU support and free its disk space |

`PRIMA_GPU_DIR`, `PRIMA_GPU_PACK_URL` and `PRIMA_GPU_SUPPORT=0` change where it goes, where it comes from, and whether
it is used; see [INSTALL.md](INSTALL.md#nvidia-gpu-support-windows-and-linux-x64). On macOS and on ARM64 there is
nothing to install, and `prima gpu` says so.

Prima needs a real terminal. In scripts and pipelines, use the command line programs `Prima.Training`, `Prima.FineTuning` and `Prima.Inference`.

The exit code is 0 after a normal end, 1 after an error and 2 for a wrong option. Closing the terminal window or sending SIGTERM also saves a checkpoint first; the exit code is then 128 plus the signal number.

## When something goes wrong

- **Garbled lines or question marks:** try `prima --ascii`.
- **No colors, or colors that are hard to read:** try `--theme Dark` or `--theme Light`, or pick a palette under **Settings**, **Theme**.
- **Alt and a digit do nothing in Terminal on macOS:** turn on "Use Option as Meta key" in the profile's keyboard settings, or press `Esc` and then the digit.
- **Function keys do something else on a laptop:** hold `Fn`, or use the buttons on the screen or `Ctrl+K`.
- **Anything else:** `logs/tui.log` in the data folder has the details. `prima --help` shows where that folder is.
