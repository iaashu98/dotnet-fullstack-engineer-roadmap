# Part 3 — Memory & CLR Internals

> **Rapid Fire C# Interview Handbook — Senior Backend Engineer (6 YOE)**

---

## Question 32: CLR Architecture

### 🔹 What
The **Common Language Runtime (CLR)** is the execution engine for .NET. It's the layer between your compiled C# code and the operating system. Key components:

1. **Class Loader** — Loads types from assemblies on demand (lazy loading). Resolves type dependencies.
2. **JIT Compiler** — Converts IL (Intermediate Language) to native machine code at runtime, method by method, on first call.
3. **Garbage Collector (GC)** — Automatically manages heap memory. Identifies and reclaims unreachable objects.
4. **Type System** — Enforces type safety at runtime. The CLR verifies IL code before JITting (verification).
5. **Thread Pool** — Manages a pool of worker threads for efficient parallel execution.
6. **Exception Engine** — Handles structured exception handling (SEH). Walks the stack to find catch/finally blocks.
7. **Security** — Code Access Security (CAS, legacy), assembly identity, and strong naming.

### 🔹 Why
The CLR provides **managed execution** — memory safety, type safety, and exception handling without manual memory management. This is why .NET doesn't have buffer overflows, dangling pointers, or use-after-free bugs (in safe code).

### 🔹 When
You interact with the CLR implicitly on every line of C# code. But understanding CLR internals matters when:
- Diagnosing production performance issues (GC pauses, JIT warmup latency).
- Optimizing startup time (ReadyToRun, AOT compilation).
- Understanding why certain patterns are faster than others.
- Debugging memory leaks or high memory usage.

### 🔹 How
```
C# Source → Roslyn Compiler → IL + Metadata (in .dll/.exe)
                                    ↓
                              CLR loads assembly
                                    ↓
                            JIT compiles IL → Native Code
                                    ↓
                              CPU executes native code
                                    ↓
                            GC manages heap memory
```

The CLR is itself native code (written in C++ for CoreCLR). On .NET 8+, the runtime ships as `coreclr.dll` (Windows) / `libcoreclr.so` (Linux).

### 🔹 Example

```csharp
// You can inspect CLR internals at runtime
Console.WriteLine($"CLR Version: {Environment.Version}");
Console.WriteLine($"OS: {RuntimeInformation.OSDescription}");
Console.WriteLine($"Process Architecture: {RuntimeInformation.ProcessArchitecture}");
Console.WriteLine($"GC IsServer: {GCSettings.IsServerGC}");
Console.WriteLine($"GC Latency Mode: {GCSettings.LatencyMode}");

// Tiered compilation — JIT behavior
// Tier 0: Quick JIT on first call (fast compilation, slower code)
// Tier 1: Re-JIT hot methods with optimizations (slow compilation, faster code)
// This is why .NET apps "warm up" — first requests are slower
```

### 🔹 Common Interview Traps

1. **"C# is interpreted"** — No. C# is compiled twice: once by Roslyn to IL, then by JIT to native code. It's not interpreted.
2. **"JIT compiles the entire assembly"** — No. JIT compiles method by method, on first invocation. Unused methods are never compiled.
3. **".NET Core and .NET Framework use the same CLR"** — No. .NET Framework uses the original CLR. .NET Core / .NET 5+ uses CoreCLR, a completely rewritten, cross-platform runtime.
4. **"AOT replaces JIT"** — NativeAOT (available since .NET 7) compiles ahead-of-time, eliminating JIT. But it has limitations: no reflection emit, limited dynamic code generation.
5. **"The CLR is the same as the BCL"** — No. CLR is the runtime engine. BCL (Base Class Library) is the standard library (`System.Collections`, `System.IO`, etc.). They're shipped together but conceptually separate.

---

## Question 33: JIT Compilation

### 🔹 What
The **Just-In-Time compiler** converts IL (Intermediate Language) bytecode into native machine code at runtime. This happens method-by-method, the first time a method is called.

Modern .NET uses **Tiered Compilation**:
- **Tier 0 (Quick JIT)**: Compiles fast, generates decent but unoptimized code. First call.
- **Tier 1 (Optimized JIT)**: After a method is called ~30 times, it's re-compiled with full optimizations (inlining, dead code elimination, loop optimizations, register allocation). Called "rejitting."
- **On-Stack Replacement (OSR)**: Long-running methods (tight loops) can be upgraded from Tier 0 to Tier 1 mid-execution.

### 🔹 Why
JIT exists as a compromise between interpretation (slow execution, fast startup) and AOT (fast execution, slow/large builds). JIT has a unique advantage: it can optimize based on **runtime information** — actual CPU, actual branch patterns, actual types. This means JIT code can sometimes be faster than AOT code.

### 🔹 When
JIT matters for:
- **Startup time** — First requests in an API are slower (Tier 0 compilation). Use ReadyToRun (R2R) images to pre-compile.
- **Steady-state performance** — After warmup, hot methods reach Tier 1 with aggressive optimizations.
- **Serverless / Lambda** — Cold starts are dominated by JIT. Consider NativeAOT for Lambda.

### 🔹 How
JIT optimizations include:
- **Method inlining**: Small methods are inlined at the call site, eliminating call overhead.
- **Devirtualization**: When the JIT knows the concrete type, it replaces virtual calls with direct calls.
- **Bounds check elimination**: Array accesses in `for` loops where the JIT proves the index is always in bounds.
- **Dead code elimination**: Unreachable code is removed.
- **Constant folding**: `const int x = 5 * 3;` is computed at JIT time, not runtime.

### 🔹 Example

```csharp
// Method that benefits from JIT optimizations
public int SumArray(int[] data)
{
    int sum = 0;
    for (int i = 0; i < data.Length; i++) // JIT eliminates bounds check
    {
        sum += data[i]; // After Tier 1, this is as fast as hand-written C
    }
    return sum;
}

// ReadyToRun — pre-compile for faster startup
// In .csproj:
// <PublishReadyToRun>true</PublishReadyToRun>
// Creates hybrid images: pre-compiled native + IL (for tiered recompilation)

// Monitor JIT behavior
// DOTNET_JitDisasm=SumArray   ← environment variable to dump generated assembly
// DOTNET_TieredCompilation=0  ← disable tiered compilation (for benchmarking)
```

### 🔹 Common Interview Traps

1. **"JIT overhead is always bad"** — Not necessarily. Tiered compilation makes Tier 0 very fast (~1-2ms per method). Only complex methods have noticeable JIT time.
2. **"ReadyToRun eliminates JIT"** — No. R2R provides pre-compiled code that's used on first call (skips Tier 0), but Tier 1 rejitting still happens for hot methods.
3. **"JIT-compiled code is slower than C++"** — Not always. JIT can use runtime profiling (PGO) to optimize hot paths better than static AOT compilers.
4. **"Every method is JIT-compiled"** — Only methods that are actually called. And with tiered compilation, the first compilation is intentionally unoptimized.
5. **"NativeAOT is always better"** — NativeAOT has instant startup but loses runtime optimization. For long-running services, JIT with tiered compilation + PGO often produces faster steady-state code.

---

## Question 34: GC Generations

### 🔹 What
The .NET GC uses a **generational** collection strategy with three generations:

- **Gen 0**: New objects. Collected most frequently. Typically survives objects with short lifetimes. Gen 0 collection is very fast (~1-10ms).
- **Gen 1**: Objects that survived one Gen 0 collection. Acts as a buffer between short-lived and long-lived objects.
- **Gen 2**: Long-lived objects that survived multiple collections. Collected rarely. Gen 2 collection is expensive (can be 100ms+, involves full heap scan).

Plus the **Large Object Heap (LOH / Gen 3)**: Objects ≥ 85,000 bytes go directly here. Collected with Gen 2 but NOT compacted by default (fragmentation risk).

And the **Pinned Object Heap (POH)** (.NET 5+): For objects that need to stay at a fixed memory address (interop scenarios).

### 🔹 Why
The generational hypothesis: "Most objects die young." In a typical API:
- Request-scoped objects (DTOs, view models, temp strings) → Gen 0 (short-lived, collected cheaply).
- Services, caches, connection pools → Gen 2 (long-lived, rarely collected).

By collecting Gen 0 frequently and Gen 2 rarely, the GC avoids scanning the entire heap on every collection.

### 🔹 When
Understanding GC generations matters when:
- **Diagnosing latency spikes** — Gen 2 collections cause pauses. If you see periodic 100ms+ latency spikes, check GC.
- **Optimizing memory** — Reducing allocations (especially in Gen 0 hot paths) directly reduces GC frequency.
- **Tuning server workloads** — Server GC vs Workstation GC, background GC vs foreground GC.

### 🔹 How
- Objects are allocated on Gen 0 using a bump allocator (just increment a pointer — fastest allocation strategy possible).
- When Gen 0 fills up, a Gen 0 collection runs: mark living objects, copy survivors to Gen 1, reset Gen 0.
- When Gen 1 fills up, collect Gen 0 + Gen 1 (survivors go to Gen 2).
- Gen 2 collections are "full" collections — scan everything.

**Server GC** (for ASP.NET): One heap per logical CPU core, collections run in parallel across cores.
**Workstation GC**: Single heap, optimized for UI responsiveness.

### 🔹 Example

```csharp
// Monitor GC in a high-throughput API
app.MapGet("/gc-stats", () =>
{
    return new
    {
        Gen0Collections = GC.CollectionCount(0),
        Gen1Collections = GC.CollectionCount(1),
        Gen2Collections = GC.CollectionCount(2),
        TotalMemory = GC.GetTotalMemory(false),
        GCMemoryInfo = GC.GetGCMemoryInfo()
    };
});

// BAD: Creating temp objects in a hot loop → Gen 0 pressure
public decimal CalculateTotalBad(IEnumerable<Order> orders)
{
    return orders
        .Select(o => new { o.Price, o.Quantity }) // Anonymous type = heap allocation per item
        .Sum(x => x.Price * x.Quantity);
}

// GOOD: Avoid allocations
public decimal CalculateTotalGood(IEnumerable<Order> orders)
{
    return orders.Sum(o => o.Price * o.Quantity); // No intermediate allocations
}
```

### 🔹 Common Interview Traps

1. **"Gen 0 collections are expensive"** — No. Gen 0 is the cheapest — typically sub-millisecond. It only scans new objects (small portion of heap).
2. **"You should call `GC.Collect()` to free memory"** — Almost never. Forcing GC promotes surviving objects to Gen 1/2, making future collections MORE expensive. Only legitimate use: before a benchmark.
3. **"LOH is collected separately"** — No. LOH is collected during Gen 2 collections. But it's NOT compacted by default (you can enable it: `GCSettings.LargeObjectHeapCompactionMode`).
4. **"More memory = fewer GC collections"** — True but misleading. Gen 2 collections become more expensive because there's more to scan.
5. **"Server GC uses more memory"** — Yes. Server GC trades memory for throughput. It uses separate heaps per core and has larger allocation budgets.

---

## Question 35: Finalizer vs Dispose / `IDisposable` Pattern

### 🔹 What
Both are mechanisms for cleaning up resources, but they work very differently:

- **Finalizer** (`~ClassName()`): Called by the GC on a separate finalizer thread after the object is determined to be unreachable. You have NO control over when it runs. It's a safety net, not a primary cleanup mechanism.
- **Dispose** (`IDisposable.Dispose()`): Called explicitly by your code (or via `using` statement). Deterministic — runs exactly when you want it.

### 🔹 Why
Finalizers exist because GC handles managed memory but knows nothing about unmanaged resources (file handles, database connections, network sockets, OS handles). Without finalizers, if someone forgets to call `Dispose()`, unmanaged resources leak forever.

But finalizers are expensive: objects with finalizers survive an extra GC cycle (moved from finalization queue to f-reachable queue), and the finalizer thread is a bottleneck. That's why `Dispose()` is the primary mechanism and finalizers are the backup.

### 🔹 When
**Implement `IDisposable` when:**
- Your class owns unmanaged resources (file handles, connections, native memory).
- Your class owns other `IDisposable` objects.

**Use a finalizer only when:**
- Your class directly holds an unmanaged resource (not wrapped in a `SafeHandle`).
- You need a safety net for when consumers forget `Dispose()`.

**Modern .NET**: Prefer `SafeHandle` subclasses over raw finalizers. `SafeHandle` handles the dirty work correctly.

### 🔹 How
The canonical `IDisposable` pattern:

```csharp
public class DatabaseConnection : IDisposable
{
    private SafeHandle _handle;        // Unmanaged resource
    private Stream _logStream;          // Managed disposable
    private bool _disposed = false;

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);  // No need for finalizer — we've cleaned up
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            if (disposing)
            {
                // Release managed resources
                _logStream?.Dispose();
            }
            // Release unmanaged resources
            _handle?.Dispose();
            _disposed = true;
        }
    }

    ~DatabaseConnection()  // Finalizer — safety net
    {
        Dispose(disposing: false);  // Only clean unmanaged resources
    }
}
```

### 🔹 Example

```csharp
// Modern approach — less boilerplate
public sealed class TempFileManager : IDisposable
{
    private readonly string _tempPath;
    private bool _disposed;

    public TempFileManager()
    {
        _tempPath = Path.GetTempFileName();
    }

    public void WriteTo(string content)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        File.WriteAllText(_tempPath, content);
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            if (File.Exists(_tempPath))
                File.Delete(_tempPath);
        }
    }
}

// Usage — deterministic cleanup
using var tempFile = new TempFileManager();
tempFile.WriteTo("data");
// Dispose() called here, temp file deleted
```

### 🔹 Common Interview Traps

1. **"Finalizers run immediately after GC"** — No. GC queues the object. The finalizer runs on a separate thread, sometime later. Could be seconds.
2. **"Always implement a finalizer"** — No. Only if you hold raw unmanaged resources. If you only hold managed `IDisposable` objects, just implement `Dispose()` without a finalizer.
3. **"Why `GC.SuppressFinalize`?"** — If `Dispose()` already cleaned up, there's no need for the finalizer. Without this call, the object lives an extra GC cycle (finalization queue).
4. **"Can `Dispose` throw?"** — It shouldn't. `Dispose` should be idempotent and never throw. If the resource is already released, just return.
5. **`using` vs `try-finally`** — `using` is syntactic sugar for `try-finally { Dispose(); }`. `await using` for `IAsyncDisposable`.

---

## Question 36: `Span<T>` and `Memory<T>`

### 🔹 What
- **`Span<T>`**: A `ref struct` that provides a type-safe, bounds-checked view over contiguous memory — arrays, stack-allocated memory (`stackalloc`), or native memory. Zero allocation. Cannot be stored on the heap (can't be a field in a class, can't be captured by lambdas, can't cross `await`).

- **`Memory<T>`**: Similar to `Span<T>` but is a regular struct that CAN be stored on the heap. Can be used with async methods. Slightly more overhead than `Span<T>` (wraps an array + offset + length).

Think of `Span<T>` as a window into existing memory. You're not copying data — you're creating a view.

### 🔹 Why
Before `Span<T>`, working with subsets of data required copying: `array.Skip(5).Take(10).ToArray()` — allocates a new array. With `Span<T>`, you create a view: `array.AsSpan(5, 10)` — zero allocation.

This is critical for:
- Parsing (JSON, HTTP headers, protocols) — slice strings without substring allocations.
- Serialization — write directly to buffers.
- High-throughput data processing — avoid copies.

### 🔹 When
**Use `Span<T>` for:**
- Synchronous hot paths where you need to process slices of arrays/strings.
- Parsing and formatting operations.
- Buffer manipulation in serialization/deserialization.
- Any synchronous code that processes contiguous memory.

**Use `Memory<T>` for:**
- Async methods that need buffer slicing (`Span<T>` can't cross `await`).
- Storing slices as fields in classes.
- APIs that need to return a memory view.

### 🔹 How
`Span<T>` is a `ref struct` with two fields: a managed pointer (`ref T`) and a length. It's always stack-allocated. The CLR enforces that it can never escape to the heap (no boxing, no class fields, no closures, no async).

`Memory<T>` wraps an `T[]` (or `MemoryManager<T>`) with an offset and length. `.Span` property returns a `Span<T>` for the actual processing.

### 🔹 Example

```csharp
// Parsing HTTP header without string allocation
public static ReadOnlySpan<char> GetHeaderValue(ReadOnlySpan<char> header)
{
    int colonIndex = header.IndexOf(':');
    if (colonIndex < 0) return ReadOnlySpan<char>.Empty;

    return header[(colonIndex + 1)..].Trim(); // No string allocation!
}

// Usage
string rawHeader = "Content-Type: application/json";
var value = GetHeaderValue(rawHeader.AsSpan());
// value is a view into rawHeader — zero allocation

// stackalloc + Span for temp buffer
public static string FormatPrice(decimal price)
{
    Span<char> buffer = stackalloc char[32]; // Stack-allocated, no GC
    if (price.TryFormat(buffer, out int written, "C2"))
        return new string(buffer[..written]);
    return price.ToString("C2");
}

// Memory<T> for async scenarios
public async Task ProcessDataAsync(Memory<byte> buffer)
{
    int bytesRead = await _stream.ReadAsync(buffer); // Can't use Span here
    var data = buffer[..bytesRead].Span; // Get Span for synchronous processing
    ProcessSync(data);
}
```

### 🔹 Common Interview Traps

1. **"Span<T> replaces arrays"** — No. Span is a VIEW over arrays. You still need the underlying array. Span can't be resized.
2. **"Can you use Span<T> in async methods?"** — No. `Span<T>` is a `ref struct` and can't exist across `await` points. Use `Memory<T>` instead.
3. **"Span<T> can be a class field"** — No. `ref struct` can only live on the stack. It can't be a field in a class (reference type) or be boxed.
4. **"Is ReadOnlySpan<char> the same as string?"** — No. `ReadOnlySpan<char>` is a view into characters. It can view a string, a char array, or stack memory. It's not an object.
5. **Performance**: `Span<T>` operations (slice, index) are bounds-checked but have zero allocation overhead. The JIT eliminates bounds checks where it can prove safety.

---

## Question 37: `ValueTask` vs `Task`

### 🔹 What
- **`Task<T>`**: A reference type representing a future result. Every time you return a `Task<T>`, you allocate an object on the heap (unless the compiler caches it).
- **`ValueTask<T>`**: A value type (`struct`) that wraps either a `T` result directly (when the result is available synchronously) or a `Task<T>` (when actual async work is needed). Avoids the heap allocation in the synchronous completion case.

### 🔹 Why
Many async methods complete synchronously most of the time. For example, a cached read:
```csharp
public async Task<User> GetUserAsync(int id)
{
    if (_cache.TryGetValue(id, out var user))
        return user; // Completes synchronously — but still allocates a Task<User>
    return await _db.FindAsync(id);
}
```
With `Task<T>`, even the cache hit allocates a `Task<User>` on the heap. In a high-throughput API hitting cache 99% of the time, that's millions of unnecessary allocations.

`ValueTask<T>` eliminates this: the synchronous case returns the value directly (struct on the stack), and only the truly async case allocates a `Task<T>`.

### 🔹 When
**Use `ValueTask<T>` when:**
- The method frequently completes synchronously (cached results, pooled resources, buffered I/O).
- You're writing a library or framework method called millions of times.
- The performance difference matters (hot paths).

**Use `Task<T>` when:**
- The method almost always does truly async work (HTTP calls, DB queries).
- Simplicity matters (most application-level code).
- You need to await the result multiple times (ValueTask can only be awaited ONCE).

### 🔹 How
`ValueTask<T>` is a discriminated union of sorts: it holds either a `T _result` or an `IValueTaskSource` (or `Task<T>`). When you `await` it, if the result is available, it returns immediately with no allocation. If not, it delegates to the underlying `Task`.

### 🔹 Example

```csharp
// ValueTask — cache-first pattern
public ValueTask<ProductDto> GetProductAsync(string id)
{
    if (_cache.TryGetValue(id, out var product))
        return ValueTask.FromResult(product);  // No allocation!

    return new ValueTask<ProductDto>(LoadFromDbAsync(id));  // Wraps the Task
}

private async Task<ProductDto> LoadFromDbAsync(string id)
{
    var entity = await _dbContext.Products.FindAsync(id);
    var dto = _mapper.Map<ProductDto>(entity);
    _cache.Set(id, dto, TimeSpan.FromMinutes(5));
    return dto;
}
```

### 🔹 Common Interview Traps

1. **"ValueTask is always better than Task"** — No. ValueTask has restrictions: can only be awaited once, can't be cached, can't call `.Result` multiple times. Task is simpler and safer for most code.
2. **"Can you await a ValueTask twice?"** — NO. Undefined behavior. If you need to store the result, `await` it once and store the value. Or call `.AsTask()` first.
3. **"ValueTask eliminates all allocation"** — Only in the synchronous case. When actual async work happens, it still allocates internally.
4. **"Use ValueTask everywhere in your API"** — Don't. The complexity isn't worth it for application code. Use for library code and hot paths only.
5. **"ValueTask<T> is a struct — isn't it copied on every return?"** — Yes, but it's only 16 bytes (a reference + a value). Copying 16 bytes is cheaper than allocating a Task on the heap.

---

## Question 38: `WeakReference<T>`

### 🔹 What
A `WeakReference<T>` holds a reference to an object without preventing it from being garbage collected. If the only references to an object are weak references, the GC can collect it.

```csharp
var target = new ExpensiveObject();
var weak = new WeakReference<ExpensiveObject>(target);

target = null; // Remove the strong reference
GC.Collect();  // Object MAY be collected

if (weak.TryGetTarget(out var obj))
    Console.WriteLine("Still alive");
else
    Console.WriteLine("Collected by GC");
```

### 🔹 Why
`WeakReference` solves the "cache memory leak" problem. You want to cache objects for performance, but you don't want the cache to prevent GC from reclaiming memory when the system is under pressure.

### 🔹 When
**Use `WeakReference` for:**
- Memory-sensitive caches where eviction should be driven by memory pressure.
- Preventing object graphs from keeping large objects alive unintentionally.
- Event handler patterns to prevent subscribers from being kept alive.

**Don't use for:**
- Primary caching — use `IMemoryCache` with size limits and expiration instead. `WeakReference` gives you no control over eviction policy.
- Anything where you need the object to definitely exist.

### 🔹 How
The GC has special knowledge of weak references. During the mark phase, weak references are NOT traversed. After marking, the GC checks: if the target is unmarked (unreachable), the weak reference's target is set to null.

### 🔹 Example

```csharp
// Weak event pattern — prevents memory leaks
public class EventAggregator
{
    private readonly List<WeakReference<Action<DomainEvent>>> _handlers = new();

    public void Subscribe(Action<DomainEvent> handler)
    {
        _handlers.Add(new WeakReference<Action<DomainEvent>>(handler));
    }

    public void Publish(DomainEvent @event)
    {
        for (int i = _handlers.Count - 1; i >= 0; i--)
        {
            if (_handlers[i].TryGetTarget(out var handler))
                handler(@event);
            else
                _handlers.RemoveAt(i); // Clean up collected references
        }
    }
}
```

### 🔹 Common Interview Traps

1. **"WeakReference is good for caching"** — Debatable. The GC can collect at any time, so cache hit rate is unpredictable. Use `IMemoryCache` or `ConcurrentDictionary` with explicit eviction for production caches.
2. **"WeakReference prevents memory leaks"** — It can help, but it's not a silver bullet. The root cause of leaks should be fixed (event unsubscription, proper `Dispose`, etc.).
3. **"Is `WeakReference` thread-safe?"** — `TryGetTarget` is thread-safe. But the pattern of "check then use" is inherently racy — the object could be collected between `TryGetTarget` and your next access (though if `TryGetTarget` returns true and you hold the strong reference, you're safe).
4. **Long vs Short weak references** — `new WeakReference<T>(target, trackResurrection: true)` creates a "long" weak reference that survives finalization. Short weak references (default) are cleared as soon as the GC determines the object is unreachable.

---

## Question 39: GC Pressure and How to Reduce It

### 🔹 What
**GC pressure** is the rate at which your application allocates objects on the managed heap. High GC pressure means frequent garbage collections, which means more CPU time spent collecting and more potential for latency spikes (especially Gen 2 collections).

### 🔹 Why
In a high-throughput API handling 50K req/s, every unnecessary allocation adds up. If each request allocates 100 small objects, that's 5 million allocations per second — all becoming garbage immediately. Gen 0 fills up constantly, Gen 0 collections fire every few milliseconds, and occasionally objects get promoted to Gen 1/2, causing expensive collections.

### 🔹 When
GC pressure matters in:
- High-throughput APIs (50K+ req/s).
- Real-time systems (gaming, financial tickers).
- Long-running services (24/7 background workers).
- Any system where latency consistency matters (P99 latency affected by GC pauses).

### 🔹 How — Strategies to Reduce GC Pressure

```csharp
// 1. Object pooling with ObjectPool<T>
private static readonly ObjectPool<StringBuilder> _sbPool =
    new DefaultObjectPoolProvider().CreateStringBuilderPool();

public string BuildResponse(IEnumerable<OrderDto> orders)
{
    var sb = _sbPool.Get();
    try
    {
        foreach (var order in orders)
            sb.AppendLine($"Order {order.Id}: {order.Total:C}");
        return sb.ToString();
    }
    finally { _sbPool.Return(sb); } // Return to pool instead of GC
}

// 2. ArrayPool<T> for temporary arrays
public async Task ProcessLargeFileAsync(Stream stream)
{
    byte[] buffer = ArrayPool<byte>.Shared.Rent(81920); // Rent from pool
    try
    {
        int bytesRead;
        while ((bytesRead = await stream.ReadAsync(buffer)) > 0)
            Process(buffer.AsSpan(0, bytesRead));
    }
    finally { ArrayPool<byte>.Shared.Return(buffer); } // Return to pool
}

// 3. Use structs for small, short-lived data in hot paths
public readonly struct PriceQuote // Stack allocated when local
{
    public decimal Bid { get; init; }
    public decimal Ask { get; init; }
    public DateTime Timestamp { get; init; }
}

// 4. Avoid LINQ in hot paths — it allocates iterators
// BAD:
var sum = orders.Where(o => o.IsActive).Sum(o => o.Total);
// Where() allocates an iterator, Sum() enumerates it

// GOOD:
decimal sum = 0;
foreach (var order in orders)
    if (order.IsActive) sum += order.Total;

// 5. Use Span<T> / ReadOnlySpan<T> for slicing
ReadOnlySpan<char> firstName = fullName.AsSpan(0, spaceIndex); // No allocation
```

### 🔹 Common Interview Traps

1. **"Zero allocations is always the goal"** — No. Readability matters. Optimize allocations only in measured hot paths. Premature optimization is the root of all evil.
2. **"Calling GC.Collect() reduces pressure"** — It forces a collection but promotes survivors, potentially making things worse. The GC is usually better at deciding when to collect.
3. **"Server GC handles pressure better"** — Server GC has higher throughput but uses more memory and can have longer pause times. It's a trade-off, not a silver bullet.
4. **"LINQ always has bad performance"** — LINQ on small collections is fine. The allocation cost is negligible for non-hot-path code. Only avoid LINQ in tight loops processing millions of items.

---

## Question 40: `stackalloc`

### 🔹 What
`stackalloc` allocates a block of memory on the stack instead of the heap. Zero GC involvement — the memory is automatically freed when the method returns.

```csharp
Span<int> numbers = stackalloc int[100]; // 400 bytes on the stack, no GC
```

### 🔹 Why
For temporary buffers in hot paths, `stackalloc` eliminates heap allocation entirely. Useful for formatting, parsing, cryptographic operations, and any scenario with small, short-lived buffers.

### 🔹 When
**Use `stackalloc` when:**
- Buffer size is small and known at compile time (< 1KB is a good guideline).
- The method is synchronous (stack memory can't survive `await`).
- You're in a hot path where every allocation counts.

**Don't use when:**
- Buffer might be large (stack overflow risk — default stack is ~1MB).
- The method is async.
- The buffer needs to outlive the method.

### 🔹 How
`stackalloc` adjusts the stack pointer to reserve space. When the method returns, the stack pointer is restored — instant deallocation. The memory is NOT initialized to zero for performance (use `stackalloc int[100]` syntax in expressions to get zero-initialized in safe context).

### 🔹 Example

```csharp
// Safe pattern: stackalloc with fallback to ArrayPool for large sizes
public string ComputeHash(ReadOnlySpan<byte> data)
{
    const int maxStackSize = 256;
    int hashSize = SHA256.HashSizeInBytes;

    Span<byte> hashBuffer = hashSize <= maxStackSize
        ? stackalloc byte[hashSize]      // Small → stack
        : new byte[hashSize];             // Large → heap (or ArrayPool)

    SHA256.HashData(data, hashBuffer);
    return Convert.ToHexString(hashBuffer);
}

// Formatting without allocation
public static bool TryFormatOrderId(int orderId, Span<char> destination, out int written)
{
    Span<char> buffer = stackalloc char[16];
    buffer[0] = 'O';
    buffer[1] = 'R';
    buffer[2] = 'D';
    buffer[3] = '-';
    if (orderId.TryFormat(buffer[4..], out int digits))
    {
        buffer[..(4 + digits)].CopyTo(destination);
        written = 4 + digits;
        return true;
    }
    written = 0;
    return false;
}
```

### 🔹 Common Interview Traps

1. **"`stackalloc` is unsafe"** — In C# 7.2+, `stackalloc` can be assigned to `Span<T>` in safe code. You only need `unsafe` if using raw pointers.
2. **"Stack space is unlimited"** — No. ~1MB per thread. Allocating too much causes `StackOverflowException`, which cannot be caught.
3. **"Use `stackalloc` for all temp buffers"** — Only for small, fixed-size buffers. For variable-size, use the pattern: `size <= threshold ? stackalloc : ArrayPool.Rent()`.
4. **"`stackalloc` in loops"** — Each iteration allocates on the stack. If the loop runs many times, you can blow the stack. The JIT may optimize this, but don't rely on it.
