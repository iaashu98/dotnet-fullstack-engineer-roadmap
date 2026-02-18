# Section 1: Concurrency & Multithreading — Core Concepts

> **Part 1 of 3** — Concurrency & Multithreading Interview Guide  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

### Basic
1. [Lock vs Monitor](#q1-what-is-the-difference-between-lock-and-monitor-in-net)
2. [Thread Safety](#q2-what-is-thread-safety-and-why-does-it-matter-in-production-systems)
3. [SemaphoreSlim](#q3-what-is-semaphoreslim-and-when-would-you-use-it-over-lock)
4. [Concurrent Collections](#q4-what-are-the-main-concurrent-collections-in-net-and-when-do-you-use-each)
5. [Volatile Keyword](#q5-explain-the-volatile-keyword-and-when-it-is-necessary)

### Intermediate
6. [Deadlocks](#q6-what-is-a-deadlock-how-do-you-detect-and-prevent-deadlocks-in-production-net-applications)
7. [Race Conditions](#q7-explain-race-conditions-with-a-real-world-example-how-do-you-prevent-them)
8. [Async/Await and Threading](#q8-how-does-asyncawait-interact-with-threading-in-net-what-are-common-pitfalls)
9. [ReaderWriterLockSlim](#q9-what-is-readerwriterlockslim-and-when-should-you-use-it)
10. [Task.WhenAll vs Parallel.ForEachAsync](#q10-what-is-the-difference-between-taskwhenall-and-parallelforeach-async-when-do-you-use-each)
11. [Interlocked Operations](#q11-what-is-interlocked-and-when-is-it-preferable-to-using-locks)

---

## Q1: Lock vs Monitor

**🔹 Basic**

The `lock` keyword in C# is syntactic sugar over `Monitor.Enter` and `Monitor.Exit`. When you write `lock(obj) { ... }`, the compiler transforms it into a try/finally block that calls `Monitor.Enter` with a `ref bool lockTaken` parameter and `Monitor.Exit` in the finally block.

However, `Monitor` provides additional capabilities that `lock` does not expose directly:

*   **`Monitor.Wait(obj)`**: Releases the lock and blocks the current thread until it reacquires the lock. This is used for signaling between threads.
*   **`Monitor.Pulse(obj)`**: Wakes up one thread that is waiting in `Monitor.Wait` on the same object.
*   **`Monitor.PulseAll(obj)`**: Wakes up all threads waiting on the object.
*   **`Monitor.TryEnter(obj, timeout)`**: Attempts to acquire the lock with a timeout, which is critical for avoiding deadlocks in production systems. `lock` has no timeout mechanism; if a deadlock occurs, the thread blocks forever.

### Internal Works
Every object in .NET has a **sync block index** in its object header. When `Monitor.Enter` is called, the CLR checks the sync block table. If the lock is uncontested, the CLR uses a **thin lock** optimization where it stores the thread ID directly in the object header. If contested, it escalates to a full sync block with a kernel event for waiting threads. The escalation path is: spin-wait (brief spinning for short-lived locks) then transition to a kernel-mode wait using an auto-reset event.

### Real-world Usage
Use `lock` for simple mutual exclusion where you do not need timeouts or signaling. Use `Monitor` directly when you need producer-consumer patterns with `Wait`/`Pulse`, or when you need `TryEnter` with a timeout to implement deadlock-avoidance strategies.

### Common Mistakes
1.  **Locking on public objects or on `this`:** External code can also lock on the same reference, causing unexpected deadlocks.
2.  **Locking on strings:** String interning means different string variables can point to the same object.
3.  **Locking on value types:** This causes boxing, and each lock statement boxes to a different object, so no synchronization actually occurs.
4.  **Not understanding reentrancy:** The same thread can enter the same lock multiple times without deadlocking itself, but each Enter must have a corresponding Exit.

---

## Q2: Thread Safety

**🔹 Basic**

Thread safety means that a piece of code functions correctly when accessed from multiple threads concurrently without causing data corruption, race conditions, or unexpected behavior. A type or method is thread-safe if it can be called from multiple threads simultaneously without requiring external synchronization by the caller.

### Why it Matters
ASP.NET Core processes requests concurrently using the thread pool. A single static field or shared service registered as **Singleton** in the DI container will be accessed by multiple threads simultaneously. If that service maintains mutable state without synchronization, data corruption will occur silently. You will not get an exception; you will get **wrong data**. This is far worse because it is intermittent and nearly impossible to reproduce deterministically.

### Categories of Thread Safety
1.  **Immutable Objects:** Inherently thread-safe because their state cannot change after construction. `String`, `DateTime`, and `readonly record struct` are examples.
2.  **Thread-Local State:** Each thread has its own copy. `ThreadLocal<T>` and `AsyncLocal<T>` provide this.
3.  **Synchronized Access:** Using locks, semaphores, or other synchronization primitives to ensure only one thread accesses shared state at a time.
4.  **Lock-Free Programming:** Using atomic operations (`Interlocked` class) and memory barriers to coordinate without blocking.

### Real-world Example
A Singleton service that caches exchange rates in a `Dictionary<string, decimal>`. If multiple requests try to read and write this dictionary concurrently, you can get corrupted internal state of the dictionary (broken hash chains), which can cause infinite loops in dictionary lookups, eventually hanging the thread pool and bringing down the entire application.

**The Fix:** Use `ConcurrentDictionary<string, decimal>`, or protect access with a `ReaderWriterLockSlim`, or use an immutable dictionary pattern with `Interlocked.Exchange`.

---

## Q3: SemaphoreSlim

**🔹 Basic**

`SemaphoreSlim` is a lightweight semaphore that limits the number of threads that can access a resource or pool of resources concurrently. Unlike `lock`, which allows only one thread at a time (mutual exclusion), `SemaphoreSlim` allows N threads simultaneously where N is configurable.

### Key Characteristics
*   **No Thread Affinity:** Any thread can release the semaphore, not just the one that acquired it. This is different from `lock`/`Monitor`.
*   **Async Support:** Supports `WaitAsync()`, which is critical for async code where you cannot use `lock`.
*   **Cancellation & Timeout:** Supports both via `CancellationToken` and timeout arguments.
*   **Lightweight:** It is purely user-mode when there is no contention (no kernel transition).

### When to use over `lock`
1.  **Concurrency Limit > 1:** Limiting outbound HTTP calls to 10 concurrent requests to avoid overwhelming a downstream service.
2.  **Async Synchronization:** You cannot await inside a `lock` block. `SemaphoreSlim.WaitAsync()` is the standard pattern for async mutual exclusion.
3.  **Thread Agnostic Release:** Background processing scenarios where a different thread releases the resource.

### Real-world Usage (Rate Limiting)
```csharp
private static readonly SemaphoreSlim _throttle = new SemaphoreSlim(10, 10);

public async Task<Result> CallExternalApiAsync()
{
    await _throttle.WaitAsync();
    try
    {
        return await _httpClient.GetAsync(url);
    }
    finally
    {
        _throttle.Release();
    }
}
```

### Common Mistakes
1.  **Forgetting Release:** If an exception occurs and `Release` is not called, the semaphore count is permanent reduced. Over time, the app freezes.
2.  **Over-Release:** Calling `Release` more times than `Wait`, causing a `SemaphoreFullException`.
3.  **Not Disposing:** Unlike `lock`, `SemaphoreSlim` implements `IDisposable`.
4.  **Ignoring Cancellation:** Not passing `CancellationToken` to `WaitAsync` keeps threads waiting even if the request is cancelled.

---

## Q4: Concurrent Collections

**🔹 Basic**

The `System.Collections.Concurrent` namespace provides thread-safe collections designed for concurrent access without external locking.

### 1. ConcurrentDictionary<TKey, TValue>
Thread-safe dictionary. Uses fine-grained locking internally with multiple lock stripes (default = processor count). Different keys hashing to different stripes can be accessed concurrently.
*   **Atomic Operations:** `GetOrAdd`, `AddOrUpdate`, `TryUpdate`.
*   **Warning:** The value factory in `GetOrAdd` can be called multiple times under contention. Do not perform side effects (like DB calls) inside the factory.

### 2. ConcurrentQueue<T>
Thread-safe FIFO queue. Lock-free implementation using a linked list of segments. Enqueue is effectively wait-free.
*   **Use when:** Producer-consumer patterns where you want simple queuing without backpressure.

### 3. ConcurrentStack<T>
Thread-safe LIFO stack. Lock-free implementation using `Interlocked.CompareExchange` on the head pointer.
*   **Use when:** Work-stealing algorithms (like .NET ThreadPool internals).

### 4. ConcurrentBag<T>
Thread-safe unordered collection. Uses thread-local storage internally. Each thread has its own list. If empty, it "steals" from another thread.
*   **Use when:** Object pooling where the same thread that adds items also removes them. Not good for pure producer-consumer.

### 5. BlockingCollection<T>
A wrapper around other collections (default `ConcurrentQueue`) that adds blocking semantics.
*   **Features:** `Add` blocks if full (bounded capacity). `Take` blocks if empty.
*   **Use when:** Classic producer-consumer with backpressure.

---

## Q5: Volatile Keyword

**🔹 Basic**

The `volatile` keyword in C# tells the compiler and JIT that reads and writes to a field must not be reordered with respect to other volatile reads and writes. A volatile read has **acquire semantics** and a volatile write has **release semantics**.

### Why this Matters
Both compiler and CPU can reorder instructions for performance. On x86/x64 (strong memory model), hardware prevents most reordering. On ARM (weak memory model), reordering is common. `volatile` ensures visibility across threads.

### Classic Example
```csharp
private volatile bool _running = true;

// Thread 1
while (_running) { DoWork(); }

// Thread 2
_running = false;
```
Without `volatile`, the JIT might cache `_running` in a register in Thread 1's loop, so it never sees the change made by Thread 2. The loop runs forever.

### When Volatile is NOT Sufficient
`volatile` does **not** provide atomicity for compound operations. `_counter++` on a volatile int is NOT atomic. Use `Interlocked.Increment` for that.

---

## Q6: Deadlocks

**🔸 Intermediate**

A deadlock occurs when two or more threads are blocked forever, each waiting on a resource held by the other.

### Conditions (Coffman)
1.  **Mutual Exclusion:** Resources not shareable.
2.  **Hold and Wait:** Holding one resource, waiting for another.
3.  **No Preemption:** Resources cannot be forcibly taken.
4.  **Circular Wait:** A->B->A chain.

### Detection in Production
1.  **Thread Dumps:** Use `dotnet-dump analyze`. Inspect thread stacks for waiting locks.
2.  **Monitor-based:** Use `Monitor.TryEnter` with a timeout. Log failures with stack traces.
3.  **Health Checks:** Liveness probes that attempt to acquire critical locks.
4.  **Metrics:** Track lock wait times.

### Prevention Strategies
1.  **Lock Ordering:** Always acquire locks in the same global order. Breaks circular wait.
2.  **Lock Timeout:** Use `TryEnter` or `WaitAsync` with timeout.
3.  **Minimize Scope:** Hold locks for shortest possible time. Never do I/O or `await` inside a lock.
4.  **Higher Abstractions:** Use Channels or Actor models to avoid explicit locking.
5.  **Avoid Sync-over-Async:** Never call `.Result` or `.Wait()` on a Task.

---

## Q7: Race Conditions

**🔸 Intermediate**

A race condition occurs when program behavior depends on the relative timing of threads. The most common pattern is **check-then-act**.

### Real-world Example (TOCTOU)
```csharp
public bool TryPurchase(string productId)
{
    var stock = _repo.GetStock(productId); // Read
    if (stock > 0)                         // Check
    {
        _repo.DecrementStock(productId);   // Act
        return true;
    }
    return false;
}
```
If two requests run this simultaneously for the last item:
1.  Both read `stock = 1`.
2.  Both check `stock > 0` (True).
3.  Both decrement. Stock becomes `-1`.

### Prevention Approaches
1.  **Atomic Operations:** `Interlocked.Decrement`.
2.  **Locking:** Wrap check-then-act in a `lock` (single process only).
3.  **Database:** SQL `UPDATE ... WHERE Stock > 0`. (Optimistic concurrency).
4.  **CAS Patterns:** `ConcurrentDictionary.TryUpdate`.
5.  **Single Writer:** Route mutations through a single Channel/Actor.

---

## Q8: Async/Await and Threading

**🔸 Intermediate**

`async/await` does **not** create new threads. It registers a continuation. When the awaited task completes, the continuation is scheduled.

### ASP.NET Core Threading Model
*   **No SynchronizationContext:** Continuations run on any available ThreadPool thread.
*   **Thread Switching:** The thread starting a request may differ from the one finishing it.
*   **Context Safety:** `HttpContext` is safe because it's accessed via `IHttpContextAccessor` (uses `AsyncLocal`).

### Thread Pool Starvation
If async code blocks synchronously (`.Result`, `.Wait()`, `Thread.Sleep`), ThreadPool threads are consumed without being returned. The pool cannot grow fast enough (1 thread/sec by default injection rate), leading to stalled requests.

### Diagnosis
Monitor `ThreadPool Completed Work Items` and `ThreadPool Queue Length`. If queue length grows, starvation is occurring.

### Common Mistakes
1.  **Sync-over-Async:** Calling `.Result` which blocks a thread.
2.  **Task.Run in ASP.NET:** Offloading CPU work to `Task.Run` in a web app just consumes another pool thread unnecessarily.
3.  **Inconsistent Cancellation:** Not passing `CancellationToken` down the chain.

---

## Q9: ReaderWriterLockSlim

**🔸 Intermediate**

Allows multiple concurrent readers or a single exclusive writer. Optimal for read-heavy workloads (e.g., caches).

### Three Modes
1.  **Read Mode:** Multiple threads.
2.  **Write Mode:** Exclusive.
3.  **Upgradeable Read Mode:** Single thread can read, then upgrade to Write without releasing. Prevents the "read-release-write" race condition.

### When to Use
*   **Read-Heavy Cache:** 90%+ reads.
*   **Config Object:** Read often, updated rarely.

### When NOT to Use
*   **Mixed Workload:** If writes > 10-20%, a simple `lock` is often faster due to lower overhead.
*   **Short Critical Sections:** Overhead of RWLock dominates.

### Warning
Always wrap `ExitReadLock`/`ExitWriteLock` in `finally` blocks. Failure to exit corrupts the lock state permanently.

---

## Q10: Task.WhenAll vs Parallel.ForEachAsync

**🔸 Intermediate**

| Feature | `Task.WhenAll` | `Parallel.ForEachAsync` (.NET 6+) |
| :--- | :--- | :--- |
| **Concurrency** | Unbounded (all start immediately) | Controlled (`MaxDegreeOfParallelism`) |
| **Best For** | Small, known set of tasks | Large collections |
| **Throttling** | Manual (needs `SemaphoreSlim`) | Built-in |
| **Scenario** | Loading Profile + Orders + Recs | Processing 50k DB records |

### Example: Parallel.ForEachAsync
```csharp
await Parallel.ForEachAsync(items,
    new ParallelOptions { MaxDegreeOfParallelism = 20 },
    async (item, token) =>
    {
        await ProcessAsync(item, token);
    });
```
This is preferred over `Task.WhenAll` because it prevents overwhelming downstream systems with 1000s of simultaneous calls.

---

## Q11: Interlocked Operations

**🔸 Intermediate**

Use hardware CPU instructions (like `LOCK CMPXCHG`) for atomic operations. 10-100x faster than locks.

### Key Methods
*   `Interlocked.Increment(ref int)`: Atomic +1.
*   `Interlocked.Decrement(ref int)`: Atomic -1.
*   `Interlocked.Exchange(ref int, value)`: Atomic set, return old.
*   `Interlocked.CompareExchange(ref int, new, expected)`: CAS (Set new only if current == expected).

### Compare-and-Swap (CAS) Pattern
```csharp
int oldValue, newValue;
do
{
    oldValue = _currentValue;
    newValue = ComputeNewValue(oldValue);
} 
while (Interlocked.CompareExchange(ref _currentValue, newValue, oldValue) != oldValue);
```
Retries internally if another thread changed the value between read and write. Faster than lock under low contention.

---

*End of Section 1 — Core Concepts*
