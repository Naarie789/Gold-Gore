---
name: following-coding-style
description: Enforces Graphical Playground (gp-engine) AAA C++ coding standards, Allman formatting, explicit naming conventions, and mandatory Doxygen documentation (@brief, @param[in/out], @return, @copydoc, @details, @note). Use whenever writing, editing, refactoring, or reviewing C++ headers, source files, or interfaces across the engine.
---

# Following the Coding Style

## Objective

Produce C++ code that natively matches the Graphical Playground (`gp-engine`) AAA architecture and coding standards. The engine follows a **deconstructive approach**: code must be mechanically transparent, cache-conscious, strictly decoupled, and self-documenting.

---

## 1. Mandatory File Header & Structure

Every source file (`.hpp`, `.cpp`, `.xaml`) must begin with the exact copyright notice on line 1, followed by `#pragma once` for headers, and end with a single trailing blank line:

```cpp
// Copyright (c) - Graphical Playground. All rights reserved.
// For more information, see https://graphical-playground/legal
// mailto:support AT graphical-playground DOT com

#pragma once
```

### Class Layout: Reader-First
Organize classes from the consumer's perspective:
1. `public:` interfaces, constructors, methods, type aliases.
2. `protected:` extension points for derived classes.
3. `private:` internal state, member variables, helper methods.

---

## 2. Mandatory Doxygen Documentation Standard

All types, functions, methods, and non-trivial member variables must have Doxygen comments using `///`.

### Required Tags Matrix

| Tag | Requirement | Usage Rules |
| :--- | :--- | :--- |
| `/// @brief` | **Mandatory** on all declarations | One clear, concise sentence explaining the purpose. |
| `/// @param[in]` | **Mandatory** for input parameters | Explicitly annotate directional flow: passed by value or const ref/pointer. |
| `/// @param[out]` | **Mandatory** for output parameters | For reference or pointer parameters mutated to return data. |
| `/// @param[in,out]`| **Mandatory** for read-write params | For buffers/structures both read and mutated. |
| `/// @return` | **Mandatory** when non-void | Describe the returned value and semantic meaning (e.g. error codes, ownership). Omit for `void`. |
| `/// @details` | **Relevant cases** | In-depth breakdown of algorithmic behavior, complexity, memory layout, or architectural interaction. |
| `/// @note` | **Relevant cases** | Crucial technical caveats: thread affinity (e.g. OS thread only), allocation behavior, lock-free constraints, deconstructive mechanics. |
| `/// @copydoc` | **Mandatory on overrides** | Inherits documentation from the base interface or parent class: `/// @copydoc BaseClass::methodName()`. |

### Subclass Overrides & Polymorphism Rules
When overriding a virtual function in a derived class:
1. **Always** use `/// @copydoc BaseClass::methodName()`.
2. **Add a `/// @note`** if the derived implementation introduces concrete backend behavior, hardware constraints, thread-affinity, or side effects.
3. **Always** declare with both `virtual` and `override`.

```cpp
public:
    /// @copydoc IWindow::show()
    /// @note Issues platform-specific OS window manager calls; must be executed on the main thread.
    virtual void show() noexcept override;
```

### Standard Method Documentation Example

```cpp
/// @brief Allocates a contiguous block of bytes from the internal linear arena.
/// @details Bumps the internal offset aligned to the hardware cache line boundary.
///          Does not perform individual frees; memory is reclaimed on arena reset.
/// @note Thread-safe for single-producer scenarios; multi-threaded callers must synchronize.
/// @param[in] sizeInBytes Total allocation size requested. Must be greater than zero.
/// @param[in] alignment Byte alignment constraint; must be a power of two.
/// @param[out] outActualAllocated Receives the real allocated size after alignment padding.
/// @return Pointer to the aligned memory block, or nullptr if arena capacity is exhausted.
[[nodiscard]] void* allocate(
    const UInt32 sizeInBytes,
    const UInt32 alignment,
    UInt32& outActualAllocated
) noexcept;
```

---

## 3. Naming Conventions Cheat Sheet

All code uses U.S. English spelling.

| Category | Convention | Prefix / Suffix | Examples |
| :--- | :--- | :--- | :--- |
| **Classes / Structs** | PascalCase | None | `Application`, `WindowDesc`, `EngineClock` |
| **Interfaces** | PascalCase | `I` prefix | `IWindow`, `IApplicationBackend`, `IInputSystem` |
| **Methods / Functions**| camelCase | Verb / Query | `calculateBounds()`, `createWindow()`, `pumpEvents()` |
| **Boolean Queries** | camelCase | `is`, `has`, `should`, `can` | `isVisible()`, `hasData()`, `shouldClose()`, `canExecute()` |
| **Local Variables** | camelCase | None | `deltaSeconds`, `totalLeaves`, `windowHandle` |
| **Member Variables** | camelCase | `m_` prefix | `m_isRunning`, `m_mainWindow`, `m_clock` |
| **Global Variables** | camelCase | `g_` prefix | `g_engineState`, `g_defaultAllocator` |
| **Constants / Statics**| PascalCase | `k` prefix | `kMaxPathLength`, `kDefaultDpi`, `kInvalidId` |
| **Macros** | ALL_CAPS | `GP_` prefix | `GP_FORCEINLINE`, `GP_ENABLE_ENUM_BITWISE_OPERATIONS` |
| **Template Parameters**| PascalCase | `In` prefix | `template <typename InElementType>` |
| **Out Parameters** | camelCase | `out` prefix | `outResult`, `outBytesWritten` |
| **Enum Types** | PascalCase | None | `enum class WindowMode : UInt8` |
| **Enum Enumerators** | PascalCase | `None = 0` for flags | `WindowMode::Fullscreen`, `WindowFlashMode::UntilFocused` |

---

## 4. Fundamental Types & Engine Primitives

Never assume integer sizes. Never use `BOOL` (use `bool`). Never use raw `int` for serialized or replicated data.

```cpp
// Fixed-width integer primitives:
Int8,  UInt8    // 1 byte
Int16, UInt16   // 2 bytes
Int32, UInt32   // 4 bytes
Int64, UInt64   // 8 bytes

// Floating point:
Float32 (float)  // 4 bytes
Float64 (double) // 8 bytes

// Pointers & standard null:
nullptr         // NEVER use NULL or 0

// Engine Containers & Core Utilities:
gp::Array<T>       gp::String          gp::StringView
gp::Map<K, V>      gp::Set<T>          gp::Name
gp::UniquePtr<T>   gp::SharedPtr<T>    gp::Atomic<T>
```

---

## 5. Modern C++ Language Rules (C++20 / C++23)

### Prohibition of `auto`
**Do not use `auto`.** Types must be explicitly visible to readers and diff tools.
- **Allowed exceptions only:**
  1. Binding a lambda instance: `const auto callback = [...]() { ... };`
  2. Iterators whose verbose types impair readability: `for (auto it = map.begin(); it != map.end(); ++it)`
  3. Highly complex template expressions where the type cannot be reasonably discerned.
- **Never** use C++20 structured bindings (`auto [x, y] = ...`).
- When `auto` is legitimately permitted, always retain `const`, `*`, or `&` decorators: `const auto* item = ...`.

### Lambda Captures & Safety
- **Forbidden:** Default capture modes `[&]` and `[=]`.
- **Mandatory:** Explicit capture lists: `[this, &desc, timeoutSeconds]`.
- **Deferred Lambdas:** Never capture local variables or `this` by reference in deferred execution lambdas.
- **Return Types:** Specify explicit trailing return types for multi-line or non-trivial lambdas: `[]() -> bool { ... }`.

### Strongly-Typed Enums & Bitwise Flags
- Always use `enum class` with an explicit underlying type: `enum class WindowStyle : UInt8 { ... };`.
- For bitwise flags, define `None = 0x00` and use `GP_ENABLE_ENUM_BITWISE_OPERATIONS(EnumType)`.
- Check flags against `None`: `if ((flags & WindowFlags::Resizable) != WindowFlags::None)`.

### Const-Correctness
- Pass non-mutated parameters by `const T&` or `const T*`.
- Mark member functions `const` if they do not modify logical state.
- Prefer `const` on local variables and by-value parameters (`const Int32 count = 10;`) to guarantee immutability.
- **Never return by `const` value:** `const gp::Array<T> getData()` is banned (inhibits move semantics). Return `gp::Array<T>` or `const gp::Array<T>&`.

### Overriding Virtual Functions
Overriding methods must specify **both** `virtual` and `override`:
```cpp
// Correct:
virtual void update() override;

// Incorrect:
void update() override;
virtual void update();
```

---

## 6. Code Formatting & Allman Braces

Follow `.clang-format` conventions strictly:

### Allman Braces (Braces on New Line)
Braces are **always placed on their own line** for namespaces, classes, functions, if-else, switch, and loops.
```cpp
// Bad:
if (isValid) { return; }
void reset() { m_count = 0; }

// Good:
if (isValid)
{
    return;
}

void reset()
{
    m_count = 0;
}
```

### Control Flow
- Single-statement blocks **must** be enclosed in braces.
- In multi-way `if / else if / else`, indent `else if` to the same column as `if`.
- Switch statements:
  - Every case must terminate with `break`, `return`, `continue`, or an explicit `// falls through` comment.
  - Always provide a `default: break;` case.
- No space between function name and opening parenthesis: `initialize(param)` (not `initialize (param)`).
- Pointer and reference alignment: Attach `*` or `&` to the type, followed by a single space: `ShaderType* shaderPtr`, `const Event& ev`.

---

## 7. Physical Dependencies & Architectural Decoupling

1. **Header Hygiene:**
   - Always protect headers with `#pragma once`.
   - Prefer forward declarations in headers; only `#include` headers required for definitions.
   - Use fine-grained includes (e.g. `#include "time/EngineClock.hpp"`, never `#include "Core.hpp"`).
2. **Unity Build Safety:**
   - **Never** place `using namespace` in global scope, even in `.cpp` files.
   - Scoped using aliases inside namespaces or function bodies are permitted.
3. **Platform Abstraction (HAL):**
   - Platform-specific code belongs **only** in `/source/runtime/hal/private/[PLATFORM]/...`.
   - Never sprinkle `#ifdef PLATFORM_WINDOWS` in portable engine code. Abstract differences behind HAL interfaces or static platform helpers.

---

## 8. Complete Reference Implementation Archetypes

### Header Archetype (`ExampleSubsystem.hpp`)

```cpp
// Copyright (c) - Graphical Playground. All rights reserved.
// For more information, see https://graphical-playground/legal
// mailto:support AT graphical-playground DOT com

#pragma once

#include "CoreMinimal.hpp"
#include "memory/pointers/UniquePtr.hpp"
#include "subsystem/ISubsystem.hpp"

namespace gp
{

/// @brief Execution mode flags for subsystem initialization.
enum class SubsystemFlags : UInt8
{
    None        = 0x00,
    Headless    = 0x01,
    EnableAudio = 0x02,
    EnableGPU   = 0x04
};

GP_ENABLE_ENUM_BITWISE_OPERATIONS(SubsystemFlags)

/// @brief Concrete implementation of an engine subsystem managing background frame workloads.
/// @details Operates on dedicated worker threads scheduled by the task graph orchestrator.
class ExampleSubsystem final : public ISubsystem
{
public:
    /// @brief Constructs the subsystem with specified execution flags.
    /// @param[in] flags Bitmask configuration options.
    explicit ExampleSubsystem(const SubsystemFlags flags = SubsystemFlags::None) noexcept;

    /// @brief Virtual destructor ensuring clean termination of worker tasks.
    virtual ~ExampleSubsystem() noexcept override;

    /// @copydoc ISubsystem::initialize()
    /// @note Must be called from the main OS thread during engine bootstrap.
    virtual bool initialize() noexcept override;

    /// @copydoc ISubsystem::shutdown()
    virtual void shutdown() noexcept override;

    /// @brief Submits a work packet to the subsystem queue.
    /// @param[in] taskName Descriptive name of the submitted workload.
    /// @param[in] workloadSize Data payload size in bytes.
    /// @param[out] outTaskId Receives the unique tracking ID for the queued task.
    /// @return True if the task was successfully enqueued; false if buffer capacity was exceeded.
    [[nodiscard]] bool submitWork(
        const gp::StringView& taskName,
        const UInt32 workloadSize,
        UInt32& outTaskId
    );

    /// @brief Checks if the subsystem is currently executing active workloads.
    /// @return True if active jobs exist; false when idle.
    [[nodiscard]] bool hasActiveWork() const noexcept;

private:
    SubsystemFlags m_flags{ SubsystemFlags::None };
    UInt32 m_nextTaskId{ 1 };
    bool m_isInitialized{ false };
};

} // namespace gp
```

### Source Archetype (`ExampleSubsystem.cpp`)

```cpp
// Copyright (c) - Graphical Playground. All rights reserved.
// For more information, see https://graphical-playground/legal
// mailto:support AT graphical-playground DOT com

#include "ExampleSubsystem.hpp"

namespace gp
{

ExampleSubsystem::ExampleSubsystem(const SubsystemFlags flags) noexcept
    : m_flags(flags)
{
}

ExampleSubsystem::~ExampleSubsystem() noexcept
{
    if (m_isInitialized)
    {
        shutdown();
    }
}

bool ExampleSubsystem::initialize() noexcept
{
    if (m_isInitialized)
    {
        return true;
    }

    const bool isHeadless = (m_flags & SubsystemFlags::Headless) != SubsystemFlags::None;
    if (isHeadless)
    {
        // Deconstructive note: In headless mode, GPU pipelines are bypassed completely.
    }

    m_isInitialized = true;
    return true;
}

void ExampleSubsystem::shutdown() noexcept
{
    if (!m_isInitialized)
    {
        return;
    }

    m_isInitialized = false;
}

bool ExampleSubsystem::submitWork(
    const gp::StringView& taskName,
    const UInt32 workloadSize,
    UInt32& outTaskId
)
{
    if (!m_isInitialized || workloadSize == 0)
    {
        outTaskId = 0;
        return false;
    }

    outTaskId = m_nextTaskId++;
    return true;
}

bool ExampleSubsystem::hasActiveWork() const noexcept
{
    return false;
}

} // namespace gp
```

---

## 9. Pre-Flight Verification Checklist

Before saving, submitting, or proposing any C++ code change, verify:

1. [ ] **Copyright Header:** Lines 1-3 match the exact 3-line legal notice.
2. [ ] **Header Guard:** `#pragma once` is present at the top of headers.
3. [ ] **Doxygen Complete:** Every function has `/// @brief`. Non-void functions have `/// @return`. Parameters have `/// @param[in/out/in,out]`. Overrides have `/// @copydoc Base::method()` + optional `/// @note`.
4. [ ] **Deconstructive Clarity:** Technical quirks, threading, or memory ownership explicitly noted via `/// @details` or `/// @note`.
5. [ ] **No Raw `auto`:** All types are explicit (unless lambda binding or verbose iterator).
6. [ ] **Explicit Captures:** All lambdas use explicit capture lists (`[this, &x]`, never `[&]` or `[=]`).
7. [ ] **Naming Prefixes:** Members have `m_`, globals `g_`, constants `k`, interfaces `I`, macros `GP_`.
8. [ ] **Allman Braces:** Every brace `{` and `}` sits on its own line. No single-line blocks without braces.
9. [ ] **Pointer/Reference Spacing:** `Type* name` and `const Type& name` (asterisk/ampersand bound to type).
10. [ ] **No Global Usings:** No `using namespace` in global scope.
11. [ ] **Trailing Blank Line:** File ends with a single newline.

```cpp
/// @brief Allocates a contiguous block of bytes from the internal linear arena.
/// @details Bumps the internal offset aligned to the hardware cache line boundary.
///          Does not perform individual frees; memory is reclaimed on arena reset.
/// @note Thread-safe for single-producer scenarios; multi-threaded callers must synchronize.
/// @param[in] sizeInBytes Total allocation size requested. Must be greater than zero.
/// @param[in] alignment Byte alignment constraint; must be a power of two.
/// @param[out] outActualAllocated Receives the real allocated size after alignment padding.
/// @return Pointer to the aligned memory block, or nullptr if arena capacity is exhausted.
[[nodiscard]] void* allocate(
    const UInt32 sizeInBytes,
    const UInt32 alignment,
    UInt32& outActualAllocated
) noexcept;
```

---

## 3. Naming Conventions Cheat Sheet

All code uses U.S. English spelling.

| Category | Convention | Prefix / Suffix | Examples |
| :--- | :--- | :--- | :--- |
| **Classes / Structs** | PascalCase | None | `Application`, `WindowDesc`, `EngineClock` |
| **Interfaces** | PascalCase | `I` prefix | `IWindow`, `IApplicationBackend`, `IInputSystem` |
| **Methods / Functions**| camelCase | Verb / Query | `calculateBounds()`, `createWindow()`, `pumpEvents()` |
| **Boolean Queries** | camelCase | `is`, `has`, `should`, `can` | `isVisible()`, `hasData()`, `shouldClose()`, `canExecute()` |
| **Local Variables** | camelCase | None | `deltaSeconds`, `totalLeaves`, `windowHandle` |
| **Member Variables** | camelCase | `m_` prefix | `m_isRunning`, `m_mainWindow`, `m_clock` |
| **Global Variables** | camelCase | `g_` prefix | `g_engineState`, `g_defaultAllocator` |
| **Constants / Statics**| PascalCase | `k` prefix | `kMaxPathLength`, `kDefaultDpi`, `kInvalidId` |
| **Macros** | ALL_CAPS | `GP_` prefix | `GP_FORCEINLINE`, `GP_ENABLE_ENUM_BITWISE_OPERATIONS` |
| **Template Parameters**| PascalCase | `In` prefix | `template <typename InElementType>` |
| **Out Parameters** | camelCase | `out` prefix | `outResult`, `outBytesWritten` |
| **Enum Types** | PascalCase | None | `enum class WindowMode : UInt8` |
| **Enum Enumerators** | PascalCase | `None = 0` for flags | `WindowMode::Fullscreen`, `WindowFlashMode::UntilFocused` |

---

## 4. Fundamental Types & Engine Primitives

Never assume integer sizes. Never use `BOOL` (use `bool`). Never use raw `int` for serialized or replicated data.

```cpp
// Fixed-width integer primitives:
Int8,  UInt8    // 1 byte
Int16, UInt16   // 2 bytes
Int32, UInt32   // 4 bytes
Int64, UInt64   // 8 bytes

// Floating point:
Float32 (float)  // 4 bytes
Float64 (double) // 8 bytes

// Pointers & standard null:
nullptr         // NEVER use NULL or 0

// Engine Containers & Core Utilities:
gp::Array<T>       gp::String          gp::StringView
gp::Map<K, V>      gp::Set<T>          gp::Name
gp::UniquePtr<T>   gp::SharedPtr<T>    gp::Atomic<T>
```

---

## 5. Modern C++ Language Rules (C++20 / C++23)

### Prohibition of `auto`
**Do not use `auto`.** Types must be explicitly visible to readers and diff tools.
- **Allowed exceptions only:**
  1. Binding a lambda instance: `const auto callback = [...]() { ... };`
  2. Iterators whose verbose types impair readability: `for (auto it = map.begin(); it != map.end(); ++it)`
  3. Highly complex template expressions where the type cannot be reasonably discerned.
- **Never** use C++20 structured bindings (`auto [x, y] = ...`).
- When `auto` is legitimately permitted, always retain `const`, `*`, or `&` decorators: `const auto* item = ...`.

### Lambda Captures & Safety
- **Forbidden:** Default capture modes `[&]` and `[=]`.
- **Mandatory:** Explicit capture lists: `[this, &desc, timeoutSeconds]`.
- **Deferred Lambdas:** Never capture local variables or `this` by reference in deferred execution lambdas.
- **Return Types:** Specify explicit trailing return types for multi-line or non-trivial lambdas: `[]() -> bool { ... }`.

### Strongly-Typed Enums & Bitwise Flags
- Always use `enum class` with an explicit underlying type: `enum class WindowStyle : UInt8 { ... };`.
- For bitwise flags, define `None = 0x00` and use `GP_ENABLE_ENUM_BITWISE_OPERATIONS(EnumType)`.
- Check flags against `None`: `if ((flags & WindowFlags::Resizable) != WindowFlags::None)`.

### Const-Correctness
- Pass non-mutated parameters by `const T&` or `const T*`.
- Mark member functions `const` if they do not modify logical state.
- Prefer `const` on local variables and by-value parameters (`const Int32 count = 10;`) to guarantee immutability.
- **Never return by `const` value:** `const gp::Array<T> getData()` is banned (inhibits move semantics). Return `gp::Array<T>` or `const gp::Array<T>&`.

### Overriding Virtual Functions
Overriding methods must specify **both** `virtual` and `override`:
```cpp
// Correct:
virtual void update() override;

// Incorrect:
void update() override;
virtual void update();
```

---

## 6. Code Formatting & Allman Braces

Follow `.clang-format` conventions strictly:

### Allman Braces (Braces on New Line)
Braces are **always placed on their own line** for namespaces, classes, functions, if-else, switch, and loops.
```cpp
// Bad:
if (isValid) { return; }
void reset() { m_count = 0; }

// Good:
if (isValid)
{
    return;
}

void reset()
{
    m_count = 0;
}
```

### Control Flow
- Single-statement blocks **must** be enclosed in braces.
- In multi-way `if / else if / else`, indent `else if` to the same column as `if`.
- Switch statements:
  - Every case must terminate with `break`, `return`, `continue`, or an explicit `// falls through` comment.
  - Always provide a `default: break;` case.
- No space between function name and opening parenthesis: `initialize(param)` (not `initialize (param)`).
- Pointer and reference alignment: Attach `*` or `&` to the type, followed by a single space: `ShaderType* shaderPtr`, `const Event& ev`.

---

## 7. Physical Dependencies & Architectural Decoupling

1. **Header Hygiene:**
   - Always protect headers with `#pragma once`.
   - Prefer forward declarations in headers; only `#include` headers required for definitions.
   - Use fine-grained includes (e.g. `#include "time/EngineClock.hpp"`, never `#include "Core.hpp"`).
2. **Unity Build Safety:**
   - **Never** place `using namespace` in global scope, even in `.cpp` files.
   - Scoped using aliases inside namespaces or function bodies are permitted.
3. **Platform Abstraction (HAL):**
   - Platform-specific code belongs **only** in `/source/runtime/hal/private/[PLATFORM]/...`.
   - Never sprinkle `#ifdef PLATFORM_WINDOWS` in portable engine code. Abstract differences behind HAL interfaces or static platform helpers.

---

## 8. Complete Reference Implementation Archetypes

### Header Archetype (`ExampleSubsystem.hpp`)

```cpp
// Copyright (c) - Graphical Playground. All rights reserved.
// For more information, see https://graphical-playground/legal
// mailto:support AT graphical-playground DOT com

#pragma once

#include "CoreMinimal.hpp"
#include "memory/pointers/UniquePtr.hpp"
#include "subsystem/ISubsystem.hpp"

namespace gp
{

/// @brief Execution mode flags for subsystem initialization.
enum class SubsystemFlags : UInt8
{
    None        = 0x00,
    Headless    = 0x01,
    EnableAudio = 0x02,
    EnableGPU   = 0x04
};

GP_ENABLE_ENUM_BITWISE_OPERATIONS(SubsystemFlags)

/// @brief Concrete implementation of an engine subsystem managing background frame workloads.
/// @details Operates on dedicated worker threads scheduled by the task graph orchestrator.
class ExampleSubsystem final : public ISubsystem
{
public:
    /// @brief Constructs the subsystem with specified execution flags.
    /// @param[in] flags Bitmask configuration options.
    explicit ExampleSubsystem(const SubsystemFlags flags = SubsystemFlags::None) noexcept;

    /// @brief Virtual destructor ensuring clean termination of worker tasks.
    virtual ~ExampleSubsystem() noexcept override;

    /// @copydoc ISubsystem::initialize()
    /// @note Must be called from the main OS thread during engine bootstrap.
    virtual bool initialize() noexcept override;

    /// @copydoc ISubsystem::shutdown()
    virtual void shutdown() noexcept override;

    /// @brief Submits a work packet to the subsystem queue.
    /// @param[in] taskName Descriptive name of the submitted workload.
    /// @param[in] workloadSize Data payload size in bytes.
    /// @param[out] outTaskId Receives the unique tracking ID for the queued task.
    /// @return True if the task was successfully enqueued; false if buffer capacity was exceeded.
    [[nodiscard]] bool submitWork(
        const gp::StringView& taskName,
        const UInt32 workloadSize,
        UInt32& outTaskId
    );

    /// @brief Checks if the subsystem is currently executing active workloads.
    /// @return True if active jobs exist; false when idle.
    [[nodiscard]] bool hasActiveWork() const noexcept;

private:
    SubsystemFlags m_flags{ SubsystemFlags::None };
    UInt32 m_nextTaskId{ 1 };
    bool m_isInitialized{ false };
};

} // namespace gp
```

### Source Archetype (`ExampleSubsystem.cpp`)

```cpp
// Copyright (c) - Graphical Playground. All rights reserved.
// For more information, see https://graphical-playground/legal
// mailto:support AT graphical-playground DOT com

#include "ExampleSubsystem.hpp"

namespace gp
{

ExampleSubsystem::ExampleSubsystem(const SubsystemFlags flags) noexcept
    : m_flags(flags)
{
}

ExampleSubsystem::~ExampleSubsystem() noexcept
{
    if (m_isInitialized)
    {
        shutdown();
    }
}

bool ExampleSubsystem::initialize() noexcept
{
    if (m_isInitialized)
    {
        return true;
    }

    const bool isHeadless = (m_flags & SubsystemFlags::Headless) != SubsystemFlags::None;
    if (isHeadless)
    {
        // Deconstructive note: In headless mode, GPU pipelines are bypassed completely.
    }

    m_isInitialized = true;
    return true;
}

void ExampleSubsystem::shutdown() noexcept
{
    if (!m_isInitialized)
    {
        return;
    }

    m_isInitialized = false;
}

bool ExampleSubsystem::submitWork(
    const gp::StringView& taskName,
    const UInt32 workloadSize,
    UInt32& outTaskId
)
{
    if (!m_isInitialized || workloadSize == 0)
    {
        outTaskId = 0;
        return false;
    }

    outTaskId = m_nextTaskId++;
    return true;
}

bool ExampleSubsystem::hasActiveWork() const noexcept
{
    return false;
}

} // namespace gp
```

---

## 9. Pre-Flight Verification Checklist

Before saving, submitting, or proposing any C++ code change, verify:

1. [ ] **Copyright Header:** Lines 1-3 match the exact 3-line legal notice.
2. [ ] **Header Guard:** `#pragma once` is present at the top of headers.
3. [ ] **Doxygen Complete:** Every function has `/// @brief`. Non-void functions have `/// @return`. Parameters have `/// @param[in/out/in,out]`. Overrides have `/// @copydoc Base::method()` + optional `/// @note`.
4. [ ] **Deconstructive Clarity:** Technical quirks, threading, or memory ownership explicitly noted via `/// @details` or `/// @note`.
5. [ ] **No Raw `auto`:** All types are explicit (unless lambda binding or verbose iterator).
6. [ ] **Explicit Captures:** All lambdas use explicit capture lists (`[this, &x]`, never `[&]` or `[=]`).
7. [ ] **Naming Prefixes:** Members have `m_`, globals `g_`, constants `k`, interfaces `I`, macros `GP_`.
8. [ ] **Allman Braces:** Every brace `{` and `}` sits on its own line. No single-line blocks without braces.
9. [ ] **Pointer/Reference Spacing:** `Type* name` and `const Type& name` (asterisk/ampersand bound to type).
10. [ ] **No Global Usings:** No `using namespace` in global scope.
11. [ ] **Trailing Blank Line:** File ends with a single newline.
