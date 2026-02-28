# Part 5 — Performance Optimization Round

> **System Design Interview Simulation — Senior .NET Backend Engineer (6 YOE)**
> The interviewer: *"Your system is deployed. It's working but I want 50% lower latency and 3x throughput. How?"*

---

# STEP 6 — PERFORMANCE OPTIMIZATION ROUND

## Reduce Latency by 50%

> **Q: "Balance endpoint averages 40ms p50, 200ms p99. Redeem averages 80ms. I want 20ms p50, 100ms p99 on balance and 50ms on redeem. How?"**

### Model Senior-Level Answer

**Balance endpoint (40ms → 20ms):**

| Optimization | Impact | Current Problem |
|-------------|--------|----------------|
| **Redis cache hit** | p50 → 2ms | Currently only 60% cache hit. Increase TTL from 5min to 15min for non-redemption reads. Target 90%+ hit rate. |
| **`AsNoTracking()` + `Select` projection** | 30% less overhead | Currently loading full `PointBalance` entity with change tracking. Project to DTO directly in SQL. |
| **Compiled query** | 10-20% less query compilation | Hot path. Compile the balance lookup query statically. |
| **Connection pool warm-up** | Eliminate cold-start | First request creates connection (20ms). Pre-warm pool on startup. |
| **DbContext pooling** | Reduce GC pressure | `AddDbContextPool<AppDbContext>(128)` — reuse instances. |

```csharp
// BEFORE: 40ms
var balance = await _db.PointBalances
    .FirstOrDefaultAsync(b => b.UserId == userId && b.TenantId == tenantId);
return new PointBalanceDto(balance.UserId, balance.Available, ...);

// AFTER: 2ms (cache hit), 15ms (cache miss)
private static readonly Func<AppDbContext, int, int, Task<PointBalanceDto?>> _compiledBalanceQuery =
    EF.CompileAsyncQuery((AppDbContext db, int userId, int tenantId) =>
        db.PointBalances
            .Where(b => b.UserId == userId && b.TenantId == tenantId)
            .Select(b => new PointBalanceDto(b.UserId, b.Available, b.TotalEarned, b.TotalRedeemed, b.TotalExpired))
            .FirstOrDefault());

public async ValueTask<PointBalanceDto?> GetBalanceAsync(int userId, int tenantId, CancellationToken ct)
{
    var key = $"bal:{tenantId}:{userId}";
    var cached = await _redis.GetAsync<PointBalanceDto>(key, ct);
    if (cached is not null) return cached; // 2ms

    var balance = await _compiledBalanceQuery(_db, userId, tenantId);
    if (balance is not null)
        await _redis.SetAsync(key, balance, TimeSpan.FromMinutes(15), ct);
    return balance; // 15ms
}
```

**Redeem endpoint (80ms → 50ms):**

| Optimization | Impact |
|-------------|--------|
| **Reduce transaction scope** | Shorter lock hold time. Only lock the balance row, not the entire transaction table. |
| **Batch idempotency check + balance read in one round trip** | Saved one DB round trip (5-10ms). |
| **Use `ExecuteUpdateAsync` (.NET 7+)** | Skip change tracker entirely for the update. |

```csharp
// BEFORE: 3 round trips (idempotency check, SELECT FOR UPDATE, INSERT + UPDATE)
// AFTER: 2 round trips (combined check + lock, atomic write)

// Combine idempotency check with balance load in raw SQL
var result = await _db.Database.SqlQueryRaw<BalanceCheckResult>("""
    SELECT 
        b.available,
        b.row_version,
        EXISTS(SELECT 1 FROM point_transactions WHERE idempotency_key = @key) AS already_processed
    FROM point_balances b
    WHERE b.user_id = @userId AND b.tenant_id = @tenantId
    FOR UPDATE
    """,
    new NpgsqlParameter("key", command.IdempotencyKey),
    new NpgsqlParameter("userId", command.UserId),
    new NpgsqlParameter("tenantId", command.TenantId))
    .FirstOrDefaultAsync(ct);
```

---

## Bottleneck Identification

> **Q: "Where are the bottlenecks in your system at 50K concurrent users?"**

### Model Senior-Level Answer

```
 Bottleneck Map (under 50K concurrent users)
 ┌─────────────────────────────────────────────────────────┐
 │  TIER 1: Database                                       │
 │  ├─ Connection pool exhaustion (100 connections × N)    │
 │  ├─ Row-level lock contention on hot balances           │
 │  └─ Long-running expiry queries blocking WAL            │
 │                                                         │
 │  TIER 2: Redis                                          │
 │  ├─ Cache stampede on popular keys                      │
 │  ├─ Single-threaded Redis bottleneck at 100K+ ops/sec   │
 │  └─ Network round trip for every cache operation        │
 │                                                         │
 │  TIER 3: Application                                    │
 │  ├─ ThreadPool starvation (if ANY sync-over-async)      │
 │  ├─ GC Gen2 pauses under high allocation rate           │
 │  └─ Serialization overhead for large responses          │
 │                                                         │
 │  TIER 4: Network / Infrastructure                       │
 │  ├─ ALB connection limits                               │
 │  ├─ DNS resolution delays                               │
 │  └─ Cross-AZ latency                                    │
 └─────────────────────────────────────────────────────────┘
```

**Most likely first bottleneck: Database connections.**
- 10 app instances × 100 pool size = 1000 connections.
- PostgreSQL default `max_connections` = 100.
- Solution: PgBouncer (connection pooler) between app and PostgreSQL. PgBouncer handles 10K app connections → 200 real PostgreSQL connections.

---

## Reduce GC Pressure

> **Q: "Under high load, your p99 spikes. You suspect GC. How do you reduce GC pressure?"**

### Model Senior-Level Answer

**Step 1: Measure**
```bash
dotnet-counters monitor --process-id PID --counters System.Runtime
# Watch: gc-heap-size, gen-0-gc-count, gen-1-gc-count, gen-2-gc-count
# Healthy: Gen2 < 5/min. Unhealthy: Gen2 > 50/min
```

**Step 2: Reduce allocations**

| Source | Fix |
|--------|-----|
| DbContext per request | `AddDbContextPool` — reuse instances |
| `string.Format` / interpolation in logs | Structured logging with templates (Serilog already does this) |
| `$"balance:{tenantId}:{userId}"` key construction | `string.Create` or `Span<char>` for hot paths |
| LINQ `.Select().ToList()` creating intermediate lists | Stream with `IAsyncEnumerable` where possible |
| Large DTO serialization | Source-generated `System.Text.Json` — zero-reflection |
| `new List<T>()` with unknown capacity | `List<T>(capacity)` with estimated size |

**Step 3: Use ArrayPool for temporary buffers**
```csharp
var buffer = ArrayPool<byte>.Shared.Rent(4096);
try
{
    // Use buffer for serialization, hashing, etc.
}
finally
{
    ArrayPool<byte>.Shared.Return(buffer);
}
```

**Step 4: Server GC configuration**
```xml
<!-- .csproj -->
<PropertyGroup>
    <ServerGarbageCollection>true</ServerGarbageCollection>
    <ConcurrentGarbageCollection>true</ConcurrentGarbageCollection>
</PropertyGroup>
```
Server GC uses one heap per processor — reduces contention on multi-core servers. Concurrent GC minimizes pause times.

---

## Throughput Improvement

> **Q: "Current throughput: 2000 RPS. Target: 6000 RPS. How?"**

### Model Senior-Level Answer

| Strategy | Impact | Effort |
|----------|--------|--------|
| **Horizontal scaling** (3x instances) | 3x throughput | Low (ECS auto-scaling) |
| **Redis caching** (90% hit rate) | 90% fewer DB queries | Medium |
| **Read replicas** (for history/analytics) | Offload read traffic from primary | Medium |
| **Response compression** (Brotli) | Lower bandwidth, faster transfer | Low |
| **Connection pooling** (PgBouncer) | More efficient DB connection usage | Low |
| **Batch processing** (earn events) | Process 10 messages per DB transaction instead of 1 | Medium |
| **Output caching** (for dashboard endpoints) | Zero server-side computation for cached responses | Low |
| **Source-generated JSON** | 30% faster serialization | Low |

```csharp
// Batch consumer — process multiple earn events per DB transaction
public class BatchPointsEarnConsumer : IConsumer<Batch<PointsEarnRequestedEvent>>
{
    public async Task Consume(ConsumeContext<Batch<PointsEarnRequestedEvent>> context)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        
        foreach (var msg in context.Message)
        {
            var balance = await db.PointBalances
                .FirstOrDefaultAsync(b => b.UserId == msg.Message.UserId);
            balance?.Earn(msg.Message.Points);
            // Add transaction record...
        }
        
        await db.SaveChangesAsync(); // ONE round trip for entire batch
    }
}
```

---

## Key Metrics to Watch

> **Q: "What metrics tell you the system is healthy vs degrading?"**

### Model Senior-Level Answer

```
 DASHBOARD: Loyalty Engine Health
 ┌─────────────────────────────────────────────────────────┐
 │  🟢 Request Rate:   3,200 RPS                          │
 │  🟢 Error Rate:     0.02%                               │
 │  🟢 p50 Latency:    8ms                                 │
 │  🟡 p95 Latency:    45ms     ← watch                    │
 │  🟢 p99 Latency:    92ms                                │
 │  🟢 Cache Hit:      91%                                 │
 │  🟢 DB Connections: 65/100                              │
 │  🟢 ThreadPool Q:   0                                   │
 │  🟢 Gen2 GC/min:    2                                   │
 │  🟢 Queue Depth:    12                                  │
 └─────────────────────────────────────────────────────────┘
```

**Alerting thresholds:**

| Metric | Warning | Critical |
|--------|---------|----------|
| Error rate | > 0.5% | > 2% |
| p99 latency | > 200ms | > 500ms |
| DB connection utilization | > 80% | > 95% |
| ThreadPool queue length | > 5 | > 20 |
| Gen2 GC/min | > 20 | > 100 |
| Queue depth | > 500 | > 5000 |
| Cache hit ratio | < 70% | < 50% |
| Memory usage | > 80% limit | > 90% limit |

---

## Detect Thread Starvation

> **Q: "How do you detect thread starvation in production?"**

### Model Senior-Level Answer

```bash
# Real-time monitoring
dotnet-counters monitor -p <PID> --counters \
    System.Runtime[threadpool-thread-count, threadpool-queue-length, threadpool-completed-items-count]

# Signs of starvation:
# thread-count: growing steadily (pool is desperately creating threads)
# queue-length: > 0 and growing (requests waiting for threads)
# completed-items-count: dropping (throughput declining despite rising queue)
```

**Application-level detection (proactive):**
```csharp
// Custom middleware that detects slow thread acquisition
app.Use(async (context, next) =>
{
    var sw = Stopwatch.StartNew();
    await Task.Yield(); // Force a thread switch
    var acquisitionTime = sw.ElapsedMilliseconds;
    
    if (acquisitionTime > 100) // Thread took >100ms to acquire
    {
        _logger.LogWarning("Thread starvation detected. Acquisition: {Ms}ms", acquisitionTime);
        _metrics.RecordThreadStarvation(acquisitionTime);
    }
    
    await next(context);
});
```

---

## Benchmarking Strategy

> **Q: "How do you benchmark before deploying optimizations?"**

### Model Senior-Level Answer

**Micro-benchmarks (BenchmarkDotNet):**
```csharp
[MemoryDiagnoser]
[SimpleJob(RuntimeMoniker.Net80)]
public class CacheKeyBenchmark
{
    private const int TenantId = 42;
    private const int UserId = 12345;

    [Benchmark(Baseline = true)]
    public string StringInterpolation() => $"balance:{TenantId}:{UserId}";

    [Benchmark]
    public string StringCreate() => string.Create(25, (TenantId, UserId),
        (span, state) => { /* write chars directly to span */ });

    [Benchmark]
    public string StringConcat() => string.Concat("balance:", TenantId.ToString(), ":", UserId.ToString());
}
```

**Load testing (k6 — targeting staging):**
```javascript
import http from 'k6/http';
import { check } from 'k6';

export const options = {
  scenarios: {
    balance_reads: {
      executor: 'ramping-vus',
      startVUs: 0,
      stages: [
        { duration: '1m', target: 1000 },
        { duration: '3m', target: 5000 },
        { duration: '1m', target: 0 },
      ],
    },
    redemptions: {
      executor: 'constant-arrival-rate',
      rate: 100,
      timeUnit: '1s',
      duration: '5m',
      preAllocatedVUs: 200,
    },
  },
};

export default function () {
  const res = http.get('http://staging-api/api/v1/points/balance',
    { headers: { Authorization: `Bearer ${TOKEN}` } });
  check(res, {
    'status 200': (r) => r.status === 200,
    'latency < 100ms': (r) => r.timings.duration < 100,
  });
}
```

**Rules:**
1. Benchmark against staging, never production.
2. Always use Release builds.
3. Compare before/after on SAME hardware.
4. Run long enough for meaningful p99 (not just p50).
5. Include GC metrics (allocation rate, pause time).
