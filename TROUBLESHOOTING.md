# Troubleshooting

**What this covers:** fixes for the most common problems (setup, GPU detection, memory, slow training, poor output) and tips for faster runs.
**Who it's for:** anyone whose run didn't go as expected. Every CLI error also prints a `hint:` line with the most likely fix; start there.

## Contents

- [Reading an Error](#reading-an-error)
- [Setup and Running](#setup-and-running)
- [GPU Not Detected](#gpu-not-detected)
- [Out of Memory](#out-of-memory)
- [Training Is Slow](#training-is-slow)
- [High Loss After Training](#high-loss-after-training)
- [Repetitive or Garbled Output](#repetitive-or-garbled-output)
- [Desktop App](#desktop-app)
- [Performance Tips](#performance-tips)

## Reading an Error

CLI errors go to stderr as `error: …` followed by `hint: …`, and the exit code tells you the category:

| Exit code | Category | First thing to check |
|---|---|---|
| `2` | Usage | The `hint:` line usually has the corrected option ("Did you mean …?"). Run the tool with `--help`. |
| `3` | Input not found | The path, and that `name.json` sits next to `name.bin`. Data folders need `*.txt` files directly inside them (or `*.jsonl` with `--jsonl`). |
| `4` | Device unavailable | You asked for `--device=gpu`; see [GPU Not Detected](#gpu-not-detected), or use `--device=auto`. |
| `5` | Safety check | Lower `--batch` / `--context`, or pass the `--allow-*` override named in the message. |
| `75` | Safety stop | The device reached the shutdown temperature (or stayed too hot while paused). See [Training Slows Down, Pauses or Stops for Safety](#training-slows-down-pauses-or-stops-for-safety). |
| `1` | Run failed | Rerun with `PRIMA_DEBUG=1` for the full stack trace. |

The full table is in the [Command-Line Reference](CLI.md#output-errors-and-exit-codes).

## Setup and Running

**`dotnet run` says the project targets multiple frameworks.** Add `-f net10.0` (or `-f net8.0`): `dotnet run --project src/Prima.Training -f net10.0 -- --help`.

**My options are ignored or treated as arguments.** With `dotnet run`, put the tool's arguments after `--`.

**"No *.txt files found".** Prima only reads files directly inside `<input-dir>`, not subfolders. For the samples, point at a collection folder such as `"sample/Text/Mark Twain"`, not `sample/Text`. If the folder has `.jsonl` files, add `--jsonl`.

**"Model metadata not found".** Every model is two files, `name.bin` and `name.json`. Copy both together.

**`--embedding … must be divisible by --heads`.** Pick compatible values, e.g. `--embedding=128 --heads=4` or `--embedding=256 --heads=8`.

**Intel Mac.** Not supported; TorchSharp no longer ships Intel macOS binaries. See [COMPATIBILITY.md](COMPATIBILITY.md#macos-on-intel).

## GPU Not Detected

- Run `--device-info` to see what Prima found and why it chose the CPU.
- **On a Mac, this is expected.** GPU acceleration is not yet supported on macOS; Prima runs on the CPU. See [COMPATIBILITY.md](COMPATIBILITY.md#macos-on-apple-silicon-metal).
- **AMD, Intel or Qualcomm GPUs** are not used. Only NVIDIA CUDA on x64 Linux/Windows is supported.
- **NVIDIA on Linux/Windows:**
  - Verify the NVIDIA driver is installed and recent (R570+), and that `nvidia-smi` runs.
  - On Windows, make sure the `TorchSharp-cuda-windows` package restored; on Linux, `TorchSharp-cuda-linux`. These are chosen by the OS that **builds** the project, so build on the target OS.
  - Check that the GPU has at least 512 MB of memory (`MinimumGpuMemoryMb`), or Auto falls back to the CPU.
  - Check that `FORCE_CPU` is not set, and that the desktop **Always use the CPU** setting is off.
  - Try `--device=gpu` to force the GPU; it reports the exact reason if it can't (exit code 4).

More background: [GPUs and Hardware Safety](GPU_DETECTION.md).

## Out of Memory

On the GPU or the CPU:

- Reduce the batch size: `--batch=16` or smaller.
- Reduce the context size: `--context=64`.
- Reduce the model size: fewer `--layers`, a smaller `--embedding`.
- Close other applications using GPU memory.
- As a fallback, use `--device=cpu`.

If the pre-flight check refuses to start ("Estimated VRAM usage … exceeds 95%"), the same fixes apply; `--allow-memory-overflow` skips the check if you know the estimate is pessimistic.

## Training Is Slow

- Check whether the GPU is being used: `--device-info` (CLI) or the sidebar device status (desktop).
- Reduce `--context`; attention cost grows with the square of the context length.
- Use a smaller model for experiments (for example `--layers=2 --embedding=64 --context=64`).
- Remember the default sliding window creates roughly one training sequence **per token** of text, so 1 MB of text is about a million sequences per epoch. Try fewer epochs or less data first. See [Why Training Is Slow](TRAINING.md#why-training-is-slow).
- On a GPU, larger batches are faster per epoch, as long as they fit in memory.

## High Loss After Training

- Use more training data.
- Train for more epochs (watch that the loss is still going down).
- Increase the model size (layers, embedding dimension).
- A random model starts near ln(vocabulary size), about 5.6 for the byte tokenizer; anything well below that means it is learning.

## Repetitive or Garbled Output

- **Repetitive:** lower the temperature (try 0.7–0.9), train on more diverse data, or increase the context size. In the desktop app, also try **Advanced sampling → Repetition penalty** 1.1–1.3.
- **Random-looking:** lower the temperature, or train longer. A one-epoch tiny model produces word-like fragments; that is normal.

## Training Slows Down, Pauses or Stops for Safety

The safety governor prints what it does in the run log (`! Throttling: GPU 86°C ≥ throttle limit 80°C`, `! Paused: ...`, `✓ Resumed after 40s: ...`, `✗ Stopping for safety: ...`).

- **Throttling or pauses** mean the device is hot. Improve airflow, lower `--batch`, or use `--eco-mode` / `--safety-mode=conservative` to act earlier. `--safety-mode=performance` raises the limits for well-cooled hardware.
- **A safety stop (exit code 75)** saves a checkpoint (`<output>-checkpoints/...-safety-stop/`, path printed) and the partial model. Once the machine has cooled, continue with `Prima.FineTuning <checkpoint>/model.bin <data> <output>`.
- **"setting the GPU power limit needs administrator rights"** — `--power-limit-watts` and eco mode's power cap use `nvidia-smi -pl`, which needs root/administrator. Training continues on the temperature limits alone.
- **"Telemetry none" in the Safety block** — no sensor was readable (common in containers and on some Windows desktops), so temperature limits cannot trigger. Checkpoints, cool-downs and generation limits still work. Run `--device-info` to see each provider.
- **On a Mac** there is no temperature reading without root; Prima uses macOS thermal pressure (`fair` warns, `serious` throttles, `critical` pauses).
- **Each epoch waits before the next** — that is the epoch cool-down (30 s balanced); it ends early when the device is cool, but runs in full when there is no telemetry. Set `--epoch-cooldown-seconds=0` to skip it.
- **To rehearse** these without heating anything, set `PRIMA_FAKE_TELEMETRY` (see [Trying It Without Overheating Anything](GPU_DETECTION.md#trying-it-without-overheating-anything)).

## Desktop App

**"No GPU detected"** — same causes as [GPU Not Detected](#gpu-not-detected). Use **Settings → Compute device → Run test** after fixing drivers.

**Thermal warnings appear** — ensure good ventilation and see [Training Slows Down, Pauses or Stops for Safety](#training-slows-down-pauses-or-stops-for-safety). Training pauses automatically at the critical temperature and resumes when the device cools.

**Training ignores some files** — desktop training reads the top-level `.txt` files of the chosen folder. `.md` files, `.jsonl` files and single-file datasets in the Data Library are not used for training yet; use the CLI with `--jsonl` for JSONL data.

**Word or BPE tokenizer fails** — these need vocabulary files (BPE also needs a merges file, which the desktop app can't supply yet). Use the Byte tokenizer, or train from the CLI with `--vocab` / `--merges`.

More in the [desktop app guide](src/Prima.Desktop/README.md).

## Performance Tips

1. **Use a GPU where possible.** Prima detects CUDA automatically; verify with `--device-info`.
2. **Force the CPU** with `--device=cpu` if the GPU misbehaves, or for quick tests.
3. **Batch size:** larger batches train faster but use more memory.
4. **Context size:** smaller context uses less memory and trains faster.
5. **Learning rate:** start with 0.001 for training and 0.0001 for fine-tuning; reduce it if the loss jumps around.
6. **Gradient accumulation** (larger effective batches on limited memory) is not available yet; it is on the [Roadmap](ROADMAP.md#phase-4-optimization-and-stability).

---

**Next:** [Command-Line Reference](CLI.md) · **See also:** [GPUs and Hardware Safety](GPU_DETECTION.md) · [Platform Compatibility](COMPATIBILITY.md)
