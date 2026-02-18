# Section 7: Performance and Scalability

> **Part 7 of 8** — Distributed Systems & MassTransit Interview Guide  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

1. [Consumer Throughput Optimization](#71-consumer-throughput-optimization)
2. [Prefetch Count Tuning](#72-prefetch-count-tuning)
3. [Concurrency Configuration](#73-concurrency-configuration)
4. [Message Batching](#74-message-batching)
5. [Horizontal Scaling Consumers](#75-horizontal-scaling-consumers)
6. [Message Size Optimization](#76-message-size-optimization)
7. [RabbitMQ Performance Tuning](#77-rabbitmq-performance-tuning)
8. [Database Access Patterns in Consumers](#78-database-access-patterns-in-consumers)
9. [Memory Management in High-Throughput Consumers](#79-memory-management-in-high-throughput-consumers)
10. [Backpressure Strategies](#710-backpressure-strategies)
11. [Load Shedding](#711-load-shedding)
12. [Performance Testing](#712-performance-testing)

---

## 7.1 Consumer Throughput Optimization

**Intermediate**

Consumer throughput is defined as the number of messages processed per second per instance.

**Formula:** `Throughput = ConcurrentConsumers / AverageProcessingTime`

> **Example:** If a consumer takes 100ms average and has 10 concurrent consumers:  
> `Throughput = 10 / 0.1 = 100 messages/second per instance`.

### Optimization Strategies

1.  **Increase Concurrency (for I/O-bound consumers):**
    If your consumer spends most time waiting for DB or HTTP calls, increasing concurrency allows other threads to work while one waits.
    ```csharp
    e.ConcurrentMessageLimit = 32;  // Up from default of 1
    e.PrefetchCount = 48;           // Prefetch slightly more than concurrency
    ```

2.  **Reduce Processing Time:**
    -   Optimize database queries (add indexes, reduce round trips).
    -   Use async I/O throughout (no `.Result` or `.Wait()`).
    -   Batch database operations where possible.
    -   Cache frequently accessed data.

3.  **Scale Horizontally:**
    Run multiple instances of the consumer service (e.g., Kubernetes `replicas: 5`). Each instance gets its own set of concurrent consumers.
    `Total Throughput = Instances * Per-Instance Throughput`.

4.  **Partition Workload:**
    Use consistent hashing to distribute messages across dedicated consumer groups by a partition key (e.g., customer region), ensuring hot partitions don't block the entire system.

### ⚠️ Common Mistakes
1.  Setting concurrency too high **without considering database connection pool limits**. (16 concurrent consumers * 5 instances = 80 database connections minimum).
2.  Increasing prefetch **without increasing concurrency** (messages buffered in memory but not processed).
3.  Not measuring actual throughput **before and after** optimization.

---

## 7.2 Prefetch Count Tuning

**Intermediate**

**Prefetch count** is the number of messages RabbitMQ sends to a consumer before waiting for acknowledgements. It determines how many messages are "in flight" (buffered) at the consumer.

-   **LOW PREFETCH (1-5):** Good for **slow consumers**, ensuring even distribution across consumers. Each message is dispatched one at a time. Low throughput but fair distribution.
-   **HIGH PREFETCH (50-200):** Good for **fast consumers**, reducing network round trips. Many messages buffered at the consumer. Higher throughput but uneven distribution (one consumer might hog messages).

**OPTIMAL SETTING:** `Prefetch = ConcurrentMessageLimit + buffer (typically 1.5x concurrency)`.

```csharp
e.ConcurrentMessageLimit = 20;
e.PrefetchCount = 30;  // 1.5x concurrency, keeps the pipeline full
```

> **MassTransit Default:** `PrefetchCount = ConcurrentMessageLimit * 2` (usually a good default).

**Real-World Scenario:** Consumer takes 500ms to process. With `prefetch=1`, throughput is 2 msgs/sec per consumer thread (most time spent waiting for next message delivery). With `prefetch=10` and `concurrency=10`, throughput jumps to 20 msgs/sec per instance.

---

## 7.3 Concurrency Configuration

**Intermediate**

MassTransit offers multiple concurrency controls:

```csharp
cfg.ReceiveEndpoint("order-processing", e =>
{
    e.ConcurrentMessageLimit = 16;  // Max concurrent messages being processed
    e.PrefetchCount = 24;
});
```

### Factors for Choosing Concurrency

1.  **I/O-Bound Consumers (HTTP calls, DB queries):** Higher concurrency (16-64). Threads spend most time waiting for I/O. More concurrent work = better utilization.
2.  **CPU-Bound Consumers (calculations, transformations):** Lower concurrency (1-4). More threads than CPU cores cause context switching overhead.
3.  **Database-Bound Consumers:** Limit to database connection pool size. If pool = 20 connections and 3 instances, max concurrency = `20 / 3 = ~6` per instance.
4.  **External API-Bound Consumers:** Limit to API rate limit. If API allows 100 req/sec and you have 5 instances, max concurrency = `100 / 5 = 20` per instance.

---

## 7.4 Message Batching

**Advanced**

MassTransit supports **batch consumers** that receive multiple messages at once to reduce I/O overhead.

```csharp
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
```

**USE WHEN:** High-volume inserts, bulk API calls, aggregation operations.
**DO NOT USE:** When each message needs individual error handling or compensation.

### ⚠️ Common Mistakes
1.  Setting batch size **too large**, causing memory pressure.
2.  Not handling **partial failures** within a batch (one fails, typically whole batch retries).
3.  Not setting a **time limit** (batch waits forever for enough messages during low traffic).

---

## 7.5 Horizontal Scaling Consumers

**Intermediate**

Horizontal scaling means running multiple instances of a consumer service.

**How RabbitMQ distributes messages:**
-   **Competing Consumers:** All instances connect to the same queue.
-   **Round-Robin (Default):** RabbitMQ distributes messages evenly.
-   **With Prefetch:** Distribution respects consumer capacity.

### Kubernetes Scaling

```yaml
# Deployment: static scaling
spec:
  replicas: 5

# HPA: auto-scaling based on metrics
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
        averageValue: 100  # Scale up when queue depth > 100 per pod
```

### Scaling Considerations
1.  **Database Connection Limits:** 5 instances * 20 concurrency = 100 DB connections.
2.  **External API Rate Limits:** Total rate across all instances must respect limits.
3.  **Message Ordering:** Competing consumers do NOT guarantee ordering. If ordering matters, use consistent hashing or single consumer per partition.
4.  **Saga Concurrency:** More instances = more optimistic concurrency conflicts.

---

## 7.6 Message Size Optimization

**Basic**

Smaller messages = faster serialization, less network bandwidth, less broker memory.

**Guidelines:**
-   **Optimal:** < 1KB
-   **Maximum:** < 1MB (broker memory pressure, serialization overhead)
-   **Large Payloads:** Use Claim Check Pattern (Section 6.9)

**Strategies:**
1.  **Send IDs, not data:** Send `OrderId` instead of the full Order object. The consumer queries its own database for the complete data.
2.  **Use events for facts, commands for actions:**
    ```csharp
    // BAD: Contains entire order data
    Publish<IOrderPlaced>(new { Order = fullOrderObject });

    // GOOD: Contains only identifiers and essential fields
    Publish<IOrderPlaced>(new { OrderId, CustomerId, TotalAmount, ItemCount });
    ```
3.  **Avoid nested objects** when flat fields suffice.

---

## 7.7 RabbitMQ Performance Tuning

**Advanced**

### Broker-Level Tuning

1.  **Lazy Queues:** Store messages on disk instead of RAM. Better for large queues.
    ```csharp
    cfg.ReceiveEndpoint("high-volume", e =>
    {
        e.SetQueueArgument("x-queue-mode", "lazy");
    });
    ```

2.  **Quorum Queues (RabbitMQ 3.8+):** Replicated queues using Raft consensus. Better durability and consistency than mirrored queues.
    ```csharp
    cfg.ReceiveEndpoint("critical-orders", e =>
    {
        e.SetQuorumQueue();
    });
    ```

3.  **Memory and Disk Thresholds:**
    -   `vm_memory_high_watermark.relative = 0.6` (Flow control triggers at 60% memory)
    -   `disk_free_limit.relative = 2.0` (2x disk space for safety)

4.  **Connection and Channel Tuning:**
    -   One connection per service instance.
    -   One channel per consumer endpoint.
    -   Avoid opening/closing channels per message.

5.  **Publisher Confirms:**
    -   `h.PublisherConfirmation = true;` (Default in MassTransit) for guaranteed delivery.

---

## 7.8 Database Access Patterns in Consumers

**Intermediate**

Database access is the most common bottleneck in message consumers.

### Anti-Patterns

1.  **N+1 Queries:**
    ```csharp
    // BAD: 1 query per item in each message
    foreach (var item in message.Items) { ... }

    // GOOD: Single query for all items
    var productIds = message.Items.Select(i => i.ProductId).ToList();
    var products = await _db.Products.Where(p => productIds.Contains(p.Id)).ToListAsync();
    ```

2.  **Large Transaction Scopes:**
    ```csharp
    // BAD: Transaction spans external API call
    using var tx = await _db.Database.BeginTransactionAsync();
    var result = await _externalApi.Call();  // Holds DB lock while waiting for API!
    _db.Orders.Add(new Order { ... });
    await tx.CommitAsync();

    // GOOD: Minimize transaction scope
    var result = await _externalApi.Call();
    using var tx = await _db.Database.BeginTransactionAsync();
    _db.Orders.Add(new Order { ... });
    await tx.CommitAsync();
    ```

3.  **DbContext Lifetime:** EF Core DbContext is **not thread-safe**. With concurrent consumers, each consumer thread must have its own DbContext scope (handled automatically by Scoped DI).

---

## 7.9 Memory Management in High-Throughput Consumers

**Advanced**

High-throughput consumers can create significant Garbage Collection (GC) pressure.

1.  **Large Object Heap (LOH) Pressure:** Allocating large arrays (>85KB) per message. **Solution:** Use `ArrayPool<T>` for buffer reuse.
2.  **String Allocations:** Excessive string concatenation in logging or serialization. **Solution:** Use `StringBuilder` or structured logging templates.
3.  **Message Deserialization:** Each message creates new objects. MassTransit uses `System.Text.Json` by default (efficient).
4.  **DbContext Tracking:** EF Core tracks entities for change detection. **Solution:** For read-only operations, use `_db.Products.AsNoTracking().ToListAsync()`.

---

## 7.10 Backpressure Strategies

**Advanced**

Backpressure prevents a fast producer from overwhelming a slow consumer.

1.  **RabbitMQ Flow Control (Automatic):** When broker memory exceeds high watermark, it blocks publishers. Producers cannot send new messages until memory drops.
2.  **Consumer-Level Backpressure:** Prefetch count naturally acts as backpressure. Consumer receives at most `PrefetchCount` unacked messages. Publisher can still write to the queue, but consumer processes at its own pace.
3.  **Application-Level Backpressure:** Return HTTP 429 or 503 to upstream callers when downstream queue depth exceeds threshold.

```csharp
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
```

---

## 7.11 Load Shedding

**Advanced**

Load shedding intentionally drops lower-priority work to protect critical paths.

### Priority-Based Shedding
Use RabbitMQ priority queues. High-priority messages processed first. Low-priority messages may be dropped (TTL) during peak load.

```csharp
cfg.ReceiveEndpoint("notifications", e =>
{
    e.SetQueueArgument("x-max-priority", 10);
});

// Publishing with priority
await context.Publish<INotification>(new { ... },
    ctx => ctx.SetPriority(message.IsUrgent ? 9 : 1));
```

### TTL-Based Shedding
Messages expire after TTL. If a consumer cannot process them in time, they are automatically dead-lettered or discarded.

```csharp
cfg.ReceiveEndpoint("time-sensitive", e =>
{
    e.SetQueueArgument("x-message-ttl", 300000); // 5 minutes
});
```

---

## 7.12 Performance Testing

**Advanced**

### Load Testing Messaging Systems

1.  **MassTransit Test Harness:** Use for unit-level throughput testing.
    ```csharp
    var harness = new InMemoryTestHarness();
    harness.Consumer<OrderConsumer>();
    await harness.Start();
    // Publish 10000 messages, measure completion time
    ```

2.  **RabbitMQ PerfTest:** Built-in tool (`rabbitmq-perf-test`) to benchmark the broker itself.

3.  **k6 with AMQP:** Use k6 with xk6-amqp extension for end-to-end load testing scenarios.

4.  **Key Metrics to Track:**
    -   Messages published/consumed per second.
    -   P50, P95, P99 consumer processing latency.
    -   Queue depth over time.
    -   Error rate.
    -   Memory and CPU usage.
    -   Database connection pool exhaustion.

5.  **Baseline & Regression:** Run load tests before optimization to establish a baseline. Include performance tests in CI/CD pipeline to detect regressions.

---
