# Unit Test Patterns in gp-engine

This reference provides idiomatic test patterns extracted directly from `source/runtime/core/tests`.

---

## 1. Mathematical Vector & Matrix Testing (`maths/`)

From `source/runtime/core/tests/maths/vector/Vector4.tests.cpp`:

### Typed Fixture for Scalar and Float Types
```cpp
template <typename T>
class Vector4Test : public ::testing::Test
{
protected:
    const T zero = T{ 0 };
    const T one  = T{ 1 };
    const T half = T{ 0.5 };
};

using FloatingPointTypes = ::testing::Types<gp::Float32, gp::Float64>;
TYPED_TEST_SUITE(Vector4Test, FloatingPointTypes);
```

### Floating-Point Tolerance Comparisons
- For normalized vectors or trigonometric operations, never use exact equality. Use `EXPECT_NEAR`:
```cpp
TYPED_TEST(Vector4Test, NormalizationProducesUnitLength)
{
    Vector4<TypeParam> vec(TypeParam{ 1.0 }, TypeParam{ 2.0 }, TypeParam{ 3.0 }, TypeParam{ 4.0 });
    Vector4<TypeParam> normalized = vec.normalized();

    EXPECT_NEAR(normalized.length(), this->one, static_cast<TypeParam>(1e-5));
}
```

---

## 2. Memory & Smart Pointer Testing (`memory/`)

From `source/runtime/core/tests/memory/pointers/UniquePtr.tests.cpp`:

### Custom Stateful Deleter Verification
```cpp
struct StatefulDeleter
{
    int* deleteCounter{ nullptr };

    explicit constexpr StatefulDeleter(int* counter) : deleteCounter(counter) {}

    template <typename T>
    constexpr void operator()(T* ptr) const noexcept
    {
        if (ptr)
        {
            (*deleteCounter)++;
            delete ptr;
        }
    }
};

TEST(UniquePtrTest, CustomDeleterInvokedOnResetAndDestruction)
{
    int deleteCount = 0;
    {
        UniquePtr<int, StatefulDeleter> ptr(new int(42), StatefulDeleter(&deleteCount));
        EXPECT_EQ(deleteCount, 0);

        ptr.reset(new int(100));
        EXPECT_EQ(deleteCount, 1);
    }
    EXPECT_EQ(deleteCount, 2);
}
```

---

## 3. Monadic & Error Handling Testing (`templates/`)

From `source/runtime/core/tests/templates/Expected.tests.cpp`:

### Value vs. Error State Transitions
```cpp
TEST(ExpectedTest, ValueAndUnexpectedBranches)
{
    Expected<int, gp::String> successValue(42);
    ASSERT_TRUE(successValue.hasValue());
    EXPECT_EQ(successValue.value(), 42);

    Expected<int, gp::String> failureValue(Unexpected<gp::String>("Out of memory"));
    ASSERT_FALSE(failureValue.hasValue());
    EXPECT_EQ(failureValue.error(), "Out of memory");
}
```

---

## 4. Atomic Concurrency Stress Testing (`threading/`)

From `source/runtime/core/tests/threading/atomics/Atomic.tests.cpp`:

### Contended Compare-Exchange Weak Loop
```cpp
TEST(AtomicConcurrencyTest, MultiThreadedCompareExchangeWeakLoop)
{
    constexpr gp::UInt32 kThreadCount = 8u;
    constexpr gp::UInt32 kIterationsPerThread = 10000u;

    Atomic<gp::UInt64> sharedCounter(0ULL);
    std::vector<std::thread> workers;
    workers.reserve(kThreadCount);

    for (gp::UInt32 t = 0u; t < kThreadCount; ++t)
    {
        workers.emplace_back([&sharedCounter]()
        {
            for (gp::UInt32 i = 0u; i < kIterationsPerThread; ++i)
            {
                gp::UInt64 expected = sharedCounter.load(MemoryOrder::Relaxed);
                while (!sharedCounter.compareExchangeWeak(
                    expected,
                    expected + 1ULL,
                    MemoryOrder::AcqRel,
                    MemoryOrder::Relaxed))
                {
                    // expected is automatically updated with current value on failure
                }
            }
        });
    }

    for (std::thread& worker : workers)
    {
        worker.join();
    }

    const gp::UInt64 expectedTotal = static_cast<gp::UInt64>(kThreadCount) * kIterationsPerThread;
    EXPECT_EQ(sharedCounter.load(MemoryOrder::Acquire), expectedTotal);
}
```

---

## 5. Lock-Free SPSC Ring Buffer Testing (`containers/`)

From `source/runtime/core/tests/containers/queues/SPSCRingBuffer.tests.cpp`:

### Non-Power-of-Two Capacity Rounding
```cpp
TEST(SPSCRingBufferTest, AutomaticallyRoundsCapacityToNextPowerOfTwo)
{
    SPSCRingBuffer<int> queue;

    EXPECT_TRUE(queue.initialize(7u));
    EXPECT_EQ(queue.capacity(), 8u);

    EXPECT_TRUE(queue.initialize(9u));
    EXPECT_EQ(queue.capacity(), 16u);
}
```

### Full Queue and Empty Queue Guarding
```cpp
TEST(SPSCRingBufferTest, FullAndEmptyBounds)
{
    SPSCRingBuffer<int> queue;
    ASSERT_TRUE(queue.initialize(2u));

    EXPECT_TRUE(queue.tryPush(1));
    EXPECT_TRUE(queue.tryPush(2));

    // Full: third push must fail safely without corruption
    EXPECT_FALSE(queue.tryPush(3));

    int val = 0;
    EXPECT_TRUE(queue.tryPop(val));
    EXPECT_EQ(val, 1);

    EXPECT_TRUE(queue.tryPop(val));
    EXPECT_EQ(val, 2);

    // Empty: subsequent pop must fail cleanly
    EXPECT_FALSE(queue.tryPop(val));
}
```

