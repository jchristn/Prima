# Platform Compatibility

**What this covers:** which operating systems, CPU architectures, and GPU vendors Prima supports for **training, fine-tuning, and native inference**, what is possible with changes, and how exported models could extend inference to more hardware.
**Who it's for:** anyone checking whether their machine is supported, and contributors working on new platforms.

*Last reviewed: December 2026, against TorchSharp 0.107.0 (built from source in `third_party/TorchSharp` with Prima's patches; see [TorchSharp in Prima](eng/torchsharp/README.md)).*

## Contents

- [Summary](#summary)
- [How Prima Reaches Hardware](#how-prima-reaches-hardware)
- [Training and Native Inference Matrix](#training-and-native-inference-matrix)
- [Notes by Platform](#notes-by-platform)
- [What Changed and What Remains](#what-changed-and-what-remains)
- [Running Exported Models Elsewhere](#running-exported-models-elsewhere)
- [Roadmap](#roadmap)
- [Verification Details](#verification-details)

## Summary

| Platform | GPU training | CPU training |
|---|---|---|
| Linux x64 + NVIDIA | ✅ CUDA 12.8 | ✅ |
| Windows x64 + NVIDIA | ✅ CUDA 12.8 | ✅ |
| macOS on Apple silicon | ✅ Apple Metal (MPS) | ✅ |
| Windows on ARM64 (e.g. Snapdragon X) | ❌ no training backend for Qualcomm GPUs/NPUs | ✅ native ARM64 build¹ |
| Linux on ARM64 (e.g. Graviton, Grace, Ampere, DGX Spark) | 🔧 not yet (CUDA on ARM64 is future work) | ✅ native ARM64 build² |
| macOS on Intel | ❌ | ❌ (dropped by TorchSharp 0.105) |
| Any 32-bit x86 | ❌ | ❌ |

¹ Builds natively and cross-publishes correctly; not yet run on Windows ARM64 hardware. See [Windows on ARM64](#windows-on-arm64-snapdragon-x-and-similar).

² Builds, trains, runs inference and passes the full automated test suite in a native `linux/arm64` Docker container on an Apple silicon Mac; not yet run on physical ARM servers or boards. See [Linux on ARM64](#linux-on-arm64).

In short: **GPU training is NVIDIA CUDA on x64 Linux/Windows, or Apple Metal on Apple silicon Macs; CPU training also runs natively on Windows and Linux on ARM64.** AMD, Intel and Qualcomm GPUs are not used for training (those machines train on the CPU), and Intel Macs are not supported. With the default `--device=auto`, Prima picks CUDA, then Metal, then the CPU. Exported ONNX and GGUF models run on far more hardware through ONNX Runtime and llama.cpp; see [Running Exported Models Elsewhere](#running-exported-models-elsewhere).

## How Prima Reaches Hardware

Prima performs all tensor computation through [TorchSharp](https://github.com/dotnet/TorchSharp), the .NET bindings for PyTorch's native library (libtorch). Prima can only train on a platform/accelerator combination for which two native pieces exist:

1. **LibTorchSharp**: TorchSharp's native shim, shipped inside the `TorchSharp` package.
2. **libtorch**: PyTorch's native library, shipped in `libtorch-*` packages (or, for Linux ARM64, in PyTorch's official CPU wheel).

Prima builds TorchSharp itself from `third_party/TorchSharp` (a `git subtree` of dotnet/TorchSharp at the 0.107.0 release commit, plus patches) and restores it from the committed package `eng/packages/TorchSharp.0.107.1-prima.3.nupkg` through the repository's `nuget.config`. A plain clone and `dotnet build` still need no C++ toolchain. The patches add Linux ARM64 CPU support ([dotnet/TorchSharp#1587](https://github.com/dotnet/TorchSharp/pull/1587)), make `torch.manual_seed` seed the Apple Metal generator ([dotnet/TorchSharp#1588](https://github.com/dotnet/TorchSharp/pull/1588)), and keep numbers passed to libtorch alive until the call is over, which fixes a crash ([dotnet/TorchSharp#1589](https://github.com/dotnet/TorchSharp/pull/1589)). All are open upstream. Details, rebuilding and sending changes upstream: [TorchSharp in Prima](eng/torchsharp/README.md).

What is available with Prima's TorchSharp build (libtorch 2.10.0):

| Component | linux-x64 | linux-arm64 | win-x64 | win-arm64 | osx-x64 | osx-arm64 |
|---|---|---|---|---|---|---|
| LibTorchSharp shim (`TorchSharp`) | ✅ | ✅ (Prima's build) | ✅ | ✅ | ❌ | ✅ |
| libtorch CPU | ✅ | ✅ PyTorch's CPU wheel (not on nuget.org) | ✅ | ✅ `libtorch-cpu-win-arm64` | ❌ | ✅ `libtorch-cpu-osx-arm64` (includes MPS) |
| libtorch CUDA 12.8 | ✅ `libtorch-cuda-12.8-linux-x64` | ❌ | ✅ `libtorch-cuda-12.8-win-x64` | ❌ | ❌ | ❌ |
| libtorch ROCm / DirectML / XPU / Vulkan | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ |

Prima picks the package for the **target** platform; see [Package selection](#package-selection-by-target-platform). The other dependencies are not limiting factors: .NET 8/10 and the desktop app's UI stack (Avalonia, SkiaSharp) support all 64-bit Windows, Linux, and macOS targets listed above.

### Package selection by target platform

`src/Prima.Core/Prima.Core.csproj` always references Prima's `TorchSharp` build (version `PrimaTorchSharpVersion` in `eng/TorchSharp.props`, currently `0.107.1-prima.4`; it contains the LibTorchSharp shim for every supported platform) and adds one libtorch backend chosen for the platform being **built for**: `$(RuntimeIdentifier)` when one is given (`dotnet publish -r <rid>`), otherwise the build machine's own runtime identifier (`$(NETCoreSdkRuntimeIdentifier)`). Override it with `-p:PrimaTorchRid=<rid>`.

| Target RID | `PrimaTorchBackend` | libtorch | Backends |
|---|---|---|---|
| `win-x64` | `cuda-win-x64` | `libtorch-cuda-12.8-win-x64` 2.10.0 | CUDA 12.8 + CPU |
| `linux-x64` | `cuda-linux-x64` | `libtorch-cuda-12.8-linux-x64` 2.10.0 | CUDA 12.8 + CPU |
| `osx-arm64` | `cpu-osx-arm64` | `libtorch-cpu-osx-arm64` 2.10.0 | CPU + Apple Metal |
| `win-arm64` | `cpu-win-arm64` | `libtorch-cpu-win-arm64` 2.10.0 | CPU |
| `linux-arm64` | `cpu-linux-arm64` | PyTorch's torch 2.10.0+cpu `manylinux_2_28_aarch64` wheel, downloaded by `eng/LinuxArm64Libtorch.targets` | CPU |
| anything else (`osx-x64`, 32-bit) | none | none | builds with warning `PRIMA001`, cannot train or run models |

nuget.org has no libtorch package for `linux-arm64`, so for that target `src/Directory.Build.targets` imports `eng/LinuxArm64Libtorch.targets` into each application and test project (library projects are built without the application's runtime identifier). See [Linux on ARM64](#linux-on-arm64).

Because the choice follows the target, cross-publishing works: for example, `dotnet publish src/Prima.Training -f net10.0 -r win-arm64 --self-contained false -o <dir>` on a Mac produces a Windows ARM64 build. To check which backend a RID maps to, run `dotnet msbuild src/Prima.Core -p:RuntimeIdentifier=<rid> -getProperty:PrimaTorchBackend`.

## Training and Native Inference Matrix

Legend:

- ✅ **Supported today**
- 🔧 **Requires a custom native build**: libtorch exists upstream (PyTorch), but neither TorchSharp nor Prima ships a LibTorchSharp build for it yet
- ❌ **Not possible** with current libtorch/TorchSharp
- — Hardware combination does not exist

| OS / Architecture | CPU | NVIDIA | Apple GPU | AMD GPU | Intel GPU | Qualcomm GPU/NPU |
|---|---|---|---|---|---|---|
| **Linux x64** | ✅ | ✅ CUDA 12.8 | — | 🔧 ROCm | ❌ | — |
| **Linux ARM64** | ✅² | 🔧 CUDA (GH200, GB200, DGX Spark, Jetson) | — | ❌ | — | ❌ (CPU ✅²) |
| **Linux x86 (32-bit)** | ❌ | ❌ | — | ❌ | ❌ | — |
| **Windows x64** | ✅ | ✅ CUDA 12.8 | — | ❌ | ❌ | — |
| **Windows ARM64** | ✅¹ | — | — | — | — | ❌ Adreno / Hexagon (CPU ✅¹) |
| **Windows x86 (32-bit)** | ❌ | ❌ | — | ❌ | ❌ | — |
| **macOS ARM64 (Apple silicon)** | ✅ | — | ✅ Metal (MPS) | — | — | — |
| **macOS x64 (Intel)** | ❌ | — | — | ❌ | ❌ | — |

¹ Builds natively (verified by cross-publishing `win-arm64` from a Mac); not yet run on Windows ARM64 hardware.

² Verified in a native `linux/arm64` Docker container on an Apple silicon Mac; not yet run on physical ARM servers or boards (Graviton, Grace, Ampere, Raspberry Pi 5, DGX Spark).

## Notes by Platform

### Linux x64 and Windows x64: NVIDIA

Supported today through `libtorch-cuda-12.8-linux-x64` / `libtorch-cuda-12.8-win-x64` (libtorch 2.10.0, CUDA 12.8). CUDA 12.8 covers GPUs up to the Blackwell generation and requires a recent NVIDIA driver (R570 or later). Very old GPU generations may not be covered by the PyTorch CUDA 12.8 builds; check PyTorch's supported compute capabilities if you use older hardware.

The Windows and Linux x64 **installers** are built with `PrimaTorchBackend=cpu-win-x64` / `cpu-linux-x64` (set in `publisher.json`) so the download stays a few hundred MB. Their CUDA support is an optional, separate download: `prima gpu install` (or the Settings card, or the Windows installer's checkbox) fetches PyTorch's official `libtorch-*-shared-with-deps-2.10.0+cu128.zip`, checks it against the SHA-256 pinned in `src/Prima.Core/Gpu/GpuPackCatalog.cs`, keeps only the shared libraries in `libtorch/lib`, and installs them for the user. At startup every Prima program points TorchSharp at that folder (`TorchSharp.NativeLibraryLocation.LibTorchDirectory`, one of Prima's TorchSharp patches) before libtorch loads, so `torch_cpu`, `torch_cuda` and the CUDA libraries come from the CUDA build while the LibTorchSharp layer from the installer links against them. This was verified on Linux x64 without a GPU (the CUDA build loaded, CPU training ran through it, and removing it went back to the bundled CPU build); training on an NVIDIA GPU through it, and the Windows side, have not been run yet.

### macOS on Apple silicon: Metal

Supported. TorchSharp has supported Apple's Metal Performance Shaders (MPS) backend since 0.102.0, and Prima references `libtorch-cpu-osx-arm64`, which contains both the CPU and Metal backends. `--device=auto` (and the desktop app's Auto/GPU choices) use Metal automatically; `--device=mps` (alias `metal`) requires it.

On an Apple silicon Mac, one epoch over 60 KB of text (4 layers, 128 embedding, 4 heads, 512 feed-forward, 128 context, batch 32) took **26 s on Metal (~317k tokens/s) against 184 s on the CPU (~42k tokens/s), about 7.5× faster**, with comparable loss (1.64 vs 1.60). See [Verification Details](#verification-details).

Things that differ from CUDA:

- **Memory:** Apple silicon shares memory between the CPU and GPU, so there is no dedicated GPU memory to report (`DeviceManager.GpuMemoryBytes` is 0) and no minimum-memory check.
- **Safety:** macOS exposes no temperatures without root, so the governor uses the macOS thermal-pressure provider, the same as CPU runs on a Mac. See [Hardware Telemetry](GPU_DETECTION.md#hardware-telemetry).
- **Reproducibility:** seeding (`RngUtilities.SeedAll`, which calls `torch.manual_seed`) also seeds Metal's random generator in Prima's TorchSharp build, so random ops on Metal (`randn`, dropout, sampling) repeat exactly for the same seed. The test `DeviceSelection.MetalRandomOpsFollowSeed` verifies it. Upstream: [dotnet/TorchSharp#1588](https://github.com/dotnet/TorchSharp/pull/1588).
- **Portability:** models trained on Metal load and generate on the CPU (and anywhere else), and exports are device-independent.

### macOS on Intel

Not supported. TorchSharp dropped Intel Mac support in 0.105.0 (libtorch no longer ships `osx-x64` binaries). Building for `osx-x64` references no native backend and prints warning `PRIMA001`; the build succeeds but cannot train or run models. Supporting Intel Macs would require pinning an old TorchSharp release, which is not recommended.

### Windows on ARM64 (Snapdragon X and similar)

TorchSharp 0.107.0 added Windows ARM64 CPU support: the `TorchSharp` package includes a `win-arm64` shim and `libtorch-cpu-win-arm64` 2.10.0 is on NuGet. Prima references it for `win-arm64`, so training, fine-tuning and inference run natively on the ARM64 CPU rather than as an emulated x64 process. Building on a Windows ARM64 machine with an ARM64 .NET SDK selects it automatically; from any other machine, publish with `-r win-arm64`.

> [!IMPORTANT]
> **Not yet run on Windows ARM64 hardware.** The `win-arm64` publish was verified from a Mac (native ARM64 binaries, no CUDA or other-platform libraries; see [Verification Details](#verification-details)), but no Windows ARM64 device was available to execute it.

There is no GPU training on Windows on ARM: libtorch has no backend for Qualcomm Adreno GPUs or Hexagon NPUs, and NVIDIA GPUs are not available there. `--device-info` reports the GPU backend as `none (no GPU training backend exists for Windows on ARM; training runs natively on the ARM64 CPU)`.

### Linux on ARM64

Supported on the CPU. Official TorchSharp ships neither a `linux-arm64` shim nor a `linux-arm64` libtorch package, so Prima provides both:

- **LibTorchSharp:** Prima's TorchSharp build (`third_party/TorchSharp`) includes a `linux-arm64` native layer, built in a `manylinux_2_28` container. The same change is proposed upstream in [dotnet/TorchSharp#1587](https://github.com/dotnet/TorchSharp/pull/1587) (open).
- **libtorch:** for `linux-arm64` targets Prima.Core selects backend `cpu-linux-arm64`, and `eng/LinuxArm64Libtorch.targets` (imported for application projects by `src/Directory.Build.targets`) downloads PyTorch's official torch 2.10.0+cpu `manylinux_2_28_aarch64` wheel once into `third_party/libtorch-cpu/` (git-ignored), verifies its SHA-256, extracts the 10 runtime libraries (`libtorch_cpu`, `libtorch`, `libc10`, OpenBLAS, `libgfortran`, Arm Compute Library, `libgomp` and others) and copies them next to LibTorchSharp: into `runtimes/linux-arm64/native/` for a build, or the output root for `dotnet publish -r linux-arm64`.

Building on a Linux ARM64 machine selects it automatically; from any other machine, publish with `-r linux-arm64` (for example `dotnet publish src/Prima.Training -f net10.0 -r linux-arm64 --self-contained false`).

> [!IMPORTANT]
> **Not yet run on physical ARM hardware.** Linux ARM64 was verified in a native `linux/arm64` Docker container on an Apple silicon Mac (build, training, inference and the full automated test suite; see [Verification Details](#verification-details)), but not on ARM servers or boards such as Graviton, Grace, Ampere, Raspberry Pi 5 or DGX Spark.

Notes:

- **First build downloads the wheel.** The first build for `linux-arm64` downloads the wheel (a few hundred MB unpacked); later builds reuse it. A publish is about 295 MB.
- **glibc:** the LibTorchSharp layer needs glibc 2.17 or later, and libtorch from the wheel needs glibc 2.28 or later.
- **CPUs without SVE:** the official torch 2.10 aarch64 wheel contains SVE instructions in some shared helper code. On CPUs without SVE (Graviton2, Ampere Altra/Neoverse N1, Raspberry Pi 5, Jetson Orin, Linux VMs on Apple silicon) TorchSharp's RNN/LSTM/GRU module constructors can crash with `SIGILL`. Prima uses only Transformer layers, no RNN modules, and its full test suite passed in an Apple silicon VM (no SVE).
- **No GPU yet.** CUDA on ARM64 (GH200, DGX Spark) would need CUDA libtorch builds for ARM64 and is future work. `--device-info` reports the GPU backend as `none (GPU training is not yet supported on Linux on ARM; training runs natively on the ARM64 CPU)`.

### AMD GPUs

- **Linux x64**: PyTorch publishes ROCm builds of libtorch; TorchSharp does not. A custom LibTorchSharp build against ROCm libtorch is feasible. Under ROCm, AMD GPUs appear as `cuda` devices, so Prima's existing CUDA code paths would largely work unchanged (safety telemetry already has an AMD provider; see [Hardware Telemetry](GPU_DETECTION.md#hardware-telemetry)).
- **Windows**: DirectML support for PyTorch (`torch-directml`) is Python-only, so there is no .NET path today.

### Intel GPUs

Not used for training. PyTorch's Intel GPU backend (XPU) has no TorchSharp or libtorch package for .NET, so Intel Arc and integrated GPUs train on the CPU. Exported models can use them through llama.cpp (Vulkan) or ONNX Runtime (DirectML); see [Running Exported Models Elsewhere](#running-exported-models-elsewhere).

### 32-bit x86

libtorch is not built for 32-bit platforms, so Prima cannot run on them.

## What Changed and What Remains

Items that previously blocked Apple silicon GPUs, Windows ARM64 and Linux ARM64, now done:

1. ~~**Package selection by build host instead of target**~~ **Done:** packages are chosen for the target runtime identifier, `win-arm64` references `libtorch-cpu-win-arm64`, and cross-publishing works. See [Package selection by target platform](#package-selection-by-target-platform).
2. ~~**CUDA-only device selection**~~ **Done:** `DeviceManager.DevicePreference` has `Auto`, `Cuda`, `Cpu`, `Mps` and `Gpu`; `Auto` prefers CUDA, then Apple Metal, then the CPU, and `Gpu` requires any supported GPU. See [Developer Guide → DeviceManager](DEVELOPER_GUIDE.md#devicemanager-and-gpumonitor) for the API.
3. ~~**NVIDIA-only GPU telemetry**~~ **Done:** safety uses vendor-neutral telemetry providers (`nvidia-smi`, `amd-smi`/`rocm-smi`, Linux sysfs, macOS thermal pressure, Windows thermal zones); see [Hardware Telemetry](GPU_DETECTION.md#hardware-telemetry).
4. ~~**Hard-coded CUDA in the UI and CLI**~~ **Done:** `--device` accepts `auto`, `gpu`, `cuda`, `mps` (alias `metal`) and `cpu`; the desktop app offers Auto/GPU/CPU and shows the Apple GPU in the sidebar, GPU monitor and Settings.
5. ~~**No TorchSharp for Linux ARM64**~~ **Done:** Prima builds TorchSharp from `third_party/TorchSharp` with a `linux-arm64` native layer and takes libtorch from PyTorch's official CPU wheel. See [Linux on ARM64](#linux-on-arm64).
6. ~~**Metal RNG seeding**~~ **Done:** `torch.manual_seed` seeds Apple Metal's generator in Prima's TorchSharp build, so seeded runs on Metal are reproducible, dropout included.

Remaining limitations:

- **Upstream patches.** Linux ARM64 and Metal seeding rely on Prima's patches to TorchSharp ([#1587](https://github.com/dotnet/TorchSharp/pull/1587), [#1588](https://github.com/dotnet/TorchSharp/pull/1588)), which are open upstream.
- **No GPU on Linux ARM64** yet, and **no AMD, Intel or Qualcomm GPU training** on any platform.
- **Power limits** remain NVIDIA-only.
- **Windows ARM64** has not yet been run on hardware, and **Linux ARM64** only in Docker on an Apple silicon Mac.

## Running Exported Models Elsewhere

Training and Prima's native inference are limited to the matrix above. Third-party runtimes for the GGUF and ONNX formats run on much more hardware:

| Runtime (format) | Accelerators |
|---|---|
| llama.cpp (GGUF) | CPU on x64 and ARM64 (Linux, Windows, macOS), CUDA, Metal, AMD ROCm/HIP, Vulkan (AMD, Intel, Qualcomm, NVIDIA), OpenCL (Qualcomm Adreno) |
| ONNX Runtime (ONNX) | CPU on x64 and ARM64, CUDA, DirectML (any DirectX 12 GPU on Windows: AMD, Intel, Qualcomm, NVIDIA), CoreML (Apple), QNN (Qualcomm Hexagon NPU) |

> [!NOTE]
> **Prima's exports load in these runtimes.** ONNX exports are standard ONNX models (verified in ONNX Runtime with all tokenizers), and GGUF exports use llama.cpp's `gpt2` architecture with an embedded vocabulary (verified in llama.cpp for the byte, character and BPE tokenizers; word-tokenizer models can't be exported to GGUF). Only the CPU backends were exercised in that verification. Remaining differences and limits: [Exporting Models → Known Limitations](MODEL_EXPORT.md#known-limitations).

So you can **train on CUDA (x64 Linux/Windows) or Metal (Apple silicon), then deploy the exported model almost anywhere**, including Windows on ARM, Linux on ARM, and AMD GPUs.

## Roadmap

Suggested order, from cheapest and most valuable to most expensive:

1. ~~**Apple Metal (MPS)**~~: done.
2. ~~**Package selection by target runtime, plus Windows ARM64 CPU**~~: done (not yet run on Windows ARM64 hardware).
3. ~~**Cross-platform GPU telemetry**~~: done.
4. ~~**Linux ARM64 CPU**~~: done, through Prima's TorchSharp build (not yet run on physical ARM hardware; upstream: [dotnet/TorchSharp#1587](https://github.com/dotnet/TorchSharp/pull/1587)).
5. **Linux ARM64 CUDA** (GH200, DGX Spark-class systems): next; needs CUDA libtorch builds for ARM64.
6. **Linux ROCm (AMD GPUs)**: requires a custom native build; significant ongoing maintenance, so upstream TorchSharp support is preferable.
7. **Qualcomm, Intel, and AMD on Windows**: serve these through the export path rather than native training.

## Verification Details

- Package contents and dependencies were checked on nuget.org for `TorchSharp` 0.107.0, `TorchSharp-cpu`, `TorchSharp-cuda-linux`, `TorchSharp-cuda-windows`, `libtorch-cpu` 2.10.0, and the per-platform `libtorch-*` packages. `libtorch-cpu-linux-arm64`, `libtorch-cuda-12.8-linux-arm64`, `TorchSharp-rocm`, and `libtorch-rocm-linux-x64` do not exist on nuget.org.
- TorchSharp release notes: Apple silicon/MPS in 0.102.0, Intel Mac removed in 0.105.0, libtorch 2.10.0 / CUDA 12.8 in 0.106.0, Windows ARM64 CPU in 0.107.0.
- **Apple Metal**, on an Apple silicon Mac with TorchSharp 0.107.0 and `libtorch-cpu-osx-arm64` 2.10.0:
  - One epoch over 60 KB of text (4 layers, 128 embedding, 4 heads, 512 feed-forward, 128 context, batch 32): 26 s on Metal (~317k tokens/s) vs 184 s on the CPU (~42k tokens/s), about 7.5× faster; final loss 1.64 vs 1.60. An earlier probe with a ~4.9M-parameter model measured about 4.3×.
  - Exercised on Metal: training, fine-tuning (`--device=metal`), inference, and a safety stop with checkpoint (driven by `PRIMA_FAKE_TELEMETRY`) whose checkpoint saved and reloaded. Models trained on Metal load and generate on the CPU, and exports read weights through `.cpu()`, so they do not depend on the training device.
- **Windows ARM64 build**, from the Mac: `dotnet publish src/Prima.Training -f net10.0 -r win-arm64 --self-contained false -o <dir>` produced about 159 MB containing ARM64 PE binaries (`LibTorchSharp.dll`, `torch.dll`, `torch_cpu.dll`, `c10.dll`, `torch_global_deps.dll`, `armpl_lp64.dll` (Arm Performance Libraries), `uv.dll`) and no CUDA or other-platform native libraries. `dotnet msbuild src/Prima.Core -p:RuntimeIdentifier=<rid> -getProperty:PrimaTorchBackend` confirmed the package mapping for every RID in the [table](#package-selection-by-target-platform).
- **Linux ARM64**, in a native `linux/arm64` Docker container (Ubuntu-based .NET 10 SDK image) on an Apple silicon Mac: Prima builds; `--device-info` shows `Linux arm64`; training a tiny model reached loss 2.04; inference ran at ~102 tokens/s; and the full `Test.Automated` suite passed (211/211). `dotnet publish src/Prima.Training -f net10.0 -r linux-arm64 --self-contained false` from the Mac (~295 MB) ran and trained in a plain .NET 10 runtime container.
- **Apple Metal seeding:** `DeviceSelection.MetalRandomOpsFollowSeed` checks that seeded `randn` and dropout on Metal repeat exactly.
- Not verified on hardware: Windows ARM64 (built, not executed), Linux ARM64 (Docker on Apple silicon only), Intel Macs, and ROCm.

---

**Next:** [GPUs and Hardware Safety](GPU_DETECTION.md) · **See also:** [Exporting Models](MODEL_EXPORT.md) · [Roadmap](ROADMAP.md)
