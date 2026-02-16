INTERVIEW PREP - SYSTEM DESIGN (BACKEND-FOCUSED) - PART 1
FOR SENIOR .NET DEVELOPER (6 YEARS EXPERIENCE)
==========================================================================


SECTION 1: BASIC
==========================================================================


Q1. What are the key steps you follow when approaching a system design problem in an interview?

Answer:

Step 1 - Clarify Requirements (3-5 minutes)
Ask functional requirements: What does the system do? Who uses it? What are the core features?
Ask non-functional requirements: What is the expected scale? What latency is acceptable? What availability target (99.9%, 99.99%)? Is consistency or availability more important?

Step 2 - Capacity Estimation (3-5 minutes)
Estimate daily active users, requests per second, storage needs, bandwidth.
Example: 10M DAU, each makes 5 requests/day = 50M requests/day = ~578 RPS average, ~1200 RPS peak (2x).

Step 3 - High-Level Design (10 minutes)
Draw the major components: clients, load balancers, API servers, databases, caches, message queues.
Show the data flow from request to response.

Step 4 - Deep Dive (10-15 minutes)
Pick 2-3 components the interviewer finds most interesting.
Discuss database schema, caching strategy, partitioning, replication, failure handling.

Step 5 - Address Bottlenecks and Trade-offs (5 minutes)
Identify single points of failure.
Discuss scaling strategies (horizontal vs vertical).
Mention monitoring, alerting, and operational concerns.

Common Mistakes:
Jumping straight into the solution without clarifying requirements.
Not doing capacity estimation at all.
Over-engineering the solution for a scale that was never mentioned.
Ignoring failure scenarios entirely.

Follow-up Questions:
How would you prioritize if the interviewer says you only have 20 minutes?
How do you decide between SQL and NoSQL for a given problem?


Q2. Explain the difference between horizontal and vertical scaling with examples.

Answer:

Vertical Scaling (Scale Up):
Add more CPU, RAM, or disk to a single server.
Example: Moving from a 4-core 16GB VM to a 16-core 64GB VM.
Pros: Simple, no code changes, no distributed system complexity.
Cons: Hard upper limit (you cannot buy a server with 10TB of RAM), single point of failure.
Use when: Early stage, simple workloads, databases that are hard to shard (e.g., single-node PostgreSQL).

Horizontal Scaling (Scale Out):
Add more servers behind a load balancer.
Example: Going from 2 API servers to 10 API servers.
Pros: Theoretically unlimited scale, better fault tolerance, cost-effective at large scale.
Cons: Requires stateless design, distributed system complexity (consistency, network partitions), more operational overhead.
Use when: Web/API tier, read-heavy workloads, microservices.

In the .NET ecosystem:
ASP.NET Core is inherently stateless if you avoid in-memory session state. Use distributed cache (Redis) for session.
SQL Server supports read replicas. PostgreSQL supports streaming replication.
Use Kubernetes or Azure App Service for horizontal scaling of API pods.

Performance Consideration:
Vertical scaling hits diminishing returns quickly. A 2x price increase rarely gives 2x performance.
Horizontal scaling requires investment in load balancing, health checks, connection pooling, and session management.

Common Mistake:
Saying "just add more servers" without addressing state management. If your API server stores user sessions in memory, horizontal scaling breaks unless you externalize session state.

Follow-up Questions:
How would you handle sticky sessions if you had to?
What is the CAP theorem implication when you scale horizontally?


Q3. What is a load balancer and what algorithms does it use?

Answer:

A load balancer distributes incoming traffic across multiple backend servers to ensure no single server is overwhelmed.

Types:
Layer 4 (Transport): Routes based on IP and TCP port. Faster, no inspection of HTTP content. Example: Azure Load Balancer, AWS NLB.
Layer 7 (Application): Routes based on HTTP headers, URL path, cookies. More flexible. Example: NGINX, Azure Application Gateway, AWS ALB.

Common Algorithms:
Round Robin: Distribute requests sequentially across servers. Simple but does not account for server health or load.
Weighted Round Robin: Assign weights based on server capacity. A server with weight 3 gets 3x the traffic of weight 1.
Least Connections: Route to the server with fewest active connections. Better for long-lived connections like WebSockets.
IP Hash: Hash the client IP to always route to the same server. Useful for sticky sessions but causes uneven distribution if traffic is skewed.
Random: Pick a random server. Surprisingly effective with large server pools.

Health Checks:
Load balancers periodically ping backend servers (e.g., GET /health).
If a server fails health checks, it is removed from the pool.
In ASP.NET Core, you configure health checks using AddHealthChecks() and MapHealthChecks("/health").

In .NET Context:
Behind Azure Application Gateway or AWS ALB, your ASP.NET Core app is just another HTTP server.
Use Kestrel as the in-process server. It handles high concurrency well.
If doing gRPC, you need HTTP/2 support at the load balancer level.

Common Mistake:
Assuming a load balancer guarantees zero downtime. If all backends are unhealthy, the LB returns 502/503.
Not implementing proper health check endpoints that actually verify database connectivity, not just return 200 OK.

Follow-up Questions:
How does service discovery work in Kubernetes vs traditional LB?
What happens during a rolling deployment with a load balancer?


Q4. What is the difference between SQL and NoSQL databases? When would you use each?

Answer:

SQL (Relational) Databases:
Examples: PostgreSQL, SQL Server, MySQL.
Schema-enforced, ACID-compliant, strong consistency.
Best for: Transactional systems, financial data, complex queries with joins, reporting.
Scaling: Vertical primarily. Horizontal via read replicas or sharding (complex).

NoSQL Databases:
Document Stores: MongoDB, CosmosDB. Store JSON documents. Schema-flexible.
Key-Value Stores: Redis, DynamoDB. Ultra-fast lookups by key.
Column-Family: Cassandra, HBase. High write throughput, time-series data.
Graph: Neo4j. Relationship-heavy data (social networks).

Decision Framework:
Use SQL when: You need ACID transactions, complex joins, referential integrity, structured data.
Use NoSQL when: Schema evolves rapidly, massive write throughput needed, data is denormalized, horizontal scaling is a hard requirement.

In .NET Context:
Entity Framework Core supports SQL Server, PostgreSQL, MySQL, CosmosDB.
For Redis: Use StackExchange.Redis or Microsoft.Extensions.Caching.StackExchangeRedis.
For MongoDB: Use MongoDB.Driver NuGet package.

Trade-off Discussion:
SQL gives you strong consistency but is harder to scale horizontally.
NoSQL gives you scale but you often sacrifice consistency (eventual consistency) and lose join capabilities.
In practice, many systems use both: SQL for the source of truth, NoSQL/Redis for fast reads and caching.

Common Mistake:
Choosing NoSQL because it is "trendy" without understanding the query patterns. If you need to query data by 15 different fields with complex filters, a document store is not ideal.
Assuming NoSQL means no schema. In production, you still enforce schema at the application level.

Follow-up Questions:
How would you handle a case where you need both strong consistency and horizontal scaling?
What is the difference between eventual consistency and strong consistency?


Q5. What is database sharding and what are its challenges?

Answer:

Sharding is splitting a large database into smaller, more manageable pieces called shards, each holding a subset of the data.

Sharding Strategies:
Range-based: Shard by ID range (1-1M goes to shard 1, 1M-2M goes to shard 2). Simple but can cause hotspots if recent data is accessed more.
Hash-based: Hash the shard key (e.g., hash(userId) mod N). Even distribution but range queries across shards are expensive.
Directory-based: A lookup service maps each key to its shard. Flexible but the directory is a single point of failure.
Geographic: Shard by region. Users in US hit US shard, EU users hit EU shard. Good for data residency compliance.

Challenges:
Cross-shard queries: Joining data across shards is extremely expensive. You need to denormalize or use a separate analytics database.
Rebalancing: Adding a new shard requires redistributing data. Consistent hashing helps minimize data movement.
Distributed transactions: ACID across shards is hard. You need 2PC or Saga pattern.
Hotspots: If one customer generates 80% of the traffic, their shard becomes overloaded. You may need to split that single tenant further.
Operational complexity: Backups, migrations, schema changes must be coordinated across all shards.

Capacity Estimation Example:
1 billion rows, each row 1KB = 1TB of data.
Single PostgreSQL can handle ~500GB comfortably with proper indexing.
You need at least 2-3 shards for data, plus replicas for read scaling.
If write throughput is 10K writes/sec and a single node handles 3K, you need at least 4 shards.

In .NET Context:
Entity Framework does not natively support sharding. You implement a shard router that picks the right DbContext based on the shard key.
Azure SQL Elastic Pools and CosmosDB have built-in partitioning.
Citus extension for PostgreSQL adds sharding transparently.

Common Mistake:
Sharding too early. Most applications never reach a scale that requires sharding. Premature sharding adds enormous complexity.
Not choosing the right shard key. A bad shard key leads to hotspots or excessive cross-shard queries.

Follow-up Questions:
How does consistent hashing work?
What is the difference between partitioning and sharding?


Q6. What is a CDN and how does it help in system design?

Answer:

A Content Delivery Network is a geographically distributed network of servers that cache and serve content close to the user.

How It Works:
User requests an asset (image, JS, CSS).
CDN edge server near the user checks its cache.
If cached (cache hit), it serves directly. Round-trip time is minimized.
If not cached (cache miss), CDN fetches from the origin server, caches it, then serves.

Types of CDN Content:
Static: Images, CSS, JS bundles, fonts. These are prime CDN candidates.
Dynamic: API responses. Can be cached with short TTLs (5-30 seconds) if content is not user-specific.

CDN Providers: CloudFront (AWS), Azure CDN, Cloudflare, Akamai.

Cache Invalidation:
Time-based: Set TTL (e.g., 24 hours). Content refreshes after expiry.
Versioning: Append version to URL (app.v2.js). Old URL is cached, new URL is fetched.
Purge API: Manually invalidate specific URLs or patterns.

Performance Impact:
Without CDN: User in India requesting from US server = 200-400ms latency per request.
With CDN: User hits Mumbai edge = 10-30ms latency.
CDN reduces load on origin servers by 60-90% for static content.

Common Mistake:
Caching authenticated or user-specific content on CDN. This is a security vulnerability.
Not setting Cache-Control headers properly. Without explicit headers, CDN behavior is unpredictable.

Follow-up Questions:
How do you handle CDN cache invalidation for a deployment?
What is the difference between push and pull CDN?


Q7. Explain the concept of API Gateway and its role in microservices.

Answer:

An API Gateway is a single entry point for all client requests in a microservices architecture.

Responsibilities:
Request routing: Maps incoming requests to the appropriate backend microservice.
Authentication/Authorization: Validates JWT tokens, API keys. Services behind the gateway do not need to re-validate.
Rate limiting: Protects backend services from abuse.
Request/Response transformation: Convert between protocols (REST to gRPC), aggregate responses from multiple services.
Load balancing: Distributes traffic across service instances.
SSL termination: Handles HTTPS encryption so backend services communicate over plain HTTP internally.

Options in .NET:
Ocelot: Lightweight, .NET-native API gateway. Good for smaller systems.
YARP (Yet Another Reverse Proxy): Microsoft's high-performance reverse proxy. Extremely fast, built on ASP.NET Core.
Azure API Management: Fully managed, enterprise-grade. Includes developer portal, analytics.
Kong, Envoy: Language-agnostic, widely used in Kubernetes environments.

BFF Pattern (Backend for Frontend):
Create separate API gateways for web, mobile, and third-party clients.
Each BFF aggregates and transforms data specifically for its client type.
This avoids the "one size fits all" problem where mobile gets more data than it needs.

Common Mistake:
Making the API Gateway a monolithic bottleneck. It should be thin and stateless, delegating business logic to services.
Putting too much transformation logic in the gateway. This makes it fragile and hard to maintain.

Follow-up Questions:
How do you handle service discovery behind an API gateway?
What is the difference between API Gateway and reverse proxy?


Q8. What is database replication and what are the different types?

Answer:

Database replication is copying data from one database server (primary/leader) to one or more servers (replicas/followers).

Types:

Single-Leader (Master-Slave):
One primary handles all writes. Replicas handle reads.
Replication can be synchronous (write confirmed only after replica acknowledges) or asynchronous (write confirmed immediately, replica catches up later).
Synchronous: Strong consistency but higher write latency.
Asynchronous: Lower latency but risk of data loss if primary crashes before replica catches up.

Multi-Leader:
Multiple nodes accept writes. Each replicates to others.
Use case: Multi-region deployments where each region has a leader.
Challenge: Write conflicts. Two leaders accept conflicting writes. Need conflict resolution (last-write-wins, merge, manual).

Leaderless (Quorum-based):
All nodes accept reads and writes. Use quorum: W + R > N for consistency.
Example: Cassandra, DynamoDB.
W=2, R=2, N=3: At least 2 of 3 nodes must confirm write, 2 of 3 must confirm read. Guarantees overlap.

In .NET Context:
SQL Server Always On Availability Groups: synchronous or asynchronous replicas.
PostgreSQL streaming replication with hot standby replicas.
Read/write splitting: Configure EF Core to use separate connection strings for reads (replica) and writes (primary).

Common Mistake:
Using replication for backup. Replication propagates deletes too. You still need point-in-time backups.
Not accounting for replication lag. A user writes data and immediately reads from a replica that has not caught up yet. Solution: read-your-own-writes consistency by routing the writer to the primary for subsequent reads.

Follow-up Questions:
How do you handle failover when the primary goes down?
What is split-brain and how do you prevent it?


Q9. What is a message queue and why is it important in distributed systems?

Answer:

A message queue is a middleware component that enables asynchronous communication between services by storing messages until they are processed.

Core Concepts:
Producer: Sends messages to the queue.
Consumer: Reads and processes messages from the queue.
Queue: FIFO buffer that holds messages.
Topic/Exchange: Enables publish-subscribe patterns where messages go to multiple consumers.

Why Use Message Queues:
Decoupling: Producer does not need to know about consumer. Services evolve independently.
Resilience: If the consumer is down, messages wait in the queue. No data loss.
Load leveling: Absorb traffic spikes. Queue acts as a buffer when consumers are slower than producers.
Async processing: Long-running tasks (video encoding, report generation) are offloaded from the request/response cycle.

Technologies:
RabbitMQ: Feature-rich, supports complex routing, exchanges, dead-letter queues. AMQP protocol.
Azure Service Bus: Managed, supports sessions, transactions, dead-lettering. Enterprise-grade.
Apache Kafka: Distributed log. Not a traditional queue. Supports replay, high throughput (millions of events/sec).
Amazon SQS: Fully managed, simple, at-least-once delivery.

In .NET Context:
MassTransit: Abstraction layer over RabbitMQ, Azure Service Bus, Amazon SQS. Supports sagas, retries, circuit breaker.
NServiceBus: Enterprise service bus for .NET. Rich saga support, monitoring.
Raw RabbitMQ.Client: Use when you need low-level control.

Common Mistake:
Not handling poison messages. A message that always fails processing will be retried forever, blocking the queue. Use dead-letter queues.
Not making consumers idempotent. Messages can be delivered more than once. Processing the same message twice should produce the same result.

Follow-up Questions:
What is the difference between a queue and a topic?
How do you guarantee exactly-once processing?


Q10. What is caching and what are the common caching strategies?

Answer:

Caching stores frequently accessed data in a fast storage layer (usually in-memory) to reduce latency and database load.

Caching Layers:
Client-side: Browser cache, HTTP cache headers (Cache-Control, ETag).
CDN: Edge caching for static content.
Application-level: In-process cache (IMemoryCache in .NET) or distributed cache (Redis).
Database-level: Query cache, materialized views.

Caching Strategies:

Cache-Aside (Lazy Loading):
Application checks cache first. If miss, reads from DB, writes to cache.
Pros: Only caches what is actually requested. Simple to implement.
Cons: First request is always slow (cold start). Cache and DB can become inconsistent.

Write-Through:
Every write goes to cache AND database simultaneously.
Pros: Cache is always consistent with DB.
Cons: Higher write latency. Caches data that may never be read.

Write-Behind (Write-Back):
Write to cache first, asynchronously flush to database.
Pros: Very fast writes.
Cons: Risk of data loss if cache crashes before flushing.

Read-Through:
Cache itself is responsible for loading data on a miss (the cache library fetches from DB).
Pros: Application code is simpler.
Cons: Tighter coupling between cache and data source.

TTL (Time-To-Live):
Set expiration on cached items. After TTL expires, next access triggers a cache miss.
Balance between freshness and hit rate. Short TTL = more DB load, fresher data. Long TTL = less DB load, staler data.

In .NET Context:
IMemoryCache: Single-server, in-process. Fast but not shared.
IDistributedCache: Interface for Redis, SQL Server, NCache. Shared across servers.
Response Caching Middleware: Caches entire HTTP responses.
Output Caching (.NET 7+): Server-side response caching with more control.

Cache Invalidation:
"There are only two hard things in computer science: cache invalidation and naming things."
Event-driven invalidation: When data changes, publish an event to invalidate cache.
TTL-based: Accept staleness within a window.
Version-based: Increment a version counter. Cache key includes version.

Common Mistake:
Caching everything. Not all data benefits from caching. If data changes every second and must be fresh, caching adds complexity without benefit.
Not setting TTL. Cache grows unbounded, causing memory pressure.
Thunder herd problem: TTL expires, thousands of requests simultaneously hit the DB. Solution: cache stampede protection (lock and single-flight).

Follow-up Questions:
How do you handle cache warming?
What is the difference between LRU and LFU eviction policies?
How do you handle cache consistency in a multi-region setup?


SECTION 2: INTERMEDIATE
==========================================================================


Q11. Design a high-scale order processing system.

Answer:

Requirements Clarification:
What kind of orders? E-commerce orders with payment, inventory, and shipping.
How many orders per day? Assume 1M orders/day = ~12 orders/sec average, ~50 orders/sec peak.
What are the SLAs? Order placement should complete in under 2 seconds. Order should not be lost under any circumstances.

Capacity Estimation:
1M orders/day, average order size 5 items.
Order record: ~2KB. 1M x 2KB = 2GB/day = 730GB/year.
5M inventory checks/day.
Read:write ratio ~ 10:1 (users browse 10x more than they buy).

High-Level Architecture:

Client -> API Gateway -> Order Service -> Message Queue -> Payment Service
                                      |                -> Inventory Service
                                      |                -> Notification Service
                                      v
                                   Order DB (PostgreSQL)
                                   Cache (Redis)

Order Placement Flow:
1. User submits order via API.
2. Order Service validates the request (items exist, quantities valid).
3. Order Service performs a soft inventory reservation (not hard deduction yet).
4. Order is written to the database with status "PENDING".
5. Order Service publishes an OrderCreated event to the message queue.
6. Response returns to user with order ID and PENDING status.
7. Payment Service consumes OrderCreated, processes payment.
8. On payment success, publishes PaymentCompleted event.
9. Inventory Service consumes PaymentCompleted, hard-deducts inventory.
10. Notification Service sends order confirmation email.
11. If payment fails, publishes PaymentFailed event. Inventory reservation is released.

Database Design:
Orders table: OrderId (PK), UserId, TotalAmount, Status, CreatedAt, UpdatedAt.
OrderItems table: OrderItemId (PK), OrderId (FK), ProductId, Quantity, UnitPrice.
Use PostgreSQL with indexes on UserId, Status, CreatedAt.

Why Event-Driven:
Synchronous: If Payment Service takes 3 seconds, user waits 3 seconds. If Inventory Service is down, order fails.
Asynchronous: User gets immediate confirmation. Backend processes at its own pace. Individual service failures do not block the entire flow.

Handling Failures:
Idempotency: Each order has a unique idempotency key. If the same order is submitted twice, deduplicate.
Saga Pattern: If payment succeeds but inventory deduction fails, trigger a compensating transaction (refund payment).
Dead Letter Queue: Failed messages go to DLQ for manual inspection.
Retry with exponential backoff: Transient failures (network timeout) are retried 3 times with increasing delay.

Bottleneck Identification:
Database writes: At 50 orders/sec, a single PostgreSQL instance handles this easily. At 5000/sec, consider sharding by UserId or OrderId.
Inventory hot items: A flash sale on one product causes all orders to compete for the same inventory row. Solution: Use Redis for real-time inventory counters. Reconcile with DB periodically.
Payment Service latency: External payment gateways (Stripe, PayPal) have variable latency (200ms - 5s). Do not make this synchronous.

Scaling Strategy:
Order Service: Stateless, horizontally scaled behind a load balancer.
Database: Read replicas for order history queries. Write to primary only.
Message Queue: RabbitMQ with multiple consumers, or Kafka with consumer groups for partitioned processing.
Cache: Redis for product catalog, inventory counts, user session.

Trade-offs:
Eventual consistency: User may see "PENDING" for a few seconds before status updates. This is acceptable for e-commerce.
Complexity: Event-driven adds operational overhead (monitoring queues, handling DLQ, testing async flows).
Idempotency: Requires careful design. Every service must handle duplicate messages gracefully.

Common Mistake:
Making the entire order flow synchronous. This couples all services and creates a fragile system.
Not implementing compensating transactions for the Saga pattern.
Deducting inventory before payment confirmation, leading to overselling or locked inventory.

Follow-up Questions:
How would you handle a flash sale with 100x normal traffic?
How do you ensure exactly-once order processing?
How would you design the order status tracking system?


Q12. Design a payment workflow with idempotency.

Answer:

Why Idempotency Matters:
User clicks "Pay" twice. You should not charge them twice.
Network timeout occurs. Client retries. Payment gateway may have already processed the first request.
Message queue delivers a PaymentRequested event twice. The handler must not process payment twice.

Idempotency Key Design:
Client generates a unique key (UUID) for each payment intent.
Key is sent with the request: POST /payments with header Idempotency-Key: abc-123.
Server checks if this key has been seen before.

Implementation:

Step 1: Idempotency Store
Create a table: IdempotencyKeys (Key PK, Status, Response, CreatedAt, ExpiresAt).
Before processing, check if Key exists.
If exists and status is COMPLETED, return the stored response.
If exists and status is IN_PROGRESS, return 409 Conflict (processing, try again later).
If not exists, insert with status IN_PROGRESS.

Step 2: Process Payment
Call the external payment gateway (Stripe, Adyen).
If success, update IdempotencyKeys status to COMPLETED, store the response.
If failure, update status to FAILED.

Step 3: Return Response
Return the same response for subsequent calls with the same key.

Database Schema:
Payments table: PaymentId (PK), OrderId, Amount, Currency, Status, GatewayTransactionId, IdempotencyKey (unique), CreatedAt.
Payment status transitions: INITIATED -> PROCESSING -> COMPLETED | FAILED | REFUNDED.

Handling Edge Cases:

Timeout from Gateway:
You sent the request to Stripe but got a network timeout. Did Stripe process it?
Solution: Use Stripe's own idempotency key feature. Call the API again with the same key. Stripe returns the original result.
If you cannot determine the status, mark as UNCERTAIN and run a reconciliation job.

Partial Failures:
Payment succeeded at gateway, but your database update failed.
Solution: Use the outbox pattern. Write the payment result to an outbox table in the same transaction as the status update. A separate process publishes the event from the outbox.

Double Charging:
Without idempotency: Two servers process the same message concurrently. Both call Stripe. User is charged twice.
With idempotency: The idempotency key check (using database unique constraint or distributed lock) prevents concurrent processing.

Architectural Pattern:

Client -> API Gateway -> Payment Service -> Idempotency Check (Redis/DB)
                                         -> Payment Gateway (Stripe)
                                         -> Order Service (update status)
                                         -> Notification Service (receipt)

Capacity Considerations:
100K payments/day = ~1.2 payments/sec average. Single PostgreSQL handles this trivially.
Idempotency keys should have a TTL (24-48 hours). After that, the same key can be reused.
Redis for idempotency checks gives sub-millisecond lookups. Fall back to database for durability.

Failure Scenarios:
Gateway returns 500: Retry with exponential backoff. Maximum 3 retries.
Gateway returns 400 (invalid request): Do not retry. Fail immediately and notify user.
Gateway times out: Query gateway for transaction status. If unknown, mark as UNKNOWN and reconcile.
Database crash during processing: On recovery, check gateway for all IN_PROGRESS payments and reconcile.

Common Mistake:
Using the orderId as the idempotency key. An order might have multiple payment attempts (first failed, second succeeded). Each attempt needs its own idempotency key.
Not handling the case where the idempotency key check itself fails (Redis down). Decide: fail open (risk double charge) or fail closed (reject payment, ask user to retry).
Storing idempotency keys forever. This wastes storage. Set a TTL.

Follow-up Questions:
How do you handle refunds in this system?
How do you reconcile payments between your database and the payment gateway?
What is the outbox pattern and how does it relate to payment processing?


Q13. Design a notification system.

Answer:

Requirements:
Support multiple channels: email, SMS, push notification, in-app notification.
Handle millions of notifications per day.
Notifications should be delivered with reasonable latency (email within 30 seconds, push within 5 seconds).
Support notification preferences (user opts out of marketing emails).
Support templates with dynamic variables.

Capacity Estimation:
10M users, average 3 notifications/user/day = 30M notifications/day.
30M / 86400 = ~347 notifications/sec average, ~1000/sec peak.
Notification record: ~500 bytes. 30M x 500B = 15GB/day.

High-Level Architecture:

Trigger Source -> Notification Service -> Message Queue -> Channel Workers
                                      |                    |-> Email Worker -> SendGrid/SES
                                      |                    |-> SMS Worker -> Twilio
                                      |                    |-> Push Worker -> FCM/APNs
                                      |                    |-> In-App Worker -> WebSocket/DB
                                      v
                                   Notification DB
                                   Template Engine
                                   Preference Store (Redis)

Flow:
1. A trigger occurs (order confirmed, payment failed, friend request).
2. Source service publishes a NotificationRequested event with userId, templateId, channel, data.
3. Notification Service checks user preferences. If user opted out, skip.
4. Notification Service renders the template with the data.
5. Message is published to the appropriate channel queue (email-queue, sms-queue, push-queue).
6. Channel workers consume and send via external providers.
7. Delivery status is tracked (sent, delivered, failed, bounced).

Template Engine:
Store templates in the database: TemplateId, Channel, Subject, Body (with placeholders).
Example: "Hi {{userName}}, your order {{orderId}} has been confirmed."
Support localization: templates per locale.
Use a library like Scriban or Razor for template rendering in .NET.

Preference Management:
User preferences stored in Redis for fast lookup: user:123:prefs -> {email: true, sms: false, push: true, marketing: false}.
Check preferences before sending. This avoids unnecessary work and respects user choices.
Comply with regulations: GDPR requires opt-in for marketing, CAN-SPAM requires unsubscribe links.

Rate Limiting:
Prevent notification spam. Maximum 5 notifications per user per hour (configurable per notification type).
Use Redis sliding window counter: key = ratelimit:user:123, increment on send, expire after window.

Retry and Failure Handling:
External providers (SendGrid, Twilio) can fail. Implement retry with exponential backoff.
After 3 retries, move to dead letter queue. Alert operations team.
For critical notifications (OTP, password reset), use fallback channels. If SMS fails, try email.

Priority Queue:
Not all notifications are equal. OTP should be sent immediately. Marketing newsletter can wait.
Use priority queues: HIGH (OTP, payment), MEDIUM (order updates), LOW (marketing, newsletters).
High-priority queue has more consumers and faster polling.

Deduplication:
Prevent sending the same notification twice. Use a dedup key: hash(userId + templateId + data + channel).
Check against Redis before sending. TTL of 1 hour.

Tracking and Analytics:
Track delivery status: sent, delivered, opened, clicked, bounced, failed.
Use webhooks from providers (SendGrid webhook for open/click tracking).
Store events in a time-series database or analytics system for dashboards.

Bottleneck Identification:
External provider rate limits: SendGrid has limits per second. Implement sending rate limiter.
Template rendering at scale: Pre-render templates for bulk notifications (e.g., marketing campaign to 1M users).
Database writes for delivery tracking: Use batch inserts or async writes.

Common Mistake:
Sending notifications synchronously from the triggering service. This couples services and adds latency.
Not validating email/phone before sending. Sending to invalid addresses increases bounce rate and can get your sender domain blacklisted.
Not implementing unsubscribe. This is a legal requirement in most jurisdictions.

Follow-up Questions:
How would you handle a notification campaign to 10 million users?
How do you prevent a single user from getting flooded with notifications?
How do you handle notification delivery guarantees?


Q14. Design a file upload and processing pipeline.

Answer:

Requirements:
Users upload files (images, PDFs, videos) up to 500MB.
Files need processing (virus scan, image resizing, PDF text extraction, video transcoding).
Processed files are stored and served via CDN.
System should handle 10K uploads/day with peak of 100 concurrent uploads.

Capacity Estimation:
10K uploads/day, average file size 10MB = 100GB/day ingestion.
Storage: 100GB/day x 365 = 36.5TB/year. Need lifecycle policies (move to cold storage after 90 days).
Processing: Image resize takes ~2 seconds, video transcode takes 30 seconds - 5 minutes.

High-Level Architecture:

Client -> API Server -> Pre-signed URL Generator -> Object Storage (S3/Azure Blob)
                     |                                     |
                     |                                     v (event trigger)
                     |                              Processing Queue
                     |                                     |
                     |                              Processing Workers
                     |                              |-> Virus Scan
                     |                              |-> Image Resize
                     |                              |-> Video Transcode
                     |                              |-> Metadata Extract
                     |                                     |
                     |                              Processed Storage + CDN
                     v
                  File Metadata DB

Upload Flow:
1. Client requests upload URL from API server.
2. API server generates a pre-signed URL for direct upload to S3/Azure Blob.
3. Client uploads directly to object storage (bypasses API server, avoids bandwidth bottleneck).
4. Object storage triggers an event (S3 Event Notification, Azure Event Grid).
5. Event is published to processing queue.
6. Processing workers consume the event and perform operations.
7. Processed files are written to a processed-files bucket.
8. CDN is configured to serve from the processed bucket.
9. File metadata (original name, size, processing status, URLs) is updated in the database.

Why Pre-signed URLs:
Without: Client uploads to API server, API server uploads to storage. Double bandwidth, double latency.
With: Client uploads directly to storage. API server only generates the URL. Minimal load on API servers.
Pre-signed URLs have short TTL (15 minutes). They are scoped to a specific bucket and key.

Chunked Upload for Large Files:
For files over 100MB, use multipart upload.
Break file into 5-10MB chunks. Upload each chunk with a part number.
If a chunk fails, retry only that chunk, not the entire file.
S3 Multipart Upload and Azure Block Blob support this natively.

Processing Pipeline:
Virus Scan: Use ClamAV or a cloud-based scanner (Azure Defender). Quarantine infected files.
Image Processing: Resize to multiple dimensions (thumbnail, medium, large). Use ImageSharp in .NET.
Video Transcoding: Convert to multiple formats/resolutions. Use FFmpeg or a managed service (AWS MediaConvert).
Metadata Extraction: Extract EXIF data, PDF page count, video duration.

Failure Handling:
Processing failure: Retry 3 times with backoff. If still failing, mark as FAILED in metadata DB. Alert operations.
Partial upload: Multipart uploads have a TTL. Incomplete uploads are automatically cleaned up.
Storage failure: Use multi-region replication for critical files.

Back-Pressure:
If processing queue grows faster than workers can process, scale workers horizontally.
Set maximum queue depth alerts. If depth exceeds threshold, reject new uploads with 503 (service temporarily unavailable).
For video transcoding (CPU-intensive), use spot instances or burstable VMs.

Security:
Validate file type on both client and server side. Check magic bytes, not just file extension.
Scan for viruses before making files publicly accessible.
Do not serve user-uploaded files from the same domain as your application (prevents XSS).
Strip metadata (EXIF GPS data) from images if privacy is a concern.

In .NET Context:
Use Azure.Storage.Blobs SDK for pre-signed URL generation (SAS tokens).
Use MassTransit or Azure Service Bus for the processing queue.
Use BackgroundService or Azure Functions for processing workers.
ImageSharp (SixLabors.ImageSharp) for server-side image processing.

Common Mistake:
Uploading through the API server. This wastes API server bandwidth and creates a bottleneck.
Not validating file content. Checking only the extension means a .exe renamed to .jpg bypasses validation.
Not implementing progress tracking. Users uploading large files need progress indication.
Storing files in the database (BLOB columns). This kills database performance.

Follow-up Questions:
How would you handle resumable uploads?
How do you design the file processing to be idempotent?
How would you implement virus scanning without blocking the upload response?


Q15. Design a rate-limited public API.

Answer:

Requirements:
Public API accessed by third-party developers.
Different rate limits based on API plan (free: 100 req/min, pro: 1000 req/min, enterprise: 10000 req/min).
Rate limiting should be consistent across multiple API server instances.
Return clear rate limit headers in responses.

Rate Limiting Algorithms:

Fixed Window:
Count requests in fixed time windows (e.g., per minute).
Simple to implement. Use Redis: INCR rate:user:123:202301011200, EXPIRE 60.
Problem: Boundary issue. User makes 100 requests at 11:59:59 and 100 at 12:00:00. Gets 200 in 2 seconds but each window sees only 100.

Sliding Window Log:
Store timestamp of each request in a sorted set.
Count requests in the last 60 seconds by removing old entries.
Accurate but memory-intensive. Each request stores a timestamp.

Sliding Window Counter:
Hybrid of fixed and sliding. Weight the previous window's count by how much of it overlaps.
Example: Previous window count = 80, current window count = 30, current position = 25% through window.
Effective count = 80 * 0.75 + 30 = 90. If limit is 100, allow.
Good balance of accuracy and memory.

Token Bucket:
Bucket holds tokens. Each request consumes a token. Tokens refill at a fixed rate.
Bucket capacity = burst limit, refill rate = sustained rate.
Example: Capacity 10, refill 1/sec. User can burst 10 requests, then sustained 1/sec.
Used by AWS API Gateway and many CDNs.

Leaky Bucket:
Requests enter a queue (bucket). Processed at a fixed rate. If bucket overflows, requests are rejected.
Provides smooth, consistent output rate.
Good for APIs where backend cannot handle bursts.

Implementation Architecture:

Client -> API Gateway (Rate Limit Check) -> API Servers
                |
                v
           Redis (Rate Limit Counters)
                |
                v
           Plan/Quota Store (DB/Cache)

Implementation in .NET:
ASP.NET Core 7+ has built-in rate limiting middleware: AddRateLimiter().
Supports Fixed Window, Sliding Window, Token Bucket, Concurrency limiter.
For distributed rate limiting across multiple servers, use Redis-backed implementation.

Rate Limit Response Headers:
X-RateLimit-Limit: 100 (maximum requests allowed)
X-RateLimit-Remaining: 42 (requests remaining in current window)
X-RateLimit-Reset: 1672531200 (Unix timestamp when the window resets)
Retry-After: 30 (seconds until the client can retry)
Return 429 Too Many Requests when limit is exceeded.

Distributed Rate Limiting:
Challenge: Multiple API servers must share rate limit state.
Solution: Use Redis as central counter. All servers check/increment the same Redis key.
Use Lua scripts for atomic check-and-increment in Redis.
Alternatively, use a local counter with periodic sync to Redis (less accurate but lower latency).

API Key Management:
Each developer gets an API key. Key is associated with a plan (free, pro, enterprise).
API key is sent via header: Authorization: Bearer <key> or X-API-Key: <key>.
Cache plan details in Redis: apikey:abc123 -> {plan: pro, rateLimit: 1000, userId: 456}.
Rotate keys without downtime: support multiple active keys per user.

Handling Abuse:
Detect anomalous patterns: sudden spike in requests, requests from data center IPs.
Implement IP-based rate limiting in addition to API key limits.
Use CAPTCHA or proof-of-work challenges for suspicious traffic.
Block abusive keys temporarily before permanent revocation.

Common Mistake:
Rate limiting only at the API gateway. If internal services call each other, they can overwhelm downstream services. Implement rate limiting at multiple layers.
Using in-memory counters in a distributed setup. Each server has its own count, so the effective limit is N times higher (where N is server count).
Not returning proper rate limit headers. Developers need these to implement proper backoff in their clients.

Follow-up Questions:
How would you implement tiered rate limiting (different limits for different endpoints)?
How would you handle rate limiting for WebSocket connections?
What is the difference between rate limiting and throttling?


==========================================================================
END OF PART 1
CONTINUED IN PART 2
==========================================================================
