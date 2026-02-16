INTERVIEW PREP - SYSTEM DESIGN (BACKEND-FOCUSED) - PART 2
FOR SENIOR .NET DEVELOPER (6 YEARS EXPERIENCE)
==========================================================================

CONTINUED FROM PART 1


SECTION 2: INTERMEDIATE (CONTINUED)
==========================================================================


Q16. Design a caching strategy for high read traffic.

Answer:

Scenario: An e-commerce product catalog with 50M products. 95% of traffic is reads. 500K unique products are viewed per hour. Average read latency must be under 50ms.

Capacity Estimation:
500K product views/hour = ~139 reads/sec average, ~400 reads/sec peak.
Product data: ~5KB per product (name, description, images, pricing, reviews summary).
Hot set (top 20% of products get 80% of views): ~10M products.
Cache size for hot set: 10M x 5KB = 50GB. This fits in Redis but is expensive. Consider tiered caching.

Multi-Layer Caching Strategy:

Layer 1 - Local In-Memory Cache (IMemoryCache):
Stores the hottest data on each API server.
Size: 500MB - 1GB per server (configurable).
TTL: 30 seconds to 2 minutes (short, because local cache cannot be invalidated easily).
Hit rate: 20-40% for most requests.
Benefit: Zero network latency. Sub-microsecond access.
Drawback: Inconsistency across servers. Server A may have stale data while Server B has fresh data.

Layer 2 - Distributed Cache (Redis):
Shared across all API servers.
Size: 10-50GB depending on budget. Use Redis Cluster for larger datasets.
TTL: 5-15 minutes.
Hit rate: 80-95% for most workloads.
Benefit: Consistent view across all servers. Can be invalidated centrally.
Drawback: Network hop adds 1-3ms latency. Redis becomes a dependency.

Layer 3 - Database with Read Replicas:
PostgreSQL with 2-3 read replicas.
Used only on cache miss. Expected hit rate from cache layers: 90-98%.
Database sees only 2-10% of total read traffic.

Cache Key Design:
Use meaningful, hierarchical keys: product:{productId}:details, product:{productId}:reviews, product:{productId}:pricing.
Include version in key for cache busting: product:{productId}:v{version}.
Avoid overly generic keys. product:123 is too vague when you have different subsets of product data.

Cache Invalidation Strategy:
Event-driven: When a product is updated, publish ProductUpdated event. Cache invalidation consumer deletes the key from Redis.
TTL-based: Even with event-driven invalidation, set a TTL as a safety net. If the event is lost, data refreshes after TTL.
Write-through for critical data: Pricing changes are written to cache immediately after DB write.
Lazy invalidation for non-critical data: Review counts update on next cache miss.

Handling Cache Stampede (Thundering Herd):
Problem: Popular product's cache expires. 1000 requests simultaneously hit the database.
Solution 1 - Distributed Lock: First request acquires a lock, fetches from DB, updates cache. Other requests wait or get stale data.
Solution 2 - Probabilistic Early Expiration: Each request has a small chance of refreshing the cache before TTL expires. Spreads the refresh across time.
Solution 3 - Background Refresh: A background job refreshes popular product caches before they expire. Hot products are always cached.

Cache Warming:
On deployment or cache flush, pre-populate the cache with the top 1000 products.
During a flash sale, pre-warm the sale products in cache before the sale starts.
Use a cache warming service that reads from DB and populates Redis in bulk.

Monitoring:
Track hit rate, miss rate, eviction rate, memory usage.
Alert if hit rate drops below 80% (something is wrong).
Track p50, p95, p99 latency for cache reads.

In .NET Implementation:
Use IMemoryCache for L1. Configure size limit and eviction callback.
Use IDistributedCache with StackExchange.Redis for L2.
Implement a CacheService that tries L1, then L2, then DB. Write back to L2 and L1 on miss.
Use SemaphoreSlim for cache stampede protection in L1.
Use RedLock (distributed lock) for cache stampede protection at L2.

Trade-offs:
More cache layers = more complexity but better performance.
Longer TTL = higher hit rate but more stale data.
Event-driven invalidation = fresher cache but more infrastructure (message queue, consumers).
Local cache = fastest but inconsistent across servers.

Common Mistake:
Caching the entire product object when only name and price are needed for listing pages. Cache different granularities for different views.
Not monitoring cache hit rates. Flying blind means you cannot tell if your cache is effective.
Using cache without considering eviction policy. When Redis hits memory limit, it evicts keys. If eviction is random, hot keys might get evicted. Use allkeys-lru or volatile-lru.

Follow-up Questions:
How do you handle cache consistency in a multi-region deployment?
What is the difference between caching at the application layer vs the database layer?
How would you implement a cache aside pattern with distributed locking?


Q17. Design a real-time analytics ingestion pipeline.

Answer:

Requirements:
Ingest clickstream events, page views, purchases from web and mobile apps.
Support real-time dashboards (updated every 5-10 seconds).
Support batch analytics for historical reporting.
Handle 100K events/sec at peak.
Events must not be lost.

Capacity Estimation:
100K events/sec at peak, average 30K events/sec.
Average event size: 500 bytes.
Daily ingestion: 30K x 500B x 86400 = ~1.3TB/day.
Monthly: ~39TB. Need efficient compression and storage lifecycle.

Event Schema:
EventId: UUID
EventType: page_view, click, purchase, signup
UserId: string (nullable for anonymous)
SessionId: string
Timestamp: UTC ISO 8601
Properties: JSON object (page URL, product ID, amount, etc.)
DeviceInfo: OS, browser, app version
GeoInfo: country, city (derived from IP)

High-Level Architecture:

Clients (Web/Mobile) -> Event Collector API -> Kafka
                                                  |
                        +-------------------------+-------------------------+
                        |                         |                         |
                 Stream Processor           Batch Consumer            Raw Storage
                 (Flink/ksqlDB)             (Spark/Databricks)       (S3/ADLS)
                        |                         |
                 Real-time Store            Data Warehouse
                 (Redis/Druid)              (BigQuery/Snowflake)
                        |                         |
                 Real-time Dashboard        Historical Reports
                 (Grafana/Custom UI)        (Looker/PowerBI)

Event Collection:
Use a lightweight API endpoint: POST /events with batch support (send 10-50 events per request).
SDK on client batches events and sends every 5 seconds or when batch reaches 50 events.
Event collector validates schema, enriches (add server timestamp, geo from IP), and publishes to Kafka.
Use Kafka for its durability, replay capability, and high throughput.

Why Kafka:
Log-based: Events are appended to an immutable log. Can replay from any offset.
Partitioning: Partition by userId or sessionId for ordered processing per user.
Consumer groups: Multiple consumers read independently. Real-time and batch consumers read from the same topic.
Retention: Keep events for 7 days in Kafka, 90 days in cold storage.
Throughput: A single Kafka cluster handles millions of events/sec with proper partitioning.

Stream Processing (Real-Time Path):
Use Apache Flink, ksqlDB, or Azure Stream Analytics.
Compute real-time metrics: active users in last 5 minutes, events per second by type, conversion funnel.
Window functions: tumbling window (every 5 seconds), sliding window (last 5 minutes), session window (per user session).
Output to Redis or Apache Druid for real-time dashboard queries.
Example: COUNT page_views GROUP BY page WINDOW TUMBLING 10 SECONDS.

Batch Processing (Historical Path):
Kafka events are also written to raw storage (S3, Azure Data Lake) in Parquet format.
Batch jobs (Spark, Databricks) run hourly/daily to compute historical aggregates.
Output to data warehouse (BigQuery, Snowflake) for reporting.
This is the Lambda Architecture: real-time (speed layer) + batch (batch layer) + serving layer.

Data Quality:
Schema validation at ingestion. Reject malformed events. Send to dead letter topic.
Late-arriving events: Events arrive out of order (mobile app sends cached events when reconnected). Use event timestamp, not server timestamp, for analytics. Allow a 24-hour late arrival window.
Deduplication: Use EventId to deduplicate. At-least-once delivery from Kafka means duplicates are possible. Deduplicate in the stream processor using a dedup window.

Back-Pressure Handling:
If Kafka consumers lag behind producers, the lag increases.
Monitor consumer lag. If lag exceeds threshold (e.g., 1 million events), auto-scale consumers.
If the event collector API is overwhelmed, use sampling. Drop 10% of non-critical events (page views) but never drop purchase events.
Client-side: If API returns 429, buffer events locally and retry with backoff.

Failure Scenarios:
Kafka broker failure: Kafka replicates partitions across brokers. With replication factor 3, losing 1 broker is transparent.
Stream processor failure: Flink checkpoints state to durable storage. On restart, it resumes from the last checkpoint.
Dashboard reads stale data: Acceptable for 5-10 seconds. Show "last updated" timestamp on the dashboard.
Data loss: With Kafka retention + raw storage backup, events can always be replayed and reprocessed.

In .NET Context:
Event Collector API: ASP.NET Core minimal API with high-throughput configuration (Kestrel, response compression disabled for raw throughput).
Kafka producer: Use Confluent.Kafka NuGet package. Configure acks=all for durability, batch.size for throughput.
For simpler setups: Use Azure Event Hubs (Kafka-compatible API) to avoid managing Kafka infrastructure.
For stream processing: Azure Stream Analytics if already in Azure ecosystem, or Apache Flink.

Common Mistake:
Processing events synchronously in the collector API. The API should only validate, enrich, and publish to Kafka. Processing happens downstream.
Not partitioning Kafka topics properly. Random partitioning loses event ordering per user. Partition by userId.
Building only a real-time path without batch. Real-time aggregates can have errors (duplicates, late arrivals). Batch path corrects these.
Not compressing data in storage. Raw JSON events waste 5-10x more storage than Parquet with compression.

Follow-up Questions:
What is the difference between Lambda and Kappa architecture?
How do you handle schema evolution in an analytics pipeline?
How would you implement a real-time funnel analysis?


SECTION 3: ADVANCED
==========================================================================


Q18. How do you approach capacity estimation in system design? Walk through a detailed example.

Answer:

Capacity estimation is about translating business requirements into infrastructure requirements. You need to estimate compute, storage, bandwidth, and throughput.

Framework:
1. Start with users and actions.
2. Convert to requests per second.
3. Estimate data sizes.
4. Calculate storage, bandwidth, and compute needs.

Detailed Example: Design a URL Shortener (100M URLs created/month)

Step 1 - Traffic Estimation:
URLs created: 100M/month = 3.3M/day = ~38/sec.
Read:write ratio = 100:1 (URLs are read much more than created).
URL redirects: 38 x 100 = 3800/sec average, ~10000/sec peak.

Step 2 - Storage Estimation:
Each URL record: short_url (7 chars) + long_url (avg 200 chars) + created_at (8 bytes) + user_id (8 bytes) + expiry (8 bytes) = ~250 bytes.
100M URLs/month x 250 bytes = 25GB/month.
5-year retention: 25GB x 60 months = 1.5TB total.

Step 3 - Bandwidth Estimation:
Incoming (writes): 38/sec x 250 bytes = ~10KB/sec (negligible).
Outgoing (redirects): 3800/sec x 250 bytes = ~950KB/sec = ~1MB/sec.
Peak: ~2.5MB/sec. A single server handles this easily.

Step 4 - Memory Estimation (for caching):
Cache the top 20% of URLs (80/20 rule). 20% of 3800 redirects/sec represents the hot set.
Daily unique URLs accessed: assume 10M unique URLs/day.
Cache 20% = 2M URLs x 250 bytes = 500MB. Fits easily in Redis.

Step 5 - Compute Estimation:
3800 req/sec for redirects. Each redirect is a simple key lookup + 301 response.
A single ASP.NET Core server handles 10K-50K req/sec for simple responses.
For safety, use 3-5 servers behind a load balancer.

Step 6 - Database:
3800 reads/sec: PostgreSQL with proper indexing handles 10K+ reads/sec.
With Redis cache (90% hit rate): DB sees 380 reads/sec. Trivial.
38 writes/sec: Any single database handles this.

Summary Table:
Metric                  | Value
Daily URL creates       | 3.3M
Daily redirects         | 330M
QPS (writes)            | ~38/sec
QPS (reads)             | ~3800/sec
Storage (5 years)       | 1.5TB
Cache memory            | 500MB
Bandwidth               | ~1MB/sec
Servers needed          | 3-5

Key Principles:
Always round to convenient numbers. 86400 seconds/day is roughly 10^5. Use this for quick math.
The 80/20 rule: 20% of data gets 80% of traffic. This drives caching decisions.
Peak traffic is usually 2-3x average. Design for peak, not average.
Always add a safety margin (1.5-2x) to all estimates.

Common Mistake:
Not doing capacity estimation at all. Interviewers expect you to ground your design in numbers.
Being too precise. You do not need exact numbers. Order of magnitude is sufficient.
Forgetting to estimate storage growth over time. A system that works today may not work in 2 years.

Follow-up Questions:
How would you estimate capacity for a video streaming platform?
What changes if the read:write ratio is 1:1 instead of 100:1?


Q19. Explain the Saga pattern in detail. How does it apply to distributed transactions?

Answer:

The Problem:
In a monolith, you wrap multiple database operations in a single ACID transaction. If any step fails, everything rolls back.
In microservices, each service has its own database. You cannot use a single database transaction across services.
Example: An order involves Order Service, Payment Service, and Inventory Service. Each has its own DB.

What is a Saga:
A saga is a sequence of local transactions where each transaction updates a single service and publishes an event to trigger the next step. If any step fails, compensating transactions undo the previous steps.

Types:

Choreography-based Saga:
Each service listens for events and acts independently. No central coordinator.
Flow: Order Service creates order, publishes OrderCreated. Payment Service hears it, processes payment, publishes PaymentCompleted. Inventory Service hears it, reserves stock, publishes StockReserved.
If Payment fails: Payment Service publishes PaymentFailed. Order Service hears it and cancels the order.
Pros: Simple, loosely coupled, no single point of failure.
Cons: Hard to track the overall flow. Difficult to debug. Cyclic dependencies can emerge.

Orchestration-based Saga:
A central orchestrator (saga coordinator) tells each service what to do and handles responses.
Flow: Saga Orchestrator tells Payment Service to charge. On success, tells Inventory Service to reserve. On success, tells Order Service to confirm.
If Payment fails: Orchestrator tells Order Service to cancel. No further steps.
Pros: Clear flow, easy to understand, easy to add new steps.
Cons: Orchestrator is a single point of failure (mitigate with HA). More centralized design.

Compensating Transactions:
For each forward action, define a compensating (undo) action.
CreateOrder -> CancelOrder
ProcessPayment -> RefundPayment
ReserveInventory -> ReleaseInventory
Compensations must be idempotent. Running a refund twice should not double-refund.

Implementation in .NET with MassTransit:
MassTransit provides a saga state machine (Automatonymous).
Define states: Submitted, PaymentPending, PaymentCompleted, InventoryReserved, Completed, Failed.
Define transitions: When(OrderSubmitted) -> TransitionTo(PaymentPending) -> Send(ProcessPayment).
State is persisted in a database (EF Core, Redis, MongoDB).
MassTransit handles message correlation (matching events to the correct saga instance using CorrelationId).

Failure Scenarios:
Service is down: Messages wait in the queue until the service recovers. Saga state remains in the pending state.
Network partition: Messages may be delivered out of order. Use timestamps and idempotency to handle.
Compensating transaction fails: Retry the compensation. If it keeps failing, alert operations for manual intervention.
Saga state lost: If the saga state database crashes, in-flight sagas are lost. Use durable storage with backups.

Example Saga Flow for Order Processing:

1. OrderCreated event is published.
2. Saga transitions to PaymentPending. Sends ProcessPayment command.
3. PaymentCompleted event received. Saga transitions to InventoryPending. Sends ReserveInventory command.
4. InventoryReserved event received. Saga transitions to Completed.

Failure path:
3a. PaymentFailed event received. Saga transitions to Failed. Sends CancelOrder command.
4a. InventoryReservationFailed event received. Saga transitions to Compensating. Sends RefundPayment command. Then sends CancelOrder command.

When to use Saga vs other patterns:
Use Saga when: Multiple services must coordinate, business logic tolerates eventual consistency, compensating transactions are feasible.
Do NOT use Saga when: You need strong consistency (use distributed lock or 2PC). Compensating transactions are not possible (e.g., sending an email cannot be "unsent").

Common Mistake:
Not defining compensating transactions for every step. If step 3 fails but step 2 has no compensation, the system is in an inconsistent state.
Making compensating transactions non-idempotent. A duplicate compensation message should not cause issues.
Not handling the case where the saga orchestrator itself crashes mid-flow.

Follow-up Questions:
What is the difference between Saga and 2PC (Two-Phase Commit)?
How do you handle long-running sagas that take hours?
How do you test sagas effectively?


Q20. Explain the CQRS (Command Query Responsibility Segregation) pattern.

Answer:

Core Concept:
Separate the model for reading data (Query) from the model for writing data (Command). Instead of a single model that handles both reads and writes, use two different models optimized for their respective operations.

Why CQRS:
Read and write workloads often have different characteristics.
Writes: Require validation, business rules, transactions, consistency.
Reads: Require fast lookups, denormalized data, complex projections, aggregations.
A single model optimized for both is a compromise that serves neither well.

Traditional CRUD:
Client -> API -> Single Service -> Single Database
Read and write use the same entity model, same database, same queries.
Works fine for simple CRUD. Breaks down when read and write patterns diverge significantly.

CQRS Architecture:

Command Side:
Client -> Command API -> Command Handler -> Validate -> Write to Write DB
Write DB is normalized for consistency. Uses ACID transactions.
Domain model enforces business rules.

Query Side:
Client -> Query API -> Query Handler -> Read from Read DB/View
Read DB is denormalized for fast queries. Can be a different database entirely.
No business rules on read side. Just data retrieval.

Synchronization:
Write DB changes are projected to Read DB via events.
When an order is created (write side), an OrderCreated event is published.
A projector/denormalizer listens and updates the read model.
This introduces eventual consistency. Read model may lag behind by milliseconds to seconds.

When to Use CQRS:
High read:write ratio (100:1 or more). Optimize the read side independently.
Complex domain logic on writes. Keep the write model clean and focused on business rules.
Different scaling needs. Scale read replicas independently of write database.
Different data shapes for reads. Dashboard needs aggregated data, mobile needs minimal data, admin needs everything.

When NOT to Use CQRS:
Simple CRUD applications. CQRS adds significant complexity.
When consistency requirements are strict. The eventual consistency between read and write models may not be acceptable.
Small teams. CQRS requires more code, more infrastructure, more operational overhead.

Implementation in .NET:
Command side: Use MediatR for command/query separation. Define ICommand, IQuery interfaces. Command handlers use EF Core to write to PostgreSQL.
Query side: Use Dapper for fast, raw SQL queries against a read-optimized database. Or query a denormalized view in the same database.
Event publishing: Use MassTransit or Azure Service Bus to publish domain events.
Projector: A background service or consumer that listens for events and updates the read model.

Example:
Write model: Orders table with normalized OrderItems, Customer references.
Read model: OrderSummary table with denormalized data (customer name, item count, total amount) for the order list page. Pre-computed, no joins needed.

Combined with Event Sourcing:
CQRS and Event Sourcing are often used together but are independent concepts.
Event Sourcing: Instead of storing current state, store all events that led to the current state.
CQRS provides the read model (materialized views) from the event store.
This combination gives you: complete audit trail, temporal queries (what was the state at time X), and optimized read models.

Trade-offs:
Pro: Independent scaling, optimized models, better performance for complex reads.
Con: Eventual consistency, more infrastructure, more code, harder debugging.
The complexity tax is significant. Only pay it when the benefits outweigh the costs.

Common Mistake:
Applying CQRS to the entire application instead of specific bounded contexts that benefit from it.
Not handling the consistency gap. Users write data and expect to immediately see it. Use "read your own writes" pattern.
Making the read model too complex. It should be simple, flat, and fast.

Follow-up Questions:
How do you handle the consistency lag in CQRS for user-facing applications?
What is the relationship between CQRS and Event Sourcing?
How do you rebuild the read model if it gets corrupted?


Q21. Explain the Event Sourcing pattern.

Answer:

Core Concept:
Instead of storing only the current state of an entity, store every event (state change) that happened to it. The current state is derived by replaying all events.

Traditional Approach:
Order table: OrderId=1, Status=Shipped, Total=150.00
You know the current state but not the history. How did it get to Shipped? When was it created? Was the total ever changed?

Event Sourcing Approach:
Event Store:
OrderCreated {OrderId=1, CustomerId=42, Items=[...], Total=100.00, Timestamp=T1}
ItemAdded {OrderId=1, ProductId=99, Quantity=1, Amount=50.00, Timestamp=T2}
PaymentReceived {OrderId=1, Amount=150.00, Timestamp=T3}
OrderShipped {OrderId=1, TrackingId=XYZ, Timestamp=T4}

Current state = replay all events: Status=Shipped, Total=150.00.

Event Store Implementation:
Events are immutable. Once written, they are never modified or deleted.
Each event has: EventId, AggregateId (e.g., OrderId), EventType, Data (JSON), Version, Timestamp.
Events for an aggregate are ordered by version number.
Append-only storage. Optimized for writes.

Technologies:
EventStoreDB: Purpose-built event store. Supports projections, subscriptions. Open source.
PostgreSQL: Can be used as an event store with an events table and append-only pattern.
CosmosDB: Change feed provides event sourcing-like capabilities.
Marten: .NET library that uses PostgreSQL as an event store with full CQRS support.

Reconstructing State:
Load all events for an aggregate from the event store.
Apply each event in order to a blank aggregate.
The final state is the current state.

Performance concern: If an aggregate has 10,000 events, replaying all of them on every request is slow.
Solution: Snapshots. Periodically save the current state at a version. On load, start from the latest snapshot and replay only newer events.
Snapshot frequency: Every 100 events or every hour, whichever comes first.

Projections:
Events are consumed by projectors that build read-optimized views.
Example: OrderCreated event -> insert into OrderSummary table. ItemAdded -> update OrderSummary.
Multiple projections from the same events: one for the order list page, one for analytics, one for shipping dashboard.
Projections are disposable. If corrupted, delete and replay all events to rebuild.

Benefits:
Complete audit trail. Every state change is recorded with who, what, when.
Temporal queries. What was the order state at 3pm yesterday? Replay events up to that timestamp.
Debugging. Reproduce any bug by replaying the exact sequence of events.
Event replay. New feature needs historical data? Replay events through the new projection.
Decoupling. Other services subscribe to events without the source service knowing about them.

Challenges:
Event schema evolution. Events are immutable. If event schema changes, you need upcasters (transform old events to new schema on read).
Complexity. More moving parts than simple CRUD. Event store, projections, snapshots.
Eventual consistency. Read models are updated asynchronously. Lag is usually sub-second but exists.
Storage growth. Events accumulate forever. Need archival strategy for old events.

In .NET Implementation:
Marten library (JasperFx/Marten): Full event sourcing + CQRS on PostgreSQL. Supports projections, snapshots, event versioning.
EventStoreDB client (EventStore.Client): For using EventStoreDB.
Roll your own: Events table in PostgreSQL with append-only insert. Use EF Core or Dapper.

When to Use:
Audit-critical systems: Finance, healthcare, compliance.
Complex domains with many state transitions: Order lifecycle, insurance claims, loan processing.
Systems that benefit from event replay: Analytics, debugging, data migration.

When NOT to Use:
Simple CRUD: Blog posts, user profiles. Overkill.
When you do not need history: If you never look at past states, events are wasted storage.
When strong consistency is required for all reads: Eventual consistency from projections may not be acceptable.

Common Mistake:
Storing too much data in events. Events should contain only the data that changed, not the entire aggregate state.
Not versioning events. Schema changes break event replay if old events are not handled.
Using event sourcing for the entire system. Apply it only to aggregates that benefit from it.

Follow-up Questions:
How do you handle event versioning and schema evolution?
What is the relationship between Event Sourcing and CQRS?
How do you handle GDPR (right to be forgotten) with immutable events?


Q22. Design a distributed rate limiter that works across multiple data centers.

Answer:

Challenge:
Single-datacenter rate limiting with Redis is straightforward. Multi-datacenter introduces latency, consistency, and coordination challenges.

Scenario:
API with 10K req/sec globally. Rate limit: 1000 req/min per API key. API servers in US-East, EU-West, AP-Southeast.

Approaches:

Approach 1 - Centralized Rate Limiter:
All data centers check against a single Redis cluster in one region.
Pros: Accurate, simple logic.
Cons: Cross-region latency (50-200ms per request for the rate limit check). This is unacceptable for latency-sensitive APIs.

Approach 2 - Local Rate Limiters with Global Sync:
Each data center has its own Redis for rate limiting.
Local rate limit = global limit / number of data centers (1000/3 = 333 per DC).
Pros: No cross-region latency. Fast local checks.
Cons: If traffic is unevenly distributed (US gets 80%, EU gets 15%, AP gets 5%), limits are wasted. US users hit their 333 limit while EU has unused capacity.

Approach 3 - Local Counters with Periodic Sync (Recommended):
Each data center maintains local counters and periodically syncs to a global counter.
Every 5-10 seconds, each DC reports its local count to a central coordinator. Coordinator broadcasts the global count back.
Each DC adjusts its local budget based on the global count.
Pros: Low latency locally. Adaptive to traffic distribution. Accuracy within the sync window.
Cons: During the sync interval, the global count can be exceeded by up to N x sync_interval x rate (where N is the number of DCs). Acceptable overcount.

Approach 4 - Token Bucket with Global Token Pool:
Central token pool replenishes globally. Each DC requests a batch of tokens (e.g., 100 tokens at a time).
When a DC runs out of tokens, it requests more from the central pool.
Pros: Naturally adaptive. DCs with more traffic consume more tokens.
Cons: DC can be briefly rate-limited while waiting for token refill from central pool.

Design for Approach 3:

Architecture per DC:
Client -> API Server -> Local Redis (rate check) -> Process Request
                              |
                        (every 5 seconds)
                              v
                     Global Sync Service -> Central Redis/DB

Local Redis stores: ratelimit:{apiKey}:local -> current count since last sync.
Every 5 seconds, Sync Service reads local count, sends to central coordinator, receives global count.
If globalCount > limit x 0.9 (approaching limit), switch to conservative mode (reject borderline requests).
If globalCount > limit, reject all requests.

Consistency Decision:
Strict consistency is not feasible across data centers without unacceptable latency.
Accept that the rate limit may be exceeded by 5-10% during sync intervals.
This is an acceptable trade-off. The purpose of rate limiting is protection against abuse, not exact enforcement.
For billing-based limits, use a reconciliation job to adjust after the fact.

Failure Handling:
Central coordinator down: Fall back to static local limits (global limit / N). Less optimal but safe.
Local Redis down: Fall back to in-memory rate limiting on each API server. Less accurate but functional.
Network partition: DCs operate independently with conservative local limits until connectivity restores.

Performance:
Local check: Sub-millisecond (Redis GET/INCR).
Sync: 5-second interval. Tiny bandwidth. Each sync is a few bytes per API key.
No impact on request latency.

Common Mistake:
Using centralized rate limiting across data centers. The latency cost is too high.
Using static per-DC limits without adaptation. Traffic distribution changes throughout the day.
Not handling the case where the sync service itself fails.

Follow-up Questions:
How would you handle rate limiting for WebSocket connections in a multi-DC setup?
How do you prevent a single DC from consuming the entire global budget?
What happens to in-flight requests when a rate limit window resets?


Q23. How do you identify and resolve bottlenecks in a distributed system?

Answer:

Categories of Bottlenecks:

1. CPU Bottleneck:
Symptoms: High CPU usage, increased response latency, requests queuing.
Causes: Inefficient algorithms, excessive serialization/deserialization, complex regex, compression.
Detection: Monitor CPU utilization per service. If consistently above 80%, investigate.
Resolution: Profile the code (dotTrace, PerfView). Optimize hot paths. Cache computed results. Scale horizontally.

2. Memory Bottleneck:
Symptoms: OutOfMemoryException, GC pauses, degraded performance over time.
Causes: Memory leaks, large object heap fragmentation, unbounded caches, loading entire datasets into memory.
Detection: Monitor memory usage over time. If it grows steadily without release, suspect a leak.
Resolution: Use memory profiler (dotMemory). Fix leaks. Implement bounded caches with eviction. Use streaming for large data (IAsyncEnumerable in .NET).

3. Database Bottleneck:
Symptoms: Slow queries, high connection count, lock contention, replica lag.
Causes: Missing indexes, N+1 queries, full table scans, unoptimized joins, too many connections.
Detection: Slow query log, pg_stat_statements in PostgreSQL, SQL Server Query Store.
Resolution: Add indexes. Rewrite queries. Use read replicas. Implement connection pooling. Consider caching.

4. Network Bottleneck:
Symptoms: High latency between services, timeouts, intermittent failures.
Causes: Chatty communication (too many small requests), large payloads, DNS resolution delays, network saturation.
Detection: Distributed tracing (Jaeger, Zipkin). Track inter-service call latency.
Resolution: Batch requests. Use gRPC instead of REST (binary protocol, less overhead). Use connection pooling. Compress payloads.

5. I/O Bottleneck:
Symptoms: High disk I/O wait, slow file operations, database WAL writes backlogged.
Causes: Synchronous file I/O, excessive logging, database on slow storage.
Detection: Monitor disk I/O metrics (iowait, throughput, queue depth).
Resolution: Use async I/O. Use SSDs. Batch writes. Reduce logging verbosity in production.

6. Queue/Message Broker Bottleneck:
Symptoms: Growing queue depth, increasing consumer lag, delayed processing.
Causes: Consumers slower than producers, partition skew, consumer errors causing retries.
Detection: Monitor queue depth, consumer lag, processing rate.
Resolution: Add more consumers. Increase partition count (Kafka). Fix slow consumers. Implement back-pressure.

Systematic Approach to Bottleneck Identification:
1. Start with metrics and monitoring. You cannot fix what you cannot see.
2. Use distributed tracing to identify which service/operation is slow.
3. Look at the end-to-end request path. The bottleneck is the slowest component.
4. Check resource utilization: CPU, memory, disk, network for each service.
5. Check database query performance. This is the most common bottleneck.
6. Check external dependencies (payment gateways, third-party APIs). These often have variable latency.
7. Load test to reproduce the bottleneck under controlled conditions.

Tools in .NET Ecosystem:
Application Insights / OpenTelemetry: Distributed tracing, metrics, logs.
MiniProfiler: In-process profiling for ASP.NET Core. Shows query times, cache hits.
BenchmarkDotNet: Microbenchmarking for performance-critical code.
dotTrace / PerfView: CPU profiling.
dotMemory: Memory profiling.

Common Mistake:
Optimizing without measuring. Profile first, optimize second.
Focusing on the wrong bottleneck. If the database is the bottleneck, optimizing the API code is wasted effort.
Not considering the 80/20 rule. Optimize the 20% of code that handles 80% of requests.

Follow-up Questions:
Walk through how you would debug a sudden increase in p99 latency.
How do you differentiate between a CPU bottleneck and a thread pool starvation issue?
How do you design a system to be observable from day one?


Q24. Explain back-pressure in distributed systems and how to handle it.

Answer:

What is Back-Pressure:
Back-pressure occurs when a component in a system cannot keep up with the rate of incoming data. Without handling it, the system fails catastrophically: memory exhaustion, cascading failures, data loss.

Real-World Analogy:
A highway on-ramp with traffic lights. When the highway is congested, the ramp meter (back-pressure) slows down the rate of cars entering to prevent the highway from gridlocking.

Where Back-Pressure Occurs:
Producer -> Queue -> Consumer: If consumer is slower than producer, queue grows unbounded.
API -> Database: If API sends more queries than the database can handle, connection pool exhausts.
API Gateway -> Microservices: If a downstream service is slow, the gateway accumulates pending requests.

Back-Pressure Strategies:

1. Drop (Load Shedding):
When overwhelmed, drop excess requests.
Return 503 Service Unavailable. Client retries later.
Use when: Data loss is acceptable (telemetry, analytics). Better to drop some data than crash.
Implementation: Set maximum queue size. Reject new messages when full.

2. Buffer:
Temporarily store excess data and process when capacity is available.
Message queues (RabbitMQ, Kafka) naturally provide buffering.
Use when: Data loss is not acceptable, temporary spikes are expected.
Risk: If the spike is sustained, the buffer fills up and you are back to dropping or crashing.

3. Throttle (Rate Limit):
Slow down the producer to match consumer speed.
TCP flow control does this at the network level. Application-level rate limiting does it at the API level.
Use when: You control the producer and can instruct it to slow down.
Implementation: Return 429 Too Many Requests with Retry-After header.

4. Scale (Elastic Scaling):
Detect overload and automatically add more consumers/workers.
Use auto-scaling groups, Kubernetes HPA (Horizontal Pod Autoscaler).
Use when: Load spikes are predictable and infrastructure can scale fast enough.
Limitation: Scaling takes time (30 seconds to minutes). Does not help with sudden bursts.

5. Prioritize:
When overwhelmed, process high-priority items first, delay low-priority.
Use priority queues. Payment processing gets priority over report generation.
Use when: Not all work is equally important.

Implementing Back-Pressure in .NET:

Using System.Threading.Channels:
Channel<T> is a producer-consumer pattern with bounded capacity.
var channel = Channel.CreateBounded<WorkItem>(new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.Wait });
When the channel is full, producers block (wait) until consumers catch up.
Options: Wait, DropOldest, DropNewest, DropWrite.

Using Semaphore for Concurrency Control:
SemaphoreSlim limits the number of concurrent operations.
var semaphore = new SemaphoreSlim(100); // max 100 concurrent DB queries
await semaphore.WaitAsync(); // blocks if 100 are already in progress
This prevents overwhelming the database with too many concurrent queries.

Using MassTransit:
Configure concurrency limits on consumers: e.ConcurrentMessageLimit = 10;
Configure prefetch count: e.PrefetchCount = 20;
Circuit breaker: If errors exceed threshold, stop consuming temporarily.

Using HttpClient with Polly:
Bulkhead policy: Limit concurrent outgoing HTTP calls to a downstream service.
var bulkhead = Policy.BulkheadAsync<HttpResponseMessage>(maxParallelization: 10, maxQueuingActions: 50);

Back-Pressure in Real-Time Systems:
WebSocket servers: If the server pushes data faster than the client can consume, buffer fills.
Reactive pattern: Use System.Reactive (Rx.NET) with operators like Buffer, Window, Throttle, Sample.
gRPC streaming: Client and server can signal back-pressure through flow control.

Failure Scenario:
No back-pressure: API receives 10K req/sec. Database handles 1K queries/sec. Connection pool (100 connections) exhausts in seconds. All requests fail. Cascading failure across all services sharing the database.
With back-pressure: API rejects excess requests with 429. Database stays healthy. 1K req/sec are processed successfully. Better to serve 1K users well than 10K users poorly.

Common Mistake:
Ignoring back-pressure entirely. The system works fine in testing (low load) but crashes in production under real traffic.
Using unbounded queues. An unbounded queue is a memory leak waiting to happen.
Not distinguishing between temporary spikes and sustained overload. Buffer works for spikes, scaling works for sustained load, dropping works when all else fails.

Follow-up Questions:
How does TCP flow control implement back-pressure?
What is the bulkhead pattern and how does it relate to back-pressure?
How do you implement back-pressure in a Kafka consumer?


Q25. Discuss consistency models and when to choose each.

Answer:

Consistency Spectrum (from strongest to weakest):

1. Strong (Linearizable) Consistency:
Every read returns the most recent write.
All nodes agree on the order of operations at all times.
Example: Traditional single-node SQL database.
Cost: High latency in distributed systems. Requires coordination (consensus protocols like Raft, Paxos).
Use when: Financial transactions, inventory counts, anything where stale data causes incorrect decisions.

2. Sequential Consistency:
All nodes see operations in the same order, but that order may not match real-time.
Slightly weaker than linearizable. Operations are ordered but not necessarily at the instant they occurred.
Use when: Some systems need ordering guarantees but can tolerate slight real-time deviation.

3. Causal Consistency:
Operations that have a causal relationship are seen in order. Unrelated operations may be seen in any order.
If User A writes a comment, and User B replies to it, everyone sees the comment before the reply. But two independent comments from User C and User D may appear in any order.
Use when: Social media feeds, collaborative editing.

4. Eventual Consistency:
Given enough time without new updates, all nodes will converge to the same state.
Reads may return stale data. How stale depends on replication lag (typically milliseconds to seconds).
Example: DNS propagation, CDN caches, DynamoDB default mode.
Use when: High availability is more important than immediate consistency. Social media likes, view counters.

5. Read-Your-Own-Writes Consistency:
A user who writes data will always see their own write in subsequent reads. Other users may see stale data.
Implementation: Route the writing user's reads to the primary (not a replica) for a short window after their write.
Use when: User profile updates, form submissions where the user expects to see their changes immediately.

CAP Theorem:
In the presence of a network partition (P), you must choose between Consistency (C) and Availability (A).
CP systems: Refuse to serve requests if they cannot guarantee consistency. Example: ZooKeeper, etcd.
AP systems: Serve requests even if data may be stale. Example: Cassandra, DynamoDB (eventual consistency mode).
CA systems: Do not exist in practice because network partitions are inevitable.

PACELC Extension:
When there is no Partition:
Choose between Latency and Consistency.
Even without network issues, strong consistency requires coordination, which adds latency.
PC/EL: Prefer consistency even during partitions, but accept latency for consistency during normal operation (traditional SQL).
PA/EL: Prefer availability during partitions and low latency during normal operation (Cassandra).

Consistency Decisions in Practice:
User balance in a payment system: Strong consistency. Cannot risk overdraft due to stale reads.
Product catalog in e-commerce: Eventual consistency. A user seeing a slightly outdated price is acceptable (validate at checkout anyway).
Real-time leaderboard: Eventual consistency with short lag. Users tolerate 1-2 second delay.
Session data: Read-your-own-writes. User must see their own actions (logged in status, cart items).
Analytics counters: Eventual consistency. Exact real-time count is not critical.

In .NET Context:
SQL Server: Strong consistency by default (serializable isolation available). Use snapshot isolation for better read concurrency.
CosmosDB: Configurable consistency levels (Strong, Bounded Staleness, Session, Consistent Prefix, Eventual). Session consistency is the most popular choice.
Redis: Eventual consistency for replicas. Primary is strongly consistent. Reads from replicas may be stale.
PostgreSQL: Strong consistency on primary. Eventually consistent on async replicas.

Common Mistake:
Defaulting to strong consistency everywhere. It is expensive and often unnecessary.
Saying "eventual consistency" without understanding the lag window. Eventual could be milliseconds or hours depending on the system.
Not considering what happens during the inconsistency window. If a user can see stale data, what is the worst-case impact?

Follow-up Questions:
How does CosmosDB implement its five consistency levels?
What is the difference between linearizable and serializable consistency?
How do you implement read-your-own-writes consistency in a microservices architecture?


==========================================================================
END OF PART 2
CONTINUED IN PART 3
==========================================================================
