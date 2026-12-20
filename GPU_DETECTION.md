# GPUs and Hardware Safety

**What this covers:** how Prima picks between the GPU and the CPU, how to get NVIDIA CUDA working, how GPU monitoring works, and exactly which hardware-safety protections are active today.
**Who it's for:** anyone training on a GPU, or wondering why Prima is running on the CPU.

## Contents

- [In Short](#in-short)
- [Choosing a Device](#choosing-a-device)
- [Checking What Prima Detected](#checking-what-prima-detected)
- [Getting NVIDIA CUDA Working](#getting-nvidia-cuda-working)
- [GPU Monitoring](#gpu-monitoring)
- [Hardware Safety](#hardware-safety)
  - [Safety Modes](#safety-modes)
  - [What Is Enforced Today](#what-is-enforced-today)
  - [Not Yet Enforced](#not-yet-enforced)
- [Design Notes](#design-notes)

## In Short

- **GPU acceleration means NVIDIA CUDA on x64 Linux or x64 Windows.** Everything else runs on the CPU.
- **macOS always runs on the CPU today.** Apple silicon's Metal (MPS) backend is verified to work with Prima's model, but `DeviceManager` does not use it yet. See [COMPATIBILITY.md](COMPATIBILITY.md#macos-on-apple-silicon-metal).
- **AMD, Intel and Qualcomm GPUs are not used for training or native inference.** See the [compatibility matrix](COMPATIBILITY.md#training-and-native-inference-matrix).
- With the default `--device=auto`, Prima uses a working CUDA GPU when it finds one and quietly falls back to the CPU when it doesn't, so a missing GPU never stops a run.

## Choosing a Device

| Where | Setting | Values |
|---|---|---|
| CLIs | `--device=<type>` | `auto` (default): GPU if usable, else CPU · `gpu` (alias `cuda`): require a GPU, fail with exit code 4 if there isn't one · `cpu`: always use the CPU |
| Desktop app | **Settings → Compute device → Preferred device**, or **Training → Device and safety → Device** | Auto · GPU · CPU. **Always use the CPU** ignores the GPU entirely. |
| .NET API | `ModelConfiguration.DevicePreference` | `DeviceManager.DevicePreference.Auto` / `Cuda` / `Cpu` |
| Environment | `FORCE_CPU=1` (or `true`) | Forces the CPU regardless of the other settings |

How `auto` decides (`src/Prima.Core/DeviceManager.cs`):

1. If `FORCE_CPU` is set, or the preference is `cpu`, use the CPU.
2. If TorchSharp reports no CUDA device, use the CPU (or fail, if `gpu` was requested).
3. If the GPU has less memory than `MinimumGpuMemoryMb` (default **512 MB**; desktop: **Minimum free GPU memory**), use the CPU (or fail, if `gpu` was requested). Memory is read with `nvidia-smi`.
4. Create a test tensor on the GPU. If that works, use GPU 0; otherwise fall back to the CPU.

The device is chosen once per process; multi-GPU training is not supported.

## Checking What Prima Detected

Every CLI accepts `--device-info`, which prints the hardware report and exits:

```bash
dotnet run --project src/Prima.Training -f net10.0 -- --device-info
```

On a Mac it looks like this:

```text
Hardware
  Device        CPU  (no supported GPU found)
  GPU           none detected
  GPU backend   none (GPU acceleration is not yet supported on macOS)
  System        macOS · .NET 10.0.14 · TorchSharp 0.107.0

✓ Training would run on: CPU
```

On a working NVIDIA system, **Device** shows `CUDA GPU (Device 0 of N, … MB)` and a **GPU status** line shows temperature, power, utilization and memory. Add `--device=gpu` to make the check fail loudly (exit code 4) if the GPU can't be used.

In the desktop app, the sidebar footer always shows the active device; click it to open the device monitor. **Settings → Compute device → Run test** re-runs detection.

## Getting NVIDIA CUDA Working

1. **Hardware and OS:** an NVIDIA GPU on **x64** Linux or Windows.
2. **Driver:** a recent NVIDIA driver (R570 or later for CUDA 12.8; see [COMPATIBILITY.md](COMPATIBILITY.md#linux-x64-and-windows-x64-nvidia)). You do not need to install the CUDA toolkit separately; the CUDA runtime comes with the TorchSharp package.
3. **Build on the target OS.** `src/Prima.Core/Prima.Core.csproj` picks `TorchSharp-cuda-windows` when built on Windows, `TorchSharp-cuda-linux` when built on Linux, and `TorchSharp-cpu` on macOS. The choice depends on the OS **doing the build**, so build on the machine (or OS) you will run on.
4. **`nvidia-smi` on the `PATH`.** It is used for the memory check and for temperature monitoring. It ships with the driver.
5. Run `--device-info`. If it still says CPU, see [Troubleshooting → GPU not detected](TROUBLESHOOTING.md#gpu-not-detected).

> [!NOTE]
> The CUDA packages are large (several GB once restored). The first `dotnet build` on Linux or Windows takes a while.

## GPU Monitoring

`src/Prima.Core/GpuMonitor.cs` polls `nvidia-smi` for temperature, power draw, utilization and memory use. It is used by:

- the CLIs: the **Hardware** block at startup, and a live `GPU 72°C` readout on the training progress line, colored green, yellow (warning threshold) or red (throttle threshold);
- the desktop app: the sidebar device status and the device monitor flyout.

Monitoring is **NVIDIA-only**. It reports "unavailable" on macOS, on machines without `nvidia-smi`, and on AMD/Intel GPUs. When it is unavailable, the temperature-based features below do nothing.

## Hardware Safety

### Safety Modes

A safety mode is a named profile of thermal limits and related settings. Choose one with `--safety-mode=<mode>` (default `balanced`) or in **Settings → Hardware safety → Default safety mode**. Individual values can be overridden (for example `--gpu-throttle-temp=78`).

| Setting | Conservative | Balanced (default) | Performance | Unrestricted |
|---|---|---|---|---|
| Warning temperature | 70 °C | 75 °C | 80 °C | — |
| Throttle temperature | 75 °C | 80 °C | 85 °C | — |
| Critical (pause) temperature | 80 °C | 85 °C | 88 °C | — |
| Shutdown temperature | 85 °C | 90 °C | 92 °C | — |
| Cool-down target | 65 °C | 70 °C | 75 °C | — |
| Throttle delay | 150 ms | 100 ms | 50 ms | 0 |
| Epoch cool-down | 60 s | 30 s | 10 s | 0 |
| Checkpoint interval | 10 min | 15 min | 30 min | off |
| Maximum batch size | 64 | 128 | 256 | unlimited |
| Inference rate limit | 50 tok/s | 100 tok/s | unlimited | unlimited |
| Generation timeout | 180 s | 300 s | 600 s | none |
| Intended for | Consumer GPUs, laptops | Most desktops | Well-cooled or datacenter GPUs | Requires `--i-accept-the-risk` |

`--eco-mode` lowers every temperature limit by 10 °C (with floors of 50/55/60/65 °C).

### What Is Enforced Today

**Command line** (`Prima.Training`, `Prima.FineTuning`):

- **Unrestricted needs consent.** `--safety-mode=unrestricted` without `--i-accept-the-risk` stops before doing anything, with exit code **5**.
- **Pre-flight checks** run when training on a GPU with monitoring available:

  | Check | Result |
  |---|---|
  | `--batch` larger than the mode's maximum batch size | Refused (exit **5**) unless `--allow-memory-overflow` |
  | `--context` above 512 | Warning |
  | `--context` above 1024 | Refused (exit **5**) unless `--allow-large-context` |
  | Estimated GPU memory use above 95% | Refused (exit **5**) unless `--allow-memory-overflow` |
  | Estimated GPU memory use above 80% | Warning |

- **Live temperature** on the progress line, colored against the warning and throttle limits.
- **Ctrl-C** stops after the current batch and saves the partial model (exit code **130**). A second Ctrl-C exits immediately without saving.

**Desktop app:**

- **Pauses training** when the GPU reaches the critical temperature, shows a banner, and **resumes** once it is back to normal.
- Shows a warning banner when the GPU is at the warning or throttle level.
- **Pause**, **Resume** and **Stop** buttons are always available while training.

### Not Yet Enforced

> [!WARNING]
> The following options are **accepted and stored** (in the run's `.json` metadata) but are **not acted on yet** by the CLIs, the desktop app, or `LanguageModel.Train` / `Generate`. Do not rely on them to protect hardware; keep an eye on temperatures yourself during long runs.

| Option | Intended behavior |
|---|---|
| Throttle delay (`--throttle-delay-ms`) | Insert a growing delay between batches above the throttle temperature |
| Critical pause | Pause CLI training until the GPU cools to the cool-down target |
| Shutdown temperature | Save a checkpoint and stop |
| `--epoch-cooldown-seconds` | Rest between epochs |
| `--checkpoint-interval-minutes`, `--checkpoint-dir`; desktop checkpoint settings | Periodic and thermal-event checkpoints, and resume |
| `--thermal-log`; desktop **Log thermal events** | Write a thermal event log |
| `--power-limit-watts`, eco mode's power target | Cap GPU power draw |
| `--no-gc-between-epochs` | Skip garbage collection between epochs |
| `--max-tokens-per-second`, `--generation-timeout`, `--thermal-check-interval` (Inference) | Rate-limit, time out and temperature-check generation |

The building blocks exist and are covered by automated tests: `ThermalThrottleController`, `TrainingSafetyManager`, `InferenceSafetyManager`, `TrainingCheckpoint` and `ThermalLogger` in `src/Prima.Core`. Wiring them into the training and generation loops is tracked on the [Roadmap](ROADMAP.md).

## Design Notes

The original pre-implementation plan for GPU detection and CPU fallback (backend options, package strategy, CI/CD and Docker notes) is in [docs/design/GPU_DETECTION_PLAN.md](docs/design/GPU_DETECTION_PLAN.md). It describes intended behavior, not the shipped code. The current list of Prima-side changes needed for more GPU vendors is in [COMPATIBILITY.md → What Prima Needs to Change](COMPATIBILITY.md#what-prima-needs-to-change).

---

**Next:** [Platform Compatibility](COMPATIBILITY.md) · **See also:** [Command-Line Reference](CLI.md#safety-options) · [Troubleshooting](TROUBLESHOOTING.md)
