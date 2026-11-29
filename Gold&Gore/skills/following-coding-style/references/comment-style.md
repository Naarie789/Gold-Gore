# Doxygen & Commenting Standards for gp-engine

This reference provides exhaustive guidelines for code comments and Doxygen documentation within `gp-engine`.

## The Deconstructive Approach to Documentation

`gp-engine` follows an explicit, deconstructive philosophy: systems are broken down into their
fundamental mechanics (memory layout, cache locality, thread affinity, OS abstraction boundaries).
Comments must communicate the **why** and the **underlying engineering model**, not merely recite
what the syntax does.

---

## 1. Doxygen Syntax Style

Always use triple slashes `///` for Doxygen docblocks. Place documentation directly above
declarations in header files (`.hpp`).

```cpp
/// @brief Brief one-sentence summary.
/// @details Extended architectural or algorithmic description.
/// @note Technical caveat or deconstructive detail.
/// @param[in] paramName Description of input.
/// @param[out] outResult Description of output written by reference.
/// @return Description of return value.
```

---

## 2. Tag Reference & Conventions

### `/// @brief`
- **Mandatory** on all types (classes, structs, enums), methods, functions, and public/protected fields.
- Keep it concise, focused, and written in active present tense.

### `/// @param[in]`, `/// @param[out]`, `/// @param[in,out]`
- **Mandatory** on all function parameters.
- Always specify the direction tag:
  - `[in]`: Parameter passed by value, const pointer, or const reference. Read-only.
  - `[out]`: Parameter passed by non-const reference or pointer to return results.
  - `[in,out]`: Parameter whose initial data is read and subsequently modified in-place.

### `/// @return`
- **Mandatory** for all non-void functions.
- Clearly describe what the return value represents, including error sentinels (e.g. `nullptr`, `kInvalidId`, `false`).
- Do not add `/// @return` for functions returning `void`.

### `/// @details`
Use when a method or class has non-trivial behavior:
- Algorithmic time and space complexity ($O(1)$, $O(\log N)$, $O(N)$).
- Memory ownership transfers (e.g., who owns the allocated memory or lifecycle).
- State transitions (e.g., must be called between `beginFrame()` and `endFrame()`).

### `/// @note`
Use to call out essential engineering and runtime requirements:
- **Thread Affinity:** e.g., "Must only be called from the main OS thread."
- **Allocation Profile:** e.g., "Does not allocate heap memory; lock-free and wait-free."
- **Platform Limitations:** e.g., "On Wayland, window position queries are ignored by the compositor."
- **Deconstructive Note:** Explaining hardware-level or architectural justification.

---

## 3. Subclass Overrides & Polymorphism (`@copydoc`)

When overriding a virtual function in a derived class or concrete HAL backend:
- **Do not duplicate** the base class description.
- Use `/// @copydoc BaseClass::methodName()` to inherit the contract documentation.
- Add a `/// @note` if the concrete implementation imposes specific backend semantics, side effects, or threading rules.

```cpp
public:
    /// @copydoc IWindow::setOpacity()
    /// @note Requires hardware compositing on the host display server; fails silently if unsupported.
    virtual void setOpacity(const Float32 opacity) noexcept override;
```

---

## 4. Class and Struct Documentation

```cpp
/// @brief Ring buffer implementing single-producer single-consumer lock-free byte streaming.
/// @details Built over a contiguous power-of-two virtual memory mapping. Utilizes atomic acquire/release
///          fences on cache-line separated read/write cursors to avoid false sharing.
/// @note Safe only for single-producer, single-consumer topologies. Multi-producer requires external locking.
class SPSCByteRingBuffer
{
    // ...
};
```

---

## 5. Inline Code Comments

Follow the Kernighan & Pike principles:
1. **Self-Documenting Code First:** Good naming eliminates the need for redundant comments.
   ```cpp
   // Bad:
   // increment leaves
   ++leaves;

   // Good:
   // Registering an additional leaf encountered during hierarchical parsing
   ++leavesCount;
   ```
2. **Never Contradict Code:** When code changes, update comments immediately.
3. **Document Decisions, Not Mechanics:** Explain *why* a particular workaround or algorithm was chosen.
