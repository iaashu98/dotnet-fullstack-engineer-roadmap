# Section 3: Concurrency & Multithreading — Scenarios & Rapid Fire

> **Part 3 of 3** — Concurrency & Multithreading Interview Guide  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

### Scenario-Based
19. [Async Order Processing Pipeline](#q19-you-have-a-rest-api-endpoint-that-receives-orders-each-order-triggers-email-notification-inventory-update-and-audit-log-entry-currently-all-three-happen-synchronously-in-the-request-pipeline-and-response-times-are-2-3-seconds-how-would-you-redesign-this)
20. [Thread-Unsafe Singleton Cache](#q20-your-application-has-a-singleton-service-that-caches-user-sessions-in-a-dictionarystring-usersession-users-report-intermittent-crashes-in-production-what-is-happening-and-how-do-you-fix-it)
21. [Thread-Safe Rate Limiter](#q21-you-are-building-a-rate-limiter-that-allows-100-requests-per-second-per-api-key-how-would-you-implement-this-in-a-thread-safe-manner-for-a-single-instance-aspnet-core-application)
22. [Data Processing Pipeline](#q22-your-team-has-a-data-processing-pipeline-that-reads-from-a-database-transforms-records-calls-an-external-api-for-enrichment-and-writes-results-to-another-database-the-pipeline-processes-1-million-records-currently-it-is-sequential-and-takes-8-hours-how-do-you-make-it-concurrent)
23. [Thread Pool Starvation](#q23-you-observe-that-your-aspnet-core-applications-response-times-degrade-under-load-and-eventually-requests-start-timing-out-thread-pool-starvation-is-suspected-how-do-you-diagnose-and-fix-this)
24. [Multi-Tenant Fair Scheduling](#q24-you-are-designing-a-multi-tenant-saas-application-where-tenants-can-trigger-computationally-expensive-report-generation-how-do-you-prevent-one-tenants-reports-from-starving-other-tenants)

### Rapid Fire (Q25–Q42)
[Rapid Fire Questions](#rapid-fire-questions)

---

## Q19: Async Order Processing Pipeline

**Scenario:** REST endpoint triggers email, inventory update, and audit log synchronously. Response: 2-3 seconds.

### The Problem
Synchronous execution of I/O-bound work blocks the API response. User only needs confirmation of receipt.

### Step-by-Step Redesign

**Step 1: Return Early**
Save order to DB. Return `HTTP 202 Accepted` immediately (5-50ms).

**Step 2: Offload to Background**
Use `Channel<T>` to decouple request from processing.
```csharp
// Request Handler
await _orderChannel.Writer.WriteAsync(new OrderEvent(orderId, orderData));
return Accepted(new { orderId });

// BackgroundService
await foreach (var evt in _orderChannel.Reader.ReadAllAsync(ct))
{
    var tasks = new[] { SendEmail(evt), UpdateInventory(evt), Audit(evt) };
    await Task.WhenAll(tasks);
}
```

**Step 3: Reliability**
If strict reliability is needed (survive process crash), use a Message Broker (RabbitMQ) instead of in-memory Channels.

**Step 4: Independent Consumers**
Split side effects into separate consumers. Email failure shouldn't block Inventory.

### Architecture Evolution
*   **v1 (Simple):** In-process Channel + BackgroundService.
*   **v2 (Persistent):** Outbox pattern + DB polling.
*   **v3 (Scalable):** Full message broker (RabbitMQ) with separate consumers.

---

## Q20: Thread-Unsafe Singleton Cache

**Scenario:** Singleton uses `Dictionary<string, UserSession>`. Intermittent crashes.

### What is Happening?
`Dictionary` is NOT thread-safe. Concurrent writes trigger resizing, which can **corrupt internal hash chains**.
*   **Infinite Loop:** Reader gets stuck in a corrupted linked list (100% CPU on one core).
*   **NullReference:** Reader sees partially moved entry.
*   **Stale Data:** Reader misses update.

### Fix Options (Order of Preference)
1.  **`ConcurrentDictionary`:** Drop-in replacement. Lock-free reads.
2.  **`IMemoryCache`:** Built-in caching with expiration/eviction.
3.  **`ImmutableDictionary` + `Interlocked.Exchange`:** For read-heavy, write-rare scenarios.
4.  **`ReaderWriterLockSlim`:** If you need 99% reads and exact lock control.

**Don't:** Wrap every access in `lock` (bottleneck). **Don't:** Use `volatile` (doesn't fix internal corruption).

---

## Q21: Thread-Safe Rate Limiter

**Scenario:** 100 requests/sec per API key, single instance.

### Custom Token Bucket (SemaphoreSlim)
```csharp
public class TokenBucketRateLimiter
{
    private readonly SemaphoreSlim _semaphore;
    private readonly Timer _refillTimer;

    public TokenBucketRateLimiter(int maxTokens, TimeSpan interval)
    {
        _semaphore = new SemaphoreSlim(maxTokens, maxTokens);
        _refillTimer = new Timer(_ => 
        {
            var add = maxTokens - _semaphore.CurrentCount;
            if (add > 0) _semaphore.Release(add);
        }, null, interval, interval);
    }

    public async Task<bool> TryAcquireAsync(CancellationToken ct)
        => await _semaphore.WaitAsync(0, ct);
}
```

### Production: Built-in (.NET 7+)
Use `Microsoft.AspNetCore.RateLimiting`:
```csharp
builder.Services.AddRateLimiter(o => o.AddFixedWindowLimiter("api", opt =>
{
    opt.PermitLimit = 100;
    opt.Window = TimeSpan.FromSeconds(1);
    opt.QueueLimit = 10;
}));
```
Handles concurrency, partitioning by key, and `429` responses automatically.

---

## Q22: Data Processing Pipeline

**Scenario:** 1M records: read → transform → API enrichment → write. Sequential = 8 hours.

### Analysis
*   **Bottleneck:** Sequential External API calls (1M HTTP requests).
*   **Fix:** Parallelism + Pipelining.

### Solution Steps
1.  **Pipeline:** `Channel<Raw>` -> `Channel<Transformed>` -> `Channel<Enriched>`.
2.  **Chunking:** Read DB in batches of 1000.
3.  **Parallel API Calls:** Use `Parallel.ForEachAsync`.
    ```csharp
    await Parallel.ForEachAsync(batch, new ParallelOptions { MaxDegreeOfParallelism = 50 }, 
        async (item, ct) => await item.EnrichAsync());
    ```
4.  **Bulk Write:** `SqlBulkCopy` or EF Core `ExecuteUpdate`.
5.  **Backpressure:** Bounded channels prevent memory explosion if Writer is slow.

**Result:** 8 hours -> < 1 hour (depending on API limit).

---

## Q23: Thread Pool Starvation

**Scenario:** Response times degrade under load, eventual timeouts.

### Diagnosis
Use `dotnet-counters monitor -p <pid> System.Runtime`.
*   **Signals:**
    *   Thread Count growing slowly (1/sec).
    *   Queue Length increasing.
    *   Throughput dropping.

### Common Causes & Fixes
1.  **Sync-over-Async:** `.Result` / `.Wait()` blocks threads. **Fix:** Async all the way.
2.  **Sync I/O:** `File.ReadAllText`, Sync DB calls. **Fix:** Use Async APIs.
3.  **`Thread.Sleep`:** Blocks thread. **Fix:** `await Task.Delay`.
4.  **Long-held Locks:** Blocking while holding a lock. **Fix:** `SemaphoreSlim.WaitAsync`.
5.  **Excessive `Task.Run`:** Spawning CPU work per request. **Fix:** Limit concurrency.

**Mitigation:** `ThreadPool.SetMinThreads(min, min)` (Band-aid, doesn't fix root cause).

---

## Q24: Multi-Tenant Fair Scheduling

**Scenario:** One tenant's 1,000 reports starves other tenants.

### Layered Defense
1.  **Isolation:** Per-tenant `Channel<Report>`.
2.  **Fairness:** Round-robin consumer (reads 1 from A, 1 from B...).
3.  **Throttling:** Per-tenant `SemaphoreSlim(3, 3)`. Limit concurrent reports per tenant.
4.  **Global Limit:** Global `SemaphoreSlim(10, 10)` to protect CPU.
5.  **Timeout:** `CancellationTokenSource` with timeout.

**Production:** Use Hangfire/RabbitMQ with separate queues per Tenant Tier (Premium vs Free).

---

## Rapid Fire Questions

### Q25: Task.Run vs Task.Factory.StartNew?
`Task.Run` is a safe wrapper with defaults (ThreadPool, DenyChildAttach). `StartNew` allows custom schedulers and `LongRunning` (dedicated thread). **Always use `Task.Run`** unless you need `LongRunning`. Careful: `StartNew` with async delegate returns `Task<Task>` (must `.Unwrap()`).

### Q26: ConfigureAwait(false)?
Tells the awaiter not to capture `SynchronizationContext`. **Use in libraries** to avoid deadlocks (in legacy ASP.NET/UI apps) and improve perf. Ignored in ASP.NET Core (no context) but good practice.

### Q27: Awaiting a completed Task?
Continues **synchronously**. No context switch. `ValueTask` optimizes this by avoiding allocation for sync completion.

### Q28: Can you use CancellationToken with lock?
No. `lock` is language usage of `Monitor`. Use `SemaphoreSlim(1, 1).WaitAsync(ct)` for cancellable mutual exclusion.

### Q29: Data race vs race condition?
*   **Data Race:** Hardware level. Two threads access address, one writes, no sync. Undefined behavior.
*   **Race Condition:** Logic/Timing level. "Check-then-act" bug where state changes in between.

### Q30: Parallel.For vs PLINQ?
`Parallel.For` for side-effects (parallel loop). `PLINQ` (`AsParallel`) for data transformation (Map/Reduce). `PLINQ` supports ordering (`AsOrdered`). Neither is for Async I/O.

### Q31: How does the Thread Pool decide when to add threads?
Starts at MinThreads. Then uses **Hill Climbing** algorithm: measures throughput, adds/removes threads slowly (1 every 500ms) to find optimal count. This slow ramp-up causes starvation if bursts are too high.

### Q32: ManualResetEvent vs AutoResetEvent?
*   **Manual:** Like a gate. Stays open until closed.
*   **Auto:** Like a turnstile. Lets one through, then closes automatically.
*   *Modern:* Prefer `SemaphoreSlim` or `TaskCompletionSource`.

### Q33: TaskCompletionSource?
Allows creating a `Task` controlled manually (`SetResult`, `SetException`). Bridges Event/Callback code to Async/Await.

### Q34: How do Frozen Collections help?
`FrozenDictionary` (.NET 8): Optimized for **read-only** throughput. O(1) loopups. Thread-safe (immutable). Faster than `ConcurrentDictionary`.

### Q35: Thread.Sleep vs Task.Delay vs SpinWait?
*   `Thread.Sleep`: **Blocks** thread (bad).
*   `Task.Delay`: **Yields** thread (timer callback) (good for async).
*   `SpinWait`: **Burns CPU** (busy look). Use for microsecond waits only.

### Q36: Stopping BackgroundService safely?
Trigger `CancellationToken`. `ExecuteAsync` must observe it. `ReadAllAsync` will exit loop. Set `ShutdownTimeout` for grace period.

### Q37: Forgotten ChannelWriter.Complete?
Reader waits forever. Service never stops. App hangs on shutdown. **Always complete in finally.**

### Q38: Lock convoy?
Thread holding lock gets preempted -> others queue up -> lock released -> next thread takes it and gets preempted. Queue grows. Throughput crashes. Fix: `SpinLock` (for tiny sections) or lock-free.

### Q39: TaskCreationOptions.LongRunning?
Creates a **dedicated thread** (not ThreadPool). Use for blocking loops (while true). Do NOT use for async code (thread is freed at await).

### Q40: Async Dispose pattern?
Use `Interlocked` flag + reference counting to ensure no new work starts and existing work drains before releasing resources.

### Q41: ConcurrentDictionary.GetOrAdd duplicates?
Value factory can run multiple times (concurrency). Fix: Use `Lazy<T>` as the value type to ensure singleton creation.

### Q42: Unsynchronized List access?
**Undefined.** Items overwritten, count wrong, `IndexOutOfRangeException`, or infinite loops. Use `ConcurrentBag` or lock.

---

*End of Section 3 — Scenarios & Rapid Fire*
