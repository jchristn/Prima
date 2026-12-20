# GPUs and Hardware Safety

**What this covers:** how Prima picks between the GPU and the CPU, how to get NVIDIA CUDA working, how hardware telemetry works on each platform, and exactly what the hardware-safety governor does.
**Who it's for:** anyone training on a GPU, or wondering why Prima is running on the CPU.

## Contents

- [In Short](#in-short)
- [Choosing a Device](#choosing-a-device)
- [Checking What Prima Detected](#checking-what-prima-detected)
- [Getting NVIDIA CUDA Working](#getting-nvidia-cuda-working)
- [Hardware Telemetry](#hardware-telemetry)
- [Hardware Safety](#hardware-safety)
  - [Safety Modes](#safety-modes)
  - [How the Safety Governor Works](#how-the-safety-governor-works)
  - [What Is Enforced](#what-is-enforced)
  - [What Cannot Be Enforced](#what-cannot-be-enforced)
  - [Trying It Without Overheating Anything](#trying-it-without-overheating-anything)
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

Telemetry
  nvidia-smi            not available
  amd-smi               not available
  macOS thermal state   available  · SoC thermal pressure nominal [macOS thermal state]

✓ Training would run on: CPU
```

The **Telemetry** block lists every sensor source Prima knows about and what each reads right now (see [Hardware Telemetry](#hardware-telemetry)). On a working NVIDIA system, **Device** shows `CUDA GPU (Device 0 of N, … MB)` and a **GPU status** line shows temperature, power, utilization and memory. Add `--device=gpu` to make the check fail loudly (exit code 4) if the GPU can't be used.

In the desktop app, the sidebar footer always shows the active device; click it to open the device monitor. **Settings → Compute device → Run test** re-runs detection.

## Getting NVIDIA CUDA Working

1. **Hardware and OS:** an NVIDIA GPU on **x64** Linux or Windows.
2. **Driver:** a recent NVIDIA driver (R570 or later for CUDA 12.8; see [COMPATIBILITY.md](COMPATIBILITY.md#linux-x64-and-windows-x64-nvidia)). You do not need to install the CUDA toolkit separately; the CUDA runtime comes with the TorchSharp package.
3. **Build on the target OS.** `src/Prima.Core/Prima.Core.csproj` picks `TorchSharp-cuda-windows` when built on Windows, `TorchSharp-cuda-linux` when built on Linux, and `TorchSharp-cpu` on macOS. The choice depends on the OS **doing the build**, so build on the machine (or OS) you will run on.
4. **`nvidia-smi` on the `PATH`.** It is used for the memory check and for temperature monitoring. It ships with the driver.
5. Run `--device-info`. If it still says CPU, see [Troubleshooting → GPU not detected](TROUBLESHOOTING.md#gpu-not-detected).

> [!NOTE]
> The CUDA packages are large (several GB once restored). The first `dotnet build` on Linux or Windows takes a while.

## Hardware Telemetry

Safety decisions are made from a vendor-neutral reading (`HardwareTelemetrySnapshot`: device kind, temperature, power, utilization, memory and OS thermal-pressure level, each optional). Readings come from an `IHardwareTelemetryProvider` in `src/Prima.Core`; none of them needs root or administrator rights.

| Provider | Used for | Reads | Notes |
|---|---|---|---|
| `NvidiaTelemetryProvider` | GPU runs | Temperature, power, utilization, memory | `nvidia-smi` (wraps `GpuMonitor`, unchanged behavior). Also sets power limits with `nvidia-smi -pl` |
| `AmdTelemetryProvider` | GPU runs | Temperature, power, utilization, memory | `amd-smi`, else `rocm-smi`, if installed. Prima cannot train on AMD GPUs yet, so this matters only once it can |
| `MacOsTelemetryProvider` | CPU runs on macOS | Thermal pressure (nominal, fair, serious, critical) | `NSProcessInfo.thermalState`, falling back to `pmset -g therm`. macOS does not expose die temperatures without `sudo powermetrics`, so there is **no temperature** on a Mac |
| `LinuxThermalTelemetryProvider` | CPU runs on Linux | CPU temperature (hottest sensor) | `/sys/class/hwmon` (coretemp, k10temp, zenpower, cpu_thermal, ...), then `/sys/class/thermal/thermal_zone*` |
| `WindowsThermalTelemetryProvider` | CPU runs on Windows | CPU/system temperature | "Thermal Zone Information" performance counters via `typeperf`. Many desktops expose no thermal zones, and the counter names are English-only |
| `NullTelemetryProvider` | Anything else | Nothing | Thermal limits cannot trigger; everything that does not need a reading still works |

`HardwareTelemetry.CreateDefault` combines them: a GPU run reads the GPU (NVIDIA, then AMD) and borrows thermal pressure from the system provider; a CPU run reads only the CPU/system sensors (a GPU's temperature says nothing about a CPU run). `--device-info` shows what each provider reads on your machine.

Where readings are shown:

- the CLIs: the **Safety** block at startup (telemetry source, current reading and the limits that apply), and a live `GPU 72°C`, `CPU 64°C` or `SoC fair` readout on the training progress line, green, yellow (warning) or red (throttling or worse);
- the desktop app: the sidebar device status and the device monitor flyout (these still read NVIDIA GPUs only).

## Hardware Safety

### Safety Modes

A safety mode is a named profile of thermal limits and related settings. Choose one with `--safety-mode=<mode>` (default `balanced`). Individual values can be overridden (for example `--gpu-throttle-temp=78`). The desktop app's training currently always uses the **balanced** profile; its **Settings → Hardware safety** values are not passed to training yet.

| Setting | Conservative | Balanced (default) | Performance | Unrestricted |
|---|---|---|---|---|
| Warning temperature | 70 °C | 75 °C | 80 °C | — |
| Throttle temperature | 75 °C | 80 °C | 85 °C | — |
| Critical (pause) temperature | 80 °C | 85 °C | 88 °C | — |
| Shutdown temperature | 85 °C | 90 °C | 92 °C | — |
| Cool-down target (pause ends) | 65 °C | 70 °C | 75 °C | — |
| Throttle delay | 150 ms | 100 ms | 50 ms | 0 |
| Epoch cool-down (maximum) | 60 s | 30 s | 10 s | 0 |
| Checkpoint interval | 10 min | 15 min | 30 min | off |
| Maximum batch size | 64 | 128 | 256 | unlimited |
| Intended for | Consumer GPUs, laptops | Most desktops | Well-cooled or datacenter GPUs | Requires `--i-accept-the-risk` |

- The temperatures are GPU temperatures. **CPU sensors use every limit plus 10 °C** (`SafetySettings.CpuTemperatureOffset`), because CPUs are built to run hotter (most throttle themselves near 100 °C). Balanced on a CPU: warn 85, throttle 90, pause 95 (resume at 80), stop 100 °C.
- `--eco-mode` lowers every temperature limit by 10 °C (with floors of 50/55/60/65 °C) and, on NVIDIA, caps power at 70% of the GPU's default limit.
- Inference uses `--max-tokens-per-second` (default unlimited) and `--generation-timeout` (default 300 s); the per-mode inference values in `SafetySettings` are overridden by these.

### How the Safety Governor Works

One component, `SafetyGovernor` (`src/Prima.Core/SafetyGovernor.cs`), protects training, fine-tuning and generation alike. `LanguageModel.Train` (both the text and JSONL overloads, which fine-tuning also uses) asks it before every batch, and `Generate`, `GenerateStreaming` and `GenerateWithCallback` ask it before every token. If no governor is set, `LanguageModel` creates one from the model's `ModelConfiguration`.

- **Sampling is cheap.** Training reads telemetry at most every 2 seconds; generation every `--thermal-check-interval` tokens. Between readings the governor reuses the last decision.
- **One policy.** `SafetyPolicy` maps a reading to an action, using temperature when there is one and OS thermal pressure otherwise (the more severe wins when both exist):

  | Reading | Action |
  |---|---|
  | Below the warning limit, or pressure nominal | Continue |
  | Warning limit, or pressure fair | Continue, with a one-time warning |
  | Throttle limit, or pressure serious | Delay every step by the throttle delay (×2 at +5 °C, ×3 at +10 °C; ×2 for serious pressure). Ends 3 °C below the throttle limit |
  | Critical limit, or pressure critical | Pause, re-reading every 5 s, until at or below the cool-down target (or pressure fair). After 10 minutes paused (`SafetySettings.MaxPauseMinutes`) it stops instead |
  | Shutdown limit | Save a checkpoint and stop |

- **Events.** Every action raises `SafetyGovernor.SafetyEvent` (`Throttling: GPU 86°C ≥ throttle limit 80°C (+100 ms per batch)`, `Paused: ...`, `Resumed after 40s: GPU 69°C`, `Checkpoint saved ...`, `Stopping for safety: ...`). The CLIs print them in the run log; the desktop app shows them in the training log and banner.

### What Is Enforced

**Training and fine-tuning** (CLIs, desktop app and `LanguageModel.Train`):

| Setting | What happens |
|---|---|
| Warning temperature | One-time warning event |
| Throttle temperature, `--throttle-delay-ms` | Delay before every batch while throttling, with hysteresis |
| Critical temperature | Pause until cooled to the cool-down target, then resume automatically |
| Shutdown temperature | Checkpoint, then stop. The CLIs also save the partial model and exit with code **75**; `LanguageModel.SafetyStopReason` says why |
| `--checkpoint-interval-minutes`, `--checkpoint-dir` | A checkpoint every N minutes in `<dir>/<model>-epoch<E>-step<S>-periodic/`, keeping the three newest. The CLI default directory is `<output>-checkpoints`; the desktop app uses the same. Each checkpoint holds `model.bin` + `model.json` (loadable by `Prima.Inference` and `Prima.FineTuning`), `optimizer.pt`, `rng_cpu.pt` and `checkpoint.json` (epoch, step, temperatures, throttle counts) |
| `--epoch-cooldown-seconds` | Between epochs (not after the last), wait up to N seconds, ending as soon as a reading is at or below the cool-down target (or pressure is fair or better). With no telemetry at all the full time is waited |
| `--no-gc-between-epochs` | Garbage collection runs between epochs unless given |
| `--thermal-log` | Appends a start line, readings (at most one a minute), every event, per-epoch lines and a final summary |
| `--power-limit-watts`, `--eco-mode` power cap | Applied with `nvidia-smi -pl` at the first batch and restored when the run ends. Without administrator rights (or on a non-NVIDIA device) a warning explains why and training continues on temperature limits alone |
| `--disable-thermal-protection`, `unrestricted` mode | No telemetry is read and no thermal action is taken; periodic checkpoints still run |

**Generation** (`Prima.Inference`, desktop inference, `LanguageModel.Generate*`):

| Setting | What happens |
|---|---|
| `--max-tokens-per-second` | Tokens are paced so the n-th token is not produced before n / limit seconds |
| `--generation-timeout` | Generation stops at the timeout; the text so far is returned and `LanguageModel.LastGenerationStopReason` says why |
| `--thermal-check-interval` | Reads telemetry every N tokens and throttles, pauses or stops with the same policy as training. A thermal stop exits with code **75** in `Prima.Inference` |

The desktop app's inference uses the same governor with the limits saved in the model's metadata (by default: no rate cap, 300 s timeout, a check every 100 tokens); its **Generation limits** controls are not passed through yet.

**Before the run** (CLIs):

- **Unrestricted needs consent.** `--safety-mode=unrestricted` without `--i-accept-the-risk` stops before doing anything, with exit code **5**.
- **Pre-flight checks** run when training on an NVIDIA GPU with monitoring available:

  | Check | Result |
  |---|---|
  | `--batch` larger than the mode's maximum batch size | Refused (exit **5**) unless `--allow-memory-overflow` |
  | `--context` above 512 | Warning |
  | `--context` above 1024 | Refused (exit **5**) unless `--allow-large-context` |
  | Estimated GPU memory use above 95% | Refused (exit **5**) unless `--allow-memory-overflow` |
  | Estimated GPU memory use above 80% | Warning |

- **Ctrl-C** stops after the current batch (or wakes a pause) and saves the partial model (exit code **130**). A second Ctrl-C exits immediately without saving.

**Desktop app:** training and fine-tuning run under the same governor. When it pauses at the critical temperature the app shows the **Training PAUSED** banner and a dialog, and clears them when the governor resumes. Throttling and safety stops appear in the banner and the training log; a safety stop ends the run as failed with the reason, after saving the partial model and a checkpoint. **Pause**, **Resume** and **Stop** remain available.

### What Cannot Be Enforced

- **Temperatures on macOS.** Without root, macOS only reports thermal pressure, so on a Mac the temperature limits are replaced by the pressure levels above. The macOS provider works on Intel and Apple silicon.
- **Power limits without administrator rights, or off NVIDIA.** `nvidia-smi -pl` needs root/administrator; AMD, Apple and CPU power caps have no unprivileged interface. Prima warns and relies on temperature limits.
- **Machines with no readable sensor** (for example a Windows desktop without ACPI thermal zones, or a container without `/sys/class/hwmon`). Thermal limits cannot trigger; checkpoints, the epoch cool-down (full length), rate limits and timeouts still apply. The **Safety** block says `Telemetry none`.
- **Resuming from a checkpoint** continues from the saved weights (fine-tune from the checkpoint's `model.bin`), but restoring the optimizer state and the exact batch position is not implemented yet.
- **Sync frequency** (`SafetySettings.SyncFrequency`) has no effect: each batch already synchronizes when its loss is read.

### Trying It Without Overheating Anything

Set `PRIMA_FAKE_TELEMETRY` to replace real readings with a script (comma-separated temperatures, pressure levels `nominal|fair|serious|critical`, or `none`, each optionally repeated with `xN`; one entry per reading, the last repeats). For example, on a CPU run (limits +10 °C):

```bash
PRIMA_FAKE_TELEMETRY="70x3,92x4,96x2,78,101" Prima.Training Demo ./data ./models/demo.bin --epochs=3 --device=cpu --thermal-log=./thermal.log
```

```text
  ! 11:41:37 Throttling: CPU 92°C ≥ throttle limit 90°C (+100 ms per batch)
  ! 11:41:46 Paused: CPU 96°C ≥ pause limit 95°C
  ✓ 11:41:56 Resumed after 10s: CPU 78°C
  ✗ 11:41:58 Stopping for safety: CPU 101°C ≥ shutdown limit 100°C
  ✓ 11:41:58 Checkpoint saved (safety stop): ./models/demo-checkpoints/Demo-epoch1-step789-safety-stop

✗ Training stopped for safety after 0:26; partial model saved
```

The run exits with code 75. The variable works the same way for `Prima.FineTuning` and `Prima.Inference`.

## Design Notes

The original pre-implementation plan for GPU detection and CPU fallback (backend options, package strategy, CI/CD and Docker notes) is in [docs/design/GPU_DETECTION_PLAN.md](docs/design/GPU_DETECTION_PLAN.md). It describes intended behavior, not the shipped code. The current list of Prima-side changes needed for more GPU vendors is in [COMPATIBILITY.md → What Prima Needs to Change](COMPATIBILITY.md#what-prima-needs-to-change).

---

**Next:** [Platform Compatibility](COMPATIBILITY.md) · **See also:** [Command-Line Reference](CLI.md#safety-options) · [Troubleshooting](TROUBLESHOOTING.md)
