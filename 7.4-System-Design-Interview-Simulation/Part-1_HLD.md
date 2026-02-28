# Part 1 — High-Level Design: Scalable Loyalty Points System

> **System Design Interview Simulation — Senior .NET Backend Engineer (6 YOE)**
> Format: Interviewer questions → Ideal senior-level answers → Cross-questioning

---

# STEP 1 — PROBLEM STATEMENT

## 🎯 The Problem

> **Interviewer:** "Design a Scalable Loyalty & Rewards Points System for a multi-brand e-commerce platform."

**Requirements:**
- Multiple brands (Nike, Adidas, Puma) share a single loyalty platform as tenants.
- Customers earn points on purchases. Points are calculated based on brand-specific rules (1₹ = 1 point for Nike, 1₹ = 2 points for Adidas premium members).
- Customers can redeem points for discounts at checkout. Redemption is atomic — if the checkout fails, points must be returned.
- Points expire after 12 months from earning date. Expired points must be cleaned up without impacting live traffic.
- System must handle 50,000+ concurrent users during flash sales.
- Real-time balance query must respond in < 50ms p99.
- Point transfer between family members within the same tenant.
- Admin dashboard for tenant managers to view analytics, configure earn rules, and manage campaigns.

**Non-functional:**
- 99.9% uptime
- Multi-region (India + Singapore)
- Audit trail for every point transaction (earn, burn, expire, transfer)
- Rate limiting per tenant and per user

---

# STEP 2 — HLD DISCUSSION

## Interviewer Cross-Questions (What You'd Be Asked)

### Traffic & Scale

> **Q: "What are your traffic estimates?"**

**Senior-Level Answer:**

Let me break this down:

**Normal traffic:**
- 10M registered users across all tenants.
- DAU: ~500K users checking balances, browsing.
- Point balance queries: ~2M/day → ~25 RPS average, ~100 RPS peak.
- Point earnings (on purchase): ~100K transactions/day → ~1.2 RPS average.
- Redemptions: ~30K/day → ~0.35 RPS average.

**Flash sale traffic (10x spike):**
- Balance queries: 1000+ RPS for 2-4 hours.
- Earnings: ~12 RPS.
- Redemptions: ~50 RPS with strict consistency.

**Key observation:** This is a **read-heavy** system (balance queries 90%, writes 10%). But writes (earn/redeem) require **strict consistency** — you can't let a user redeem points they don't have.

---

### Read/Write Ratio & Consistency

> **Q: "What consistency model? Strong or eventual?"**

**Senior-Level Answer:**

It depends on the operation:

| Operation | Consistency | Why |
|-----------|------------|-----|
| Balance query | Strong (for redemption flow), Eventual (for dashboard display) | Redemption MUST see the latest balance. Dashboard can be 2-3 seconds stale. |
| Earn points | Eventual | Earning confirmation can be async. Points appear within 2-3 seconds. |
| Redeem points | **Strongly consistent** | Cannot allow double-spending. Must deduct atomically. |
| Point expiry | Eventual | Background batch job, no user-facing latency concern. |
| Transfer | Strongly consistent | Debit one account, credit another — atomic. |

For the balance read during checkout/redemption, I'd use the **write database directly** (no read replica lag). For dashboard and browsing, I'd use a **read replica** or a **cached materialized view**.

---

### Database Choice

> **Q: "What database? Why?"**

**Senior-Level Answer:**

**Primary: PostgreSQL.**
- ACID transactions for earn/redeem/transfer atomicity.
- Strong consistency for point balance operations.
- Partitioning by `tenant_id` for multi-tenant isolation.
- Rich query support for analytics (window functions for expiry calculations).

**Cache: Redis.**
- Point balance cache per user (`balance:{tenant}:{userId}` → decimal).
- Cache-aside pattern: read from Redis first, fallback to DB.
- Write-through on earn/redeem: update DB first, then invalidate/update Redis.
- TTL: 5 minutes for balance cache (acceptable staleness for non-redemption reads).

**Event Store / Message Broker: RabbitMQ (via MassTransit).**
- Earn events published asynchronously.
- Exponential retry for downstream processors.
- Dead letter queue for poison messages.

**Why NOT NoSQL?**
Points involve financial-grade operations (earn, burn, transfer). Transactions, ACID compliance, and relational integrity (user → tenant → point transactions) make PostgreSQL the right fit. NoSQL would sacrifice consistency guarantees I need for redemption flows.

---

### Architecture

> **Q: "Walk me through the architecture."**

**Senior-Level Answer:**

```
                                    ┌──────────────────┐
                                    │   API Gateway     │ (rate limiting, auth, routing)
                                    │   (AWS ALB/Kong)  │
                                    └──────┬───────────┘
                                           │
                    ┌──────────────────────┼──────────────────────┐
                    │                      │                      │
             ┌──────▼──────┐       ┌──────▼──────┐       ┌──────▼──────┐
             │ Balance API  │       │  Earn API   │       │ Redeem API  │
             │ (Read-heavy) │       │ (Async)     │       │ (Sync/Saga) │
             └──────┬──────┘       └──────┬──────┘       └──────┬──────┘
                    │                      │                      │
                    │                      │ Publish               │ Saga
                    ▼                      ▼                      ▼
             ┌──────────┐          ┌──────────┐          ┌──────────┐
             │  Redis    │          │ RabbitMQ │          │PostgreSQL│
             │  Cache    │          │          │          │ (Primary)│
             │           │          │          │          │          │
             └──────────┘          └─────┬────┘          └──────────┘
                                         │
                                  ┌──────▼──────┐
                                  │ Points Worker│ (BackgroundService)
                                  │ Earn Consumer│
                                  │ Expiry Job   │
                                  └─────────────┘
```

**Services breakdown:**

| Service | Responsibility | Scale Strategy |
|---------|---------------|----------------|
| **Balance API** | Read point balance, transaction history | Horizontal scale, Redis caching, read replicas |
| **Earn API** | Accept earn requests, publish to queue | Stateless, auto-scale, async processing |
| **Redeem API** | Atomic point deduction with checkout | Synchronous with optimistic locking, minimal latency |
| **Points Worker** | Process earn events, run expiry batches | Single-threaded consumers per partition, idempotent |
| **Admin API** | Tenant config, earn rules, analytics | Low traffic, can be shared with Balance API |

---

### Caching Strategy

> **Q: "How do you handle cache invalidation? What about the double-spend problem with stale cache?"**

**Senior-Level Answer:**

**For non-redemption balance reads (browsing, dashboard):**
- Cache-aside: Check Redis first → if miss, read from DB → populate Redis with 5-min TTL.
- Acceptable to show slightly stale balance.

**For redemption flow:**
- **NEVER read from cache for redemption.** Always read from the primary database.
- Use `SELECT ... FOR UPDATE` or optimistic concurrency (RowVersion) on the balance row.
- This prevents double-spending even if cache is stale.

**Cache invalidation on write:**
- After `SaveChanges()` (earn/redeem/transfer), delete the Redis key.
- Next read will cache-miss and fetch fresh data.
- Why delete instead of update? Simpler, no risk of partial update, eventual consistency is fine for cache.

```csharp
// Redeem — NEVER use cache
public async Task<RedemptionResult> RedeemAsync(int userId, int tenantId, decimal points, CancellationToken ct)
{
    await using var transaction = await _db.Database.BeginTransactionAsync(ct);
    
    // Read from PRIMARY DB with row lock
    var balance = await _db.PointBalances
        .Where(b => b.UserId == userId && b.TenantId == tenantId)
        .FirstAsync(ct);  // No cache, no replica
    
    if (balance.Available < points)
        return RedemptionResult.InsufficientPoints(balance.Available);
    
    balance.Available -= points;
    balance.TotalRedeemed += points;
    
    _db.PointTransactions.Add(new PointTransaction
    {
        UserId = userId, TenantId = tenantId,
        Type = TransactionType.Redeem,
        Points = -points,
        CreatedAt = DateTime.UtcNow
    });
    
    await _db.SaveChangesAsync(ct);
    await transaction.CommitAsync(ct);
    
    // Invalidate cache AFTER commit
    await _cache.RemoveAsync($"balance:{tenantId}:{userId}", ct);
    
    return RedemptionResult.Success(balance.Available);
}
```

---

### Multi-Tenancy

> **Q: "How do you isolate tenants?"**

**Senior-Level Answer:**

**Shared database, shared schema, tenant column.**

Every table has a `TenantId` column. EF Core applies a global query filter automatically:

```csharp
modelBuilder.Entity<PointBalance>().HasQueryFilter(b => b.TenantId == _currentTenant.Id);
modelBuilder.Entity<PointTransaction>().HasQueryFilter(t => t.TenantId == _currentTenant.Id);
```

**Why NOT database-per-tenant?**
- We have 50+ tenants. 50 databases = operational nightmare (migrations, monitoring, backups).
- Shared schema is simpler. Tenant isolation via query filters + row-level security in PostgreSQL.
- Partitioning by `TenantId` gives physical data separation within the same database.

**Trade-off:** A noisy tenant (huge query) can impact others. Mitigation: connection pool per tenant or circuit breaker per tenant at the API Gateway.

---

### Failure Scenarios & Observability

> **Q: "What happens when the DB goes down during redemption?"**

**Senior-Level Answer:**

1. The `BeginTransactionAsync` or `SaveChangesAsync` throws → caught by global exception handler → returns 500 to the client.
2. No points were deducted (transaction never committed) → user can retry safely.
3. Circuit breaker (Polly) trips after 5 consecutive failures → subsequent requests fail fast (503) instead of timing out.
4. Health check (`/health/ready`) reports unhealthy → load balancer stops routing traffic to this instance.
5. Alert fires in DataDog/CloudWatch → on-call engineer investigates.

**Observability stack:**
- **Logs:** Serilog → CloudWatch Logs (structured, correlation IDs per request).
- **Metrics:** Prometheus → Grafana (request count, latency p50/p95/p99, error rate, cache hit ratio).
- **Traces:** OpenTelemetry → Jaeger/X-Ray (distributed trace across Earn API → RabbitMQ → Worker).
- **Alerts:** p99 latency > 200ms, error rate > 1%, queue depth > 1000.

---

### Deployment Model

> **Q: "How do you deploy this?"**

**Senior-Level Answer:**

- **Container orchestration:** AWS ECS Fargate (serverless containers, no EC2 management).
- **CI/CD:** GitHub Actions → Build → Test → Docker push to ECR → ECS rolling deployment.
- **Zero-downtime:** ECS rolling update with health check grace period. New tasks start → pass health check → old tasks drain.
- **Database migrations:** Run as a pre-deployment step. Only additive migrations (add column, create index concurrently). Never rename or drop columns during deployment.
- **Feature flags:** LaunchDarkly or custom feature flag service for gradual rollouts.
- **Multi-region:** Primary in ap-south-1 (India), standby in ap-southeast-1 (Singapore). Async replication for DB. Active-passive with DNS failover.

---

## ✅ Ideal Senior-Level HLD Summary

### System Characteristics

| Property | Decision |
|----------|----------|
| Architecture | Microservices (Balance, Earn, Redeem, Worker, Admin) |
| Database | PostgreSQL (ACID, partitioned by tenant) |
| Cache | Redis (balance cache, 5-min TTL, invalidate on write) |
| Messaging | RabbitMQ via MassTransit (async earn processing) |
| Consistency | Strong for redeem/transfer, eventual for earn/display |
| Multi-tenancy | Shared DB, shared schema, global query filters |
| Auth | JWT + policy-based authorization per tenant |
| Scaling | Horizontal for APIs (ECS auto-scaling), read replicas for queries |
| Observability | Serilog + OpenTelemetry + Prometheus + Grafana |
| Deployment | ECS Fargate, rolling updates, zero-downtime |

### Data Model (Conceptual)

```
┌──────────────┐      ┌────────────────────┐      ┌───────────────────┐
│   Tenant     │──1:N─│   PointBalance     │──1:N─│ PointTransaction  │
│              │      │                    │      │                   │
│ Id           │      │ Id                 │      │ Id                │
│ Name         │      │ TenantId (FK)      │      │ BalanceId (FK)    │
│ EarnRules{}  │      │ UserId             │      │ Type (enum)       │
│ Config       │      │ Available          │      │ Points            │
│              │      │ TotalEarned        │      │ CreatedAt         │
│              │      │ TotalRedeemed      │      │ ExpiresAt         │
│              │      │ RowVersion         │      │ OrderId           │
│              │      │                    │      │ IdempotencyKey    │
└──────────────┘      └────────────────────┘      └───────────────────┘

┌──────────────┐      ┌────────────────────┐
│   EarnRule   │      │   ExpiryBatch      │
│              │      │                    │
│ Id           │      │ Id                 │
│ TenantId     │      │ TenantId           │
│ RuleType     │      │ ProcessedAt        │
│ Multiplier   │      │ ExpiredCount       │
│ MinAmount    │      │ PointsExpired      │
│ ValidFrom    │      │                    │
│ ValidTo      │      │                    │
└──────────────┘      └────────────────────┘
```

### API Contracts

```
POST /api/v1/points/earn        → Earn points (async, returns 202 Accepted)
POST /api/v1/points/redeem      → Redeem points (sync, returns 200 or 400)
GET  /api/v1/points/balance     → Get current balance (cached, < 50ms)
GET  /api/v1/points/history     → Paginated transaction history
POST /api/v1/points/transfer    → Transfer points between users (sync, atomic)
POST /api/v1/admin/earn-rules   → Configure earn rules per tenant
GET  /api/v1/admin/analytics    → Dashboard data (aggregated, cached)
```
