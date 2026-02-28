# Part 3 — C# Internal Cross Questioning

> **System Design Interview Simulation — Senior .NET Backend Engineer (6 YOE)**
> The interviewer shifts gear: *"Now I'm going to probe your understanding of what happens under the hood."*

---

# STEP 4 — C# INTERNAL CROSS QUESTIONING

## Async & Threading

> **Q: "In your RedemptionService, every method is async. Why? What if I made it all synchronous?"**

### Model Senior-Level Answer

Every I/O operation in the redeem flow — database read, database write, cache invalidation — is I/O-bound. While `SaveChangesAsync()` waits for PostgreSQL to respond (network round trip: 1-5ms), the thread is released back to the ThreadPool. The thread can serve OTHER requests.

If I made it synchronous:
- `SaveChanges()` blocks the thread for the entire DB round trip.
- Under 50K concurrent users, the ThreadPool (~20-50 threads initially) is exhausted in milliseconds.
- New threads are injected at ~1-2/second. Queue depth grows. Requests time out.
- The system appears "hung" — not because the DB is slow, but because there are no threads to process responses.

**Key insight:** Async doesn't make ONE request faster. It makes the SERVER handle MORE concurrent requests by not wasting threads on I/O waits.

---

> **Q: "What happens if you call `.Result` or `.Wait()` on `RedeemAsync()` somewhere?"**

### Model Senior-Level Answer

In ASP.NET Core: no traditional SynchronizationContext deadlock (unlike ASP.NET Framework). But `.Result` blocks a ThreadPool thread. Under load:

```
Request 1 arrives → Thread 1 calls RedeemAsync().Result → Thread 1 blocked
Request 2 arrives → Thread 2 calls RedeemAsync().Result → Thread 2 blocked
...
Request 50 arrives → Thread 50 blocked → ThreadPool exhausted
Request 51 → queued → waits for a thread → timeout
```

The async continuation from the DB call needs a ThreadPool thread to resume. But all threads are blocked on `.Result`. **Thread starvation** — the app locks up under load despite the DB being perfectly healthy.

**Rule: async all the way.** Never `.Result`, never `.Wait()`, never `Task.Run()` wrapping async calls in a request handler.

---

> **Q: "What about `ConfigureAwait(false)` — do you need it in your services?"**

### Model Senior-Level Answer

**No.** ASP.NET Core has no `SynchronizationContext`. `ConfigureAwait(false)` is a no-op in ASP.NET Core controllers, services, and middleware. The continuation always runs on a random ThreadPool thread anyway.

**When it matters:** Library code that might be consumed by WPF/WinForms (which DO have SynchronizationContext). If my `LoyaltyEngine.Domain` or `LoyaltyEngine.Application` assemblies are reused in a desktop app, `ConfigureAwait(false)` prevents deadlocks in those contexts.

Production guideline: Add `ConfigureAwait(false)` in library/shared projects. Don't bother in ASP.NET Core application code — it adds noise.

---

> **Q: "You have a background worker polling every hour. What happens if `ExecuteAsync` throws?"**

### Model Senior-Level Answer

In .NET 6+, unhandled exceptions in `BackgroundService.ExecuteAsync` crash the entire host by default. The `IHostBuilder` sets `BackgroundServiceExceptionBehavior.StopHost`.

That's why my worker has a try-catch:

```csharp
protected override async Task ExecuteAsync(CancellationToken stoppingToken)
{
    while (!stoppingToken.IsCancellationRequested)
    {
        try { /* work */ }
        catch (Exception ex) { _logger.LogError(ex, "Worker failed"); }
        await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
    }
}
```

Without the try-catch, one transient DB failure at 3am kills the entire API server — no redemptions, no balance queries, nothing.

---

## Memory & GC

> **Q: "10K concurrent redemptions hit your API. Where are the memory allocation hotspots?"**

### Model Senior-Level Answer

Per-request allocations:
1. **DbContext** — Scoped, allocated per request. Contains change tracker state. ~1KB base + tracked entities.
2. **PointBalance entity** — Class (heap allocation). With change tracker snapshot = double allocation.
3. **PointTransaction entity** — Another heap allocation.
4. **RedeemCommand** — I used `record` (class), so heap allocation. For high-throughput, `record struct` would be stack-allocated.
5. **String allocations** — Log message templates (structured logging avoids string interpolation, good). Redis key construction (`$"balance:{tenantId}:{userId}"` — allocates a new string each time).
6. **DbContext disposal** — Triggers `DetectChanges()` which iterates tracked entities.

**Hotspots under 10K concurrent:**
- 10K DbContext instances simultaneously alive → ~10-30MB just for contexts.
- Change tracker snapshots for 10K PointBalance entities → additional 10-20MB.
- GC Gen0 fills fast → more frequent Gen0 collections.

**Mitigations:**
1. **DbContext pooling** — `AddDbContextPool<AppDbContext>(128)` — reuse DbContext instances, avoid GC pressure.
2. **Select projections** instead of full entity loads where possible.
3. **Span/stackalloc** for Redis key construction (micro-optimization, worth it at 10K RPS).
4. **Object pooling** for frequently allocated DTOs via `ObjectPool<T>`.

---

> **Q: "Task vs ValueTask — when would you use ValueTask here?"**

### Model Senior-Level Answer

**`Task`** — Allocates on the heap. Fine for most cases.
**`ValueTask`** — A `struct` that avoids allocation when the result is available synchronously (e.g., cache hit returns immediately).

For my `GetBalanceAsync`:
```csharp
public async ValueTask<PointBalanceDto> GetBalanceAsync(int userId, CancellationToken ct)
{
    // Cache hit → no async machinery needed → ValueTask avoids Task allocation
    var cached = await _cache.GetAsync<PointBalanceDto>($"balance:{userId}", ct);
    if (cached != null) return cached;

    // Cache miss → hits DB (truly async)
    var balance = await _db.PointBalances.AsNoTracking()
        .Where(b => b.UserId == userId)
        .Select(b => new PointBalanceDto(b.UserId, b.Available, b.TotalEarned, b.TotalRedeemed, b.TotalExpired))
        .FirstOrDefaultAsync(ct);

    await _cache.SetAsync($"balance:{userId}", balance, TimeSpan.FromMinutes(5), ct);
    return balance;
}
```

Cache hit ratio at 80% → 8000 out of 10K requests avoid a Task allocation. At 8 bytes per saved allocation × 8000 requests/sec, it adds up.

**When NOT to use ValueTask:**
- You `await` the result multiple times (ValueTask can only be awaited once).
- The operation is always truly async (DB write, HTTP call) — the overhead of ValueTask struct copying exceeds Task allocation cost.

---

> **Q: "struct vs class for your DTOs?"**

### Model Senior-Level Answer

My DTOs (`PointBalanceDto`, `RedemptionResult.Success`) are `record` (class, heap-allocated). For high-throughput APIs:

**Use `record struct` when:**
- DTO is small (≤ 4-5 fields, total size < 64 bytes).
- Short-lived (created, serialized, discarded in the same scope).
- Not boxed (avoid `object` casts).

**Stick with `record` (class) when:**
- DTO is large (many fields, nested objects, collections).
- Used in `Task<T>` return types (struct would be copied into the Task).
- Stored in cache, collections, or async state machines.

For `PointBalanceDto` with 5 decimal/int fields (~40 bytes): `record struct` is viable. But serialization frameworks (System.Text.Json) handle classes better in some edge cases.

Production decision: Use `record` (class) by default. Switch to `record struct` only after profiling proves allocation pressure on specific hot paths.

---

## Concurrency & Thread Safety

> **Q: "Two users redeem simultaneously from the same account. What happens?"**

### Model Senior-Level Answer

**With my optimistic concurrency (RowVersion):**
```
User A: SELECT balance WHERE userId=1 → Available=1000, RowVersion=0x01
User B: SELECT balance WHERE userId=1 → Available=1000, RowVersion=0x01
User A: UPDATE balance SET Available=500 WHERE userId=1 AND RowVersion=0x01 → SUCCESS, RowVersion=0x02
User B: UPDATE balance SET Available=500 WHERE userId=1 AND RowVersion=0x01 → FAILS (RowVersion mismatch)
         → DbUpdateConcurrencyException → Return ConcurrencyConflict → Client retries
```

**With my `SELECT ... FOR UPDATE`:**
```
User A: BEGIN; SELECT ... FOR UPDATE WHERE userId=1 → Row locked, Available=1000
User B: BEGIN; SELECT ... FOR UPDATE WHERE userId=1 → BLOCKS (waits for User A's lock)
User A: UPDATE Available=500; COMMIT → Lock released
User B: (resumes) SELECT returns Available=500 → Sees correct balance → UPDATE Available=0
```

`FOR UPDATE` is pessimistic — guarantees correctness but adds contention. Optimistic concurrency is better for low-contention scenarios (most users). For flash sales on shared accounts, pessimistic locking prevents the retry storm.

---

> **Q: "Your Redis cache — is it thread-safe?"**

### Model Senior-Level Answer

**StackExchange.Redis `ConnectionMultiplexer` is thread-safe.** It's designed to be a Singleton shared across all requests. Under the hood, it multiplexes commands over a single TCP connection (or a few connections).

The `GetDatabase()` method returns a lightweight object that doesn't hold per-request state — safe to use concurrently.

**Danger area:** Cache stampede. If 1000 requests hit an expired cache key simultaneously:
```
Request 1: Cache miss → DB query
Request 2: Cache miss → DB query
...
Request 1000: Cache miss → 1000 DB queries
```

**Fix: Distributed lock or SemaphoreSlim:**
```csharp
private static readonly SemaphoreSlim _cacheLock = new(1, 1);

public async Task<PointBalanceDto?> GetBalanceCachedAsync(int userId, CancellationToken ct)
{
    var key = $"balance:{userId}";
    var cached = await _cache.GetStringAsync(key, ct);
    if (cached != null) return Deserialize(cached);

    await _cacheLock.WaitAsync(ct); // Only one request populates cache
    try
    {
        // Double-check after acquiring lock
        cached = await _cache.GetStringAsync(key, ct);
        if (cached != null) return Deserialize(cached);

        var balance = await _db.PointBalances.AsNoTracking()...;
        await _cache.SetStringAsync(key, Serialize(balance), ...);
        return balance;
    }
    finally { _cacheLock.Release(); }
}
```

**Caveat:** `SemaphoreSlim` is process-local. In a distributed setup (multiple app instances), use a Redis distributed lock (RedLock).

---

> **Q: "IEnumerable vs IQueryable in your repository — what's the difference and when would you mix them up dangerously?"**

### Model Senior-Level Answer

**`IQueryable<T>`** — Expression tree. Not executed until materialized (`.ToListAsync()`, `.FirstAsync()`). The expression is translated to SQL by EF Core.

**`IEnumerable<T>`** — In-memory iteration. If you cast `IQueryable` to `IEnumerable` before materializing, the entire table is loaded into memory and filtered in C#.

**Dangerous mistake:**
```csharp
// ❌ Returns IEnumerable → filter runs in C# → loads ALL transactions
public IEnumerable<PointTransaction> GetByUserId(int userId)
{
    return _db.PointTransactions.Where(t => t.UserId == userId);
    // Without .ToList(), this returns IQueryable cast to IEnumerable
    // But the caller adds .Where().OrderBy() → runs in memory
}

// Caller:
var recent = repo.GetByUserId(123)
    .Where(t => t.CreatedAt > cutoff)  // ← RUNS IN MEMORY (C# LINQ, not SQL)
    .OrderByDescending(t => t.CreatedAt)
    .Take(10);
```

**Fix:** Return `IQueryable<T>` from repositories when you want the caller to compose queries. Return materialized `List<T>` or `Task<List<T>>` when the repository controls the full query.

---

> **Q: "How do you profile this system to find bottlenecks?"**

### Model Senior-Level Answer

**Development:**
- EF Core query logging → `options.LogTo(Console.WriteLine, LogLevel.Information)` → see generated SQL.
- MiniProfiler → inline timing overlay in dev.
- BenchmarkDotNet → micro-benchmark serialization, cache operations.

**Production:**
- **Application Insights / DataDog APM** → automatic dependency tracking (DB calls, Redis, HTTP).
- **dotnet-counters** → real-time ThreadPool, GC, memory metrics.
- **dotnet-trace** → CPU profiling in production.
- **dotnet-dump** → heap analysis for memory leaks.
- **pg_stat_statements** → PostgreSQL-level slow query analysis.
- **Redis SLOWLOG** → slow Redis operations.

**What to watch:**
| Metric | Healthy | Unhealthy |
|--------|---------|-----------|
| p99 latency | < 50ms | > 200ms |
| ThreadPool queue length | 0 | > 10 |
| GC Gen2 collections/min | < 5 | > 50 |
| DB connection pool utilization | < 70% | > 90% |
| Redis hit ratio | > 80% | < 50% |
| Error rate | < 0.1% | > 1% |
