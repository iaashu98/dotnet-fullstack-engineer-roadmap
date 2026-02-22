# Section 1: System Design — Core Concepts

> **Part 1 of 4** — System Design (Backend-Focused) Interview Guide  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

### Basic (Q1–Q10)
1. [Approaching System Design Problems](#q1-approaching-system-design-problems)
2. [Horizontal vs Vertical Scaling](#q2-horizontal-vs-vertical-scaling)
3. [Load Balancers](#q3-load-balancers)
4. [SQL vs NoSQL](#q4-sql-vs-nosql)
5. [Database Sharding](#q5-database-sharding)
6. [CDN](#q6-cdn)
7. [API Gateway](#q7-api-gateway)
8. [Database Replication](#q8-database-replication)
9. [Message Queues](#q9-message-queues)
10. [Caching Strategies](#q10-caching-strategies)

### Intermediate (Q11–Q15)
11. [High-Scale Order Processing](#q11-design-a-high-scale-order-processing-system)
12. [Payment Workflow with Idempotency](#q12-design-a-payment-workflow-with-idempotency)
13. [Notification System](#q13-design-a-notification-system)
14. [File Upload Pipeline](#q14-design-a-file-upload-and-processing-pipeline)
15. [Rate-Limited Public API](#q15-design-a-rate-limited-public-api)

---

## Q1: Approaching System Design Problems

**🔹 Basic**

### The 5-Step Framework

**Step 1 - Clarify Requirements (3-5 minutes)**
*   **Functional:** What does the system do? Who uses it? What are the core features?
*   **Non-functional:** What is the expected scale? What latency is acceptable? What availability target (99.9%, 99.99%)? Is consistency or availability more important?

**Step 2 - Capacity Estimation (3-5 minutes)**
Estimate daily active users, requests per second, storage needs, bandwidth.
*   Example: 10M DAU, each makes 5 requests/day = 50M requests/day = ~578 RPS average, ~1200 RPS peak (2x).

**Step 3 - High-Level Design (10 minutes)**
Draw the major components: clients, load balancers, API servers, databases, caches, message queues. Show the data flow from request to response.

**Step 4 - Deep Dive (10-15 minutes)**
Pick 2-3 components the interviewer finds most interesting. Discuss database schema, caching strategy, partitioning, replication, failure handling.

**Step 5 - Address Bottlenecks and Trade-offs (5 minutes)**
Identify single points of failure. Discuss scaling strategies (horizontal vs vertical). Mention monitoring, alerting, and operational concerns.

### Summary Table
| Step | Time | Focus |
|------|------|-------|
| **1. Clarify Requirements** | 3-5 min | Functional + non-functional (scale, latency, consistency) |
| **2. Capacity Estimation** | 3-5 min | DAU → RPS, storage, bandwidth |
| **3. High-Level Design** | 10 min | Components + data flow diagram |
| **4. Deep Dive** | 10-15 min | 2-3 components the interviewer picks |
| **5. Bottlenecks & Trade-offs** | 5 min | SPOFs, scaling, monitoring |

> ⚠️ **Common Mistakes:** Jumping straight into the solution. Not doing capacity estimation. Over-engineering for unmatched scale. Ignoring failure scenarios.

---

## Q2: Horizontal vs Vertical Scaling

**🔹 Basic**

### Vertical Scaling (Scale Up)
Add more CPU, RAM, or disk to a single server.
*   **Example:** Moving from a 4-core 16GB VM to a 16-core 64GB VM.
*   **Pros:** Simple, no code changes, no distributed system complexity.
*   **Cons:** Hard upper limit, single point of failure (SPOF).
*   **Use when:** Early stage, simple workloads, databases that are hard to shard.

### Horizontal Scaling (Scale Out)
Add more servers behind a load balancer.
*   **Example:** Going from 2 API servers to 10 API servers.
*   **Pros:** Unlimited scale, better fault tolerance, cost-effective.
*   **Cons:** Requires stateless design, distributed complexity, operational overhead.
*   **Use when:** Web/API tier, read-heavy workloads, microservices.

### .NET Context
*   **ASP.NET Core:** Inherently stateless if you avoid in-memory session (use Redis).
*   **Databases:** SQL Server/PostgreSQL support read replicas.
*   **Hosting:** Use Kubernetes or Azure App Service for easy horizontal scaling.

| Aspect | Vertical (Scale Up) | Horizontal (Scale Out) |
|--------|-------------------|----------------------|
| **What** | Bigger server | More servers |
| **Pros** | Simple, no code changes | Unlimited scale, fault tolerant |
| **Cons** | Hard upper limit, SPOF | Stateless required, distributed complexity |

> ⚠️ "Just add more servers" without addressing state management breaks horizontal scaling.

---

## Q3: Load Balancers

**🔹 Basic**

### Function
Distributes incoming traffic across multiple backend servers to ensure no single server is overwhelmed.

### Types
*   **Layer 4 (Transport):** Routes based on IP and TCP port. Faster, no inspection. (e.g., AWS NLB).
*   **Layer 7 (Application):** Routes based on HTTP headers, URL path, cookies. Smarter. (e.g., AWS ALB, NGINX).

### Algorithms
*   **Round Robin:** Sequential distribution. Simple.
*   **Weighted Round Robin:** Assign weights based on server capacity.
*   **Least Connections:** Route to server with fewest active connections. Good for long-lived connections (WebSockets).
*   **IP Hash:** Hash client IP to sticky-route to same server.
*   **Random:** Pick random server. Effective at scale.

### Health Checks
Load balancers must ping backends (`GET /health`). If a server fails, it's removed from the pool.
In ASP.NET Core: `AddHealthChecks()` and `MapHealthChecks("/health")`.

> ⚠️ A load balancer doesn't guarantee zero downtime if all backends are unhealthy.

---

## Q4: SQL vs NoSQL

**🔹 Basic**

### SQL (Relational)
*   **Examples:** PostgreSQL, SQL Server, MySQL.
*   **Traits:** Schema-enforced, ACID-compliant, strong consistency.
*   **Best for:** Transactional systems, financial data, complex queries with joins.
*   **Scaling:** Vertical primarily. Horizontal via read replicas.

### NoSQL
*   **Document:** MongoDB. (Schema-flexible).
*   **Key-Value:** Redis, DynamoDB. (Fast lookups).
*   **Column-Family:** Cassandra. (High write throughput).
*   **Graph:** Neo4j. (Relationships).

### Decision Framework
*   **Use SQL when:** ACID needed, complex joins, data integrity is paramount.
*   **Use NoSQL when:** Schema evolves rapidly, massive write throughput, horizontal scale is critical.
*   **In Practice:** Use both. SQL for source of truth, Redis/NoSQL for read cache.

| SQL (Relational) | NoSQL |
|-----------------|-------|
| PostgreSQL, SQL Server | Document (MongoDB), KV (Redis), Column (Cassandra) |
| ACID, strong consistency | Schema-flexible, horizontal scale |
| Complex joins, transactions | Denormalized, massive write throughput |

---

## Q5: Database Sharding

**🔹 Basic**

### Definition
Splitting a large database into smaller pieces (shards), each holding a subset of data.

### Strategies
*   **Range-based:** Shard by ID range (1-1M). Simple, but creates hotspots.
*   **Hash-based:** `hash(key) % N`. Even distribution, but range queries are costly.
*   **Directory-based:** Lookup service maps key to shard. Flexible, but directory is SPOF.
*   **Geographic:** Shard by region (US users → US shard). Good for data residency.

### Challenges
*   **Cross-shard queries:** Joining across shards is expensive.
*   **Rebalancing:** Moving data when adding a shard is complex.
*   **Distributed transactions:** ACID across shards requires 2PC or Saga.
*   **Hotspots:** One massive tenant can overload a shard.

### Capacity Example
`1B rows × 1KB = 1TB`
Single PostgreSQL handles ~500GB comfortably. You need 2-3 shards.

> ⚠️ **Shard too early** = enormous complexity. Don't shard until you absolutely have to.

---

## Q6: CDN

**🔹 Basic**

### How It Works
A geographically distributed network of servers that cache content close to the user.
1.  User requests asset.
2.  CDN Edge checks cache.
3.  **Hit:** Serve immediately (10-30ms).
4.  **Miss:** Fetch from Origin, cache it, then serve.

### Cache Invalidation
*   **Time-based (TTL):** Refresh after expiry (e.g., 24h).
*   **Versioning:** `app.v2.js`. New URL forces new fetch.
*   **Purge API:** Manually remove file.

### Performance Impact
Reduces origin load by **60-90%** for static content. Latency drops from 200ms+ (cross-ocean) to <30ms (local edge).

> ⚠️ Never cache authenticated/personal content on CDN without careful private cache headers.

---

## Q7: API Gateway

**🔹 Basic**

### Responsibilities
*   **Routing:** Map requests to microservices.
*   **Auth:** Terminate SSL, validate JWT/API Keys.
*   **Rate Limiting:** Protect backends.
*   **Transformation:** Protocol conversion (REST → gRPC).

### Options in .NET
*   **Ocelot:** Lightweight, .NET-native.
*   **YARP:** Microsoft's high-performance reverse proxy.
*   **Azure API Management:** Enterprise, managed.
*   **Kong/Envoy:** Sidecar/K8s native.

### BFF Pattern (Backend for Frontend)
Create separate gateways for Web, Mobile, Third-Party. Tailor specific APIs for specific clients to avoid over-fetching.

> ⚠️ Keep logic out of the gateway. It should be a thin routing layer.

---

## Q8: Database Replication

**🔹 Basic**

### Types
*   **Single-Leader (Master-Slave):** One primary (writes), multiple replicas (reads).
    *   *Async:* Fast, risk of data loss on failover.
    *   *Sync:* Safe, slower writes.
*   **Multi-Leader:** Multiple primaries. Good for multi-region. Hard conflict resolution.
*   **Leaderless (Quorum):** Dynamo-style. `W + R > N` guarantees consistency.

| Type | Writes | Reads | Challenge |
|------|--------|-------|-----------|
| **Single-Leader** | 1 primary | N replicas | Replication lag |
| **Multi-Leader** | N leaders | N nodes | Write conflicts |
| **Leaderless** | Any node | Any node | Tunable consistency |

> ⚠️ Replication ≠ Backup. `DROP TABLE` propagates to replicas instantly.

---

## Q9: Message Queues

**🔹 Basic**

### Benefits
*   **Decoupling:** Producers don't know consumers.
*   **Resilience:** Buffer messages if consumer is down.
*   **Load Leveling:** Flatten traffic spikes.
*   **Async Processing:** Offload heavy tasks.

### Technologies
*   **RabbitMQ:** Complex routing, AMQP, strong reliability.
*   **Azure Service Bus:** Enterprise, transactions, sessions.
*   **Kafka:** High throughput event streaming log.
*   **SQS:** Simple, serverless, at-least-once.

### .NET Ecosystem
*   **MassTransit:** Excellent abstraction for Rabbit/ASB/SQS.
*   **NServiceBus:** Enterprise-grade messaging framework.

> ⚠️ Handle **poison messages** (DLQ). Ensure consumers are **idempotent**.

---

## Q10: Caching Strategies

**🔹 Basic**

### Strategies
*   **Cache-Aside (Lazy):** App checks cache. If miss, load from DB, write to cache.
*   **Write-Through:** Write to cache and DB synchronously.
*   **Write-Behind:** Write to cache, async flush to DB (risk of data loss).
*   **Read-Through:** Cache transparently loads from DB on miss.

### Invalidation
*   **TTL:** Expire data after time.
*   **Event-based:** Pub/sub event invalidates key on change.

### .NET
*   `IMemoryCache`: In-process.
*   `IDistributedCache`: Redis/SQL.
*   Output Caching: Response caching.

> ⚠️ **Thundering Herd:** When a hot key expires, thousands of requests hit DB at once. Use locking or probabilistic early expiration.

---

## Q11: Design a High-Scale Order Processing System

**🔸 Intermediate**

### Requirements Analysis
*   **Scale:** 1M orders/day (~12/sec avg, ~50/sec peak).
*   **SLA:** Order placement < 2 seconds. No data loss.
*   **Capacity:** 1M orders * 2KB = 2GB/day.

### Architecture
`Client → API Gateway → Order Service → Message Queue → Payment Service`

### Order Flow (Async)
1.  **User submits order:** Order Service validates.
2.  **Soft Reserve:** Reserve inventory (logical lock).
3.  **Persist:** Write Order to DB (Status: `PENDING`).
4.  **Publish:** `OrderCreated` event to queue.
5.  **Return:** 202 Accepted to user immediately.
6.  **Payment:** Payment Service consumes event → calls Gateway.
7.  **Finalize:**
    *   *Success:* Publish `PaymentCompleted` → Inventory Service hard-deducts → Notification Service emails.
    *   *Failure:* Publish `PaymentFailed` → Inventory releases reservation (Saga compensation).

### Database Design
*   **Orders:** `OrderId (PK), UserId, Status, Total, CreatedAt`.
*   **OrderItems:** `ItemId (PK), OrderId (FK), ProductId, Qty`.
*   **Indexes:** `UserId`, `Status`.

### Failure Handling
*   **Idempotency:** Unique `OrderId` prevents double processing.
*   **Saga Pattern:** Distributed transaction management via events/compensation.
*   **DLQ:** Failed messages go to Dead Letter Queue for manual review.
*   **Retry:** Exponential backoff for transient failures.

### Bottlenecks
*   **Inventory Hotspots:** Flash sales on 1 item. Use Redis counters for inventory decrements, reconcile with DB async.

---

## Q12: Design a Payment Workflow with Idempotency

**🔸 Intermediate**

### The Problem
Network timeout after sending "Pay" request. User clicks again. Without idempotency, user is charged twice.

### Idempotency Key Design
Client generates a unique key (UUID) for the payment intent.
Header: `Idempotency-Key: abc-123`.

### Implementation Flow
1.  **Check Store:** Check Redis/DB for `IdempotencyKey`.
2.  **If Exists (Completed):** Return stored response immediately.
3.  **If Exists (In Progress):** Return 409 Conflict.
4.  **If New:** Insert `IdempotencyKey` (Status: `IN_PROGRESS`).
5.  **Process:** Call Stripe/Gateway.
6.  **Update:** Set Status to `COMPLETED` and store response.
7.  **Return:** Send response to client.

### Edge Cases
*   **Gateway Timeout:** If you don't know if Stripe accepted it, use Stripe's own idempotency key feature (pass your key to them).
*   **Partial Failure:** Gateway success but DB update failed? Use **Outbox Pattern** (save status + event in one DB transaction).

> ⚠️ Do not use `OrderId` as the key. One order might have multiple payment attempts (retry with new card).

---

## Q13: Design a Notification System

**🔸 Intermediate**

### Requirements
*   **Scale:** 10M users, 30M notifications/day.
*   **Channels:** Email, SMS, Push.
*   **Features:** Preferences, Templates, Rate Limiting.

### Architecture
`Trigger → Notification Service → Queue → Channel Workers (Email/SMS/Push)`

### Core Components
1.  **Preference Check:** Check Redis (`user:123:prefs`) before sending. Respect opt-outs.
2.  **Template Engine:** Render message (`"Hi {name}..."`).
3.  **Routing:** Push to `email-queue`, `sms-queue`, etc.
4.  **Workers:** Consume queue, call SendGrid/Twilio/FCM.
5.  **Deduplication:** Hash `(userId + templateId + data)` to prevent duplicate sends.

### Rate Limiting
Prevent spamming users. Max 5/hour.
Use Redis Sliding Window counter.

### Priority Queues
*   **High:** OTPs, Password Resets (immediate delivery).
*   **Low:** Marketing emails (can lag).
Workers poll High queue more frequently.

---

## Q14: Design a File Upload and Processing Pipeline

**🔸 Intermediate**

### Requirements
*   **Files:** Images, Videos, PDFs (up to 500MB).
*   **Process:** Virus scan, Resize, Transcode.
*   **Scale:** 10K uploads/day.

### Pre-Signed URL Architecture (The "Right" Way)
Don't upload to API server (bottleneck).
1.  Client requests upload URL from API.
2.  API generates **Pre-Signed URL** (S3/Azure SAS) with short TTL.
3.  Client uploads **directly** to S3/Blob Storage.
4.  Storage triggers **Event** (S3 Notification) → Queue.

### Processing Pipeline
1.  **Queue Consumed:** Worker receives "New File" event.
2.  **Virus Scan:** Stream scan (ClamAV). Quarantine if bad.
3.  **Process:** Resize image / Transcode video (FFmpeg).
4.  **Store:** Save to "Processed" bucket.
5.  **CDN:** Serve from Processed bucket.

### Reliability
*   **Multipart Upload:** Break large files into chunks. Retry individual chunks on fail.
*   **Security:** Validate magic bytes (headers), not just extensions.

---

## Q15: Design a Rate-Limited Public API

**🔸 Intermediate**

### Algorithms
*   **Fixed Window:** Count per minute. Simple. Issue: spikes at window boundary.
*   **Sliding Window Log:** Accurate timestamps. High memory.
*   **Token Bucket:** Tokens refill at rate. Allows bursts. Used by AWS.
*   **Leaky Bucket:** Constant output rate. Smooths traffic.

### Implementation (.NET)
Use `AddRateLimiter` (ASP.NET Core 7+) or Redis for distributed limiting.

### Redis Implementation (Distributed)
*   **Key:** `ratelimit:user:123`
*   **Logic (Lua Script):** Check count, increment, expire.
*   **Headers:** Return `X-RateLimit-Limit`, `X-RateLimit-Remaining`, `Retry-After`.

### Architecture level
*   **Gateway:** Rate limit by IP (DDoS protection).
*   **App:** Rate limit by User/Tenant (Business logic quotas).

| Algorithm | How | Trade-off |
|-----------|-----|-----------|
| **Fixed Window** | Count per time window | Boundary burst issue |
| **Sliding Window** | Weighted previous + current | Good accuracy/memory balance |
| **Token Bucket** | Tokens refill at fixed rate | Burst + sustained rate |

> ⚠️ Always return 429 status code with `Retry-After`.

---

*End of Section 1 — Core Concepts*
