# Unit Testing Conventions for gp-engine

This reference outlines GoogleTest suite design, naming standards, and execution conventions for `gp-engine`.

---

## 1. Test Suite & Case Naming Conventions

Follow descriptive PascalCase names structured as:
`TEST(FeatureOrClassTest, Scenario_ExpectedBehavior)`

### Good Examples:
- `TEST(Vector4Test, DefaultConstructor_InitializesHomogeneousPoint)`
- `TEST(SPSCRingBufferTest, PushWhenFull_ReturnsFalseWithoutOverwriting)`
- `TEST(AtomicTest, FetchAdd_ReturnsPreviousValueAndAppliesDelta)`
- `TEST(UniquePtrTest, MoveAssignment_TransfersOwnershipAndClearsSource)`

### Bad Examples:
- `TEST(Test1, Works)` (Vague, lacks scenario and expectation)
- `TEST(VectorTest, test_math)` (Violates PascalCase convention)

---

## 2. Fatal vs. Non-Fatal Assertions

| Macro | Type | Failure Behavior | When to Use |
| :--- | :--- | :--- | :--- |
| `EXPECT_*` | Non-fatal | Records failure; continues executing the rest of the test case. | Normal property and value assertions. |
| `ASSERT_*` | Fatal | Records failure; immediately exits the current test function. | Preconditions, pointer validity before dereference, buffer initialization. |

```cpp
// Correct usage pattern:
void* buffer = allocator.allocate(64);
ASSERT_NE(buffer, nullptr); // Fatal: aborts before dereference if allocation failed

EXPECT_EQ(allocator.getAllocatedBytes(), 64u); // Non-fatal
```

---

## 3. Floating-Point Comparison Rules

Never compare floating-point values using `EXPECT_EQ` or `operator==`, as compiler optimizations and fused multiply-add (FMA) instructions produce minute rounding disparities.

- **For single-precision (`Float32` / `float`):** Use `EXPECT_FLOAT_EQ(actual, expected)`.
- **For double-precision (`Float64` / `double`):** Use `EXPECT_DOUBLE_EQ(actual, expected)`.
- **For iterative algorithms (normalization, inverse square root, quaternions):** Use `EXPECT_NEAR(actual, expected, maxError)`:
  ```cpp
  EXPECT_NEAR(vec.length(), 1.0f, 1e-4f);
  ```

---

## 4. Test Isolation & Determinism

1. **No Shared Mutable State:** Tests must never depend on state left by a preceding test. Static counters or singleton structures must be reset inside `SetUp()` or via an explicit `reset()` call.
2. **Deterministic Concurrency:** Avoid arbitrary delays (`std::this_thread::sleep_for(100ms)`). Use atomic synchronization, condition variables, or yield loops.
3. **No File System Side Effects:** Unit tests must not create un-cleaned scratch files in the repository root. If temp files are required, write to a designated transient test directory and clean up in `TearDown()`.

