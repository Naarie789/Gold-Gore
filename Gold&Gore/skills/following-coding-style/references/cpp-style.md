# C++ Language & Formatting Rules for gp-engine

This reference details language features, compiler standards, and formatting rules for C++ code in `gp-engine`.

---

## 1. Language Standards & Portability

- **Baseline Standard:** Compiles with C++23 by default; requires minimum C++20.
- **Portability:** Code must compile across MSVC, Clang, and GCC without warnings.
- Compiler-specific intrinsics or attributes must be wrapped in `GP_` macros (e.g., `GP_FORCEINLINE`, `GP_NODISCARD`, `GP_LIFETIMEBOUND`).

---

## 2. Prohibition of `auto`

Graphical Playground enforces visible, explicit types for clarity in code reviews, diff tools, and GitHub viewers.

### Forbidden:
```cpp
// Bad:
auto count = getCount();
auto* window = createWindow();
const auto& desc = getDesc();
auto [key, value] = mapEntry; // Structured bindings forbidden
```

### Approved Exceptions:
```cpp
// 1. Binding lambda instances:
const auto comparisonPredicate = [](const Int32 a, const Int32 b) noexcept -> bool
{
    return a < b;
};

// 2. Excessively verbose iterator types:
for (auto it = m_activeWindows.cbegin(); it != m_activeWindows.cend(); ++it)
{
    // ...
}

// 3. Complex template expressions where the type cannot be reasonably discerned:
template <typename InContainerType>
void processElements(const InContainerType& container)
{
    const auto intermediateResult = deduceComplexTraits(container);
}
```

---

## 3. Lambda Expression Rules

- **Capture Modes:** Default captures `[&]` and `[=]` are strictly banned.
- **Explicit Captures:** List captured entities individually: `[this, &buffer, timeoutSeconds]`.
- **Deferred Lambdas:**
  - Never capture local variables by reference in lambdas stored or executed asynchronously.
  - Never capture `this` implicitly.
- **Trailing Return Types:** Required on multi-line or non-trivial lambdas:
  ```cpp
  const auto validator = [limit](const UInt32 value) noexcept -> bool
  {
      return value <= limit;
  };
  ```

---

## 4. Strongly-Typed Enums & Bitwise Flags

All enums must be `enum class` with explicitly declared underlying types:

```cpp
enum class WindowFlashMode : UInt8
{
    Briefly,
    UntilFocused
};
```

### Bitwise Flag Enums

```cpp
enum class WindowFlags : UInt32
{
    None        = 0x00,
    Resizable   = 0x01,
    Borderless  = 0x02,
    AlwaysOnTop = 0x04,
    Transparent = 0x08
};

GP_ENABLE_ENUM_BITWISE_OPERATIONS(WindowFlags)

// Truth checking requires explicit comparison to None:
if ((flags & WindowFlags::Resizable) != WindowFlags::None)
{
    enableResizing();
}
```

---

## 5. Const-Correctness & Move Semantics

- Declare non-mutated parameters as `const T&` or `const T*`.
- Mark methods `const` if they do not modify the object's observable state.
- Use `const` on local variables and by-value parameters (`const Int32 count`) to prevent accidental reassignments.
- **Move Semantics:** Use `gp::moveTemp()` or `std::move` when sinking values into containers.
- **Never return by `const` value:**
  ```cpp
  // Bad - inhibits move semantics:
  const gp::Array<gp::String> getNames();

  // Good:
  gp::Array<gp::String> getNames();
  const gp::Array<gp::String>& getNamesView() const;
  ```

---

## 6. Formatting & Allman Braces

Follow Allman style: open and close braces on their own lines.

```cpp
namespace gp
{

class SampleClass
{
public:
    void execute(const bool shouldRun)
    {
        if (shouldRun)
        {
            process();
        }
        else
        {
            bypass();
        }
    }
};

} // namespace gp
```

## 7. C++ Attributes

use C++ attributes for compiler hints and static analysis:

- `[[nodiscard]]` for functions whose return values must be used.
- `[[maybe_unused]]` for variables or parameters that may not be used.
- `[[likely]]` and `[[unlikely]]` for branch prediction hints.
- `[[fallthrough]]` for intentional fall-through in switch statements.
- `[[deprecated("message")]]` for marking deprecated functions or types.
- `[[nodiscard("message")]]` for functions whose return values must be used, with a custom message.

Use a maximum of `constexpr` and `inline` where appropriate for compile-time evaluation and linkage.
Use `noexcept` a lot because the engine is compiled with exceptions disabled.

- **Single-statement blocks:** Always wrap with `{` and `}` on separate lines.
- **Switch statements:**
  - Explicit control transfer (`break`, `return`, `continue`, or `// falls through`).
  - Always provide `default: break;`.
- **Indentation:** 4 spaces per level. No tabs.
- **Pointer/Reference formatting:** Space to the right only: `ShaderType* shaderPtr`, `const RenderPassDesc& desc`.
- **Include guards:** `#pragma once` at top of every header.
- **Blank line at EOF:** Always end `.hpp` and `.cpp` files with a single newline.
