DISTRIBUTED SYSTEMS INTERVIEW PREPARATION GUIDE FOR SENIOR .NET DEVELOPERS
SECTION 7 - PERFORMANCE AND SCALABILITY
==============================================================================

TABLE OF CONTENTS
  7.1  Consumer Throughput Optimization
  7.2  Prefetch Count Tuning
  7.3  Concurrency Configuration
  7.4  Message Batching
  7.5  Horizontal Scaling Consumers
  7.6  Message Size Optimization
  7.7  RabbitMQ Performance Tuning
  7.8  Database Access Patterns in Consumers
  7.9  Memory Management in High-Throughput Consumers
  7.10 Backpressure Strategies
  7.11 Load Shedding
  7.12 Performance Testing

==============================================================================

7.1 CONSUMER THROUGHPUT OPTIMIZATION
==============================================================================

INTERMEDIATE LEVEL

Consumer throughput = number of messages processed per second per instance.

Formula: Throughput = ConcurrentConsumers / AverageProcessingTime

If a consumer takes 100ms average and has 10 concurrent consumers:
    Throughput = 10 / 0.1 = 100 messages/second per instance.

OPTIMIZATION STRATEGIES:

1. Increase concurrency (for I/O-bound consumers):
    e.ConcurrentMessageLimit = 32;  // Up from default of 1
    e.PrefetchCount = 48;           // Prefetch slightly more than concurrency

2. Reduce processing time:
    - Optimize database queries (add indexes, reduce round trips).
    - Use async I/O throughout (no .Result or .Wait()).
    - Batch database operations where possible.
    - Cache frequently accessed data.

3. Scale horizontally: Run multiple instances of the consumer service.
    Kubernetes: replicas: 5 in deployment spec.
    Each instance gets its own set of concurrent consumers.
    Total throughput = instances * per-instance throughput.

4. Partition workload: Use consistent hashing to distribute messages across
    dedicated consumer groups by a partition key (e.g., customer region).

COMMON MISTAKES:
1. Setting concurrency too high without considering database connection pool limits.
    16 concurrent consumers * 5 instances = 80 database connections minimum.
2. Increasing prefetch without increasing concurrency (messages buffered but not processed).
3. Not measuring actual throughput before and after optimization.


==============================================================================

7.2 PREFETCH COUNT TUNING
==============================================================================

INTERMEDIATE LEVEL

Prefetch count is the number of messages RabbitMQ sends to a consumer before waiting
for acknowledgements. It determines how many messages are "in flight" at the consumer.

LOW PREFETCH (1-5): Good for slow consumers, ensures even distribution across consumers.
    Each message is dispatched one at a time. Low throughput but fair distribution.

HIGH PREFETCH (50-200): Good for fast consumers, reduces network round trips.
    Many messages buffered at the consumer. Higher throughput but uneven distribution.

OPTIMAL SETTING: Prefetch = ConcurrentMessageLimit + buffer (typically 1.5x concurrency).

    e.ConcurrentMessageLimit = 20;
    e.PrefetchCount = 30;  // 1.5x concurrency, keeps the pipeline full

If prefetch is too low: Consumer finishes a message, has to wait for broker to send next.
If prefetch is too high: Messages pile up at one consumer while others sit idle.

MassTransit default: PrefetchCount = ConcurrentMessageLimit * 2 (usually a good default).

REAL-WORLD SCENARIO: Consumer takes 500ms to process. With prefetch=1, throughput is
2 msgs/sec per consumer thread (most time spent waiting for next message delivery).
With prefetch=10 and concurrency=10, throughput jumps to 20 msgs/sec per instance.


==============================================================================

7.3 CONCURRENCY CONFIGURATION
==============================================================================

INTERMEDIATE LEVEL

MassTransit offers multiple concurrency controls:

    cfg.ReceiveEndpoint("order-processing", e =>
    {
        e.ConcurrentMessageLimit = 16;  // Max concurrent messages being processed
        e.PrefetchCount = 24;
    });

FACTORS FOR CHOOSING CONCURRENCY:

I/O-bound consumers (HTTP calls, DB queries): Higher concurrency (16-64).
    Threads spend most time waiting for I/O. More concurrent work = better utilization.

CPU-bound consumers (calculations, transformations): Lower concurrency (1-4).
    More threads than CPU cores cause context switching overhead.

Database-bound consumers: Limit to database connection pool size.
    If pool = 20 connections and 3 instances: max concurrency = 20/3 = ~6 per instance.

External API-bound consumers: Limit to API rate limit.
    If API allows 100 req/sec and you have 5 instances: ~20 concurrency per instance.


==============================================================================

7.4 MESSAGE BATCHING
==============================================================================

ADVANCED LEVEL

MassTransit supports batch consumers that receive multiple messages at once:

    public class BatchOrderConsumer : IConsumer<Batch<IOrderPlaced>>
    {
        public async Task Consume(ConsumeContext<Batch<IOrderPlaced>> context)
        {
            var orders = context.Message.Select(m => new Order
            {
                OrderId = m.Message.OrderId,
                Amount = m.Message.Amount
            }).ToList();

            // Single database round trip for all messages in batch
            await _dbContext.Orders.AddRangeAsync(orders);
            await _dbContext.SaveChangesAsync();

            _logger.LogInformation("Batch processed {Count} orders", orders.Count);
        }
    }

    // Configuration
    cfg.ReceiveEndpoint("batch-orders", e =>
    {
        e.PrefetchCount = 100;
        e.ConfigureConsumer<BatchOrderConsumer>(context, c =>
        {
            c.Options<BatchOptions>(o => o
                .SetMessageLimit(50)          // Max 50 messages per batch
                .SetTimeLimit(TimeSpan.FromSeconds(5))  // Or 5 seconds, whichever first
                .SetConcurrencyLimit(4));      // Max 4 concurrent batches
        });
    });

USE WHEN: High-volume inserts, bulk API calls, aggregation operations.
DO NOT USE: When each message needs individual error handling or compensation.

COMMON MISTAKES:
1. Setting batch size too large, causing memory pressure.
2. Not handling partial failures within a batch (one fails, all retry).
3. Not setting a time limit (batch waits forever for enough messages during low traffic).


==============================================================================

7.5 HORIZONTAL SCALING CONSUMERS
==============================================================================

INTERMEDIATE LEVEL

Horizontal scaling means running multiple instances of a consumer service.

HOW RabbitMQ distributes messages across instances:
- Competing consumers: All instances connect to the same queue.
- Round-robin (default): RabbitMQ distributes messages evenly.
- With prefetch: Distribution respects consumer capacity (prefetch count).

KUBERNETES SCALING:

    // Deployment: static scaling
    spec:
      replicas: 5

    // HPA: auto-scaling based on metrics
    apiVersion: autoscaling/v2
    kind: HorizontalPodAutoscaler
    spec:
      scaleTargetRef:
        name: order-consumer
      minReplicas: 2
      maxReplicas: 20
      metrics:
      - type: External
        external:
          metric:
            name: rabbitmq_queue_messages
            selector:
              matchLabels:
                queue: order-processing
          target:
            type: AverageValue
            averageValue: 100  // Scale up when queue depth > 100 per pod

SCALING CONSIDERATIONS:
1. Database connection limits: 5 instances * 20 concurrency = 100 DB connections.
2. External API rate limits: Total rate across all instances must respect limits.
3. Message ordering: Competing consumers do NOT guarantee ordering. If ordering matters,
   use consistent hashing or single consumer per partition.
4. Saga concurrency: More instances = more optimistic concurrency conflicts.


==============================================================================

7.6 MESSAGE SIZE OPTIMIZATION
==============================================================================

BASIC LEVEL

Smaller messages = faster serialization, less network bandwidth, less broker memory.

GUIDELINES:
- Keep messages under 1KB for optimal performance.
- Never exceed 1MB (broker memory pressure, serialization overhead).
- Use claim check pattern for large payloads (see Section 6.9).

STRATEGIES:
1. Send IDs, not data: Send OrderId instead of the full Order object.
    The consumer queries its own database for the complete data.

2. Use events for facts, commands for actions:
    // BAD: Contains entire order data
    Publish<IOrderPlaced>(new { Order = fullOrderObject });

    // GOOD: Contains only identifiers and essential fields
    Publish<IOrderPlaced>(new { OrderId, CustomerId, TotalAmount, ItemCount });

3. Avoid nested objects when flat fields suffice.


==============================================================================

7.7 RABBITMQ PERFORMANCE TUNING
==============================================================================

ADVANCED LEVEL

BROKER-LEVEL TUNING:

1. Lazy queues: Store messages on disk instead of RAM. Better for large queues.
    cfg.ReceiveEndpoint("high-volume", e =>
    {
        e.SetQueueArgument("x-queue-mode", "lazy");
    });

2. Quorum queues (RabbitMQ 3.8+): Replicated queues using Raft consensus.
    Better durability and consistency than mirrored queues.
    cfg.ReceiveEndpoint("critical-orders", e =>
    {
        e.SetQuorumQueue();
    });

3. Memory and disk thresholds:
    vm_memory_high_watermark.relative = 0.6  // Flow control at 60% memory
    disk_free_limit.relative = 2.0           // 2x disk space for safety

4. Connection and channel tuning:
    - One connection per service instance.
    - One channel per consumer endpoint.
    - Avoid opening/closing channels per message.

5. Publisher confirms for guaranteed delivery:
    cfg.Host("rabbitmq://localhost", h =>
    {
        h.PublisherConfirmation = true;  // Default in MassTransit
    });


==============================================================================

7.8 DATABASE ACCESS PATTERNS IN CONSUMERS
==============================================================================

INTERMEDIATE LEVEL

Database access is the most common bottleneck in message consumers.

ANTI-PATTERNS:

1. N+1 queries:
    // BAD: 1 query per item in each message
    foreach (var item in message.Items)
    {
        var product = await _db.Products.FindAsync(item.ProductId);
    }

    // GOOD: Single query for all items
    var productIds = message.Items.Select(i => i.ProductId).ToList();
    var products = await _db.Products
        .Where(p => productIds.Contains(p.Id)).ToListAsync();

2. Large transaction scopes:
    // BAD: Transaction spans external API call
    using var tx = await _db.Database.BeginTransactionAsync();
    var result = await _externalApi.Call();  // Holds DB transaction open!
    _db.Orders.Add(new Order { ... });
    await tx.CommitAsync();

    // GOOD: Minimize transaction scope
    var result = await _externalApi.Call();
    using var tx = await _db.Database.BeginTransactionAsync();
    _db.Orders.Add(new Order { ... });
    await tx.CommitAsync();

3. DbContext lifetime: EF Core DbContext is not thread-safe.
    With concurrent consumers, each must have its own DbContext scope.
    Use scoped DI registration (default in ASP.NET Core).


==============================================================================

7.9 MEMORY MANAGEMENT IN HIGH-THROUGHPUT CONSUMERS
==============================================================================

ADVANCED LEVEL

High-throughput consumers can create GC pressure:

1. Large Object Heap (LOH) pressure: Allocating large arrays (>85KB) per message.
    Use ArrayPool<T> for buffer reuse.

2. String allocations: Excessive string concatenation in logging or serialization.
    Use StringBuilder or structured logging templates.

3. Message deserialization: Each message creates new objects.
    MassTransit uses System.Text.Json by default (efficient).

4. DbContext tracking: EF Core tracks entities for change detection.
    For read-only operations: _db.Products.AsNoTracking().ToListAsync();


==============================================================================

7.10 BACKPRESSURE STRATEGIES
==============================================================================

ADVANCED LEVEL

Backpressure prevents a fast producer from overwhelming a slow consumer.

RABBITMQ FLOW CONTROL (automatic):
    When broker memory exceeds high watermark, it blocks publishers.
    Producers cannot send new messages until memory drops.

CONSUMER-LEVEL BACKPRESSURE:
    Prefetch count naturally acts as backpressure. Consumer receives at most
    PrefetchCount unacked messages. Publisher can still write to the queue,
    but consumer processes at its own pace.

APPLICATION-LEVEL BACKPRESSURE:
    Return HTTP 429 or 503 to upstream callers when queue depth exceeds threshold.

    public class OrdersController : ControllerBase
    {
        [HttpPost]
        public async Task<IActionResult> CreateOrder(CreateOrderRequest request)
        {
            var queueDepth = await _monitoring.GetQueueDepth("order-processing");
            if (queueDepth > 10000)
            {
                return StatusCode(503, "System at capacity. Please retry later.");
            }
            await _publishEndpoint.Publish<IOrderPlaced>(new { ... });
            return Accepted();
        }
    }


==============================================================================

7.11 LOAD SHEDDING
==============================================================================

ADVANCED LEVEL

Load shedding intentionally drops lower-priority work to protect critical paths.

PRIORITY-BASED SHEDDING:
    Use RabbitMQ priority queues. High-priority messages processed first.
    Low-priority messages may be dropped (TTL) during peak load.

    cfg.ReceiveEndpoint("notifications", e =>
    {
        e.SetQueueArgument("x-max-priority", 10);
    });

    // Publishing with priority
    await context.Publish<INotification>(new { ... },
        ctx => ctx.SetPriority(message.IsUrgent ? 9 : 1));

TTL-BASED SHEDDING:
    Messages expire after TTL. If a consumer cannot process them in time, they are
    automatically dead-lettered or discarded.

    cfg.ReceiveEndpoint("time-sensitive", e =>
    {
        e.SetQueueArgument("x-message-ttl", 300000); // 5 minutes
    });


==============================================================================

7.12 PERFORMANCE TESTING
==============================================================================

ADVANCED LEVEL

LOAD TESTING MESSAGING SYSTEMS:

1. Use MassTransit test harness for unit-level throughput testing:
    var harness = new InMemoryTestHarness();
    harness.Consumer<OrderConsumer>();
    await harness.Start();
    // Publish 10000 messages, measure completion time

2. Use a dedicated load testing tool for RabbitMQ:
    - PerfTest (RabbitMQ's built-in tool): rabbitmq-perf-test
    - k6 with AMQP extension for end-to-end scenarios.
    - Custom .NET load generator publishing messages at controlled rates.

3. Key metrics to track during load testing:
    - Messages published per second
    - Messages consumed per second
    - P50, P95, P99 consumer processing latency
    - Queue depth over time
    - Error rate
    - Memory and CPU usage
    - Database connection pool exhaustion
    - GC pause duration

4. Establish performance baselines:
    Run load tests before optimization. Document baseline metrics.
    After optimization, compare against baseline.
    Include in CI/CD pipeline for regression detection.


==============================================================================
END OF SECTION 7
==============================================================================
