INTERVIEW PREP - SYSTEM DESIGN (BACKEND-FOCUSED) - PART 3
FOR SENIOR .NET DEVELOPER (6 YEARS EXPERIENCE)
==========================================================================

CONTINUED FROM PART 2


SECTION 4: SCENARIO-BASED QUESTIONS
==========================================================================


Q26. Scenario: Your e-commerce platform is experiencing a flash sale. Orders spike from 50/sec to 5000/sec in 10 seconds. How do you handle this?

Answer:

Immediate Impact Analysis:
API servers: If each server handles 500 req/sec and you have 5 servers, your capacity is 2500 req/sec. You are 2x over capacity.
Database: 5000 writes/sec on a single PostgreSQL instance with complex transactions will cause lock contention and connection pool exhaustion.
Payment gateway: External gateway (Stripe) has its own rate limits. Hitting their limit causes payment failures.
Inventory: Hot product gets 5000 concurrent reservation attempts. Row-level locking on inventory table creates a massive bottleneck.

Short-term Mitigations (already deployed):

1. Queue-based Order Processing:
Do not process orders synchronously. Accept the order, put it in a queue, return immediately with a pending status.
Queue acts as a buffer. 5000 orders/sec go into the queue, consumers process at their sustainable rate (say 500/sec).
User sees "Order received, processing..." instead of a timeout or error.

2. Inventory Counter in Redis:
Move inventory count to Redis (atomic DECR). Check Redis before even enqueueing the order.
Redis handles 100K+ operations/sec on a single node.
If Redis count hits 0, immediately return "Sold Out" without touching the database.
Periodically reconcile Redis count with the database.

3. Auto-scaling:
Kubernetes HPA scales API pods based on CPU/memory or custom metrics (queue depth, request rate).
Pre-scale before the sale starts. If you know the sale is at 2pm, scale up at 1:45pm. Auto-scaling takes 30-60 seconds, which is too slow for a 10-second spike.

4. Rate Limiting per User:
Prevent bots. Limit each user/IP to 1 order per product per minute during flash sale.
Use Redis sliding window counter.

5. Waiting Room / Virtual Queue:
If demand exceeds capacity, put users in a virtual queue before they can even access the checkout page.
Assign each user a position. Let them in at a controlled rate.
Cloudflare Waiting Room or build your own with a token-based entry system.

Database Protection:
Use optimistic concurrency on inventory. Read the version, attempt update, retry if version conflict.
Batch writes. Instead of 5000 individual INSERTs, batch 100 orders per transaction.
Use a write-ahead approach: write orders to an append-only log (Kafka), then drain to the database at a controlled rate.

Post-Sale Reconciliation:
Some orders may have been accepted but inventory was actually exhausted (race condition in Redis).
Run a reconciliation job after the sale. Cancel excess orders, refund payments, notify users.
This is a trade-off: accept slight over-selling to maintain throughput vs strict accuracy with lower throughput.

Failure Scenario:
Worst case: Redis goes down during the flash sale.
Fallback: Database-level inventory check with pessimistic locking. Much slower but correct.
Circuit breaker: If the inventory service fails, return "try again later" instead of allowing unbounded orders.

Common Mistake:
Not pre-scaling. Auto-scaling is too slow for sudden spikes.
Trusting that "the cloud will handle it" without capacity planning.
Not implementing a virtual queue. Allowing all traffic to hit the backend simultaneously.

Follow-up Questions:
How do you prevent one user from buying all the stock? (rate limit + max quantity per order)
How do you handle the case where a user is in the queue but the item sells out?
How would you communicate real-time inventory levels to the frontend?


Q27. Scenario: Your payment service processed a charge to a customer twice. How do you design the system to prevent this and how do you handle it when it happens?

Answer:

Root Cause Analysis:
The most common cause of double-charging is retry logic without idempotency.
Client sends payment request. Server processes it but the response times out (network issue). Client retries. Server processes it again. Customer is charged twice.
Alternatively: message queue delivers PaymentRequested event twice (at-least-once delivery). Consumer processes both.

Prevention: Idempotency Design

At the API Level:
Client generates an idempotency key (UUID v4) for each payment intent.
Sent as header: Idempotency-Key: uuid-here.
Server checks an idempotency store (Redis key with 24h TTL, or database table with unique constraint).
If key exists and status is COMPLETED: return the stored response.
If key exists and status is IN_PROGRESS: return 409 (already processing).
If key does not exist: create entry with IN_PROGRESS, proceed with payment.

At the Message Consumer Level:
Use the orderId + payment attempt number as a deduplication key.
Check: SELECT 1 FROM payments WHERE order_id = X AND attempt = Y.
If exists, skip processing.
MassTransit provides built-in message deduplication using InMemoryOutbox or transactional outbox.

At the Payment Gateway Level:
Most gateways (Stripe, Adyen) support their own idempotency keys.
Always pass your idempotency key to the gateway API. Stripe returns the original result for duplicate requests.

Handling a Double Charge After It Happens:

Step 1: Detection
Reconciliation job runs every hour. Compares payment records in your database with gateway records (Stripe transactions).
Detects duplicates: same customer, same amount, same time window, same order.
Alert operations team immediately.

Step 2: Automatic Refund
If the duplicate is clear (same idempotency key processed twice), trigger an automatic refund for the duplicate charge.
Log the refund with full audit trail: why it happened, when detected, when refunded.

Step 3: Customer Communication
Send a proactive notification to the customer: "We detected a duplicate charge. A refund of $X has been initiated. It will reflect in 3-5 business days."
Do not wait for the customer to complain. Proactive communication builds trust.

Step 4: Root Cause Fix
Investigate why the idempotency check failed. Was it a race condition? Was the idempotency store unavailable?
Add monitoring: alert if any idempotency key is used more than once.

System Design for Prevention:

Payment Request -> [Idempotency Check (Redis)] -> [Acquire Distributed Lock] -> [Call Gateway] -> [Record Result] -> [Release Lock]

The distributed lock (using Redis RedLock or database row lock) prevents concurrent processing of the same idempotency key.
Without the lock: two servers check Redis simultaneously, both see "not exists", both process the payment.
With the lock: first server acquires lock, second server waits or gets rejected.

Common Mistake:
Using orderId as the idempotency key. One order can have multiple payment attempts (first declined, second approved). Each attempt needs its own key.
Not handling the gap between "payment processed at gateway" and "recorded in database." If the DB write fails, the payment exists at the gateway but not in your records.
Not setting TTL on idempotency keys. They accumulate forever, wasting storage.

Follow-up Questions:
How do you handle partial refunds?
What if the gateway is down and you cannot determine if the charge went through?
How do you design a reconciliation system between your payment records and the gateway?


Q28. Scenario: Your notification system is sending duplicate notifications to users. Some users receive the same email 3-4 times. Diagnose and fix.

Answer:

Potential Root Causes:

1. At-least-once delivery in the message queue:
RabbitMQ or Kafka delivers the same message multiple times (consumer crashed after processing but before acknowledging).
Fix: Make notification sending idempotent. Before sending, check a deduplication store.
Dedup key: hash(userId + notificationType + templateId + timestamp_rounded_to_minute).
Store in Redis with 1-hour TTL.

2. Multiple consumers processing the same message:
If the queue has competing consumers and message acknowledgment is not configured correctly, two consumers might process the same message.
Fix: Ensure proper consumer group configuration. In RabbitMQ, use exclusive consumers or proper prefetch settings.

3. Retry logic without deduplication:
Notification worker sends email via SendGrid. SendGrid returns 500 (temporary error). Worker retries. But the first attempt actually succeeded (the 500 was a response timeout, not a failure). User gets two emails.
Fix: Check delivery status before retrying. Query SendGrid API for the message status. If "delivered," do not retry.

4. Multiple event sources triggering the same notification:
OrderConfirmed event fires. Both OrderService and InventoryService publish similar events (status change to "confirmed"). Notification service handles both and sends two emails.
Fix: Centralize notification triggers. Use a single canonical event for each notification type. Or deduplicate at the notification service level.

5. Bug in event publishing:
A bug causes the OrderConfirmed event to be published twice (e.g., retry in the publisher without idempotency).
Fix: Use outbox pattern for event publishing. Events are written to an outbox table in the same database transaction as the state change. A separate process reads the outbox and publishes events. Even if the process crashes, it republishes the same events, which are deduplicated by consumers.

Comprehensive Fix:

Layer 1 - Producer deduplication:
Use outbox pattern. Events are published exactly once.

Layer 2 - Consumer deduplication:
Before processing a notification request, check: has this exact notification been sent?
Use Redis: SETNX notification:dedup:{hash} with TTL.
If key already exists, skip processing.

Layer 3 - Channel provider deduplication:
Some email providers support message-id deduplication. Set a unique message-id header.
If using SendGrid: set a custom "unique_args" field for deduplication.

Layer 4 - Rate limiting per user:
Even if deduplication fails, rate limit: max 1 notification of each type per user per 5 minutes.
This is the safety net.

Monitoring:
Track notifications sent per user per hour. Alert if any user receives more than N notifications.
Track dedup hit rate. If it is high, there is a systematic issue upstream.
Dashboard showing notification volume by type, channel, and status.

Common Mistake:
Not implementing any deduplication layer. Relying entirely on the message queue's delivery guarantees is insufficient.
Deduplicating based on message ID only. The same logical notification can arrive as different messages.
Not rate limiting. Even with deduplication, bugs can cause floods. Rate limiting is the last line of defense.

Follow-up Questions:
How would you handle the case where a notification must be resent (e.g., user requests "resend confirmation")?
How do you track notification delivery end-to-end?
What is the outbox pattern and how does it prevent duplicate events?


Q29. Scenario: Your system uses Redis as a cache. Redis goes down. What happens and how do you handle it?

Answer:

Immediate Impact:
All cache reads fail. Every request now hits the database directly.
If 90% of requests were served from cache, database load increases 10x instantly.
Database connection pool exhausts. Queries slow down. Timeouts cascade.
API response time jumps from 50ms to 500ms or higher. Users experience degraded performance.

This is called "Cache Avalanche" or "Stampede."

Handling Strategy:

1. Graceful Degradation:
Catch Redis exceptions. Do not let a cache failure crash the request.
Fall back to the database. The request is slower but still functional.
In .NET: Wrap IDistributedCache calls in try-catch. On failure, proceed without cache.

2. Local In-Memory Cache (L1) as Fallback:
If Redis is down, fall back to IMemoryCache.
L1 cache is per-server and not shared, but it prevents every request from hitting the database.
Data may be inconsistent across servers, but it is better than overwhelming the database.

3. Circuit Breaker on Redis:
Use Polly circuit breaker. After N consecutive Redis failures, "open" the circuit.
While circuit is open, skip Redis entirely and go to database/L1 cache.
Periodically "half-open" the circuit to check if Redis is back.
This avoids the overhead of failed Redis calls (connection timeouts) on every request.

4. Database Protection:
Use connection pooling with a strict maximum (e.g., 100 connections).
Implement request queuing or shedding at the API level. If database is overwhelmed, return 503 for non-critical requests.
Use read replicas to distribute the sudden read load.

5. Cache Warming on Recovery:
When Redis comes back, it is empty. The first wave of requests will all be cache misses.
Proactively warm the cache: run a background job that pre-populates the top 1000 most accessed items.
Implement staggered TTLs: randomize TTL between 10-20 minutes instead of all items expiring at exactly 15 minutes. This prevents synchronized cache misses.

6. Redis High Availability:
Redis Sentinel: Monitors Redis master. If master fails, promotes a replica to master. Clients are redirected.
Redis Cluster: Data is sharded across multiple nodes. If one node fails, its replica takes over.
Managed Redis (Azure Cache for Redis, AWS ElastiCache): Built-in HA, automatic failover.

Prevention:
Deploy Redis with replication (1 master + 2 replicas minimum for production).
Use Redis Cluster for data larger than single-node memory.
Monitor Redis health: memory usage, connection count, eviction rate, replication lag.
Alert on: memory usage above 80%, eviction rate above 0, replication lag above 1 second.
Set maxmemory-policy to allkeys-lru to gracefully evict when memory is full rather than rejecting writes.

Common Mistake:
Not handling Redis failure at all. A single dependency failure should not bring down the entire system.
Using Redis as a primary data store without persistence. Redis with no persistence loses all data on restart.
Not implementing circuit breaker. Repeated failed Redis calls with connection timeouts add latency to every request.

Follow-up Questions:
What is the difference between Redis Sentinel and Redis Cluster?
How do you implement cache warming without overwhelming the database?
What is the difference between cache avalanche, cache stampede, and cache penetration?


Q30. Scenario: You need to migrate a monolithic .NET application to microservices. What is your strategy?

Answer:

Important Disclaimer:
Do not migrate to microservices because it is trendy. Migrate because you have a specific problem that microservices solve: independent scaling, independent deployments, team autonomy, technology heterogeneity.

Assessment Phase:
Identify bounded contexts in the monolith using Domain-Driven Design (DDD).
Map the codebase to these contexts. Which modules have tight coupling? Which are independently deployable?
Identify the "seams" - places where the monolith can be split with minimal refactoring.
Assess the team's readiness. Microservices require DevOps maturity (CI/CD, monitoring, container orchestration).

Strategy: Strangler Fig Pattern:

The Strangler Fig pattern incrementally replaces parts of the monolith with microservices. The monolith and microservices coexist during the migration.

Step 1 - Build the Edge:
Deploy an API Gateway in front of the monolith.
All traffic goes through the gateway to the monolith initially. Nothing changes for users.
This gives you the routing capability to redirect specific endpoints to new services later.

Step 2 - Extract the First Service:
Pick a bounded context that is: well-understood, has clear boundaries, is not too tightly coupled.
Example: Notification Service. It has clear inputs (user + template + channel), no complex joins with other domains.
Build the new service independently. Deploy it alongside the monolith.
Route notification-related API calls from the gateway to the new service.
Remove the notification code from the monolith.

Step 3 - Handle Data:
Data separation is the hardest part. The monolith has one big database. Each microservice needs its own.
Phase 1: New service reads from the monolith's database (shared database, temporary).
Phase 2: New service gets its own database. Data is synced via events or change data capture (CDC).
Phase 3: Monolith stops using the migrated tables.

Step 4 - Introduce Async Communication:
Services communicate via message queues (RabbitMQ, Azure Service Bus) for async operations.
Synchronous HTTP calls between services create temporal coupling.
Use events for eventual consistency: when an order is created, publish OrderCreated event. Notification service listens and sends email.

Step 5 - Iterate:
Extract the next bounded context. Repeat the process.
Each extraction should take weeks, not months. If it takes months, the scope is too large.
Typical order: Start with peripheral services (notifications, file processing), then core domains (orders, inventory, payments).

Infrastructure Requirements:
Container orchestration: Kubernetes or Azure Container Apps.
CI/CD: Each service has its own pipeline. Independent builds, tests, deployments.
Observability: Distributed tracing (OpenTelemetry), centralized logging (ELK, Seq), metrics (Prometheus/Grafana).
Service discovery: Kubernetes DNS, Consul, or environment-based configuration.

Anti-patterns to Avoid:
Distributed monolith: Splitting into services but keeping tight synchronous coupling. Worse than a monolith.
Shared database: All services using the same database. This is not microservices; it is a distributed monolith.
Big bang migration: Trying to rewrite everything at once. This always fails for non-trivial systems.
Nano-services: Splitting too finely. Each service has too little functionality, creating excessive inter-service communication.

Common Mistake:
Starting the migration without proper observability. You cannot manage microservices without distributed tracing and centralized logging.
Not separating databases early enough. Shared database becomes the bottleneck of the migration.
Underestimating the operational complexity. Running 20 microservices requires significantly more DevOps effort than a single monolith.

Follow-up Questions:
How do you handle transactions that span multiple services during migration?
How do you handle shared libraries between services?
What is the Strangler Fig pattern and why is it preferred over a big-bang rewrite?


Q31. Scenario: Your API response times have degraded from 100ms to 2 seconds over the past week. How do you diagnose?

Answer:

Systematic Diagnosis Approach:

Step 1 - Characterize the Problem (5 minutes):
Is it all endpoints or specific ones? Check per-endpoint latency metrics.
Is it all users or specific users? Check per-user/per-region latency.
Is it constant or intermittent? Check if latency spikes correlate with traffic spikes.
When did it start? Check deployment history. Was there a release in the past week?

Step 2 - Check the Obvious (10 minutes):
Recent deployments: Was code deployed that introduced a slow query, missing index, or new external call?
Infrastructure changes: Was a database scaled down? Was a Redis instance changed? Were Kubernetes resource limits adjusted?
Traffic changes: Has traffic increased 10x due to a marketing campaign?

Step 3 - Distributed Tracing (15 minutes):
Look at the trace for a slow request. Identify which service/operation is consuming the time.
Typical trace breakdown: API -> Database (80ms) -> External API (500ms) -> Redis (2ms).
If database time increased from 5ms to 500ms, the problem is in the database.
If a new external call was added, that is the culprit.

Step 4 - Database Investigation:
Check slow query log. Are there new slow queries?
Check pg_stat_statements (PostgreSQL) or Query Store (SQL Server). Look for queries with increased execution time.
Check for missing indexes. A table grew from 1M rows to 10M rows, and a previously fast query now does a sequential scan.
Check for lock contention. Long-running transactions blocking other queries.
Check connection pool usage. If all connections are in use, queries wait in the pool queue.

Step 5 - Application Profiling:
Attach a profiler (dotTrace, Application Insights profiler).
Look for hot methods: serialization, regex, reflection, large object allocations.
Check for thread pool starvation: too many blocking calls exhausting the thread pool. In .NET, this manifests as all threads being busy with synchronous I/O.
Check for GC pressure: large object allocations causing Gen2 garbage collections, which are stop-the-world.

Step 6 - Infrastructure Check:
CPU and memory utilization of all services. Is any service CPU-bound?
Network latency between services. Has a network configuration changed?
Disk I/O on database servers. Is the database hitting disk instead of serving from memory?
DNS resolution. Slow DNS can add 50-200ms per request.

Common Root Causes:
1. Missing database index after a migration added new query patterns.
2. N+1 query problem introduced by a new feature (loading related entities in a loop).
3. External API becoming slow (third-party service degradation).
4. Memory leak causing increased GC pauses over time.
5. Connection pool exhaustion due to leaked connections (not disposing DbContext).
6. Thread pool starvation from blocking async code (calling .Result or .Wait() on async methods).

Resolution:
Depends on root cause. Fix the slow query (add index). Remove the blocking call (use await). Increase connection pool size (and fix the leak). Add caching for slow external calls. Scale the bottleneck component.

Post-Incident:
Document the root cause and fix.
Add monitoring for the specific metric that would have detected this earlier.
Add alerts for latency degradation (p99 > 500ms for 5 minutes).

Common Mistake:
Guessing the root cause without data. Always measure first.
Only looking at average latency. Average can be misleading. Check p50, p95, p99 percentiles.
Restarting servers as the first step. This may temporarily fix the symptom but not the root cause.

Follow-up Questions:
How would you set up alerting to catch this earlier?
What is the difference between p50, p95, and p99 latency?
How do you detect thread pool starvation in .NET?


Q32. Scenario: You are designing a multi-tenant SaaS platform. How do you handle data isolation, performance isolation, and tenant-specific configurations?

Answer:

Data Isolation Strategies:

1. Database per Tenant:
Each tenant has their own database instance.
Pros: Complete isolation, easy to meet compliance requirements (data residency), tenant-specific backups and restore.
Cons: Expensive at scale (1000 tenants = 1000 databases). Schema migrations must be applied to all databases. Connection management is complex.
Use when: Small number of high-value tenants (enterprise SaaS). Strict compliance requirements.

2. Schema per Tenant:
Shared database server, separate schema per tenant.
Pros: Better resource utilization than database-per-tenant. Still provides logical isolation.
Cons: Still has scalability limits. Schema migrations across 1000 schemas is complex.
Use when: Medium number of tenants with moderate isolation needs.

3. Shared Database with Tenant Column:
All tenants share the same tables. Each row has a TenantId column.
Pros: Simple, efficient, easy to manage. Single schema migration applies to all tenants.
Cons: Risk of data leakage (missing WHERE TenantId = X). No physical isolation. Noisy neighbor problem.
Use when: Large number of tenants (10K+) with basic isolation needs.

In .NET Implementation:
Use EF Core global query filters: modelBuilder.Entity<Order>().HasQueryFilter(o => o.TenantId == currentTenantId).
This automatically adds WHERE TenantId = X to every query. Prevents accidental cross-tenant data access.
TenantId comes from the authenticated user's claims or a tenant resolution middleware.

Performance Isolation:
Noisy Neighbor Problem: One tenant with heavy usage degrades performance for all tenants.
Solutions:
Per-tenant rate limiting: Each tenant has request limits based on their plan.
Per-tenant resource quotas: Database connection pool limits per tenant.
Dedicated compute for premium tenants: Large tenants get their own API server instances or database replicas.
Queue isolation: Separate message queues for different tenant tiers. Premium tenants have dedicated consumers.

Tenant-Specific Configuration:
Feature flags per tenant: Tenant A gets feature X, Tenant B does not.
Configuration hierarchy: Default config -> Plan-level config -> Tenant-specific overrides.
Store in database or configuration service. Cache in Redis with per-tenant keys.
Example: tenant:123:config -> {maxUsers: 100, storageGB: 50, features: ["advancedReporting", "apiAccess"]}.

Tenant Resolution:
How to determine which tenant a request belongs to:
Subdomain: tenant1.app.com -> TenantId from subdomain.
Header: X-Tenant-Id header (for API clients).
Path: /api/tenants/{tenantId}/orders.
JWT claim: TenantId embedded in the authentication token.
Subdomain is the most common for web applications.

Common Mistake:
Not implementing query filters at the ORM level. Relying on developers to remember WHERE TenantId = X in every query.
Not testing for cross-tenant data leakage. This is a critical security issue. Automated tests should verify that Tenant A cannot see Tenant B's data.
Over-isolating when it is not needed. Database-per-tenant for 10,000 small tenants is wasteful.

Follow-up Questions:
How do you handle tenant onboarding and offboarding?
How do you handle database migrations in a multi-tenant system?
How do you implement tenant-specific feature flags?


SECTION 5: RAPID FIRE
==========================================================================


Q33. What is the difference between synchronous and asynchronous communication in microservices?

Answer:
Synchronous: Service A calls Service B via HTTP/gRPC and waits for the response. Tightly coupled in time. If B is down, A fails. Good for queries where the response is needed immediately.
Asynchronous: Service A publishes a message/event. Service B consumes it later. Decoupled in time. If B is down, the message waits. Good for commands and events where immediate response is not required.
Rule of thumb: Use sync for queries, async for commands and events.


Q34. What is the Circuit Breaker pattern?

Answer:
Prevents cascading failures by stopping calls to a failing service.
Three states: Closed (normal, calls go through), Open (service is failing, calls are rejected immediately), Half-Open (test with a few calls to see if service recovered).
In .NET: Use Polly library. Policy.Handle<HttpRequestException>().CircuitBreakerAsync(5, TimeSpan.FromSeconds(30)) means after 5 consecutive failures, open the circuit for 30 seconds.
Without it: A failing downstream service causes all upstream callers to hang, exhausting thread pools and cascading the failure.


Q35. What is the Bulkhead pattern?

Answer:
Isolates components so that a failure in one does not cascade to others.
Named after ship bulkheads that prevent a leak in one compartment from flooding the entire ship.
Implementation: Allocate separate thread pools, connection pools, or resource pools for different dependencies.
Example: Payment service gets 50 HTTP connections, Notification service gets 30. If notifications are slow and exhaust their 30 connections, payment service is unaffected.
In .NET: Polly Bulkhead policy or use separate HttpClient instances with separate connection limits.


Q36. What is the Outbox pattern?

Answer:
Ensures atomicity between a database write and an event publish.
Problem: You save an order to the database and then publish an OrderCreated event. If the publish fails, the event is lost. If the save fails after publishing, the event is orphaned.
Solution: Write the event to an "outbox" table in the same database transaction as the order. A separate background process reads the outbox and publishes events to the message broker.
Since the order and the outbox entry are in the same transaction, they either both succeed or both fail.
In .NET with MassTransit: Use the transactional outbox feature. MassTransit manages the outbox table and publisher automatically.


Q37. What is the Sidecar pattern?

Answer:
Deploy a helper component alongside your main service as a separate process or container.
The sidecar handles cross-cutting concerns: logging, monitoring, networking, security.
Example: Envoy sidecar proxies all network traffic, handling mTLS, load balancing, and observability. Your service talks to localhost, Envoy handles the rest.
Dapr is a popular sidecar framework in the .NET ecosystem. It provides service invocation, pub/sub, state management via a sidecar.
Benefit: Your service code remains clean. Cross-cutting concerns are handled externally.


Q38. What is the difference between eventual consistency and strong consistency?

Answer:
Strong consistency: After a write, all subsequent reads from any node return the updated value. Requires coordination. Higher latency.
Eventual consistency: After a write, reads may temporarily return stale data. Given time, all nodes converge. Lower latency. Higher availability.
Example: Bank balance should be strongly consistent (overdraft risk). Social media like count can be eventually consistent (off by 1 for a few seconds is acceptable).
In practice, most systems use a mix. Critical paths use strong consistency, non-critical paths use eventual.


Q39. What is database connection pooling and why does it matter?

Answer:
Creating a database connection is expensive: TCP handshake, authentication, memory allocation. Takes 20-50ms.
Connection pooling maintains a pool of pre-established connections. When code needs a connection, it borrows from the pool. When done, it returns it.
In .NET: EF Core and ADO.NET connection pooling is enabled by default in the connection string. Default pool size is 100.
If pool is exhausted (all 100 connections are in use), new requests wait or fail with a timeout.
Common issue: Not disposing DbContext properly. Connections are not returned to the pool. Pool exhausts over time.
Fix: Always use "using" statement or DI with scoped lifetime for DbContext.


Q40. What is the Two-Phase Commit (2PC) protocol?

Answer:
A distributed transaction protocol that ensures all-or-nothing across multiple databases/services.
Phase 1 (Prepare): Coordinator asks all participants "Can you commit?" Each participant prepares and lock resources, responds Yes or No.
Phase 2 (Commit/Abort): If all said Yes, coordinator sends Commit. If any said No, coordinator sends Abort. All participants act accordingly.
Problems: Blocking protocol. If coordinator crashes between Phase 1 and Phase 2, participants are stuck with locked resources. High latency due to multiple round trips.
In practice, 2PC is avoided in microservices. Use Saga pattern instead for better availability and performance.
2PC is still used within a single domain, e.g., SQL Server distributed transactions across two databases.


Q41. What is the difference between gRPC and REST?

Answer:
REST: Text-based (JSON), HTTP/1.1, human-readable, browser-friendly, widely supported.
gRPC: Binary (Protocol Buffers), HTTP/2, faster serialization, bidirectional streaming, code generation.
gRPC is 2-10x faster than REST for serialization/deserialization.
Use REST for: public APIs, browser clients, external integrations.
Use gRPC for: internal service-to-service communication, high-throughput scenarios, streaming.
In .NET: ASP.NET Core natively supports both gRPC and REST. You can even expose the same service as both using gRPC-Web or transcoding.


Q42. What is health checking in microservices?

Answer:
Health endpoints that report the status of a service and its dependencies.
Liveness probe: "Is the process running?" If no, restart the container. Checks if the app is not deadlocked.
Readiness probe: "Is the service ready to handle traffic?" If no, remove from load balancer. Checks database connectivity, cache availability.
Startup probe: "Has the service finished starting?" Prevents liveness/readiness checks during slow initialization.
In .NET: AddHealthChecks() with .AddSqlServer(), .AddRedis(), .AddRabbitMQ(). Map to /health/live and /health/ready.
Kubernetes uses these probes to manage pod lifecycle automatically.


Q43. What is observability and how is it different from monitoring?

Answer:
Monitoring: Predefined dashboards and alerts for known metrics (CPU, memory, request count). Tells you WHEN something is wrong.
Observability: The ability to understand the internal state of a system from its external outputs. Uses three pillars: metrics, logs, and traces. Tells you WHY something is wrong.
Metrics: Numeric measurements over time (request rate, error rate, latency percentiles). Use Prometheus, Azure Monitor.
Logs: Discrete events with context (structured logging with correlation IDs). Use Serilog + Seq/ELK.
Traces: End-to-end request path across services. Use OpenTelemetry + Jaeger.
In .NET: OpenTelemetry SDK provides a unified API for all three pillars. Export to any backend.


Q44. What is a dead letter queue?

Answer:
A special queue where messages go when they cannot be processed after maximum retry attempts.
Why: Some messages are "poison pills" - they always fail (invalid data, bug in consumer logic). Without DLQ, they block the queue forever.
How: Configure max retry count (e.g., 3). After 3 failures, move the message to the DLQ.
What to do with DLQ messages: Monitor DLQ depth. Alert when messages arrive. Investigate root cause. Fix the bug. Replay the messages.
In RabbitMQ: Configure x-dead-letter-exchange and x-dead-letter-routing-key.
In MassTransit: Error queues are created automatically for each consumer queue.


Q45. What is Change Data Capture (CDC)?

Answer:
CDC captures row-level changes (INSERT, UPDATE, DELETE) from a database and streams them as events.
Technologies: Debezium (open source, works with PostgreSQL, MySQL, SQL Server), Azure SQL Data Sync, AWS DMS.
Use cases: Sync data between databases, keep read models updated, build event streams from legacy databases that do not publish events.
How it works: Reads the database transaction log (WAL in PostgreSQL, transaction log in SQL Server). Does not add load to the application.
This is ideal for migrating from monolith to microservices: instead of modifying the monolith to publish events, use CDC to capture changes from its database.


Q46. What is the difference between horizontal and vertical partitioning?

Answer:
Vertical partitioning (normalization): Split a table by columns. Move rarely-used columns to a separate table. Example: User table has 50 columns. Move "profile" columns to a separate UserProfile table.
Horizontal partitioning (sharding): Split a table by rows. Move rows to different tables/servers based on a shard key. Example: Users with ID 1-1M on shard 1, 1M-2M on shard 2.
Vertical reduces row size (faster scans). Horizontal distributes load across servers.


Q47. What is a service mesh?

Answer:
A dedicated infrastructure layer for managing service-to-service communication.
Implemented as sidecar proxies (e.g., Envoy) attached to each service.
Features: mTLS (mutual TLS) for encrypted communication, traffic management (canary deployments, A/B testing), observability (automatic tracing), retries, circuit breaking, rate limiting.
Popular options: Istio, Linkerd, Consul Connect.
When to use: Large-scale microservices (50+ services) where cross-cutting network concerns are complex to manage individually.
When NOT to use: Small systems (under 10 services). The operational overhead is not justified.


SECTION 6: DEEP DIVE QUESTIONS
==========================================================================


Q48. Deep Dive: Redis In-Depth - When to use and when NOT to use Redis.

Answer:

What Redis Is:
In-memory key-value data structure server. Supports strings, hashes, lists, sets, sorted sets, streams, HyperLogLog.
Single-threaded (for command processing, I/O is multi-threaded since Redis 6). Operations are atomic.
Typical latency: sub-millisecond for read/write operations.

When to Use Redis:

1. Caching (most common):
Cache database query results, API responses, computed values.
Cache-aside pattern with TTL. Hit rates of 90%+ reduce database load dramatically.
Use case in .NET: IDistributedCache backed by Redis for session state, response caching.

2. Session Store:
Store user sessions across multiple API servers.
Better than in-memory sessions (lost on server restart) or database sessions (slow).
Set TTL equal to session timeout (e.g., 30 minutes).

3. Rate Limiting:
Atomic INCR + EXPIRE for counting requests per window.
Redis sorted sets for sliding window rate limiting.
Sub-millisecond reads make it suitable for per-request rate checks.

4. Leaderboards and Sorted Rankings:
Redis sorted sets (ZADD, ZRANK, ZRANGE) are optimized for this.
ZADD leaderboard 1500 "player:123" -> adds player with score 1500.
ZREVRANK leaderboard "player:123" -> returns rank (0-indexed).
Operations are O(log N), fast even with millions of entries.

5. Distributed Locking:
RedLock algorithm for distributed locks across multiple Redis instances.
Use for preventing concurrent processing of the same resource.
SET resource:lock uniqueValue NX PX 30000 -> acquires lock with 30-second TTL.

6. Real-time Pub/Sub:
Redis Pub/Sub for real-time message broadcasting.
Use for cache invalidation events, notifications, chat messages.
Note: Pub/Sub is fire-and-forget. No persistence. If a subscriber is offline, messages are lost.

7. Counters and Metrics:
Atomic INCR/DECR for counters (page views, likes, inventory counts).
HyperLogLog for approximate unique counting (unique visitors).

When NOT to Use Redis:

1. Primary Data Store (without backup):
Redis data is in memory. Even with AOF/RDB persistence, recovery after a crash takes time.
Data that cannot be lost (user profiles, orders, payments) must be in a durable database.

2. Complex Queries:
Redis does not support SQL. No joins, no complex filtering.
If you need "find all orders where amount > 100 and status = 'pending' and created in last 7 days," use a relational database.

3. Large Datasets Exceeding Memory:
Redis stores everything in memory. At $10/GB for RAM vs $0.10/GB for disk, it is 100x more expensive.
If your dataset is 500GB, Redis is the wrong choice. Use a database with proper indexing.

4. Strong Consistency Requirements:
Redis replication is asynchronous by default. A write to the master may not be replicated to slaves before a failover.
For financial transactions where every write must be durable and consistent, use a database with synchronous replication.

5. Document/Full-Text Search:
Use Elasticsearch for full-text search. Redis has basic search via RediSearch module, but it is not a replacement for a dedicated search engine.

6. Long-term Storage:
Redis is for hot, frequently accessed data. Cold data should be in databases or object storage.
Set TTLs. Do not let Redis become a growing, uncurated data store.

Trade-off Discussion:
Redis vs Memcached: Redis has data structures (sorted sets, lists), persistence, pub/sub. Memcached is simpler, multi-threaded, slightly faster for pure cache.
Redis vs Database Query: If the same query runs thousands of times per second with the same result, cache it in Redis. If the query runs once per hour, caching adds complexity without benefit.
Redis vs Application Memory (IMemoryCache): Redis is shared across servers (consistent). IMemoryCache is per-server (inconsistent but zero network latency). Use both layers for optimal performance.

Performance Characteristics:
Single Redis instance: 100K-200K operations/sec (depends on operation complexity).
Redis Cluster (6 nodes): 600K-1M operations/sec.
Latency: 0.1-0.5ms for local, 1-3ms for cross-AZ, 50-200ms for cross-region.

Common Mistake:
Using Redis as a database without persistence configuration. Default config may not have AOF enabled. Data loss on restart.
Not setting maxmemory and eviction policy. Redis grows unbounded, consumes all memory, server crashes.
Using Redis Pub/Sub for message queuing. Pub/Sub has no persistence or acknowledgment. Use RabbitMQ or Kafka for reliable messaging.

Follow-up Questions:
How does Redis persistence work (AOF vs RDB)?
How does Redis Cluster handle resharding?
What is the difference between Redis Pub/Sub and Redis Streams?


Q49. Deep Dive: Database Indexing Strategies for High-Performance Systems.

Answer:

Why Indexes Matter:
Without an index, the database scans every row (sequential scan). For 10M rows, this takes seconds.
With an index, the database jumps directly to matching rows. For 10M rows, this takes milliseconds.
Indexes are the single most impactful performance optimization for databases.

Types of Indexes:

B-Tree Index (Default):
Tree structure where each node has multiple children. Balanced, logarithmic lookup.
Good for: Equality (=), range (<, >, BETWEEN), sorting (ORDER BY), prefix matching (LIKE 'abc%').
Not good for: Full-text search, suffix matching (LIKE '%abc').
This is the default index type in PostgreSQL and SQL Server.

Hash Index:
Hash table lookup. O(1) for equality checks.
Good for: Exact equality only (WHERE id = 123).
Not good for: Range queries, sorting.
Rarely used explicitly. PostgreSQL supports them but B-Tree is almost always better.

GIN (Generalized Inverted Index):
Designed for composite values: arrays, JSONB, full-text search.
PostgreSQL specific.
Use for: Querying JSONB fields (WHERE data @> '{"status": "active"}'), full-text search (to_tsvector and ts_query).

GiST (Generalized Search Tree):
Supports geometric data, range types, full-text search.
Use for: PostGIS spatial queries, range containment.

Covering Index (INCLUDE):
Index that includes additional columns beyond the indexed columns.
CREATE INDEX idx ON orders(status) INCLUDE (total_amount, created_at).
Allows "index-only scans" - the database reads everything from the index without touching the table.
Dramatically faster for queries that need a few columns from many rows.

Partial Index (Filtered Index):
Indexes only rows that match a condition.
CREATE INDEX idx ON orders(created_at) WHERE status = 'pending'.
Much smaller than a full index. Faster to scan and cheaper to maintain.
Use for: Querying a small subset of rows frequently.

Composite Index (Multi-column):
Index on multiple columns.
CREATE INDEX idx ON orders(user_id, created_at).
Column order matters. This index supports:
WHERE user_id = 123 (uses the index).
WHERE user_id = 123 AND created_at > '2024-01-01' (uses the index).
WHERE created_at > '2024-01-01' (does NOT use the index, wrong column order).
Rule: Put equality columns first, range columns last.

Indexing Best Practices:
1. Index columns used in WHERE, JOIN, ORDER BY, GROUP BY.
2. Do not over-index. Each index slows down writes (INSERT, UPDATE, DELETE) because the index must be maintained.
3. Monitor unused indexes. PostgreSQL: pg_stat_user_indexes shows index usage. Drop indexes with zero scans.
4. Use EXPLAIN ANALYZE to verify query plans. Ensure the optimizer uses the index.
5. Consider write vs read ratio. Heavy write workload should have fewer indexes.

Common Query Performance Issues:

N+1 Problem:
Loading a list of orders, then for each order, loading the customer. 1 query for orders + N queries for customers.
Fix: Use Include() in EF Core (eager loading). SELECT orders JOIN customers in one query.

Missing Index:
Query: SELECT * FROM orders WHERE user_id = 456 ORDER BY created_at DESC LIMIT 10.
Without index: Full table scan of 10M rows.
With index on (user_id, created_at DESC): Index scan of 10 rows. Sub-millisecond.

Index Bloat:
Over time, B-Tree indexes accumulate dead tuples (from updates/deletes in PostgreSQL).
Bloated indexes are larger and slower.
Fix: Periodic REINDEX or pg_repack to rebuild without locking the table.

Wrong Index Order:
Composite index on (created_at, user_id) when queries filter by user_id first.
The optimizer cannot use this index efficiently for WHERE user_id = 123.
Always match index column order to query patterns.

In .NET Context:
EF Core migrations create indexes using HasIndex(). Verify that the generated indexes match your query patterns.
Use raw SQL for complex index definitions (partial indexes, GIN indexes) that EF Core does not support directly.
Use MiniProfiler to track SQL queries in development. Catch missing indexes before production.

Common Mistake:
Indexing every column. This dramatically slows down writes and wastes storage.
Not analyzing query plans. An index exists but the optimizer uses a sequential scan because statistics are outdated. Run ANALYZE.
Creating indexes during peak hours. Index creation on large tables can lock the table. Use CREATE INDEX CONCURRENTLY in PostgreSQL.

Follow-up Questions:
How does the PostgreSQL query planner decide whether to use an index?
What is the difference between a clustered and non-clustered index?
How do you handle indexing for multi-tenant databases?


Q50. Deep Dive: Designing for Failure - Resilience Patterns in Distributed Systems.

Answer:

Principle: In distributed systems, failure is not an exception; it is a constant. Networks fail, servers crash, dependencies become slow. Design for failure from day one.

Pattern 1: Retry with Exponential Backoff and Jitter

When: Transient failures (network timeouts, temporary 500 errors).
How: Wait 1s, 2s, 4s, 8s between retries. Add random jitter to prevent thundering herd.
Without jitter: 1000 clients all retry at exactly 1 second. Server gets hit with 1000 retry requests simultaneously.
With jitter: Retries are spread over 0.5-1.5 seconds. Server load is distributed.
In .NET: Use Polly. Policy.Handle<HttpRequestException>().WaitAndRetryAsync(3, attempt => TimeSpan.FromSeconds(Math.Pow(2, attempt)) + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 1000))).
Do NOT retry: Non-transient errors (400, 401, 403, 404). These will never succeed on retry.

Pattern 2: Circuit Breaker

When: A dependency is consistently failing.
Why: Without it, every request attempts the failing call, adding latency (timeout duration) to every response.
States:
Closed: Normal operation. Calls go through.
Open: After N consecutive failures (e.g., 5), circuit opens. Calls fail immediately without attempting the dependency. Response is "service unavailable" or fallback data.
Half-Open: After a timeout (e.g., 30 seconds), allow one test call. If it succeeds, close the circuit. If it fails, stay open.
In .NET: Polly CircuitBreakerAsync. MassTransit has built-in circuit breaker for consumers.

Pattern 3: Timeout

Always set timeouts on external calls. Without a timeout, a slow dependency can hang your thread indefinitely.
HttpClient default timeout is 100 seconds. This is way too long. Set it to 5-10 seconds for most APIs.
Database query timeout: 30 seconds. If a query takes 30 seconds, something is wrong.
Set timeouts at every boundary: HTTP calls, database queries, message queue operations, Redis commands.

Pattern 4: Fallback

When a dependency fails, provide degraded but functional behavior.
Example: Product recommendations service is down. Show "popular products" from a cached list.
Example: Payment service is down. Queue the payment for later processing and show "payment pending."
Not everything can have a fallback. If the authentication service is down, you cannot fake authentication.

Pattern 5: Bulkhead

Isolate failures so they do not cascade.
Dedicate separate resources (thread pools, connection pools, HttpClient instances) for different dependencies.
If the notification service is slow and consumes all connections, the payment service is unaffected because it has its own connection pool.

Pattern 6: Health Checks and Self-Healing

Liveness checks detect deadlocked or unresponsive services. Kubernetes restarts the pod.
Readiness checks detect services that are running but not ready (e.g., database migration in progress). Traffic is routed away.
Self-healing: If a service detects it is unhealthy (memory usage too high, connection pool exhausted), it can trigger a graceful restart.

Pattern 7: Chaos Engineering

Intentionally inject failures to test resilience.
Kill random pods, introduce network latency, corrupt data.
Tools: Netflix Chaos Monkey, LitmusChaos, Gremlin.
Run chaos experiments in staging first, then production (during low-traffic hours).
Purpose: Verify that your retry, circuit breaker, and fallback patterns actually work.

Failure Scenario Walkthrough: Payment Service Dependency:

Normal flow: Order Service -> Payment Service (200ms) -> Success.

Payment Service is slow (5 seconds instead of 200ms):
Without resilience: All Order Service threads are blocked waiting for Payment. Thread pool exhausts. Order Service becomes unresponsive. Cascading failure to all services that depend on Order Service.
With resilience: Timeout kills the call after 3 seconds. Circuit breaker opens after 5 timeouts. Subsequent payment requests fail immediately. Order Service remains responsive for non-payment operations. Payment requests return "payment pending, will retry."

Payment Service is completely down:
Circuit breaker opens immediately after detecting connection refused errors.
Payment requests fail fast (no waiting for timeout). Response: "payment will be processed later."
Order is saved with PAYMENT_PENDING status. A background job retries payment when the service recovers.
User is notified when payment succeeds or fails.

In .NET with Polly:
Combine patterns using PolicyWrap:
var policy = Policy.WrapAsync(
    retryPolicy,
    circuitBreakerPolicy,
    timeoutPolicy,
    bulkheadPolicy
);
Order matters. Outermost policy executes first.

Common Mistake:
No timeouts on external calls. A single slow dependency can bring down the entire system.
Retry without circuit breaker. If the service is down, retrying hammers it and prevents recovery.
No fallback. Users get ugly error messages instead of degraded functionality.
Testing only the happy path. If you never test failures, you do not know if your resilience patterns work.

Follow-up Questions:
How would you implement a retry strategy that is aware of the downstream service's health?
What is the difference between reactive and proactive resilience?
How do you test resilience patterns without impacting production?


Q51. Deep Dive: Designing a Globally Distributed System.

Answer:

Why Global Distribution:
Reduce latency: Serve users from the nearest data center. US user gets 20ms latency from US-East instead of 200ms from EU-West.
Compliance: Data residency requirements (GDPR requires EU user data to stay in EU).
Availability: If one region goes down, traffic fails over to another region.

Architecture Options:

1. Active-Passive (Cold Standby):
Primary region handles all traffic. Secondary region is on standby.
On primary failure, DNS failover routes traffic to secondary.
Failover time: 5-30 minutes (DNS propagation, database promotion).
Data replication: Async replication from primary to secondary DB.
Pros: Simple. No multi-region consistency concerns.
Cons: Slow failover. Secondary region resources are idle (wasted cost). Data loss possible (async replication lag).

2. Active-Active (Hot-Hot):
Multiple regions accept traffic simultaneously. Users are routed to the nearest region.
Each region has full application stack: API servers, database, cache.
Pros: Low latency for all users. Instant failover (no promotion needed). No wasted resources.
Cons: Complex. Multi-region data consistency is hard. Write conflicts possible.

Data Replication in Active-Active:

Single-Leader per Region:
Each region's database is a leader for users in that region.
Cross-region replication is asynchronous. Data is eventually consistent.
Conflict resolution: Last-write-wins (LWW) or application-level merging.
Use when: Users are geographically sticky (US user always accesses US data).

Multi-leader replication:
Both regions can write to any data. Conflicts are resolved algorithmically.
CRDTs (Conflict-free Replicated Data Types) can merge concurrent updates without conflict.
Use when: Users move between regions or access shared global data.

Consistency Decision:
Per-user data (profile, preferences): Partition by region. User's home region is the leader. Strong consistency for that user.
Global data (product catalog): Read replicas in every region. Write to a single global leader. Eventual consistency.
Financial data (account balance): Use a single global leader with synchronous replication to prevent inconsistency. Accept higher latency.

Routing:
GeoDNS: Route DNS queries to the nearest region based on the client's IP geolocation.
Anycast: Multiple servers share the same IP. Network routes to the nearest one. Used by CDNs.
Application-level routing: API Gateway checks user's home region from their profile and routes accordingly.

Global Load Balancing:
AWS Route 53 with geolocation routing.
Azure Traffic Manager with performance routing.
Cloudflare load balancer with geographic steering.

Cross-Region Communication:
Avoid synchronous cross-region calls. 50-200ms latency per call makes them impractical.
Use async event replication: events are published locally and replicated to other regions' event streams.
Use Kafka MirrorMaker or Azure Event Hubs Geo-DR for cross-region event replication.

Failure Handling:
Region failure: Route traffic to the surviving region. Users experience slightly higher latency but the service stays available.
Network partition between regions: Each region continues independently. Events queue up and reconcile when connectivity restores.
Data conflicts on reconciliation: Application must handle merge conflicts. Use timestamps, vector clocks, or CRDTs.

Capacity Planning:
Each region must be able to handle all global traffic (for failover).
Or: Two regions, each handling 60% capacity. On failover, the surviving region handles 100% (with some degradation).
This means over-provisioning. Global distribution costs 2-3x compared to single-region.

Common Mistake:
Assuming synchronous replication across regions. The latency makes this impractical for most use cases.
Not testing failover. "We have a secondary region" means nothing if you have never actually failed over.
Not considering data residency. Replicating EU user data to US violates GDPR.

Follow-up Questions:
How do you handle database schema migrations across multiple regions?
What is the CAP theorem implication for globally distributed systems?
How do you test multi-region failover?


Q52. Deep Dive: Idempotency in Distributed Systems - How to Get It Right.

Answer:

Definition:
An operation is idempotent if executing it multiple times produces the same result as executing it once.
In distributed systems, messages can be delivered more than once (at-least-once delivery). Every operation must be idempotent.

Why It Is Hard:
HTTP POST is inherently non-idempotent. POST /orders creates a new order every time.
Database INSERTs are non-idempotent. Each INSERT creates a new row.
Side effects (sending email, charging payment) are non-idempotent by default.

Making Operations Idempotent:

1. Natural Idempotency:
Some operations are naturally idempotent.
SET balance = 100 is idempotent. Running it twice gives the same result.
DELETE WHERE id = 123 is idempotent. Deleting a non-existent row is a no-op.
PUT /users/123 with full body is idempotent. It replaces the resource regardless of current state.

2. Idempotency Key:
For non-idempotent operations, use a unique key per operation.
Client generates a UUID and sends it with the request.
Server checks: has this key been processed? If yes, return the cached response.
Store: IdempotencyKey -> {Status, Response, CreatedAt, ExpiresAt}.

3. Conditional Writes:
Use database constraints to prevent duplicate processing.
UNIQUE constraint on (orderId, action). If a duplicate INSERT violates the constraint, it is a no-op.
Optimistic concurrency: UPDATE WHERE version = expected_version. If version changed, retry.

4. Deduplication Window:
Store processed message IDs in Redis with a TTL.
Before processing, check: has this messageId been seen?
TTL should be longer than the maximum possible redelivery window (usually 24-48 hours).

5. State Machine Transitions:
Model entity state as a state machine. Each event triggers a valid transition.
If the entity is already in the target state, the event is a no-op.
Example: Order is in CONFIRMED state. Receiving another OrderConfirmed event is ignored because the allowed transition is from PENDING to CONFIRMED, and the order is not in PENDING.

Implementation in .NET:

Database-level:
CREATE UNIQUE INDEX idx_idempotency ON idempotency_keys(key);
On conflict (duplicate key), return the stored response. No reprocessing.

Redis-level:
var result = await redis.StringSetAsync($"idemp:{key}", "processing", TimeSpan.FromHours(24), When.NotExists);
if (!result) return GetStoredResponse(key); // Already processed

MassTransit-level:
Configure InMemoryOutbox() or transactional outbox. Handles idempotency at the message level.
Use message deduplication filter: cfg.UseMessageDedup().

Testing Idempotency:
For every endpoint and consumer, write a test that sends the same request/message twice.
Verify: same response, no duplicate side effects (no double charge, no double email, no duplicate database row).
Automate this. Idempotency regressions are common.

Edge Cases:
Concurrent duplicate requests: Two servers receive the same idempotency key at the same millisecond. Both check Redis, neither finds it.
Solution: Distributed lock or database INSERT with unique constraint (one succeeds, one fails).
Idempotency key collision: Two different operations accidentally use the same key.
Solution: Include userId or context in the key. Keys should be UUID, collision probability is negligible.
Response changes: If the response for the same key changes (e.g., background processing completed), always return the latest response, not the original.

Common Mistake:
Assuming HTTP methods are automatically idempotent. They are not. PUT is semantically idempotent but your implementation might not be.
Not storing the response. If you only store that the key was processed but not the response, a retry cannot return the correct result.
Making idempotency keys permanent. They should expire. Old keys are never retried.

Follow-up Questions:
How do you handle idempotency across service boundaries (service A calls service B)?
What is the relationship between idempotency and exactly-once delivery?
How do you implement idempotency for event handlers in an event-driven system?


==========================================================================
END OF PART 3
CONTINUED IN PART 4
==========================================================================
