# Section 2: System Design — Advanced Patterns

> **Part 2 of 4** — System Design (Backend-Focused) Interview Guide  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

### Advanced (Q16–Q25)
16. [Caching Strategy for High Read Traffic](#q16-caching-strategy-for-high-read-traffic)
17. [Real-Time Analytics Ingestion Pipeline](#q17-real-time-analytics-ingestion-pipeline)
18. [CQRS Pattern](#q18-cqrs-pattern)
19. [Event Sourcing](#q19-event-sourcing)
20. [Distributed Rate Limiter](#q20-distributed-rate-limiter)
21. [Capacity Estimation](#q21-capacity-estimation)
22. [Identifying Bottlenecks](#q22-identifying-bottlenecks)
23. [Back-Pressure in Async Systems](#q23-back-pressure-in-async-systems)
24. [Saga vs 2PC for Distributed Transactions](#q24-saga-vs-2pc-for-distributed-transactions)
25. [Consistency Models and When to Use Each](#q25-consistency-models-and-when-to-choose-each)

---

## Q16: Caching Strategy for High Read Traffic

**🔺 Advanced**

### Scenario
An e-commerce product catalog with 50M products. 95% of traffic is reads. 500K unique products are viewed per hour. Average read latency must be under 50ms.

### Capacity Estimation
*   **Traffic:** 500K product views/hour = ~139 reads/sec average, ~400 reads/sec peak.
*   **Data:** ~5KB per product.
*   **Hot set:** 20% of products (10M) get 80% views.
*   **Cache size:** 10M * 5KB = 50GB. Fits in Redis.

### Multi-Level Cache Architecture

**Layer 1 - Local In-Memory Cache (IMemoryCache)**
*   **Scope:** Per-server.
*   **Content:** Hottest data only (Top 100-1000 items).
*   **TTL:** Short (30s - 2min) to minimize staleness.
*   **Pros:** Zero network latency (0.1ms).
*   **Cons:** Inconsistent across servers.

**Layer 2 - Distributed Cache (Redis)**
*   **Scope:** Shared cluster.
*   **Content:** All frequently accessed data.
*   **TTL:** Medium (15 min).
*   **Pros:** Consistent view, survives app restart.
*   **Cons:** Network hop (1-3ms).

**Layer 3 - Database with Read Replicas**
*   **Scope:** Source of truth.
*   **Use:** Only on L1+L2 miss.
*   **Load:** Should see < 5% of total read traffic.

### Invalidation Strategy
*   **Event-driven:** Product updated → Publish event → Consumer deletes Redis key.
*   **TTL-safety:** Always set a TTL even with event invalidation (safety net).
*   **Write-through:** Critical data (price) updated in cache immediately on write.

### Handling Cache Stampede (Thundering Herd)
When a hot key expires, thousands of requests hit the DB at once.
*   **Locking:** Use `SemaphoreSlim` (L1) or RedLock (L2) so only one request rebuilds the cache.
*   **Probabilistic Early Expiration:** Refresh 10% of requests *before* the actual TTL expires.

---

## Q17: Real-Time Analytics Ingestion Pipeline

**🔺 Advanced**

### Scenario
Ingest clickstream events (views, clicks, purchases) for real-time dashboards and historical reporting. 100K events/sec peak.

### High-Level Architecture
`Client → Event Collector API → Kafka`

**Path A: Real-Time (Speed Layer)**
`Kafka → Stream Processor (Flink/ksqlDB) → Real-time Store (Redis/Druid) → Dashboard`

**Path B: Historical (Batch Layer)**
`Kafka → Raw Storage (S3 Parquet) → Batch Job (Spark) → Data Warehouse (Snowflake)`

### Design Decisions
1.  **Kafka:** Durable buffer. Decouples ingestion from processing. Handles spikes.
2.  **Partitioning:** Partition by `UserId` or `SessionId` to guarantee event ordering per user.
3.  **Format:** Use Parquet/Avro for storage (schema enforcement + compression). JSON is too bloated for long-term storage.
4.  **Late Events:** Use "Event Time" (when it happened) not "Processing Time" (when server got it). Allow 24h window for late mobile events.

### Capacity Estimation
*   100K events/sec * 500 bytes = 50MB/sec = 4.3TB/day raw.
*   Compression (Snappy/Parquet) reduces this by ~80% → ~800GB/day.

### Failure Handling
*   **Kafka down:** Client buffers locally or API drops non-critical events (load shedding).
*   **Processor down:** Flink resumes from last checkpoint (exactly-once processing).
*   **Duplicate events:** Use `EventId` for deduplication in the batch layer.

---

## Q18: CQRS Pattern

**🔺 Advanced**

### Core Concept
**Command Query Responsibility Segregation**: Separate the model for reading data (Query) from the model for writing (Command).
*   **Writes:** Complex business logic, validation, normalized (3NF), ACID.
*   **Reads:** Fast, denormalized, DTO-shaped, Join-free.

### When to Use
*   **High Read:Write Ratio:** Scale reads (10 replicas) independently of writes (1 primary).
*   **Complex Domain:** Keep the write model focused on business rules, not display logic.
*   **Different Views:** Mobile app needs different data shape than Admin dashboard.

### .NET Implementation
*   **Write Side:** EF Core with rich Domain Model. Handle command → Save to DB.
*   **Read Side:** Dapper with raw SQL queries OR a separate synchronized Read DB (e.g., ElasticSearch).
*   **Synchronization:**
    1.  Command updates User DB.
    2.  Publishes `UserUpdated` event.
    3.  Projector consumes event → Updates ElasticSearch/Read-Table.

### Trade-offs
*   **Complexity:** Two models to maintain. Synchronization code.
*   **Consistency:** Reads are **eventually consistent**. User might not see their own write immediately (solve with UI optimism or "read-your-own-writes" stickiness).

---

## Q19: Event Sourcing

**🔺 Advanced**

### Core Concept
Instead of storing the *current state*, store the *sequence of events* that led to this state.
`Current State = Sum(All Past Events)`

**Traditional (CRUD):** `Order { Id: 1, Status: Shipped }`
**Event Sourcing:**
1.  `OrderCreated { Items: [...] }`
2.  `PaymentReceived { Amount: 50 }`
3.  `OrderShipped { Tracking: XYZ }`

### Benefits
*   **Audit Trail:** Perfect history of *who* did *what* and *when*.
*   **Temporal Queries:** "What was the status of Order #1 last Tuesday?" Replay events up to Tuesday.
*   **Debugging:** Replay events locally to reproduce a bug exactly.

### Implementation Details
*   **Event Store:** Append-only database (EventStoreDB, Marten with Postgres).
*   **Snapshots:** Replaying 10,000 events is slow. Save a snapshot every 100 events. Load Snapshot + Replay remaining.
*   **Projections:** Async workers listen to events and build read-optimized tables (CQRS).

> ⚠️ **Major Challenge:** Event Versioning. If you change the event structure, you need "Upcasters" to map old events to new code.

---

## Q20: Distributed Rate Limiter

**🔺 Advanced**

### Challenge
Rate limiting across multiple servers or data centers.

### Approaches
1.  **Centralized (Redis):** All servers check one Redis. Accurate but adds latency.
2.  **Local + Async Sync:** Rate limit locally, sync usage to central store every few seconds. Fast, but allows slight overages (eventual consistency).

### Redis Sliding Window (Lua Script)
Use a Sorted Set (`ZSET`).
*   **Score:** Timestamp.
*   **Value:** Request ID.
*   **Logic:**
    1.  Atomic Lua script.
    2.  Remove old entries (older than window).
    3.  Count current entries.
    4.  If count < limit, add new entry. Else reject.

### Multi-DC Strategy
Centralized Redis is too slow for global traffic.
**Solution:** Local counters in each DC, syncing to a global coordinator.
*   DC A has budget 300. DC B has budget 300.
*   Coordinator rebalances based on traffic patterns (DC A needs more? Take from B).

---

## Q21: Capacity Estimation

**🔺 Advanced**

### The Framework
1.  **Traffic:** DAU → Requests/sec (Avg & Peak).
2.  **Data:** Storage per object * Objects/day = Daily Storage.
3.  **Bandwidth:** Req/sec * Request Size.
4.  **Hardware:** Database IOPS, RAM for cache.

### Detailed Example: URL Shortener
*   **Write:** 100M URLs/month ≈ 40 writes/sec.
*   **Read:** 100:1 ratio ≈ 4,000 reads/sec.
*   **Storage:** 5 Years.
    *   100M * 12 * 5 = 6 Billion URLs.
    *   Each record 500 Bytes.
    *   Total = 3 TB.
*   **Cache (20% Hot Rule):**
    *   Daily reads: 4000 * 86400 ≈ 350M.
    *   20% hot = 70M requests.
    *   Let's say 20% of unique URLs are hot.
    *   Cache Memory needed: fits in ~32-64GB RAM (Redis).

> ⚠️ Always round numbers (86,400 sec ≈ 100,000 sec). Interview is about the *process*, not calculator precision.

---

## Q22: Identifying Bottlenecks

**🔺 Advanced**

### Metrics to Check (In Order)
1.  **Database:** CPU, IOPS, Slow Query Log. (Most common bottleneck).
2.  **App CPU:** High utilization? (Inefficient code, serialization).
3.  **Memory/GC:** High GC frequency? (Allocations).
4.  **Network:** Latency, Bandwidth limits.
5.  **Disk I/O:** Logging too much?

### Tools (.NET)
*   **Observation:** OpenTelemetry, Jaeger, Grafana.
*   **Profiling:** dotTrace (CPU), dotMemory (Leaks), PerfView (Low level GC).
*   **Database:** `EXPLAIN ANALYZE` (Postgres), Query Store (SQL Server).

### Bottleneck Types
*   **CPU Bound:** Calculating hashes, compression, loops. -> Scale compute or optimize algo.
*   **I/O Bound:** Waiting for DB/Disk/Network. -> Async/Await, Caching, Batching.

---

## Q23: Back-Pressure in Async Systems

**🔺 Advanced**

### The Problem
Producer generates work faster than Consumer can process. Queue fills up → Memory explodes → Crash.

### Strategies
1.  **Buffer (Queue):** Good for temporary spikes. Not a fix for sustained overload.
2.  **Drop (Load Shedding):** If queue > 80% full, reject new requests (503).
3.  **Throttle (Flow Control):** Slow down the producer (TCP does this, Reactive Streams do this).
4.  **Scale:** Autoscaler detects queue depth and adds consumers.

### Implementation
*   **RabbitMQ:** Set `PrefetchCount` (don't overwhelm consumer).
*   **Channels:** `BoundedChannel` with `BoundedChannelFullMode.Wait` (blocks producer).
*   **API:** Return 429 Too Many Requests.

> ⚠️ Unbounded queues are a ticking time bomb. Always set a limit.

---

## Q24: Saga vs 2PC for Distributed Transactions

**🔺 Advanced**

### The Problem
Microservices have separate DBs. How to run a transaction across them?

### Two-Phase Commit (2PC)
*   **Coordinator** tells everyone "Prepare". If all say yes, "Commit".
*   **Pros:** Strong consistency (ACID).
*   **Cons:** Blocking locks. Slow. Coordinator is SPOF. **Avoid in microservices.**

### Saga Pattern
*   **Sequence of local transactions.**
*   Service A commits → Event → Service B commits.
*   **Failure:** Run **Compensating Transactions** (undo actions) in reverse order.
*   **Example:**
    *   Ordering: `CreateOrder` (Success)
    *   Payment: `ProcessPayment` (Failed)
    *   Compensation: `CancelOrder` (Undo Step 1)
*   **Pros:** Non-blocking, scalable.
*   **Cons:** Eventual consistency. Complex rollback logic.

### Orchestration vs Choreography
*   **Choreography:** Services talk to each other (Events). Hard to track flow.
*   **Orchestration:** Central "Process Manager" controls steps. Easier to manage complex flows (MassTransit State Machine).

---

## Q25: Consistency Models and When to Choose Each

**🔺 Advanced**

### Strong (Linearizable)
*   Everyone sees the same data at the same time.
*   **Cost:** High latency (Chatty coordination). Partition intolerant.
*   **Use for:** Bank Balances, Inventory prevent-oversell.

### Eventual
*   Updates propagate eventually. Reads may be stale.
*   **Cost:** Fast. Highly available.
*   **Use for:** Comments, Likes, Analytics, Search Indexes.

### Read-Your-Own-Writes (Session)
*   User sees their own updates immediately. Others might see stale.
*   **How:** Sticky session or pinning user to specific replica.
*   **Use for:** User Profile updates, Posting a status.

### Causal
*   If A causes B, B is seen after A. Unrelated events have no guarantee.
*   **Use for:** Chat threads.

> ⚠️ **CAP Theorem:** In a Partition (P), choose Availability (Eventual) or Consistency (Strong). You can't have both.

---

*End of Section 2 — Advanced Patterns*
