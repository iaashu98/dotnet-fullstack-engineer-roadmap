# Section 5: Observability and Debugging in Distributed Systems

> **Part 5 of 8** — Distributed Systems & MassTransit Interview Guide  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

1. [Structured Logging](#51-structured-logging)
2. [Correlation ID Propagation](#52-correlation-id-propagation)
3. [Distributed Tracing](#53-distributed-tracing)
4. [OpenTelemetry in .NET](#54-opentelemetry-in-net)
5. [Logging Integration with MassTransit](#55-logging-integration-with-masstransit)
6. [Message-Level Logging Best Practices](#56-message-level-logging-best-practices)
7. [Detecting Stuck Messages](#57-detecting-stuck-messages)
8. [Debugging Message Replay](#58-debugging-message-replay)
9. [Monitoring Queue Depth](#59-monitoring-queue-depth)
10. [Identifying Bottlenecks](#510-identifying-bottlenecks)
11. [Metrics Collection](#511-metrics-collection)
12. [Handling Consumer Crashes](#512-handling-consumer-crashes)
13. [Health Checks](#513-health-checks)
14. [Tracing a Request Across Services](#514-tracing-a-request-across-services)
15. [Debugging Saga Failures](#515-debugging-saga-failures)
16. [Handling Message Duplication](#516-handling-message-duplication)
17. [Identifying Performance Hotspots](#517-identifying-performance-hotspots)

---

## 5.1 Structured Logging

**🔹 Basic**

**Structured logging** captures log data as key-value pairs rather than flat strings.

```csharp
_logger.LogInformation(
    "Processing order {OrderId} for customer {CustomerId} amount {Amount}",
    orderId, customerId, amount);
```

This creates **searchable properties** in log aggregation tools (Seq, ELK, Application Insights).

MassTransit automatically adds to the log scope: `MessageId`, `ConversationId`, `CorrelationId`, `SourceAddress`, `DestinationAddress`, `MessageType`, and `ConsumerType`.

### Production Setup with Serilog

```csharp
builder.Host.UseSerilog((context, config) =>
{
    config
        .Enrich.FromLogContext()
        .Enrich.WithProperty("ServiceName", "OrderService")
        .WriteTo.Console(new CompactJsonFormatter())
        .WriteTo.Seq("http://seq-server:5341");
});
```

### ⚠️ Common Mistakes

1. Using **string interpolation** (`$"Processing {orderId}"`) instead of message templates
2. Logging **sensitive data** (PII, passwords) without redaction
3. **Over-logging** at Information level in consumers, creating massive volumes

---

## 5.2 Correlation ID Propagation

**🔸 Intermediate**

MassTransit uses three key identifiers:

| ID | Purpose | Propagation |
|----|---------|-------------|
| **`ConversationId`** | Auto-generated on first message | Auto-propagated to all downstream |
| **`CorrelationId`** | Business entity ID (OrderId) | Set by application |
| **`InitiatorId`** | MessageId of the triggering message | Auto-set |

### Propagation Across Boundaries

```csharp
// HTTP → Messaging (automatic via Activity)
await _publishEndpoint.Publish<IOrderPlaced>(new { OrderId = orderId });

// Messaging → HTTP (manual)
_httpClient.DefaultRequestHeaders.Add("X-Correlation-Id",
    context.CorrelationId?.ToString());

// Messaging → Messaging (automatic within consumers)
await context.Publish<IPaymentRequested>(new { OrderId = context.Message.OrderId });
```

> **Real-world scenario:** Customer reports missing order. Search logs by `OrderId` (`CorrelationId`). All entries across OrderService, PaymentService, InventoryService appear in chronological order.

### ⚠️ Common Mistakes

1. Not propagating IDs across **HTTP boundaries**
2. Generating **new `ConversationId`s** inside consumers, breaking the chain
3. Not including correlation IDs in **error logs**

---

## 5.3 Distributed Tracing

**🔸 Intermediate**

Distributed tracing provides a **visual timeline across services**:

| Concept | Description |
|---------|-------------|
| **Trace** | Complete request lifecycle, identified by `TraceId` |
| **Span** | Unit of work within a trace (consume OrderPlaced, call PaymentAPI) |
| **Parent Span** | The span that initiated the current span |

.NET uses **`System.Diagnostics.Activity`** as the tracing primitive. ASP.NET Core creates Activities for HTTP requests. MassTransit creates Activities for message consumption and publishing.

MassTransit activities include: **Send/Publish spans**, **Consume spans**, and **Saga transitions** — all linked through W3C Trace Context propagation via message headers.

---

## 5.4 OpenTelemetry in .NET

**🔸 Intermediate**

```csharp
builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("OrderService"))
    .WithTracing(tracing =>
    {
        tracing
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddSource("MassTransit")
            .AddOtlpExporter(opts =>
                opts.Endpoint = new Uri("http://jaeger:4317"));
    })
    .WithMetrics(metrics =>
    {
        metrics
            .AddAspNetCoreInstrumentation()
            .AddMeter("MassTransit")
            .AddOtlpExporter();
    });
```

> MassTransit v8+ has **built-in OpenTelemetry** (no separate package needed).

**Traces reported:** Send/Publish spans, Consume spans with duration and outcome, exceptions.  
**Metrics reported:** `masstransit.receive.total`, `masstransit.receive.duration`, `masstransit.receive.errors`, `masstransit.send.total`.

### ⚠️ Common Mistakes

1. Not adding **`"MassTransit"` ActivitySource** — MassTransit spans become invisible
2. Not configuring **sampling** for high-throughput (tracing 100% = massive data)
3. Not connecting **logs to traces** via `TraceId`

---

## 5.5 Logging Integration with MassTransit

**🔸 Intermediate**

Configure log levels in `appsettings.json`:

```json
{
    "Logging": {
        "LogLevel": {
            "MassTransit": "Information",
            "MassTransit.Messages": "Debug"  // NEVER in production
        }
    }
}
```

| Level | What It Shows |
|-------|--------------|
| **`MassTransit: Information`** | Consumer start/complete, connection events |
| **`MassTransit: Debug`** | Pipeline and routing details |
| **`MassTransit.Messages: Debug`** | Complete message bodies (⚠️ security risk in production) |

---

## 5.6 Message-Level Logging Best Practices

**🔸 Intermediate**

### ✅ DO Log

- `MessageId` / `CorrelationId` on entry
- Business decisions and external API calls with duration/status
- Saga state transitions
- Errors with full context
- Performance timings

### ❌ DO NOT Log

- Complete message bodies in production
- Routine retry attempts at Info level
- Passwords / tokens / credit cards

### Consumer Logging Template

```csharp
public async Task Consume(ConsumeContext<IOrderPlaced> context)
{
    var sw = Stopwatch.StartNew();
    _logger.LogInformation("OrderPlaced received. OrderId={OrderId}, MessageId={MessageId}",
        context.Message.OrderId, context.MessageId);
    try
    {
        await _handler.Process(context.Message);
        _logger.LogInformation("OrderPlaced processed. Duration={DurationMs}ms",
            sw.ElapsedMilliseconds);
    }
    catch (Exception ex)
    {
        _logger.LogError(ex, "OrderPlaced failed. Duration={DurationMs}ms",
            sw.ElapsedMilliseconds);
        throw;
    }
}
```

---

## 5.7 Detecting Stuck Messages

**🔺 Advanced**

**Causes:** Consumer blocked (deadlock, infinite loop), extended unacked messages, delayed redelivery cycle, scheduler issues, unmonitored dead-letter queues.

### Detection Strategies

1. Monitor **unacked count** via RabbitMQ Management API
2. Monitor **oldest message age** in queue
3. Custom background service:
    ```csharp
    var stuckOrders = await _db.Orders
        .Where(o => o.Status == "Processing"
            && o.UpdatedAt < DateTime.UtcNow.AddMinutes(-30))
        .ToListAsync();
    ```
4. Set consumer processing timeout:
    ```csharp
    e.UseTimeout(t => t.Timeout = TimeSpan.FromMinutes(5));
    ```

---

## 5.8 Debugging Message Replay

**🔺 Advanced**

### Replay Workflow

1. **Alert:** Error queue depth > 0
2. **Inspect:** Read error messages, check exception details
3. **Diagnose:** Transient (resolved) or persistent bug?
4. **Fix:** Deploy fix first if it's a bug
5. **Replay:** Move messages from error queue to original queue
6. **Monitor:** Verify successful processing

**Tools:** RabbitMQ Shovel plugin, MassTransit Bus Tool, custom replay service.

### ⚠️ Common Mistakes

1. **Replaying without fixing root cause**
2. Replaying **too many messages at once**, overwhelming consumers
3. Not preserving **original message metadata** during replay

---

## 5.9 Monitoring Queue Depth

**🔸 Intermediate**

Queue depth is the **most important metric** in message-driven systems.

| Signal | Meaning |
|--------|---------|
| **Increasing depth** | Consumers cannot keep up |
| **Stable depth** | Balanced |
| **Zero** | Ideal |
| **Error queue > 0** | Investigate immediately |

### Alerting Thresholds

| Severity | Condition |
|----------|-----------|
| ⚠️ Warning | Depth > 1,000 for 5 minutes |
| 🔴 Critical | Depth > 10,000 for 2 minutes |
| 🚨 Emergency | Error queue depth > 0 for 1 minute |
| ⛔ Consumer down | Consumer count = 0 for non-empty queue |

---

## 5.10 Identifying Bottlenecks

**🔺 Advanced**

| Bottleneck | Symptom | Solution |
|-----------|---------|----------|
| **Slow consumers** | Growing queue depth, high processing time | Optimize or scale out |
| **Database contention** | Deadlocks, timeouts | Optimize queries, add indexes |
| **RabbitMQ exhaustion** | Flow control activated | Add nodes, reduce message sizes |
| **Network bandwidth** | Large messages | Use claim check pattern |
| **Thread pool exhaustion** | Caused by `.Result`/`.Wait()` | Use `async`/`await` properly |

---

## 5.11 Metrics Collection

**🔸 Intermediate**

### Key Metrics Categories

| Category | Examples |
|----------|---------|
| **Consumer** | Throughput, duration, error rate, retry rate, active count |
| **RabbitMQ** | Queue depth, publish/deliver rate, consumer count, memory, disk |
| **Saga** | Active instances by state, completion time, compensation rate |
| **Business** | Orders/minute, payment success ratio, end-to-end time |

```csharp
// Custom business metrics with OpenTelemetry
private static readonly Meter _meter = new("MyApp.Business");
private static readonly Counter<long> _ordersProcessed =
    _meter.CreateCounter<long>("orders.processed");
```

---

## 5.12 Handling Consumer Crashes

**🔸 Intermediate**

When a consumer **crashes**: process terminates → RabbitMQ connection lost → unacked messages redelivered → container restarts → MassTransit reconnects.

**Concerns:**
- **Uncommitted** DB transactions roll back
- **Committed** transactions persist (potential inconsistency on reprocessing)
- Messages published **without outbox** may be duplicated

### Graceful Shutdown

```csharp
services.Configure<MassTransitHostOptions>(options =>
{
    options.WaitUntilStarted = true;
    options.StopTimeout = TimeSpan.FromMinutes(1);
});
```

---

## 5.13 Health Checks

**🔹 Basic**

MassTransit auto-registers ASP.NET Core health checks: **bus state**, **endpoint state**, and **RabbitMQ connection** health.

```csharp
app.MapHealthChecks("/health/ready");
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false  // Just confirms process is alive
});
```

---

## 5.14 Tracing a Request Across Services

**🔺 Advanced**

### Step-by-Step Debugging Guide

1. Get `CorrelationId` from user report (e.g., OrderId)
2. Search logs by `CorrelationId` across all services
3. Extract `ConversationId` from first log entry, search all services
4. Build timeline sorted by timestamp
5. Check distributed traces in Jaeger/Zipkin
6. Query saga state database if applicable
7. Check error queues for related messages
8. Check RabbitMQ management for queue state and consumers
9. Check scheduler for pending timeout messages

---

## 5.15 Debugging Saga Failures

**🔺 Advanced**

### Debugging Checklist

1. Query saga state: `SELECT * FROM SagaStates WHERE CorrelationId = @id`
2. Compare expected vs actual state
3. Check error queues for unprocessed saga events
4. Verify event correlation (`OrderId` matches `CorrelationId`)
5. Check for `OptimisticConcurrencyException` in logs
6. Verify timeout scheduling
7. Check `OnMissingInstance` configuration
8. Verify state machine handles the current state + event combination

> **Common scenario:** Saga stuck in "PaymentPending" for 2 hours. **Causes:** PaymentService never received command, response lost, no timeout configured, delayed message plugin not installed. **Debug:** Check command in PaymentService queue/error queue, check PaymentService logs, check scheduler.

---

## 5.16 Handling Message Duplication

**🔺 Advanced**

**Causes:** Consumer crash after processing but before ACK, network partition redelivery, producer retries, error queue replay, saga concurrency retries.

**Detection:** Same `MessageId` in logs multiple times, duplicate business operations.

**Handling:**
- Track `MessageId`s with **unique constraint**
- Use **transactional outbox** with `DuplicateDetectionWindow`
- Design **naturally idempotent** operations
- Use **version checks**

---

## 5.17 Identifying Performance Hotspots

**🔺 Advanced**

### Systematic Approach

1. Review consumer **processing time histograms** for P99 outliers
2. Check **queue depth trends** for growing queues
3. Analyze distributed traces for **slowest spans**
4. **Database query analysis** with EF Core logging
5. Add timing around key operations in consumers
6. Tune **prefetch and concurrency** based on throughput formula:

```
Throughput = Concurrency × (1000 / ProcessingTimeMs) msgs/sec/instance
```

**Common hotspots:** N+1 queries, sync-over-async blocking, large message deserialization, lock contention, DNS resolution per call (use `HttpClientFactory`), excessive GC.

---

*End of Section 5 — Observability and Debugging*
