# Command-Line Reference

**What this covers:** every option, default, exit code and environment variable of `Prima.Training`, `Prima.FineTuning` and `Prima.Inference`, plus the interactive test console, with copy-paste examples.
**Who it's for:** anyone using Prima from a terminal or a script. For a guided first run, start with the [Quick Start](README.md#quick-start) instead.

> [!TIP]
> Every tool prints this information too: run it with `--help` (or `-h`, `-?`). The tables below match the option definitions in `src/Shared/CliArgs.cs` and `src/Shared/PrimaCli.cs`.

## Contents

- [Running the Tools](#running-the-tools)
- [How Options Work](#how-options-work)
- [Output, Errors and Exit Codes](#output-errors-and-exit-codes)
- [Prima.Training](#primatraining)
- [Prima.FineTuning](#primafinetuning)
- [Prima.Inference](#primainference)
- [Shared Option Groups](#shared-option-groups)
  - [Training Loop Options](#training-loop-options)
  - [JSONL Data Options](#jsonl-data-options)
  - [Hardware Options](#hardware-options)
  - [Safety Options](#safety-options)
  - [General Options](#general-options)
- [JSONL Data Format](#jsonl-data-format)
- [Scripting Recipes](#scripting-recipes)
- [Environment Variables](#environment-variables)
- [Interactive Test Console](#interactive-test-console)

## Running the Tools

The tools are .NET console apps in `src/`. Each project targets both `net8.0` and `net10.0`, so `dotnet run` needs `-f` to pick one. Everything after `--` is passed to the tool.

```bash
# From the repository root
dotnet run --project src/Prima.Training  -f net10.0 -- --help
dotnet run --project src/Prima.FineTuning -f net10.0 -- --help
dotnet run --project src/Prima.Inference -f net10.0 -- --help
```

For repeated use, build once and run the output directly:

```bash
dotnet build src/Prima.sln -c Release
# macOS / Linux
src/Prima.Training/bin/Release/net10.0/Prima.Training --version
# Windows
src\Prima.Training\bin\Release\net10.0\Prima.Training.exe --version
# Any OS
dotnet src/Prima.Training/bin/Release/net10.0/Prima.Training.dll --version
```

The rest of this page writes commands as `Prima.Training …`; substitute whichever form you use.

Running a tool with no arguments prints a short usage summary and exits with code 2.

## How Options Work

- **Two spellings for values:** `--epochs=20` and `--epochs 20` are equivalent.
- **Aliases:** many options have a shorter or more familiar alias (for example `--lr` for `--learning-rate`). Aliases are listed next to each option; all older spellings still work.
- **Case-insensitive:** option names and choice values ignore case (`--Device=CPU` works).
- **Numbers use `.` as the decimal separator**, whatever your system locale.
- **Switches take no value:** `--jsonl`, not `--jsonl=true`.
- **`--` ends option parsing:** everything after it is treated as a positional argument.
- **Prompts that start with `-`** are fine in the `<prompt>` position, as long as they are not a known option. To be safe, put them after `--`: `Prima.Inference model.bin -- "-- a list item"`.
- **Strict validation:** unknown options, missing values, out-of-range numbers and invalid choices stop the tool with exit code **2** and a suggestion:

  ```text
  $ Prima.Training --epoch=3 MyGPT ./data ./m.bin
  error: Unknown option '--epoch'.
    hint: Did you mean '--epochs'? Run 'Prima.Training --help' for all options.
  ```

## Output, Errors and Exit Codes

- **stdout** carries normal output: the banner, the run summary, progress and results.
- **stderr** carries problems, always in the same shape, and is shown even with `--quiet`:

  ```text
  error: Training data not found: ./nope
    hint: Pass a folder containing .txt or .md files, or a single file, as <input-dir>.
  ```

  Warnings use `warning: …` with an optional `hint: …`.
- **`-q` / `--quiet`** prints only results and errors. `Prima.Training` and `Prima.FineTuning` print the output model path; `Prima.Inference` prints just the generated text.
- **Color** is used on interactive terminals. It is turned off by `--no-color`, by the `NO_COLOR` environment variable (any non-empty value), by `TERM=dumb`, and when output is redirected. `FORCE_COLOR=1` forces it on.

| Exit code | Meaning | Typical cause |
|---|---|---|
| `0` | Success | |
| `1` | Run failed | Training, loading or generation error |
| `2` | Usage error | Unknown option, missing argument, bad value, `--embedding` not divisible by `--heads` |
| `3` | Input not found | Model file, its `.json` metadata, a `--vocab` / `--merges` file, the training data (or no usable files in the folder), or nothing to `--resume` |
| `4` | Device unavailable | `--device=gpu` with no usable GPU, or `--device=cuda` / `--device=mps` when that backend isn't available. The hint names what to use instead (for example, asking for `cuda` on an Apple silicon Mac suggests `--device=mps`) |
| `5` | Refused by a safety check | `--safety-mode=unrestricted` without `--i-accept-the-risk`; batch, context or memory limits (see [Hardware Safety](GPU_DETECTION.md#what-is-enforced)) |
| `75` | Stopped by the safety governor | The device reached the shutdown temperature, or stayed too hot for 10 minutes while paused. Training and fine-tuning save a checkpoint and the partial model first; inference keeps the text generated so far |
| `130` | Cancelled with Ctrl-C | Training and fine-tuning save the partial model first |

## Prima.Training

<img src="assets/screenshots/cli-training.png" alt="Prima.Training in a terminal: the run settings, hardware, safety limits, loss for each epoch and the commands to try next" width="720">

Train a new model from a folder of text files.

```text
Prima.Training <model-name> <input-dir> <output-path> [options]
Prima.Training --device-info [--device=<type>]
```

| Argument | Description |
|---|---|
| `<model-name>` | Name stored with the model, e.g. `MyGPT` |
| `<input-dir>` | Folder of `.txt`, `.md` and `.text` files to learn from (or `.jsonl` with `--jsonl`), or a single file. Only files directly in the folder are read, in name order; subfolders are not searched. |
| `<output-path>` | Where to write the model, e.g. `./models/mygpt.bin`. The metadata is written beside it as `mygpt.json`. Missing folders are created. |

**Model options** (the architecture; see [Model Concepts](REFERENCE.md) for what each one means):

| Option | Alias | Default | Description |
|---|---|---|---|
| `--context=<n>` | `--context-size` | `128` | Tokens the model sees at once |
| `--embedding=<n>` | `--embedding-dim` | `128` | Embedding width; must be divisible by `--heads` |
| `--heads=<n>` | | `4` | Attention heads per layer |
| `--layers=<n>` | | `4` | Transformer layers |
| `--ff-dim=<n>` | | `512` | Feed-forward width |
| `--dropout=<f>` | | `0.1` | Dropout rate, 0 to 1 |

**Tokenizer options** (see [Tokenization](TOKENIZATION.md#tokenizers-in-prima)):

| Option | Default | Description |
|---|---|---|
| `--tokenizer=<type>` | `byte` | `byte`, `character` (alias `char`), `word` or `bpe` |
| `--vocab=<path>` | | Vocabulary file for `word` or `bpe`. Without it, the vocabulary is learned from the training data |
| `--merges=<path>` | | Merges file for `bpe`; give it together with `--vocab` |
| `--vocab-size=<n>` | `20000` word, `4000` bpe | Largest vocabulary to learn from the data |
| `--charset=<set>` | | Character tokenizer set: `ascii`, `extended`, or a literal list of characters (emoji included). Without it, the characters are learned from the training data |

**Also accepts:** [Training loop options](#training-loop-options) (defaults: 10 epochs, batch 32, learning rate 0.001), [JSONL data options](#jsonl-data-options), [Hardware options](#hardware-options), [Safety options](#safety-options) and [General options](#general-options).

**Examples:**

```bash
# Train a small model for 20 epochs
Prima.Training MyGPT ./data ./models/mygpt.bin --epochs=20 --layers=6

# Quick test run on the CPU with a tiny model (about a minute on 100 KB of text)
Prima.Training Tiny ./data ./models/tiny.bin --epochs=1 --layers=2 --embedding=64 --context=64 --device=cpu

# Bigger model, familiar aliases, space-separated values
Prima.Training MyGPT ./data ./models/mygpt.bin --layers 6 --embedding-dim 256 --heads 8 --context-size 256 --ff-dim 1024 --batch-size 16 --lr 0.0005

# Gentle on a consumer GPU
Prima.Training MyGPT ./data ./models/mygpt.bin --safety-mode=conservative --eco-mode

# Require the Apple GPU (Metal) on an Apple silicon Mac; exits with code 4 if it isn't available
Prima.Training MyGPT ./data ./models/mygpt.bin --device=mps

# Train on JSONL records, including feature tags
Prima.Training MyGPT ./sample/JSONL ./models/mygpt.bin --jsonl --jsonl-features
```

When training finishes, the tool prints the model size, the loss per epoch, a short sample of generated text, and ready-to-run `Prima.Inference` / `Prima.FineTuning` commands for the new model.

## Prima.FineTuning

<img src="assets/screenshots/cli-finetuning.png" alt="Prima.FineTuning teaching the trained model a second book, with the loss falling from 2.31 to 1.83" width="720">

Continue training an existing model on new text. The base model is not modified unless you point `<output-path>` at the same file (the tool warns you if you do).

```text
Prima.FineTuning <model-path> <input-dir> <output-path> [options]
Prima.FineTuning --device-info [--device=<type>]
```

| Argument | Description |
|---|---|
| `<model-path>` | Base model `.bin`, with its `.json` metadata beside it |
| `<input-dir>` | Folder of `.txt`, `.md` and `.text` files to fine-tune on (or `.jsonl` with `--jsonl`), or a single file |
| `<output-path>` | Where to write the fine-tuned model `.bin` (metadata goes beside it) |

**Accepts:** [Training loop options](#training-loop-options) (defaults: **5** epochs, batch **16**, learning rate **0.0001**), [JSONL data options](#jsonl-data-options), [Hardware options](#hardware-options), [Safety options](#safety-options) and [General options](#general-options).

- The model shape and tokenizer always come from the base model's metadata. Model and tokenizer options such as `--layers` are not accepted.
- Epochs, batch size, learning rate and streaming settings always come from this command line (or its defaults), not from the base model.
- The safety switches `--eco-mode`, `--power-limit-watts`, `--allow-memory-overflow`, `--allow-large-context`, `--no-gc-between-epochs` and `--disable-thermal-protection`, and the `--checkpoint-dir` and `--thermal-log` paths, start from their defaults rather than being inherited from the base model.

**Examples:**

```bash
# Fine-tune with the defaults (5 epochs, learning rate 0.0001)
Prima.FineTuning ./models/base.bin ./finetune-data ./models/finetuned.bin

# One quick epoch on the CPU
Prima.FineTuning ./models/base.bin ./finetune-data ./models/ft.bin --epochs=1 --device=cpu

# Very small dataset: gentler settings
Prima.FineTuning ./models/base.bin ./shakespeare ./models/shakespeare.bin --epochs=3 --lr=0.00005 --batch-size=8
```

See the [Fine-Tuning Guide](FINE_TUNING.md) for choosing these values.

## Prima.Inference

<img src="assets/screenshots/cli-inference.png" alt="Prima.Inference continuing a prompt with a trained model" width="720">

Generate text from a trained model.

```text
Prima.Inference <model-path> <prompt> [options]
Prima.Inference --device-info [--device=<type>]
```

| Argument | Description |
|---|---|
| `<model-path>` | Trained model `.bin`, with its `.json` metadata beside it |
| `<prompt>` | Text to continue. Quote it if it contains spaces. Must not be empty. |

**Generation options:**

| Option | Alias | Default | Description |
|---|---|---|---|
| `--length=<n>` | `--max-tokens` | `100` | Maximum number of tokens to generate |
| `--temperature=<f>` | `--temp` | `1.0` | Randomness: 0.7–0.9 is creative; below 0.5 is focused but repetitive. Must be above 0. |

**Safety options (inference):**

| Option | Default | Description |
|---|---|---|
| `--max-tokens-per-second=<n>` | `0` | Pace generation to at most this many tokens per second; 0 is unlimited |
| `--generation-timeout=<s>` | `300` | Stop generating after this many seconds; the text generated so far is printed with a "stopped early" note |
| `--thermal-check-interval=<n>` | `100` | Read the temperature (or thermal pressure) every this many tokens; throttle, pause or stop exactly as in training. The thresholds come from the model's metadata |
| `--disable-thermal-protection` | | Turn off temperature monitoring and thermal actions (the rate limit and timeout still apply) |

All four are enforced by the shared safety governor; see [Hardware Safety](GPU_DETECTION.md#hardware-safety). A thermal stop exits with code `75`.

**Also accepts:** [Hardware options](#hardware-options) and [General options](#general-options).

**Examples:**

```bash
# Continue a prompt
Prima.Inference ./models/mygpt.bin "Once upon a time" --length=200

# More focused output, using the aliases
Prima.Inference ./models/mygpt.bin "The weather today" --max-tokens 150 --temp 0.6

# Only the generated text, for scripts
Prima.Inference ./models/mygpt.bin "Hello" --quiet > out.txt

# Steer a model trained on JSONL metadata (see the JSONL format below)
Prima.Inference ./models/mygpt.bin "<META:author=Mark Twain>
Write a paragraph about a river town."
```

The output shows your prompt dimmed, followed by the continuation, then the number of tokens generated and the speed.

## Shared Option Groups

### Training Loop Options

Accepted by `Prima.Training` and `Prima.FineTuning`.

| Option | Alias | Default (Training / Fine-tuning) | Description |
|---|---|---|---|
| `--epochs=<n>` | | `10` / `5` | Passes over the training data |
| `--batch=<n>` | `--batch-size` | `32` / `16` | Sequences per optimizer step. Lower it if memory runs out. |
| `--learning-rate=<f>` | `--lr` | `0.001` / `0.0001` | Optimizer step size (must be above 0) |
| `--streaming` | | off | Step through each file in order with a stride of `context - overlap` tokens, instead of one shuffled window at every token offset. Far fewer batches per epoch (roughly `1/(context - overlap)` as many) |
| `--overlap=<n>` | | `0` | Tokens shared between consecutive windows (with `--streaming`) |
| `--resume` | | off | Continue an interrupted run from its newest checkpoint (see [Resuming a Run](#resuming-a-run)) |
| `--progress-interval-ms=<ms>` | `--progress-ms` | `1000` | How often the progress line refreshes |

### JSONL Data Options

Accepted by `Prima.Training` and `Prima.FineTuning`. See [JSONL Data Format](#jsonl-data-format).

| Option | Default | Description |
|---|---|---|
| `--jsonl` | off | Read `.jsonl` records from `<input-dir>` instead of text files |
| `--jsonl-split=<name>` | `train` | Only use records with this `split`; pass an empty value (`--jsonl-split=`) for all records |
| `--jsonl-no-metadata` | | Do not inject `<META:…>` lines (metadata is injected by default) |
| `--jsonl-features` | | Inject `<FEAT:…>` lines |
| `--jsonl-annotations` | | Inject `<ANN:…>` lines |

### Resuming a Run

Training and fine-tuning save a checkpoint periodically, when you press Ctrl-C, and on a safety stop. To continue, repeat the same command with `--resume`:

```bash
Prima.Training MyGPT ./data ./models/mygpt.bin --epochs=20            # interrupted
Prima.Training MyGPT ./data ./models/mygpt.bin --epochs=20 --resume   # continues where it stopped
```

- It uses the newest checkpoint of an unfinished run with the same model name in `--checkpoint-dir`, restores the weights, optimizer and random state, and skips the batches already done. On the CPU the result is identical to a run that was never interrupted; on a GPU, dropout differs slightly because GPU random state is not saved.
- The model shape, tokenizer, batch size, streaming settings and training data must be the same; otherwise the tool says what differs and exits with code 2. Epochs, learning rate, dropout, device and safety settings may change, so you can also extend an interrupted run with a larger `--epochs`.
- With nothing to resume (including a run that already finished) it exits with code 3. To train a finished model further, use `Prima.FineTuning`.

### Hardware Options

Accepted by all three tools. See [GPUs and Hardware Safety](GPU_DETECTION.md#choosing-a-device).

| Option | Default | Description |
|---|---|---|
| `--device=<type>` | `auto` | `auto` uses a GPU when one is usable (NVIDIA CUDA, then Apple Metal), else the CPU; `gpu` requires any supported GPU; `cuda` requires an NVIDIA GPU; `mps` (alias `metal`) requires Apple Metal on an Apple silicon Mac; `cpu` always uses the CPU. `gpu`, `cuda` and `mps` exit with code 4 if that device isn't usable |
| `--device-info` | | Show detected hardware and the device the tool would use, then exit |

### Safety Options

Accepted by `Prima.Training` and `Prima.FineTuning`. Temperatures are in °C; defaults shown are for the `balanced` mode. They apply to whatever the run is using: GPU temperatures as given, CPU temperatures with every limit raised by 10 °C, and OS thermal pressure on macOS. What each mode sets and exactly how each option is enforced is explained in [Hardware Safety](GPU_DETECTION.md#hardware-safety).

| Option | Default | Description |
|---|---|---|
| `--safety-mode=<mode>` | `balanced` | `conservative` (consumer GPUs), `balanced`, `performance` (datacenter), `unrestricted` (needs `--i-accept-the-risk`) |
| `--gpu-warning-temp=<°C>` | `75` | Print a warning at this temperature |
| `--gpu-throttle-temp=<°C>` | `80` | Add `--throttle-delay-ms` before every batch from this temperature until it drops 3 °C below it |
| `--gpu-critical-temp=<°C>` | `85` | Pause training until the device cools to the cool-down target (70 °C balanced) |
| `--gpu-shutdown-temp=<°C>` | `90` | Save a checkpoint and the partial model, then stop with exit code `75` |
| `--throttle-delay-ms=<ms>` | `100` | Delay before each batch while throttling; doubles at 5 °C over the limit, triples at 10 °C |
| `--epoch-cooldown-seconds=<s>` | `30` | Rest between epochs for up to this long; ends as soon as the device reads at or below the cool-down target. Without any temperature reading the full time is waited |
| `--checkpoint-interval-minutes=<min>` | `15` | Save a checkpoint this often (the three newest are kept); 0 disables |
| `--checkpoint-dir=<path>` | `<output>-checkpoints` | Directory for checkpoints (periodic, on Ctrl-C and on a safety stop), and where `--resume` looks |
| `--eco-mode` | | Lower every temperature limit by 10 °C and, on NVIDIA, cap power at 70% of the default (needs administrator rights; otherwise a warning is printed) |
| `--power-limit-watts=<w>` | `0` | NVIDIA power limit via `nvidia-smi -pl` (needs administrator rights; restored when the run ends). 0 keeps the GPU default |
| `--allow-memory-overflow` | | Skip the batch-size and GPU memory (VRAM) checks |
| `--allow-large-context` | | Allow `--context` above 1024 |
| `--no-gc-between-epochs` | | Skip garbage collection between epochs (`performance` and `unrestricted` always do) |
| `--disable-thermal-protection` | | Turn off temperature monitoring and all thermal actions (throttle, pause, stop, epoch cool-down). Periodic checkpoints still run |
| `--thermal-log=<path>` | | Append readings (at most one a minute), every safety event and a summary to this file |
| `--i-accept-the-risk` | | Required with `--safety-mode=unrestricted` |

### General Options

Accepted by all three tools.

| Option | Description |
|---|---|
| `-h`, `--help`, `-?` | Show help and exit (code 0) |
| `-V`, `--version` | Show version information and exit. With `--quiet`, prints only the tool version. |
| `-q`, `--quiet` | Print only results and errors (for scripts) |
| `-y`, `--yes` | Assume yes for confirmation prompts (no tool currently asks; accepted so scripts can pass it) |
| `--no-color` | Disable color (the `NO_COLOR` variable is also honored) |

```text
$ Prima.Training --version
Prima.Training 0.1.0
  Prima.Core  0.1.0
  TorchSharp  0.107.0
  Runtime     .NET 10.0.14
```

## JSONL Data Format

With `--jsonl`, each line of each `*.jsonl` file in `<input-dir>` is one JSON object with a `text` field and optional `id`, `source`, `split`, `metadata`, `features` and `annotations`. Field names are case-insensitive; `metadata`, `features` and `annotations` are objects whose values must be JSON strings (write `"year":"1884"`, not `"year":1884`). Blank lines are skipped; a record in the selected split with missing or empty `text` stops the run with an error. Records without a `split` field are left out unless you pass `--jsonl-split=`.

```json
{"id":"doc-001","split":"train","text":"The river was quiet at dusk.","metadata":{"author":"Mark Twain"},"features":{"language":"en"}}
```

Prima turns the extra fields into tag lines in front of the text, so the model learns to associate them with what follows. With `--jsonl-features`, the record above becomes:

```text
<META:id=doc-001>
<META:author=Mark Twain>
<FEAT:language=en>
The river was quiet at dusk.
```

Metadata lines (including `id` and `source`, when present) are included by default; features and annotations are opt-in (`--jsonl-features`, `--jsonl-annotations`). To steer generation later, start your prompt with the same tags. Examples are in [`sample/JSONL`](sample/JSONL). More detail: [How Training Works → JSONL](TRAINING.md#jsonl-with-metadata-and-features).

## Scripting Recipes

**Bash: stop on failure and branch on the exit code**

```bash
set -euo pipefail
model=$(Prima.Training MyGPT ./data ./models/mygpt.bin --quiet --device=cpu)
Prima.Inference "$model" "Once upon a time" --quiet --temp 0.8 > sample.txt
```

`--device=gpu` accepts any supported GPU (NVIDIA CUDA or Apple Metal), so the same script works on a Windows or Linux NVIDIA machine and on an Apple silicon Mac.

```bash
Prima.Training MyGPT ./data ./models/mygpt.bin --device=gpu
case $? in
  0)   echo "trained" ;;
  4)   echo "no GPU; retrying on CPU"; Prima.Training MyGPT ./data ./models/mygpt.bin --device=cpu ;;
  130) echo "cancelled; partial model saved" ;;
  *)   echo "failed" >&2; exit 1 ;;
esac
```

**PowerShell**

```powershell
$model = & Prima.Training MyGPT .\data .\models\mygpt.bin --quiet
if ($LASTEXITCODE -ne 0) { throw "training failed ($LASTEXITCODE)" }
& Prima.Inference $model "Once upon a time" --quiet | Set-Content sample.txt
```

**Check hardware in CI**

```bash
Prima.Training --device-info --device=gpu || echo "GPU not usable (exit $?)"
```

## Environment Variables

| Variable | Effect |
|---|---|
| `NO_COLOR` | Any non-empty value disables color ([no-color.org](https://no-color.org)) |
| `FORCE_COLOR` | Any value other than `0` or `false` (for example `1`) forces color even when output is redirected (ignored if `NO_COLOR` or `--no-color` is set) |
| `TERM=dumb` | Disables color and live progress redraws |
| `PRIMA_DEBUG=1` | Print the full stack trace after an unexpected error |
| `FORCE_CPU=1` (or `true`) | Always use the CPU, whatever `--device` says |
| `PRIMA_GPU_DIR` | Where NVIDIA GPU support is installed and loaded from (installer builds on Windows and Linux x64; see [INSTALL.md](INSTALL.md#nvidia-gpu-support-windows-and-linux-x64)) |
| `PRIMA_GPU_SUPPORT=0` | Do not use installed NVIDIA GPU support; train on the bundled CPU build |
| `PRIMA_FAKE_TELEMETRY` | Replace real temperature readings with a scripted sequence, to rehearse safety actions without heating anything (see [Trying It Without Overheating Anything](GPU_DETECTION.md#trying-it-without-overheating-anything)) |

## Interactive Test Console

<img src="assets/screenshots/console.png" alt="The interactive console loading a model, listing the tokens of a text and generating from a prompt" width="720">

`src/Test` is a REPL for experimenting: generate sample data, train, load, prompt and inspect tokenization without retyping long commands.

```bash
dotnet run --project src/Test -f net10.0
```

```text
prima> gendata
Output directory for training data: ./training-data
prima> train
Training data directory: ./training-data
Output model path [./models/PrimaGPT.bin]:
prima> prompt Once upon a time
```

| Command | Description |
|---|---|
| `?` (also `help`, `h`) | Show the help menu |
| `q` (also `quit`, `exit`, Ctrl-C) | Quit |
| `cls` (also `clear`) | Clear the screen |
| `debug` | Toggle stack traces on errors |
| `config` | Show the model configuration used by `train` |
| `config <key>=<value>` | Set a value, e.g. `config epochs=5` |
| `status` | Show what is loaded |
| `train` | Train a new model from a folder of text files |
| `finetune` | Fine-tune the loaded model on more data |
| `load` | Load a saved model (`.bin` + `.json`) |
| `save` | Save the current model |
| `reset` | Unload the model and restore the default configuration |
| `prompt` | Enter a prompt and stream the continuation |
| `prompt <text>` | Stream a continuation of `<text>` |
| `generate` | Generate with custom length, temperature and streaming |
| `gendata` | Write sample training text files to a folder |
| `genfinetune` | Write sample fine-tuning text files to a folder |
| `tokenize` | Show how text is split into tokens |
| `vocab` | Show tokenizer vocabulary details |
| `device` | Choose a device: 1 Auto (NVIDIA CUDA, then Apple Metal, else the CPU), 2 GPU (any supported GPU), 3 CPU |
| `deviceinfo` | Show hardware detection details |

Configuration keys for `config <key>=<value>`: `name`, `epochs`, `context`, `embedding`, `heads`, `layers`, `ff-dim`, `batch`, `learning-rate`, `dropout`, `tokenizer` (`byte`, `character`, `word`, `bpe`), `device` (`auto`, `gpu` (any GPU), `cuda`, `mps` (alias `metal`), `cpu`), the same choices as the CLIs' `--device`.

---

**Next:** [How Training Works](TRAINING.md) · **See also:** [GPUs and Hardware Safety](GPU_DETECTION.md) · [Troubleshooting](TROUBLESHOOTING.md)
