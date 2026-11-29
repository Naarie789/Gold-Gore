---
name: writing-unit-tests
description: Writes, extends, or refactors GoogleTest unit tests for Graphical Playground (gp-engine) C++ code. Use when adding test coverage for engine modules, verifying contracts, testing lock-free concurrency, testing concepts, or writing regression tests.
---

# Writing Unit Tests

## Objective

Author deterministic, maintainable, and high-coverage unit tests for Graphical Playground (`gp-engine`) using GoogleTest (`gtest`).

Tests in `gp-engine` are **co-located contracts** (see [ADR-0006](file:///c:/Users/Mallow/Code/GraphicalPlayground/gp-engine/docs/adr/ADR-0006.md)): they live directly inside the module under `tests/`, mirroring the `public/` directory layout. They serve as verifiable specifications for deconstructed engine mechanics: memory safety, lifecycle tracking, lock-free concurrency, concept satisfaction, and mathematical accuracy.

---

## 1. Test Architecture & File Organization

### Directory Mirroring & Co-Location
Test files reside in `source/<lifecycle>/<module>/tests/` and mirror the public header path:

```text
source/runtime/core/
  public/
    containers/
      queues/
        SPSCRingBuffer.hpp
    maths/
      vector/
        Vector4.hpp
    threading/
      atomics/
        Atomic.hpp
  tests/
    containers/
      queues/
        SPSCRingBuffer.tests.cpp    <-- Mirrors public/containers/queues/
    maths/
      vector/
        Vector4.tests.cpp           <-- Mirrors public/maths/vector/
    threading/
      atomics/
        Atomic.tests.cpp            <-- Mirrors public/threading/atomics/
```

- **Naming Convention:** `<Component>.tests.cpp` (always singular component name followed by `.tests.cpp`).
- **Build Opt-In:** Co-located tests are activated in module `CMakeLists.txt` via `gpEnableTests()` or `gpTargetSetTestsEnabled(TRUE)`.

---

## 2. Mandatory File Header & Namespaces

Every test file must start with the standard 3-line copyright notice and wrap tests within the matching subsystem test namespace:

```cpp
// Copyright (c) - Graphical Playground. All rights reserved.
// For more information, see https://graphical-playground/legal
// mailto:support AT graphical-playground DOT com

#include <gtest/gtest.h>
#include "subsystem/Component.hpp"

namespace gp::[subsystem]::tests
{

// Tests go here

} // namespace gp::[subsystem]::tests
```

Common test namespaces:
- `gp::tests`
- `gp::math::tests`
- `gp::thread::tests`
- `gp::memory::tests`

---

## 3. GoogleTest Test Categories in gp-engine

### A. Standard Unit Test (`TEST`)
Used for single-type or non-templated classes:

```cpp
TEST(SPSCRingBufferInitializationTest, DefaultUninitializedState)
{
    SPSCRingBuffer<int> queue;

    EXPECT_FALSE(queue.isValid());
    EXPECT_EQ(queue.capacity(), 0u);
    EXPECT_TRUE(queue.isEmptyApprox());
}
```

### B. Typed Template Test Suite (`TYPED_TEST`)
Used for templated containers, math types, and atomics parameterized over multiple types (e.g. `Vector4<float>`, `Vector4<double>`, `Atomic<Int32>`, `Atomic<UInt64>`):

```cpp
template <typename T>
class Vector4Test : public ::testing::Test
{
protected:
    const T zero = T{ 0 };
    const T one  = T{ 1 };
};

using FloatingPointTypes = ::testing::Types<gp::Float32, gp::Float64>;
TYPED_TEST_SUITE(Vector4Test, FloatingPointTypes);

TYPED_TEST(Vector4Test, DefaultConstructorInitializesHomogeneousPoint)
{
    Vector4<TypeParam> vec;

    EXPECT_EQ(vec.x, this->zero);
    EXPECT_EQ(vec.y, this->zero);
    EXPECT_EQ(vec.z, this->zero);
    EXPECT_EQ(vec.w, this->one);
}
```

### C. Compile-Time & `constexpr` Tests (`static_assert`)
Used for `constexpr` functions, memory orders, math operations, and compile-time evaluations:

```cpp
constexpr bool testConstexprOperations()
{
    Vector2<gp::Float32> vec(1.0f, 2.0f);
    return (vec.x == 1.0f && vec.y == 2.0f);
}

static_assert(testConstexprOperations(), "Constexpr Vector2 evaluation failed.");
```

### D. C++20 Concept Validation
Used to enforce static type constraints and compile-time rejection of invalid types:

```cpp
TEST(AtomicConceptTest, ValidAndInvalidAtomicValueTypes)
{
    // Valid atomic types
    EXPECT_TRUE(AtomicValue<gp::Int32>);
    EXPECT_TRUE(AtomicValue<gp::UInt64>);
    EXPECT_TRUE(AtomicValue<gp::Float32>);
    EXPECT_TRUE(AtomicValue<void*>);

    // Invalid atomic types (disallowed by concept)
    EXPECT_FALSE(AtomicValue<NonTrivialType>);
    EXPECT_FALSE(AtomicValue<Odd24BitStruct>);
    EXPECT_FALSE(AtomicValue<volatile gp::Int32>);
}
```

---

## 4. RAII & Lifecycle Tracking (`LifecycleTracker`)

When testing custom containers (`gp::Array`, `gp::UniquePtr`, `SPSCRingBuffer`, `Expected`, `Optional`), **always verify constructor, copy, move, and destructor semantics** using an anonymous-namespace `LifecycleTracker`:

```cpp
namespace
{

struct LifecycleTracker
{
    static inline int s_constructCount{ 0 };
    static inline int s_copyCount{ 0 };
    static inline int s_moveCount{ 0 };
    static inline int s_destructCount{ 0 };

    static void reset()
    {
        s_constructCount = 0;
        s_copyCount      = 0;
        s_moveCount      = 0;
        s_destructCount  = 0;
    }

    int id{ 0 };

    LifecycleTracker() noexcept : id(0) { ++s_constructCount; }
    explicit LifecycleTracker(int inId) noexcept : id(inId) { ++s_constructCount; }
    LifecycleTracker(const LifecycleTracker& other) noexcept : id(other.id) { ++s_copyCount; }
    LifecycleTracker(LifecycleTracker&& other) noexcept : id(other.id) { ++s_moveCount; other.id = -1; }

    LifecycleTracker& operator=(const LifecycleTracker& other) noexcept
    {
        id = other.id;
        ++s_copyCount;
        return *this;
    }

    LifecycleTracker& operator=(LifecycleTracker&& other) noexcept
    {
        id = other.id;
        other.id = -1;
        ++s_moveCount;
        return *this;
    }

    ~LifecycleTracker() noexcept { ++s_destructCount; }

    bool operator==(const LifecycleTracker& other) const noexcept { return id == other.id; }
};

} // namespace
```

### Testing Move & Destruction Guarantees:
```cpp
TEST(ContainerLifecycleTest, MoveSemanticsDoNotDuplicateObjects)
{
    LifecycleTracker::reset();
    {
        MyContainer<LifecycleTracker> container;
        container.emplace(42);

        EXPECT_EQ(LifecycleTracker::s_constructCount, 1);
        EXPECT_EQ(LifecycleTracker::s_copyCount, 0);

        MyContainer<LifecycleTracker> movedContainer(std::move(container));
        EXPECT_EQ(LifecycleTracker::s_copyCount, 0); // Must be zero copies!
    }
    EXPECT_EQ(LifecycleTracker::s_destructCount, LifecycleTracker::s_constructCount);
}
```

---

## 5. Multithreaded & Lock-Free Concurrency Stress Tests

For atomic structures, lock-free queues, and thread synchronization:
1. Use `std::thread` and `std::vector<std::thread>` to spawn concurrent workers.
2. Define explicit constant workload thresholds:
   ```cpp
   constexpr gp::UInt32 kThreadCount = 8u;
   constexpr gp::UInt32 kIterationsPerThread = 10000u;
   ```
3. Avoid arbitrary sleeps (`std::this_thread::sleep_for`). Synchronize worker start using an atomic latch or barrier.
4. Join all worker threads unconditionally before running assertions.
5. Assert final cumulative state deterministically.

```cpp
TEST(AtomicConcurrencyTest, MultiThreadedContendedIncrements)
{
    constexpr gp::UInt32 kThreadCount = 8u;
    constexpr gp::UInt32 kIterationsPerThread = 10000u;

    Atomic<gp::UInt32> counter(0u);
    std::vector<std::thread> workers;
    workers.reserve(kThreadCount);

    for (gp::UInt32 t = 0u; t < kThreadCount; ++t)
    {
        workers.emplace_back([&counter]()
        {
            for (gp::UInt32 i = 0u; i < kIterationsPerThread; ++i)
            {
                counter.fetchAdd(1u, MemoryOrder::Relaxed);
            }
        });
    }

    for (std::thread& worker : workers)
    {
        worker.join();
    }

    EXPECT_EQ(counter.load(MemoryOrder::Acquire), kThreadCount * kIterationsPerThread);
}
```

---

## 6. Assertion Conventions & Best Practices

| Assertion | Best For | Invariant |
| :--- | :--- | :--- |
| `EXPECT_EQ(a, b)` | Value equality | Non-fatal: test continues on failure. |
| `EXPECT_NE(a, b)` | Value inequality | Non-fatal. |
| `EXPECT_TRUE(cond)` | Boolean conditions | Non-fatal. |
| `EXPECT_FALSE(cond)`| Boolean conditions | Non-fatal. |
| `EXPECT_FLOAT_EQ(a, b)` | Single precision float | Compares within 4 ULPs (Units in the Last Place). |
| `EXPECT_DOUBLE_EQ(a, b)`| Double precision float | Compares within 4 ULPs. |
| `EXPECT_NEAR(a, b, eps)`| Custom tolerance math | Use when testing vector normalization or trigonometry. |
| `ASSERT_NE(ptr, nullptr)`| Critical preconditions | **Fatal:** aborts current test function immediately if pointer is null, preventing segfaults. |

- **Fatal vs Non-Fatal:** Use `ASSERT_*` when subsequent test statements would crash if the condition is false (e.g., asserting pointer non-null before dereferencing). Use `EXPECT_*` for general value verifications.
- **Floating Point:** Never use `EXPECT_EQ` on floating point numbers; use `EXPECT_FLOAT_EQ` or `EXPECT_NEAR`.

---

## 7. Complete Reference Test Archetype

```cpp
// Copyright (c) - Graphical Playground. All rights reserved.
// For more information, see https://graphical-playground/legal
// mailto:support AT graphical-playground DOT com

#include <gtest/gtest.h>
#include "containers/queues/SPSCRingBuffer.hpp"
#include <thread>
#include <vector>

namespace gp::tests
{

namespace
{

struct LifecycleTracker
{
    static inline int s_constructs{ 0 };
    static inline int s_destructs{ 0 };

    static void reset()
    {
        s_constructs = 0;
        s_destructs  = 0;
    }

    int value{ 0 };

    LifecycleTracker() noexcept : value(0) { ++s_constructs; }
    explicit LifecycleTracker(int v) noexcept : value(v) { ++s_constructs; }
    LifecycleTracker(const LifecycleTracker& other) noexcept : value(other.value) { ++s_constructs; }
    LifecycleTracker(LifecycleTracker&& other) noexcept : value(other.value) { ++s_constructs; other.value = -1; }
    ~LifecycleTracker() noexcept { ++s_destructs; }

    bool operator==(const LifecycleTracker& other) const noexcept { return value == other.value; }
};

} // namespace

TEST(SPSCRingBufferTest, CapacityRoundsToPowerOfTwo)
{
    SPSCRingBuffer<gp::Int32> buffer;

    EXPECT_TRUE(buffer.initialize(5u));
    EXPECT_EQ(buffer.capacity(), 8u);

    EXPECT_TRUE(buffer.initialize(17u));
    EXPECT_EQ(buffer.capacity(), 32u);
}

TEST(SPSCRingBufferTest, SingleThreadedPushPopLifecycle)
{
    LifecycleTracker::reset();
    {
        SPSCRingBuffer<LifecycleTracker> buffer;
        ASSERT_TRUE(buffer.initialize(4u));

        EXPECT_TRUE(buffer.tryPush(LifecycleTracker{ 10 }));
        EXPECT_TRUE(buffer.tryPush(LifecycleTracker{ 20 }));

        LifecycleTracker outItem{ 0 };
        ASSERT_TRUE(buffer.tryPop(outItem));
        EXPECT_EQ(outItem.value, 10);

        ASSERT_TRUE(buffer.tryPop(outItem));
        EXPECT_EQ(outItem.value, 20);

        EXPECT_FALSE(buffer.tryPop(outItem));
    }
    EXPECT_EQ(LifecycleTracker::s_constructs, LifecycleTracker::s_destructs);
}

TEST(SPSCRingBufferTest, ConcurrencySingleProducerSingleConsumer)
{
    constexpr gp::UInt32 kElementCount = 100000u;
    SPSCRingBuffer<gp::UInt32> buffer;
    ASSERT_TRUE(buffer.initialize(1024u));

    std::thread producer([&buffer]()
    {
        for (gp::UInt32 i = 0u; i < kElementCount; ++i)
        {
            while (!buffer.tryPush(i))
            {
                std::this_thread::yield();
            }
        }
    });

    std::vector<gp::UInt32> received;
    received.reserve(kElementCount);

    std::thread consumer([&buffer, &received]()
    {
        gp::UInt32 value = 0u;
        while (received.size() < kElementCount)
        {
            if (buffer.tryPop(value))
            {
                received.push_back(value);
            }
            else
            {
                std::this_thread::yield();
            }
        }
    });

    producer.join();
    consumer.join();

    ASSERT_EQ(received.size(), kElementCount);
    for (gp::UInt32 i = 0u; i < kElementCount; ++i)
    {
        EXPECT_EQ(received[i], i);
    }
}

} // namespace gp::tests
```

---

## 8. Pre-Flight Verification Checklist

Before saving, committing, or proposing any test file:

1. [ ] **Copyright Notice:** Lines 1-3 match the canonical 3-line notice.
2. [ ] **Co-Located Path:** File is in `source/<tier>/<module>/tests/` mirroring public header path (`<Component>.tests.cpp`).
3. [ ] **Namespace Matching:** Tests wrapped in `namespace gp::[subsystem]::tests`.
4. [ ] **Appropriate Test Type:** Standard tests (`TEST`), typed tests (`TYPED_TEST`), or compile-time (`static_assert`).
5. [ ] **Lifecycle Validation:** Non-trivial containers use `LifecycleTracker` to verify zero memory leaks and move semantics.
6. [ ] **Safe Assertions:** `ASSERT_NE` used for pointers before dereferencing; `EXPECT_*` used for values.
7. [ ] **Float Comparisons:** Uses `EXPECT_FLOAT_EQ` or `EXPECT_NEAR` (never `EXPECT_EQ` on floats).
8. [ ] **Deterministic Concurrency:** Thread stress tests avoid arbitrary sleeps and join all workers before asserting.
9. [ ] **Coding Style Adherence:** Allman braces on new lines, no unapproved `auto`, explicit primitives (`gp::UInt32`).
10. [ ] **Single Blank Line at EOF:** File terminates cleanly with a single newline.

namespace gp::[subsystem]::tests
{

// Tests go here

} // namespace gp::[subsystem]::tests
```

Common test namespaces:
- `gp::tests`
- `gp::math::tests`
- `gp::thread::tests`
- `gp::memory::tests`

---

## 3. GoogleTest Test Categories in gp-engine

### A. Standard Unit Test (`TEST`)
Used for single-type or non-templated classes:

```cpp
TEST(SPSCRingBufferInitializationTest, DefaultUninitializedState)
{
    SPSCRingBuffer<int> queue;

    EXPECT_FALSE(queue.isValid());
    EXPECT_EQ(queue.capacity(), 0u);
    EXPECT_TRUE(queue.isEmptyApprox());
}
```

### B. Typed Template Test Suite (`TYPED_TEST`)
Used for templated containers, math types, and atomics parameterized over multiple types (e.g. `Vector4<float>`, `Vector4<double>`, `Atomic<Int32>`, `Atomic<UInt64>`):

```cpp
template <typename T>
class Vector4Test : public ::testing::Test
{
protected:
    const T zero = T{ 0 };
    const T one  = T{ 1 };
};

using FloatingPointTypes = ::testing::Types<gp::Float32, gp::Float64>;
TYPED_TEST_SUITE(Vector4Test, FloatingPointTypes);

TYPED_TEST(Vector4Test, DefaultConstructorInitializesHomogeneousPoint)
{
    Vector4<TypeParam> vec;

    EXPECT_EQ(vec.x, this->zero);
    EXPECT_EQ(vec.y, this->zero);
    EXPECT_EQ(vec.z, this->zero);
    EXPECT_EQ(vec.w, this->one);
}
```

### C. Compile-Time & `constexpr` Tests (`static_assert`)
Used for `constexpr` functions, memory orders, math operations, and compile-time evaluations:

```cpp
constexpr bool testConstexprOperations()
{
    Vector2<gp::Float32> vec(1.0f, 2.0f);
    return (vec.x == 1.0f && vec.y == 2.0f);
}

static_assert(testConstexprOperations(), "Constexpr Vector2 evaluation failed.");
```

### D. C++20 Concept Validation
Used to enforce static type constraints and compile-time rejection of invalid types:

```cpp
TEST(AtomicConceptTest, ValidAndInvalidAtomicValueTypes)
{
    // Valid atomic types
    EXPECT_TRUE(AtomicValue<gp::Int32>);
    EXPECT_TRUE(AtomicValue<gp::UInt64>);
    EXPECT_TRUE(AtomicValue<gp::Float32>);
    EXPECT_TRUE(AtomicValue<void*>);

    // Invalid atomic types (disallowed by concept)
    EXPECT_FALSE(AtomicValue<NonTrivialType>);
    EXPECT_FALSE(AtomicValue<Odd24BitStruct>);
    EXPECT_FALSE(AtomicValue<volatile gp::Int32>);
}
```

---

## 4. RAII & Lifecycle Tracking (`LifecycleTracker`)

When testing custom containers (`gp::Array`, `gp::UniquePtr`, `SPSCRingBuffer`, `Expected`, `Optional`), **always verify constructor, copy, move, and destructor semantics** using an anonymous-namespace `LifecycleTracker`:

```cpp
namespace
{

struct LifecycleTracker
{
    static inline int s_constructCount{ 0 };
    static inline int s_copyCount{ 0 };
    static inline int s_moveCount{ 0 };
    static inline int s_destructCount{ 0 };

    static void reset()
    {
        s_constructCount = 0;
        s_copyCount      = 0;
        s_moveCount      = 0;
        s_destructCount  = 0;
    }

    int id{ 0 };

    LifecycleTracker() noexcept : id(0) { ++s_constructCount; }
    explicit LifecycleTracker(int inId) noexcept : id(inId) { ++s_constructCount; }
    LifecycleTracker(const LifecycleTracker& other) noexcept : id(other.id) { ++s_copyCount; }
    LifecycleTracker(LifecycleTracker&& other) noexcept : id(other.id) { ++s_moveCount; other.id = -1; }

    LifecycleTracker& operator=(const LifecycleTracker& other) noexcept
    {
        id = other.id;
        ++s_copyCount;
        return *this;
    }

    LifecycleTracker& operator=(LifecycleTracker&& other) noexcept
    {
        id = other.id;
        other.id = -1;
        ++s_moveCount;
        return *this;
    }

    ~LifecycleTracker() noexcept { ++s_destructCount; }

    bool operator==(const LifecycleTracker& other) const noexcept { return id == other.id; }
};

} // namespace
```

### Testing Move & Destruction Guarantees:
```cpp
TEST(ContainerLifecycleTest, MoveSemanticsDoNotDuplicateObjects)
{
    LifecycleTracker::reset();
    {
        MyContainer<LifecycleTracker> container;
        container.emplace(42);

        EXPECT_EQ(LifecycleTracker::s_constructCount, 1);
        EXPECT_EQ(LifecycleTracker::s_copyCount, 0);

        MyContainer<LifecycleTracker> movedContainer(std::move(container));
        EXPECT_EQ(LifecycleTracker::s_copyCount, 0); // Must be zero copies!
    }
    EXPECT_EQ(LifecycleTracker::s_destructCount, LifecycleTracker::s_constructCount);
}
```

---

## 5. Multithreaded & Lock-Free Concurrency Stress Tests

For atomic structures, lock-free queues, and thread synchronization:
1. Use `std::thread` and `std::vector<std::thread>` to spawn concurrent workers.
2. Define explicit constant workload thresholds:
   ```cpp
   constexpr gp::UInt32 kThreadCount = 8u;
   constexpr gp::UInt32 kIterationsPerThread = 10000u;
   ```
3. Avoid arbitrary sleeps (`std::this_thread::sleep_for`). Synchronize worker start using an atomic latch or barrier.
4. Join all worker threads unconditionally before running assertions.
5. Assert final cumulative state deterministically.

```cpp
TEST(AtomicConcurrencyTest, MultiThreadedContendedIncrements)
{
    constexpr gp::UInt32 kThreadCount = 8u;
    constexpr gp::UInt32 kIterationsPerThread = 10000u;

    Atomic<gp::UInt32> counter(0u);
    std::vector<std::thread> workers;
    workers.reserve(kThreadCount);

    for (gp::UInt32 t = 0u; t < kThreadCount; ++t)
    {
        workers.emplace_back([&counter]()
        {
            for (gp::UInt32 i = 0u; i < kIterationsPerThread; ++i)
            {
                counter.fetchAdd(1u, MemoryOrder::Relaxed);
            }
        });
    }

    for (std::thread& worker : workers)
    {
        worker.join();
    }

    EXPECT_EQ(counter.load(MemoryOrder::Acquire), kThreadCount * kIterationsPerThread);
}
```

---

## 6. Assertion Conventions & Best Practices

| Assertion | Best For | Invariant |
| :--- | :--- | :--- |
| `EXPECT_EQ(a, b)` | Value equality | Non-fatal: test continues on failure. |
| `EXPECT_NE(a, b)` | Value inequality | Non-fatal. |
| `EXPECT_TRUE(cond)` | Boolean conditions | Non-fatal. |
| `EXPECT_FALSE(cond)`| Boolean conditions | Non-fatal. |
| `EXPECT_FLOAT_EQ(a, b)` | Single precision float | Compares within 4 ULPs (Units in the Last Place). |
| `EXPECT_DOUBLE_EQ(a, b)`| Double precision float | Compares within 4 ULPs. |
| `EXPECT_NEAR(a, b, eps)`| Custom tolerance math | Use when testing vector normalization or trigonometry. |
| `ASSERT_NE(ptr, nullptr)`| Critical preconditions | **Fatal:** aborts current test function immediately if pointer is null, preventing segfaults. |

- **Fatal vs Non-Fatal:** Use `ASSERT_*` when subsequent test statements would crash if the condition is false (e.g., asserting pointer non-null before dereferencing). Use `EXPECT_*` for general value verifications.
- **Floating Point:** Never use `EXPECT_EQ` on floating point numbers; use `EXPECT_FLOAT_EQ` or `EXPECT_NEAR`.

---

## 7. Complete Reference Test Archetype

```cpp
// Copyright (c) - Graphical Playground. All rights reserved.
// For more information, see https://graphical-playground/legal
// mailto:support AT graphical-playground DOT com

#include <gtest/gtest.h>
#include "containers/queues/SPSCRingBuffer.hpp"
#include <thread>
#include <vector>

namespace gp::tests
{

namespace
{

struct LifecycleTracker
{
    static inline int s_constructs{ 0 };
    static inline int s_destructs{ 0 };

    static void reset()
    {
        s_constructs = 0;
        s_destructs  = 0;
    }

    int value{ 0 };

    LifecycleTracker() noexcept : value(0) { ++s_constructs; }
    explicit LifecycleTracker(int v) noexcept : value(v) { ++s_constructs; }
    LifecycleTracker(const LifecycleTracker& other) noexcept : value(other.value) { ++s_constructs; }
    LifecycleTracker(LifecycleTracker&& other) noexcept : value(other.value) { ++s_constructs; other.value = -1; }
    ~LifecycleTracker() noexcept { ++s_destructs; }

    bool operator==(const LifecycleTracker& other) const noexcept { return value == other.value; }
};

} // namespace

TEST(SPSCRingBufferTest, CapacityRoundsToPowerOfTwo)
{
    SPSCRingBuffer<gp::Int32> buffer;

    EXPECT_TRUE(buffer.initialize(5u));
    EXPECT_EQ(buffer.capacity(), 8u);

    EXPECT_TRUE(buffer.initialize(17u));
    EXPECT_EQ(buffer.capacity(), 32u);
}

TEST(SPSCRingBufferTest, SingleThreadedPushPopLifecycle)
{
    LifecycleTracker::reset();
    {
        SPSCRingBuffer<LifecycleTracker> buffer;
        ASSERT_TRUE(buffer.initialize(4u));

        EXPECT_TRUE(buffer.tryPush(LifecycleTracker{ 10 }));
        EXPECT_TRUE(buffer.tryPush(LifecycleTracker{ 20 }));

        LifecycleTracker outItem{ 0 };
        ASSERT_TRUE(buffer.tryPop(outItem));
        EXPECT_EQ(outItem.value, 10);

        ASSERT_TRUE(buffer.tryPop(outItem));
        EXPECT_EQ(outItem.value, 20);

        EXPECT_FALSE(buffer.tryPop(outItem));
    }
    EXPECT_EQ(LifecycleTracker::s_constructs, LifecycleTracker::s_destructs);
}

TEST(SPSCRingBufferTest, ConcurrencySingleProducerSingleConsumer)
{
    constexpr gp::UInt32 kElementCount = 100000u;
    SPSCRingBuffer<gp::UInt32> buffer;
    ASSERT_TRUE(buffer.initialize(1024u));

    std::thread producer([&buffer]()
    {
        for (gp::UInt32 i = 0u; i < kElementCount; ++i)
        {
            while (!buffer.tryPush(i))
            {
                std::this_thread::yield();
            }
        }
    });

    std::vector<gp::UInt32> received;
    received.reserve(kElementCount);

    std::thread consumer([&buffer, &received]()
    {
        gp::UInt32 value = 0u;
        while (received.size() < kElementCount)
        {
            if (buffer.tryPop(value))
            {
                received.push_back(value);
            }
            else
            {
                std::this_thread::yield();
            }
        }
    });

    producer.join();
    consumer.join();

    ASSERT_EQ(received.size(), kElementCount);
    for (gp::UInt32 i = 0u; i < kElementCount; ++i)
    {
        EXPECT_EQ(received[i], i);
    }
}

} // namespace gp::tests
```

---

## 8. Pre-Flight Verification Checklist

Before saving, committing, or proposing any test file:

1. [ ] **Copyright Notice:** Lines 1-3 match the canonical 3-line notice.
2. [ ] **Co-Located Path:** File is in `source/<tier>/<module>/tests/` mirroring public header path (`<Component>.tests.cpp`).
3. [ ] **Namespace Matching:** Tests wrapped in `namespace gp::[subsystem]::tests`.
4. [ ] **Appropriate Test Type:** Standard tests (`TEST`), typed tests (`TYPED_TEST`), or compile-time (`static_assert`).
5. [ ] **Lifecycle Validation:** Non-trivial containers use `LifecycleTracker` to verify zero memory leaks and move semantics.
6. [ ] **Safe Assertions:** `ASSERT_NE` used for pointers before dereferencing; `EXPECT_*` used for values.
7. [ ] **Float Comparisons:** Uses `EXPECT_FLOAT_EQ` or `EXPECT_NEAR` (never `EXPECT_EQ` on floats).
8. [ ] **Deterministic Concurrency:** Thread stress tests avoid arbitrary sleeps and join all workers before asserting.
9. [ ] **Coding Style Adherence:** Allman braces on new lines, no unapproved `auto`, explicit primitives (`gp::UInt32`).
10. [ ] **Single Blank Line at EOF:** File terminates cleanly with a single newline.

