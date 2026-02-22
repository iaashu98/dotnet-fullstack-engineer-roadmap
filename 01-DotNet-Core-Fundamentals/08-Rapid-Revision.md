# Section 8: Rapid Revision

> **Part 8 of 8** — .NET Core Fundamentals Interview Guide
> Rapid-fire, scenario-based, and deep-dive questions for final round prep

---

## TOP 50 RAPID-FIRE QUESTIONS (One-Liner Answers)

---

**1. What is the CLR?**
The Common Language Runtime — the execution engine that provides JIT compilation, garbage collection, type safety, and exception handling.

**2. What is JIT compilation?**
Converts IL (Intermediate Language) to native machine code at runtime, method by method on first call.

**3. Difference between `==` and `.Equals()` for reference types?**
`==` checks reference equality by default; `.Equals()` can be overridden for value equality. Records and strings override both.

**4. What is `readonly` vs `const`?**
`const` is compile-time constant (inlined), `readonly` is runtime constant (set in constructor/declaration only).

**5. Purpose of `yield return`?**
Creates an iterator (state machine) that produces values lazily, one at a time, without buffering the entire collection.

**6. What happens if you don't `await` a Task?**
The task runs fire-and-forget. Exceptions are swallowed (lost) and the caller cannot know when it completes.

**7. What is `Task.WhenAll` vs `Task.WhenAny`?**
`WhenAll` completes when ALL tasks finish; `WhenAny` completes when the FIRST task finishes.

**8. Can you use `lock` with `async/await`?**
No. Use `SemaphoreSlim(1,1)` with `WaitAsync()` for async-compatible mutual exclusion.

**9. What is a memory leak in .NET?**
Objects that are referenced (rooted) but no longer needed — most commonly from event handlers, static collections, closures, or captured references.

**10. Difference between `Array` and `List<T>`?**
Array is fixed-size with contiguous memory; `List<T>` wraps an array and dynamically resizes (doubling capacity).

**11. What is `Span<T>` in one sentence?**
A stack-only, zero-allocation view over a contiguous region of memory (arrays, strings, native buffers).

**12. Purpose of `IDisposable`?**
Deterministic cleanup of unmanaged resources (file handles, connections, sockets) that the GC cannot manage.

**13. What is a finalizer?**
A `~ClassName()` method called by the GC before reclaiming memory — a safety net for unmanaged resource cleanup if `Dispose()` was not called.

**14. Difference between `throw` and `throw ex`?**
`throw` preserves the original stack trace; `throw ex` resets it (losing debugging information).

**15. What does `sealed` do?**
Prevents class inheritance. Enables JIT devirtualization for better performance.

**16. What is middleware short-circuiting?**
When a middleware returns a response WITHOUT calling `next()`, bypassing all downstream middleware.

**17. Default DI lifetime for `DbContext`?**
Scoped — one instance per HTTP request.

**18. What is the `[ApiController]` attribute?**
Enables automatic model validation, parameter binding inference, and `ProblemDetails` error responses.

**19. Difference between `AddSingleton` and `AddScoped`?**
Singleton creates ONE instance for the app lifetime; Scoped creates ONE instance per request/scope.

**20. What is the Captive Dependency problem?**
When a Singleton captures a Scoped dependency, the scoped service lives forever (incorrect behavior).

**21. What is `AsNoTracking()` in EF Core?**
Disables change tracking for queries — improves performance for read-only operations.

**22. What is the N+1 problem?**
Loading N entities then triggering 1 additional query per entity for related data, resulting in N+1 database queries.

**23. How does EF Core detect changes?**
Snapshot change detection — compares current property values against stored snapshots on `SaveChanges()`.

**24. What is a shadow property in EF Core?**
A property that exists in the EF model and database but NOT in the C# entity class.

**25. What is `ExecuteUpdate` in EF Core 7+?**
Bulk update that generates SQL directly without loading entities into memory.

**26. How does Dapper differ from EF Core?**
Dapper is a micro-ORM that maps raw SQL results to objects. No change tracking, no LINQ translation, no migrations.

**27. What is `IQueryable` deferred execution?**
The query builds an expression tree but does NOT execute until materialized (`.ToList()`, `.First()`, etc.).

**28. What does `Expression<Func<T, bool>>` do?**
Stores the lambda as an inspectable expression tree (data structure) rather than compiled code, enabling SQL translation.

**29. What is Serilog?**
A structured logging library with a pipeline model (Sources → Enrichers → Sinks) for rich, queryable log data.

**30. What is a `LoggerMessage` source generator?**
Compile-time generated logging methods that eliminate boxing, string allocation, and runtime formatting.

**31. What is `CancellationToken` for?**
Cooperative cancellation — allows callers to signal that work should stop (client disconnect, timeout).

**32. What is the difference between `ValueTask` and `Task`?**
`ValueTask` avoids heap allocation when the result is available synchronously — used in hot async paths.

**33. What is `record` in C#?**
A reference type with value-based equality, immutability by default, and compiler-generated `Equals`, `GetHashCode`, `ToString`.

**34. What is `init` keyword?**
Allows setting a property only during object initialization (not afterward), providing immutability without constructors.

**35. What is `required` keyword (C# 11)?**
Forces callers to set a property during initialization — compile-time enforcement.

**36. What is nullable reference types?**
Compiler feature (C# 8+) that warns about possible null dereferences, making nullability explicit with `?` annotation.

**37. What is `global using`?**
A `using` directive that applies to ALL files in the project, reducing boilerplate.

**38. What is covariance?**
Allowing `IEnumerable<Dog>` to be used as `IEnumerable<Animal>` (subtype → supertype for output positions).

**39. What is `FrozenDictionary` (.NET 8)?**
A read-only dictionary optimized for faster lookups after a slow creation — ideal for static lookup tables.

**40. What does `GC.SuppressFinalize` do?**
Tells the GC not to call the finalizer because cleanup is already done (called in `Dispose()`).

**41. What is Gen 0 vs Gen 2 GC?**
Gen 0 collects short-lived objects (fast, frequent). Gen 2 collects long-lived objects (slow, infrequent).

**42. What is the LOH?**
Large Object Heap — objects > 85KB are allocated here, collected with Gen 2, and not compacted by default.

**43. What is ThreadPool starvation?**
When all ThreadPool threads are blocked (waiting synchronously), preventing new work from being processed.

**44. What is `ConfigureAwait(false)`?**
Tells the awaiter to resume on any thread, not the original sync context — used in library code to prevent deadlocks.

**45. What is Response Caching vs Output Caching?**
Response Caching uses HTTP `Cache-Control` headers; Output Caching (.NET 7+) is server-side with tag-based invalidation.

**46. What is the Options pattern?**
Binds configuration sections to strongly-typed classes and injects them via `IOptions<T>`.

**47. What is `ValidateOnStart()` in options?**
Validates configuration at application startup instead of on first use — fails fast.

**48. What is an Action Filter?**
MVC filter that runs before/after an action method — used for logging, validation, or modifying results.

**49. What is `IAsyncEnumerable<T>`?**
Streams results asynchronously, yielding one item at a time without loading everything into memory.

**50. What is a `Channel<T>` in .NET?**
An async-native, high-performance producer-consumer queue — the in-memory message queue between tasks.

---

## 20 TRICKY SCENARIO-BASED QUESTIONS

---

### S1. A production API is returning stale data. What do you investigate?

**Answer:**
1. **Caching layer** — Is `IMemoryCache` or Redis returning outdated entries? Check TTLs and invalidation.
2. **EF Core change tracking** — Is a stale `DbContext` being reused? Check if it is accidentally registered as Singleton.
3. **Output caching** — Is the response being served from output/response cache?
4. **CDN** — Is a reverse proxy or CDN caching the response?
5. **Read replica lag** — If reading from a replica, there may be replication delay.

**Investigation path:** Enable EF Core SQL logging, check if the database is actually queried on each request, verify cache hit/miss metrics.

---

### S2. Your ASP.NET Core app starts fine but gradually slows down under load. What is happening?

**Answer:**
Most likely **ThreadPool starvation**. Look for:
- Blocking calls: `.Result`, `.Wait()`, `Task.Run()` wrapping sync code
- Synchronous I/O: `StreamReader.ReadToEnd()` instead of `ReadToEndAsync()`
- `lock` contention: Long-held locks blocking multiple threads

**Diagnosis:** Monitor `ThreadPool.GetAvailableThreads()`. If available threads drops to 0, that confirms starvation. Fix: convert all I/O to async.

---

### S3. You have a Singleton service that depends on a Scoped `DbContext`. The app works fine in development but fails in production. Why?

**Answer:**
Development has `ValidateScopes = true` by default, which catches this at startup. In production, scope validation might be disabled. The Singleton captures the first `DbContext` instance and reuses it forever — leading to stale data, connection issues, and eventual crashes when the connection is recycled.

**Fix:** Use `IServiceScopeFactory` in the Singleton to create scopes manually, or redesign the dependency.

---

### S4. An EF Core query that worked with 100 records is now causing OutOfMemoryException with 1 million records. What went wrong?

**Answer:**
Likely loading all 1 million entities into memory with change tracking. Each entity has a tracked snapshot, roughly doubling memory usage.

**Fix:**
1. Use `AsNoTracking()` for read-only queries
2. Use projections (`Select`) to load only needed columns
3. Stream results with `IAsyncEnumerable` instead of `ToListAsync()`
4. Paginate with `Skip().Take()`
5. Use `ExecuteUpdate`/`ExecuteDelete` for batch operations

---

### S5. A junior developer wrote `private static readonly List<Order> _cache = new();` in a Singleton service. What is the problem?

**Answer:**
1. **Thread safety** — `List<T>` is not thread-safe. Concurrent reads/writes cause corruption and index-out-of-range exceptions.
2. **Memory leak** — Items added are never removed (no eviction policy). Memory grows until OOM.
3. **No expiration** — Stale data served indefinitely.

**Fix:** Use `IMemoryCache` with expiration policies, or `ConcurrentDictionary` if you need custom logic.

---

### S6. You call `await Task.Run(() => _dbContext.SaveChanges())` in an ASP.NET Core controller. What is wrong?

**Answer:**
1. `Task.Run()` offloads to a ThreadPool thread — but you're ALREADY on a ThreadPool thread in ASP.NET Core. Net effect: you block one thread while consuming another.
2. `SaveChanges()` is synchronous — it blocks the new ThreadPool thread waiting for the database.

**Fix:** Use `await _dbContext.SaveChangesAsync()` directly. No `Task.Run()`.

---

### S7. Your Serilog logs show the same log entry appearing multiple times per request. Why?

**Answer:**
Likely registered multiple Serilog providers or have both the default console logger AND Serilog active. Check `builder.Logging.ClearProviders()` before adding Serilog. Also check if the middleware runs multiple times (branching pipeline).

---

### S8. A controller action caches data using `IMemoryCache`, but after deploying to Kubernetes with 3 replicas, users see inconsistent data. Why?

**Answer:**
`IMemoryCache` is in-process. Each replica has its own cache. User A's request hits replica 1 (cached), User A's next request hits replica 2 (cache miss, loads from DB).

**Fix:** Use distributed cache (Redis) via `IDistributedCache`, or use sticky sessions (not recommended).

---

### S9. A Dapper multi-mapping query returns all `Customer` properties as null. What is the issue?

**Answer:**
Incorrect `splitOn` parameter. Dapper splits columns into mapped types based on the split column name. If the split column name does not match any column in the result set, Dapper maps all columns to the first type.

**Fix:** Verify column order in the SELECT matches the type order, and `splitOn` matches the first column of each subsequent type.

---

### S10. Your EF Core migration adds a non-nullable column to an existing table with data. The migration fails. Why?

**Answer:**
The new column has no default value. Existing rows cannot have a non-nullable column with no value.

**Fix:** Add a default value in the migration:

```csharp
migrationBuilder.AddColumn<string>(
    name: "Status",
    table: "Orders",
    nullable: false,
    defaultValue: "Unknown");
```

Or make the column nullable, populate data, then alter to non-nullable.

---

### S11. You are seeing `ObjectDisposedException` on `DbContext` in a background service. What is happening?

**Answer:**
The background service is Singleton. It received a `DbContext` that was disposed when the request scope ended. The `DbContext` reference is now invalid.

**Fix:** Inject `IServiceScopeFactory`, create a scope within the background processing loop, and resolve `DbContext` from the scope:

```csharp
using var scope = _scopeFactory.CreateScope();
var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
```

---

### S12. A LINQ query returns different results when you add `.ToList()` before a `.Where()` clause. Why?

**Answer:**
Without `.ToList()`, the `.Where()` translates to SQL and executes in the database. With `.ToList()` first, ALL data is loaded into memory, then `.Where()` runs as LINQ to Objects. The database might have different string comparison rules (case-insensitive) than C# (case-sensitive by default).

---

### S13. Your `async` method works correctly but never returns. What is the likely issue?

**Answer:**
A **deadlock**, typically caused by mixing sync and async code. Calling `.Result` or `.Wait()` on a task while on a thread with a `SynchronizationContext` (WPF, WinForms, legacy ASP.NET) causes a deadlock.

In ASP.NET Core (no SynchronizationContext), this usually means calling `.Result` inside a lock or holding a resource that the continuation needs.

---

### S14. You need to run the same database query 10,000 times per second. How do you optimize?

**Answer:**
1. **Compiled query** — `EF.CompileAsyncQuery()` eliminates expression tree compilation
2. **AsNoTracking** — Skip change tracking overhead
3. **Caching** — If data changes infrequently, cache results
4. **DbContext pooling** — `AddDbContextPool()` reuses contexts
5. **Connection pooling** — Ensure ADO.NET connection pool is sized appropriately
6. **Dapper** — If EF Core overhead is still too much, raw Dapper is ~2-3x faster

---

### S15. A controller has `[Authorize]` but unauthenticated requests are still reaching the action. Why?

**Answer:**
1. `UseAuthentication()` / `UseAuthorization()` middleware is not registered or in the wrong order
2. Middleware order is incorrect — `MapControllers()` is called before `UseAuthorization()`
3. The `AllowAnonymous` attribute is applied at a higher level (controller) overriding the action-level `Authorize`
4. Authentication scheme mismatch — wrong scheme is configured

---

### S16. You deploy a .NET app to production and startup takes 15 seconds. How do you reduce it?

**Answer:**
1. **ReadyToRun** — Pre-compile with `<PublishReadyToRun>true</PublishReadyToRun>`
2. **NativeAOT** (.NET 7+) — Full AOT compilation, sub-second startup
3. **Trim unused code** — `<PublishTrimmed>true</PublishTrimmed>`
4. **Lazy initialization** — Don't load everything at startup
5. **Reduce DI registrations** — Large numbers of registrations slow startup
6. **EF Core compiled model** — `dotnet ef dbcontext optimize` pre-builds the model

---

### S17. An `IOptionsMonitor.OnChange` callback fires every 2 seconds continuously. What is wrong?

**Answer:**
Likely a file watcher loop. If your appsettings file is on a network share or in a Docker volume, file system events may fire repeatedly. Also, some editors save files by writing to a temp file and renaming, which triggers multiple change events.

**Fix:** Debounce the callback, or use `IOptionsSnapshot` instead (evaluates per-request, no callback).

---

### S18. Your background service processes messages from a Channel successfully but the application crashes after 24 hours with OutOfMemory. Why?

**Answer:**
Likely a memory leak from:
1. **Event subscriptions** not being cleaned up
2. **Accumulating state** (adding to a list without clearing)
3. **Undiposed scopes** — Creating `IServiceScope` in each iteration but not disposing
4. **LOH fragmentation** — Large temporary arrays/strings fragmenting the Large Object Heap

**Fix:** Profile with `dotMemory` or `dotnet-dump`, look for the largest object retention paths.

---

### S19. You add a global exception filter, but exceptions from middleware are not caught. Why?

**Answer:**
Exception filters only catch exceptions from the MVC pipeline (action execution, result execution). Middleware runs OUTSIDE the MVC pipeline. Use `app.UseExceptionHandler()` middleware for global exception handling, or `IExceptionHandler` (.NET 8+).

---

### S20. Two users edit the same order simultaneously. One user's changes are silently lost. How do you fix this?

**Answer:**
Implement **optimistic concurrency** with a row version:

1. Add `[Timestamp] byte[] RowVersion` to the entity
2. EF Core includes `WHERE RowVersion = @original` in UPDATE
3. If another user changed the row, EF throws `DbUpdateConcurrencyException`
4. Handle the exception: show "this record was modified by another user" and let the user merge or retry

---

## 15 DEEP-DIVE QUESTIONS (Final Round)

---

### D1. Walk me through what happens internally when a .NET app starts up and handles its first HTTP request.

**Answer:**
1. OS loads the process, CoreCLR initializes (loaded from `hostfxr.dll` → `hostpolicy.dll` → `coreclr.dll`)
2. GC and ThreadPool are initialized
3. `Program.Main()` JIT-compiled and called
4. `WebApplication.CreateBuilder()`: creates HostBuilder, configures Kestrel, DI, Configuration, Logging
5. `builder.Services.Add*()`: registers service descriptors (no instances created yet)
6. `builder.Build()`: creates `IServiceProvider`, validates registrations (if enabled)
7. `app.Use*()`: builds middleware pipeline (ordered linked list of `RequestDelegate`)
8. `app.Run()`: starts Kestrel, begins listening on configured port
9. First request arrives → Kestrel parses HTTP → creates `HttpContext`
10. Middleware pipeline executes: ExceptionHandler → Routing → Auth → Authorization
11. Routing matches endpoint → MVC invoked
12. DI creates request scope → resolves controller + dependencies (first-time JIT compilation of constructors)
13. Filters execute → Model binding → Validation → Action method
14. Action method's first async I/O: `await dbContext.Customers.ToListAsync()`
    - EF Core first call: builds model snapshot, compiles expression tree to SQL
    - ADO.NET opens connection from pool (or creates new)
    - SQL sent to database → response parsed → entities materialized
15. Action returns → Result filter → Serialization (System.Text.Json first call: reflection/source-gen setup)
16. Response flows back through middleware → Kestrel writes bytes to socket

Subsequent requests skip most JIT compilation (methods cached) and model building (cached). Tiered compilation may recompile hot methods to Tier 1 after ~30 calls.

---

### D2. Explain how the garbage collector decides when and what to collect.

**Answer:**
**Trigger conditions:**
- Gen 0 allocation budget exceeded (~256KB for Workstation, ~4MB for Server)
- GC.Collect() called explicitly
- OS low memory notification
- Physical memory pressure

**Collection process:**
1. **Suspension** — All managed threads paused at safe points (GC safe points are inserted by JIT)
2. **Mark phase** — Starting from GC roots (stack variables, static fields, finalization queue, GC handles), recursively walk all reachable objects. Mark each as "alive."
3. **Plan phase** — Decide whether to sweep or compact
4. **Sweep/Compact** — Remove dead objects, optionally compact survivors (move together to eliminate fragmentation)
5. **Update references** — If compacted, update all pointers to the new locations
6. **Promotion** — Surviving Gen 0 objects → Gen 1. Surviving Gen 1 → Gen 2

**Generational optimization:**
Gen 0 collection only examines young objects. Card tables track references from older generations to younger — only those are checked during Gen 0 collection. This makes Gen 0 extremely fast (~1ms).

**Background GC (.NET Core):**
Gen 2 collections run concurrently with application threads (background GC). Only brief pauses for phase transitions. Gen 0/1 collections can occur DURING a background Gen 2 collection.

---

### D3. You need to design a high-performance caching layer for a .NET application handling 50,000 requests/second. Walk through your approach.

**Answer:**
1. **L1: In-memory cache** (`IMemoryCache` or `ConcurrentDictionary`) — ~nanosecond access, per-instance
2. **L2: Distributed cache** (Redis) — ~1ms access, shared across instances
3. **Cache-aside pattern** with stampede prevention using `SemaphoreSlim` or `Lazy<T>` in `ConcurrentDictionary`
4. **Tiered eviction**: LRU + TTL-based, with `CacheItemPriority` for critical data
5. **Serialization**: Use `System.Text.Json` source generators or MessagePack for L2 serialization (avoid reflection)
6. **Cache invalidation**: Event-driven (pub/sub via Redis) for cross-instance invalidation
7. **Monitoring**: Cache hit ratio metrics (should be > 90%), miss latency, eviction rate

At 50K req/s, even 1ms per cache lookup = 50 seconds of total thread time per second. L1 in-memory is essential. L2 Redis for shared state only when necessary.

---

### D4. Explain how `async/await` state machine works at the IL level.

**Answer:**
The compiler transforms an `async` method into a class implementing `IAsyncStateMachine`:

```csharp
// Your code
async Task<int> CalculateAsync()
{
    var a = await GetAAsync();
    var b = await GetBAsync();
    return a + b;
}

// Compiler generates (simplified):
struct CalculateAsyncStateMachine : IAsyncStateMachine
{
    public int state;           // -1 = initial, 0 = after first await, 1 = after second
    public AsyncTaskMethodBuilder<int> builder;
    public Task<int> awaiter1, awaiter2;
    public int a, b;            // local variables become fields

    void IAsyncStateMachine.MoveNext()
    {
        switch (state)
        {
            case -1:
                awaiter1 = GetAAsync();
                if (!awaiter1.IsCompleted)
                {
                    state = 0;
                    builder.AwaitUnsafeOnCompleted(ref awaiter1, ref this);
                    return;  // yields control
                }
                goto case 0;
            case 0:
                a = awaiter1.Result;
                awaiter2 = GetBAsync();
                if (!awaiter2.IsCompleted)
                {
                    state = 1;
                    builder.AwaitUnsafeOnCompleted(ref awaiter2, ref this);
                    return;
                }
                goto case 1;
            case 1:
                b = awaiter2.Result;
                builder.SetResult(a + b);
                return;
        }
    }
}
```

Key insights:
- Local variables become fields in the state machine struct
- Each `await` is a state transition point
- If the awaited task is completed synchronously, the method continues without yielding
- The struct may be boxed to the heap if it needs to yield (async path)

---

### D5. How would you debug a memory leak in a production .NET application?

**Answer:**
1. **Confirm the leak** — Monitor process memory via metrics (RSS, committed memory). If it grows continuously without stabilizing, it is a leak.

2. **Capture a memory dump:**
   ```bash
   dotnet-dump collect -p <PID>
   ```

3. **Analyze the dump:**
   ```bash
   dotnet-dump analyze <dump-file>
   > dumpheap -stat        # show object counts and sizes by type
   > dumpheap -type MyApp.Models.Order  # find specific types
   > gcroot <address>      # find what is keeping an object alive
   ```

4. **Common leak patterns:**
   - **Event subscriptions** — Object subscribes to a static/long-lived event, never unsubscribes
   - **Static collections** — `static List<T>` or `static Dictionary<K,V>` growing unbounded
   - **Closure captures** — Lambda/delegate capturing `this` in a long-lived callback
   - **IDisposable not disposed** — HttpClient, streams, DB connections
   - **ConcurrentDictionary GetOrAdd** with class factory — creates objects even on cache hit

5. **Prevention:**
   - Use `WeakReference` for caches that should not prevent GC
   - Implement `IDisposable` and use `using` statements
   - Avoid static mutable collections
   - Use `IMemoryCache` with eviction policies instead of manual caches

---

### D6. Compare EF Core's approach to Unit of Work with implementing it yourself using Dapper.

**Answer:**
**EF Core (implicit Unit of Work):**
- `DbContext` IS the Unit of Work
- `SaveChanges()` commits all tracked changes in one transaction
- Change tracking detects what needs INSERT/UPDATE/DELETE
- Rollback is implicit — if `SaveChanges()` is not called, nothing is committed

**Dapper (explicit Unit of Work):**
```csharp
public class UnitOfWork : IUnitOfWork, IDisposable
{
    private IDbConnection _connection;
    private IDbTransaction _transaction;

    public IOrderRepository Orders { get; }
    public ICustomerRepository Customers { get; }

    public UnitOfWork(string connectionString)
    {
        _connection = new NpgsqlConnection(connectionString);
        _connection.Open();
        _transaction = _connection.BeginTransaction();
        Orders = new OrderRepository(_connection, _transaction);
        Customers = new CustomerRepository(_connection, _transaction);
    }

    public void Commit() => _transaction.Commit();
    public void Rollback() => _transaction.Rollback();
    public void Dispose() { _transaction?.Dispose(); _connection?.Dispose(); }
}
```

**Trade-offs:**
- EF Core: automatic but opaque — hard to see exactly what SQL runs
- Dapper: explicit but verbose — full control over every SQL statement
- EF Core handles optimistic concurrency automatically; with Dapper you must implement it manually
- Dapper is faster for simple operations; EF Core is faster for developer productivity

---

### D7. How does `System.Text.Json` serialization work internally, and what is the performance difference between reflection and source generation?

**Answer:**
**Reflection mode (default):**
1. First call: uses reflection to inspect all properties (`PropertyInfo`)
2. Builds a metadata cache mapping property names → accessors
3. Creates `JsonPropertyInfo` for each property
4. On serialization, iterates properties, calls getters, writes JSON tokens
5. Cost: ~100-200μs for first call, ~10-50μs subsequent (cached metadata)

**Source generator mode:**
```csharp
[JsonSerializable(typeof(Order))]
public partial class AppJsonContext : JsonSerializerContext { }

var json = JsonSerializer.Serialize(order, AppJsonContext.Default.Order);
```

1. At compile time, source generator inspects the types
2. Generates `JsonTypeInfo<T>` with baked-in property access code
3. No reflection at runtime — direct property access
4. No metadata cache warmup needed
5. Cost: ~5-15μs, zero allocations for serialization

**Benchmark:**
```
Serialize 1000 Orders:
  Reflection:       ~2.5ms, ~50 allocations
  Source Generator:  ~0.8ms, ~5 allocations
```

Source generators also enable **trimming** — unused reflection code can be removed, reducing binary size.

---

### D8. Design a robust exception handling strategy for a production ASP.NET Core application.

**Answer:**
**Layer 1: Global exception middleware (catch-all)**

```csharp
app.UseExceptionHandler();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
```

Maps exception types to HTTP responses:
- `ValidationException` → 400
- `NotFoundException` → 404
- `UnauthorizedException` → 403
- `ConflictException` → 409
- Everything else → 500

**Layer 2: Domain exceptions (typed)**

```csharp
public abstract class DomainException : Exception
{
    public abstract int StatusCode { get; }
}

public class OrderNotFoundException : DomainException
{
    public override int StatusCode => 404;
}
```

**Layer 3: Result pattern (no exception for expected failures)**

```csharp
public class Result<T>
{
    public T? Value { get; }
    public string? Error { get; }
    public bool IsSuccess => Error is null;
}
```

Use exceptions for UNEXPECTED failures (database down, network timeout).
Use Result for EXPECTED failures (validation, not found, business rule violation).

**Layer 4: ProblemDetails (RFC 7807)**

Always return `ProblemDetails` for HTTP errors — standardized error format.

---

### D9. How would you implement a rate limiter for a high-traffic .NET application?

**Answer:**
**Built-in (.NET 7+):**

```csharp
builder.Services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter("api", opts =>
    {
        opts.PermitLimit = 100;
        opts.Window = TimeSpan.FromMinutes(1);
        opts.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        opts.QueueLimit = 10;
    });

    options.AddSlidingWindowLimiter("premium", opts =>
    {
        opts.PermitLimit = 1000;
        opts.Window = TimeSpan.FromMinutes(1);
        opts.SegmentsPerWindow = 6;
    });

    options.AddTokenBucketLimiter("burst", opts =>
    {
        opts.TokenLimit = 50;
        opts.ReplenishmentPeriod = TimeSpan.FromSeconds(10);
        opts.TokensPerPeriod = 10;
    });

    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
});
```

**Algorithms:**
- **Fixed window** — Simple counter per time window. Problem: burst at window boundary
- **Sliding window** — Smooths out the boundary problem with overlapping segments
- **Token bucket** — Allows bursts up to bucket size, then rate-limited
- **Concurrency** — Limits concurrent requests, not rate

**Distributed rate limiting** — For multi-instance deployments, use Redis-based implementation (store counters in Redis with atomic operations).

---

### D10. Explain the internal architecture of the .NET ThreadPool and how it adapts to load.

**Answer:**
The ThreadPool has two pools: **worker threads** and **I/O completion threads**.

**Worker thread management:**
1. **Hill climbing algorithm** — Dynamically adjusts thread count to maximize throughput
2. Initial threads = `Environment.ProcessorCount`
3. If all threads are busy, wait ~500ms, then inject ONE new thread
4. Measure throughput — if it improves, inject more; if it decreases, retire threads
5. This slow injection is INTENTIONAL — prevents over-subscription

**Work stealing:**
Each thread has a local queue. When a thread's queue is empty, it steals from other threads' queues. This provides load balancing without central locking.

**Global vs local queue:**
- `Task.Run()` → global queue (any thread picks it up)
- `await` continuation → local queue of the current thread (fast, no contention)

**I/O completion threads:**
Used for async I/O callbacks (file I/O, network I/O). These are separate from worker threads and managed by the OS.

---

### D11. How do you ensure zero-downtime deployments for a .NET application?

**Answer:**
1. **Graceful shutdown** — Handle `SIGTERM`, stop accepting new requests, wait for in-flight requests to complete

```csharp
builder.Services.Configure<HostOptions>(opts =>
{
    opts.ShutdownTimeout = TimeSpan.FromSeconds(30);
});
```

2. **Health checks** — Liveness and readiness probes for Kubernetes

```csharp
builder.Services.AddHealthChecks()
    .AddNpgSql(connectionString)
    .AddRedis(redisConnection);
```

3. **Database migrations** — Backward-compatible migrations (add columns nullable first, deploy new code, then make non-nullable)

4. **Rolling deployment** — Deploy new instances, route traffic gradually, remove old instances

5. **Feature flags** — Deploy code behind flags, enable in production when ready

---

### D12. How does the `IHttpClientFactory` work and why should you use it?

**Answer:**
**Problem without factory:**
```csharp
// Each HttpClient creates its own connection pool
// Disposing HttpClient closes connections, but DNS changes are not picked up
// NOT disposing causes socket exhaustion
using var client = new HttpClient();  // BAD in a loop
```

**IHttpClientFactory solves:**
1. **Handler pooling** — Reuses `HttpMessageHandler` instances (connection pools)
2. **Handler rotation** — Rotates handlers every 2 minutes by default → picks up DNS changes
3. **DI integration** — Named/typed clients with configured policies

```csharp
builder.Services.AddHttpClient("github", client =>
{
    client.BaseAddress = new Uri("https://api.github.com");
    client.DefaultRequestHeaders.Add("Accept", "application/json");
})
.AddTransientHttpErrorPolicy(p => p.WaitAndRetryAsync(3, i => TimeSpan.FromSeconds(i)));
```

**Typed client pattern:**
```csharp
public class GitHubClient(HttpClient httpClient)
{
    public async Task<Repository[]> GetReposAsync(string user)
        => await httpClient.GetFromJsonAsync<Repository[]>($"/users/{user}/repos");
}

builder.Services.AddHttpClient<GitHubClient>();
```

---

### D13. Compare `lock`, `SemaphoreSlim`, and `Interlocked` — internals and when each is appropriate.

**Answer:**
**`lock` (Monitor):**
- CLR thin lock → fat lock upgrade if contended
- Thin lock: single atomic compare-and-swap (CAS) on object header
- If contended: upgrades to OS kernel event (expensive)
- Re-entrant (same thread can enter multiple times)
- ~20ns uncontended, ~1-10μs contended

**`SemaphoreSlim`:**
- Managed implementation (no kernel transition for uncontended)
- Supports async (`WaitAsync`)
- Supports counting (allow N concurrent)
- ~50ns uncontended
- NOT re-entrant

**`Interlocked`:**
- Single CPU instruction (LOCK CMPXCHG, LOCK XADD)
- ~5ns per operation
- No blocking — always completes immediately
- Only works for single-variable atomic operations

**Decision:** Interlocked for counters/flags → SemaphoreSlim for async code → lock for simple sync code.

---

### D14. What is the difference between `ValueTask<T>` and `Task<T>`, and when does it matter?

**Answer:**
`Task<T>` always allocates an object on the heap (even if the result is available synchronously).

`ValueTask<T>` is a struct that avoids allocation when the result is available synchronously:

```csharp
// If cache hit: returns ValueTask wrapping the cached value (NO allocation)
// If cache miss: returns ValueTask wrapping a Task (one allocation)
public ValueTask<Customer> GetCustomerAsync(int id)
{
    if (_cache.TryGetValue(id, out var customer))
        return new ValueTask<Customer>(customer);   // zero allocation

    return new ValueTask<Customer>(LoadFromDatabaseAsync(id));  // wraps Task
}
```

**When to use:**
- Methods that FREQUENTLY return synchronously (cache hits, buffered reads)
- Hot paths where allocation matters
- Interface methods where implementations may or may not be async

**Rules:**
- A `ValueTask` can only be awaited ONCE
- Cannot call `.Result` or `.GetAwaiter().GetResult()` until it is completed
- Cannot await it multiple times or cache it

---

### D15. Walk me through how you would optimize a .NET application that needs to handle 100,000 requests per second.

**Answer:**
**Infrastructure:**
1. Horizontal scaling behind a load balancer (Kubernetes HPA)
2. Connection pooling (ADO.NET, Redis, HTTP)
3. Server GC enabled, adjust heap sizes

**Application layer:**
1. End-to-end async I/O — zero blocking calls
2. `ObjectPool<T>` for expensive-to-create objects
3. `ArrayPool<T>` for buffer management (avoid LOH)
4. Source-generated JSON serialization
5. `Span<T>` / `Memory<T>` for string processing
6. Compiled EF Core queries or Dapper for data access
7. `FrozenDictionary` for static lookup tables
8. `LoggerMessage` source generator for logging
9. Response compression and output caching

**Data layer:**
1. Read replicas for query distribution
2. Multi-tier caching (L1 in-memory, L2 Redis)
3. Projections instead of full entity loading
4. Batch operations (`ExecuteUpdate`/`ExecuteDelete`)
5. Database connection pool sizing (min = number of concurrent queries)

**Monitoring:**
1. Track p99 latency, not just average
2. ThreadPool metrics (available threads, queue length)
3. GC metrics (Gen 0/1/2 collection counts, pause durations)
4. Cache hit ratios

**Profiling tools:** BenchmarkDotNet (micro), dotTrace/dotMemory (macro), `dotnet-counters` (production).

---

*End of .NET Core Fundamentals Interview Guide — 8 parts complete.*
