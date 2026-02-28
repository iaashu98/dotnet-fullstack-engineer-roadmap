# Part 6 — Architectural Tradeoff Discussion

> **System Design Interview Simulation — Senior .NET Backend Engineer (6 YOE)**
> The interviewer wraps up: *"Let's talk about tradeoffs. This is where I separate senior engineers from architects."*

---

# STEP 7 — ARCHITECTURAL TRADEOFF DISCUSSION

## When NOT to Over-Engineer

> **Q: "Your Loyalty Points system uses microservices, CQRS, MediatR, MassTransit, Saga, Outbox, Redis, PgBouncer. When is this TOO MUCH?"**

### Model Senior-Level Answer

**Over-engineering signals:**
1. **Team size < 5** — Microservices overhead (deployment, monitoring, debugging) exceeds the benefit. A monolith with good module boundaries is faster to develop, test, and debug.
2. **Less than 500 RPS** — You don't need Redis caching, PgBouncer, read replicas, or horizontal scaling. A single server handles 500 RPS trivially.
3. **No event-driven requirements** — If the earn → notification → inventory flow is synchronous and fast, RabbitMQ + MassTransit adds latency and complexity for zero benefit.
4. **MVP / first 6 months** — Premature architecture. Build the simplest working version. Add complexity when you have data (traffic patterns, bottlenecks, operational pain).

**The right complexity for each stage:**

| Stage | Architecture |
|-------|-------------|
| **MVP (0-50 RPS)** | Monolith, single PostgreSQL, in-memory cache, no message queue. All services in one project. |
| **Growth (50-500 RPS)** | Modular monolith (Clean Architecture), Redis cache, one read replica, BackgroundService for async work. |
| **Scale (500-5000 RPS)** | Break out critical service (Redeem) as separate microservice. Add RabbitMQ for earn events. PgBouncer. |
| **High scale (5000+ RPS)** | Full microservices, CQRS, saga orchestration, multi-region, auto-scaling, comprehensive observability. |

**Production lesson:** Every abstraction layer you add is a layer you have to debug at 3am during an outage. Add it when the pain of NOT having it exceeds the cost of maintaining it.

---

## Monolith vs Microservices

> **Q: "When would you choose a monolith for this system?"**

### Model Senior-Level Answer

**Choose monolith when:**
- **Team is 1-5 developers.** Everyone knows the full codebase. Inter-service communication overhead is pure waste.
- **Deployment simplicity matters more than independent scaling.** One CI/CD pipeline vs five.
- **Strong transactional requirements.** In a monolith, `BeginTransaction()`, update balance, create transaction, and commit — all in one database call. No saga needed.
- **Debugging is critical.** Stack traces are contiguous. No distributed tracing setup needed. A breakpoint catches the full flow.

**Choose microservices when:**
- **Independent deployment cadence.** The earn-rules team ships daily; the core-balance team ships weekly. They shouldn't block each other.
- **Independent scaling.** Balance reads are 100x more frequent than redemptions. Scale read service to 20 instances, keep redemption at 3.
- **Fault isolation.** A bug in the analytics query shouldn't crash the redemption service.
- **Team isolation.** 20+ developers. Clear bounded contexts. Each team owns a service end-to-end.

**The decision framework:**

```
                    Team Size
                    ┌──────────────────────────────────────┐
                    │    < 5         5-15        > 15      │
                    │                                      │
  Traffic    < 500  │   Monolith    Monolith    Modular    │
             500-5K │   Modular     Micro (2-3) Micro      │
           5K+      │   Modular     Micro       Micro      │
                    └──────────────────────────────────────┘
```

**My recommendation for the Loyalty system:** Start as a **modular monolith** with Clean Architecture. Three modules (Balance, Earn, Redeem) inside one deployable — but with clear boundaries, separate DbContexts potentially, and interfaces between them. Extract to microservices when traffic or team growth demands it. The effort to extract a clean module is minimal; the effort to merge a messy microservice is enormous.

---

## When to Avoid Async

> **Q: "You made everything async. When should you NOT use async?"**

### Model Senior-Level Answer

**Don't use async when:**

1. **CPU-bound work with no I/O.** Computing point multipliers is pure math — `decimal * decimal`. Making it `async` just adds state machine overhead (the compiler generates an `IAsyncStateMachine` struct, allocates `Task`).

```csharp
// ❌ Pointless async
public async Task<decimal> CalculatePointsAsync(decimal amount, decimal multiplier)
{
    return amount * multiplier; // No I/O, no await, no reason for async
}

// ✅ Synchronous — correct
public decimal CalculatePoints(decimal amount, decimal multiplier)
{
    return amount * multiplier;
}
```

2. **Simple field access or in-memory cache reads.**

```csharp
// ❌ Over-engineered
public async Task<EarnRule> GetCachedRuleAsync(int tenantId)
{
    return _rulesCache[tenantId]; // Dictionary lookup, no I/O
}

// ✅ Synchronous — correct
public EarnRule GetCachedRule(int tenantId) => _rulesCache[tenantId];
```

3. **Hot paths where Task allocation overhead matters.** If a method is called 100K times/second and completes synchronously 99% of the time, the state machine allocation per call adds up. Use `ValueTask` or synchronous methods.

4. **Constructors.** No `async` constructors in C#. Use factory methods:
```csharp
// ❌ Can't do
public async PointService() { ... }

// ✅ Factory
public static async Task<PointService> CreateAsync(Config config)
{
    var connection = await ConnectAsync(config);
    return new PointService(connection);
}
```

**Rule of thumb:** If there's no `await` in the method body, remove `async`. If the method touches network/disk/DB, make it `async`.

---

## When NOT to Cache

> **Q: "You cached point balances in Redis. When should you NOT cache?"**

### Model Senior-Level Answer

**Don't cache when:**

1. **Data changes more often than it's read.** If a user's balance changes on every request (streaming points), the cache is invalidated before anyone reads it. Cache hit ratio → 0%. You're paying Redis round-trip cost for nothing.

2. **Strong consistency is required for EVERY read.** Redemption flow reads from DB directly. If the business requires "show the exact balance at all times" (regulated financial system), caching introduces unacceptable staleness.

3. **Working set doesn't fit in memory.** 10M users × 100 bytes per balance = 1GB. Fine for Redis. But if each user has a 50KB transaction history you want to cache = 500GB. Too expensive. Cache only aggregates, not full datasets.

4. **Cache invalidation is impossible or unreliable.** If you can't reliably invalidate on write (e.g., data changes outside your system — a batch job running directly on the DB), the cache serves stale data indefinitely.

5. **Adding cache creates complexity without solving the bottleneck.** If the query takes 5ms and is called 10 RPS, adding Redis (3ms network round trip) saves 2ms. Not worth the operational complexity of cache management.

**Cache decision framework:**
```
Should I cache this?
├─ Is the read frequency > 10x the write frequency? → Maybe
│   ├─ Does the query take > 20ms? → Yes, cache it
│   └─ Does the query take < 5ms? → Probably not worth it
├─ Can I tolerate staleness for N seconds? → Check with product
│   ├─ Yes → Cache with TTL = N
│   └─ No → Don't cache
└─ Does the working set fit in memory? → Check sizing
    ├─ Yes → Cache it
    └─ No → Cache only hot data or aggregates
```

---

## When to Avoid Distributed Transactions

> **Q: "Your Saga is complex. When should you avoid distributed transactions entirely?"**

### Model Senior-Level Answer

**Avoid distributed transactions when:**

1. **Everything can be in one database.** If earn, redeem, and transfer are all in the same PostgreSQL instance, use local transactions. `BEGIN; UPDATE; INSERT; COMMIT;` — atomic, simple, fast. No saga needed.

2. **You can tolerate eventual consistency without compensation.** If the earn flow is: "write to DB, then send a notification email," and the email fails — it's okay. You don't need to undo the earn. Just retry the notification. No saga needed.

3. **The operation is idempotent and retriable.** If a failed step can be retried without side effects, use a simple retry loop instead of a saga with compensation actions.

4. **The business process is naturally linear.** A saga shines when Step 3 depends on Step 2 which depends on Step 1, and failure at any step requires undoing previous steps. If steps are independent, just run them in parallel with individual retries.

**When you DO need a saga:**
- User redeems 500 points + applies a discount + processes payment. These three services must all succeed or all compensate. If payment fails after points are deducted, points must be returned.
- This is inherently multi-service, multi-step, with compensation requirements. A saga is the right tool.

**Simpler alternatives to sagas:**

| Pattern | When to Use |
|---------|-------------|
| **Outbox + Retry** | One write + one async side effect. No compensation needed. |
| **Polling publisher** | Background job reads pending work from DB and publishes events. |
| **Idempotent retries** | If failed step can be safely retried without undo. |
| **Manual reconciliation** | Low-frequency operations where human review is acceptable. |

---

## The "Good Enough" Architecture Principle

> **Q: "As a senior engineer, how do you decide 'good enough'?"**

### Model Senior-Level Answer

**The YAGNI hierarchy for backend systems:**

```
 COMPLEXITY LADDER (add only when proven necessary)
 ┌─────────────────────────────────────────────────────────┐
 │                                                         │
 │  LEVEL 7: Multi-region active-active + CRDT             │
 │  LEVEL 6: CQRS + Event Sourcing + Saga orchestration    │
 │  LEVEL 5: Microservices + Message broker + Outbox        │
 │  LEVEL 4: Modular monolith + Redis + Background workers  │
 │  LEVEL 3: Monolith + PostgreSQL + EF Core                │
 │  LEVEL 2: Single API + SQLite                            │
 │  LEVEL 1: Static files + Edge functions                  │
 │                                                         │
 │  START HERE ────────────────────────────────► ADD ONLY   │
 │                                               WHEN PAIN │
 │                                               IS PROVEN │
 └─────────────────────────────────────────────────────────┘
```

**My decision criteria:**
1. **Does it solve a CURRENT problem?** Not "we might need it in 6 months."
2. **Can the team operate it?** A Kubernetes cluster requires Kubernetes expertise. If nobody on the team knows Kubernetes, use ECS Fargate.
3. **What's the blast radius?** Adding Redis: if Redis goes down, can we fallback to DB? Yes. Adding Event Sourcing: if the event store is corrupted, can we recover? Much harder.
4. **Reversibility** — Can I undo this decision in 2 weeks? Switching from monolith to microservice: irreversible. Adding a cache layer: reversible (just remove the cache, hit DB directly).

**The best architecture is the simplest one that meets current requirements and is easy to evolve.**

---

## Final Interviewer Assessment Rubric

| Signal | Junior | Mid | Senior | Staff/Principal |
|--------|--------|-----|--------|----------------|
| HLD scope | Misses non-functional requirements | Covers basics | Handles scale, failure, observability | Considers org topology, team ownership, migration strategy |
| LLD depth | Anemic models, no error handling | Clean code, validation | Domain-driven, thread-safe, idempotent | Deep runtime awareness, allocation-conscious |
| C# internals | Knows syntax | Knows async/await | Explains SynchronizationContext, change tracker, GC impact | Can predict ThreadPool behavior under contention, knows JIT behavior |
| Failure handling | "Add try-catch" | Retry + timeout | Circuit breaker + outbox + saga + idempotency | Designs for partial failure from day one, quantifies failure probabilities |
| Performance | "Use async" | Caching, indexing | Connection pooling, GC tuning, compiled queries | Allocation profiling, ValueTask optimization, zero-copy serialization |
| Tradeoffs | Doesn't consider | Lists pros/cons | Makes context-aware decisions | Articulates decision framework, explains when to undo decisions |

**Senior engineers (6 YOE target) should comfortably operate at the "Senior" column and touch the "Staff" column on their strongest topics.**
