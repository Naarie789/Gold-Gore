---
id: ADR-XXXX
title: Descriptive Sentence Case Title
date: YYYY-MM-DD
status: proposed # proposed | accepted | rejected | deprecated | superseded
authors:
  - author-handle
deciders:
  - decider-handle
---

<!-- markdownlint-disable MD025 -->
# ADR-XXXX: Descriptive Sentence Case Title

> High-density premise summarizing the architectural contract, underlying mechanism, and hard constraint enforced.

![Proposed][badge-proposed]
<!-- Status Badges:
![Proposed][badge-proposed]
![Accepted][badge-accepted]
![Rejected][badge-rejected]
![Deprecated][badge-deprecated]
![Superseded][badge-superseded]
-->

<!-- (If rejected or superseded, link to the relevant ADR:
"Rejected in favor of [ADR-YYYY](./ADR-YYYY.md)."
or
"Superseded by [ADR-YYYY](./ADR-YYYY.md)."
) -->

## Context

Describe the problem space, the current architectural constraints, and the forces at play.

- What is the concrete problem or failure mode if left unaddressed? (e.g., circular dependencies, cache invalidation, ABI instability, compilation cascades).
- Why must it be solved now?
- What are the physical constraints (memory layout, OS limitations, multi-platform disparities, thread affinity)?
- State any guiding architectural axioms or invariants (e.g., *"a folder named `private/` is a contract"*).

## Decision

State the clear, concrete, and actionable architectural decision.

- What hard constraint or structural pattern is being introduced?
- Include an ASCII directory tree if this affects filesystem layout or module anatomy:

```text
source/runtime/subsystem/
  base/          <-- abstract interfaces + factory
  backend-a/     <-- concrete implementation A
  backend-b/     <-- concrete implementation B
```

- Include a scope or matrix table if defining tiers, visibilities, or lifecycles:

| Tier | Directory | Scope | Propagated to consumers? |
| :--- | :--- | :--- | :--- |
| **Public API** | `public/` | Any dependent module | Yes |
| **Private Implementation** | `private/` | This module only | No |

- Include concrete code or build definitions (GPBT CMake, C++ concepts, declarations).
- Enumerate hard architectural rules or invariants (1, 2, 3...).

## Alternatives Considered

Evaluate 2 to 4 realistic alternatives and provide rigorous, trade-off-based rejection rationale.

### Option A: [Short Title of Alternative]

Describe the alternative, noting if it is used by other game engines (e.g., Unreal Engine, Godot, Doom 3).

**Why rejected:** Explain why this was not chosen based on technical trade-offs (e.g., lack of mechanical enforcement, unnecessary runtime indirection, hidden allocations, compile-time cascades).

### Option B: [Short Title of Alternative]

Describe the alternative.

**Why rejected:** Technical explanation of trade-offs and failure modes.

## Consequences

Document the direct outcomes and trade-offs of this decision.

### Positive

- **[Bold summary of primary win].** Detailed explanation of the architectural benefit (e.g., compile speed, encapsulation, zero link-time coupling).
- **[Bold summary of secondary win].** Detailed explanation.
- **[Bold summary of pedagogical clarity].** Educational benefit for developers reading the code.

### Negative

- **[Bold summary of primary trade-off].** Added boilerplate, navigation depth, or friction.
- **[Bold summary of maintenance cost].** New allowlists, synchronization requirements, or migration effort.

## Rationale and Cross-References

- [ADR-YYYY](./ADR-YYYY.md): Description of the relationship or dependency on another ADR.
- [Filename.hpp](../../source/path/to/Filename.hpp): Source implementation reference.

**Canonical references:**

- Real-world engine source references (e.g., Unreal Engine 5 source tree path, papers, standards, literature).

<!-- markdownlint-disable MD053 -->
[badge-proposed]: https://img.shields.io/badge/Status-Proposed-yellow.svg
[badge-accepted]: https://img.shields.io/badge/Status-Accepted-brightgreen.svg
[badge-rejected]: https://img.shields.io/badge/Status-Rejected-red.svg
[badge-deprecated]: https://img.shields.io/badge/Status-Deprecated-lightgrey.svg
[badge-superseded]: https://img.shields.io/badge/Status-Superseded-lightgrey.svg
