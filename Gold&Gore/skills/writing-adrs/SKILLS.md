---
name: writing-adrs
description: Creates, reviews, or updates Architecture Decision Records (ADRs) for Graphical Playground (gp-engine). Use when proposing engine architecture changes, documenting technical decisions, evaluating alternatives, or maintaining the ADR index.
---

# Writing Architecture Decision Records (ADRs)

## Objective

Author durable, technically rigorous Architecture Decision Records (ADRs) that document the foundational engineering choices of Graphical Playground (`gp-engine`).

Every ADR in `gp-engine` embodies our **Deconstructive Pedagogy**: the *why* is just as critical as the *how*. ADRs are not administrative logs—they are permanent educational and architectural contracts that demystify low-level engine mechanics (OS abstractions, hardware alignment, cache-line separation, ABI stability, build orchestration, and compile-time DAGs).

---

## 1. Architectural Tone & Standards

- **Deconstructive & Pedagogical:** Peel back the curtain on engine mechanics. Explain the physical realities: memory layouts, cache locality, thread-affinity, dynamic symbol resolution, and header inclusion cascades.
- **Mechanical Hard Constraints:** Prefer structural and compiler-enforced constraints (e.g. filesystem visibility, GPBT rules, C++20 concepts) over conventions or human discipline.
- **Empirical & Trade-Off Focused:** Avoid opinion-based decisions. Ground choices in quantifiable trade-offs: compile times, runtime cache misses, virtual dispatch overhead, memory allocations, or cross-platform portability.
- **Industry Precedents:** Actively contrast decisions against major AAA engines and frameworks (e.g., Unreal Engine 5, Godot, Frostbite, Doom 3, Quake, standard CMake).

---

## 2. ADR Lifecycle & Statuses

ADRs are immutable historical records. Once accepted, they are **never silently rewritten**. If an architectural choice changes, author a new ADR that supersedes or rejects the earlier decision.

| Status | Usage | Badge Syntax | Notes |
| :--- | :--- | :--- | :--- |
| **`proposed`** | Active RFC under design review | `![Proposed][badge-proposed]` | Initial state for architectural proposals. |
| **`accepted`** | Approved and binding architecture | `![Accepted][badge-accepted]` | Canonical contract for the codebase. |
| **`rejected`** | Evaluated but deliberately declined | `![Rejected][badge-rejected]` | Must detail technical rejection reasons (e.g. ADR-0009). Link replacement if applicable. |
| **`superseded`**| Replaced by a subsequent decision | `![Superseded][badge-superseded]`| Must link explicitly to the successor: `Superseded by [ADR-YYYY](./ADR-YYYY.md).` |
| **`deprecated`**| Obsolete, slated for phase-out | `![Deprecated][badge-deprecated]`| Migration guidance must be documented. |

---

## 3. Mandatory Document Structure

Every ADR must reside in `docs/adr/ADR-XXXX.md` and follow this exact sequence:

```markdown
---
id: ADR-XXXX
title: Descriptive Sentence Case Title
date: YYYY-MM-DD
status: proposed # proposed | accepted | rejected | deprecated | superseded
authors:
  - github-handle
deciders:
  - github-handle
---

<!-- markdownlint-disable MD025 -->
# ADR-XXXX: Descriptive Sentence Case Title

> High-density, single-paragraph premise summarizing the core architectural invariant, mechanism, and guarantee.

![Accepted][badge-accepted]

*(If rejected or superseded, place pointer link here: e.g., "Rejected in favor of [ADR-0037](./ADR-0037.md).")*

## Context

...

## Decision

...

## Alternatives Considered

...

## Consequences

...

## Rationale and Cross-References

...

<!-- markdownlint-disable MD053 -->
[badge-proposed]: https://img.shields.io/badge/Status-Proposed-yellow.svg
[badge-accepted]: https://img.shields.io/badge/Status-Accepted-brightgreen.svg
[badge-rejected]: https://img.shields.io/badge/Status-Rejected-red.svg
[badge-deprecated]: https://img.shields.io/badge/Status-Deprecated-lightgrey.svg
[badge-superseded]: https://img.shields.io/badge/Status-Superseded-lightgrey.svg
```

---

## 4. Section-by-Section Authoring Guide

### Context (`## Context`)
- Establish the problem space and why it must be solved now.
- Detail concrete failure modes if unaddressed (e.g. "big ball of mud", circular dependencies, header inclusion cascades, shipping binary pollution, test drift).
- Itemize technical forces: ABI stability, hardware boundaries, compile times, multi-platform disparities.
- State core architectural axioms (e.g. *"a folder named `private/` is a contract"*).

### Decision (`## Decision`)
- State the explicit, concrete architectural directive.
- **Visual Structure:** Include ASCII directory trees for filesystem, layout, or subsystem changes.
- **Comparative Matrices:** Use Markdown tables to define visibility tiers, dependency coupling scopes, or before/after diffs.
- **Code & Tooling:** Provide concrete GPBT CMake snippets or C++ concepts/interfaces.
- **Numbered Invariants:** Enumerate hard rules governing the architecture (e.g., *1. `rhi/base` is the only RHI dependency of consumers...*).

### Alternatives Considered (`## Alternatives Considered`)
- Detail at least 2 to 4 realistic alternatives (Option A, Option B, Option C).
- Reference real-world engines or historical strategies (e.g. Godot server/driver model, Unreal monolithic modules, flat header root).
- **`**Why rejected:**`** Rigorous, trade-off-based explanation detailing compile-time overhead, lack of mechanical enforcement, memory/allocation penalties, or excessive indirection.

### Consequences (`## Consequences`)
- **`### Positive`**: 3 to 5 concrete architectural wins. Every bullet **must start with a bold lead-in summary** (e.g., `- **Enforces encapsulation at the file-system level.** Explanation...`).
- **`### Negative`**: Honest, unvarnished trade-offs, added boilerplate, navigation overhead, or migration costs. Every bullet **must start with a bold lead-in summary** (e.g., `- **Navigation overhead.** Explanation...`).

### Rationale and Cross-References (`## Rationale and Cross-References`)
- **Inter-ADR links:** Cross-link related ADRs with brief summaries (`[ADR-0001](./ADR-0001.md): Enforces physical module tiers.`).
- **Source/Test references:** Link concrete files in the tree (`[Vector4.hpp](../../source/...): Implementation...`).
- **Canonical references:** Authoritative external literature, papers, books (Kernighan & Pike), or source code trees (e.g. Unreal Engine 5 source paths).

---

## 5. Mandatory Index Registration (`docs/adr/INDEX.md`)

Whenever an ADR is created, modified, or superseded, you **must update [`docs/adr/INDEX.md`](file:///c:/Users/Mallow/Code/GraphicalPlayground/gp-engine/docs/adr/INDEX.md)**:

1. Identify the appropriate thematic category:
   - *Source Tree & Build Architecture*
   - *Module Anatomy & Subsystem Patterns*
   - *Core Systems & Concurrency Primitives*
   - *Math & Core Types*
   - *Platform & OS Abstraction*
   - *Concurrency & Event Routing*
   - *Window Management*
   - *Input System Architecture*
2. Append or update the entry in exact index format:
   ```markdown
   - [**ADR-XXXX**: Title](./ADR-XXXX.md)
     > Premise text matching the blockquote at the top of the ADR.
   ```

---

## 6. Complete In-Context Reference Archetype

```markdown
---
id: ADR-0039
title: Lock-Free Single-Producer Single-Consumer Audio Event Ring Buffer
date: 2026-10-26
status: accepted
authors:
  - mallory-scotton
deciders:
  - mallory-scotton
---

<!-- markdownlint-disable MD025 -->
# ADR-0039: Lock-Free Single-Producer Single-Consumer Audio Event Ring Buffer

> Adopts a power-of-two, cache-line-padded ring buffer with acquire-release memory ordering for audio event dispatching, eliminating OS mutex contention and guaranteeing zero heap allocations on real-time audio threads.

![Accepted][badge-accepted]

## Context

The engine's audio subsystem must receive events (voice triggers, parameter updates, stop commands) from the main game thread while executing a real-time audio render callback at 48kHz. In low-latency audio programming, priority inversion and OS mutexes on the audio thread are catastrophic failure modes:

- **OS Mutex Blocking:** If the audio thread contends for a mutex held by the game loop, a buffer underrun occurs, resulting in audible stutter and pops.
- **Heap Allocations:** Allocating memory via `malloc` or `new` on the audio thread can invoke kernel locks, violating real-time guarantees.
- **False Sharing:** Independent read and write cursors sharing a CPU cache line invalidate each other's L1/L2 cache, degrading multithreaded throughput.

We require a strictly non-blocking, zero-allocation communication channel between the game engine loop (producer) and the audio callback thread (consumer).

## Decision

We introduce `gp::audio::SPSCAudioRingBuffer`, a bounded, lock-free ring buffer built specifically for single-producer single-consumer audio packet streams.

```text
source/runtime/audio/
  base/
    public/
      queues/
        SPSCAudioRingBuffer.hpp   <-- Public interface + inline circular cursor logic
    private/
      queues/
        SPSCAudioRingBuffer.cpp   <-- Virtual memory reservation & debug verification
```

### Architectural Invariants

1. **Power-of-Two Capacity:** Capacity is strictly constrained to $2^N$ bytes, replacing costly modulo (`%`) operations with bitwise masking (`cursor & (capacity - 1)`).
2. **Cache-Line Alignment:** Read and write cursors are padded and aligned to 64 bytes (`hardware_destructive_interference_size`) to eliminate false sharing between CPU cores.
3. **Acquire-Release Semantics:** The producer publishes data using `memory_order_release`; the consumer consumes using `memory_order_acquire`. No sequential consistency overhead (`memory_order_seq_cst`) is incurred.
4. **Zero Heap Allocation in Steady State:** The ring buffer pre-allocates its storage during subsystem initialization; pushing and popping packets never invoke dynamic memory allocation.

## Alternatives Considered

### Option A: Standard Mutex-Guarded Queue (`gp::Mutex` + `gp::Array`)

Protect a shared array with a spinlock or OS mutex.

**Why rejected:** Any lock held by the game thread during a heavy tick can stall the audio hardware callback, causing audio dropouts. Real-time audio threads must be wait-free.

### Option B: Multiple-Producer Multiple-Consumer (MPMC) Queue

Use a generic MPMC lock-free queue based on atomic compare-and-swap (CAS) loops.

**Why rejected:** Audio event emission in `gp-engine` is strictly centralized through the audio subsystem dispatcher. Introducing MPMC adds unnecessary atomic CAS retry contention and increases algorithmic complexity without architectural necessity.

## Consequences

### Positive

- **Deterministic Real-Time Audio:** The audio render callback never blocks on OS primitives, preventing underruns.
- **Cache-Conscious Performance:** Dedicated 64-byte cursor padding prevents cache line ping-ponging across CPU cores.
- **Zero Steady-State Allocations:** Fixed-capacity backing store guarantees predictable memory usage.

### Negative

- **Single-Producer Constraint:** Auxiliary worker threads cannot push directly to the ring buffer; they must route requests through the main audio dispatcher.
- **Fixed Capacity Overflow:** If the producer generates bursts exceeding buffer capacity, events must either drop or overwrite with warning telemetry.

## Rationale and Cross-References

- [ADR-0001](./ADR-0001.md): Module directory separation applied to audio queues.
- [ADR-0007](./ADR-0007.md): Uniform Base+N-Backends pattern used across audio backends.
- [ADR-0021](./ADR-0021.md): STL-free concurrency primitives and platform abstraction.

**Canonical references:**
- Ross Bencina, *Real-time audio programming 101: time waits for nothing*, 2011.
- Unreal Engine 5, Audio Render Thread Architecture (`AudioMixer`).

<!-- markdownlint-disable MD053 -->
[badge-proposed]: https://img.shields.io/badge/Status-Proposed-yellow.svg
[badge-accepted]: https://img.shields.io/badge/Status-Accepted-brightgreen.svg
[badge-rejected]: https://img.shields.io/badge/Status-Rejected-red.svg
[badge-deprecated]: https://img.shields.io/badge/Status-Deprecated-lightgrey.svg
[badge-superseded]: https://img.shields.io/badge/Status-Superseded-lightgrey.svg
```

---

## 7. Pre-Flight Verification Checklist

Before finalizing any ADR, verify:

1. [ ] **Frontmatter Valid:** Contains `id`, `title`, `date`, `status`, `authors`, and `deciders`.
2. [ ] **Markdownlint Directives:** Starts with `<!-- markdownlint-disable MD025 -->` and ends with `<!-- markdownlint-disable MD053 -->`.
3. [ ] **Premise Blockquote:** Follows title with a punchy, informative `> Premise summary`.
4. [ ] **Status Badge:** Proper status badge image link is rendered below premise.
5. [ ] **Deconstructive Context:** Explains the physical problem, failure modes, and architectural forces.
6. [ ] **Concrete Decision:** Contains diagrams (ASCII tree), tables (tiers/scopes), or code snippets where applicable.
7. [ ] **Trade-Off Alternatives:** 2-4 alternatives included with clear **`**Why rejected:**`** sections.
8. [ ] **Bold Lead-In Consequences:** Every positive and negative consequence starts with a **bold summary phrase**.
9. [ ] **Cross-References:** Links to related ADRs, source files, and canonical industry references.
10. [ ] **Badge Links Defined:** All badge links included at the bottom of the file.
11. [ ] **INDEX.md Updated:** ADR is registered in `docs/adr/INDEX.md` under the appropriate category.

