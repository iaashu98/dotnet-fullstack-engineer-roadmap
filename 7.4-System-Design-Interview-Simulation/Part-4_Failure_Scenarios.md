# Part 4 — Failure & Edge Case Scenarios

> **System Design Interview Simulation — Senior .NET Backend Engineer (6 YOE)**
> The interviewer pushes hard: *"Now let's break your design. What happens when things go wrong?"*

---

# STEP 5 — FAILURE & EDGE CASES

## Scenario 1: DB Outage During Redemption

> **Q: "User clicks 'Redeem 500 points' during checkout. Database goes down between SELECT and UPDATE. What happens?"**

### Model Senior-Level Answer

The transaction was never committed. PostgreSQL's transaction isolation ensures atomicity — either both the balance update AND the transaction record persist, or neither does. When the DB connection drops:

1. `SaveChangesAsync()` or `CommitAsync()` throws `NpgsqlException`.
2. The `using var transaction = ...` block disposes → implicit rollback.
3. No points were deducted. The user's balance is unchanged.
4. The exception propagates to the global exception handler → returns 500 to the client.
5. The client retries → idempotency check passes (no record with that idempotency key) → processes normally when DB recovers.

**Circuit breaker (Polly):**
After 5 consecutive failures, the circuit opens. Subsequent redemption requests fail fast with 503 instead of waiting for TCP timeout (30s). This prevents thread starvation during outage.

```csharp
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString, npgsql =>
    {
        npgsql.EnableRetryOnFailure(
            maxRetryCount: 3,
            maxRetryDelay: TimeSpan.FromSeconds(5),
            errorCodesToAdd: null);
    }));
```

---

## Scenario 2: Partial Failure — Points Deducted But Checkout Fails

> **Q: "Points are deducted from the user's balance, but the e-commerce checkout fails downstream. How do you return the points?"**

### Model Senior-Level Answer

This is the classic **Saga compensation** problem.

**Approach 1: Saga with MassTransit (recommended)**

```
1. Checkout Service → Publish RedemptionRequested → Points Service deducts
2. Points Service → Publish PointsDeducted → Checkout Service proceeds
3. Checkout fails → Publish CheckoutFailed → Points Service compensates (credits back)
```

```csharp
// Compensation consumer
public class CheckoutFailedConsumer : IConsumer<CheckoutFailedEvent>
{
    public async Task Consume(ConsumeContext<CheckoutFailedEvent> context)
    {
        var msg = context.Message;
        
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        
        var balance = await db.PointBalances
            .FirstAsync(b => b.UserId == msg.UserId && b.TenantId == msg.TenantId);
        
        balance.Earn(msg.PointsToReturn); // Credit back
        
        db.PointTransactions.Add(new PointTransaction
        {
            Type = TransactionType.Adjustment,
            Points = msg.PointsToReturn,
            ReferenceId = $"compensation:{msg.OrderId}",
            IdempotencyKey = $"comp:{msg.OrderId}" // Idempotent compensation
        });
        
        await db.SaveChangesAsync();
        await _cache.RemoveAsync($"balance:{msg.TenantId}:{msg.UserId}");
    }
}
```

**Approach 2: Two-phase with hold/release**
1. Put points on hold (deduct from Available, add to Held).
2. Checkout proceeds with held points.
3. On success: release Held → confirm deduction.
4. On failure: release Held → return to Available.
5. TTL on holds: if no confirmation in 10 minutes, auto-release.

---

## Scenario 3: Message Duplication

> **Q: "RabbitMQ delivers the same PointsEarnRequestedEvent twice. What happens?"**

### Model Senior-Level Answer

At-least-once delivery is the default for most brokers. My consumer MUST be idempotent.

**Defense layers:**

1. **Idempotency key check** — Before processing, check if this `IdempotencyKey` already exists in `PointTransactions` table.
2. **Unique constraint** — Database has a unique index on `(IdempotencyKey)`. Even if the check is bypassed (race condition between two message deliveries), the INSERT fails with a duplicate key violation.
3. **Catch & log** — `DbUpdateException` with inner `PostgresException` error code `23505` (unique_violation) → log as duplicate, consume the message (ACK), don't throw.

```csharp
public async Task Consume(ConsumeContext<PointsEarnRequestedEvent> context)
{
    var key = context.Message.IdempotencyKey;
    
    if (await _repo.ExistsByIdempotencyKeyAsync(key, context.CancellationToken))
    {
        _logger.LogInformation("Duplicate earn event skipped. Key: {Key}", key);
        return; // ACK the message, don't redeliver
    }
    
    try
    {
        // Process...
        await _unitOfWork.SaveChangesAsync(context.CancellationToken);
    }
    catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
    {
        _logger.LogWarning("Duplicate key on earn. Key: {Key}. Ignoring.", key);
        // ACK — treat as already processed
    }
}
```

---

## Scenario 4: Network Retry Storm

> **Q: "Downstream payment service returns 503. Your retry policy fires 3 retries × 1000 concurrent requests = 3000 retries hammering the payment service. How do you prevent this?"**

### Model Senior-Level Answer

**Exponential backoff with jitter:**
```csharp
.AddPolicyHandler(Policy.Handle<HttpRequestException>()
    .OrResult<HttpResponseMessage>(r => r.StatusCode == HttpStatusCode.ServiceUnavailable)
    .WaitAndRetryAsync(3, attempt =>
        TimeSpan.FromSeconds(Math.Pow(2, attempt)) +   // 2s, 4s, 8s
        TimeSpan.FromMilliseconds(Random.Shared.Next(0, 1000)))) // Jitter
```

**Circuit breaker — the real defense:**
```csharp
.AddPolicyHandler(Policy.Handle<HttpRequestException>()
    .CircuitBreakerAsync(
        handledEventsAllowedBeforeBreaking: 5,
        durationOfBreak: TimeSpan.FromSeconds(30)))
```

After 5 failures, the circuit opens. ALL requests fail immediately (no network call) for 30 seconds. Then half-open: allow one test request. If it succeeds, close the circuit. If it fails, re-open.

**Combined (Polly's PolicyWrap):**
```
Retry → Circuit Breaker → Timeout → HttpClient
```

Retry handles transient blips. Circuit breaker stops the thundering herd. Timeout prevents hanging requests.

---

## Scenario 5: Race Condition on Balance Creation

> **Q: "Two earn events arrive simultaneously for a new user who has no PointBalance record. Both try to create one. What happens?"**

### Model Senior-Level Answer

Both consumers do:
```csharp
var balance = await _repo.GetByUserIdAsync(userId, tenantId, ct);
if (balance == null)
{
    balance = new PointBalance(userId, tenantId);
    await _repo.AddAsync(balance, ct);
}
balance.Earn(points);
await _unitOfWork.SaveChangesAsync(ct);
```

**Without protection:** Both consumers see `balance == null`, both try to INSERT, one succeeds, one gets a unique constraint violation (if you have a unique index on `(UserId, TenantId)`), the message goes to retry/error queue.

**Fix: Upsert or catch & retry:**
```csharp
try
{
    await _unitOfWork.SaveChangesAsync(ct);
}
catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" })
{
    // Race condition — another consumer created the balance first
    // Reload and retry
    balance = await _repo.GetByUserIdAsync(userId, tenantId, ct);
    balance!.Earn(points);
    await _unitOfWork.SaveChangesAsync(ct);
}
```

Or use PostgreSQL `INSERT ... ON CONFLICT DO UPDATE` (upsert) via raw SQL.

---

## Scenario 6: Stale Cache Causing Incorrect Balance Display

> **Q: "User redeems 500 points. Cache invalidation fails (Redis temporarily unreachable). The next balance read shows the old (stale) balance. User thinks they still have 500 extra points and tries to redeem again."**

### Model Senior-Level Answer

**The second redemption will fail correctly.** Remember: redemption NEVER reads from cache. It reads from the primary database with a row lock. The database has the correct balance. The user gets `InsufficientPoints`.

The stale cache only affects the DISPLAY. It's a UX issue, not a data integrity issue.

**Mitigations for display:**
1. **Short TTL (5 minutes)** — Worst case, the stale display corrects itself in 5 minutes.
2. **Retry cache invalidation** — Fire-and-forget with a retry (background queue).
3. **After redemption, return the new balance in the response** — The client can update its UI immediately without needing the cache.

```csharp
// Return balance in redemption response
return result switch
{
    RedemptionResult.Success s => Ok(new { remainingBalance = s.RemainingBalance }),
    // Client updates UI from this response, not from a separate balance API call
};
```

---

## Scenario 7: Memory Leak in Background Worker

> **Q: "Your PointExpiryWorker has been running for 3 days. Memory usage grows from 200MB to 2GB. What's happening?"**

### Model Senior-Level Answer

**Most likely cause: DbContext not disposed per batch.**

If the worker creates ONE scope at startup and reuses the same DbContext for 3 days:
- Change tracker accumulates EVERY entity loaded from EVERY batch.
- After 72 hours of hourly processing: 72 × N entities stuck in memory.
- GC can't collect them (change tracker holds references).

**Fix:**
```csharp
// ❌ One scope for lifetime — memory leak
using var scope = _scopeFactory.CreateScope();
var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
while (true) {
    var batch = await db.Transactions.Take(500).ToListAsync();
    // Change tracker keeps growing...
}

// ✅ New scope per batch — DbContext disposed, tracker cleared
while (true) {
    using var scope = _scopeFactory.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var batch = await db.Transactions.Take(500).ToListAsync();
    await db.SaveChangesAsync();
    // Scope disposes → DbContext disposes → memory freed
}
```

**Second possible cause:** Serilog or logging holding references to log event properties (especially if logging large objects).

**Diagnosis:**
```bash
dotnet-gcdump collect -p <PID>
# Analyze: which objects dominate the heap?
# Look for: DbContext, EntityEntry, PointTransaction arrays
```

---

## Scenario 8: Poison Message in Queue

> **Q: "A malformed message enters the earn queue. Your consumer throws `JsonException` on deserialization. It retries 3 times, fails, goes to error queue. But 1000 more poison messages arrive. Now what?"**

### Model Senior-Level Answer

**Don't retry deserialization failures.** They will NEVER succeed.

```csharp
e.UseMessageRetry(r =>
{
    r.Exponential(3, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(5));
    r.Ignore<JsonException>();          // Don't retry serialization errors
    r.Ignore<ValidationException>();    // Don't retry validation failures
});
```

**For bulk poison messages:**
1. **Alert on error queue depth** — If `order-created_error` queue grows beyond 100 messages, fire an alert.
2. **Investigate the publisher** — What sent 1000 malformed messages? Fix at the source.
3. **Dead letter queue consumer** — A separate admin tool that reads error queue, logs details, and allows manual replay or discard.
4. **Schema validation before publish** — Validate the message contract before publishing. Catch malformation at the source.

---

## ✅ Hardened Production Design Changes

| Weakness | Fix |
|----------|-----|
| DB outage during redemption | EF retry-on-failure + Polly circuit breaker |
| Partial failure (checkout fails) | Saga compensation with MassTransit |
| Message duplication | Idempotency key + DB unique constraint |
| Retry storm | Exponential backoff + jitter + circuit breaker |
| Race condition on balance creation | Catch unique violation + retry with reload |
| Stale cache | Short TTL + return balance in mutation responses |
| Memory leak in worker | New scope per batch, dispose DbContext |
| Poison messages | Don't retry non-transient errors, alert on error queue |
