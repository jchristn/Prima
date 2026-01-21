# Prima Training/Fine-Tuning Roadmap (SaaS-Ready Core)

This roadmap focuses only on the training and fine-tuning engine. It excludes SaaS concerns (auth, billing, uploads).

---

## Phase 1: Reliability and Reproducibility (Foundational)

**Goal:** Make runs repeatable and recoverable.

- Add deterministic seeding for training, shuffling, and generation.
- Implement checkpoints (model weights + optimizer state + RNG state).
- Add resume-from-checkpoint support for training and fine-tuning.
- Persist run configuration and dataset hashes in metadata.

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

## Suggested Implementation Order (Minimal SaaS-Ready Core)

1) Checkpointing + resume  
2) Validation/evaluation loop + early stopping  
3) Streaming tokenization + packing  
4) LR scheduling + gradient clipping  
5) LoRA/adapters (optional if you only train full models)  
6) Structured metrics logging

---

## Notes on Integration with the Current Codebase

- **LanguageModel**: Extend training loops to load checkpoints and run evaluation.
- **TextDataLoader / StructuredDataLoader**: Add streaming and packing.
- **ModelSerializer**: Store run config, dataset hashes, and checkpoint metadata.
- **CLI apps**: Add flags for checkpoint paths, validation splits, and evaluation intervals.

