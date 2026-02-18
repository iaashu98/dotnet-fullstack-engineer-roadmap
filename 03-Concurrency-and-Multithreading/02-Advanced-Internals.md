# Section 2: Concurrency & Multithreading — Advanced Internals

> **Part 2 of 3** — Concurrency & Multithreading Interview Guide  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

12. [System.Threading.Channels](#q12-explain-systemthreadingchannels-in-net-how-do-they-differ-from-blockingcollection-and-when-should-you-choose-channels)
13. [Async Locking Patterns](#q13-explain-async-locking-patterns-how-do-you-synchronize-access-to-a-shared-resource-in-async-code)
14. [Immutability as Concurrency Strategy](#q14-explain-immutability-as-a-concurrency-strategy-how-do-you-implement-immutable-patterns-in-net-for-thread-safety)
15. [Background Processing Patterns](#q15-explain-background-processing-patterns-in-aspnet-core-what-are-the-approaches-and-their-trade-offs)
16. [SpinLock and SpinWait](#q16-explain-the-spinlock-and-spinwait-types-when-are-they-appropriate)
17. [AsyncLocal vs ThreadLocal](#q17-what-is-asynclocal-and-how-does-it-differ-from-threadlocal-when-do-you-use-each)
18. [Producer-Consumer Pattern](#q18-explain-the-producer-consumer-pattern-in-net-what-are-the-implementation-options-and-trade-offs)

---

## Q12: System.Threading.Channels

**🔺 Advanced**

`System.Threading.Channels` is a high-performance, async-first producer-consumer library introduced in .NET Core 3.0. It provides a way for one or more producers to write data that is consumed by one or more readers, with built-in backpressure support.

### Two Channel Types
1.  **`Channel.CreateUnbounded<T>()`**: No capacity limit. `WriteAsync` never blocks. Writers are always accepted.
    *   **Risk:** If consumers are slower than producers, memory grows unbounded (OOM). Use only when you trust producer rate ≤ consumer rate.
2.  **`Channel.CreateBounded<T>(capacity)`**: Fixed capacity. When full, `WriteAsync` waits (applies backpressure).
    *   **FullMode:** `Wait` (Default), `DropNewest`, `DropOldest`, `DropWrite`.

### Key API
```csharp
var channel = Channel.CreateBounded<WorkItem>(new BoundedChannelOptions(100)
{
    SingleWriter = false,
    SingleReader = true, // Performance hint
    FullMode = BoundedChannelFullMode.Wait
});

// Producer
await channel.Writer.WriteAsync(item, cancellationToken);

// Consumer
await foreach (var item in channel.Reader.ReadAllAsync(cancellationToken))
{
    await ProcessAsync(item);
}

// Signal completion (Critical!)
channel.Writer.Complete();
```

### Channels vs BlockingCollection
1.  **Async:** `BlockingCollection` blocks threads (synchronous). `Channels` use `await` (async), not consuming threads while waiting.
2.  **Performance:** Channels are significantly faster (3-10x) in high-throughput scenarios, especially with `SingleReader=true`.
3.  **API:** Channels integrate cleanly with `IAsyncEnumerable` (`await foreach`).

### Internal Workings
Bounded channels maintain a Deque internally. When `SingleReader` is true, the reader path avoids locking. When both `SingleWriter` and `SingleReader` are true, it approaches lock-free performance.

### Common Mistakes
1.  **Forgetting `Writer.Complete()`**: Consumer waits forever.
2.  **Unbounded Channels**: Memory leaks if consumer is slow.
3.  **Missing Cancellation**: Hard to shut down cleanly.
4.  **Recreating Channels**: Create once, reuse. Don't create per-request.

---

## Q13: Async Locking Patterns

**🔺 Advanced**

You **cannot** use the `lock` keyword with async code because the C# compiler disallows `await` inside a lock block. `lock` is thread-affine, but async continuations may run on different threads.

### Solution 1: SemaphoreSlim(1, 1)
The standard approach for async mutual exclusion.
```csharp
private readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);

public async Task UpdateAsync()
{
    await _lock.WaitAsync();
    try
    {
        await _database.SaveChangesAsync();
    }
    finally
    {
        _lock.Release();
    }
}
```
*   **Key Behavior:** Non-reentrant. Calling `WaitAsync` twice from the same flow deadlocks.

### Solution 2: Nito.AsyncEx (AsyncLock)
Library by Stephen Cleary. Provides cleaner syntax and reentrancy support (tracks async context).
```csharp
using (await _lock.LockAsync()) { ... }
```

### Solution 3: Keyed Locking (Per-Entity)
Locking per OrderID instead of globally.
```csharp
private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();

public async Task ProcessOrderAsync(string orderId)
{
    var sem = _locks.GetOrAdd(orderId, _ => new SemaphoreSlim(1, 1));
    await sem.WaitAsync();
    try { ... } finally { sem.Release(); }
}
```
*   **Problem:** Semaphores accumulate. Requires a cleanup strategy (e.g., ref-counting or `AsyncKeyedLock` library).

### Common Mistakes
1.  **Sync-over-Async:** Using `lock` checks inside async methods.
2.  **Reentrancy Deadlocks:** `SemaphoreSlim` is not recursive.
3.  **Per-Request Locks:** Creating a `new SemaphoreSlim` inside the method means no synchronization at all.

---

## Q14: Immutability as Concurrency Strategy

**🔺 Advanced**

Immutability eliminates shared mutable state—the root cause of concurrency bugs. If an object cannot change, it is inherently thread-safe.

### Approaches in .NET
1.  **Records:** `public record User(string Name, ImmutableList<string> Roles);`
2.  **Init-only:** `public string Name { get; init; }`
3.  **Readonly Structs:** `public readonly struct Point(int X, int Y);`
4.  **Immutable Collections:** `ImmutableList<T>`, `ImmutableDictionary<K,V>`. Use structural sharing (O(log n) updates).

### Lock-Free Update Pattern
Create new state, then atomically swap the reference.
```csharp
private ImmutableList<Order> _orders = ImmutableList<Order>.Empty;

public void AddOrder(Order order)
{
    ImmutableList<Order> original, updated;
    do
    {
        original = _orders;
        updated = original.Add(order);
    } while (Interlocked.CompareExchange(ref _orders, updated, original) != original);
}
```
Readers always see a consistent snapshot. No locks required for reading.

### Trade-offs
1.  **Allocation:** Every update creates new objects. Higher GC pressure.
2.  **Performance:** `ImmutableDictionary` is slower than `ConcurrentDictionary`.
3.  **Simplicity:** No deadlocks, no race conditions.

### Uses
*   **Config:** Loaded once, read many times.
*   **Event Sourcing:** State acts as a snapshot.

---

## Q15: Background Processing Patterns

**🔺 Advanced**

### Pattern 1: Hosted Services (`BackgroundService`)
Base class for long-running tasks.
```csharp
public class Worker : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested) { ... }
    }
}
```
*   **Critical:** If `ExecuteAsync` throws, the Host shuts down (default behavior in .NET 6+). Wrap in try/catch!

### Pattern 2: PeriodicTimer (NET 6+)
Superior to `Task.Delay` loop. Accounts for execution time to maintain steady cadence.
```csharp
using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
while (await timer.WaitForNextTickAsync(ct)) { ... }
```

### Pattern 3: Queue-Based (Channel)
Decouple API from processing.
*   **API:** Write to `Channel`. Return 202 Accepted.
*   **Worker:** Read from `Channel`. Process async.

### Pattern 4: External Job Systems
For reliance/persistence (survive restarts).
*   **Hangfire:** Database-backed. Retries. Dashboard.
*   **Message Brokers:** RabbitMQ/Azure Service Bus.

### Comparison
*   **BackgroundService:** Simple, in-memory. fast. (Lost on crash).
*   **Hangfire/Broker:** Complex, persistent, reliable.

---

## Q16: SpinLock and SpinWait

**🔺 Advanced**

**SpinLock:** Low-level primitive that busy-waits (spins CPU) instead of blocking (sleeping) when contended. Avoids context switch cost (~5k cycles).

### Usage
```csharp
private SpinLock _spinLock = new SpinLock(); // MUST be field. NEVER readonly.

public void Update()
{
    bool lockTaken = false;
    try
    {
        _spinLock.Enter(ref lockTaken);
        // Critical section
    }
    finally { if (lockTaken) _spinLock.Exit(); }
}
```
**Warning:** `SpinLock` is a `struct`. Passing by value copies the lock (breaking sync). `readonly` field creates defensive copies (breaking sync).

**SpinWait:** Smart spinning. Spins first, then yields, then sleeps.

### When to Use
*   **Micro-optimizations:** Nanosecond-level critical sections.
*   **High Contention:** Where context switching is the bottleneck.
*   **NEVER:** If the critical section does I/O or blocks.

---

## Q17: AsyncLocal vs ThreadLocal

**🔺 Advanced**

*   **`ThreadLocal<T>`:** Value is tied to the **physical thread**.
*   **`AsyncLocal<T>`:** Value flows with the **async execution context**.

### The Problem
In async/await, a method starts on Thread A, awaits, and resumes on Thread B. `ThreadLocal` value stays on Thread A. `AsyncLocal` value moves to Thread B.

### Internal Workings
`AsyncLocal` stores value in `ExecutionContext`. It uses **Copy-On-Write**. Changes in a child task do NOT propagate back to the parent.

### Real-world Usage
1.  **`IHttpContextAccessor`:** Stores `HttpContext` in `AsyncLocal` so it's available throughout the request.
2.  **Tracing:** TraceIDs/SpanIDs flow via `AsyncLocal`.
3.  **Logging Scopes:** Correlation IDs.

### Recommendation
Use `AsyncLocal` for essentially everything in modern .NET async applications. Use `ThreadLocal` only for specific thread-bound optimizations (like object pooling).

---

## Q18: Producer-Consumer Pattern

**🔺 Advanced**

Decouples production from consumption.

### Implementations in .NET
1.  **`Channel<T>` (Recommended):** High throughput, async, backpressure.
2.  **`BlockingCollection<T>`:** Legacy, synchronous blocking.
3.  **`TPL Dataflow`:** Actor-based, pipeline linking, parallel processing blocks.
4.  **`Reactive Extensions (Rx)`:** Event streams, time-based operations (windowing/buffering).

### Patterns
*   **Fan-out:** 1 Producer -> Channel -> N Consumers (Load balancing).
*   **Fan-in:** N Producers -> Channel -> 1 Consumer (Aggregation).
*   **Pipeline:** Stage A -> Channel -> Stage B -> Channel -> Stage C.

### Trade-offs
*   **Channel:** Best performance (millions ops/sec).
*   **TPL Dataflow:** Best for complex DAGs (Directed Acyclic Graphs).
*   **BlockingCollection:** Easiest for simple console apps with dedicated threads.

### Common Mistakes
*   **Unbounded Buffers:** OOM.
*   **One-at-a-time:** Not batching DB inserts.
*   **Poison Messages:** Crashing the consumer loop on one bad item.

---

*End of Section 2 — Advanced Internals*
