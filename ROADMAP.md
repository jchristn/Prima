# Roadmap

**What this covers:** what has shipped, the planned work on Prima's training and fine-tuning engine in phases, and where platform support is headed.
**Who it's for:** contributors and anyone deciding whether Prima fits their plans. SaaS concerns (authentication, billing, uploads) are out of scope; this roadmap focuses on a SaaS-ready core.

## Contents

- [Done So Far](#done-so-far)
- [Phase 1: Reliability and Reproducibility](#phase-1-reliability-and-reproducibility)
- [Phase 2: Evaluation and Model Selection](#phase-2-evaluation-and-model-selection)
- [Phase 3: Data Pipeline and Throughput](#phase-3-data-pipeline-and-throughput)
- [Phase 4: Optimization and Stability](#phase-4-optimization-and-stability)
- [Phase 5: Fine-Tuning Features](#phase-5-fine-tuning-features)
- [Phase 6: Observability and Diagnostics](#phase-6-observability-and-diagnostics)
- [Phase 7: Platform Support](#phase-7-platform-support)
- [Suggested Implementation Order](#suggested-implementation-order)
- [Notes on Integration with the Current Codebase](#notes-on-integration-with-the-current-codebase)

---

## Done So Far

- **Hardware safety everywhere.** A vendor-neutral `SafetyGovernor` (NVIDIA, AMD, Linux sysfs, macOS thermal pressure and Windows telemetry) throttles, pauses, checkpoints and stops training, fine-tuning and generation, writes thermal logs, applies power limits where permitted, and enforces inference rate limits and timeouts. See [Hardware Safety](GPU_DETECTION.md#hardware-safety).
- **Standard exports.** ONNX exports are standard ONNX models that run in ONNX Runtime, and GGUF exports run in llama.cpp (`gpt2` architecture). Remaining limits: [Exporting Models](MODEL_EXPORT.md#known-limitations).
- **Desktop training.** The desktop app trains and fine-tunes on `.txt`, `.md` and `.jsonl` data, learns Character, Word and BPE vocabularies from the data, and exposes top-k, top-p and repetition-penalty sampling. See [Prima Desktop](src/Prima.Desktop/README.md).
- **Apple Metal (MPS)** on Apple silicon Macs: `--device=auto` and the desktop's Auto/GPU use it automatically; about 7.5× faster than the CPU in a measured run. See [Apple Metal on Apple Silicon](GPU_DETECTION.md#apple-metal-on-apple-silicon).
- **Reproducible seeding on Metal:** `torch.manual_seed` also seeds the Metal generator in Prima's TorchSharp build (upstream: [dotnet/TorchSharp#1588](https://github.com/dotnet/TorchSharp/pull/1588)).
- **Package selection by target runtime, plus Windows ARM64 CPU:** the libtorch package follows the target runtime identifier, cross-publishing works, and `win-arm64` builds natively (not yet run on Windows ARM64 hardware).
- **Linux ARM64 CPU:** a `linux-arm64` native layer in Prima's TorchSharp build (upstream: [dotnet/TorchSharp#1587](https://github.com/dotnet/TorchSharp/pull/1587)) plus PyTorch's official CPU wheel for libtorch. Verified in Docker on an Apple silicon Mac, not yet on physical ARM hardware. See [Linux on ARM64](COMPATIBILITY.md#linux-on-arm64).
- **TorchSharp built from source** in `third_party/TorchSharp`, so fixes ship without waiting for an upstream release; a plain clone still builds without a C++ toolchain. See [TorchSharp in Prima](eng/torchsharp/README.md).
- **Live throughput:** the CLIs show batches/s and tokens/s, and the desktop app shows tokens/s, while training.

---

## Phase 1: Reliability and Reproducibility

**Goal:** Make runs repeatable and recoverable.

- Deterministic seeding for training, shuffling and generation. *Partly there:* `RngUtilities.SeedAll` seeds CPU, CUDA and Metal, `GenerationOptions.Seed` makes sampling repeatable, and batches are shuffled with a fixed seed; still open are a seed option in the CLIs and desktop and a configurable shuffle seed.
- Checkpoints with model weights, optimizer state and RNG state. *Partly there:* the safety governor's periodic and safety-stop checkpoints save weights, AdamW state, the CPU RNG state and metadata; GPU RNG state is not saved.
- Resume from a checkpoint for training and fine-tuning. *Open:* checkpoints load in `Prima.Inference` and `Prima.FineTuning` as models, but no run restores optimizer and RNG state to continue where it stopped. (The desktop's **Resume from checkpoints** setting is stored but not yet used.)
- Persist run configuration and dataset hashes in metadata. *Partly there:* checkpoint metadata stores the configuration, and `DatasetHasher` and `TrainingRunMetadata` exist, but hashes are not written yet.

**Why it matters:** Long training runs will fail or be preempted in real systems. You need to recover safely.

---

## Phase 2: Evaluation and Model Selection

**Goal:** Make training measurable and comparable.

- Add validation split support (JSONL split or directory-based).
- Add evaluation loop (loss/perplexity).
- Add early stopping (best validation loss or patience).
- Add periodic sample generation from fixed prompts.

**Why it matters:** Without evaluation, you cannot compare runs or prove improvement.

---

## Phase 3: Data Pipeline and Throughput

**Goal:** Scale data handling without memory blowups.

- Implement true streaming tokenization (readers + buffers, no full file in memory).
- Add record packing (multiple examples per context window).
- Add configurable filtering (metadata predicates, length limits, language filters).
- Add dataset sharding and sampling weights.

**Why it matters:** SaaS workloads grow quickly. You need stable performance.

---

## Phase 4: Optimization and Stability

**Goal:** Improve training speed and stability.

- Add learning rate schedules (warmup + decay).
- Add gradient clipping.
- Add gradient accumulation for larger effective batch sizes.
- Add mixed precision (FP16/BF16) for GPU speed and memory savings.

**Why it matters:** You need faster training and fewer instabilities at scale.

---

## Phase 5: Fine-Tuning Features

**Goal:** Support modern fine-tuning workflows.

- Add instruction template support (prompt/response format).
- Add parameter-efficient fine-tuning (LoRA/adapters).
- Add dataset mixing for fine-tuning (base + domain + task data).

**Why it matters:** Fine-tuning is the most common SaaS use case.

---

## Phase 6: Observability and Diagnostics

**Goal:** Make training transparent and debuggable.

- Add structured logging (JSON logs, metrics output).
- Add throughput metrics (tokens/sec, batches/sec) to structured output. (They are already shown live; see [Done So Far](#done-so-far).)
- Capture resource utilization (CPU/GPU memory, GPU load) per run. (The safety governor already samples temperature and, on NVIDIA, load and memory.)
- Add anomaly detection (NaN/Inf detection + fail-fast).

**Why it matters:** Operators need to see what is happening in production.

---

## Phase 7: Platform Support

**Goal:** Train on more hardware, and deploy exported models almost anywhere.

Done so far: Apple Metal, Windows ARM64 and Linux ARM64 CPU builds, cross-platform safety telemetry, and standard ONNX/GGUF export (see [Done So Far](#done-so-far)). Next:

- Run the Windows ARM64 build on real hardware, and Linux ARM64 on physical ARM servers or boards.
- Linux ARM64 CUDA (GH200, DGX Spark), then ROCm. The ordered plan is in [COMPATIBILITY.md → Roadmap](COMPATIBILITY.md#roadmap).
- Get Prima's TorchSharp patches merged upstream ([#1587](https://github.com/dotnet/TorchSharp/pull/1587), [#1588](https://github.com/dotnet/TorchSharp/pull/1588)) and return to the official package.

**Why it matters:** Many users have Macs or non-NVIDIA GPUs. Apple silicon Macs now train on the GPU, and Windows and Linux ARM64 machines train natively on the CPU. AMD, Intel and Qualcomm GPUs are still not used for training; those machines train on the CPU where supported, and exported models can use their GPUs.

---

## Suggested Implementation Order

A minimal SaaS-ready core:

1. Checkpointing + resume
2. Validation/evaluation loop + early stopping
3. Streaming tokenization + packing
4. LR scheduling + gradient clipping
5. LoRA/adapters (optional if you only train full models)
6. Structured metrics logging

---

## Notes on Integration with the Current Codebase

- **LanguageModel**: Extend training loops to load checkpoints and run evaluation. `TrainingCheckpoint.Load` already reads a checkpoint, and `TrainingRunOptions` (checkpoint and resume directories) is defined but not yet used.
- **TextDataLoader / StructuredDataLoader**: Add streaming and packing.
- **ModelSerializer**: Store run config, dataset hashes, and checkpoint metadata.
- **CLI apps and desktop**: Add flags for seeds, resume paths, validation splits, and evaluation intervals (the CLIs already have `--checkpoint-dir`), and wire up the desktop's **Resume from checkpoints** setting.

---

**See also:** [Platform Compatibility](COMPATIBILITY.md) · [Developer Guide](DEVELOPER_GUIDE.md)
