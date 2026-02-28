# Part 7 — Performance & Scalability

> **Rapid Fire .NET Core Interview Handbook — Senior Backend Engineer (6 YOE)**

---

## Question 52: Thread Pool Usage in ASP.NET Core

### 🔹 What
ASP.NET Core uses the **.NET ThreadPool** to handle incoming HTTP requests. When a request arrives, Kestrel picks a thread from the pool, runs the request pipeline, and returns the thread when done.

Mental model: **Threads are a finite, shared resource. If you block them, your server runs out.**

### 🔹 Why
The thread pool has a limited number of threads (~minimum of processor count, ramps up slowly). If all threads are blocked (waiting for DB, HTTP, file I/O), new requests queue up. The thread pool injection rate is ~1-2 threads/second. Under load, this leads to **thread starvation** — requests pile up, latency spikes, timeouts.

### 🔹 How — Async is the Answer

```csharp
// ❌ BLOCKING — holds a thread hostage
[HttpGet]
public IActionResult GetOrder(int id)
{
    var order = _db.Orders.Find(id); // Synchronous — thread blocks during DB call
    Thread.Sleep(100);                // Thread is completely wasted
    return Ok(order);
}

// ✅ ASYNC — thread is returned to pool during I/O
[HttpGet]
public async Task<IActionResult> GetOrder(int id)
{
    var order = await _db.Orders.FindAsync(id); // Thread returned during DB wait
    await Task.Delay(100);                        // Thread returned to pool
    return Ok(order);
}
```

### 🔹 Common Interview Traps

1. **"Async makes code faster"** — No. Individual requests aren't faster. Async allows the SERVER to handle more concurrent requests by not wasting threads.
2. **"Task.Run in an API controller"** — Anti-pattern. You're borrowing a thread from the same pool to do work. For I/O, use async APIs. For CPU, use a background queue.
3. **"ConfigureAwait(false) in ASP.NET Core"** — Not needed. ASP.NET Core has no `SynchronizationContext`. It's a no-op. (Required in library code that might be called from non-ASP.NET contexts.)

---

## Question 53: CPU-Bound vs IO-Bound Handling

### 🔹 What
**IO-bound** — Waiting for external resources (database, HTTP, file system). Use `async/await`. Thread is returned to the pool during the wait.

**CPU-bound** — Computation (image processing, data crunching, encryption). The thread IS doing work. `async` doesn't help here — the thread is actively computing.

### 🔹 How

```csharp
// IO-bound — async all the way
public async Task<OrderDto> GetOrderAsync(int id)
{
    var order = await _db.Orders.FindAsync(id);   // IO-bound
    var enriched = await _enrichmentApi.EnrichAsync(order); // IO-bound
    return MapToDto(enriched); // CPU-bound but trivial
}

// CPU-bound heavy work — offload to background
[HttpPost("reports")]
public IActionResult GenerateReport(ReportRequest request)
{
    var jobId = Guid.NewGuid();
    _backgroundQueue.Enqueue(async ct => await GenerateReportAsync(jobId, request, ct));
    return Accepted(new { jobId }); // Return immediately, process in background
}
```

### 🔹 Common Interview Traps

1. **"Use Task.Run for CPU work in controllers"** — You're still using a ThreadPool thread. For short CPU bursts, it's okay. For heavy processing, queue it to a BackgroundService.
2. **"Async makes CPU work non-blocking"** — No. `await` only yields for I/O. CPU work on the same thread will block regardless of `async`.

---

## Question 54: Caching Strategies

### 🔹 What

| Cache Type | Location | Scope | Best For |
|-----------|----------|-------|----------|
| **IMemoryCache** | In-process RAM | Single instance | Single-server, fast access, small datasets |
| **IDistributedCache** | External (Redis, SQL) | All instances | Multi-server, shared data, session state |
| **Output Caching** | Server middleware | All requests | Full HTTP response caching |
| **Response Caching** | Client/CDN | Per client | Static content, CDN edge caching |

### 🔹 When

**IMemoryCache:** Reference data (country lists, config values), computed results within a single instance. Invalidation is local only — other instances have stale data.

**Redis (IDistributedCache):** Session data, shopping carts, rate limit counters, cached API responses — anything shared across multiple app instances.

### 🔹 Example

```csharp
// IMemoryCache — cache-aside pattern
public class ProductService
{
    private readonly IMemoryCache _cache;
    private readonly AppDbContext _db;

    public async Task<Product?> GetByIdAsync(int id)
    {
        return await _cache.GetOrCreateAsync($"product:{id}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            entry.SlidingExpiration = TimeSpan.FromMinutes(2);
            return await _db.Products.FindAsync(id);
        });
    }
}

// Redis distributed cache
builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = "redis:6379";
    options.InstanceName = "myapp:";
});

public class SessionService
{
    private readonly IDistributedCache _cache;

    public async Task SetAsync(string key, object value, TimeSpan ttl)
    {
        var json = JsonSerializer.Serialize(value);
        await _cache.SetStringAsync(key, json, new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = ttl
        });
    }
}
```

### 🔹 Common Interview Traps

1. **"IMemoryCache works in load-balanced setups"** — Each instance has its own cache. Instance A caches data, instance B doesn't. Use Redis for shared caching.
2. **"Cache stampede"** — 1000 requests hit an expired cache key simultaneously. All 1000 go to the database. Use lock-based cache population (SemaphoreSlim or distributed lock).
3. **"Cache everything"** — Caching costs memory, adds complexity (invalidation, staleness). Only cache data that's expensive to compute and tolerates staleness.

---

## Question 55: High Throughput API Design

### 🔹 What
Building APIs that handle 10K+ requests/second requires attention to:

1. **Async everywhere** — Zero blocking calls. Every I/O operation awaited.
2. **Connection pooling** — Database, HTTP, Redis connections reused.
3. **Minimize allocations** — Use `Span<T>`, `ArrayPool`, `System.Text.Json` source generators.
4. **Response compression** — GZip/Brotli for large payloads.
5. **Output caching** — Cache hot endpoints server-side.
6. **Read replicas** — `AsNoTracking()` queries against read replicas.
7. **Rate limiting** — Protect against abuse.

### 🔹 Example

```csharp
// Response compression
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
});
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
app.UseResponseCompression();

// System.Text.Json source generators — zero-reflection serialization
[JsonSerializable(typeof(OrderDto))]
[JsonSerializable(typeof(List<OrderDto>))]
public partial class AppJsonContext : JsonSerializerContext { }

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.TypeInfoResolverChain.Add(AppJsonContext.Default));
```

### 🔹 Common Interview Traps

1. **"Vertical scaling (bigger machine) is enough"** — For a while. Horizontal scaling (more instances) is essential for high availability and beyond a single machine's limits.
2. **"Compression always helps"** — Adds CPU overhead. For small payloads (< 1KB), compression overhead exceeds the bandwidth savings. Compress large payloads only.

---

## Question 56: Benchmarking Strategy

### 🔹 What
Use **BenchmarkDotNet** for micro-benchmarks (individual methods) and **load testing tools** (k6, JMeter, NBomber) for system-level benchmarks.

### 🔹 Example

```csharp
// BenchmarkDotNet — micro-benchmark
[MemoryDiagnoser]
public class SerializationBenchmark
{
    private readonly OrderDto _order = new() { Id = 1, Total = 99.99m, Status = "active" };

    [Benchmark(Baseline = true)]
    public string SystemTextJson() => JsonSerializer.Serialize(_order);

    [Benchmark]
    public string NewtonsoftJson() => JsonConvert.SerializeObject(_order);

    [Benchmark]
    public byte[] SourceGenerated() => JsonSerializer.SerializeToUtf8Bytes(_order, AppJsonContext.Default.OrderDto);
}
```

```javascript
// k6 — load testing
import http from 'k6/http';
import { check, sleep } from 'k6';

export const options = {
  stages: [
    { duration: '30s', target: 100 },   // Ramp to 100 users
    { duration: '1m', target: 500 },     // Ramp to 500 users
    { duration: '30s', target: 0 },      // Cool down
  ],
};

export default function () {
  const res = http.get('http://api:5000/api/orders');
  check(res, { 'status is 200': (r) => r.status === 200 });
  sleep(1);
}
```

### 🔹 Common Interview Traps

1. **"Benchmark in Debug mode"** — Always benchmark Release builds. Debug builds have no optimizations, extra checks, and significantly different performance.
2. **"Console.Writeline for timing"** — Inaccurate. BenchmarkDotNet handles warmups, statistical analysis, and allocation tracking.
