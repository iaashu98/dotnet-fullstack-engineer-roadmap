# Part 9 — Production Debugging & Scenarios

> **Rapid Fire .NET Core Interview Handbook — Senior Backend Engineer (6 YOE)**
> These are the questions that separate "knows .NET" from "has shipped .NET in production."

---

## Question 62: API Suddenly Slow in Production

### 🔹 What
Your API was responding in 80ms. It's now at 800ms. No code deployment in the last 24 hours.

### 🔹 How — Diagnostic Runbook

**Step 1: Check infrastructure metrics (CloudWatch/DataDog)**
- CPU, Memory, Disk I/O on app servers.
- Database CPU, connection count, slow query log.
- Network latency between app and DB.

**Step 2: Check database**
```sql
-- Active queries taking too long
SELECT pid, now() - pg_stat_activity.query_start AS duration, query
FROM pg_stat_activity
WHERE state = 'active' AND now() - pg_stat_activity.query_start > interval '5 seconds';

-- Missing indexes — sequential scans on large tables
SELECT relname, seq_scan, seq_tup_read, idx_scan
FROM pg_stat_user_tables
WHERE seq_scan > 1000 ORDER BY seq_tup_read DESC;
```

**Step 3: Check application**
- EF Core logging — are queries taking longer? N+1?
- Memory dump — is the GC pausing frequently (Gen2 collections)?
- Thread pool — are threads starved? (`ThreadPool.GetAvailableThreads`)
- Connection pool exhaustion — all DB connections in use?

**Step 4: Common culprits**
| Symptom | Likely Cause |
|---------|-------------|
| All endpoints slow | Database or network issue |
| Specific endpoint slow | Query regression, missing index, data growth |
| Slow under load only | Thread starvation, connection pool exhaustion |
| Intermittent spikes | GC pressure, noisy neighbor in shared infra |
| Gradual degradation | Memory leak, change tracker bloat, connection leak |

### 🔹 Common Interview Traps

1. **"Just add more servers"** — Masks the problem. Diagnose first. If the DB is the bottleneck, more app servers make it worse.
2. **"It must be a code change"** — Data growth, traffic patterns, infrastructure changes, certificate expiry can all cause slowdowns without code changes.

---

## Question 63: High Memory Usage in Container

### 🔹 What
Container memory usage is 90%+ and climbing. OOM kill is imminent.

### 🔹 How — Root Causes

**1. DbContext not disposed (captive dependency)**
```csharp
// Singleton service captures Scoped DbContext
// Change tracker accumulates entities from every request — never frees memory
```

**2. Large object allocations pushing into LOH (Large Object Heap)**
```csharp
// ❌ Loading entire table into memory
var allOrders = await db.Orders.ToListAsync(); // 1M orders = 2GB in memory

// ✅ Paged or streamed
await foreach (var order in db.Orders.AsAsyncEnumerable())
{
    Process(order);
}
```

**3. HttpClient not using IHttpClientFactory**
```csharp
// ❌ new HttpClient() per request — socket exhaustion + handler leak
var client = new HttpClient();

// ✅ Factory manages handler lifetime
builder.Services.AddHttpClient<IPaymentClient, PaymentClient>();
```

**4. Caching without eviction**
```csharp
// ❌ IMemoryCache without size limit — grows forever
cache.Set(key, largeObject); // No expiration, no size limit

// ✅ Set limits
cache.Set(key, value, new MemoryCacheEntryOptions
{
    AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10),
    Size = 1 // Counted toward cache size limit
});
```

### 🔹 Diagnostic Tools
- `dotnet-dump collect` → capture heap dump
- `dotnet-gcdump collect` → GC dump (lighter)
- `dotnet-counters monitor` → real-time GC, thread pool, memory metrics
- Application Insights / DataDog APM for production monitoring

### 🔹 Common Interview Traps

1. **"Set container memory limit high"** — Symptom masking. Find the leak. High limits waste resources and delay detection.
2. **"GC handles everything"** — GC can't collect objects still referenced (cached, tracked by DbContext, in static collections).

---

## Question 64: DbContext Memory Leak

### 🔹 What
The change tracker accumulates entities without releasing them. Common in:
- Singleton DbContext (never disposed, never cleared).
- Long-lived scopes in background services.
- Bulk operations without batching.

### 🔹 How — Fix

```csharp
// Background service — create scope per batch
while (!stoppingToken.IsCancellationRequested)
{
    using var scope = _scopeFactory.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

    var batch = await db.Orders.Take(100).ToListAsync();
    foreach (var order in batch) { Process(order); }

    await db.SaveChangesAsync();
    // Scope disposes → DbContext disposes → Change tracker cleared
}

// Bulk operations — clear tracker periodically
for (int i = 0; i < 100_000; i++)
{
    db.Orders.Add(new Order { ... });

    if (i % 1000 == 0)
    {
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear(); // Free tracked entities
    }
}
```

### 🔹 Common Interview Traps

1. **"Call SaveChanges after every entity"** — 100K round trips to the DB. Batch: SaveChanges every 500-1000 entities.
2. **"AsNoTracking prevents the issue"** — Only for reads. Writes require tracking. Use `ChangeTracker.Clear()` for bulk write scenarios.

---

## Question 65: Deadlock in EF Core

### 🔹 What
Classic .NET deadlock: mixing synchronous and asynchronous code. Calling `.Result` or `.Wait()` on an async method blocks the thread.

```csharp
// ❌ DEADLOCK in older ASP.NET (with SynchronizationContext)
public IActionResult Get()
{
    var data = GetDataAsync().Result; // Blocks thread waiting for async result
    return Ok(data);
}

// ✅ ALWAYS async-all-the-way
public async Task<IActionResult> Get()
{
    var data = await GetDataAsync();
    return Ok(data);
}
```

**Database deadlocks** — Two transactions hold locks that the other needs:
```
Transaction A: UPDATE Orders SET Status = 'shipped' WHERE Id = 1  (locks row 1)
Transaction B: UPDATE Orders SET Status = 'shipped' WHERE Id = 2  (locks row 2)
Transaction A: UPDATE Inventory WHERE OrderId = 2  (needs row 2 — BLOCKED)
Transaction B: UPDATE Inventory WHERE OrderId = 1  (needs row 1 — BLOCKED)
→ DEADLOCK — database kills one transaction
```

### 🔹 How — Prevention

```csharp
// 1. Consistent lock ordering — always lock rows in the same order (by ID)
// 2. Minimize transaction scope
using var transaction = await db.Database.BeginTransactionAsync();
// Do the minimum work inside the transaction
await db.SaveChangesAsync();
await transaction.CommitAsync();

// 3. Use optimistic concurrency instead of long transactions
[Timestamp]
public byte[] RowVersion { get; set; }
```

### 🔹 Common Interview Traps

1. **"ASP.NET Core has deadlocks from .Result"** — ASP.NET Core has NO SynchronizationContext, so the traditional `.Result` deadlock is less common. But `.Result` still blocks a thread (thread starvation under load).
2. **"EF deadlocks are EF's fault"** — Usually a design issue: long transactions, inconsistent lock ordering, or missing indexes causing table scans (which take broader locks).

---

## Question 66: Thread Starvation

### 🔹 What
All ThreadPool threads are blocked (waiting for I/O synchronously). New requests queue up. The thread pool slowly creates new threads (1-2/second). Under load, request latency spikes from 100ms to 10+ seconds.

### 🔹 How — Detection

```bash
# dotnet-counters in production
dotnet-counters monitor --process-id PID --counters System.Runtime

# Watch for:
# ThreadPool Thread Count — if growing steadily, threads are being created (slow)
# ThreadPool Queue Length — if > 0, requests are waiting for threads
# ThreadPool Completed Work Items — if dropping, throughput is suffering
```

### 🔹 How — Root Causes

```csharp
// ❌ Sync over async — blocks threads
var data = httpClient.GetAsync(url).Result; // Thread blocked

// ❌ Thread.Sleep — wastes a thread
Thread.Sleep(5000); // Use await Task.Delay(5000)

// ❌ Synchronous DB calls
var user = db.Users.First(u => u.Id == id); // Use FirstAsync

// ❌ DNS resolution (sync by default)
// HttpClient DNS resolution can block threads
// Fix: Use IHttpClientFactory with SocketsHttpHandler
```

### 🔹 Common Interview Traps

1. **"Increase min threads"** — `ThreadPool.SetMinThreads(200, 200)` is a band-aid. It avoids the slow ramp-up but doesn't fix the root cause (blocking calls).
2. **"Use more async"** — Correct. The ONLY real fix is to make all I/O operations truly async.

---

## Question 67: Improving API Latency from 400ms to 120ms

### 🔹 What
Systematic approach to reducing API latency.

### 🔹 How — The Optimization Playbook

**Step 1: Measure (don't guess)**
```csharp
// Add timing middleware
app.Use(async (context, next) =>
{
    var sw = Stopwatch.StartNew();
    await next(context);
    sw.Stop();
    _logger.LogInformation("Endpoint {Path} took {Duration}ms",
        context.Request.Path, sw.ElapsedMilliseconds);
});
```

**Step 2: Profile the hottest endpoint**
- Enable EF Core query logging → find slow queries.
- Check for N+1 queries.
- Look for unnecessary `Include` calls.

**Step 3: Apply optimizations in order of impact:**

| Optimization | Impact | Effort |
|-------------|--------|--------|
| Add missing database index | 10x faster queries | Low |
| Fix N+1 with Include/Select | 5x fewer round trips | Low |
| Use `AsNoTracking()` for reads | 15-25% faster | Low |
| Add Redis caching for hot data | Eliminates DB call | Medium |
| Use `Select` projection instead of loading full entities | 50% less data | Medium |
| Use compiled queries for hot paths | 10-30% faster query compilation | Medium |
| Enable response compression | 70% smaller payloads | Low |
| Optimize serialization (source generators) | 30% faster serialization | Medium |

### 🔹 Example

```csharp
// BEFORE: 400ms
var orders = await db.Orders
    .Include(o => o.Items)
        .ThenInclude(i => i.Product)
    .Include(o => o.Customer)
    .Where(o => o.CustomerId == customerId)
    .ToListAsync(); // Full entities, tracked, no index

// AFTER: 120ms
var orders = await db.Orders
    .AsNoTracking()
    .Where(o => o.CustomerId == customerId)
    .Select(o => new OrderSummaryDto
    {
        Id = o.Id,
        Total = o.Total,
        ItemCount = o.Items.Count,
        CustomerName = o.Customer.Name
    })
    .ToListAsync(); // Projection, no tracking, indexed column
```

---

## Question 68: Handling 50K Concurrent Users

### 🔹 What
Design checklist for high-concurrency APIs.

### 🔹 How

| Layer | Strategy |
|-------|----------|
| **Load Balancer** | ALB/NLB distributing across instances |
| **App Instances** | Horizontal scaling (auto-scaling group, ECS tasks) |
| **Async I/O** | Zero synchronous blocking in request pipeline |
| **Connection Pool** | Database: `MaxPoolSize=100` per instance. Total across all instances must not exceed DB's `max_connections`. |
| **Caching** | Redis for session, hot data, rate limits |
| **Database** | Read replicas for queries, write primary for mutations |
| **CDN** | Static assets, pre-rendered pages |
| **Rate Limiting** | Protect against abuse (per-user, per-IP) |
| **Circuit Breaker** | Polly + HttpClientFactory for downstream resilience |

```csharp
// Connection pool sizing
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString, npgsql =>
    {
        npgsql.MaxBatchSize(100);
        npgsql.CommandTimeout(30);
    }));

// Polly circuit breaker for downstream APIs
builder.Services.AddHttpClient<IPaymentClient>()
    .AddPolicyHandler(Policy.Handle<HttpRequestException>()
        .CircuitBreakerAsync(5, TimeSpan.FromSeconds(30)));
```

### 🔹 Common Interview Traps

1. **"More instances always helps"** — If the DB is the bottleneck, more instances create more connections and make it worse.
2. **"Connection pool per instance = total connections"** — 10 instances × 100 pool size = 1000 connections. PostgreSQL defaults to 100 `max_connections`. You need PgBouncer or similar.

---

## Question 69: Graceful Shutdown

### 🔹 What
When your app receives SIGTERM (container stop, deployment), it should:
1. Stop accepting new requests.
2. Complete in-flight requests.
3. Drain background workers.
4. Close database/messaging connections.
5. Exit cleanly.

### 🔹 How

```csharp
var app = builder.Build();

// Shutdown timeout (default 30s, configure longer for long-running requests)
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.KeepAliveTimeout = TimeSpan.FromSeconds(120);
});

// IHostApplicationLifetime hooks
var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();

lifetime.ApplicationStopping.Register(() =>
{
    Log.Information("App is shutting down — draining connections");
    // Signal workers to stop, flush metrics, close connections
});

lifetime.ApplicationStopped.Register(() =>
{
    Log.Information("App has stopped");
    Log.CloseAndFlush(); // Flush Serilog
});

// BackgroundService respects CancellationToken
protected override async Task ExecuteAsync(CancellationToken stoppingToken)
{
    while (!stoppingToken.IsCancellationRequested) // Cancellation signals shutdown
    {
        await ProcessBatchAsync(stoppingToken);
        await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
    }
    // Cleanup here
}
```

### 🔹 Common Interview Traps

1. **"SIGTERM kills immediately"** — No. SIGTERM is a graceful signal. The app has `ShutdownTimeout` (default 30s) to finish work. After that, SIGKILL forces termination.
2. **"Background workers stop automatically"** — Only if they respect the `CancellationToken`. If your worker ignores it, it runs until forcefully killed.

---

## Question 70: Zero-Downtime Deployment

### 🔹 What
Deploy new versions without any user-visible downtime.

### 🔹 How

**Rolling deployment (ECS/Kubernetes):**
1. Start new instances with new code.
2. Health check passes on new instances.
3. Load balancer routes traffic to new instances.
4. Old instances drain existing requests.
5. Old instances terminate after drain.

**Key requirements:**
- **Health checks** — New instances must report healthy before receiving traffic.
- **Graceful shutdown** — Old instances must complete in-flight requests.
- **Database compatibility** — New code must work with old schema AND new schema during migration.
- **Backward-compatible APIs** — Old clients still work during deployment window.

**Database migration strategy:**
```
Phase 1: ADD new column (nullable or with default) — old code works, new code works
Deploy new code
Phase 2: MIGRATE data to new column — background job
Phase 3: REMOVE old column — old code removed, new code is the only code running
```

### 🔹 Common Interview Traps

1. **"Just deploy and restart"** — Downtime. Even 2 seconds of downtime = failed requests, broken WebSocket connections, lost in-flight transactions.
2. **"Database migrations run during deployment"** — Dangerous. A migration that takes 30 seconds locks the table and causes 30 seconds of errors. Use non-locking migrations (add column, create index concurrently).

---

## Question 71: Retry & Exponential Backoff in EDA Systems

### 🔹 What
When a message consumer fails, retry with increasing delays. Prevents thundering herd and gives transient issues time to resolve.

### 🔹 How — MassTransit Retry Configuration

```csharp
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<OrderCreatedConsumer>();

    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.ReceiveEndpoint("order-created", e =>
        {
            // Retry: 3 attempts with exponential backoff
            e.UseMessageRetry(r =>
            {
                r.Exponential(
                    retryLimit: 3,
                    minInterval: TimeSpan.FromSeconds(1),
                    maxInterval: TimeSpan.FromSeconds(30),
                    intervalDelta: TimeSpan.FromSeconds(5));
                r.Ignore<ValidationException>(); // Don't retry validation errors
            });

            // After all retries exhausted → send to error queue
            e.ConfigureConsumer<OrderCreatedConsumer>(context);
        });

        // Dead letter / error queue for manual investigation
        cfg.ReceiveEndpoint("order-created_error", e =>
        {
            // Manual processing or alerting
        });
    });
});
```

### 🔹 When — Retry vs Not Retry

| Retry | Don't Retry |
|-------|------------|
| Transient DB connection failure | Validation error |
| Temporary network timeout | Business rule violation |
| Rate limited (429) | Deserialization failure |
| Downstream service 503 | Missing required data |

### 🔹 Common Interview Traps

1. **"Retry immediately"** — Creates a thundering herd. Use exponential backoff with jitter (randomization).
2. **"Retry forever"** — Infinite retries block the queue. Use a dead letter queue after max retries. Alert and investigate.
3. **"Retries without idempotency"** — If the consumer processed halfway and failed, a retry may duplicate work. Consumers MUST be idempotent.

---

## Question 72: Diagnosing Hanging Requests

### 🔹 What
Requests are timing out at the load balancer (30s gateway timeout) but the app isn't returning errors.

### 🔹 How — Diagnostic Steps

1. **Check thread pool** — `dotnet-counters monitor` → ThreadPool Queue Length > 0 = starvation.
2. **Check DB connections** — Connection pool exhausted = `await` on `OpenAsync` blocks forever.
3. **Check deadlocks** — Two requests holding locks each other needs.
4. **Check external calls** — A downstream API not responding, no timeout configured.

```csharp
// ❌ No timeout — hangs forever if downstream is unresponsive
var response = await httpClient.GetAsync("https://payment-api/status");

// ✅ Timeout configured
var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
var response = await httpClient.GetAsync("https://payment-api/status", cts.Token);

// ✅ HttpClient factory with Polly timeout
builder.Services.AddHttpClient<IPaymentClient>()
    .AddPolicyHandler(Policy.TimeoutAsync<HttpResponseMessage>(TimeSpan.FromSeconds(5)));
```

### 🔹 Common Interview Traps

1. **"Hanging requests mean the app is slow"** — Not necessarily. The app might be waiting for an external resource that never responds.
2. **"Default HttpClient has a timeout"** — Default is 100 seconds (!!). That's practically forever. Always set explicit timeouts.
3. **"Connection pool exhaustion"** — If all 100 DB connections are in use and a new request needs one, it blocks waiting. The timeout is `ConnectionTimeout` in the connection string (default 15s for Npgsql).
