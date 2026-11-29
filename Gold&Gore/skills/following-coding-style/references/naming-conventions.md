# Naming Conventions for gp-engine

This reference defines all naming rules and conventions used across `gp-engine`.

---

## 1. General Principles

- **Language:** Standard U.S. English spelling and grammar.
- **Descriptiveness:** Names must clearly communicate intent. Avoid over-abbreviation (`btn` -> `button`, `buf` -> `buffer`, `cnt` -> `count`).
- **Scope Proportionality:** The wider the scope of an identifier, the more descriptive and unambiguous its name must be.
- **Type vs. Instance Distinction:** Type definitions use PascalCase; instances and variables use camelCase.

---

## 2. Prefixes & Categories

| Scope / Category | Pattern | Prefix / Suffix | Examples |
| :--- | :--- | :--- | :--- |
| **Classes / Structs** | PascalCase | None | `Application`, `DisplayEvent`, `AudioBuffer` |
| **Interfaces** | PascalCase | `I` prefix | `IWindow`, `IApplicationBackend`, `IDialog` |
| **Member Variables** | camelCase | `m_` prefix | `m_mainWindow`, `m_isRunning`, `m_bufferSize` |
| **Global Variables** | camelCase | `g_` prefix | `g_gameState`, `g_windowSubsystem` |
| **Constants & Statics**| PascalCase | `k` prefix | `kMaxPathLength`, `kDefaultFrameRate`, `kInvalidIndex` |
| **Local Variables** | camelCase | None | `deltaSeconds`, `totalLeaves`, `windowHandle` |
| **Function Parameters**| camelCase | None | `deltaSeconds`, `bufferSize`, `descriptor` |
| **Out Parameters** | camelCase | `out` prefix | `outResult`, `outBytesWritten`, `outTaskId` |
| **Methods / Functions**| camelCase | Verb / Query | `initialize()`, `pumpEvents()`, `calculateBounds()` |
| **Boolean Queries** | camelCase | `is/has/should/can` | `isVisible()`, `hasData()`, `shouldClose()`, `canWrite()` |
| **Macros / Defines** | ALL_CAPS | `GP_` prefix | `GP_FORCEINLINE`, `GP_ENABLE_ENUM_BITWISE_OPERATIONS` |
| **Template Parameters**| PascalCase | `In` prefix | `InElementType`, `InKeyType`, `InValueType` |
| **Enum Classes** | PascalCase | None | `WindowFlashMode`, `SubsystemFlags` |
| **Enum Enumerators** | PascalCase | `None` for flags | `WindowFlashMode::Briefly`, `SubsystemFlags::None` |

---

## 3. Function & Method Naming Rules

### Action Functions (Procedures / Mutators)
Use a strong, clear verb followed by the object being operated on:
- `createWindow()`
- `destroyDevice()`
- `flushBuffer()`
- Avoid vague verbs like `handleEvent()` or `processData()`. Use specific actions: `dispatchWindowEvent()`, `parseMeshPayload()`.

### Value-Returning Functions
The name must clearly indicate what is returned:
- `getDisplayCount()`
- `findDisplayById()`
- `getBackendName()`

### Boolean Functions
Must ask an unambiguous true/false question:
- `isVisible()` (True means visible)
- `isInitialized()` (True means initialized)
- `hasText()` (True means text payload is non-empty)
- `shouldClose()` (True means close requested)

---

## 4. Parameter Direction Conventions

When a function returns results via reference parameters instead of a return value:
- Prefix the parameter name with `out` (e.g. `outResult`, `outBytesRead`).
- Annotate with `/// @param[out]` in Doxygen.

```cpp
bool readData(const UInt32 offset, const UInt32 size, UInt8* outBuffer);
```

---

## 5. Inclusive Language Standard

- Avoid exclusionary terminology or historical metaphors:
  - Use `allowlist` / `denylist` instead of `whitelist` / `blacklist`.
  - Use `primary` / `secondary` or `host` / `worker` instead of `master` / `slave`.
- Use gender-neutral pronouns: refer to hypothetical users/engineers as `they`/`them`/`their`, and components/systems as `it`/`its`.
