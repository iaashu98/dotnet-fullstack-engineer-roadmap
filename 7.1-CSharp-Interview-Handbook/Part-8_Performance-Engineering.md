# Part 8 — Performance Engineering

> **Rapid Fire C# Interview Handbook — Senior Backend Engineer (6 YOE)**

---

## Question 63: Benchmarking Strategy

### 🔹 What
Benchmarking in .NET means using **BenchmarkDotNet** — the industry-standard micro-benchmarking library. It handles warm-up, multiple iterations, JIT tier stabilization, GC collection between runs, and statistical analysis.

Never use `Stopwatch` for benchmarking. It doesn't account for JIT warmup, GC interference, or statistical noise.

### 🔹 Why
"Premature optimization is the root of all evil" — but you can't optimize what you can't measure. Real benchmarks replace assumptions with data: "Is `Span<T>` actually faster than `Substring()` for our parsing?" → benchmark it.

### 🔹 When
Benchmark when:
- Choosing between two implementation approaches for a hot path.
- Validating that an optimization actually improved things.
- Investigating performance regression between versions.

Don't benchmark trivial choices (allocating one small object vs another in cold code).

### 🔹 Example

```csharp
[MemoryDiagnoser]    // Shows allocations
[RankColumn]          // Ranks results
public class ParsingBenchmarks
{
    private const string Input = "2024-01-15T10:30:00Z|OrderId=12345|Amount=99.99";

    [Benchmark(Baseline = true)]
    public string ParseWithSubstring()
    {
        var parts = Input.Split('|');
        return parts[1].Substring("OrderId=".Length);
    }

    [Benchmark]
    public ReadOnlySpan<char> ParseWithSpan()
    {
        var span = Input.AsSpan();
        var start = span.IndexOf("OrderId=".AsSpan()) + "OrderId=".Length;
        var end = span[start..].IndexOf('|');
        return end < 0 ? span[start..] : span[start..(start + end)];
    }
}

// Run: dotnet run -c Release -- --filter *ParsingBenchmarks*
// Results show: Mean time, Allocated memory, GC collections per operation
```

### 🔹 Common Interview Traps

1. **"Just use DateTime.Now for timing"** — Never. `Stopwatch` is for quick checks. `BenchmarkDotNet` for real benchmarks.
2. **"Release mode doesn't matter"** — Benchmarks in Debug mode are meaningless. JIT optimizations are disabled. Always use Release.
3. **"More iterations = more accurate"** — BenchmarkDotNet handles this. Don't manually loop; let the framework control iteration count.
4. **"`[MemoryDiagnoser]` shows all allocations"** — It shows managed allocations. Native/unmanaged allocations need separate profiling.

---

## Question 64: Allocation Hotspots & Reducing GC Storms

### 🔹 What
Allocation hotspots are places in code where object creation rate is disproportionately high, creating "GC storms" — frequent garbage collections that cause latency spikes.

Common hotspots:
- String operations in loops (concatenation, `Substring`, `ToLower`).
- LINQ in hot paths (each operator allocates an iterator + delegate).
- Boxing value types.
- Anonymous types and closures in lambdas.
- Creating `Task<T>` in methods that complete synchronously.
- Logging with string interpolation when the log level is disabled.

### 🔹 Why
Every heap allocation is eventual garbage. High allocation rates → frequent Gen 0 collections → promoted objects → expensive Gen 2 collections → latency spikes.

### 🔹 When
Focus on allocation reduction in:
- Request processing hot paths (middleware, serialization, validation).
- Background workers processing millions of messages.
- Real-time endpoints (WebSocket hubs, streaming).

### 🔹 Example

```csharp
// HOTSPOT 1: String interpolation in logging
// ❌ BAD — allocates string even if Debug level is disabled
_logger.LogDebug($"Processing order {orderId} with {items.Count} items");
// ✅ GOOD — structured logging, no allocation if level disabled
_logger.LogDebug("Processing order {OrderId} with {ItemCount} items", orderId, items.Count);

// HOTSPOT 2: LINQ in hot loop
// ❌ BAD
foreach (var batch in batches)
{
    var active = batch.Where(o => o.IsActive).Select(o => o.Id).ToList();
    // 3 allocations per iteration: Where iterator, Select iterator, List
}
// ✅ GOOD
foreach (var batch in batches)
{
    foreach (var order in batch)
    {
        if (order.IsActive) Process(order.Id);
    }
}

// HOTSPOT 3: Repeated Task.FromResult
// ❌ BAD — allocates new Task<bool> every call
public Task<bool> IsValidAsync(string key) => Task.FromResult(_cache.ContainsKey(key));
// ✅ GOOD — cache the tasks
private static readonly Task<bool> TrueTask = Task.FromResult(true);
private static readonly Task<bool> FalseTask = Task.FromResult(false);
public Task<bool> IsValidAsync(string key) => _cache.ContainsKey(key) ? TrueTask : FalseTask;
// EVEN BETTER — use ValueTask
public ValueTask<bool> IsValidAsync(string key) => new(_cache.ContainsKey(key));

// HOTSPOT 4: ArrayPool for temp arrays
// ❌ BAD
byte[] buffer = new byte[4096]; // Allocate + GC
// ✅ GOOD
byte[] buffer = ArrayPool<byte>.Shared.Rent(4096);
try { /* use buffer */ }
finally { ArrayPool<byte>.Shared.Return(buffer); }
```

### 🔹 Common Interview Traps

1. **"Zero allocation is always better"** — Only in hot paths. Readability matters more in cold paths. Don't sacrifice maintainability for negligible perf gains.
2. **"How to find allocation hotspots?"** — Use `dotnet-trace`, `dotnet-counters`, or Visual Studio's Allocation Profiler. BenchmarkDotNet's `[MemoryDiagnoser]` in microbenchmarks.
3. **"Object pooling is always beneficial"** — Only for expensive objects (connections, large buffers). Pooling `StringBuilder` is useful. Pooling a 3-field DTO is overkill.

---

## Question 65: Struct vs Class Performance

### 🔹 What
| Aspect | Struct | Class |
|--------|--------|-------|
| Allocation | Stack (when local) | Heap (always) |
| GC pressure | None (when stack) | Triggers GC tracking |
| Copy cost | Copies entire value | Copies 8-byte reference |
| Memory overhead | No object header | 16 bytes overhead (x64) |
| Cache locality | Excellent (contiguous in arrays) | Poor (scattered on heap) |

### 🔹 Why
For small, frequently allocated, short-lived data in hot paths, structs eliminate GC pressure entirely. An array of 1M structs is one contiguous block of memory (cache-friendly), while an array of 1M classes is 1M scattered heap objects.

### 🔹 When
**Use struct when:**
- Data is small (≤ 16 bytes for best perf, up to ~64 bytes is reasonable).
- Short-lived (local variables, loop iteration data).
- Immutable (`readonly struct`).
- Performance-critical hot paths.

**Use class when:**
- Data is large (passing a 200-byte struct copies 200 bytes per call).
- Needs identity or null semantics.
- Needs polymorphism / inheritance.
- Shared across multiple references.

### 🔹 How
The critical insight: struct performance depends on HOW it's used, not just its size.

```csharp
// GOOD: Array of structs — contiguous memory, cache-friendly
Point[] points = new Point[1_000_000]; // One allocation, contiguous

// BAD: Array of classes — scattered objects
PointClass[] points = new PointClass[1_000_000]; // 1M allocations, scattered

// TRAP: Large struct parameters — copies everything
public void Process(LargeStruct data) { } // Copies ~200 bytes each call
public void Process(in LargeStruct data) { } // Passes reference — 8 bytes
```

### 🔹 Common Interview Traps

1. **"Structs are always faster"** — Only when small and used correctly. Large structs copied frequently are slower than passing a class reference.
2. **"Always use `readonly struct`"** — Best practice. Without `readonly`, calling methods on an `in` parameter creates defensive copies.
3. **"Structs can't implement interfaces"** — They can. But calling interface methods through an interface reference boxes the struct.
4. **"What about struct layouts?"** — `[StructLayout(LayoutKind.Sequential)]` controls memory layout for interop. Default for structs is Sequential.

---

## Question 66: CPU-bound vs IO-bound Differentiation

### 🔹 What
- **CPU-bound**: Work that keeps the CPU busy — computation, data transformation, encryption, compression, complex algorithms.
- **IO-bound**: Work that waits on external systems — database queries, HTTP calls, file reads, network socket operations.

The distinction is critical because they require fundamentally different optimization strategies.

### 🔹 Why
- **CPU-bound**: The bottleneck is CPU cores. Adding more threads up to core count helps. Beyond that, threads compete for CPU time (context switching overhead). `Parallel.ForEach`, `Task.Run`.
- **IO-bound**: The bottleneck is latency to external systems. The thread is idle while waiting. Using `async/await` frees the thread for other work. Adding threads doesn't help — they'd all be idle.

### 🔹 When

| Scenario | Type | Solution |
|----------|------|----------|
| DB query | IO-bound | `async/await` |
| HTTP API call | IO-bound | `async/await` |
| Hash computation | CPU-bound | `Task.Run` in client apps; avoid in ASP.NET |
| Image resize | CPU-bound | `Parallel.ForEach` or dedicated worker |
| JSON parsing (large) | CPU-bound | Consider `System.Text.Json` streaming |
| File upload | IO-bound | `async/await` with streaming |

### 🔹 How

```csharp
// IO-bound — use async/await (DO NOT use Task.Run)
public async Task<OrderDto> GetOrderAsync(int id)
{
    var order = await _dbContext.Orders.FindAsync(id); // Thread released during DB call
    return _mapper.Map<OrderDto>(order);
}

// CPU-bound — use Task.Run in client apps (NOT in ASP.NET)
// In WPF:
var result = await Task.Run(() => ComputeExpensiveReport(data));
// In ASP.NET Core: DON'T wrap in Task.Run — you're just moving thread pool work
// Instead, consider a background worker or dedicated processing service

// Parallel CPU-bound work
public void ProcessImages(IReadOnlyList<ImageFile> images)
{
    Parallel.ForEach(images, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount },
        image => ResizeAndCompress(image));
}
```

### 🔹 Common Interview Traps

1. **"Use Task.Run for everything in ASP.NET"** — Anti-pattern. ASP.NET already runs on thread pool threads. Wrapping sync work in Task.Run just switches threads with overhead.
2. **"Async makes things faster"** — Async doesn't make individual operations faster. It improves throughput by freeing threads to handle other requests.
3. **"Parallel.ForEach for IO operations"** — Wasteful. Each parallel task blocks a thread. Use `Task.WhenAll` with async operations instead.
4. **"How to tell if code is CPU or IO bound?"** — CPU profiler: if threads show high CPU usage → CPU-bound. If threads are mostly blocked/waiting → IO-bound.
