# Section 2: .NET Core Runtime & Architecture

> **Part 3 of 8** — .NET Core Fundamentals Interview Guide
> For Senior .NET Developers preparing for top-tier product company interviews

---

## BASIC

---

### Q1. What is the CLR and how does .NET Core's runtime differ from .NET Framework?

The **CLR (Common Language Runtime)** is the execution engine that runs .NET applications. In .NET Core / .NET 5+, it is called **CoreCLR**.

**What the CLR does:**

1. **JIT Compilation** — Converts IL (Intermediate Language) to native machine code at runtime
2. **Garbage Collection** — Automatically manages memory
3. **Type Safety** — Enforces type system at runtime
4. **Exception Handling** — Provides structured exception model
5. **Thread Management** — Manages the ThreadPool
6. **Security** — Code access security and assembly verification

**CoreCLR vs Full CLR (.NET Framework):**

| Aspect | .NET Framework CLR | CoreCLR (.NET 5+) |
|--------|-------------------|-------------------|
| Platform | Windows only | Cross-platform (Windows, Linux, macOS) |
| Deployment | Machine-wide, GAC | App-local, self-contained |
| Side-by-side | Difficult | Easy — each app can use different .NET version |
| Open source | No | Yes (MIT license) |
| Performance | Good | Significantly better (Kestrel, Span, etc.) |
| App Domain | Supported | Removed |

**How .NET code executes:**

```
C# Source → Compiler (Roslyn) → IL + Metadata (in .dll) → JIT → Native Code → CPU
```

The JIT does NOT compile the entire assembly at startup. It compiles methods on first call (hence "Just-In-Time"). Subsequent calls to the same method use the cached native code.

**Follow-up:** *"What is ReadyToRun (R2R) and AOT?"*

- **ReadyToRun** — Pre-compiles IL to native code at publish time. Reduces startup time but the resulting binary is larger.
- **NativeAOT (.NET 7+)** — Full ahead-of-time compilation. No JIT at runtime. Fastest startup, smallest memory footprint. Trade-off: no reflection, limited dynamic code generation.

**Common mistake:** Saying ".NET Framework and .NET Core share the same CLR." They do not. CoreCLR is a complete rewrite optimized for cross-platform and performance.

---

### Q2. Explain Kestrel web server and its architecture.

**Kestrel** is the default, cross-platform web server for ASP.NET Core. It is the fastest .NET web server — among the top in TechEmpower benchmarks.

**Architecture:**

```
Internet → Reverse Proxy (Nginx/IIS/ALB) → Kestrel → ASP.NET Core Middleware Pipeline → Your Code
```

**How Kestrel works internally:**

1. Kestrel listens on configured IP:port combinations
2. Uses **libuv** (early versions) or **managed sockets** (.NET 5+) for I/O
3. Each connection is handled by an I/O pipeline (`System.IO.Pipelines`)
4. HTTP parsing happens directly on the raw byte buffers (zero-copy when possible)
5. Kestrel sits at the bottom of the middleware pipeline

**Why a reverse proxy in front of Kestrel:**

Kestrel is optimized for APPLICATION processing, not internet-facing concerns:

| Concern | Kestrel | Reverse Proxy |
|---------|---------|---------------|
| HTTP/2, TLS termination | Supported but limited config | Full control |
| Rate limiting | No | Yes |
| Static file serving | Possible but inefficient | Optimized |
| Load balancing | No | Yes |
| DDoS protection | No | Yes |
| URL rewriting | Limited | Full |

**Performance characteristics:**

- Kestrel can handle millions of requests per second in raw throughput benchmarks
- Uses `System.IO.Pipelines` to avoid buffer copies
- Connection pooling and HTTP keep-alive managed automatically
- HTTP/2 and HTTP/3 supported natively

**Common mistake:** Exposing Kestrel directly to the internet in production. Always put a reverse proxy in front for security and operational features.

---

### Q3. Explain the middleware pipeline in ASP.NET Core.

The middleware pipeline is a chain of components that process HTTP requests and responses. Each middleware component can:
1. Process the request
2. Call the next middleware (`next()`)
3. Process the response (after `next()` returns)

**Execution flow:**

```
Request →  Middleware 1 (before next)
              → Middleware 2 (before next)
                  → Middleware 3 (before next)
                      → Endpoint (controller action)
                  ← Middleware 3 (after next)
              ← Middleware 2 (after next)
           ← Middleware 1 (after next)
← Response
```

**This is the Russian Doll model** — each middleware wraps the next.

```csharp
app.Use(async (context, next) =>
{
    // BEFORE: runs on request path
    var stopwatch = Stopwatch.StartNew();

    await next();  // calls the next middleware

    // AFTER: runs on response path
    stopwatch.Stop();
    context.Response.Headers.Add("X-Processing-Time", stopwatch.ElapsedMilliseconds.ToString());
});
```

**Order matters critically:**

```csharp
// CORRECT order
app.UseExceptionHandler();     // 1st — catches all unhandled exceptions
app.UseHsts();                 // 2nd — security headers
app.UseHttpsRedirection();     // 3rd — redirect HTTP → HTTPS
app.UseStaticFiles();          // 4th — serve static files BEFORE auth
app.UseRouting();              // 5th — match routes
app.UseCors();                 // 6th — CORS (after routing, before auth)
app.UseAuthentication();       // 7th — who are you?
app.UseAuthorization();        // 8th — are you allowed?
app.MapControllers();          // 9th — endpoint execution
```

**Terminal middleware** — Does NOT call `next()`. Short-circuits the pipeline:

```csharp
app.Run(async context =>
{
    await context.Response.WriteAsync("Hello World");
    // no next() — pipeline stops here
});
```

**Common mistake:** Putting `UseAuthentication()` after `MapControllers()`. The auth middleware never runs — the endpoint executes before authentication checks.

---

### Q4. What is the hosting model in ASP.NET Core?

ASP.NET Core uses a **host** that manages app startup, dependency injection, logging, and configuration.

**Minimal Hosting (.NET 6+):**

```csharp
var builder = WebApplication.CreateBuilder(args);

// Configure services (DI container)
builder.Services.AddControllers();
builder.Services.AddScoped<IOrderService, OrderService>();

var app = builder.Build();

// Configure middleware pipeline
app.UseAuthorization();
app.MapControllers();

app.Run();
```

**What `WebApplication.CreateBuilder` does internally:**

1. Creates `IHostBuilder` with default configuration
2. Configures **Kestrel** as the web server
3. Sets up **configuration** from `appsettings.json`, environment variables, command line args
4. Configures **logging** (Console, Debug, EventSource)
5. Sets up **DI container** with framework services
6. Detects **environment** (Development, Staging, Production)

**Host lifetime:**

```
CreateBuilder() → ConfigureServices → Build() → RunAsync()
                                                    ↓
                                         Host starts:
                                         - Starts DI container
                                         - Runs IHostedService.StartAsync() for all hosted services
                                         - Starts Kestrel (begins accepting connections)
                                         - Blocks until shutdown signal (Ctrl+C, SIGTERM)
                                         
                                         On shutdown:
                                         - Stops accepting new connections
                                         - Waits for in-flight requests (graceful shutdown)
                                         - Calls IHostedService.StopAsync()
                                         - Disposes DI container
```

**Follow-up:** *"What is the difference between Generic Host and Web Host?"*

`WebHost` was ASP.NET Core 1.x-2.x. `GenericHost` (since 3.0) supports ANY application type (workers, console apps, web apps). `WebApplication` (since .NET 6) is built on `GenericHost` with a simplified API. Always use `WebApplication.CreateBuilder()` for new projects.

---

### Q5. How does the Configuration system work?

ASP.NET Core's configuration system merges settings from MULTIPLE sources in order. Later sources OVERRIDE earlier ones.

**Default source order (last wins):**

```
1. appsettings.json                     (lowest priority)
2. appsettings.{Environment}.json       (overrides base)
3. User secrets (Development only)       (overrides appsettings)
4. Environment variables                 (overrides secrets)
5. Command-line arguments               (highest priority)
```

```csharp
// appsettings.json
{
    "Database": {
        "ConnectionString": "Server=localhost;...",
        "MaxRetryCount": 3
    },
    "Logging": {
        "LogLevel": {
            "Default": "Information"
        }
    }
}
```

**Accessing configuration:**

```csharp
// Direct access (avoid in production code)
string conn = configuration["Database:ConnectionString"];

// Options pattern (preferred)
builder.Services.Configure<DatabaseOptions>(
    builder.Configuration.GetSection("Database"));

public class OrderService
{
    private readonly DatabaseOptions _options;
    
    public OrderService(IOptions<DatabaseOptions> options)
    {
        _options = options.Value;
    }
}
```

**`IOptions` vs `IOptionsSnapshot` vs `IOptionsMonitor`:**

| Type | Lifetime | Reloads on change? | Use case |
|------|----------|-------------------|----------|
| `IOptions<T>` | Singleton | No | Static config, never changes |
| `IOptionsSnapshot<T>` | Scoped | Yes (per request) | Per-request config reload |
| `IOptionsMonitor<T>` | Singleton | Yes (via callback) | Singleton services needing live updates |

**Common mistake:** Using `IOptions<T>` when config changes at runtime (e.g., feature flags in appsettings). Changes are never picked up. Use `IOptionsMonitor<T>` for singleton services that need to react to config file changes.

---

### Q6. How does environment handling work?

The environment is set via the `ASPNETCORE_ENVIRONMENT` environment variable (or `DOTNET_ENVIRONMENT` for non-web apps).

**Standard environments:** `Development`, `Staging`, `Production`

```csharp
// Check environment
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/error");
    app.UseHsts();
}
```

**What changes per environment:**

| Feature | Development | Production |
|---------|------------|------------|
| Detailed exceptions | Yes (Developer Exception Page) | No (generic error page) |
| User secrets | Enabled | Disabled |
| Config file | `appsettings.Development.json` | `appsettings.Production.json` |
| Logging level | Debug/Trace | Warning/Error |
| HTTPS enforcement | Optional | Required |

**Common mistake:** Not setting `ASPNETCORE_ENVIRONMENT` in production deployments. It defaults to `Production`, which is correct, but explicit is better for clarity and debugging.

---

## INTERMEDIATE

---

### Q7. Explain the Dependency Injection container in ASP.NET Core.

ASP.NET Core has a **built-in DI container** — no third-party library needed. Services are registered in `IServiceCollection` and resolved from `IServiceProvider`.

**Three lifetimes:**

```csharp
builder.Services.AddSingleton<ICacheService, RedisCacheService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddTransient<IEmailService, SmtpEmailService>();
```

| Lifetime | Instance creation | Disposed when |
|----------|------------------|---------------|
| **Singleton** | Once for the app lifetime | App shuts down |
| **Scoped** | Once per HTTP request (scope) | Request ends |
| **Transient** | Every time it is requested | When the scope is disposed |

**The Captive Dependency problem (most commonly asked):**

If a Singleton depends on a Scoped service, the scoped service becomes a de facto singleton (captured by the singleton). This is a bug:

```csharp
// WRONG — DbContext is scoped, but CacheService is singleton
// The same DbContext instance is used for ALL requests
builder.Services.AddSingleton<ICacheService, CacheService>();
builder.Services.AddScoped<AppDbContext>();

public class CacheService : ICacheService
{
    private readonly AppDbContext _db;  // captured! same instance forever
    public CacheService(AppDbContext db) => _db = db;
}
```

**Detection:** Enable `ValidateScopes` and `ValidateOnBuild` (enabled by default in Development):

```csharp
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateScopes = true;    // detects captive dependencies
    options.ValidateOnBuild = true;   // validates all registrations at startup
});
```

**Constructor injection flow:**

```
Request arrives
  → DI container creates scope
    → Controller needs IOrderService
      → IOrderService needs IRepository<Order> and ILogger<OrderService>
        → IRepository needs AppDbContext
          → AppDbContext needs DbContextOptions
            → Container resolves entire dependency graph
```

**Common mistake:** Resolving services via `IServiceProvider.GetService<T>()` manually (Service Locator anti-pattern). Always use constructor injection. Manual resolution hides dependencies and breaks testability.

---

### Q8. What is the difference between `AddSingleton`, `AddScoped`, and `AddTransient`?

This is the most frequently asked DI question. Beyond definitions (covered above), interviewers want to know WHEN to use each:

**Singleton — use for:**
- Thread-safe, stateless services
- Caches (in-memory cache, connection pool)
- `HttpClient` wrappers (via `IHttpClientFactory`)
- Configuration services
- Background task coordinators

**Scoped — use for:**
- Database contexts (`DbContext`) — one per request
- Unit of Work pattern
- Services that hold per-request state (current user, tenant)
- Repository classes

**Transient — use for:**
- Lightweight, stateless services
- Services with no shared state
- When you explicitly want a new instance each time
- Often used for services that hold no disposable resources

**Real decision tree:**

```
Does it hold state across requests?
  → Yes: Does the state need to be shared across ALL requests?
      → Yes → Singleton (must be thread-safe!)
      → No  → Scoped (per-request state)
  → No: Is it expensive to create?
      → Yes → Singleton
      → No  → Transient or Scoped (either works)
```

**DbContext must be Scoped because:**
1. It holds a database connection (expensive to create per operation)
2. It tracks entity changes per "unit of work" (request)
3. It is NOT thread-safe (cannot be singleton)
4. Transient would create multiple contexts per request, breaking the unit of work pattern

**Common mistake:** Making everything Singleton for performance. Singletons must be thread-safe, which adds complexity. Most services should be Scoped.

---

### Q9. How does garbage collection work in .NET?

The .NET GC is a **generational, mark-and-sweep** garbage collector:

**Generations:**

| Generation | Contains | Collected when |
|-----------|----------|----------------|
| Gen 0 | Newly allocated objects | Frequently (~every few ms) |
| Gen 1 | Survived one Gen 0 collection | When Gen 0 is insufficient |
| Gen 2 | Long-lived objects | Infrequently (~seconds to minutes) |
| LOH (Large Object Heap) | Objects > 85KB | With Gen 2 collections |

**How collection works:**

```
1. TRIGGER: Gen 0 budget exhausted (or GC.Collect called)
2. SUSPEND: All managed threads are paused (Stop-the-World)
3. MARK: Starting from GC roots (stack variables, static fields, GC handles),
         walk all reachable objects. Anything not reachable is garbage.
4. SWEEP: Reclaim memory from unmarked objects
5. COMPACT: Move surviving objects together to eliminate fragmentation
6. RESUME: Threads resume execution
```

**GC Roots — what keeps objects alive:**
- Local variables on the stack
- Static fields
- GC handles (pinned objects)
- Finalization queue entries
- Thread stacks

**Generational hypothesis:** Most objects die young. Gen 0 collections are fast because they only examine young objects. Long-lived objects are promoted to Gen 1, then Gen 2, and examined less frequently.

**Follow-up:** *"What is the difference between Workstation and Server GC?"*

| Aspect | Workstation GC | Server GC |
|--------|---------------|-----------|
| Threads | One GC thread | One GC thread per CPU core |
| Heap | Single heap | One heap per core |
| Throughput | Lower | Higher |
| Latency | Lower pause times | Higher pause times |
| Use case | Desktop apps | ASP.NET Core, services |

ASP.NET Core defaults to Server GC. Configure in `.csproj`:

```xml
<ServerGarbageCollection>true</ServerGarbageCollection>
```

---

### Q10. What is the LOH (Large Object Heap) and why does it matter?

Objects **larger than 85,000 bytes** (~85KB) are allocated on the Large Object Heap instead of the normal generational heap.

**LOH characteristics:**

1. **Not compacted by default** — Moving large objects is expensive (memcpy). This leads to memory fragmentation.
2. **Collected with Gen 2** — LOH collections are infrequent and expensive (full GC)
3. **No generational optimization** — All LOH objects are always examined during collection

**Why LOH fragmentation matters:**

```
LOH Memory:  [Object A][  Free  ][Object B][  Free  ][Object C]
                        ↑ 60KB gap          ↑ 40KB gap

New allocation of 70KB?
→ Cannot fit in either gap
→ Must extend the heap
→ "Memory leak" even though there IS free space
```

**Common LOH triggers:**
- Large arrays: `new byte[100_000]` → LOH
- Large strings (> ~42,500 characters)
- Large `List<T>` internal arrays when they resize
- Serialization buffers

**Mitigation strategies:**

1. **ArrayPool<T>** — Rent and return large arrays instead of allocating:

```csharp
var buffer = ArrayPool<byte>.Shared.Rent(100_000);
try
{
    // use buffer
}
finally
{
    ArrayPool<byte>.Shared.Return(buffer);  // returned, not GC'd
}
```

2. **LOH compaction** (use sparingly):

```csharp
GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
GC.Collect();
```

3. **RecyclableMemoryStream** (Microsoft.IO) — pooled MemoryStream for serialization

**Common mistake:** Not realizing that string concatenation in loops can create LOH strings, or that `MemoryStream.ToArray()` creates an LOH copy of the buffer.

---

### Q11. Explain the ThreadPool in .NET.

The ThreadPool is a **managed pool of worker threads** that the CLR uses to execute asynchronous work, timer callbacks, and queued work items.

**How it works:**

```
Task.Run(work)  →  Queued to ThreadPool  →  Available thread picks it up
await async     →  Continuation queued   →  Available thread picks it up
Timer elapsed   →  Callback queued       →  Available thread picks it up
```

**Key behaviors:**

- **Minimum threads** = `Environment.ProcessorCount` (can be configured)
- **Thread injection** — If all threads are busy, the pool slowly injects new threads (1 per ~500ms). This is INTENTIONALLY slow to prevent over-subscription.
- **Thread retirement** — If threads are idle for too long, they are removed from the pool
- **Maximum threads** — Default is very high (thousands), but creating too many causes overhead

**Why ThreadPool starvation matters in ASP.NET Core:**

ASP.NET Core processes requests on ThreadPool threads. If your code blocks threads (synchronous I/O, `Task.Wait()`, `Task.Result`), the pool cannot serve new requests. Because thread injection is slow (500ms per new thread), the server appears to "hang" under load.

```csharp
// CATASTROPHIC in ASP.NET Core — blocks a ThreadPool thread
public ActionResult GetData()
{
    var result = _httpClient.GetStringAsync(url).Result;  // BLOCKS!
    return Ok(result);
}

// CORRECT — releases the thread during the await
public async Task<ActionResult> GetData()
{
    var result = await _httpClient.GetStringAsync(url);
    return Ok(result);
}
```

**Monitoring ThreadPool:**

```csharp
ThreadPool.GetAvailableThreads(out int workerThreads, out int ioThreads);
ThreadPool.GetMinThreads(out int minWorker, out int minIO);
ThreadPool.GetMaxThreads(out int maxWorker, out int maxIO);
```

**Common mistake:** Increasing `ThreadPool.SetMinThreads()` to mask starvation instead of fixing the blocking code.

---

### Q12. What is `Task` vs `Thread`?

**`Thread`** — An OS-level construct. Each thread has its own stack (~1MB), is scheduled by the OS, and context switching between threads is expensive.

**`Task`** — A lightweight abstraction representing a unit of work. Tasks are scheduled on the ThreadPool (which REUSES threads). No new thread is created per Task.

| Aspect | Thread | Task |
|--------|--------|------|
| OS resource | 1:1 (one OS thread per Thread) | Many tasks share fewer threads |
| Stack memory | ~1MB each | Shared via ThreadPool |
| Creation cost | Expensive | Cheap (object allocation) |
| Supports async? | No | Yes |
| Return value | No | Yes (`Task<T>`) |
| Exception handling | Crashes thread or swallowed | Captured in Task, rethrown on await |
| Cancellation | `Thread.Abort()` (dangerous) | `CancellationToken` (cooperative) |

```csharp
// Thread — OS thread, expensive, low-level
var thread = new Thread(() => DoWork());
thread.Start();

// Task — scheduled on ThreadPool, lightweight, async-compatible
var task = Task.Run(() => DoWork());
await task;
```

**When to use Thread directly:**

Almost never. The only cases:
- Dedicated long-running thread with `IsBackground = false` (keeps process alive)
- Thread with specific priority or apartment state (COM interop)
- `Task.Factory.StartNew(..., TaskCreationOptions.LongRunning)` creates a dedicated thread behind the scenes

**Common mistake:** Creating new `Thread` objects for parallel work. Use `Task.Run()` or `Parallel.ForEachAsync()` — they reuse ThreadPool threads efficiently.

---

## ADVANCED

---

### Q13. Explain `System.IO.Pipelines` and why they are used.

`System.IO.Pipelines` is a high-performance I/O library used internally by Kestrel. It solves the problems of traditional stream-based I/O:

**Problems with `Stream`:**
- `Stream.Read()` requires YOU to manage the buffer
- If you allocate a 4KB buffer but the data is 3KB, you waste memory
- If the data is 5KB, you need to read twice and stitch the buffers together
- Parsing protocols (HTTP headers) across buffer boundaries is complex and error-prone

**Pipelines solution:**

```
Writer → Pipe → Reader

Writer writes data into the pipe (from network socket)
Reader reads data from the pipe (your parsing code)
The Pipe manages the buffer automatically
```

**Key concepts:**

- **`PipeWriter`** — Writes data into the pipe. Gets a buffer from the pipe (no manual allocation), writes into it, calls `Advance()` and `FlushAsync()`.
- **`PipeReader`** — Reads data from the pipe. Gets a `ReadResult` containing a `ReadOnlySequence<byte>`. Examines the data, parses complete messages, and calls `AdvanceTo()` to tell the pipe how much was consumed.

**Why Kestrel is so fast:**

Kestrel uses Pipelines to read HTTP data from the socket:
1. Socket data arrives → written to PipeWriter
2. HTTP parser reads from PipeReader
3. Parser examines headers without copying buffers
4. `ReadOnlySequence<byte>` can span multiple buffer segments — no stitching needed
5. Zero-copy parsing in most cases

**When you use Pipelines directly:**

- Custom TCP/UDP protocol servers
- High-performance file processing
- Network proxies
- Any scenario where `Stream` buffer management is a bottleneck

**Common mistake:** Using Pipelines for simple scenarios. For reading a config file or an HTTP response body, `Stream` is perfectly fine. Pipelines shine at high-throughput, continuous data processing.

---

### Q14. Explain Tiered Compilation and its impact.

**Tiered Compilation** (enabled by default since .NET Core 3.0) uses multiple JIT compilation levels for optimal balance between startup speed and steady-state performance:

**Tier 0 (Quick JIT):**
- Fast compilation, minimal optimizations
- Generates code quickly at startup
- Method runs immediately with "good enough" code

**Tier 1 (Optimized JIT):**
- Full optimizations (inlining, loop unrolling, dead code elimination, etc.)
- Triggered after a method is called ~30 times
- Recompiles the method with high-quality native code
- Transparent — the runtime swaps in the optimized code

**Flow:**

```
First call → Tier 0 (fast compile, ok perf)
   ... called 30 times ...
Recompiled → Tier 1 (slow compile, best perf)
```

**Why this matters:**

- **Startup** — App starts faster because JIT does not spend time on heavy optimizations
- **Steady state** — Hot methods get fully optimized code
- **Cold methods** — Methods called only during initialization stay at Tier 0 (saves compilation time)

**Dynamic PGO (.NET 7+):**

Dynamic Profile-Guided Optimization uses runtime profiling data from Tier 0 execution to guide Tier 1 optimizations:

```xml
<!-- Enable in .csproj -->
<TieredPGO>true</TieredPGO>
```

- Runtime profiles which branches are taken, which types are used in polymorphic calls
- Tier 1 compilation uses this data to devirtualize calls, optimize hot paths
- Can achieve 10-20% throughput improvement for some workloads

---

### Q15. What is `IHostedService` and how do background services work?

`IHostedService` defines a service that is managed by the application host — it starts when the app starts and stops when the app stops.

```csharp
public interface IHostedService
{
    Task StartAsync(CancellationToken cancellationToken);
    Task StopAsync(CancellationToken cancellationToken);
}
```

**`BackgroundService`** — Base class for long-running background tasks (extends `IHostedService`):

```csharp
public class OrderProcessingWorker : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var orders = await _queue.DequeueAsync(stoppingToken);
            await ProcessOrdersAsync(orders);
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }
}

// Registration
builder.Services.AddHostedService<OrderProcessingWorker>();
```

**Lifecycle:**

```
App starts → all IHostedService.StartAsync() called (in registration order)
App runs   → BackgroundService.ExecuteAsync() runs concurrently
Shutdown   → StopAsync() called (reverse registration order)
           → CancellationToken is triggered
           → Graceful shutdown timeout (default 30s)
```

**Critical pitfall — StartAsync blocks app startup:**

```csharp
// WRONG — blocks ALL other hosted services and request processing
public override async Task StartAsync(CancellationToken ct)
{
    await LoadEntireCacheFromDatabaseAsync();  // takes 30 seconds!
}

// CORRECT — start the work and return immediately
protected override async Task ExecuteAsync(CancellationToken ct)
{
    await LoadEntireCacheFromDatabaseAsync();  // runs in background
    // app starts serving requests while this runs
}
```

**Scoped services in hosted services:**

Hosted services are Singletons. You cannot inject Scoped services. Use `IServiceScopeFactory`:

```csharp
public class Worker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    }
}
```

**Common mistake:** Not handling exceptions in `ExecuteAsync`. An unhandled exception silently stops the background service (the host does not crash). In .NET 6+, set `HostOptions.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.StopHost` to crash on failure.

---

### Q16. Explain the `IServiceProvider` resolution process.

When you request a service from the DI container, here is what happens internally:

```
Request IOrderService
  → Container looks up registration
  → Finds: IOrderService → OrderService (Scoped)
  → Examines OrderService constructor:
      OrderService(IRepository<Order> repo, ILogger<OrderService> logger)
  → Recursively resolves:
      IRepository<Order> → SqlRepository<Order> (Scoped)
        → SqlRepository(AppDbContext ctx)
          → AppDbContext → resolve (Scoped)
      ILogger<OrderService> → Logger<OrderService> (Singleton)
  → Creates all objects, injects dependencies
  → Returns fully-constructed OrderService
```

**Multiple constructors:**

The container selects the constructor with the MOST parameters that can ALL be resolved. If ambiguous, it throws.

**Open generics:**

```csharp
builder.Services.AddScoped(typeof(IRepository<>), typeof(SqlRepository<>));

// When IRepository<Order> is requested, container creates SqlRepository<Order>
// When IRepository<Customer> is requested, creates SqlRepository<Customer>
```

**Keyed services (.NET 8):**

```csharp
builder.Services.AddKeyedSingleton<ICache>("redis", new RedisCache());
builder.Services.AddKeyedSingleton<ICache>("memory", new MemoryCache());

public class OrderService(
    [FromKeyedServices("redis")] ICache cache)  // gets RedisCache
{ }
```

**Common mistake:** Resolving services in the constructor of other services using `IServiceProvider.GetService<T>()`. This is the Service Locator anti-pattern — let the container resolve dependencies through constructor injection instead.

---

### Q17. What is the Options pattern and how does validation work?

The Options pattern binds configuration sections to strongly-typed classes:

```csharp
// 1. Define the options class
public class SmtpOptions
{
    public const string SectionName = "Smtp";
    
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
}

// 2. Register with validation
builder.Services.AddOptions<SmtpOptions>()
    .BindConfiguration(SmtpOptions.SectionName)
    .ValidateDataAnnotations()
    .ValidateOnStart();  // fail FAST at startup, not on first use

// 3. Inject and use
public class EmailService(IOptions<SmtpOptions> options)
{
    private readonly SmtpOptions _smtp = options.Value;
}
```

**Validation approaches:**

```csharp
// Data annotations
public class SmtpOptions
{
    [Required]
    public string Host { get; set; }
    
    [Range(1, 65535)]
    public int Port { get; set; }
}

// Fluent validation
builder.Services.AddOptions<SmtpOptions>()
    .BindConfiguration("Smtp")
    .Validate(opts =>
    {
        if (string.IsNullOrEmpty(opts.Host)) return false;
        if (opts.Port <= 0) return false;
        return true;
    }, "SMTP configuration is invalid");
```

**`ValidateOnStart()` is critical:**

Without it, invalid configuration is only discovered when `IOptions<T>.Value` is first accessed — potentially minutes after startup, during production traffic. `ValidateOnStart()` validates during application startup, failing immediately with a clear error.

**Named options** — for multiple configurations of the same type:

```csharp
builder.Services.Configure<DatabaseOptions>("ReadDb", config.GetSection("ReadDatabase"));
builder.Services.Configure<DatabaseOptions>("WriteDb", config.GetSection("WriteDatabase"));

// Inject with IOptionsSnapshot or IOptionsMonitor
public class DataService(IOptionsSnapshot<DatabaseOptions> options)
{
    var readConfig = options.Get("ReadDb");
    var writeConfig = options.Get("WriteDb");
}
```

---

### Q18. How does `CancellationToken` work internally?

`CancellationToken` is .NET's pattern for **cooperative cancellation**. It consists of three parts:

**`CancellationTokenSource`** — The producer. Signals cancellation.
**`CancellationToken`** — The consumer. Checks if cancellation is requested.
**Registration callbacks** — Code that runs WHEN cancellation is triggered.

```csharp
// Controller action — framework provides the token
public async Task<ActionResult> GetOrders(CancellationToken cancellationToken)
{
    var orders = await _repository.GetOrdersAsync(cancellationToken);
    return Ok(orders);
}
```

**How it works internally:**

```
CancellationTokenSource maintains:
  - bool _cancelled (volatile)
  - List<Action> _callbacks

When Cancel() is called:
  1. Sets _cancelled = true
  2. Invokes all registered callbacks
  3. All token.IsCancellationRequested checks return true
  4. token.ThrowIfCancellationRequested() throws OperationCanceledException
```

**In ASP.NET Core:**

The framework provides a `CancellationToken` to controller actions. It is cancelled when:
- The client disconnects (closes browser, navigates away)
- The request times out
- The app is shutting down

**Why this matters:**

If a user navigates away mid-request, you are doing work for no one. With `CancellationToken`:
- Database queries are cancelled
- HTTP calls to downstream services are cancelled
- Background processing stops gracefully

**Linked tokens** — Combining multiple cancellation sources:

```csharp
var userCancellation = new CancellationTokenSource();
var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));

// Cancel if EITHER the user cancels OR the timeout expires
var linked = CancellationTokenSource.CreateLinkedTokenSource(
    userCancellation.Token, timeout.Token);

await DoWorkAsync(linked.Token);
```

**Common mistake:** Ignoring `CancellationToken` parameters. Always pass it through to async calls. Also, not disposing `CancellationTokenSource` — it holds callback registrations that cause memory leaks if not cleaned up.

---

*End of Section 2. Continue to Section 3: ASP.NET Core (Non-API Focus) → File 4.*
