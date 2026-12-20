# Roadmap

**What this covers:** the planned work on Prima's training and fine-tuning engine, in phases, plus where platform support is headed.
**Who it's for:** contributors and anyone deciding whether Prima fits their plans. SaaS concerns (authentication, billing, uploads) are out of scope; this roadmap focuses on a SaaS-ready core.

## Contents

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

## Phase 1: Reliability and Reproducibility

**Goal:** Make runs repeatable and recoverable.

- Add deterministic seeding for training, shuffling, and generation.
- Implement checkpoints (model weights + optimizer state + RNG state).
- Add resume-from-checkpoint support for training and fine-tuning.
- Persist run configuration and dataset hashes in metadata.
- ~~Enforce hardware safety in the training and generation loops~~ **Done:** a vendor-neutral `SafetyGovernor` (NVIDIA, AMD, Linux sysfs, macOS thermal pressure and Windows telemetry) throttles, pauses, checkpoints and stops training, fine-tuning and generation, writes thermal logs, applies power limits where permitted, and enforces inference rate limits and timeouts. See [Hardware Safety](GPU_DETECTION.md#hardware-safety). Still open: resuming with optimizer state from those checkpoints (above).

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
- Add throughput metrics (tokens/sec, batches/sec).
- Capture resource utilization (CPU/GPU memory, GPU load).
- Add anomaly detection (NaN/Inf detection + fail-fast).

**Why it matters:** Operators need to see what is happening in production.

---

## Phase 7: Platform Support

**Goal:** Train on more hardware, and deploy exported models almost anywhere.

- ~~Apple Metal (MPS) on Apple silicon Macs~~ **Done:** `--device=auto` (and the desktop's Auto/GPU) use Metal automatically; about 7.5× faster than the CPU in a measured run. See [Apple Metal on Apple Silicon](GPU_DETECTION.md#apple-metal-on-apple-silicon).
- ~~Package selection by target runtime, plus Windows ARM64 CPU~~ **Done:** the libtorch package follows the target runtime identifier, cross-publishing works, and `win-arm64` builds natively (not yet run on Windows ARM64 hardware).
- ~~Cross-platform GPU telemetry~~ **Done** (see Phase 1).
- ~~Linux ARM64 CPU~~ **Done:** Prima builds TorchSharp from source in `third_party/TorchSharp` with a `linux-arm64` native layer (upstream: [dotnet/TorchSharp#1587](https://github.com/dotnet/TorchSharp/pull/1587)) and uses PyTorch's official CPU wheel for libtorch. Verified in Docker on an Apple silicon Mac, not yet on physical ARM hardware. See [Linux on ARM64](COMPATIBILITY.md#linux-on-arm64).
- ~~Reproducible seeding on Apple Metal~~ **Done:** `torch.manual_seed` also seeds the Metal generator in Prima's TorchSharp build (upstream: [dotnet/TorchSharp#1588](https://github.com/dotnet/TorchSharp/pull/1588)).
- Next: Linux ARM64 CUDA (GH200, DGX Spark), then ROCm. The ordered plan is in [COMPATIBILITY.md → Roadmap](COMPATIBILITY.md#roadmap).
- ~~Make exported GGUF files load in llama.cpp and write standard ONNX models.~~ **Done:** ONNX runs in ONNX Runtime and GGUF runs in llama.cpp (`gpt2` architecture). Remaining limits are in [Exporting Models](MODEL_EXPORT.md#compatibility-and-known-gaps).

**Why it matters:** Many users have Macs or non-NVIDIA GPUs. Apple silicon Macs now train on the GPU, and Windows and Linux ARM64 machines train natively on the CPU; AMD and Qualcomm GPUs are still not used for training; those machines train on the CPU where supported, and exported models can use their GPUs.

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

- **LanguageModel**: Extend training loops to load checkpoints and run evaluation.
- **TextDataLoader / StructuredDataLoader**: Add streaming and packing.
- **ModelSerializer**: Store run config, dataset hashes, and checkpoint metadata.
- **CLI apps**: Add flags for checkpoint paths, validation splits, and evaluation intervals.

---

**See also:** [Platform Compatibility](COMPATIBILITY.md) · [Developer Guide](DEVELOPER_GUIDE.md)
