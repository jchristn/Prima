# Platform Compatibility

**What this covers:** which operating systems, CPU architectures, and GPU vendors Prima supports for **training, fine-tuning, and native inference**, what is possible with changes, and how exported models could extend inference to more hardware.
**Who it's for:** anyone checking whether their machine is supported, and contributors working on new platforms.

*Last reviewed: December 2026, against TorchSharp 0.107.0.*

## Contents

- [Summary](#summary)
- [How Prima Reaches Hardware](#how-prima-reaches-hardware)
- [Training and Native Inference Matrix](#training-and-native-inference-matrix)
- [Notes by Platform](#notes-by-platform)
- [What Prima Needs to Change](#what-prima-needs-to-change)
- [Running Exported Models Elsewhere](#running-exported-models-elsewhere)
- [Roadmap](#roadmap)
- [Verification Details](#verification-details)

## Summary

| Platform | GPU training | CPU training |
|---|---|---|
| Linux x64 + NVIDIA | ✅ CUDA 12.8 | ✅ |
| Windows x64 + NVIDIA | ✅ CUDA 12.8 | ✅ |
| macOS on Apple silicon | 🟡 Metal (MPS): verified working, Prima code changes needed | ✅ |
| Windows on ARM64 (e.g. Snapdragon X) | ❌ no training backend for Qualcomm GPUs/NPUs | 🟡 native ARM64 binaries available, Prima build changes needed |
| Linux on ARM64 (e.g. GH200, DGX Spark, Jetson) | 🔧 requires custom native build | 🔧 requires custom native build |
| macOS on Intel | ❌ | ❌ (dropped by TorchSharp 0.105) |
| Any 32-bit x86 | ❌ | ❌ |

In short: **today, GPU training is NVIDIA CUDA on x64 Linux/Windows only.** Apple silicon Macs train on the CPU; Metal has been verified to work with Prima's model and is the first item on the [roadmap](#roadmap). Exported ONNX and GGUF models run on far more hardware through ONNX Runtime and llama.cpp; see [Running Exported Models Elsewhere](#running-exported-models-elsewhere).

## How Prima Reaches Hardware

Prima performs all tensor computation through [TorchSharp](https://github.com/dotnet/TorchSharp), the .NET bindings for PyTorch's native library (libtorch). Prima can only train on a platform/accelerator combination for which TorchSharp ships (or someone builds) two native pieces:

1. **LibTorchSharp**: TorchSharp's native shim, shipped inside the `TorchSharp` package.
2. **libtorch**: PyTorch's native library, shipped in `libtorch-*` packages.

What TorchSharp 0.107.0 (libtorch 2.10.0) ships:

| Component | linux-x64 | linux-arm64 | win-x64 | win-arm64 | osx-x64 | osx-arm64 |
|---|---|---|---|---|---|---|
| LibTorchSharp shim (`TorchSharp`) | ✅ | ❌ | ✅ | ✅ | ❌ | ✅ |
| libtorch CPU | ✅ | ❌ | ✅ | ✅ `libtorch-cpu-win-arm64` (not pulled in by `TorchSharp-cpu`) | ❌ | ✅ (includes MPS) |
| libtorch CUDA 12.8 | ✅ `TorchSharp-cuda-linux` | ❌ | ✅ `TorchSharp-cuda-windows` | ❌ | ❌ | ❌ |
| libtorch ROCm / DirectML / XPU / Vulkan | ❌ | ❌ | ❌ | ❌ | ❌ | ❌ |

The other dependencies are not limiting factors: .NET 8/10 and the desktop app's UI stack (Avalonia, SkiaSharp) support all 64-bit Windows, Linux, and macOS targets listed above.

## Training and Native Inference Matrix

Legend:

- ✅ **Supported today**
- 🟡 **Possible today**: the dependency already supports it, only Prima code/build changes are required
- 🔧 **Requires a custom native build**: libtorch exists upstream (PyTorch), but TorchSharp does not ship it; you would need to build and package LibTorchSharp yourself
- ❌ **Not possible** with current libtorch/TorchSharp
- — Hardware combination does not exist

| OS / Architecture | CPU | NVIDIA | Apple GPU | AMD GPU | Qualcomm GPU/NPU |
|---|---|---|---|---|---|
| **Linux x64** | ✅ | ✅ CUDA 12.8 | — | 🔧 ROCm | — |
| **Linux ARM64** | 🔧 | 🔧 CUDA (GH200, GB200, DGX Spark, Jetson) | — | ❌ | ❌ (CPU only, via 🔧) |
| **Linux x86 (32-bit)** | ❌ | ❌ | — | ❌ | — |
| **Windows x64** | ✅ | ✅ CUDA 12.8 | — | ❌ | — |
| **Windows ARM64** | 🟡 | — | — | — | ❌ Adreno / Hexagon (CPU 🟡) |
| **Windows x86 (32-bit)** | ❌ | ❌ | — | ❌ | — |
| **macOS ARM64 (Apple silicon)** | ✅ | — | 🟡 Metal (MPS), verified | — | — |
| **macOS x64 (Intel)** | ❌ | — | — | ❌ | — |

## Notes by Platform

### Linux x64 and Windows x64: NVIDIA

Supported today through `TorchSharp-cuda-linux` / `TorchSharp-cuda-windows` (libtorch 2.10.0, CUDA 12.8). CUDA 12.8 covers GPUs up to the Blackwell generation and requires a recent NVIDIA driver (R570 or later). Very old GPU generations may not be covered by the PyTorch CUDA 12.8 builds; check PyTorch's supported compute capabilities if you use older hardware.

### macOS on Apple silicon: Metal

TorchSharp has supported Apple's Metal Performance Shaders (MPS) backend since 0.102.0, and the `TorchSharp-cpu` package Prima already uses on macOS includes it. Prima's own `TransformerModel` was tested on MPS by forcing the device manually: a ~4.9M-parameter model trained 60 steps (loss 5.73 → 0.004) and generated text correctly, taking 4.8 s on MPS against 20.5 s on CPU (about 4.3× faster) on an Apple silicon Mac.

Prima does not use MPS today because `DeviceManager` only probes for CUDA. See [What Prima Needs to Change](#what-prima-needs-to-change).

### macOS on Intel

TorchSharp dropped Intel Mac support in 0.105.0 (libtorch no longer ships `osx-x64` binaries). Prima still references `TorchSharp-cpu` on any macOS host, so the build restores but should fail at runtime when loading native libraries. Supporting Intel Macs would require pinning an old TorchSharp release, which is not recommended.

### Windows on ARM64 (Snapdragon X and similar)

TorchSharp 0.107.0 added Windows ARM64 CPU support: the `TorchSharp` package includes a `win-arm64` shim and `libtorch-cpu-win-arm64` 2.10.0 is on NuGet. However, the `TorchSharp-cpu` meta-package does not pull it in, and Prima's project file selects `TorchSharp-cuda-windows` (x64 only) on every Windows host. Native ARM64 CPU training needs build changes. Until then, Prima can at best run as an emulated x64 process.

There is no libtorch training backend for Qualcomm Adreno GPUs or Hexagon NPUs, and NVIDIA GPUs are not available for Windows on ARM.

### Linux on ARM64

TorchSharp ships neither a `linux-arm64` shim nor a `linux-arm64` libtorch package. PyTorch does publish ARM64 libtorch builds (CPU and CUDA for server-class "SBSA" systems such as GH200 and DGX Spark; Jetson uses NVIDIA's JetPack-specific builds). Supporting this platform would require building LibTorchSharp from source against those libraries and packaging it, which means maintaining a native build pipeline. Contributing it upstream to TorchSharp may be the more sustainable route.

### AMD GPUs

- **Linux x64**: PyTorch publishes ROCm builds of libtorch; TorchSharp does not. A custom LibTorchSharp build against ROCm libtorch is feasible. Under ROCm, AMD GPUs appear as `cuda` devices, so Prima's existing CUDA code paths would largely work unchanged (GPU telemetry would not; see below).
- **Windows**: DirectML support for PyTorch (`torch-directml`) is Python-only, so there is no .NET path today.

### 32-bit x86

libtorch is not built for 32-bit platforms, so Prima cannot run on them.

## What Prima Needs to Change

These are the Prima-side blockers, independent of any TorchSharp release:

1. **Package selection by build host instead of target** (`src/Prima.Core/Prima.Core.csproj`). Packages are chosen with `IsOSPlatform(...)`, the OS of the machine running the build, with no regard to CPU architecture or the target runtime identifier. This breaks cross-publishing (e.g. building a Linux package on Windows) and prevents native Windows ARM64. Conditions should key off `$(RuntimeIdentifier)` / architecture, and `libtorch-cpu-win-arm64` should be referenced for `win-arm64`.
2. **CUDA-only device selection** (`src/Prima.Core/DeviceManager.cs`). `DevicePreference` offers only `Auto`, `Cuda`, and `Cpu`. Only `cuda.is_available()` is probed, "GPU in use" is equated with `DeviceType.CUDA`, and the minimum-memory check shells out to `nvidia-smi`. An `Mps` preference using `torch.mps_is_available()` is needed, and `Auto` should prefer CUDA, then MPS, then CPU.
3. **NVIDIA-only GPU telemetry** (`src/Prima.Core/GpuMonitor.cs`). All metrics come from `nvidia-smi`, and macOS returns "unavailable" outright, so the thermal/power protections in `SafetyMode` do nothing off NVIDIA. Per-platform providers are needed (e.g. `amd-smi`/`rocm-smi` for AMD; IOKit or `powermetrics` on macOS).
4. **RNG seeding** (`src/Prima.Core/RngUtilities.cs`) seeds the CPU and CUDA generators only.
5. **Hard-coded CUDA in the UI and CLI**:
   - Desktop device options (`TrainingViewModel.cs`, `SettingsViewModel.cs`, `AppSettings.cs`) list only Auto/CUDA/CPU, and `SettingsViewModel` assumes any GPU is CUDA.
   - The `--device` parsing in `Prima.Training`, `Prima.Inference`, and `Prima.FineTuning` accepts only `cuda`/`gpu`/`cpu`.

## Running Exported Models Elsewhere

Training and Prima's native inference are limited to the matrix above. Third-party runtimes for the GGUF and ONNX formats run on much more hardware:

| Runtime (format) | Accelerators |
|---|---|
| llama.cpp (GGUF) | CPU on x64 and ARM64 (Linux, Windows, macOS), CUDA, Metal, AMD ROCm/HIP, Vulkan (AMD, Intel, Qualcomm, NVIDIA), OpenCL (Qualcomm Adreno) |
| ONNX Runtime (ONNX) | CPU on x64 and ARM64, CUDA, DirectML (any DirectX 12 GPU on Windows: AMD, Intel, Qualcomm, NVIDIA), CoreML (Apple), QNN (Qualcomm Hexagon NPU) |

> [!NOTE]
> **Prima's exports load in these runtimes.** ONNX exports are standard ONNX models (verified in ONNX Runtime with all tokenizers), and GGUF exports use llama.cpp's `gpt2` architecture with an embedded vocabulary (verified in llama.cpp for the byte, character and BPE tokenizers; word-tokenizer models can't be exported to GGUF). Only the CPU backends were exercised in that verification. Remaining differences and limits: [Exporting Models → Known Limitations](MODEL_EXPORT.md#known-limitations).

So you can **train on CUDA (x64 Linux/Windows), or Metal (Apple silicon) once supported, then deploy the exported model almost anywhere**, including Windows on ARM, Linux on ARM, and AMD GPUs.

## Roadmap

Suggested order, from cheapest and most valuable to most expensive:

1. **Apple Metal (MPS)**: device manager, RNG, UI, and CLI changes. Verified to work with current dependencies.
2. **Package selection by target runtime, plus Windows ARM64 CPU**: project file changes. Also fixes cross-publishing.
3. **Cross-platform GPU telemetry**: a provider abstraction so `SafetyMode` works beyond NVIDIA.
4. **Custom native builds**: Linux ARM64 (CPU and CUDA) and Linux ROCm. Significant ongoing maintenance; consider contributing upstream to TorchSharp.
5. **Qualcomm and AMD on Windows**: serve these through the export path rather than native training.

## Verification Details

- Package contents and dependencies were checked on nuget.org for `TorchSharp` 0.107.0, `TorchSharp-cpu`, `TorchSharp-cuda-linux`, `TorchSharp-cuda-windows`, `libtorch-cpu` 2.10.0, and the per-platform `libtorch-*` packages. `libtorch-cpu-linux-arm64`, `libtorch-cuda-12.8-linux-arm64`, `TorchSharp-rocm`, and `libtorch-rocm-linux-x64` do not exist on nuget.org.
- TorchSharp release notes: Apple silicon/MPS in 0.102.0, Intel Mac removed in 0.105.0, libtorch 2.10.0 / CUDA 12.8 in 0.106.0, Windows ARM64 CPU in 0.107.0.
- MPS was exercised on an Apple silicon Mac (.NET 10 SDK, `net8.0` target) using `TorchSharp-cpu` 0.107.0 and Prima.Core's `TransformerModel`, with `DeviceManager.CurrentDevice` set to MPS by reflection.
- Not verified on hardware: Windows ARM64, Intel Macs, ROCm, and Linux ARM64 custom builds.

---

**Next:** [GPUs and Hardware Safety](GPU_DETECTION.md) · **See also:** [Exporting Models](MODEL_EXPORT.md) · [Roadmap](ROADMAP.md)
