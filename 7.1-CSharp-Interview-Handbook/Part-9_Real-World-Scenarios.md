# Part 9 — Real-World Scenario Questions

> **Rapid Fire C# Interview Handbook — Senior Backend Engineer (6 YOE)**
> These are situational interview questions that test system design thinking, production debugging skills, and architectural decision-making.

---

## Question 67: Design a Thread-Safe Cache

### 🔹 What
Design an in-memory cache that supports concurrent reads and writes, TTL-based expiration, max size eviction, and async factory methods.

### 🔹 Why
Caching is the #1 optimization in any API. But a naive cache (Dictionary + lock) becomes a bottleneck under high concurrency. Real caches need to handle:
- Thundering herd (100 threads requesting the same missing key simultaneously).
- Memory limits (eviction when cache is full).
- Stale data (TTL expiration).

### 🔹 How

**Option 1: `IMemoryCache` (built-in)**
The simplest and most production-ready solution:
```csharp
public class ProductCache
{
    private readonly IMemoryCache _cache;
    private readonly IProductRepository _repo;
    private static readonly SemaphoreSlim _lock = new(1, 1);

    public async Task<ProductDto?> GetAsync(string id, CancellationToken ct)
    {
        if (_cache.TryGetValue(id, out ProductDto dto))
            return dto;

        await _lock.WaitAsync(ct);
        try
        {
            // Double-check after acquiring lock
            if (_cache.TryGetValue(id, out dto))
                return dto;

            var product = await _repo.FindAsync(id, ct);
            if (product is null) return null;

            dto = MapToDto(product);
            _cache.Set(id, dto, new MemoryCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5),
                SlidingExpiration = TimeSpan.FromMinutes(1),
                Size = 1  // For size-limited caches
            });
            return dto;
        }
        finally { _lock.Release(); }
    }
}
```

**Option 2: `ConcurrentDictionary` + `Lazy<T>` (prevents thundering herd)**
```csharp
public class LazyCache<TValue>
{
    private readonly ConcurrentDictionary<string, Lazy<Task<TValue>>> _cache = new();

    public Task<TValue> GetOrAddAsync(string key, Func<string, Task<TValue>> factory)
    {
        return _cache.GetOrAdd(key, k => new Lazy<Task<TValue>>(() => factory(k))).Value;
        // Even if 100 threads call GetOrAdd simultaneously for the same key,
        // Lazy<T> ensures the factory runs exactly ONCE.
    }
}
```

### 🔹 Common Interview Traps

1. **"Just use ConcurrentDictionary.GetOrAdd"** — The factory delegate can run multiple times for the same key (race condition). Wrap in `Lazy<T>` for exactly-once execution.
2. **"IMemoryCache is thread-safe"** — Individual operations are thread-safe, but the get-check-set pattern is NOT atomic without external locking.
3. **Eviction callback pitfall**: `PostEvictionCallbacks` in `IMemoryCache` run synchronously on the thread that triggers eviction. Don't do heavy work in them.

---

## Question 68: How to Optimize a High-Throughput API

### 🔹 What
Your API currently handles 2K req/s and needs to scale to 50K req/s. What do you optimize?

### 🔹 How — Layered Optimization Strategy

**Layer 1: Response Caching**
```csharp
// Output caching (.NET 7+)
app.MapGet("/products/{id}", async (int id, IProductService svc) =>
    await svc.GetAsync(id))
    .CacheOutput(policy => policy.Expire(TimeSpan.FromMinutes(5)));
```

**Layer 2: Database Optimization**
- Add missing indexes based on slow query logs.
- Use `.AsNoTracking()` for read-only queries.
- Use projection: `.Select(x => new Dto { ... })` instead of loading full entities.
- Connection pooling tuning (increase `MaxPoolSize` in connection string).

**Layer 3: Async All the Way**
- Ensure NO synchronous blocking (`Task.Result`, `.Wait()`).
- Use `IAsyncEnumerable<T>` for streaming large result sets.

**Layer 4: Reduce Allocations**
- `ValueTask` for cache-hit-frequent patterns.
- Object pooling for `StringBuilder`, byte buffers.
- Avoid LINQ in hot paths.

**Layer 5: Infrastructure**
- Enable Server GC: `<ServerGarbageCollection>true</ServerGarbageCollection>`
- Enable HTTP/2 and connection multiplexing.
- Horizontal scaling with load balancer.
- Read replicas for database reads.

### 🔹 Common Interview Traps

1. **"Just add more servers"** — Horizontal scaling without fixing application bottlenecks just multiplies the cost.
2. **"Caching solves everything"** — Only for read-heavy workloads. Write-heavy APIs need different strategies (CQRS, event sourcing, write-behind caching).
3. **"Measure first"** — Always profile before optimizing. The bottleneck might be a single slow query, not the entire application.

---

## Question 69: How to Prevent Memory Leaks in Long-Running Services

### 🔹 What
Long-running services (background workers, Windows services, microservices running 24/7) are prone to memory leaks that accumulate over hours or days. Common sources:

### 🔹 How

```csharp
// LEAK 1: Event handler not unsubscribed
public class OrderProcessor : IDisposable
{
    private readonly IEventBus _bus;

    public OrderProcessor(IEventBus bus)
    {
        _bus = bus;
        _bus.OrderReceived += OnOrderReceived; // Subscribe
    }

    public void Dispose()
    {
        _bus.OrderReceived -= OnOrderReceived; // MUST unsubscribe!
    }
}

// LEAK 2: Timer not disposed
public class PollingService : IDisposable
{
    private readonly Timer _timer;

    public PollingService()
    {
        _timer = new Timer(Poll, null, TimeSpan.Zero, TimeSpan.FromMinutes(1));
    }

    public void Dispose() => _timer?.Dispose(); // Without this, timer and callback stay alive

    private void Poll(object? state) { }
}

// LEAK 3: HttpClient misuse
// ❌ BAD — new HttpClient per request → socket exhaustion
public async Task<string> GetDataBad()
{
    using var client = new HttpClient();
    return await client.GetStringAsync("https://api.example.com");
}
// ✅ GOOD — IHttpClientFactory
public class MyService
{
    private readonly HttpClient _client;
    public MyService(IHttpClientFactory factory) => _client = factory.CreateClient("api");
}

// LEAK 4: ConcurrentDictionary growing unbounded
// ❌ BAD — keys never removed
private readonly ConcurrentDictionary<string, CacheEntry> _cache = new();
// ✅ FIX — use IMemoryCache with size limits or add eviction logic

// LEAK 5: Capturing in closures
// Lambda captures a large object alongside a small one → large object stays alive
var largeData = LoadHugeDataset();
var smallId = largeData.Id;
RegisterCallback(() => Console.WriteLine(smallId));
// ❌ The lambda captures 'largeData' (entire closure), not just 'smallId'
// ✅ FIX: Use a local variable for just what you need before the lambda
```

**Diagnostic Tools:**
- `dotnet-counters monitor` — live GC and heap metrics.
- `dotnet-dump collect` → `dotnet-dump analyze` → `!dumpheap -stat` — find what's consuming memory.
- `dotnet-gcdump` — GC heap snapshot for analysis.

### 🔹 Common Interview Traps

1. **"Memory leak = memory grows"** — Not always. If GC Gen 2 grows but total memory stabilizes, it might just be a lot of long-lived objects. True leaks show continuous memory growth with no plateau.
2. **"Dispose prevents leaks"** — Dispose releases unmanaged resources. A managed reference leak (event handler, static collection) doesn't involve Dispose.
3. **"GC prevents all leaks"** — GC only collects unreachable objects. If you hold a reference to an object, GC can't collect it — even if you never use it again.

---

## Question 70: Handling 10K Concurrent Requests

### 🔹 What
How do you architect an ASP.NET Core API to handle 10,000 concurrent connections?

### 🔹 How

**1. Async everywhere — maximize thread pool efficiency**
```csharp
// Every I/O operation must be async
public async Task<IActionResult> GetOrder(int id, CancellationToken ct)
{
    var order = await _db.Orders.FindAsync(id, ct);
    var enriched = await _enrichmentService.EnrichAsync(order, ct);
    return Ok(enriched);
}
```

**2. Connection pool sizing**
```
// For 10K concurrent requests hitting a PostgreSQL database:
// Rule of thumb: connections = (core_count * 2) + spinning_disks
// For 8-core server: ~20 connections is usually optimal
// More connections ≠ more throughput (lock contention increases)
Server=db;Database=app;Max Pool Size=20;Min Pool Size=5;
```

**3. Response compression**
```csharp
builder.Services.AddResponseCompression(opts =>
{
    opts.EnableForHttps = true;
    opts.Providers.Add<BrotliCompressionProvider>();
    opts.Providers.Add<GzipCompressionProvider>();
});
```

**4. Rate limiting to protect the system**
```csharp
builder.Services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter("api", opt =>
    {
        opt.Window = TimeSpan.FromSeconds(10);
        opt.PermitLimit = 100;
        opt.QueueLimit = 50;
    });
});
```

**5. Health checks and graceful degradation**
- Circuit breakers on external dependencies.
- Return cached/stale data when downstream services are slow.
- Queue writes during peak load, process asynchronously.

### 🔹 Common Interview Traps

1. **"Just scale horizontally"** — Without async code, each server still blocks threads. You need BOTH async code AND horizontal scaling.
2. **"More DB connections = more performance"** — Counter-intuitive: fewer connections with connection pooling often outperforms more connections (less lock contention in the DB).
3. **"10K concurrent ≠ 10K req/s"** — Concurrent connections means simultaneously open. If avg response time is 100ms, 10K concurrent ≈ 100K req/s throughput.

---

## Question 71: Diagnosing a Production Deadlock

### 🔹 What
Your API has requests that hang indefinitely (no timeout, no error, just stuck). How do you diagnose?

### 🔹 How

**Step 1: Capture a process dump**
```bash
# While the app is stuck
dotnet-dump collect -p <PID>
```

**Step 2: Analyze threads**
```bash
dotnet-dump analyze <dump_file>
> clrthreads              # List all CLR threads
> threads                 # Show thread states
> !syncblk               # Show lock ownership — WHO holds WHAT lock
> !locks                  # Show contended locks
```

**Step 3: Common patterns**

```csharp
// PATTERN 1: Sync-over-async deadlock
public string GetData()
{
    return GetDataAsync().Result; // Thread blocks, continuation needs this thread
}

// PATTERN 2: Lock ordering deadlock
void Method1() { lock(a) { lock(b) { } } }  // Thread 1
void Method2() { lock(b) { lock(a) { } } }  // Thread 2
// Thread 1 holds 'a', waits for 'b'. Thread 2 holds 'b', waits for 'a'. DEADLOCK.

// PATTERN 3: SemaphoreSlim not released
await _semaphore.WaitAsync();
var data = await _db.GetAsync(id);  // If this throws, Release() never called!
// FIX: Always use try-finally

// PATTERN 4: Database deadlock (not C# level)
// Two transactions lock rows in opposite order
// Solution: Consistent lock ordering, shorter transactions, retry logic
```

**Step 4: Prevention**
- Async all the way — never block on async code.
- Always use `try-finally` with semaphores.
- Lock ordering discipline — always acquire locks in the same order.
- Timeout on all locks: `Monitor.TryEnter(obj, timeout)`, `semaphore.WaitAsync(timeout)`.

### 🔹 Common Interview Traps

1. **"Deadlocks show as exceptions"** — No. Deadlocks are silent — threads just hang. No exception, no error, no timeout (unless you add one).
2. **"Thread.Abort solves deadlocks"** — `Thread.Abort` doesn't exist in .NET Core. Even in .NET Framework, it could leave shared state corrupted.
3. **"ASP.NET Core can't deadlock"** — It can. Less common than old ASP.NET (no sync context), but lock ordering issues and semaphore misuse still cause deadlocks.

---

## Question 72: Reducing API Latency from 500ms to 100ms

### 🔹 What
Your API endpoint takes 500ms average. The business needs it under 100ms. Systematic approach:

### 🔹 How

**Step 1: Measure — where's the time going?**
```csharp
// Add diagnostic middleware
app.Use(async (context, next) =>
{
    var sw = Stopwatch.StartNew();
    await next();
    sw.Stop();
    _logger.LogInformation("Request {Path} took {Duration}ms",
        context.Request.Path, sw.ElapsedMilliseconds);
});
```

**Step 2: Database optimization (usually the biggest gain)**
```csharp
// Before: 300ms — N+1 query loading related data
var orders = await _db.Orders.ToListAsync();
foreach (var order in orders)
    order.Items = await _db.OrderItems.Where(i => i.OrderId == order.Id).ToListAsync();

// After: 30ms — Single query with Include
var orders = await _db.Orders
    .Include(o => o.Items)
    .AsNoTracking()
    .AsSplitQuery()  // Avoids cartesian explosion for multiple includes
    .ToListAsync();
```

**Step 3: Parallelize independent I/O**
```csharp
// Before: 200ms — sequential calls
var user = await _userService.GetAsync(userId);      // 100ms
var orders = await _orderService.GetAsync(userId);    // 100ms

// After: 100ms — parallel calls
var userTask = _userService.GetAsync(userId);
var ordersTask = _orderService.GetAsync(userId);
await Task.WhenAll(userTask, ordersTask);
var user = userTask.Result;
var orders = ordersTask.Result;
```

**Step 4: Caching**
```csharp
// Cache frequently accessed, rarely changed data
// Move from 100ms (DB) to <1ms (memory)
var config = await _cache.GetOrCreateAsync("tenant:config:" + tenantId,
    entry => { entry.AbsoluteExpiration = DateTimeOffset.UtcNow.AddMinutes(10);
               return _db.TenantSettings.FindAsync(tenantId); });
```

**Step 5: Response optimization**
- Return only needed fields (projection).
- Paginate results.
- Enable compression.
- Use `System.Text.Json` with source generators for faster serialization.

### 🔹 Common Interview Traps

1. **"Caching everything"** — Only cache data that's read frequently and changes rarely. Caching write-heavy data creates consistency nightmares.
2. **"Task.WhenAll for everything"** — Only for INDEPENDENT operations. Dependent operations must remain sequential.
3. **"P50 vs P99 latency"** — Reducing average (P50) from 500ms to 100ms is easier than reducing P99. GC pauses, cold caches, and database lock contention affect P99.

---

## Question 73: Async Best Practices in Microservices

### 🔹 What
A comprehensive checklist for async code in production microservices:

### 🔹 How

```csharp
// ✅ 1. Async all the way — never block
public async Task<OrderDto> GetOrderAsync(int id, CancellationToken ct)
{
    return await _repository.FindAsync(id, ct); // Not .Result, not .Wait()
}

// ✅ 2. Always pass CancellationToken
public async Task ProcessAsync(Order order, CancellationToken ct)
{
    await _db.SaveAsync(order, ct);
    await _eventBus.PublishAsync(new OrderCreatedEvent(order), ct);
}

// ✅ 3. Use ValueTask for hot-path cache hits
public ValueTask<ProductDto> GetCachedAsync(string id)
{
    return _cache.TryGetValue(id, out var product)
        ? new ValueTask<ProductDto>(product)
        : new ValueTask<ProductDto>(LoadAsync(id));
}

// ✅ 4. Avoid async void — except event handlers
// ❌ public async void ProcessOrder() ← unhandled exceptions crash the process
// ✅ public async Task ProcessOrder()

// ✅ 5. Use ConfigureAwait(false) in library code
public async Task<T> LibraryMethodAsync<T>(string key)
{
    var data = await _client.GetAsync(key).ConfigureAwait(false);
    return Deserialize<T>(data);
}

// ✅ 6. Prefer Task.WhenAll over sequential awaits for independent work
var (user, orders, notifications) = await (
    _userService.GetAsync(userId, ct),
    _orderService.GetForUserAsync(userId, ct),
    _notificationService.GetUnreadAsync(userId, ct));

// ✅ 7. Use IAsyncEnumerable for streaming large datasets
public async IAsyncEnumerable<OrderDto> StreamOrdersAsync(
    [EnumeratorCancellation] CancellationToken ct)
{
    await foreach (var order in _db.Orders.AsAsyncEnumerable().WithCancellation(ct))
    {
        yield return _mapper.Map<OrderDto>(order);
    }
}

// ✅ 8. Dispose async resources properly
await using var connection = new NpgsqlConnection(connectionString);
await connection.OpenAsync(ct);

// ✅ 9. Handle OperationCanceledException properly
try
{
    await ProcessLongRunningOperationAsync(ct);
}
catch (OperationCanceledException) when (ct.IsCancellationRequested)
{
    _logger.LogInformation("Operation cancelled by client");
    // Don't rethrow as 500 — return 499 or just log
}
```

### 🔹 Common Interview Traps

1. **"Async adds overhead"** — Yes, minimal (state machine allocation). But the throughput gains from thread reuse far outweigh this cost for I/O-bound work.
2. **"Fire and forget is OK for non-critical work"** — Use `Task.Run` with proper error handling, or better, use a background task queue (`Channel<T>`, Hangfire, or `IHostedService`). Plain fire-and-forget loses exceptions.
3. **"The thread pool has unlimited threads"** — No. Default min is `Environment.ProcessorCount`. It grows slowly (one new thread every ~500ms). If you exhaust the pool, all async operations queue up and throughput collapses.
