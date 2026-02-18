# Section 3: System Design — Scenarios & Deep Dive

> **Part 3 of 4** — System Design (Backend-Focused) Interview Guide  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

### Scenario-Based (Q26–Q32)
26. [Flash Sale Spike Handling](#q26-flash-sale-spike-handling)
27. [Double Payment Prevention](#q27-double-payment-prevention)
28. [Duplicate Notification Diagnosis](#q28-duplicate-notification-diagnosis)
29. [Redis Failure Handling](#q29-redis-failure-handling)
30. [Monolith to Microservices Migration](#q30-monolith-to-microservices-migration)
31. [API Latency Degradation Diagnosis](#q31-api-latency-degradation-diagnosis)
32. [Multi-Tenant SaaS Design](#q32-multi-tenant-saas-design)

### Rapid Fire (Q33–Q47)
33. [Sync vs Async Communication](#q33-what-is-the-difference-between-synchronous-and-asynchronous-communication-in-microservices)
34. [Circuit Breaker Pattern](#q34-what-is-the-circuit-breaker-pattern)
35. [Bulkhead Pattern](#q35-what-is-the-bulkhead-pattern)
36. [Outbox Pattern](#q36-what-is-the-outbox-pattern)
37. [Sidecar Pattern](#q37-what-is-the-sidecar-pattern)
38. [Eventual vs Strong Consistency](#q38-what-is-the-difference-between-eventual-consistency-and-strong-consistency)
39. [Database Connection Pooling](#q39-what-is-database-connection-pooling-and-why-does-it-matter)
40. [Two-Phase Commit (2PC)](#q40-what-is-the-two-phase-commit-2pc-protocol)
41. [gRPC vs REST](#q41-what-is-the-difference-between-grpc-and-rest)
42. [Health Checking](#q42-what-is-health-checking-in-microservices)
43. [Observability vs Monitoring](#q43-what-is-observability-and-how-is-it-different-from-monitoring)
44. [Dead Letter Queue](#q44-what-is-a-dead-letter-queue)
45. [Change Data Capture (CDC)](#q45-what-is-change-data-capture-cdc)
46. [Horizontal vs Vertical Partitioning](#q46-what-is-the-difference-between-horizontal-and-vertical-partitioning)
47. [Service Mesh](#q47-what-is-a-service-mesh)

### Deep Dive (Q48–Q52)
48. [Redis In-Depth](#q48-deep-dive-redis-in-depth)
49. [Database Indexing Strategies](#q49-deep-dive-database-indexing-strategies)
50. [Resilience Patterns](#q50-deep-dive-resilience-patterns-in-distributed-systems)
51. [Globally Distributed System Design](#q51-deep-dive-designing-a-globally-distributed-system)
52. [Idempotency in Distributed Systems](#q52-deep-dive-idempotency-in-distributed-systems)

---

## Q26: Flash Sale Spike Handling

**🎯 Scenario:** Your e-commerce platform is experiencing a flash sale. Orders spike from 50/sec to 5000/sec in 10 seconds. How do you handle this?

### Immediate Impact Analysis
*   **API servers:** If each server handles 500 req/sec and you have 5 servers, your capacity is 2500 req/sec. You are 2x over capacity.
*   **Database:** 5000 writes/sec on a single PostgreSQL instance with complex transactions will cause lock contention and connection pool exhaustion.
*   **Payment gateway:** External gateway (Stripe) has its own rate limits. Hitting their limit causes payment failures.
*   **Inventory:** Hot product gets 5000 concurrent reservation attempts. Row-level locking on inventory table creates a massive bottleneck.

### Mitigation Strategies

**1. Queue-based Order Processing**
Do not process orders synchronously. Accept the order, put it in a queue, return immediately with a pending status.
*   Queue acts as a buffer. 5000 orders/sec go into the queue, consumers process at their sustainable rate (say 500/sec).
*   User sees "Order received, processing..." instead of a timeout or error.

**2. Inventory Counter in Redis**
Move inventory count to Redis (atomic DECR). Check Redis before even enqueueing the order.
*   Redis handles 100K+ operations/sec on a single node.
*   If Redis count hits 0, immediately return "Sold Out" without touching the database.
*   Periodically reconcile Redis count with the database.

**3. Pre-scaling (Not Auto-scaling)**
Kubernetes HPA scales API pods based on CPU/memory or custom metrics (queue depth, request rate). However, auto-scaling takes 30-60 seconds, which is too slow for a 10-second spike.
*   **Action:** Pre-scale before the sale starts. If you know the sale is at 2pm, scale up at 1:45pm.

**4. Rate Limiting and Waiting Room**
*   **Rate Limit:** Prevent bots. Limit each user/IP to 1 order per product per minute during flash sale using a Redis sliding window counter.
*   **Waiting Room:** If demand exceeds capacity, put users in a virtual queue before they can even access the checkout page. Assign each user a position and let them in at a controlled rate (e.g., Cloudflare Waiting Room).

**5. Database Protection**
*   **Optimistic Concurrency:** Read the version, attempt update, retry if version conflict.
*   **Batching:** Instead of 5000 individual INSERTs, batch 100 orders per transaction.
*   **Write-Ahead Log:** Write orders to an append-only log (Kafka), then drain to the database at a controlled rate.

### Post-Sale Reconciliation
Some orders may have been accepted but inventory was actually exhausted (race condition in Redis).
*   Run a reconciliation job after the sale. Cancel excess orders, refund payments, notify users.
*   **Trade-off:** Accept slight over-selling to maintain throughput vs strict accuracy with lower throughput.

---

## Q27: Double Payment Prevention

**🎯 Scenario:** Your payment service processed a charge to a customer twice. How do you design the system to prevent this and how do you handle it when it happens?

### Root Cause Analysis
The most common cause of double-charging is retry logic without idempotency.
1.  **Client Retry:** Client sends payment request. Server processes it but the response times out. Client retries. Server processes it again.
2.  **Message Queue:** Queue delivers `PaymentRequested` event twice (at-least-once delivery). Consumer processes both.

### Prevention: Idempotency Design

**Layer 1: API Level**
*   Client generates an **Idempotency-Key** (UUID v4) for each payment intent.
*   Server checks a deduplication store (Redis key with 24h TTL, or database table with unique constraint).
    *   If key exists and status is `COMPLETED`: return the stored response.
    *   If key exists and status is `IN_PROGRESS`: return 409 (Already Processing).
    *   If key does not exist: create entry with `IN_PROGRESS` and proceed.

**Layer 2: Message Consumer Level**
*   Use the `orderId` + `paymentAttempt` number as a deduplication key.
*   Check: `SELECT 1 FROM payments WHERE order_id = X AND attempt = Y`.
*   MassTransit provides built-in message deduplication using InMemoryOutbox or transactional outbox.

**Layer 3: Payment Gateway Level**
*   Most gateways (Stripe, Adyen) support their own idempotency keys.
*   Always pass your idempotency key to the gateway API. Stripe returns the original result for duplicate requests.

### Handling a Double Charge
1.  **Detection:** Reconciliation job runs every hour. Compares payment records in your DB with gateway records. Detects duplicates (same customer, amount, time).
2.  **Automatic Refund:** If duplicate is clear (same idempotency key processed twice), trigger automatic refund. Log with full audit trail.
3.  **Proactive Communication:** Notify the customer: "We detected a duplicate charge. A refund has been initiated." Do not wait for them to complain.

---

## Q28: Duplicate Notification Diagnosis

**🎯 Scenario:** Your notification system is sending duplicate notifications to users. Some users receive the same email 3-4 times. Diagnose and fix.

### Potential Root Causes
1.  **At-least-once Delivery:** Message queue delivers the same message multiple times (consumer crashed after processing but before ACK).
2.  **Retry Logic:** Notification worker calls email provider (SendGrid), gets a timeout (500), and retries. But the first call actually succeeded.
3.  **Multiple Triggers:** OrderConfirmed event fires. OrderService AND InventoryService both publish similar events. Notification service handles both.

### Comprehensive Solution

**Layer 1: Producer Deduplication**
Use the **Outbox Pattern**. Events are published exactly once to the message broker.

**Layer 2: Consumer Deduplication**
Before processing a notification request, check if this exact notification has been sent.
*   Use Redis: `SETNX notification:dedup:{hash} 1` with TTL.
*   Hash key: `hash(userId + notificationType + templateId + timestamp_minute)`.

**Layer 3: Provider Deduplication**
Some email providers support `message-id` deduplication. Set a unique message ID header when calling their API.

**Layer 4: Rate Limiting (Safety Net)**
Even if deduplication fails, rate limit: max 1 notification of each type per user per 5 minutes.

### Monitoring
*   Track notifications sent per user per hour. Alert if any user receives more than N notifications.
*   Track dedup hit rate. High hit rate indicates upstream issues.

---

## Q29: Redis Failure Handling

**🎯 Scenario:** Your system uses Redis as a cache. Redis goes down. What happens and how do you handle it?

### Immediate Impact: Cache Avalanche
*   All cache reads fail. Every request hits the database directly.
*   If 90% of requests were served from cache, database load increases 10x instantly.
*   Database connection pool exhausts. Queries slow down. Timeouts cascade.

### Handling Strategy

**1. Graceful Degradation**
Catch Redis exceptions. Do not let a cache failure crash the request. Fall back to the database. The request is slower but still functional.

**2. L1 In-Memory Cache (Circuit Breaker)**
Use a local `IMemoryCache` as a fallback. It's not shared across servers (inconsistent), but it prevents every request from hitting the DB.
*   Use **Polly Circuit Breaker**. After N consecutive Redis failures, open the circuit and skip Redis entirely for a few minutes.

**3. Database Protection**
*   **Connection Pooling:** Use a strict maximum (e.g., 100 connections).
*   **Load Shedding:** If DB is overwhelmed, return 503 for non-critical requests immediately.

**4. Recovery: Cache Warming**
When Redis comes back, it is empty. The first wave of requests will be cache misses.
*   **Warm-up:** Run a background job to populate top 1000 keys.
*   **Staggered TTL:** When repopulating, randomize TTLs (e.g., 10-20 mins) to prevent future synchronized expirations.

### Prevention: High Availability
*   **Redis Sentinel:** Monitors master. Promotes replica if master fails.
*   **Redis Cluster:** Data sharded across nodes.
*   **Managed Redis:** (Azure/AWS) Built-in HA and auto-failover.

---

## Q30: Monolith to Microservices Migration

**🎯 Scenario:** You need to migrate a monolithic .NET application to microservices. What is your strategy?

### Strategy: Strangler Fig Pattern
Incrementally replace parts of the monolith with microservices. They coexist during migration.

**Step 1: Build the Edge (API Gateway)**
Deploy an API Gateway (YARP/Ocelot) in front of the monolith. All traffic goes through it. This gives you routing control.

**Step 2: Extract the First Service**
Pick a bounded context that is well-understood and loosely coupled (e.g., Notification Service).
*   Build the new service.
*   Route notification-related API calls from gateway to the new service.
*   Remove notification code from monolith.

**Step 3: Handle Data (The Hard Part)**
*   **Phase 1:** New service reads from monolith's DB (Temporary).
*   **Phase 2:** New service gets its own DB. Data synced via events or CDC.
*   **Phase 3:** Monolith stops using the migrated tables.

**Step 4: Introduce Async Communication**
Services should communicate via message queues (RabbitMQ/Service Bus) to reduce temporal coupling.
*   **Example:** OrderCreated event -> Notification Service listens -> Sends email.

**Step 5: Iterate**
Extract the next bounded context. Start with peripheral services, move to core domains (Orders, Inventory, Payments).

### Anti-patterns to Avoid
*   **Distributed Monolith:** Splitting into services but keeping tight synchronous coupling.
*   **Shared Database:** All services using the same DB. This defeats the purpose of isolation.
*   **Big Bang:** Trying to rewrite everything at once.

---

## Q31: API Latency Degradation Diagnosis

**🎯 Scenario:** Your API response times have degraded from 100ms to 2 seconds over the past week. How do you diagnose?

### Systematic Diagnosis Approach

**Step 1: Characterize (5 mins)**
*   All endpoints or specific ones? Check metrics.
*   Constant or intermittent? Spikes correlated with traffic?
*   When did it start? Check deployment history.

**Step 2: Check the Obvious (10 mins)**
*   Recent deployments? (New slow query, missing index).
*   Infrastructure changes? (DB scaled down, resource limits).
*   Traffic spikes? (Marketing campaign).

**Step 3: Distributed Tracing (15 mins)**
Look at a trace for a slow request. Identify the span consuming time.
*   API -> DB (80ms) -> External API (500ms) -> Redis (2ms).
*   If DB time jumped to 500ms, problem is in DB.

**Step 4: Database Investigation**
*   **Slow Query Log:** Are there new slow queries?
*   **Missing Index:** Did a table grow enough to cause sequential scans?
*   **Lock Contention:** Long-running transactions blocking others.

**Step 5: Application Profiling**
*   **Hot methods:** Serialization, regex, heavy loops.
*   **Thread Pool:** Starvation due to blocking calls (`.Result` on async).
*   **GC Pressure:** Large object allocations causing stop-the-world pauses.

### Common Root Causes
1.  Missing database index after migration.
2.  N+1 query problem introduced by new feature.
3.  External API degradation.
4.  Connection pool exhaustion (leaked connections).

---

## Q32: Multi-Tenant SaaS Design

**🎯 Scenario:** You are designing a multi-tenant SaaS platform. How do you handle data isolation, performance isolation, and tenant-specific configurations?

### Data Isolation Strategies

**1. Database per Tenant**
*   **Pros:** Complete isolation, compliance (data residency), easy backup/restore.
*   **Cons:** Expensive at scale, complex schema migrations across 1000 DBs.
*   **Use:** Enterprise SaaS with high-value tenants.

**2. Schema per Tenant**
*   Shared DB server, separate schema per tenant.
*   **Pros:** Better resource usage, logical isolation.
*   **Use:** Medium number of tenants.

**3. Shared Database (Tenant Column)**
*   All tenants share tables. Each row has `TenantId`.
*   **Pros:** Efficient, simple management.
*   **Cons:** Risk of data leakage. Noisy neighbors.
*   **Use:** Large scale (10K+ tenants).

### .NET Implementation (Shared DB)
Use **EF Core Global Query Filters**:
```csharp
modelBuilder.Entity<Order>().HasQueryFilter(o => o.TenantId == currentTenantId);
// Automatically adds WHERE TenantId = X to every query
```

### Performance Isolation (Noisy Neighbor)
*   **Rate Limiting:** Per-tenant limits based on plan tier.
*   **Resource Quotas:** Dedicated connection pool limits.
*   **Queue Isolation:** Separate queues for premium vs free tenants.

---

## Rapid Fire (Q33–Q47)

### Q33: What is the difference between synchronous and asynchronous communication in microservices?
*   **Synchronous (HTTP/gRPC):** Service A calls Service B and waits. Coupled in time. If B is down, A fails. Good for queries needing immediate answers.
*   **Asynchronous (Messaging):** Service A publishes event. B consumes later. Decoupled. Good for commands/events.
*   **Rule:** Sync for queries, Async for commands.

### Q34: What is the Circuit Breaker pattern?
Prevents cascading failures.
*   **Closed:** Normal.
*   **Open:** After N failures, reject calls immediately.
*   **Half-Open:** Test with one call after timeout.
*   **In .NET:** Use **Polly**. `Policy.Handle<HttpException>().CircuitBreakerAsync(...)`.

### Q35: What is the Bulkhead pattern?
Isolates components so failure doesn't spread. Named after ship compartments.
*   **How:** Separate thread/connection pools for different dependencies.
*   **Example:** Payment service connection exhaustion doesn't affect Notification service connections.

### Q36: What is the Outbox pattern?
Ensures atomicity between DB write and Event publish.
*   **Problem:** Saving order + publishing event involves two systems. One might fail.
*   **Solution:** Write event to an "Outbox" table in the SAME transaction as the order. Background process reads outbox and publishes.
*   **Result:** Guaranteed at-least-once delivery.

### Q37: What is the Sidecar pattern?
Helper process alongside main service.
*   **Role:** Handles cross-cutting concerns (logging, mTLS, metrics, retry).
*   **Example:** Envoy, Dapr. Allows service code to focus on logic, not infrastructure.

### Q38: What is the difference between eventual consistency and strong consistency?
*   **Strong:** All reads return latest data immediately. High latency. (e.g., Bank Balance).
*   **Eventual:** Reads may be stale temporarily. Nodes converge over time. High availability. (e.g., Likes count).

### Q39: What is database connection pooling and why does it matter?
Creating connections is expensive (TCP, Auth). Pooling reuses them.
*   **Default:** EF Core pool size 100.
*   **Issue:** Not disposing `DbContext` leaks connections -> Pool exhaustion -> Timeouts.

### Q40: What is the Two-Phase Commit (2PC) protocol?
Distributed transaction protocol.
*   **Phase 1 (Prepare):** Coordinator asks all "Can you commit?". Participants lock resources.
*   **Phase 2 (Commit):** If all YES -> Commit. If any NO -> Abort.
*   **Cons:** Blocking, slow. Avoid in microservices (Use Sagas).

### Q41: What is the difference between gRPC and REST?
*   **REST:** JSON, HTTP/1.1, human-readable. Good for public APIs.
*   **gRPC:** Protobuf (binary), HTTP/2, contract-based. 2-10x faster. Good for internal service-to-service.

### Q42: What is health checking in microservices?
*   **Liveness:** Is process running? (If no -> restart).
*   **Readiness:** Can it handle traffic? (If no -> remove from LB).
*   **Startup:** Has it initialized?
*   ** In .NET:** `app.MapHealthChecks()`.

### Q43: What is observability and how is it different from monitoring?
*   **Monitoring:** Tells you **WHEN** something is wrong (Dashboards).
*   **Observability:** Tells you **WHY** (Logs, Metrics, Traces). Allows debugging unknown unknowns.

### Q44: What is a dead letter queue?
Queue for messages that fail processing (poison pills).
*   **Usage:** After N retries, move here. Prevents infinite loops.
*   **Action:** Alert, investigate, fix bug, replay.

### Q45: What is Change Data Capture (CDC)?
Captures DB changes (INSERT/UPDATE) from transaction logs and streams them as events.
*   **Tools:** Debezium.
*   **Use Case:** Sync legacy DB to microservices without changing legacy code.

### Q46: What is the difference between horizontal and vertical partitioning?
*   **Vertical (Normalization):** Split by columns. Frequent vs rare columns.
*   **Horizontal (Sharding):** Split by rows. Users 1-1M -> Server A.

### Q47: What is a service mesh?
Infrastructure layer for service communication (mTLS, observability, traffic control).
*   **Tools:** Istio, Linkerd.
*   **Trade-off:** Adds complexity. Only for large scale (50+ services).

---

## Deep Dive (Q48–Q52)

### Q48: Deep Dive: Redis In-Depth
**Scenario:** When to use and when NOT to use Redis?

**When to Use:**
1.  **Caching:** Reduce DB load.
2.  **Session Store:** Shared sessions, TTL.
3.  **Rate Limiting:** Atomic INCR/DECR, fast interactions.
4.  **Leaderboards:** Sorted Sets (ZSET) are O(log N).
5.  **Distributed Locking:** RedLock.
6.  **Real-time Pub/Sub:** Chat, notifications (fire-and-forget).

**When NOT to Use:**
1.  **Primary Data Store:** Memory is volatile. Persistence helps but recovery is slow.
2.  **Complex Queries:** No SQL joins or filtering.
3.  **Large Datasets:** RAM is 100x more expensive than disk.
4.  **Strong Consistency:** Async replication means potential data loss on failover.

**Performance:**
*   **Single Node:** 100K ops/sec.
*   **Latency:** < 1ms.

### Q49: Deep Dive: Database Indexing Strategies

**Types:**
*   **B-Tree (Default):** Equality, Range, Sorting, Prefix.
*   **Hash:** Exact equality only (O(1)).
*   **GIN:** JSONB, Full-text search (PostgreSQL).
*   **Composite:** Multi-column. Order matters! (Equality first, then Range).
*   **Covering (INCLUDE):** Stores extra data in index to avoid table lookup.

**Best Practices:**
*   **N+1 Problem:** Use eager loading (`Include()`).
*   **Index Bloat:** Periodic `REINDEX` or `VACUUM`.
*   **Write Penalty:** Limit indexes on heavy-write tables.

### Q50: Deep Dive: Resilience Patterns in Distributed Systems

**Principle:** Failure is a constant. Design for it.

**1. Retry with Exponential Backoff & Jitter**
*   Wait 2s, 4s, 8s... + Random Jitter.
*   Prevents "Thundering Herd" where all clients retry at once.
*   **Note:** Only retry transient errors (503, Timeout). Never retry 400/401.

**2. Circuit Breaker**
*   Stop calling a failing service to let it recover.
*   Fail fast instead of waiting for timeouts.

**3. Timeout**
*   Always set timeouts. Default HTTP timeout (100s) is too long. Use 3-5s.

**4. Bulkhead**
*   Isolate resources. If Service A is slow, it shouldn't exhaust Service B's threads.

**5. Chaos Engineering**
*   Intentionally inject failures in prod/staging to verify resilience.

### Q51: Deep Dive: Designing a Globally Distributed System

**Motivation:** Latency (Performance) & Compliance (GDPR).

**Architectures:**
1.  **Active-Passive:** One primary. Failover takes minutes. Simple.
2.  **Active-Active:** Multiple active regions. Complex conflict resolution.
    *   **Per-User Data:** Partition by user home region. Strong consistency.
    *   **Global Data:** Read replicas everywhere, single writer. Eventual consistency.

**Routing:**
*   **GeoDNS:** Route to nearest IP.
*   **Anycast:** Multiple servers share IP.

**Replication:** Use Async replication (Kafka MirrorMaker) for cross-region data. Sync replication is too slow (latency).

### Q52: Deep Dive: Idempotency in Distributed Systems

**Definition:** f(x) = f(f(x)). Executing multiple times has same effect as once.

**Techniques:**
1.  **Idempotency Key:** Client sends unique ID. Server tracks processed IDs.
2.  **Conditional Writes:** `UPDATE ... WHERE status = 'PENDING'`.
3.  **Unique Constraints:** Database `UNIQUE(orderId, paymentId)`.

**Edge Cases:**
*   **Concurrent Requests:** Race condition. Use specific locking or atomic DB constraints.
*   **Response Handling:** Always return the *original* success response for duplicate calls.

---

*End of Section 3 — Scenarios & Deep Dive*
