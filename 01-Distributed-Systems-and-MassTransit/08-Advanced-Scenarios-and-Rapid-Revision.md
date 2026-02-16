DISTRIBUTED SYSTEMS INTERVIEW PREPARATION GUIDE FOR SENIOR .NET DEVELOPERS
SECTION 8 - ADVANCED INTERVIEW SCENARIOS AND RAPID REVISION
==============================================================================

TABLE OF CONTENTS
  8.1  System Design: Design an Order Processing Pipeline
  8.2  System Design: Notification System with Guaranteed Delivery
  8.3  Troubleshooting: Messages Processing Slowly
  8.4  Troubleshooting: Duplicate Orders
  8.5  Troubleshooting: Saga Stuck in Intermediate State
  8.6  Architecture Decision: When NOT to Use Messaging
  8.7  Architecture Decision: Choosing Between Patterns
  8.8  Behavioral: Production Incident Response
  8.9  Rapid Revision: Key Concepts One-Liners
  8.10 Rapid Revision: Common Traps and Gotchas
  8.11 Rapid Revision: Quick Decision Framework

==============================================================================

8.1 SYSTEM DESIGN: ORDER PROCESSING PIPELINE
==============================================================================

INTERVIEW QUESTION: "Design a scalable order processing system using .NET, MassTransit,
and RabbitMQ that handles 10,000 orders per hour with payment, inventory, and shipping."

STRUCTURED ANSWER:

STEP 1: IDENTIFY COMPONENTS
- API Gateway: Receives HTTP orders, publishes OrderPlaced event.
- Order Service: Manages order lifecycle state.
- Payment Service: Processes payments via Stripe API.
- Inventory Service: Reserves and releases stock.
- Shipping Service: Integrates with FedEx/UPS API.
- Notification Service: Sends emails/SMS (non-critical path).

STEP 2: COMMUNICATION PATTERN
- Orchestration via MassTransit Saga for the critical path (Order -> Payment ->
  Inventory -> Shipping).
- Choreography for non-critical side effects (Notifications, Analytics).
- Request-response for synchronous needs only (stock availability check before placing order).

STEP 3: SAGA DESIGN
- States: Submitted, PaymentPending, PaymentCompleted, InventoryPending,
  InventoryReserved, ShippingPending, Completed, Compensating, Failed.
- Timeouts per step: Payment 10min, Inventory 5min, Shipping 2hr.
- Compensation: Shipping fails -> release inventory -> refund payment.
- Persist saga state in PostgreSQL with EF Core, optimistic concurrency.

STEP 4: SCALING CALCULATIONS
- 10,000 orders/hour = ~3 orders/second.
- Payment consumer: 2s average (Stripe API). With concurrency=10, 1 instance handles 5/s.
- Inventory consumer: 50ms average. With concurrency=16, 1 instance handles 320/s.
- Shipping consumer: 3s average. With concurrency=10, 1 instance handles 3.3/s.
- Minimum: 2 instances per consumer for redundancy.

STEP 5: RESILIENCE
- Idempotency keys on all payment API calls.
- Transactional outbox for atomic DB save + message publish.
- Circuit breaker on Stripe and shipping APIs.
- Dead-letter queues monitored with alerts.
- Consumer health checks integrated with Kubernetes liveness probes.

STEP 6: OBSERVABILITY
- OpenTelemetry with Jaeger for distributed tracing.
- Structured logging with Serilog to Seq.
- Grafana dashboards: queue depth, consumer lag, saga state distribution.
- PagerDuty alerts: error queue depth > 0, saga stuck > 30min.


==============================================================================

8.2 SYSTEM DESIGN: NOTIFICATION SYSTEM WITH GUARANTEED DELIVERY
==============================================================================

INTERVIEW QUESTION: "Design a notification system that guarantees every order
confirmation email is sent exactly once, even if services restart."

STRUCTURED ANSWER:

ARCHITECTURE:
- OrderService publishes OrderCompleted event using transactional outbox.
- NotificationConsumer receives event, sends email via SendGrid, records in DB.

EXACTLY-ONCE EMAIL DELIVERY:
1. Outbox ensures OrderCompleted is published exactly once (atomic with DB commit).
2. Consumer idempotency: Before sending email, check NotificationLog table:

    var existing = await _db.NotificationLog
        .AnyAsync(n => n.OrderId == orderId && n.Type == "OrderConfirmation");
    if (existing) return;  // Already sent

3. After sending email, insert into NotificationLog within the same transaction.
4. Unique constraint on (OrderId, Type) prevents duplicate inserts even on race.

HANDLING FAILURES:
- SendGrid API failure: Consumer throws, MassTransit retries (3x with backoff).
- After retries exhausted: Message goes to error queue.
- Operations team replays from error queue after investigating.
- Non-critical: Order is not blocked. Customer can request resend.

SCALING:
- Separate queue with its own consumer group.
- Rate limit consumer concurrency to match SendGrid limits (100 emails/sec).
- Priority: Order confirmations > marketing emails.


==============================================================================

8.3 TROUBLESHOOTING: MESSAGES PROCESSING SLOWLY
==============================================================================

INTERVIEW QUESTION: "Queue depth is growing. Messages are being consumed but slowly.
How do you diagnose and fix this?"

STRUCTURED ANSWER:

STEP 1: IDENTIFY THE SLOW CONSUMER
- Check RabbitMQ management: Which queue is growing?
- Check consumer metrics: Which consumer has high P95 processing time?

STEP 2: DETERMINE WHY IT IS SLOW
- Check distributed traces for that consumer. What span takes the most time?
    a) Database query slow? Check query plans, add indexes.
    b) External API slow? Check API latency metrics. Circuit breaker?
    c) CPU-bound computation? Profile the consumer.
    d) Thread pool starvation? Check for .Result/.Wait() sync-over-async.
    e) GC pauses? Check GC counters in metrics.

STEP 3: IMMEDIATE MITIGATION
- Scale horizontally: Add more consumer instances.
- Increase concurrency: Raise ConcurrentMessageLimit (if I/O-bound).
- Adjust prefetch: Ensure prefetch matches concurrency.

STEP 4: LONG-TERM FIX
- Optimize the slow operation (query, API call, computation).
- Implement caching for frequently read external data.
- Consider message batching for bulk operations.
- Add monitoring alerts for queue depth thresholds.


==============================================================================

8.4 TROUBLESHOOTING: DUPLICATE ORDERS
==============================================================================

INTERVIEW QUESTION: "Customers are seeing duplicate orders in their account. How do
you investigate and prevent this?"

STRUCTURED ANSWER:

INVESTIGATION:
1. Check if duplicate messages exist (same MessageId consumed twice).
2. Check if the producer published the same event twice (retry at API level).
3. Check if the consumer processed the message, crashed before ACK, then reprocessed.
4. Check saga state for concurrent event processing (optimistic concurrency).

ROOT CAUSE ANALYSIS:
- If duplicate MessageIds: At-least-once delivery caused by consumer crash after
  processing but before acknowledgement.
- If different MessageIds, same order: Producer bug, retried HTTP request at the
  API gateway level.

PREVENTION:
1. Consumer idempotency: Check for existing order before creating:
    if (await _db.Orders.AnyAsync(o => o.ExternalOrderId == msg.OrderId)) return;

2. Database unique constraint on business key (ExternalOrderId).

3. Transactional outbox: Ensures message publish and DB save are atomic.

4. API-level idempotency: API gateway uses idempotency key from client.
    If the same request is sent twice, return the existing response.


==============================================================================

8.5 TROUBLESHOOTING: SAGA STUCK IN INTERMEDIATE STATE
==============================================================================

INTERVIEW QUESTION: "A saga has been in PaymentPending for 3 hours. How do you fix it?"

STRUCTURED ANSWER:

INVESTIGATION:
1. Query saga state: current state, timestamps, which fields are populated.
2. Check if ProcessPayment command was published (saga logs, message traces).
3. Check PaymentService queue: Is the command in the queue? In the error queue?
4. Check PaymentService logs for the CorrelationId.
5. Check scheduler: Is a timeout scheduled? Has it already fired?

LIKELY CAUSES:
a) ProcessPayment command lost (rare with durable queues + persistent messages).
b) PaymentService consumed it but failed, and it is in the error queue.
c) PaymentService processed it, published PaymentProcessed, but that response is lost.
d) Timeout was never scheduled (bug in saga definition).
e) Delayed message exchange plugin is not installed (timeouts never fire).

IMMEDIATE FIX:
- If PaymentService has the result: Manually publish PaymentProcessed.
- If ProcessPayment is in error queue: Fix the issue, replay the message.
- If everything is lost: Manually publish a compensation event or update saga state.

LONG-TERM FIX:
- Ensure all saga steps have timeouts.
- Monitor for sagas in non-terminal states beyond expected duration.
- Background service that detects and alerts on stuck sagas.
- Ensure delayed message exchange plugin is installed and configured.


==============================================================================

8.6 ARCHITECTURE DECISION: WHEN NOT TO USE MESSAGING
==============================================================================

INTERVIEW QUESTION: "When would you NOT use an event-driven architecture?"

USE SYNCHRONOUS WHEN:
1. The client needs an immediate response with the result of the operation.
    Example: Checking if an item is in stock before showing the buy button.
    Use direct API call, not async messaging.

2. The operation is simple and involves only one service.
    Example: Fetching user profile. No cross-service coordination needed.

3. Strong consistency is required within a single request.
    Example: Bank balance check + withdrawal must be atomic.

4. The team is small and the overhead of messaging infrastructure is too high.
    Two developers maintaining RabbitMQ + MassTransit for simple CRUD is over-engineering.

USE MESSAGING WHEN:
1. Operations span multiple services that should be decoupled.
2. Workflows are long-running (minutes, hours, days).
3. Failures need compensation rather than rollback.
4. Workloads are variable and need buffering (queue absorbs spikes).
5. Multiple consumers need to react to the same event independently.
6. You need temporal decoupling (producer does not need consumer to be online).


==============================================================================

8.7 ARCHITECTURE DECISION: CHOOSING BETWEEN PATTERNS
==============================================================================

Publish/Subscribe vs Send/Command:
- Publish: Multiple consumers may react. Use for events (facts that happened).
- Send: One specific consumer. Use for commands (requests to do something).

State Machine Saga vs Consumer Saga:
- State Machine: Complex workflows with multiple states and transitions. Visual. Testable.
- Consumer Saga: Simple two-step workflows. Less overhead. Uses a class per step.

Transactional Outbox vs In-Memory Outbox:
- Transactional: Guarantees at-least-once publishing. Requires DB change. Adds latency.
- In-Memory: Simpler. Messages published after consumer succeeds. Risk of message loss
  if process crashes between DB commit and publish.

Choreography vs Orchestration:
- Choreography: Simple flows, few services, no compensation needed.
- Orchestration: Complex flows, multiple services, compensation required, need visibility.

Direct Exchange vs Topic Exchange vs Fanout:
- Direct: Point-to-point delivery to a specific queue.
- Topic: Pattern-based routing (e.g., order.* routes to order-related queues).
- Fanout: Broadcast to all bound queues. Use for events consumed by many services.

Competing Consumers vs Partitioned Consumers:
- Competing: Messages distributed round-robin. No ordering guarantee.
- Partitioned: Messages with same partition key go to same consumer. Preserves order
  per partition. Use when ordering matters per entity (e.g., per customer).


==============================================================================

8.8 BEHAVIORAL: PRODUCTION INCIDENT RESPONSE
==============================================================================

INTERVIEW QUESTION: "Walk me through how you would handle a production incident
where orders are failing to process."

STRUCTURED ANSWER:

MINUTE 0-5: TRIAGE
- Check monitoring dashboards: queue depths, error rates, consumer health.
- Check error queues for failure messages and exception details.
- Check if the issue is widespread or isolated to specific order types.
- Check infrastructure: RabbitMQ health, database connectivity, network.

MINUTE 5-15: CONTAIN
- If one service is the bottleneck: Scale it up or disable non-critical consumers
  to free resources.
- If an external API is down: Circuit breaker should have activated. Verify.
  If not, manually disable the integration.
- If the issue is a code bug: Roll back the latest deployment.
- Communicate status to stakeholders.

MINUTE 15-30: RESOLVE
- Fix the root cause (bug fix, configuration change, infrastructure repair).
- Replay messages from error queues if they are recoverable.
- Verify messages are processing successfully.
- Monitor for residual issues.

POST-INCIDENT:
- Write post-mortem documenting timeline, root cause, impact, and action items.
- Implement monitoring improvements to detect this faster.
- Add automated tests or circuit breakers to prevent recurrence.


==============================================================================

8.9 RAPID REVISION: KEY CONCEPTS ONE-LINERS
==============================================================================

CAP Theorem: Cannot have all three of Consistency, Availability, Partition Tolerance.
Eventual Consistency: All replicas converge to the same state given enough time.
Idempotency: Processing the same message multiple times produces the same result.
Outbox Pattern: Save message to DB table atomically with business data, then relay.
Saga: Sequence of local transactions with compensating actions on failure.
Circuit Breaker: Stop calling a failing service; fail fast, recover gradually.
Dead-Letter Queue: Where messages go after all retries are exhausted.
Prefetch Count: How many messages RabbitMQ pre-delivers to a consumer.
Competing Consumers: Multiple consumers on the same queue for horizontal scaling.
Correlation ID: Business identifier that connects all messages in a workflow.
Conversation ID: MassTransit auto-generated ID linking all messages in a chain.
Claim Check: Store large data externally, pass reference in message.
Anti-Corruption Layer: Translates between your domain and external API models.
Backpressure: Mechanisms to slow producers when consumers cannot keep up.
Optimistic Concurrency: Detect conflicting writes via version token, retry on conflict.
Composite Event: Saga waits for multiple events before transitioning.
Consumer Saga: Saga where each step is a separate consumer class.
State Machine Saga: Saga defined as a finite state machine with transitions.
Transactional Outbox: Outbox using DB transaction for atomic save + publish.
In-Memory Outbox: Outbox buffering messages in memory, publishing after consumer success.
Poison Message: Message that causes consumer to fail on every attempt.
Fanout Exchange: Broadcasts message to all bound queues.
Topic Exchange: Routes messages based on routing key patterns.
Publisher Confirms: Broker acknowledges receipt of published messages.
Quorum Queue: Replicated queue using Raft consensus for durability.
Lazy Queue: Stores messages on disk instead of RAM.


==============================================================================

8.10 RAPID REVISION: COMMON TRAPS AND GOTCHAS
==============================================================================

1. Sync-over-async (.Result, .Wait()) causes thread pool starvation.
2. Not using outbox = messages published but DB save fails = inconsistency.
3. Random GUID as idempotency key = different on each retry = useless.
4. Retrying 400/401 errors = will never succeed, wastes resources.
5. No timeout on saga steps = saga stuck forever.
6. ConcurrencyMode.None on saga = silent data loss from concurrent writes.
7. InMemoryRepository for saga in production = all state lost on restart.
8. Default HttpClient timeout (100s) = consumer thread blocked for minutes.
9. String interpolation in ILogger ($"...{id}") = no structured properties.
10. Not propagating CorrelationId to HTTP calls = broken trace chain.
11. Putting business logic in saga = saga should coordinate, not compute.
12. Not handling compensation failures = saga stuck in Compensating forever.
13. Consuming same message type in multiple consumers without separate queues.
14. Not monitoring error queue depth = silent failures in production.
15. Multiplicative retries: 3 Polly * 3 MassTransit * 3 redelivery = 27 attempts.
16. Publishing inside a loop without batching = N messages published individually.
17. Not using AsNoTracking for read-only EF Core queries = memory waste.
18. Setting prefetch >> concurrency = messages buffered at one consumer, others idle.
19. Using DuringAny() for events that should only be handled in specific states.
20. Not calling Finalize() = saga instances accumulate indefinitely in database.


==============================================================================

8.11 RAPID REVISION: QUICK DECISION FRAMEWORK
==============================================================================

QUESTION: Should I use messaging or direct API call?
    Need immediate response? -> API call.
    Need to decouple services? -> Messaging.
    Need to handle spikes? -> Messaging (queue buffers).
    Single service operation? -> API call.

QUESTION: Should I use Publish or Send?
    Multiple services might care? -> Publish (event).
    Exactly one service should handle? -> Send (command).
    Reporting a fact? -> Publish.
    Requesting an action? -> Send.

QUESTION: Do I need a saga?
    Single step, no compensation? -> No, use simple consumer.
    Multi-step with compensation? -> Yes, use saga.
    Parallel steps that must all complete? -> Yes, saga with composite events.
    Long-running (hours/days)? -> Yes, saga with scheduled timeouts.

QUESTION: Which concurrency mode for saga?
    Low conflict expected? -> Optimistic (higher throughput).
    High conflict expected? -> Pessimistic (no retries needed).
    Testing only? -> None (but never in production).

QUESTION: Outbox type?
    Must guarantee message delivery? -> Transactional outbox.
    Acceptable rare message loss? -> In-memory outbox.
    High throughput, low latency needed? -> In-memory outbox.
    Financial or critical data? -> Transactional outbox.

QUESTION: How to handle external API in consumer?
    1. Wrap in gateway class (anti-corruption layer).
    2. Add idempotency key.
    3. Add Polly retry with circuit breaker.
    4. Set reasonable timeout.
    5. Limit consumer concurrency to API rate limit.
    6. Persist API result before publishing success event.


==============================================================================
END OF SECTION 8
==============================================================================

COMPLETE GUIDE SUMMARY
======================

Section 1: Distributed Systems Fundamentals (13 topics)
Section 2: RabbitMQ Deep Dive (14 topics)
Section 3: MassTransit in .NET Deep Dive (22 topics)
Section 4: Saga Pattern in MassTransit (16 topics)
Section 5: Observability and Debugging (17 topics)
Section 6: Consuming 3rd-Party APIs in EDA (15 topics)
Section 7: Performance and Scalability (12 topics)
Section 8: Advanced Interview Scenarios and Rapid Revision (11 topics)

TOTAL: 120 topics across 8 sections.
==============================================================================
