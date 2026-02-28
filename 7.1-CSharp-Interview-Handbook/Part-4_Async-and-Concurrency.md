# Part 4 — Async & Concurrency

> **Rapid Fire C# Interview Handbook — Senior Backend Engineer (6 YOE)**

---

## Question 41: async/await Internals

### 🔹 What
`async`/`await` is C#'s mechanism for writing asynchronous code that reads like synchronous code. Under the hood, the compiler transforms your `async` method into a **state machine** — a class that tracks progress through the method, suspends at each `await`, and resumes when the awaited task completes.

Your method is NOT running on a separate thread while awaiting. The thread is released back to the pool. When the I/O completes, a thread pool thread picks up the continuation.

### 🔹 Why
Without async/await, handling concurrent I/O required callbacks, manual state management, or blocking threads. In a web server with 1000 concurrent requests, blocking a thread per request means you need 1000 threads — each consuming 1MB stack memory = 1GB just for stacks. With async, 1000 requests can be served by a handful of threads.

### 🔹 When
**Use async for I/O-bound operations**: Database queries, HTTP calls, file I/O, message queue reads — anything that waits on external systems.

**Don't use async for CPU-bound work**: `async` doesn't make computation faster. For CPU-intensive work, use `Task.Run()` to offload to a thread pool thread.

**Don't wrap synchronous code in `Task.Run()` inside ASP.NET** — You're just moving work from one thread to another. No benefit, more overhead.

### 🔹 How
The compiler transforms:
```csharp
public async Task<Order> GetOrderAsync(int id)
{
    var entity = await _db.FindAsync(id);
    var dto = Map(entity);
    return dto;
}
```

Into roughly:
```csharp
public Task<Order> GetOrderAsync(int id)
{
    var stateMachine = new GetOrderAsync_StateMachine();
    stateMachine._this = this;
    stateMachine._id = id;
    stateMachine._builder = AsyncTaskMethodBuilder<Order>.Create();
    stateMachine._state = -1;
    stateMachine._builder.Start(ref stateMachine);
    return stateMachine._builder.Task;
}

private struct GetOrderAsync_StateMachine : IAsyncStateMachine
{
    public int _state;
    public AsyncTaskMethodBuilder<Order> _builder;
    public int _id;
    // ... MoveNext() contains the actual logic with switch on _state
}
```

Each `await` becomes a state. The state machine's `MoveNext()` method is called to advance to the next state. If the awaited task is already complete, it continues synchronously (no thread switch).

### 🔹 Example

```csharp
// Real-world: API endpoint with multiple async operations
[HttpPost("checkout")]
public async Task<IActionResult> Checkout([FromBody] CheckoutRequest request)
{
    // Each await releases the thread back to the pool
    var cart = await _cartService.GetAsync(request.CartId);          // DB call
    var payment = await _paymentService.ChargeAsync(cart.Total);      // HTTP call
    var order = await _orderService.CreateAsync(cart, payment);       // DB call
    await _notificationService.SendOrderConfirmationAsync(order);     // Queue publish

    return Ok(new { order.Id, order.Total });
}

// Proper async all the way down — no sync-over-async
public class OrderRepository
{
    public async Task<Order?> FindAsync(int id)
    {
        return await _dbContext.Orders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == id);
    }
}
```

### 🔹 Common Interview Traps

1. **"`async` creates a new thread"** — NO. `async`/`await` does NOT create threads. It allows the current thread to be reused while waiting for I/O. Threads come from the thread pool only when a continuation runs.
2. **"What does `async void` do?"** — Fire-and-forget with NO way to catch exceptions. Unhandled exceptions in `async void` crash the process. Only valid for event handlers.
3. **"Can `await` continue on a different thread?"** — Yes, in environments without `SynchronizationContext` (ASP.NET Core). In WPF/WinForms, `await` by default resumes on the UI thread.
4. **"Deadlock with `.Result` or `.Wait()`"** — Blocking on async code in a single-threaded context deadlocks: the thread waits for the task, but the task needs that thread to resume. ASP.NET Core avoids this (no sync context), but it's still bad practice.
5. **State machine struct vs class** — The compiler generates a struct for the state machine. It gets boxed to the heap when the first genuinely async `await` suspends. If the task completes synchronously, no heap allocation (hot path optimization).

---

## Question 42: `SynchronizationContext` and `ConfigureAwait`

### 🔹 What
**`SynchronizationContext`** is a mechanism that captures the current execution context and marshals continuations back to it. In WPF/WinForms, it ensures `await` resumes on the UI thread. In ASP.NET Core, there is NO `SynchronizationContext` — continuations run on any thread pool thread.

**`ConfigureAwait(false)`** tells the runtime: "I don't need to resume on the captured context. Run my continuation on any available thread."

### 🔹 Why
In UI apps, posting every continuation back to the UI thread creates a bottleneck. In library code, capturing the context is unnecessary overhead and can cause deadlocks.

### 🔹 When
**Use `ConfigureAwait(false)` in:** Library code, NuGet packages, and any code that doesn't need to access UI elements or `HttpContext`. This avoids context-capturing overhead and prevents potential deadlocks.

**Don't use `ConfigureAwait(false)` in:** UI event handlers (WPF/WinForms) where you need to update UI after await. Controller actions where you access `HttpContext` (though ASP.NET Core doesn't have a sync context, so it's harmless to use it).

**ASP.NET Core:** There's no `SynchronizationContext`, so `ConfigureAwait(false)` has no effect. But using it in library code is still recommended for portability.

### 🔹 How
When you `await`, the runtime calls `SynchronizationContext.Current` to capture the context. Without `.ConfigureAwait(false)`, the continuation is posted back to that context. With `.ConfigureAwait(false)`, the continuation runs on the thread that completed the task.

### 🔹 Example

```csharp
// Library code — always use ConfigureAwait(false)
public class RedisCache : IDistributedCache
{
    public async Task<byte[]?> GetAsync(string key)
    {
        var result = await _redis.GetAsync(key).ConfigureAwait(false);
        return result;
    }

    public async Task SetAsync(string key, byte[] value, TimeSpan expiry)
    {
        await _redis.SetAsync(key, value, expiry).ConfigureAwait(false);
    }
}

// Classic deadlock scenario (WPF / old ASP.NET)
// DON'T DO THIS:
public string GetData()
{
    return GetDataAsync().Result; // DEADLOCK! Thread waits, continuation needs this thread
}

private async Task<string> GetDataAsync()
{
    var data = await _httpClient.GetStringAsync("https://api.example.com");
    return data; // Tries to post back to captured context, but the thread is blocked
}

// FIX: Use ConfigureAwait(false)
private async Task<string> GetDataAsync()
{
    var data = await _httpClient.GetStringAsync("https://api.example.com")
        .ConfigureAwait(false); // Don't capture context
    return data;
}
```

### 🔹 Common Interview Traps

1. **"ASP.NET Core doesn't have SynchronizationContext, so ConfigureAwait doesn't matter"** — True for behavior, but library code should still use `ConfigureAwait(false)` for portability. The library might be used in WPF, Blazor Server, or other contexts.
2. **"ConfigureAwait(false) makes code faster"** — Marginally. Avoiding context capture saves a tiny bit of overhead. The main benefit is deadlock prevention.
3. **"Once you use ConfigureAwait(false), all subsequent awaits are affected"** — No. Each `await` is independent. You need `ConfigureAwait(false)` on EVERY `await` in the method.
4. **"`ConfigureAwait(false)` means you can't access HttpContext after"** — In old ASP.NET (pre-Core), yes. In ASP.NET Core, `HttpContext` doesn't rely on `SynchronizationContext`.

---

## Question 43: `CancellationToken`

### 🔹 What
`CancellationToken` is a cooperative cancellation mechanism. A caller creates a `CancellationTokenSource`, passes the `.Token` to async operations, and signals cancellation when needed. The async operation periodically checks the token and aborts gracefully.

Key: **cooperative** — the token doesn't forcibly kill anything. The operation must check and respond.

### 🔹 Why
Without cancellation:
- A user navigates away from a page, but the API continues processing their abandoned request for 30 seconds.
- A service timeout fires, but the database query runs to completion.
- Graceful shutdown takes 60+ seconds because background tasks ignore the shutdown signal.

### 🔹 When
**Always pass `CancellationToken` through:**
- API controller actions (ASP.NET Core provides one automatically).
- Database queries (`ToListAsync(cancellationToken)`).
- HTTP client calls (`GetAsync(url, cancellationToken)`).
- Background service loops (`while (!stoppingToken.IsCancellationRequested)`).
- Any operation that could run longer than a few milliseconds.

### 🔹 How
- `CancellationTokenSource` holds a `bool` flag and a list of registered callbacks.
- When `Cancel()` is called, the flag is set and all callbacks fire.
- `token.ThrowIfCancellationRequested()` checks the flag and throws `OperationCanceledException`.
- Most async BCL methods check the token internally.

### 🔹 Example

```csharp
// Controller with cancellation support
[HttpGet("search")]
public async Task<IActionResult> Search(
    [FromQuery] string query,
    CancellationToken cancellationToken)  // ASP.NET Core injects this automatically
{
    var results = await _searchService.SearchAsync(query, cancellationToken);
    return Ok(results);
}

// Service passing token through the entire call chain
public async Task<IReadOnlyList<ProductDto>> SearchAsync(
    string query, CancellationToken ct)
{
    ct.ThrowIfCancellationRequested(); // Check early

    var products = await _dbContext.Products
        .Where(p => p.Name.Contains(query))
        .Take(50)
        .ToListAsync(ct);  // EF Core checks cancellation during query execution

    return products.Select(p => _mapper.Map<ProductDto>(p)).ToList();
}

// Background service with graceful shutdown
public class OrderProcessingWorker : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var orders = await _queue.DequeueAsync(stoppingToken);
            foreach (var order in orders)
            {
                stoppingToken.ThrowIfCancellationRequested();
                await ProcessOrderAsync(order, stoppingToken);
            }
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }
}

// Linked tokens — cancel inner operation after timeout
public async Task<HttpResponseMessage> GetWithTimeoutAsync(string url, CancellationToken ct)
{
    using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);

    return await _httpClient.GetAsync(url, linkedCts.Token);
    // Cancels if: (1) caller cancels, OR (2) 10-second timeout fires
}
```

### 🔹 Common Interview Traps

1. **"OperationCanceledException is a bad exception"** — It's expected. ASP.NET Core handles it by returning 499 (client disconnected). Don't catch and rethrow as 500.
2. **"CancellationToken.None means no cancellation"** — Correct. Use it when cancellation isn't supported. It's a struct with `CanBeCanceled = false`.
3. **"Should I check cancellation in every loop iteration?"** — Yes, in long loops. But not on every line — that's excessive. Check at logical boundaries.
4. **"Disposing CancellationTokenSource"** — `CancellationTokenSource` implements `IDisposable`. Always dispose it, especially when using `CancelAfter` (it has a timer internally).
5. **"TaskCanceledException vs OperationCanceledException"** — `TaskCanceledException` inherits from `OperationCanceledException`. Catch `OperationCanceledException` to handle both.

---

## Question 44: Deadlocks in Async Code

### 🔹 What
An async deadlock occurs when synchronous code blocks on an async task that needs the blocked thread to resume. The blocking thread waits for the task, but the task can't resume because it needs that thread.

### 🔹 Why
This is the #1 async bug. It happens when:
1. You call `.Result`, `.Wait()`, or `.GetAwaiter().GetResult()` on an async method.
2. The async method was compiled to capture `SynchronizationContext`.
3. The captured context is single-threaded (old ASP.NET, WPF UI thread).

### 🔹 When
**This can happen when:**
- Mixing sync and async code (calling async from a sync method).
- Using libraries that block internally (e.g., old Dapper versions, some logging libraries).
- In middleware or filters that block on async.

**This does NOT happen in ASP.NET Core by default** — there's no `SynchronizationContext`. But it CAN happen in:
- WPF / WinForms.
- Blazor Server.
- Custom `SynchronizationContext` implementations.

### 🔹 How
```
Thread 1: Calls GetDataAsync().Result → BLOCKS → waiting for task completion
    ↓
GetDataAsync: await _httpClient.GetStringAsync(...)
    ↓
HTTP response arrives → continuation needs Thread 1 (it captured the sync context)
    ↓
Thread 1 is BLOCKED → continuation can't run → DEADLOCK
```

### 🔹 Example

```csharp
// ❌ DEADLOCK (in WPF, old ASP.NET, Blazor Server)
public string GetDataSync()
{
    return GetDataAsync().Result; // Thread blocks here
}

private async Task<string> GetDataAsync()
{
    // This await captures the current SynchronizationContext
    var data = await _httpClient.GetStringAsync("https://api.example.com");
    return data; // Needs the captured context's thread — but it's blocked!
}

// ✅ FIX 1: Use async all the way
public async Task<string> GetDataAsync()
{
    return await _httpClient.GetStringAsync("https://api.example.com");
}

// ✅ FIX 2: ConfigureAwait(false) in the async method
private async Task<string> GetDataAsync()
{
    var data = await _httpClient.GetStringAsync("https://api.example.com")
        .ConfigureAwait(false); // Don't capture context
    return data;
}

// ✅ FIX 3: If you MUST block (rare), use Task.Run to escape the context
public string GetDataSync()
{
    return Task.Run(() => GetDataAsync()).GetAwaiter().GetResult();
}
```

### 🔹 Common Interview Traps

1. **"Deadlocks can't happen in ASP.NET Core"** — True for the default setup (no sync context). But custom middleware, third-party libraries, or manual sync context could reintroduce it.
2. **"`.GetAwaiter().GetResult()` is safe"** — It's slightly better than `.Result` (doesn't wrap in `AggregateException`) but still blocks and can deadlock in single-threaded contexts.
3. **"async void methods can't deadlock"** — They can't be awaited, so they don't deadlock in the same way. But they can crash the process with unhandled exceptions.
4. **Diagnosis**: In production, async deadlocks show as hung requests with 100% of thread pool threads blocked. Use `dotnet-dump` or `!threads` in WinDbg to see blocked threads.

---

## Question 45: `lock` vs `Monitor` vs `Mutex` vs `Semaphore` vs `SemaphoreSlim`

### 🔹 What

| Primitive | Scope | Reentrancy | Async Support | Performance |
|-----------|-------|-----------|---------------|-------------|
| `lock` | In-process | Yes | No | Fast |
| `Monitor` | In-process | Yes | No | Fast (lock is syntactic sugar for Monitor) |
| `Mutex` | Cross-process | Yes | No | Slow (kernel object) |
| `Semaphore` | Cross-process | No | No | Slow (kernel object) |
| `SemaphoreSlim` | In-process | No | **Yes** (`WaitAsync`) | Fast |

- **`lock` / `Monitor`**: Mutual exclusion — one thread at a time. `lock` is syntactic sugar for `Monitor.Enter`/`Monitor.Exit` with `try-finally`.
- **`Mutex`**: Like lock but cross-process. Used for "only one instance of my app" scenarios.
- **`Semaphore`**: Limits concurrent access to N threads (not just 1). Cross-process.
- **`SemaphoreSlim`**: In-process semaphore with async support. The go-to for limiting concurrency in async code.

### 🔹 Why
Different synchronization problems require different primitives:
- Protecting a shared variable → `lock`
- Limiting concurrent database connections → `SemaphoreSlim`
- Ensuring only one instance of a service runs on a machine → `Mutex`
- Async-compatible mutual exclusion → `SemaphoreSlim(1, 1)`

### 🔹 When
**In modern async C#, `SemaphoreSlim` is the most versatile.** It supports:
- Mutual exclusion: `new SemaphoreSlim(1, 1)` (async-compatible lock).
- Concurrency limiting: `new SemaphoreSlim(10)` (max 10 concurrent operations).
- Async waiting: `await semaphore.WaitAsync(cancellationToken)`.

### 🔹 Example

```csharp
// lock — simple in-memory cache protection
private readonly object _lock = new();
private Dictionary<string, UserDto> _cache = new();

public UserDto GetOrAdd(string key, Func<UserDto> factory)
{
    lock (_lock) // Only one thread at a time
    {
        if (!_cache.TryGetValue(key, out var user))
        {
            user = factory();
            _cache[key] = user;
        }
        return user;
    }
}

// SemaphoreSlim — async-compatible rate limiting
private readonly SemaphoreSlim _rateLimiter = new(10); // Max 10 concurrent calls

public async Task<HttpResponseMessage> CallExternalApiAsync(string url, CancellationToken ct)
{
    await _rateLimiter.WaitAsync(ct);
    try
    {
        return await _httpClient.GetAsync(url, ct);
    }
    finally
    {
        _rateLimiter.Release();
    }
}

// SemaphoreSlim as async lock (1,1)
private readonly SemaphoreSlim _asyncLock = new(1, 1);

public async Task UpdateCacheAsync(string key, CancellationToken ct)
{
    await _asyncLock.WaitAsync(ct);
    try
    {
        var data = await _db.LoadAsync(key, ct);
        _cache[key] = data;
    }
    finally
    {
        _asyncLock.Release();
    }
}
```

### 🔹 Common Interview Traps

1. **"Can you use `lock` with `await` inside?"** — NO. `lock` blocks the thread. You can't `await` inside a `lock` block. Use `SemaphoreSlim(1,1)` instead.
2. **"`lock(this)` is dangerous"** — Yes. External code could lock on your instance, causing unexpected deadlocks. Always lock on a private object: `private readonly object _lock = new();`
3. **"Lock on a string"** — Extremely dangerous. String interning means different code paths might unknowingly share the same lock object.
4. **"Is SemaphoreSlim disposable?"** — Yes. Always dispose it when the owning object is disposed.
5. **"Monitor.TryEnter"** — Allows timeout-based locking: `if (Monitor.TryEnter(_lock, TimeSpan.FromSeconds(5)))`. Unlike `lock`, which blocks indefinitely.

---

## Question 46: Concurrent Collections

### 🔹 What
`System.Collections.Concurrent` provides thread-safe collections designed for multi-threaded scenarios:

- **`ConcurrentDictionary<K,V>`** — Thread-safe dictionary. `GetOrAdd`, `AddOrUpdate` are atomic operations.
- **`ConcurrentQueue<T>`** — Thread-safe FIFO queue. Lock-free using `Interlocked` operations.
- **`ConcurrentBag<T>`** — Thread-safe unordered collection. Optimized for scenarios where the same thread produces and consumes.
- **`ConcurrentStack<T>`** — Thread-safe LIFO stack.
- **`BlockingCollection<T>`** — Producer-consumer pattern with blocking. Wraps any `IProducerConsumerCollection<T>`.

### 🔹 Why
Regular collections (`Dictionary<K,V>`, `List<T>`) are NOT thread-safe. Concurrent access causes:
- Corrupted internal state (hash table bucket corruption).
- Lost updates (two threads read-modify-write simultaneously).
- Exceptions (`InvalidOperationException: collection was modified during enumeration`).

### 🔹 When
**Use `ConcurrentDictionary` when:** Multiple threads need to read/write a shared dictionary. Most common in caching.

**Use `ConcurrentQueue` when:** Producer-consumer patterns (one or more threads produce work, others consume).

**Don't use concurrent collections when:** Only one thread accesses the collection, or you already have external synchronization. They have overhead.

### 🔹 How
`ConcurrentDictionary` uses striped locking — it divides buckets into segments, each with its own lock. Multiple threads can write to different segments simultaneously. Read operations are often lock-free.

`ConcurrentQueue` and `ConcurrentStack` use CAS (Compare-And-Swap) operations via `Interlocked`, making them truly lock-free.

### 🔹 Example

```csharp
// ConcurrentDictionary — thread-safe cache
public class InMemoryCache<TValue>
{
    private readonly ConcurrentDictionary<string, TValue> _cache = new();

    public TValue GetOrAdd(string key, Func<string, TValue> factory)
    {
        return _cache.GetOrAdd(key, factory);
        // Thread-safe: only one factory invocation per key
        // ⚠️ Actually, GetOrAdd CAN call factory multiple times for the same key
        // (but only stores one result). Use Lazy<T> wrapper for expensive factories.
    }

    // Safe pattern for expensive factories
    private readonly ConcurrentDictionary<string, Lazy<TValue>> _lazyCache = new();

    public TValue GetOrAddSafe(string key, Func<TValue> factory)
    {
        return _lazyCache.GetOrAdd(key, _ => new Lazy<TValue>(factory)).Value;
        // Lazy<T> ensures factory is called exactly once
    }
}

// Producer-consumer with Channel<T> (modern alternative to BlockingCollection)
public class OrderProcessingPipeline
{
    private readonly Channel<Order> _channel = Channel.CreateBounded<Order>(
        new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.Wait });

    public async Task ProduceAsync(Order order, CancellationToken ct)
    {
        await _channel.Writer.WriteAsync(order, ct);
    }

    public async Task ConsumeAsync(CancellationToken ct)
    {
        await foreach (var order in _channel.Reader.ReadAllAsync(ct))
        {
            await ProcessOrderAsync(order);
        }
    }
}
```

### 🔹 Common Interview Traps

1. **"`ConcurrentDictionary.GetOrAdd` is fully atomic"** — The lookup and insertion are atomic, but the factory delegate might be called multiple times if concurrent threads request the same key simultaneously. Only the first result is stored.
2. **"wrapping `Dictionary` in `lock` is equivalent"** — Functionally yes, but `ConcurrentDictionary` is faster for read-heavy workloads (uses striped locks and lock-free reads).
3. **"ConcurrentBag maintains insertion order"** — No. It's unordered. Use `ConcurrentQueue` for FIFO ordering.
4. **"`Channel<T>` vs `BlockingCollection<T>`"** — `Channel<T>` is the modern async-first alternative. `BlockingCollection` blocks threads; `Channel` uses async/await. Prefer `Channel<T>` in new code.
5. **Enumeration**: Enumerating a `ConcurrentDictionary` gives you a snapshot. You can safely `foreach` while other threads add/remove entries.

---

## Question 47: Thread Safety Patterns

### 🔹 What
Thread safety patterns are established approaches to share state across threads without corruption:

1. **Immutability** — Make shared state immutable. No locks needed.
2. **Lock-based** — `lock`, `SemaphoreSlim`, `ReaderWriterLockSlim`.
3. **Lock-free** — `Interlocked`, CAS operations, atomic reads/writes.
4. **Thread-local** — Each thread gets its own copy: `ThreadLocal<T>`, `[ThreadStatic]`.
5. **Confinement** — Only one thread accesses the data: `Channel<T>`, actor model.

### 🔹 Why
Race conditions, data corruption, and inconsistent state are the hardest bugs to diagnose in production. They're intermittent, non-reproducible, and invisible in development.

### 🔹 When
| Scenario | Best Pattern |
|----------|-------------|
| Read-heavy shared config | Immutable (`IOptionsSnapshot<T>`, frozen collections) |
| Simple counter | `Interlocked.Increment` |
| Shared cache | `ConcurrentDictionary` or `IMemoryCache` |
| Async mutual exclusion | `SemaphoreSlim(1,1)` |
| Producer-consumer queue | `Channel<T>` |
| Per-request state | `HttpContext.Items` (thread-confined to request scope) |

### 🔹 Example

```csharp
// Pattern 1: Interlocked — lock-free counter
public class RequestMetrics
{
    private long _totalRequests;
    private long _errorCount;

    public void RecordRequest() => Interlocked.Increment(ref _totalRequests);
    public void RecordError() => Interlocked.Increment(ref _errorCount);
    public long TotalRequests => Interlocked.Read(ref _totalRequests);
    public double ErrorRate => (double)Interlocked.Read(ref _errorCount) / Math.Max(1, TotalRequests);
}

// Pattern 2: Immutable swap — lock-free updates to complex state
public class ServiceRegistry
{
    private volatile ImmutableDictionary<string, ServiceInfo> _services =
        ImmutableDictionary<string, ServiceInfo>.Empty;

    public void Register(string name, ServiceInfo info)
    {
        ImmutableDictionary<string, ServiceInfo> original, updated;
        do
        {
            original = _services;
            updated = original.SetItem(name, info);
        } while (Interlocked.CompareExchange(ref _services, updated, original) != original);
    }

    public ServiceInfo? Get(string name) =>
        _services.TryGetValue(name, out var info) ? info : null;
}

// Pattern 3: Channel-based confinement — only consumer touches state
public class OrderAggregator
{
    private readonly Channel<Order> _channel = Channel.CreateUnbounded<Order>();
    private decimal _totalRevenue;  // Only accessed by the consumer — no lock needed

    public async ValueTask AddOrderAsync(Order order) =>
        await _channel.Writer.WriteAsync(order);

    public async Task RunAsync(CancellationToken ct)
    {
        await foreach (var order in _channel.Reader.ReadAllAsync(ct))
        {
            _totalRevenue += order.Total;  // Safe — single consumer
        }
    }
}
```

### 🔹 Common Interview Traps

1. **"`volatile` makes code thread-safe"** — No. `volatile` only prevents instruction reordering and ensures reads/writes are not cached. It doesn't make read-modify-write operations atomic.
2. **"Interlocked is always faster than lock"** — For single-variable operations, yes. For protecting multi-variable invariants, you need `lock` — `Interlocked` can't atomically update two variables.
3. **"ReaderWriterLockSlim is better than lock for read-heavy workloads"** — In theory yes, but the overhead of `ReaderWriterLockSlim` means it's only faster when reads significantly outnumber writes AND the critical section is non-trivial. For short critical sections, plain `lock` is often faster.
4. **"Thread-safe means correct"** — A class can be thread-safe but still have race conditions at the composition level. Two thread-safe operations in sequence are not automatically atomic together.
