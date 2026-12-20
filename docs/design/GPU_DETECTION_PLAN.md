# GPU Detection and Fallback Implementation Plan

> [!NOTE]
> **Historical design document.** This is the original implementation plan for GPU detection and CPU fallback, written before the code existed. It is kept for contributors and is **not** a description of current behavior. For how device selection and hardware safety work today, see [GPUs and Hardware Safety](../../GPU_DETECTION.md); for platform support, see [Platform Compatibility](../../COMPATIBILITY.md).


## Executive Summary

This document outlines a comprehensive plan to add **cross-platform GPU acceleration** to the Prima transformer language model solution, with safe fallback to CPU when GPU is unavailable.

**Key Features:**
- **Automatic OS Detection**: Conditional package references automatically include the correct CUDA backend (Windows or Linux) at build time
- **Runtime Device Selection**: TorchSharp automatically detects available GPUs and falls back to CPU if needed
- **Zero Code Changes for Cross-Platform**: The same C# code runs on Windows, Linux, and macOS without modification
- **User Override**: CLI arguments allow forcing CPU or GPU mode regardless of detection
- **Hardware Visibility**: All applications display current device configuration at startup
- **Device Info Command**: CLI applications support `--device-info` to test and display hardware without running operations

The implementation leverages TorchSharp's native device management while adding robust detection, configuration, and error handling through a new `DeviceManager` class.

---

## Table of Contents

1. [Current State Analysis](#1-current-state-analysis)
2. [GPU Backend Options](#2-gpu-backend-options)
3. [Architecture Overview](#3-architecture-overview)
4. [Implementation Plan](#4-implementation-plan)
5. [Project-by-Project Changes](#5-project-by-project-changes)
6. [Safety Considerations](#6-safety-considerations)
7. [Testing Strategy](#7-testing-strategy)
8. [Rollback Plan](#8-rollback-plan)

**Appendices:**
- [Appendix A: TorchSharp Device API Reference](#appendix-a-torchsharp-device-api-reference)
- [Appendix B: Expected Performance Improvements](#appendix-b-expected-performance-improvements)
- [Appendix C: Common Issues and Solutions](#appendix-c-common-issues-and-solutions)
- [Appendix D: CI/CD and Cross-Platform Build Configuration](#appendix-d-cicd-and-cross-platform-build-configuration)

---

## 1. Current State Analysis

### 1.1 Solution Structure

| Project | Type | Purpose |
|---------|------|---------|
| Prima.Core | Class Library | Core transformer implementation |
| Prima.Training | Console App | Training CLI |
| Prima.Inference | Console App | Inference CLI |
| Prima.FineTuning | Console App | Fine-tuning CLI |
| Test | Console App | Interactive REPL |
| Test.Automated | Test Project | Automated tests |

### 1.2 Current Dependencies

```xml
<!-- Prima.Core.csproj - Current State -->
<PackageReference Include="TorchSharp" Version="0.103.0" />
<PackageReference Include="TorchSharp-cpu" Version="0.103.0" />
```

**Critical Finding**: The solution currently uses `TorchSharp-cpu` exclusively, meaning NO GPU acceleration is available.

### 1.3 Files Requiring Modification

| File | Priority | Reason |
|------|----------|--------|
| `Prima.Core.csproj` | CRITICAL | Add GPU backend packages |
| `DeviceManager.cs` | CRITICAL | NEW - Device detection/selection |
| `TransformerModel.cs` | CRITICAL | Device placement for model |
| `LanguageModel.cs` | HIGH | Device selection and tensor placement |
| `MultiHeadAttention.cs` | MEDIUM | Already has `device:` - needs verification |
| `TransformerBlock.cs` | MEDIUM | Ensure device consistency |
| `FeedForward.cs` | MEDIUM | Ensure device consistency |
| `ModelConfiguration.cs` | LOW | Add device preference setting |
| `Prima.Training/Program.cs` | LOW | Add device CLI argument |
| `Prima.Inference/Program.cs` | LOW | Add device CLI argument |
| `Prima.FineTuning/Program.cs` | LOW | Add device CLI argument |
| `Test/Program.cs` | LOW | Add device selection option |

---

## 2. GPU Backend Options

### 2.1 Available TorchSharp GPU Backends

| Backend | Package | Supported Hardware | Platform |
|---------|---------|-------------------|----------|
| CUDA 11.8 | `TorchSharp-cuda-11-8` | NVIDIA GPUs (Pascal+) | Windows, Linux |
| CUDA 12.1 | `TorchSharp-cuda-12-1` | NVIDIA GPUs (Pascal+) | Windows, Linux |
| DirectML | `libtorch-cuda-12.1-win-x64` + DirectML | Intel, AMD, NVIDIA (Windows) | Windows only |
| ROCm | `TorchSharp-gpu` | AMD GPUs | Linux only |

### 2.2 Recommended Approach: Multi-Backend Support

For maximum compatibility, implement a **priority-based fallback chain**:

```
1. CUDA (if NVIDIA GPU detected)
   ↓ (fallback)
2. CPU (always available)
```

**Note**: DirectML support in TorchSharp is limited. ROCm is Linux-only. CUDA provides the best Windows/Linux experience for NVIDIA hardware.

### 2.3 Package Strategy

TorchSharp provides platform-specific native library packages. The recommended approach is to use **conditional package references** that automatically select the correct backend based on the operating system at build/restore time.

#### Option A: Conditional References (Recommended)

```xml
<ItemGroup>
  <!-- Core TorchSharp library (always required) -->
  <PackageReference Include="TorchSharp" Version="0.103.0" />

  <!-- CPU backend (always included as fallback) -->
  <PackageReference Include="TorchSharp-cpu" Version="0.103.0" />
</ItemGroup>

<!-- Windows CUDA support -->
<ItemGroup Condition="$([MSBuild]::IsOSPlatform('Windows'))">
  <PackageReference Include="TorchSharp-cuda-windows" Version="0.103.0" />
</ItemGroup>

<!-- Linux CUDA support -->
<ItemGroup Condition="$([MSBuild]::IsOSPlatform('Linux'))">
  <PackageReference Include="TorchSharp-cuda-linux" Version="0.103.0" />
</ItemGroup>
```

#### Option B: Include All Backends (Simplest, Larger Size)

```xml
<ItemGroup>
  <PackageReference Include="TorchSharp" Version="0.103.0" />
  <PackageReference Include="TorchSharp-cpu" Version="0.103.0" />
  <PackageReference Include="TorchSharp-cuda-windows" Version="0.103.0" />
  <PackageReference Include="TorchSharp-cuda-linux" Version="0.103.0" />
</ItemGroup>
```

With Option B, the .NET runtime automatically loads only the native libraries compatible with the current OS. Unused platform packages are ignored at runtime.

#### Option C: Runtime Identifier-Based (For Publishing)

For self-contained deployments targeting specific platforms:

```xml
<ItemGroup>
  <PackageReference Include="TorchSharp" Version="0.103.0" />
  <PackageReference Include="TorchSharp-cpu" Version="0.103.0" />
</ItemGroup>

<!-- When publishing for Windows -->
<ItemGroup Condition="$(RuntimeIdentifier.StartsWith('win'))">
  <PackageReference Include="TorchSharp-cuda-windows" Version="0.103.0" />
</ItemGroup>

<!-- When publishing for Linux -->
<ItemGroup Condition="$(RuntimeIdentifier.StartsWith('linux'))">
  <PackageReference Include="TorchSharp-cuda-linux" Version="0.103.0" />
</ItemGroup>
```

**Recommended**: **Option A** for development (automatic OS detection) or **Option B** for maximum portability (works everywhere without rebuild).

### 2.4 How TorchSharp Backend Selection Works

TorchSharp automatically selects the appropriate backend at runtime:

```
Application Start
       │
       ▼
┌──────────────────────────────────┐
│  TorchSharp Initialization       │
│  (Automatic - no code needed)    │
└──────────────────────────────────┘
       │
       ▼
┌──────────────────────────────────┐
│  1. Detect Operating System      │
│     - Windows → look for win libs│
│     - Linux → look for linux libs│
└──────────────────────────────────┘
       │
       ▼
┌──────────────────────────────────┐
│  2. Check for CUDA Libraries     │
│     - Look for libtorch CUDA     │
│     - Check NVIDIA driver        │
│     - Verify CUDA toolkit        │
└──────────────────────────────────┘
       │
       ├─── CUDA Available ───┐
       │                      ▼
       │         ┌─────────────────────┐
       │         │ Load CUDA Backend   │
       │         │ torch.cuda.is_available() = true │
       │         └─────────────────────┘
       │
       └─── CUDA Not Available ───┐
                                  ▼
                    ┌─────────────────────┐
                    │ Load CPU Backend    │
                    │ torch.cuda.is_available() = false │
                    └─────────────────────┘
```

**Key Point**: You don't need to write code to select Windows vs Linux backends. TorchSharp handles this automatically based on which native libraries are available. Your code only needs to check `torch.cuda.is_available()` to know if GPU acceleration is possible.

---

## 3. Architecture Overview

### 3.1 Device Management Flow

```
┌─────────────────────────────────────────────────────────────┐
│                    Application Startup                       │
└─────────────────────────────────────────────────────────────┘
                              │
                              ▼
┌─────────────────────────────────────────────────────────────┐
│                   DeviceManager.Initialize()                 │
│  ┌─────────────────────────────────────────────────────┐    │
│  │ 1. Check user preference (config/CLI)               │    │
│  │ 2. If "auto" or "cuda":                             │    │
│  │    a. Check torch.cuda.is_available()               │    │
│  │    b. Validate GPU memory sufficient                │    │
│  │    c. Test tensor creation on GPU                   │    │
│  │ 3. If GPU fails or "cpu" specified:                 │    │
│  │    a. Fall back to CPU                              │    │
│  │ 4. Log selected device                              │    │
│  └─────────────────────────────────────────────────────┘    │
└─────────────────────────────────────────────────────────────┘
                              │
                              ▼
┌─────────────────────────────────────────────────────────────┐
│              Model Initialization                            │
│  - TransformerModel created on selected device              │
│  - All submodules (attention, FFN) inherit device           │
│  - Embeddings placed on device                              │
└─────────────────────────────────────────────────────────────┘
                              │
                              ▼
┌─────────────────────────────────────────────────────────────┐
│              Training/Inference Loop                         │
│  - Input tensors moved to device                            │
│  - Forward/backward passes execute on device                │
│  - Outputs moved to CPU for processing if needed            │
└─────────────────────────────────────────────────────────────┘
```

### 3.2 DeviceManager Class Design

```csharp
// Prima.Core/DeviceManager.cs (NEW FILE)
public static class DeviceManager
{
    public enum DevicePreference
    {
        Auto,       // Try GPU first, fallback to CPU
        Cuda,       // Force CUDA (fail if unavailable)
        Cpu         // Force CPU
    }

    public static Device CurrentDevice { get; private set; }
    public static bool IsGpuAvailable { get; private set; }
    public static string DeviceDescription { get; private set; }

    public static void Initialize(DevicePreference preference = DevicePreference.Auto);
    public static Tensor ToDevice(Tensor tensor);
    public static void PrintDeviceInfo();
}
```

---

## 4. Implementation Plan

### Phase 1: Infrastructure (Foundation)

#### 4.1.1 Update Prima.Core.csproj

Replace the current package references with cross-platform GPU support:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net9.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>

  <!-- Core dependencies (all platforms) -->
  <ItemGroup>
    <PackageReference Include="TorchSharp" Version="0.103.0" />
    <PackageReference Include="TorchSharp-cpu" Version="0.103.0" />
  </ItemGroup>

  <!-- Windows CUDA support (automatically included when building on Windows) -->
  <ItemGroup Condition="$([MSBuild]::IsOSPlatform('Windows'))">
    <PackageReference Include="TorchSharp-cuda-windows" Version="0.103.0" />
  </ItemGroup>

  <!-- Linux CUDA support (automatically included when building on Linux) -->
  <ItemGroup Condition="$([MSBuild]::IsOSPlatform('Linux'))">
    <PackageReference Include="TorchSharp-cuda-linux" Version="0.103.0" />
  </ItemGroup>

</Project>
```

**How This Works**:

| Build Environment | Packages Restored |
|-------------------|-------------------|
| Windows | TorchSharp + TorchSharp-cpu + TorchSharp-cuda-windows |
| Linux | TorchSharp + TorchSharp-cpu + TorchSharp-cuda-linux |
| macOS | TorchSharp + TorchSharp-cpu (no CUDA on macOS) |

**Runtime Behavior**:
1. TorchSharp automatically loads the appropriate native libraries for the current OS
2. If CUDA libraries load successfully AND an NVIDIA GPU is detected, `torch.cuda.is_available()` returns `true`
3. If CUDA is unavailable for any reason, TorchSharp falls back to CPU automatically
4. Your code uses `DeviceManager` to explicitly control device selection

**Safety Notes**:
- Including both CPU and CUDA packages is safe - they don't conflict
- The CPU backend is always available as a fallback
- No code changes are needed between Windows and Linux - same binary works on both
- If you publish a self-contained app, only the platform-specific native libs are included

#### 4.1.2 Create DeviceManager.cs

```csharp
using TorchSharp;
using static TorchSharp.torch;

namespace Prima.Core;

/// <summary>
/// Manages GPU/CPU device selection with automatic detection and safe fallback.
/// </summary>
public static class DeviceManager
{
    private static bool _initialized = false;
    private static readonly object _lock = new();

    /// <summary>
    /// Device preference options.
    /// </summary>
    public enum DevicePreference
    {
        /// <summary>Automatically select best available device (GPU preferred).</summary>
        Auto,
        /// <summary>Force CUDA GPU usage (throws if unavailable).</summary>
        Cuda,
        /// <summary>Force CPU usage.</summary>
        Cpu
    }

    /// <summary>
    /// The currently active device for tensor operations.
    /// </summary>
    public static Device CurrentDevice { get; private set; } = CPU;

    /// <summary>
    /// Whether a CUDA-capable GPU is available.
    /// </summary>
    public static bool IsCudaAvailable { get; private set; } = false;

    /// <summary>
    /// Human-readable description of the current device.
    /// </summary>
    public static string DeviceDescription { get; private set; } = "CPU";

    /// <summary>
    /// GPU memory in bytes (0 if using CPU).
    /// </summary>
    public static long GpuMemoryBytes { get; private set; } = 0;

    /// <summary>
    /// Initialize device management. Safe to call multiple times.
    /// </summary>
    /// <param name="preference">Device preference setting.</param>
    /// <param name="minMemoryMb">Minimum GPU memory required in MB (default 512MB).</param>
    /// <returns>True if GPU is being used, false for CPU.</returns>
    public static bool Initialize(
        DevicePreference preference = DevicePreference.Auto,
        int minMemoryMb = 512)
    {
        lock (_lock)
        {
            if (_initialized)
                return CurrentDevice.type == DeviceType.CUDA;

            // Probe CUDA availability
            IsCudaAvailable = cuda.is_available();

            if (preference == DevicePreference.Cpu)
            {
                SetCpuDevice("User requested CPU");
                _initialized = true;
                return false;
            }

            if (!IsCudaAvailable)
            {
                if (preference == DevicePreference.Cuda)
                {
                    throw new InvalidOperationException(
                        "CUDA was explicitly requested but is not available. " +
                        "Ensure NVIDIA drivers and CUDA toolkit are installed.");
                }
                SetCpuDevice("CUDA not available");
                _initialized = true;
                return false;
            }

            // CUDA is available - verify it works
            try
            {
                // Test tensor creation on GPU
                using var testTensor = zeros(10, device: CUDA);
                using var result = testTensor + 1;

                // Check GPU memory
                var deviceProps = cuda.get_device_properties(0);
                GpuMemoryBytes = (long)deviceProps.total_memory;
                var memoryMb = GpuMemoryBytes / (1024 * 1024);

                if (memoryMb < minMemoryMb)
                {
                    if (preference == DevicePreference.Cuda)
                    {
                        throw new InvalidOperationException(
                            $"GPU has only {memoryMb}MB memory, minimum {minMemoryMb}MB required.");
                    }
                    SetCpuDevice($"Insufficient GPU memory ({memoryMb}MB < {minMemoryMb}MB)");
                    _initialized = true;
                    return false;
                }

                // GPU is good to use
                CurrentDevice = CUDA;
                DeviceDescription = $"CUDA GPU ({deviceProps.name}, {memoryMb}MB)";
                _initialized = true;
                return true;
            }
            catch (Exception ex) when (preference == DevicePreference.Auto)
            {
                SetCpuDevice($"GPU initialization failed: {ex.Message}");
                _initialized = true;
                return false;
            }
        }
    }

    private static void SetCpuDevice(string reason)
    {
        CurrentDevice = CPU;
        DeviceDescription = $"CPU (Reason: {reason})";
        GpuMemoryBytes = 0;
    }

    /// <summary>
    /// Move a tensor to the current device.
    /// </summary>
    public static Tensor ToDevice(Tensor tensor)
    {
        if (!_initialized)
            Initialize();

        return tensor.to(CurrentDevice);
    }

    /// <summary>
    /// Create a tensor on the current device.
    /// </summary>
    public static Tensor CreateTensor(long[] data, ScalarType dtype = ScalarType.Int64)
    {
        if (!_initialized)
            Initialize();

        return tensor(data, dtype: dtype, device: CurrentDevice);
    }

    /// <summary>
    /// Gets the current operating system name.
    /// </summary>
    public static string OperatingSystem =>
        System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(
            System.Runtime.InteropServices.OSPlatform.Windows) ? "Windows" :
        System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(
            System.Runtime.InteropServices.OSPlatform.Linux) ? "Linux" :
        System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(
            System.Runtime.InteropServices.OSPlatform.OSX) ? "macOS" : "Unknown";

    /// <summary>
    /// Print device information to console.
    /// </summary>
    public static void PrintDeviceInfo()
    {
        if (!_initialized)
            Initialize();

        Console.WriteLine($"Operating System: {OperatingSystem}");
        Console.WriteLine($"Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}");
        Console.WriteLine($"Device: {DeviceDescription}");
        Console.WriteLine($"CUDA Available: {IsCudaAvailable}");

        if (IsCudaAvailable)
        {
            Console.WriteLine($"CUDA Device Count: {cuda.device_count()}");
            if (CurrentDevice.type == DeviceType.CUDA)
            {
                Console.WriteLine($"GPU Memory: {GpuMemoryBytes / (1024 * 1024)}MB");
            }
        }
        else
        {
            Console.WriteLine("CUDA Backend: " + (OperatingSystem switch
            {
                "Windows" => "TorchSharp-cuda-windows (if installed)",
                "Linux" => "TorchSharp-cuda-linux (if installed)",
                "macOS" => "Not available (CUDA not supported on macOS)",
                _ => "Unknown"
            }));
        }
    }

    /// <summary>
    /// Reset initialization state (primarily for testing).
    /// </summary>
    internal static void Reset()
    {
        lock (_lock)
        {
            _initialized = false;
            CurrentDevice = CPU;
            DeviceDescription = "CPU";
            IsCudaAvailable = false;
            GpuMemoryBytes = 0;
        }
    }
}
```

---

### Phase 2: Model Layer Changes

#### 4.2.1 Update TransformerModel.cs

**Current constructor signature** (approximate):
```csharp
public TransformerModel(ModelConfiguration config)
```

**Updated implementation**:

```csharp
// Add to constructor
public TransformerModel(ModelConfiguration config) : base("TransformerModel")
{
    _config = config;

    // Ensure device is initialized
    DeviceManager.Initialize();
    var device = DeviceManager.CurrentDevice;

    // Create all layers on the target device
    _tokenEmbedding = Embedding(config.VocabularySize, config.EmbeddingDimension);
    _positionEmbedding = Embedding(config.ContextSize, config.EmbeddingDimension);

    // Create transformer blocks
    var blocks = new List<TransformerBlock>();
    for (int i = 0; i < config.NumberOfBlocks; i++)
    {
        blocks.Add(new TransformerBlock(config));
    }
    _blocks = ModuleList(blocks.ToArray());

    _layerNorm = LayerNorm(config.EmbeddingDimension);
    _outputProjection = Linear(config.EmbeddingDimension, config.VocabularySize);
    _dropout = Dropout(config.DropoutRate);

    // Move entire model to device
    this.to(device);

    RegisterComponents();
}
```

**Add device property**:
```csharp
/// <summary>
/// The device this model is running on.
/// </summary>
public Device Device => DeviceManager.CurrentDevice;
```

#### 4.2.2 Update forward() Method

```csharp
public override Tensor forward(Tensor x)
{
    // Ensure input is on correct device
    if (x.device != DeviceManager.CurrentDevice)
    {
        x = x.to(DeviceManager.CurrentDevice);
    }

    var batchSize = x.shape[0];
    var seqLen = x.shape[1];

    // Create position indices on correct device
    using var positions = arange(seqLen, dtype: ScalarType.Int64, device: DeviceManager.CurrentDevice)
        .unsqueeze(0)
        .expand(batchSize, seqLen);

    // ... rest of forward pass unchanged
}
```

#### 4.2.3 Update MultiHeadAttention.cs

The file already uses `device: x.device` for mask creation - verify this pattern is consistent:

```csharp
// Current (good):
Tensor mask = ones(seqLen, seqLen, dtype: ScalarType.Bool, device: x.device).triu(1);

// Ensure all other tensor creations follow this pattern
```

#### 4.2.4 Update FeedForward.cs

No tensor creation in this module typically, but verify device consistency in constructor if any:

```csharp
public FeedForward(ModelConfiguration config) : base("FeedForward")
{
    _linear1 = Linear(config.EmbeddingDimension, config.FeedForwardDimension);
    _linear2 = Linear(config.FeedForwardDimension, config.EmbeddingDimension);
    _dropout = Dropout(config.DropoutRate);

    // Note: Device placement handled by parent TransformerModel.to(device)
    RegisterComponents();
}
```

---

### Phase 3: Training/Inference Changes

#### 4.3.1 Update LanguageModel.cs

**Initialize method**:
```csharp
public void Initialize()
{
    // Initialize device first
    DeviceManager.Initialize(_config.DevicePreference);
    DeviceManager.PrintDeviceInfo();

    // Create model (will be placed on correct device)
    _model = new TransformerModel(_config);

    // ... rest of initialization
}
```

**Train method - batch tensor creation**:
```csharp
// Current:
Tensor inputs = tensor(batch.Inputs, dtype: ScalarType.Int64);
Tensor targets = tensor(batch.Targets, dtype: ScalarType.Int64);

// Updated:
Tensor inputs = tensor(batch.Inputs, dtype: ScalarType.Int64, device: DeviceManager.CurrentDevice);
Tensor targets = tensor(batch.Targets, dtype: ScalarType.Int64, device: DeviceManager.CurrentDevice);
```

**Load method**:
```csharp
public static LanguageModel Load(string path)
{
    // Initialize device before loading
    DeviceManager.Initialize();

    var metadata = ModelSerializer.LoadMetadata(path);
    var model = new LanguageModel(metadata.Configuration);
    model.Initialize();

    // Load weights and move to device
    model._model.load(Path.Combine(path, "model.pt"));
    model._model.to(DeviceManager.CurrentDevice);

    return model;
}
```

#### 4.3.2 Update ModelConfiguration.cs

```csharp
public class ModelConfiguration
{
    // ... existing properties ...

    /// <summary>
    /// Device preference for training/inference.
    /// Default: Auto (use GPU if available, fallback to CPU).
    /// </summary>
    public DeviceManager.DevicePreference DevicePreference { get; set; }
        = DeviceManager.DevicePreference.Auto;

    /// <summary>
    /// Minimum GPU memory required in MB. If GPU has less, falls back to CPU.
    /// Default: 512MB.
    /// </summary>
    public int MinimumGpuMemoryMb { get; set; } = 512;
}
```

---

### Phase 4: CLI Updates

All CLI applications now support:
1. **`--device=auto|cuda|cpu`** - Select device preference for the operation
2. **`--device-info`** - Display hardware configuration and exit (without running the main operation)
3. **Startup device display** - Shows current device during normal operation

#### 4.4.1 Prima.Training/Program.cs

**Usage Examples:**
```bash
# Display hardware information and exit
Prima.Training --device-info

# Test with specific device preference
Prima.Training --device-info --device=cuda
Prima.Training --device-info --device=cpu

# Normal training (shows device info at startup)
Prima.Training MyModel ./data ./model.bin --device=auto
Prima.Training MyModel ./data ./model.bin --device=cuda
Prima.Training MyModel ./data ./model.bin --device=cpu
```

**Sample `--device-info` Output:**
```
Prima Transformer Training
==========================

Hardware Configuration:
=======================
Operating System: Windows
Runtime: .NET 9.0.0
Device: CUDA GPU (Device 0 of 1)
CUDA Available: True
CUDA Device Count: 1

Training will use: CUDA GPU (Device 0 of 1)
```

**Sample Normal Operation Output:**
```
Prima Transformer Training
==========================

Model Name: MyModel
Input Directory: ./data
Output Path: ./model.bin

Hardware:
  Device: CUDA GPU (Device 0 of 1)
  CUDA Available: True

Initializing training for 'MyModel'...
  Device: CUDA GPU (Device 0 of 1)
  ...
```

#### 4.4.2 Prima.Inference/Program.cs

Same pattern as Training. Example:
```bash
Prima.Inference --device-info
Prima.Inference ./model.bin "Hello world" --device=cuda
```

#### 4.4.3 Prima.FineTuning/Program.cs

Same pattern as Training. Example:
```bash
Prima.FineTuning --device-info
Prima.FineTuning ./base.bin ./data ./finetuned.bin --device=cuda
```

#### 4.4.4 Test/Program.cs (Interactive Console)

**Startup Display:**
The interactive console now displays hardware configuration at startup:
```
Prima Interactive Test Console
==============================

Hardware Configuration:
  Device: CPU (Reason: CUDA not available)
  CUDA Available: False

Type '?' for help, 'q' to quit.
```

**New Commands:**
```
device       - Interactive device selection menu
deviceinfo   - Display detailed hardware information
config device=auto|cuda|cpu - Set device preference via config
```

**Device Selection Menu:**
```
Command: device

Select device:
  1. Auto (GPU if available, fallback to CPU)
  2. CUDA (GPU required)
  3. CPU

Choice [1]:
```

#### 4.4.5 Test.Automated/Program.cs

The automated test suite displays hardware configuration at startup before running tests:
```
Prima Automated Test Suite
==========================

Test Directory: ./TestData
Skip Cleanup: False
Started: 2025-12-03 12:00:00

Hardware Configuration:
  Device: CPU (Reason: CUDA not available)
  CUDA Available: False
```

This ensures test results clearly indicate which hardware was used during testing.

---

## 5. Project-by-Project Changes

### 5.1 Prima.Core

| File | Change Type | Description |
|------|-------------|-------------|
| `Prima.Core.csproj` | Modify | Add conditional TorchSharp-cuda-windows/linux package references |
| `DeviceManager.cs` | Create | New static class for cross-platform device management |
| `TransformerModel.cs` | Modify | Add device initialization in constructor; update forward() |
| `LanguageModel.cs` | Modify | Initialize DeviceManager; update tensor creation in Train() |
| `MultiHeadAttention.cs` | Verify | Confirm device: x.device pattern is used correctly |
| `TransformerBlock.cs` | Verify | No changes expected |
| `FeedForward.cs` | Verify | No changes expected |
| `ModelConfiguration.cs` | Modify | Add DevicePreference property |

### 5.2 Prima.Training

| File | Change Type | Description |
|------|-------------|-------------|
| `Program.cs` | Modify | Add `--device` CLI argument, `--device-info` flag, and startup device display |

### 5.3 Prima.Inference

| File | Change Type | Description |
|------|-------------|-------------|
| `Program.cs` | Modify | Add `--device` CLI argument, `--device-info` flag, and startup device display |

### 5.4 Prima.FineTuning

| File | Change Type | Description |
|------|-------------|-------------|
| `Program.cs` | Modify | Add `--device` CLI argument, `--device-info` flag, and startup device display |

### 5.5 Test

| File | Change Type | Description |
|------|-------------|-------------|
| `Program.cs` | Modify | Add startup device display, `device` command, `deviceinfo` command, and `config device=` setting |

### 5.6 Test.Automated

| File | Change Type | Description |
|------|-------------|-------------|
| `Program.cs` | Modify | Add startup device display and DeviceManager tests |

---

## 6. Safety Considerations

### 6.1 Defensive Coding Practices

#### 6.1.1 Never Assume GPU Availability
```csharp
// WRONG - Assumes CUDA
var tensor = zeros(10, device: CUDA);

// CORRECT - Uses managed device
var tensor = zeros(10, device: DeviceManager.CurrentDevice);
```

#### 6.1.2 Handle Device Mismatches
```csharp
public override Tensor forward(Tensor x)
{
    // Always verify and correct device placement
    if (x.device.type != DeviceManager.CurrentDevice.type)
    {
        x = x.to(DeviceManager.CurrentDevice);
    }
    // ...
}
```

#### 6.1.3 Graceful Degradation
```csharp
try
{
    DeviceManager.Initialize(DevicePreference.Cuda);
}
catch (InvalidOperationException ex)
{
    Console.WriteLine($"Warning: {ex.Message}");
    Console.WriteLine("Falling back to CPU...");
    DeviceManager.Initialize(DevicePreference.Cpu);
}
```

### 6.2 Memory Management

#### 6.2.1 Dispose Tensors Properly
```csharp
// GPU memory is limited - always dispose intermediate tensors
using var intermediate = SomeOperation(input);
using var result = AnotherOperation(intermediate);
return result.clone(); // Clone if returning, original disposed
```

#### 6.2.2 Batch Size Adaptation
```csharp
// Reduce batch size if GPU memory is limited
if (DeviceManager.GpuMemoryBytes > 0)
{
    var memoryMb = DeviceManager.GpuMemoryBytes / (1024 * 1024);
    if (memoryMb < 2048) // Less than 2GB
    {
        config.BatchSize = Math.Min(config.BatchSize, 16);
    }
    if (memoryMb < 1024) // Less than 1GB
    {
        config.BatchSize = Math.Min(config.BatchSize, 8);
    }
}
```

### 6.3 Error Handling Strategy

| Scenario | Behavior | User Notification |
|----------|----------|-------------------|
| CUDA not installed | Fallback to CPU | Console warning |
| GPU out of memory | Fallback to CPU | Console warning with suggestion to reduce batch size |
| GPU driver crash | Throw exception | Clear error message |
| Model too large for GPU | Fallback to CPU | Console warning |
| User forces CUDA but unavailable | Throw exception | Clear error message |

### 6.4 Thread Safety

```csharp
// DeviceManager uses locking for thread-safe initialization
private static readonly object _lock = new();

public static bool Initialize(...)
{
    lock (_lock)
    {
        if (_initialized)
            return CurrentDevice.type == DeviceType.CUDA;
        // ...
    }
}
```

### 6.5 Serialization Safety

When saving/loading models, device placement is handled:

```csharp
// Saving - always save from CPU for compatibility
public void Save(string path)
{
    // Move to CPU before saving for maximum compatibility
    _model.to(CPU);
    _model.save(Path.Combine(path, "model.pt"));
    // Move back to original device
    _model.to(DeviceManager.CurrentDevice);
}

// Loading - place on current device after load
public void Load(string path)
{
    _model.load(Path.Combine(path, "model.pt"));
    _model.to(DeviceManager.CurrentDevice);
}
```

---

## 7. Testing Strategy

### 7.1 Unit Tests

```csharp
// Test.Automated/DeviceManagerTests.cs
[TestClass]
public class DeviceManagerTests
{
    [TestInitialize]
    public void Setup()
    {
        DeviceManager.Reset();
    }

    [TestMethod]
    public void Initialize_Auto_DoesNotThrow()
    {
        // Should never throw with Auto preference
        DeviceManager.Initialize(DeviceManager.DevicePreference.Auto);
        Assert.IsNotNull(DeviceManager.CurrentDevice);
    }

    [TestMethod]
    public void Initialize_Cpu_AlwaysUsesCpu()
    {
        DeviceManager.Initialize(DeviceManager.DevicePreference.Cpu);
        Assert.AreEqual(DeviceType.CPU, DeviceManager.CurrentDevice.type);
    }

    [TestMethod]
    public void Initialize_Cuda_ThrowsWhenUnavailable()
    {
        if (DeviceManager.IsCudaAvailable)
        {
            Assert.Inconclusive("CUDA is available, cannot test unavailable scenario");
        }

        Assert.ThrowsException<InvalidOperationException>(() =>
            DeviceManager.Initialize(DeviceManager.DevicePreference.Cuda));
    }

    [TestMethod]
    public void ToDevice_MovesTensorCorrectly()
    {
        DeviceManager.Initialize(DeviceManager.DevicePreference.Auto);
        using var tensor = torch.zeros(10);
        using var moved = DeviceManager.ToDevice(tensor);
        Assert.AreEqual(DeviceManager.CurrentDevice.type, moved.device.type);
    }
}
```

### 7.2 Integration Tests

```csharp
[TestClass]
public class GpuFallbackTests
{
    [TestMethod]
    public void Training_WorksOnCpu()
    {
        var config = new ModelConfiguration
        {
            DevicePreference = DeviceManager.DevicePreference.Cpu
        };
        var model = new LanguageModel(config);
        model.Initialize();

        // Should complete without error
        model.Train("test_data", epochs: 1);
    }

    [TestMethod]
    public void Training_WorksOnGpu_WhenAvailable()
    {
        DeviceManager.Reset();
        if (!torch.cuda.is_available())
        {
            Assert.Inconclusive("CUDA not available");
        }

        var config = new ModelConfiguration
        {
            DevicePreference = DeviceManager.DevicePreference.Cuda
        };
        var model = new LanguageModel(config);
        model.Initialize();

        // Should complete without error
        model.Train("test_data", epochs: 1);
    }

    [TestMethod]
    public void Inference_WorksOnBothDevices()
    {
        // Test CPU
        var cpuConfig = new ModelConfiguration
        {
            DevicePreference = DeviceManager.DevicePreference.Cpu
        };
        var cpuModel = new LanguageModel(cpuConfig);
        cpuModel.Initialize();
        var cpuOutput = cpuModel.Generate("Hello", 10);
        Assert.IsNotNull(cpuOutput);

        // Test GPU if available
        DeviceManager.Reset();
        if (torch.cuda.is_available())
        {
            var gpuConfig = new ModelConfiguration
            {
                DevicePreference = DeviceManager.DevicePreference.Cuda
            };
            var gpuModel = new LanguageModel(gpuConfig);
            gpuModel.Initialize();
            var gpuOutput = gpuModel.Generate("Hello", 10);
            Assert.IsNotNull(gpuOutput);
        }
    }
}
```

### 7.3 Manual Testing Checklist

**Device Info Command (`--device-info`):**
- [ ] Run `Prima.Training --device-info` - should display hardware info and exit
- [ ] Run `Prima.Inference --device-info` - should display hardware info and exit
- [ ] Run `Prima.FineTuning --device-info` - should display hardware info and exit
- [ ] Run `Prima.Training --device-info --device=cuda` on CPU machine - should fail with clear error
- [ ] Run `Prima.Training --device-info --device=cpu` on GPU machine - should show CPU selected
- [ ] Verify output includes: OS, Runtime, Device description, CUDA availability

**Startup Device Display:**
- [ ] Run Test interactive console - should show "Hardware Configuration" at startup
- [ ] Run Test.Automated - should show "Hardware Configuration" before tests
- [ ] Run Prima.Training with valid args - should show "Hardware:" section before training
- [ ] Run Prima.Inference with valid args - should show "Hardware:" section before inference
- [ ] Run Prima.FineTuning with valid args - should show "Hardware:" section before fine-tuning

**Basic Functionality:**
- [ ] Run training on CPU-only machine - should work
- [ ] Run training on NVIDIA GPU machine - should use GPU
- [ ] Run training with `--device=cpu` on GPU machine - should use CPU
- [ ] Run training with `--device=cuda` on CPU machine - should fail with clear error
- [ ] Run inference on model trained on GPU, using CPU - should work
- [ ] Run inference on model trained on CPU, using GPU - should work
- [ ] Test with low GPU memory (reduce batch size automatically)
- [ ] Test model save/load across device types
- [ ] Verify no memory leaks during training (monitor GPU memory)

**Interactive Test Console Commands:**
- [ ] Run `device` command - should show device selection menu
- [ ] Run `deviceinfo` command - should display detailed hardware info
- [ ] Run `config device=cuda` - should update device preference
- [ ] Run `config` - should show current device preference in configuration

**Cross-Platform Testing:**
- [ ] Build on Windows - should restore TorchSharp-cuda-windows
- [ ] Build on Linux - should restore TorchSharp-cuda-linux
- [ ] Build on macOS - should skip CUDA packages (CPU only)
- [ ] Run Windows-built binary on Windows with GPU - should detect CUDA
- [ ] Run Linux-built binary on Linux with GPU - should detect CUDA
- [ ] Verify `DeviceManager.PrintDeviceInfo()` shows correct OS
- [ ] Train model on Windows, load on Linux (and vice versa) - should work
- [ ] Publish self-contained for win-x64 - verify only Windows native libs included
- [ ] Publish self-contained for linux-x64 - verify only Linux native libs included

---

## 8. Rollback Plan

### 8.1 If GPU Implementation Causes Issues

1. **Immediate Rollback**: Revert Prima.Core.csproj to remove CUDA packages:
   ```xml
   <!-- Remove these conditional ItemGroups -->
   <ItemGroup Condition="$([MSBuild]::IsOSPlatform('Windows'))">
     <PackageReference Include="TorchSharp-cuda-windows" Version="0.103.0" />
   </ItemGroup>
   <ItemGroup Condition="$([MSBuild]::IsOSPlatform('Linux'))">
     <PackageReference Include="TorchSharp-cuda-linux" Version="0.103.0" />
   </ItemGroup>
   ```

2. **Force CPU Mode**: If DeviceManager exists but has bugs:
   ```csharp
   // At application start
   DeviceManager.Initialize(DeviceManager.DevicePreference.Cpu);
   ```

3. **Full Rollback**: Revert all changes and restore original files from git.

### 8.2 Version Control Strategy

1. Create a feature branch: `feature/gpu-acceleration`
2. Implement in phases with separate commits:
   - Commit 1: Add DeviceManager.cs
   - Commit 2: Update Prima.Core.csproj
   - Commit 3: Update TransformerModel.cs
   - Commit 4: Update LanguageModel.cs
   - Commit 5: Update CLI programs
   - Commit 6: Add tests
3. Test each commit independently
4. Create PR with full test results
5. Merge only after GPU and CPU tests pass

---

## Appendix A: TorchSharp Device API Reference

```csharp
// Check CUDA availability
bool available = torch.cuda.is_available();
int deviceCount = torch.cuda.device_count();

// Device constants
Device cpu = torch.CPU;      // or DeviceType.CPU
Device cuda = torch.CUDA;    // or DeviceType.CUDA, CUDA:0

// Tensor device operations
Tensor t = torch.zeros(10, device: torch.CUDA);
Tensor moved = t.to(torch.CPU);
DeviceType type = t.device.type;

// Module device operations
model.to(torch.CUDA);        // Move all parameters
model.cuda();                // Shorthand for to(CUDA)
model.cpu();                 // Shorthand for to(CPU)

// GPU properties
var props = torch.cuda.get_device_properties(0);
string name = props.name;
ulong memory = props.total_memory;
```

## Appendix B: Expected Performance Improvements

| Operation | CPU Time | GPU Time (RTX 3080) | Speedup |
|-----------|----------|---------------------|---------|
| Forward pass (batch=32) | ~100ms | ~2ms | 50x |
| Backward pass (batch=32) | ~300ms | ~5ms | 60x |
| Full training step | ~400ms | ~7ms | 57x |
| Inference (1 token) | ~5ms | ~0.1ms | 50x |
| Training 10 epochs (10KB file) | ~30 min | ~30 sec | 60x |

**Note**: Actual speedups depend on specific hardware and model configuration.

## Appendix C: Common Issues and Solutions

| Issue | Cause | Solution |
|-------|-------|----------|
| "CUDA out of memory" | Batch size too large | Reduce BatchSize in config |
| "CUDA driver version insufficient" | Old NVIDIA driver | Update GPU drivers |
| "No CUDA GPUs are available" | GPU not detected | Verify NVIDIA drivers installed |
| Slow first training step | CUDA kernel compilation | Normal - subsequent steps faster |
| Model produces different results on CPU vs GPU | Floating point differences | Expected - use tolerance in comparisons |
| Memory leak during training | Tensors not disposed | Add using statements |

## Appendix D: CI/CD and Cross-Platform Build Configuration

### GitHub Actions Example

```yaml
name: Build and Test

on: [push, pull_request]

jobs:
  build-windows:
    runs-on: windows-latest
    steps:
      - uses: actions/checkout@v4
      - name: Setup .NET
        uses: actions/setup-dotnet@v4
        with:
          dotnet-version: '9.0.x'
      - name: Restore dependencies
        run: dotnet restore
        # Will restore TorchSharp-cuda-windows on Windows runner
      - name: Build
        run: dotnet build --no-restore
      - name: Test (CPU only - no GPU on GitHub runners)
        run: dotnet test --no-build
        env:
          FORCE_CPU: true  # Custom env var to force CPU in tests

  build-linux:
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4
      - name: Setup .NET
        uses: actions/setup-dotnet@v4
        with:
          dotnet-version: '9.0.x'
      - name: Restore dependencies
        run: dotnet restore
        # Will restore TorchSharp-cuda-linux on Linux runner
      - name: Build
        run: dotnet build --no-restore
      - name: Test (CPU only)
        run: dotnet test --no-build
        env:
          FORCE_CPU: true

  # Optional: Test with actual GPU (requires self-hosted runner with GPU)
  test-gpu:
    runs-on: self-hosted  # Must have NVIDIA GPU
    needs: [build-windows, build-linux]
    if: github.event_name == 'push' && github.ref == 'refs/heads/main'
    steps:
      - uses: actions/checkout@v4
      - name: Setup .NET
        uses: actions/setup-dotnet@v4
        with:
          dotnet-version: '9.0.x'
      - name: Verify GPU
        run: nvidia-smi
      - name: Run GPU Tests
        run: dotnet test --filter "Category=GPU"
```

### Publishing for Multiple Platforms

```bash
# Publish for Windows x64 (includes TorchSharp-cuda-windows)
dotnet publish -c Release -r win-x64 --self-contained true

# Publish for Linux x64 (includes TorchSharp-cuda-linux)
dotnet publish -c Release -r linux-x64 --self-contained true

# Publish framework-dependent (smaller, requires .NET runtime)
dotnet publish -c Release
```

### Docker Support (Linux)

```dockerfile
# Dockerfile for GPU-enabled container
FROM mcr.microsoft.com/dotnet/runtime:9.0 AS base

# For GPU support, use NVIDIA base image
FROM nvidia/cuda:12.1.0-runtime-ubuntu22.04 AS gpu-base
RUN apt-get update && apt-get install -y dotnet-runtime-9.0

FROM gpu-base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Prima.Training.dll"]

# Run with: docker run --gpus all prima-training
```

### Environment Variable Override

The DeviceManager can optionally check environment variables for CI/CD:

```csharp
// Add to DeviceManager.Initialize()
var forceCpu = Environment.GetEnvironmentVariable("FORCE_CPU");
if (forceCpu == "true" || forceCpu == "1")
{
    SetCpuDevice("Forced by FORCE_CPU environment variable");
    _initialized = true;
    return false;
}
```
