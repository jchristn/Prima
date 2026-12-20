# Platform Compatibility

**What this covers:** which operating systems, CPU architectures, and GPU vendors Prima supports for **training, fine-tuning, and native inference**, what is possible with changes, and how exported models could extend inference to more hardware.
**Who it's for:** anyone checking whether their machine is supported, and contributors working on new platforms.

*Last reviewed: December 2026, against TorchSharp 0.107.0.*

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
| Linux on ARM64 (e.g. GH200, DGX Spark, Jetson) | 🔧 pending upstream TorchSharp support | 🔧 pending upstream TorchSharp support |
| macOS on Intel | ❌ | ❌ (dropped by TorchSharp 0.105) |
| Any 32-bit x86 | ❌ | ❌ |

¹ Builds natively and cross-publishes correctly; not yet run on Windows ARM64 hardware. See [Windows on ARM64](#windows-on-arm64-snapdragon-x-and-similar).

In short: **GPU training is NVIDIA CUDA on x64 Linux/Windows, or Apple Metal on Apple silicon Macs.** With the default `--device=auto`, Prima picks CUDA, then Metal, then the CPU. Exported ONNX and GGUF models run on far more hardware through ONNX Runtime and llama.cpp; see [Running Exported Models Elsewhere](#running-exported-models-elsewhere).

## How Prima Reaches Hardware

Prima performs all tensor computation through [TorchSharp](https://github.com/dotnet/TorchSharp), the .NET bindings for PyTorch's native library (libtorch). Prima can only train on a platform/accelerator combination for which TorchSharp ships (or someone builds) two native pieces:

1. **LibTorchSharp**: TorchSharp's native shim, shipped inside the `TorchSharp` package.
2. **libtorch**: PyTorch's native library, shipped in `libtorch-*` packages.

What TorchSharp 0.107.0 (libtorch 2.10.0) ships:

| Component | linux-x64 | linux-arm64 | win-x64 | win-arm64 | osx-x64 | osx-arm64 |
|---|---|---|---|---|---|---|
| LibTorchSharp shim (`TorchSharp`) | ✅ | ❌ | ✅ | ✅ | ❌ | ✅ |
| libtorch CPU | ✅ | ❌ | ✅ | ✅ `libtorch-cpu-win-arm64` | ❌ | ✅ `libtorch-cpu-osx-arm64` (includes MPS) |
| libtorch CUDA 12.8 | ✅ `TorchSharp-cuda-linux` | ❌ | ✅ `TorchSharp-cuda-windows` | ❌ | ❌ | ❌ |
| libtorch ROCm / DirectML / XPU / Vulkan | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ |

Prima picks the package for the **target** platform; see [Package selection](#package-selection-by-target-platform). The other dependencies are not limiting factors: .NET 8/10 and the desktop app's UI stack (Avalonia, SkiaSharp) support all 64-bit Windows, Linux, and macOS targets listed above.

### Package selection by target platform

`src/Prima.Core/Prima.Core.csproj` always references `TorchSharp` 0.107.0 and adds one native backend chosen for the platform being **built for**: `$(RuntimeIdentifier)` when one is given (`dotnet publish -r <rid>`), otherwise the build machine's own runtime identifier (`$(NETCoreSdkRuntimeIdentifier)`). Override it with `-p:PrimaTorchRid=<rid>`.

| Target RID | Native package | Backends |
|---|---|---|
| `win-x64` | `TorchSharp-cuda-windows` | CUDA 12.8 + CPU |
| `linux-x64` | `TorchSharp-cuda-linux` | CUDA 12.8 + CPU |
| `osx-arm64` | `libtorch-cpu-osx-arm64` 2.10.0 | CPU + Apple Metal |
| `win-arm64` | `libtorch-cpu-win-arm64` 2.10.0 | CPU |
| anything else (`linux-arm64`, `osx-x64`, 32-bit) | none | builds with warning `PRIMA001`, cannot train or run models |

Because the choice follows the target, cross-publishing works: for example, `dotnet publish src/Prima.Training -f net10.0 -r win-arm64 --self-contained false -o <dir>` on a Mac produces a Windows ARM64 build. To check which backend a RID maps to, run `dotnet msbuild src/Prima.Core -p:RuntimeIdentifier=<rid> -getProperty:PrimaTorchBackend`.

## Training and Native Inference Matrix

Legend:

- ✅ **Supported today**
- 🔧 **Requires a custom native build**: libtorch exists upstream (PyTorch), but TorchSharp does not ship it; you would need to build and package LibTorchSharp yourself
- ❌ **Not possible** with current libtorch/TorchSharp
- — Hardware combination does not exist

| OS / Architecture | CPU | NVIDIA | Apple GPU | AMD GPU | Qualcomm GPU/NPU |
|---|---|---|---|---|---|
| **Linux x64** | ✅ | ✅ CUDA 12.8 | — | 🔧 ROCm | — |
| **Linux ARM64** | 🔧 | 🔧 CUDA (GH200, GB200, DGX Spark, Jetson) | — | ❌ | ❌ (CPU only, via 🔧) |
| **Linux x86 (32-bit)** | ❌ | ❌ | — | ❌ | — |
| **Windows x64** | ✅ | ✅ CUDA 12.8 | — | ❌ | — |
| **Windows ARM64** | ✅¹ | — | — | — | ❌ Adreno / Hexagon (CPU ✅¹) |
| **Windows x86 (32-bit)** | ❌ | ❌ | — | ❌ | — |
| **macOS ARM64 (Apple silicon)** | ✅ | — | ✅ Metal (MPS) | — | — |
| **macOS x64 (Intel)** | ❌ | — | — | ❌ | — |

¹ Builds natively (verified by cross-publishing `win-arm64` from a Mac); not yet run on Windows ARM64 hardware.

## Notes by Platform

### Linux x64 and Windows x64: NVIDIA

Supported today through `TorchSharp-cuda-linux` / `TorchSharp-cuda-windows` (libtorch 2.10.0, CUDA 12.8). CUDA 12.8 covers GPUs up to the Blackwell generation and requires a recent NVIDIA driver (R570 or later). Very old GPU generations may not be covered by the PyTorch CUDA 12.8 builds; check PyTorch's supported compute capabilities if you use older hardware.

### macOS on Apple silicon: Metal

Supported. TorchSharp has supported Apple's Metal Performance Shaders (MPS) backend since 0.102.0, and Prima references `libtorch-cpu-osx-arm64`, which contains both the CPU and Metal backends. `--device=auto` (and the desktop app's Auto/GPU choices) use Metal automatically; `--device=mps` (alias `metal`) requires it.

On an Apple silicon Mac, one epoch over 60 KB of text (4 layers, 128 embedding, 4 heads, 512 feed-forward, 128 context, batch 32) took **26 s on Metal (~317k tokens/s) against 184 s on the CPU (~42k tokens/s), about 7.5× faster**, with comparable loss (1.64 vs 1.60). See [Verification Details](#verification-details).

Things that differ from CUDA:

- **Memory:** Apple silicon shares memory between the CPU and GPU, so there is no dedicated GPU memory to report (`DeviceManager.GpuMemoryBytes` is 0) and no minimum-memory check.
- **Safety:** macOS exposes no temperatures without root, so the governor uses the macOS thermal-pressure provider, the same as CPU runs on a Mac. See [Hardware Telemetry](GPU_DETECTION.md#hardware-telemetry).
- **Reproducibility:** TorchSharp 0.107 offers no way to seed Metal's random generator. Weight initialization and token sampling run on the CPU and follow the seed, but dropout on Metal is not bit-reproducible. Use a dropout of 0 when exact reproducibility matters.
- **Portability:** models trained on Metal load and generate on the CPU (and anywhere else), and exports are device-independent.

### macOS on Intel

Not supported. TorchSharp dropped Intel Mac support in 0.105.0 (libtorch no longer ships `osx-x64` binaries). Building for `osx-x64` references no native backend and prints warning `PRIMA001`; the build succeeds but cannot train or run models. Supporting Intel Macs would require pinning an old TorchSharp release, which is not recommended.

### Windows on ARM64 (Snapdragon X and similar)

TorchSharp 0.107.0 added Windows ARM64 CPU support: the `TorchSharp` package includes a `win-arm64` shim and `libtorch-cpu-win-arm64` 2.10.0 is on NuGet. Prima references it for `win-arm64`, so training, fine-tuning and inference run natively on the ARM64 CPU rather than as an emulated x64 process. Building on a Windows ARM64 machine with an ARM64 .NET SDK selects it automatically; from any other machine, publish with `-r win-arm64`.

> [!IMPORTANT]
> **Not yet run on Windows ARM64 hardware.** The `win-arm64` publish was verified from a Mac (native ARM64 binaries, no CUDA or other-platform libraries; see [Verification Details](#verification-details)), but no Windows ARM64 device was available to execute it.

There is no GPU training on Windows on ARM: libtorch has no backend for Qualcomm Adreno GPUs or Hexagon NPUs, and NVIDIA GPUs are not available there. `--device-info` reports the GPU backend as `none (no GPU training backend exists for Windows on ARM; training runs natively on the ARM64 CPU)`.

### Linux on ARM64

Not supported yet. TorchSharp ships neither a `linux-arm64` shim nor a `linux-arm64` libtorch package; upstream support is in progress in [dotnet/TorchSharp#1587](https://github.com/dotnet/TorchSharp/pull/1587). Building for `linux-arm64` today prints warning `PRIMA001`. PyTorch does publish ARM64 libtorch builds (CPU and CUDA for server-class "SBSA" systems such as GH200 and DGX Spark; Jetson uses NVIDIA's JetPack-specific builds). Without upstream support, this platform would require building LibTorchSharp from source against those libraries and packaging it, which means maintaining a native build pipeline.

### AMD GPUs

- **Linux x64**: PyTorch publishes ROCm builds of libtorch; TorchSharp does not. A custom LibTorchSharp build against ROCm libtorch is feasible. Under ROCm, AMD GPUs appear as `cuda` devices, so Prima's existing CUDA code paths would largely work unchanged (safety telemetry already has an AMD provider; see [Hardware Telemetry](GPU_DETECTION.md#hardware-telemetry)).
- **Windows**: DirectML support for PyTorch (`torch-directml`) is Python-only, so there is no .NET path today.

### 32-bit x86

libtorch is not built for 32-bit platforms, so Prima cannot run on them.

## What Changed and What Remains

Items that previously blocked Apple silicon GPUs and Windows ARM64, now done:

1. ~~**Package selection by build host instead of target**~~ **Done:** packages are chosen for the target runtime identifier, `win-arm64` references `libtorch-cpu-win-arm64`, and cross-publishing works. See [Package selection by target platform](#package-selection-by-target-platform).
2. ~~**CUDA-only device selection**~~ **Done:** `DeviceManager.DevicePreference` has `Auto`, `Cuda`, `Cpu`, `Mps` and `Gpu`; `Auto` prefers CUDA, then Apple Metal, then the CPU, and `Gpu` requires any supported GPU. See [Developer Guide](DEVELOPER_GUIDE.md) for the API.
3. ~~**NVIDIA-only GPU telemetry**~~ **Done:** safety uses vendor-neutral telemetry providers (`nvidia-smi`, `amd-smi`/`rocm-smi`, Linux sysfs, macOS thermal pressure, Windows thermal zones); see [Hardware Telemetry](GPU_DETECTION.md#hardware-telemetry).
4. ~~**Hard-coded CUDA in the UI and CLI**~~ **Done:** `--device` accepts `auto`, `gpu`, `cuda`, `mps` (alias `metal`) and `cpu`; the desktop app offers Auto/GPU/CPU and shows the Apple GPU in the sidebar, GPU monitor and Settings.

Remaining limitations:

- **Metal RNG seeding.** TorchSharp 0.107 exposes no way to seed Apple Metal's generator, so dropout on Metal is not bit-reproducible (weight initialization and token sampling run on the CPU and follow the seed). Use a dropout of 0 when exact reproducibility matters.
- **Power limits** remain NVIDIA-only.
- **Windows ARM64** has not yet been run on hardware.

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
4. **Linux ARM64** (CPU, and CUDA on GH200/DGX Spark-class systems): next, once upstream TorchSharp support lands ([dotnet/TorchSharp#1587](https://github.com/dotnet/TorchSharp/pull/1587)).
5. **Linux ROCm (AMD GPUs)**: requires a custom native build; significant ongoing maintenance, so upstream TorchSharp support is preferable.
6. **Qualcomm and AMD on Windows**: serve these through the export path rather than native training.

## Verification Details

- Package contents and dependencies were checked on nuget.org for `TorchSharp` 0.107.0, `TorchSharp-cpu`, `TorchSharp-cuda-linux`, `TorchSharp-cuda-windows`, `libtorch-cpu` 2.10.0, and the per-platform `libtorch-*` packages. `libtorch-cpu-linux-arm64`, `libtorch-cuda-12.8-linux-arm64`, `TorchSharp-rocm`, and `libtorch-rocm-linux-x64` do not exist on nuget.org.
- TorchSharp release notes: Apple silicon/MPS in 0.102.0, Intel Mac removed in 0.105.0, libtorch 2.10.0 / CUDA 12.8 in 0.106.0, Windows ARM64 CPU in 0.107.0.
- **Apple Metal**, on an Apple silicon Mac with TorchSharp 0.107.0 and `libtorch-cpu-osx-arm64` 2.10.0:
  - One epoch over 60 KB of text (4 layers, 128 embedding, 4 heads, 512 feed-forward, 128 context, batch 32): 26 s on Metal (~317k tokens/s) vs 184 s on the CPU (~42k tokens/s), about 7.5× faster; final loss 1.64 vs 1.60. An earlier probe with a ~4.9M-parameter model measured about 4.3×.
  - Exercised on Metal: training, fine-tuning (`--device=metal`), inference, and a safety stop with checkpoint (driven by `PRIMA_FAKE_TELEMETRY`) whose checkpoint saved and reloaded. Models trained on Metal load and generate on the CPU, and exports read weights through `.cpu()`, so they do not depend on the training device.
- **Windows ARM64 build**, from the Mac: `dotnet publish src/Prima.Training -f net10.0 -r win-arm64 --self-contained false -o <dir>` produced about 159 MB containing ARM64 PE binaries (`LibTorchSharp.dll`, `torch.dll`, `torch_cpu.dll`, `c10.dll`, `torch_global_deps.dll`, `armpl_lp64.dll` (Arm Performance Libraries), `uv.dll`) and no CUDA or other-platform native libraries. `dotnet msbuild src/Prima.Core -p:RuntimeIdentifier=<rid> -getProperty:PrimaTorchBackend` confirmed the package mapping for every RID in the [table](#package-selection-by-target-platform).
- Not verified on hardware: Windows ARM64 (built, not executed), Intel Macs, ROCm, and Linux ARM64.

---

**Next:** [GPUs and Hardware Safety](GPU_DETECTION.md) · **See also:** [Exporting Models](MODEL_EXPORT.md) · [Roadmap](ROADMAP.md)
