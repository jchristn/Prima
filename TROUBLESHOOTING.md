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
- [Training Slows Down, Pauses or Stops for Safety](#training-slows-down-pauses-or-stops-for-safety)
- [Desktop App](#desktop-app)
- [Performance Tips](#performance-tips)

## Reading an Error

CLI errors go to stderr as `error: …` followed by `hint: …`, and the exit code tells you the category:

| Exit code | Category | First thing to check |
|---|---|---|
| `2` | Usage | The `hint:` line usually has the corrected option ("Did you mean …?"). Run the tool with `--help`. |
| `3` | Input not found | The path, and that `name.json` sits next to `name.bin`. Data folders need `*.txt` files directly inside them (or `*.jsonl` with `--jsonl`). |
| `4` | Device unavailable | You asked for `--device=gpu`, `cuda` or `mps` and that device isn't usable; the `hint:` line names the right choice for this machine. See [GPU Not Detected](#gpu-not-detected), or use `--device=auto`. |
| `5` | Safety check | Lower `--batch` / `--context`, or pass the `--allow-*` override named in the message. |
| `75` | Safety stop | The device reached the shutdown temperature (or stayed too hot while paused). See [Training Slows Down, Pauses or Stops for Safety](#training-slows-down-pauses-or-stops-for-safety). |
| `130` | Cancelled | You pressed Ctrl-C; the partial model was saved (a second Ctrl-C exits without saving). |
| `1` | Run failed | Rerun with `PRIMA_DEBUG=1` for the full stack trace. |

The full table is in the [Command-Line Reference](CLI.md#output-errors-and-exit-codes).

## Setup and Running

**`dotnet run` says the project targets multiple frameworks.** Add `-f net10.0` (or `-f net8.0`): `dotnet run --project src/Prima.Training -f net10.0 -- --help`.

**My options are ignored or treated as arguments.** With `dotnet run`, put the tool's arguments after `--`.

**"No *.txt files found".** Prima only reads files directly inside `<input-dir>`, not subfolders. For the samples, point at a collection folder such as `"sample/Text/Mark Twain"`, not `sample/Text`. If the folder has `.jsonl` files, add `--jsonl`.

**"Model metadata not found".** Every model is two files, `name.bin` and `name.json`. Copy both together.

**`--embedding … must be divisible by --heads`.** Pick compatible values, e.g. `--embedding=128 --heads=4` or `--embedding=256 --heads=8`.

**Intel Mac.** Not supported; TorchSharp no longer ships Intel macOS binaries. See [COMPATIBILITY.md](COMPATIBILITY.md#macos-on-intel).

**Windows on ARM (Snapdragon X and similar).** Prima builds natively for ARM64 and trains on the ARM64 CPU; there is no GPU training on these machines. Building on the device with an ARM64 .NET SDK selects the right package automatically, or publish from another machine with `-r win-arm64`. This build has not yet been run on Windows ARM64 hardware, so please report problems. See [COMPATIBILITY.md](COMPATIBILITY.md#windows-on-arm64-snapdragon-x-and-similar).

**Linux on ARM64 (Graviton, Grace, Ampere, Raspberry Pi 5 and similar).** Prima builds natively for ARM64 and trains on the ARM64 CPU; there is no GPU training there yet. The first build for `linux-arm64` downloads PyTorch's official CPU wheel (a few hundred MB unpacked) into `third_party/libtorch-cpu/`, so it takes longer and needs internet access; later builds reuse it. libtorch from the wheel needs glibc 2.28 or later. This platform has been verified in Docker on an Apple silicon Mac but not yet on physical ARM hardware, so please report problems. See [COMPATIBILITY.md](COMPATIBILITY.md#linux-on-arm64).

**Build error `PRIMA002` ("Checksum mismatch").** The Linux ARM64 libtorch wheel downloaded on the first `linux-arm64` build did not match its pinned SHA-256 (usually an interrupted download, or a proxy that altered it). The bad download is deleted automatically, so build again. If a later build fails to load libtorch, delete `third_party/libtorch-cpu/` and build again to start from a fresh download.

**Build warning `PRIMA001` ("ships no native backend").** You are building for a platform TorchSharp has no native libraries for (for example an Intel Mac or 32-bit). The build succeeds but cannot train or run models. Supported targets are `win-x64`, `linux-x64`, `osx-arm64`, `win-arm64` and `linux-arm64`; see [Package selection by target platform](COMPATIBILITY.md#package-selection-by-target-platform).

## GPU Not Detected

- Run `--device-info` to see what Prima found and why it chose the CPU.
- **Apple silicon Macs use the GPU (Metal) automatically.** `--device-info` should show `Apple GPU (Metal)`. If it shows the CPU, check that `FORCE_CPU` is not set and try `--device=mps` for the exact reason. Intel Macs are not supported at all. See [Apple Metal on Apple Silicon](GPU_DETECTION.md#apple-metal-on-apple-silicon).
- **`--device=cuda` on a Mac** fails with exit code 4; use `--device=mps`, `--device=gpu` (any GPU) or `--device=auto`.
- **AMD, Intel or Qualcomm GPUs** are not used. Only NVIDIA CUDA on x64 Linux/Windows and Apple Metal on Apple silicon are supported.
- **NVIDIA on Linux/Windows:**
  - Verify the NVIDIA driver is installed and recent (R570+), and that `nvidia-smi` runs.
  - On Windows, make sure the `libtorch-cuda-12.8-win-x64` package restored; on Linux, `libtorch-cuda-12.8-linux-x64`. These are chosen for the target platform: the build machine's own unless you publish with `-r <rid>`. If you build on one OS and run on another, publish with `-r win-x64` or `-r linux-x64` (see [Package selection](COMPATIBILITY.md#package-selection-by-target-platform)).
  - Check that the GPU has at least 512 MB of memory (`MinimumGpuMemoryMb`), or Auto falls back to the CPU.
  - Check that `FORCE_CPU` is not set (it overrides every device setting).
  - Try `--device=cuda` to force the NVIDIA GPU; it reports the exact reason if it can't (exit code 4).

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
- **On a Mac** (CPU or Apple Metal) there is no temperature reading without root; Prima uses macOS thermal pressure (`fair` warns, `serious` throttles, `critical` pauses).
- **Each epoch waits before the next** — that is the epoch cool-down (30 s balanced); it ends early when the device is cool, but runs in full when there is no telemetry. Set `--epoch-cooldown-seconds=0` to skip it.
- **To rehearse** these without heating anything, set `PRIMA_FAKE_TELEMETRY` (see [Trying It Without Overheating Anything](GPU_DETECTION.md#trying-it-without-overheating-anything)).

## Desktop App

**"No GPU detected"** — same causes as [GPU Not Detected](#gpu-not-detected). The device is chosen once per app session, so restart the app after fixing drivers, then check with **Settings → Compute device → Run test**. On the Training screen, make sure **Device** is not set to CPU.

**Thermal warnings appear** — ensure good ventilation and see [Training Slows Down, Pauses or Stops for Safety](#training-slows-down-pauses-or-stops-for-safety). Training pauses automatically at the critical temperature and resumes when the device cools.

**Training ignores some files** — desktop training reads the `.txt`, `.md`, `.text` and `.jsonl` files directly inside the chosen folder (or a single file of those types). Files in subfolders and other file types are skipped.

**Word or BPE tokenizer from the CLI fails** — the desktop app learns the character, word or BPE vocabulary from your training data, but `Prima.Training` does not yet: with `--tokenizer=word` pass `--vocab`, and with `--tokenizer=bpe` pass both `--vocab` and `--merges`. Or use the default byte tokenizer, which needs no files.

More in the [desktop app guide](src/Prima.Desktop/README.md).

## Performance Tips

1. **Use a GPU where possible.** Prima detects NVIDIA CUDA and Apple Metal automatically; verify with `--device-info`.
2. **Force the CPU** with `--device=cpu` if the GPU misbehaves, or for quick tests.
3. **Batch size:** larger batches train faster but use more memory.
4. **Context size:** smaller context uses less memory and trains faster.
5. **Learning rate:** start with 0.001 for training and 0.0001 for fine-tuning; reduce it if the loss jumps around.
6. **Gradient accumulation** (larger effective batches on limited memory) is not available yet; it is on the [Roadmap](ROADMAP.md#phase-4-optimization-and-stability).

---

**Next:** [Command-Line Reference](CLI.md) · **See also:** [GPUs and Hardware Safety](GPU_DETECTION.md) · [Platform Compatibility](COMPATIBILITY.md)
