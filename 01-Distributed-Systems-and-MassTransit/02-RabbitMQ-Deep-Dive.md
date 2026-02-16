DISTRIBUTED SYSTEMS INTERVIEW PREPARATION GUIDE FOR SENIOR .NET DEVELOPERS
SECTION 2 - RABBITMQ DEEP DIVE (WITH .NET USAGE)
==============================================================================

TABLE OF CONTENTS
  2.1  Exchanges (Direct, Topic, Fanout, Headers)
  2.2  Queues
  2.3  Bindings
  2.4  Routing Keys
  2.5  Virtual Hosts
  2.6  Message Acknowledgements
  2.7  Prefetch Count
  2.8  Consumer Concurrency
  2.9  Durable vs Transient Queues
  2.10 Persistent Messages
  2.11 Dead-Letter Exchanges
  2.12 TTL (Time-To-Live)
  2.13 Priority Queues
  2.14 Message Broker Clustering

==============================================================================

2.1 EXCHANGES (DIRECT, TOPIC, FANOUT, HEADERS)
==============================================================================

BASIC LEVEL

An exchange is a message routing component in RabbitMQ. Producers never send messages directly to queues. They send messages to exchanges, which then route messages to zero or more queues based on routing rules.

DETAILED EXPLANATION

DIRECT EXCHANGE
Routes messages to queues where the routing key exactly matches the binding key. One-to-one routing.

Use case: Command-style messaging. "Send this payment command to the payment-processing queue."

In raw RabbitMQ:
    channel.ExchangeDeclare("payment-commands", ExchangeType.Direct, durable: true);
    channel.QueueBind("payment-processing", "payment-commands", routingKey: "process-payment");

TOPIC EXCHANGE
Routes messages based on wildcard pattern matching of the routing key. Supports '*' (exactly one word) and '#' (zero or more words).

Use case: Selective event subscription. "I want all events from the orders domain but only for high-value orders."

Binding patterns:
    "orders.*"          matches "orders.created", "orders.cancelled"
    "orders.#"          matches "orders.created", "orders.payment.completed"
    "*.created"         matches "orders.created", "users.created"
    "#.high-value"      matches "orders.high-value", "orders.premium.high-value"

FANOUT EXCHANGE
Routes messages to ALL bound queues regardless of routing key. Broadcast pattern.

Use case: Event publishing. "OrderPlaced should go to InventoryService, NotificationService, and AnalyticsService."

HEADERS EXCHANGE
Routes based on message header attributes instead of routing key. Can match any or all specified headers.

Use case: Content-based routing. Rarely used directly; more complex and less performant than topic exchanges.

INTERNAL WORKING

RabbitMQ evaluates routing rules when a message arrives at an exchange:
1. Fanout: No evaluation needed. Copy message reference to all bound queues.
2. Direct: String equality check between message routing key and binding key.
3. Topic: Pattern matching (compiled into a trie structure for efficiency).
4. Headers: Dictionary comparison between message headers and binding arguments.

Messages are NOT copied per queue for fanout. RabbitMQ uses reference counting. The message is stored once and each queue gets a reference.

HOW MASSTRANSIT IMPLEMENTS IT

MassTransit creates a specific exchange topology by default:

For Publish (events):
  MassTransit creates a fanout exchange named after the message type (full CLR type name or configured name). Each consumer type gets its own queue, bound to this exchange. This is why publishing an event reaches all consumer types.

    // Publishing IOrderPlaced creates:
    // Exchange: "Contracts:IOrderPlaced" (fanout)
    //   -> Queue: "InventoryService-OrderPlaced" (bound)
    //   -> Queue: "NotificationService-OrderPlaced" (bound)

For Send (commands):
  MassTransit sends directly to a specific queue's exchange (a direct exchange with the same name as the queue).

    // Sending to "process-payment" queue:
    // Exchange: "process-payment" (fanout, bound to the queue)
    //   -> Queue: "process-payment"

MassTransit also creates type hierarchy exchanges. If IOrderPlaced inherits from IOrderEvent and IEvent, MassTransit creates exchanges for each interface and binds them in a chain:
    Exchange: "Contracts:IEvent" (fanout)
      <- Exchange: "Contracts:IOrderEvent" (fanout, bound to IEvent)
        <- Exchange: "Contracts:IOrderPlaced" (fanout, bound to IOrderEvent)

This allows consumers to subscribe to base types and receive all derived events.

WHEN TO OVERRIDE DEFAULTS

You might override MassTransit's topology when:
1. You need topic-based routing for selective subscription:
    cfg.Publish<IOrderEvent>(x =>
    {
        x.ExchangeType = ExchangeType.Topic;
    });

2. You want to use a custom exchange name for interoperability with non-MassTransit systems:
    cfg.Message<IOrderPlaced>(x =>
    {
        x.SetEntityName("custom-order-events");
    });

3. You need to bind to an existing exchange created by another system.

REAL-WORLD SCENARIOS

Scenario: Multi-tenant system where each tenant has its own consumer group. Use topic exchange with routing key pattern "tenant.{tenantId}.orders.{action}" and bind each tenant's queue with the appropriate pattern.

Scenario: Legacy system publishes to a RabbitMQ exchange using raw AMQP. Your .NET service uses MassTransit. You configure MassTransit to bind to the legacy exchange.

COMMON MISTAKES

1. Not understanding MassTransit's automatic exchange topology. Developers create manual exchanges that conflict with MassTransit's conventions.
2. Using direct exchanges for event-style messaging (limits to single consumer).
3. Not leveraging type hierarchy exchanges for polymorphic event handling.

PERFORMANCE IMPLICATIONS

- Fanout is the fastest routing (no evaluation).
- Topic is slower than direct due to pattern matching, but RabbitMQ optimizes with tries.
- Too many bindings on a single exchange can slow routing decisions.
- Exchange-to-exchange bindings (used by MassTransit for type hierarchy) add a small routing overhead.


==============================================================================

2.2 QUEUES
==============================================================================

BASIC LEVEL

A queue is a buffer that stores messages until a consumer processes them. In RabbitMQ, queues are the fundamental unit of message storage.

DETAILED EXPLANATION

Queue properties:
- Name: Unique identifier within a virtual host.
- Durable: Survives broker restart (metadata persisted to disk).
- Exclusive: Only accessible by the connection that declared it. Deleted when connection closes.
- Auto-delete: Deleted when the last consumer disconnects.
- Arguments: Additional configuration like TTL, max-length, dead-letter exchange.

Queue types in RabbitMQ:
- Classic queues: The original queue type. Single leader, optional mirrors.
- Quorum queues: Raft-based replicated queues. Recommended for production. Provide data safety through consensus.
- Stream queues: Append-only log (like Kafka). For high-throughput streaming use cases.

HOW MASSTRANSIT IMPLEMENTS IT

MassTransit creates queues automatically based on consumer configuration:

    x.AddConsumer<OrderPlacedConsumer>();
    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.Host("rabbitmq://localhost");
        cfg.ConfigureEndpoints(context);
    });

This creates a queue named after the consumer type (or the endpoint name). The queue is durable by default. To use quorum queues:

    cfg.ConfigureEndpoints(context, e =>
    {
        e.SetQuorumQueue(3); // 3-node quorum
    });

Or per endpoint:
    cfg.ReceiveEndpoint("order-processing", e =>
    {
        e.SetQuorumQueue();
        e.ConfigureConsumer<OrderPlacedConsumer>(context);
    });

REAL-WORLD SCENARIOS

Scenario: Production system requiring high durability. Use quorum queues with replication factor 3 (across 3 RabbitMQ nodes). If one node dies, the queue remains available and consistent.

Scenario: Temporary processing queue for a batch job. Use a non-durable, auto-delete queue. When the batch processor disconnects, the queue is cleaned up automatically.

COMMON MISTAKES

1. Using classic mirrored queues in new deployments. Quorum queues are the modern replacement.
2. Not setting queue limits (max-length, max-length-bytes), allowing queues to consume all available memory.
3. Creating queues with different properties than existing ones (e.g., changing durability). RabbitMQ rejects mismatched declarations.
4. Deleting a queue with pending messages, losing unprocessed work.

PERFORMANCE IMPLICATIONS

- Quorum queues have higher write latency (consensus across nodes) but better durability.
- Queue depth directly correlates with memory usage. Large queues can trigger RabbitMQ flow control.
- Lazy queues (page messages to disk aggressively) reduce memory at the cost of throughput.
- Queue mirroring (classic queues) doubles the network traffic for each published message.


==============================================================================

2.3 BINDINGS
==============================================================================

BASIC LEVEL

A binding is a link between an exchange and a queue (or another exchange). It defines the routing rules that determine which queues receive messages from an exchange.

DETAILED EXPLANATION

A binding consists of:
- Source exchange: Where messages come from.
- Destination: Queue or exchange where messages are routed to.
- Routing key / binding key: The pattern used for routing (relevant for direct and topic exchanges; ignored for fanout).
- Arguments: Additional matching criteria (for headers exchanges).

HOW MASSTRANSIT IMPLEMENTS IT

MassTransit automatically manages bindings as part of its topology. When you configure a consumer:

    x.AddConsumer<OrderPlacedConsumer>();
    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.ConfigureEndpoints(context);
    });

MassTransit creates:
1. A fanout exchange named after the message type (e.g., "Namespace:IOrderPlaced").
2. A receive endpoint queue (e.g., "order-placed").
3. A fanout exchange with the same name as the queue (e.g., "order-placed").
4. A binding from the message type exchange to the queue exchange.
5. A binding from the queue exchange to the queue.

This double-exchange pattern allows MassTransit to support both direct sends (to the queue exchange) and published events (through the message type exchange).

To add custom bindings:

    cfg.ReceiveEndpoint("custom-queue", e =>
    {
        e.Bind("external-exchange", s =>
        {
            s.RoutingKey = "orders.#";
            s.ExchangeType = ExchangeType.Topic;
        });
        e.ConfigureConsumer<ExternalOrderConsumer>(context);
    });

COMMON MISTAKES

1. Creating circular bindings (exchange A to B, B back to A), causing message loops.
2. Mismatching binding types (e.g., trying to use a routing key with a fanout exchange).


==============================================================================

2.4 ROUTING KEYS
==============================================================================

BASIC LEVEL

A routing key is a string attribute on a message used by direct and topic exchanges to determine which queues receive the message.

DETAILED EXPLANATION

For DIRECT exchanges: The routing key must exactly match the binding key on the queue.
    Producer sends with routing key: "payment.process"
    Queue bound with binding key: "payment.process"  -> Message delivered
    Queue bound with binding key: "payment.refund"   -> Message NOT delivered

For TOPIC exchanges: The routing key is matched against patterns using '.' as a word separator.
    Producer sends with routing key: "orders.us.high-value"
    Queue bound with pattern: "orders.*.high-value"  -> Delivered
    Queue bound with pattern: "orders.#"             -> Delivered
    Queue bound with pattern: "orders.eu.*"           -> NOT delivered

HOW MASSTRANSIT IMPLEMENTS IT

MassTransit does not use routing keys by default (it uses fanout exchanges). However, you can configure routing key support:

    // Setting a routing key on published messages
    await _publishEndpoint.Publish<IOrderPlaced>(new
    {
        OrderId = orderId,
        Region = "us"
    }, ctx =>
    {
        ctx.SetRoutingKey("orders.us");
    });

    // Consumer binding with routing key
    cfg.ReceiveEndpoint("us-orders", e =>
    {
        e.ConfigureConsumeTopology = false; // Disable default topology
        e.Bind<IOrderPlaced>(s =>
        {
            s.RoutingKey = "orders.us";
            s.ExchangeType = ExchangeType.Topic;
        });
    });

Use routing keys with MassTransit when:
- You need selective message routing based on business attributes.
- You are integrating with systems that already use routing keys.
- You want to partition events by tenant, region, or category.

COMMON MISTAKES

1. Using routing keys as a substitute for separate message types. Prefer different message interfaces for semantically different operations.
2. Overly complex routing key hierarchies that become hard to manage.
3. Routing key typos causing messages to be silently unroutable.


==============================================================================

2.5 VIRTUAL HOSTS
==============================================================================

BASIC LEVEL

Virtual hosts (vhosts) provide logical separation within a single RabbitMQ instance. Each vhost has its own exchanges, queues, bindings, and permissions. Think of it as namespacing.

DETAILED EXPLANATION

Default vhost is "/". You can create additional vhosts for:
- Environment separation (dev, staging, prod on the same RabbitMQ instance).
- Tenant isolation in multi-tenant systems.
- Application isolation (different services with different security requirements).

Each vhost is completely isolated. Exchanges and queues in vhost "app-a" cannot interact with those in vhost "app-b".

HOW MASSTRANSIT IMPLEMENTS IT

    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.Host("rabbitmq://broker-host", "/my-vhost", h =>
        {
            h.Username("app-user");
            h.Password("app-password");
        });
    });

REAL-WORLD SCENARIOS

Scenario: Multi-tenant SaaS where you want message isolation between tenants. Each tenant gets a vhost. MassTransit connection is configured per-tenant.

Scenario: Shared RabbitMQ cluster for dev and staging. Each environment uses a separate vhost to prevent cross-environment message contamination.

COMMON MISTAKES

1. Not using vhosts and mixing production and development messages on the same default vhost.
2. Forgetting to assign user permissions to the vhost. A user created in RabbitMQ has no access to a vhost until explicitly granted.


==============================================================================

2.6 MESSAGE ACKNOWLEDGEMENTS
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

Message acknowledgement (ACK) tells RabbitMQ that a message has been successfully processed and can be removed from the queue. This is the core mechanism for at-least-once delivery.

ACK Modes:
- Manual ACK: Consumer explicitly acknowledges after processing. Default in MassTransit.
- Auto ACK: Message is acknowledged as soon as it is delivered to the consumer. Message is lost if consumer crashes.
- NACK (Negative Acknowledgement): Consumer explicitly rejects the message. Can optionally requeue it.

INTERNAL WORKING

1. RabbitMQ delivers message to consumer. Message state changes from "ready" to "unacked."
2. Consumer processes message.
3. Consumer sends ACK. RabbitMQ removes message from queue.
   OR Consumer sends NACK. RabbitMQ requeues (if requested) or discards/dead-letters the message.
   OR Consumer connection drops without ACK. RabbitMQ re-marks message as "ready" for redelivery.

The "unacked" state is tracked per channel. RabbitMQ limits the number of unacked messages via prefetch count.

HOW MASSTRANSIT IMPLEMENTS IT

MassTransit handles acknowledgements automatically:

On successful consumer completion:
    MassTransit sends ACK. Message removed from queue.

On consumer exception (after retry exhaustion):
    MassTransit publishes a Fault<T> message.
    MassTransit sends ACK on the original message.
    MassTransit sends the faulted message to the _error queue.
    The original message is acknowledged (removed) to prevent infinite redelivery.

MassTransit NEVER NACKs messages by default. Instead, it moves failed messages to the error queue and ACKs the original. This is critical to understanding why failed messages do not reappear in the main queue.

REAL-WORLD SCENARIOS

Scenario: Long-running consumer processing a video encoding task (takes 30 minutes). You must ensure the consumer's channel heartbeat stays alive during processing. If the connection is lost, the message is redelivered. Consider breaking long tasks into smaller chunks or using a saga to track progress.

COMMON MISTAKES

1. Thinking that throwing an exception in a consumer causes a NACK. MassTransit catches the exception, handles retry, and if all retries fail, moves to error queue and ACKs.
2. Setting very long consumer timeouts, causing RabbitMQ to accumulate unacked messages and trigger flow control.
3. Not monitoring unacked message count, which indicates slow consumers or stuck processing.


==============================================================================

2.7 PREFETCH COUNT
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

Prefetch count (also called QoS or Quality of Service) determines how many messages RabbitMQ delivers to a consumer before receiving an ACK. It controls the flow of messages from broker to consumer.

If prefetch = 10, RabbitMQ sends up to 10 messages to the consumer without waiting for ACKs. As the consumer ACKs messages, RabbitMQ sends more to maintain the buffer.

INTERNAL WORKING

With prefetch = 1:
  Consumer receives 1 message. Processes it. ACKs it. Then receives the next.
  Perfectly ordered per consumer but low throughput due to network round-trip latency.

With prefetch = 100:
  Consumer has 100 messages buffered locally. Processes them as fast as possible.
  High throughput but higher memory usage and messages are "invisible" to other consumers.

The optimal prefetch depends on:
- Message processing time (fast processing = higher prefetch is fine).
- Message size (large messages = lower prefetch to control memory).
- Number of consumers (more consumers = lower per-consumer prefetch).
- Desired message distribution fairness.

HOW MASSTRANSIT IMPLEMENTS IT

MassTransit's PrefetchCount defaults to ConcurrencyLimit * 2.

    cfg.ReceiveEndpoint("order-processing", e =>
    {
        e.ConcurrentMessageLimit = 16;
        e.PrefetchCount = 32;  // Explicitly set (default would be 32 anyway)
    });

Rules of thumb:
- PrefetchCount should be >= ConcurrencyLimit to keep all concurrent slots busy.
- PrefetchCount should not be massively larger than ConcurrencyLimit (wastes memory, starves other consumers).
- For slow consumers (long processing), keep prefetch close to concurrency limit.
- For fast consumers (sub-millisecond processing), higher prefetch reduces network overhead.

REAL-WORLD SCENARIOS

Scenario: Fast consumer processing simple database lookups (2ms each). PrefetchCount = 100, ConcurrencyLimit = 32. The high prefetch keeps the consumer pipeline fed without waiting for network round-trips.

Scenario: Slow consumer calling 3rd-party API (500ms per call). PrefetchCount = 20, ConcurrencyLimit = 16. Lower prefetch prevents holding too many messages that other consumer instances could process.

COMMON MISTAKES

1. Setting PrefetchCount = 1 for "safety." This kills throughput.
2. Setting PrefetchCount too high, causing one consumer to hoard messages while others sit idle.
3. Not adjusting PrefetchCount when changing ConcurrencyLimit.
4. Setting PrefetchCount lower than ConcurrencyLimit, causing consumers to wait for messages even though they have free processing slots.


==============================================================================

2.8 CONSUMER CONCURRENCY
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

Consumer concurrency controls how many messages a single consumer instance processes simultaneously. MassTransit uses a thread pool (from the .NET ThreadPool) to process multiple messages concurrently.

INTERNAL WORKING

MassTransit uses a semaphore-based concurrency limiter. When a message arrives:
1. The message passes through the middleware pipeline.
2. Before reaching the consumer, it hits the ConcurrencyFilter.
3. If the current number of active consumers is less than ConcurrencyLimit, the message proceeds.
4. If at the limit, the message waits until a slot frees up.

All processing happens on the .NET ThreadPool. There are no dedicated consumer threads.

HOW MASSTRANSIT IMPLEMENTS IT

    cfg.ReceiveEndpoint("order-processing", e =>
    {
        e.ConcurrentMessageLimit = 8; // Process 8 messages simultaneously
        e.ConfigureConsumer<OrderPlacedConsumer>(context);
    });

If not explicitly set, MassTransit defaults to the environment's processor count (ConcurrentMessageLimit = Environment.ProcessorCount).

For a globally limited shared resource:

    // Create a concurrency limit that spans multiple endpoints
    var limiter = new ConcurrencyLimiter(8, "shared-db");

    cfg.ReceiveEndpoint("endpoint-a", e =>
    {
        e.UseConcurrencyLimit(8);
    });

REAL-WORLD SCENARIOS

Scenario: Consumer calling a database with a connection pool of 20. If you run 5 instances with ConcurrencyLimit = 16 each, you have 80 potential concurrent database calls but only 20 connections. Set ConcurrencyLimit per instance to 4 (4 * 5 = 20) to match the pool.

Scenario: CPU-bound consumer (data transformation). Set ConcurrencyLimit to Environment.ProcessorCount. Going higher wastes context-switching overhead.

Scenario: I/O-bound consumer (HTTP calls to external API). You can set ConcurrencyLimit higher than processor count because threads are waiting on I/O, not using CPU.

COMMON MISTAKES

1. Setting concurrency too high for CPU-bound work, causing thread contention.
2. Not considering shared resource limits (database connections, file handles, API rate limits).
3. Using synchronous blocking code in consumers (Task.Result, .Wait()), which occupies ThreadPool threads without doing work.


==============================================================================

2.9 DURABLE VS TRANSIENT QUEUES
==============================================================================

BASIC LEVEL

DETAILED EXPLANATION

DURABLE QUEUES
Survive RabbitMQ broker restart. The queue metadata (name, properties, bindings) is persisted to disk. Messages in a durable queue are NOT automatically persisted; that depends on message persistence (section 2.10).

TRANSIENT (NON-DURABLE) QUEUES
Lost when RabbitMQ restarts. All messages in the queue are lost. Useful for ephemeral data like real-time metrics or temporary reply queues.

HOW MASSTRANSIT IMPLEMENTS IT

MassTransit creates durable queues by default. This is the correct choice for virtually all production scenarios.

    cfg.ReceiveEndpoint("order-processing", e =>
    {
        e.Durable = true;  // Default
        // e.Durable = false; // Transient, rarely used
    });

MassTransit's temporary response queues (used by IRequestClient) are non-durable, auto-delete, and exclusive. They are created per-bus instance and automatically cleaned up.

COMMON MISTAKES

1. Making a queue non-durable in production, losing messages on broker restart.
2. Confusing queue durability with message persistence. A durable queue with non-persistent messages still loses the messages on restart.
3. Changing durability on an existing queue. RabbitMQ does not allow changing queue properties. You must delete and recreate.


==============================================================================

2.10 PERSISTENT MESSAGES
==============================================================================

BASIC LEVEL

DETAILED EXPLANATION

A persistent message has its delivery mode set to 2, telling RabbitMQ to write the message to disk. Combined with a durable queue, this ensures the message survives broker restart.

WITHOUT persistence: Message is held in memory only. Broker restart = message lost.
WITH persistence: Message is written to disk. Broker restart = message preserved.

INTERNAL WORKING

When a persistent message is published:
1. RabbitMQ receives the message.
2. RabbitMQ writes the message to a write-ahead log on disk.
3. If publisher confirms are enabled, RabbitMQ sends a confirm to the publisher after the write.
4. The message is also held in memory for fast delivery to consumers.
5. Under memory pressure, RabbitMQ may page persistent messages to disk and evict from memory.

HOW MASSTRANSIT IMPLEMENTS IT

MassTransit marks all messages as persistent by default. This is the correct default for production systems.

    // MassTransit sets DeliveryMode = 2 (persistent) automatically
    // No configuration needed

For scenarios where you want non-persistent messages (ephemeral, high-throughput metrics):

    await _publishEndpoint.Publish<IMetricEvent>(new { ... }, ctx =>
    {
        ctx.Durable = false; // Non-persistent message
    });

PERFORMANCE IMPLICATIONS

- Persistent messages have higher publish latency due to disk writes.
- Disk I/O becomes the bottleneck for high-throughput persistent messaging.
- Use SSD storage for RabbitMQ data directory.
- Lazy queues can help manage memory by paging persistent messages to disk aggressively.
- Publisher confirms add latency but ensure the message reached the broker's disk.


==============================================================================

2.11 DEAD-LETTER EXCHANGES
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

A Dead-Letter Exchange (DLX) is a RabbitMQ feature where messages that cannot be processed are automatically routed to a designated exchange. Messages are dead-lettered when:

1. The message is rejected (NACKed) with requeue=false.
2. The message TTL expires.
3. The queue reaches its max-length limit.

This is a RabbitMQ-native feature, separate from MassTransit's error queues.

INTERNAL WORKING

Configuration on the queue:
    x-dead-letter-exchange: the exchange to route dead-lettered messages to.
    x-dead-letter-routing-key: optional routing key override for dead-lettered messages.

When a message is dead-lettered:
1. RabbitMQ removes the message from the source queue.
2. The message is routed through the DLX using the dead-letter routing key.
3. If the DLX has bound queues, the message lands there.
4. The message headers include "x-death" with information about why it was dead-lettered and from which queue.

HOW MASSTRANSIT IMPLEMENTS IT

MassTransit creates its own error handling mechanism (_error queues) that sits on top of RabbitMQ; it does not rely on RabbitMQ's DLX by default. However, you can configure DLX when needed:

    cfg.ReceiveEndpoint("order-processing", e =>
    {
        e.SetQueueArgument("x-dead-letter-exchange", "dead-letters");
        e.SetQueueArgument("x-dead-letter-routing-key", "order-processing-dead");
    });

When should you use RabbitMQ DLX vs MassTransit error queues?
- Use MassTransit error queues (default) for application-level failures. They include exception details and support replay.
- Use RabbitMQ DLX for infrastructure-level concerns like TTL expiration or queue overflow.

REAL-WORLD SCENARIOS

Scenario: Queue max-length set to 100,000 messages. When the queue is full, new messages are dead-lettered to an overflow exchange, which routes to a less-priority processing queue or notifies operations.

Scenario: Delayed retry using DLX. Messages are NACKed to a TTL queue. After TTL expires, they are dead-lettered back to the original queue. This is an alternative to the delayed message exchange plugin.


==============================================================================

2.12 TTL (TIME-TO-LIVE)
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

TTL controls how long a message or queue entry lives before being discarded or dead-lettered.

MESSAGE TTL (per-message):
Set by the publisher. Each message can have its own expiration.

    await _publishEndpoint.Publish<INotification>(new { ... }, ctx =>
    {
        ctx.TimeToLive = TimeSpan.FromMinutes(30);
    });

QUEUE TTL (per-queue):
Set on the queue. All messages in the queue expire after the configured duration.

    e.SetQueueArgument("x-message-ttl", 1800000); // 30 minutes in milliseconds

QUEUE EXPIRY (x-expires):
The queue itself is deleted if unused for the specified duration. "Unused" means no consumers and no messages.

    e.SetQueueArgument("x-expires", 3600000); // Queue deleted after 1 hour of inactivity

INTERNAL WORKING

RabbitMQ checks TTL lazily for efficiency. Messages are not removed the instant they expire. They are removed:
- When they reach the head of the queue and are about to be delivered.
- During periodic cleanup.

For per-message TTL, messages deeper in the queue may have already expired but are not cleaned up until they reach the head. This means queue depth might report expired messages.

HOW MASSTRANSIT IMPLEMENTS IT

MassTransit supports message-level TTL through the TimeToLive property on the publish/send context. Queue-level TTL is configured through queue arguments.

For request-response, MassTransit sets a TTL equal to the request timeout:

    // Request timeout of 30s means the response message has TTL of 30s
    var client = _clientFactory.CreateRequestClient<ValidateOrder>(
        timeout: TimeSpan.FromSeconds(30));

REAL-WORLD SCENARIOS

Scenario: Notification messages that become irrelevant after 1 hour. Set per-message TTL. If the notification consumer is down for 2 hours, expired notifications are automatically discarded (or dead-lettered if DLX is configured).

Scenario: Temporary queues for batch processing. Set x-expires so the queue is automatically cleaned up after the batch job completes.

COMMON MISTAKES

1. Setting very short TTL on critical messages, causing message loss during consumer outages.
2. Not configuring DLX with TTL, causing expired messages to be silently discarded instead of landing in a dead-letter queue for inspection.
3. Confusion between x-message-ttl (message expiration) and x-expires (queue deletion).


==============================================================================

2.13 PRIORITY QUEUES
==============================================================================

ADVANCED LEVEL

DETAILED EXPLANATION

RabbitMQ supports priority queues where messages with higher priority are delivered before messages with lower priority.

Configuration:
    e.SetQueueArgument("x-max-priority", 10); // Priority levels 0-10

Publishing with priority:
    await _publishEndpoint.Publish<IOrderPlaced>(new { ... }, ctx =>
    {
        ctx.Headers.Set("x-priority", 5);
    });

INTERNAL WORKING

RabbitMQ maintains separate internal sub-queues for each priority level. When delivering, it drains higher-priority sub-queues first. This has memory and performance overhead proportional to the number of priority levels.

Priority levels should be kept small (1-10). Using 255 levels creates 255 internal sub-queues per queue, wasting resources.

Priority queues do NOT work well with prefetch > 1 because the consumer pre-fetches messages before priority ordering can take effect. For strict priority ordering:
  PrefetchCount = 1 (significant throughput reduction)

HOW MASSTRANSIT IMPLEMENTS IT

MassTransit does not natively support priority queues through a first-class API. You configure them through raw queue arguments and message headers.

A better pattern in MassTransit is to use SEPARATE QUEUES for different priorities:
    cfg.ReceiveEndpoint("orders-high-priority", e =>
    {
        e.ConcurrentMessageLimit = 16;
        e.ConfigureConsumer<HighPriorityOrderConsumer>(context);
    });
    cfg.ReceiveEndpoint("orders-low-priority", e =>
    {
        e.ConcurrentMessageLimit = 4;  // Fewer resources for low priority
        e.ConfigureConsumer<LowPriorityOrderConsumer>(context);
    });

This gives more control and avoids the prefetch/priority interaction problem.

REAL-WORLD SCENARIOS

Scenario: Order processing where premium customers should be processed before free-tier customers. Use separate queues with different concurrency limits rather than priority queues.

Scenario: Alert system where critical alerts must be processed immediately even when the queue is backed up with informational alerts. Priority queues with low prefetch could work, but separate queues are more predictable.

COMMON MISTAKES

1. Using priority queues with high prefetch count, negating the priority effect.
2. Using too many priority levels, wasting internal resources.
3. Expecting strict priority ordering with competing consumers (each consumer pulls independently).


==============================================================================

2.14 MESSAGE BROKER CLUSTERING
==============================================================================

ADVANCED LEVEL

DETAILED EXPLANATION

RabbitMQ clustering provides high availability and data redundancy. A cluster consists of multiple RabbitMQ nodes that share user definitions, virtual hosts, permissions, and topology (exchange/queue/binding metadata).

CLUSTER TYPES

Metadata clustering (default):
  All nodes share metadata (exchange definitions, queue definitions, bindings, users).
  Queue DATA is stored only on the node where the queue was declared.
  If that node goes down, the queue and its data are unavailable.

Quorum queues (recommended for production):
  Queue data is replicated across multiple nodes using the Raft consensus algorithm.
  A majority of nodes must be available for the queue to be writable.
  Provides strong consistency and automatic leader election.

Classic mirrored queues (deprecated in RabbitMQ 4.0):
  Queue is mirrored to specified nodes using a synchronous replication protocol.
  Less safe than quorum queues (can lose messages in certain failure scenarios).

INTERNAL WORKING OF QUORUM QUEUES

1. One node is elected as the leader for each queue.
2. All publishes go to the leader.
3. The leader replicates the message to followers using Raft.
4. Once a majority confirms, the message is committed.
5. If the leader fails, a follower with the most recent state is elected as the new leader.
6. Consumers can connect to any node; non-leader nodes proxy to the leader.

HOW MASSTRANSIT IMPLEMENTS IT

For cluster connection:
    cfg.Host("rabbitmq-cluster", h =>
    {
        h.Username("admin");
        h.Password("admin");
        h.UseCluster(c =>
        {
            c.Node("rabbit-1");
            c.Node("rabbit-2");
            c.Node("rabbit-3");
        });
    });

MassTransit automatically reconnects to available nodes if one goes down. The UseCluster configuration provides the list of nodes for initial connection and failover.

For quorum queues:
    cfg.ConfigureEndpoints(context, e =>
    {
        e.SetQuorumQueue(3);
    });

REAL-WORLD PRODUCTION CONFIGURATION

1. Minimum 3 nodes for quorum queues (allows 1 node failure).
2. 5 nodes for mission-critical systems (allows 2 node failures).
3. Place nodes in different availability zones for infrastructure fault tolerance.
4. Use a load balancer in front of the cluster nodes for connection distribution.
5. Monitor cluster partition events and queue lag between leader and followers.
6. Set up alarms for disk space, memory, and file descriptor usage.

COMMON MISTAKES

1. Running a single RabbitMQ node in production. Any failure = complete messaging outage.
2. Not using quorum queues. Classic queues on a cluster have no built-in data replication.
3. Network latency between cluster nodes causing Raft timeouts and unnecessary leader elections.
4. Not planning for cluster rolling upgrades. Test the upgrade procedure on a non-production cluster first.

FAILURE SCENARIOS

- One node failure in a 3-node quorum cluster: Other two nodes form majority, queue operations continue. Some client reconnections may be needed.
- Two node failure in a 3-node cluster: No majority. Quorum queues become read-only (no new publishes accepted). System is effectively down for messaging.
- Network partition (split brain): Quorum queues handle this through Raft consensus. The minority side cannot accept writes. Classic queues in a partition can result in data loss.


==============================================================================
END OF SECTION 2
==============================================================================
