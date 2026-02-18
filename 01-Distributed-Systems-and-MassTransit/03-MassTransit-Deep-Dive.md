# Section 3: MassTransit in .NET (Deep Dive)

> **Part 3 of 8** — Distributed Systems & MassTransit Interview Guide  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

1. [Producer vs Consumer](#31-producer-vs-consumer)
2. [Publish vs Send](#32-publish-vs-send)
3. [IRequestClient](#33-irequestclient)
4. [Consumer Pipeline](#34-consumer-pipeline)
5. [Middleware Pipeline](#35-middleware-pipeline-in-masstransit)
6. [Filters](#36-filters)
7. [Retry Policies (MassTransit-specific)](#37-retry-policies-masstransit-specific)
8. [Circuit Breaker](#38-circuit-breaker)
9. [Outbox Pattern](#39-outbox-pattern)
10. [In-Memory Outbox vs Transactional Outbox](#310-in-memory-outbox-vs-transactional-outbox)
11. [Consumer Definitions](#311-consumer-definitions)
12. [Endpoint Configuration](#312-endpoint-configuration)
13. [Competing Consumers](#313-competing-consumers)
14. [Fault Messages](#314-fault-messages)
15. [Scheduling Messages](#315-scheduling-messages)
16. [Delayed Redelivery](#316-delayed-redelivery)
17. [Message Versioning](#317-message-versioning)
18. [Correlation IDs](#318-correlation-ids)
19. [ASP.NET Core DI Integration](#319-aspnet-core-di-integration)
20. [Lifecycle of a Message](#320-lifecycle-of-a-message)
21. [Message Serialization](#321-message-serialization)
22. [MassTransit-RabbitMQ Interaction](#322-masstransit-rabbitmq-interaction)

---

## 3.1 Producer vs Consumer

**🔹 Basic**

### Producer (Publisher/Sender)

The component that creates and sends messages. In ASP.NET Core, producers are typically:
- **Controllers** or **Minimal API endpoints** that publish events after handling HTTP requests
- **Background services** (`IHostedService`) that periodically produce messages
- **Sagas** that publish events as part of workflow orchestration
- **Other consumers** that publish downstream events after processing

Producers use two interfaces:
- **`IPublishEndpoint`** — for publishing events (fan-out to all interested consumers)
- **`ISendEndpointProvider`** — for sending commands (point-to-point to a specific queue)

### Consumer

The component that receives and processes messages:

| Interface | Purpose |
|-----------|---------|
| `IConsumer<T>` | Standard consumer for a specific message type |
| `IJobConsumer<T>` | Long-running jobs with progress tracking |
| `IActivity<TArgument, TLog>` | Routing slip activities (distributed transactions) |

A consumer is instantiated from DI for **each message** — each message gets its own consumer instance (scoped lifetime).

### How MassTransit Implements It

```csharp
// Producer registration — IPublishEndpoint and ISendEndpointProvider
// are automatically registered when you call AddMassTransit
services.AddMassTransit(x =>
{
    x.UsingRabbitMq((context, cfg) => { cfg.Host("localhost"); });
});

// In a controller:
public class OrdersController : ControllerBase
{
    private readonly IPublishEndpoint _publishEndpoint;

    public OrdersController(IPublishEndpoint publishEndpoint)
    {
        _publishEndpoint = publishEndpoint;
    }

    [HttpPost]
    public async Task<IActionResult> CreateOrder(CreateOrderRequest request)
    {
        var order = await _orderService.Create(request);
        await _publishEndpoint.Publish<IOrderPlaced>(new
        {
            OrderId = order.Id,
            Timestamp = InVar.Timestamp
        });
        return Ok(order);
    }
}
```

```csharp
// Consumer registration
services.AddMassTransit(x =>
{
    x.AddConsumer<OrderPlacedConsumer>();
    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.Host("localhost");
        cfg.ConfigureEndpoints(context);
    });
});

public class OrderPlacedConsumer : IConsumer<IOrderPlaced>
{
    private readonly IOrderRepository _repo;
    private readonly ILogger<OrderPlacedConsumer> _logger;

    public OrderPlacedConsumer(IOrderRepository repo, ILogger<OrderPlacedConsumer> logger)
    {
        _repo = repo;
        _logger = logger;
    }

    public async Task Consume(ConsumeContext<IOrderPlaced> context)
    {
        _logger.LogInformation("Processing order {OrderId}", context.Message.OrderId);
        await _repo.ProcessOrder(context.Message.OrderId);
    }
}
```

### Real-World Scenarios

**Scenario 1:** An ASP.NET Core API acts as both producer (publishes events from HTTP endpoints) and consumer (has background consumers listening for events from other services). This is common in smaller deployments where a single service handles both web requests and message processing.

**Scenario 2:** Dedicated worker service (no HTTP endpoints) that only processes messages. Built as a .NET Worker Service using `Host.CreateDefaultBuilder()` with MassTransit and no ASP.NET Core web host.

### ⚠️ Common Mistakes

1. Injecting **`IBus`** instead of `IPublishEndpoint` or `ISendEndpointProvider` in controllers — `IBus` includes bus control methods (Start/Stop) and should not be used for publishing.
2. Making consumers **stateful** (storing state in instance fields between messages) — each message gets a fresh instance.
3. Using **`Task.Run`** inside consumers thinking it improves parallelism — MassTransit already handles concurrency.
4. **Blocking** the consumer thread with `.Result` or `.Wait()` on async calls.

---

## 3.2 Publish vs Send

**🔹 Basic**

This is one of the most **critical distinctions** in MassTransit and a frequent interview question.

### Comparison

| Aspect | **Publish** (Events) | **Send** (Commands) |
|--------|---------------------|---------------------|
| Interface | `IPublishEndpoint.Publish<T>()` | `ISendEndpointProvider.GetSendEndpoint(uri).Send<T>()` |
| Routing | **Fan-out** — all subscribers receive | **Point-to-point** — one queue |
| Destination | No destination specified; uses message type | Queue URI must be specified |
| No subscribers? | Silently discarded (no error) | May be lost or error |
| Semantics | *"Something happened"* (past tense) | *"Do this thing"* (imperative) |

### RabbitMQ Topology Difference

```
For Publish<IOrderPlaced>:
  Message → Exchange "Contracts:IOrderPlaced" (fanout)
     → Queue "inventory-service-order-placed"
     → Queue "notification-service-order-placed"
     → Queue "analytics-service-order-placed"

For Send to "queue:process-payment":
  Message → Exchange "process-payment" (fanout, single binding)
     → Queue "process-payment"
```

### Using Both Within a Consumer

```csharp
public class OrderPlacedConsumer : IConsumer<IOrderPlaced>
{
    public async Task Consume(ConsumeContext<IOrderPlaced> context)
    {
        // Process the order...

        // Publish an event (downstream subscribers get notified)
        await context.Publish<IOrderProcessed>(new
        {
            OrderId = context.Message.OrderId
        });

        // Send a command (specific service should execute this)
        var paymentEndpoint = await context.GetSendEndpoint(
            new Uri("queue:process-payment"));
        await paymentEndpoint.Send<IProcessPayment>(new
        {
            OrderId = context.Message.OrderId,
            Amount = 100m
        });
    }
}
```

### Eliminating Hard-Coded URIs

```csharp
// Register endpoint convention centrally
EndpointConvention.Map<IProcessPayment>(new Uri("queue:process-payment"));

// Then Send without specifying the URI
await context.Send<IProcessPayment>(new { OrderId = orderId });
```

### 💬 Follow-up Questions

**Q: What happens if you Publish but no one is subscribed?**  
The message reaches the exchange but has no bound queues. It is **silently discarded**. No error, no DLQ.

**Q: Can you Publish a command?**  
Technically yes, but **all subscribers** receive it, and the command executes multiple times. This is a common bug.

### ⚠️ Common Mistakes

1. **Publishing commands** — causing multiple consumers to execute the same command.
2. **Sending events** — limiting the event to a single consumer, losing decoupling.
3. **Hard-coding queue URIs** throughout the codebase — use `EndpointConvention` instead.

---

## 3.3 IRequestClient

**🔸 Intermediate**

`IRequestClient<T>` provides **synchronous request-response** semantics over the messaging infrastructure. It sends a request and waits for a response with a configurable timeout.

This is useful when:
- An API endpoint needs data from another service.
- You need confirmation before proceeding.
- The operation requires a synchronous workflow.

### How MassTransit Implements It

```csharp
// Registration
services.AddMassTransit(x =>
{
    x.AddRequestClient<ValidateOrder>(
        timeout: TimeSpan.FromSeconds(30));
});

// Usage in a controller
public class OrdersController : ControllerBase
{
    private readonly IRequestClient<ValidateOrder> _validateClient;

    [HttpPost("validate")]
    public async Task<IActionResult> Validate(Guid orderId)
    {
        try
        {
            var response = await _validateClient.GetResponse<OrderValidationResult>(
                new ValidateOrder { OrderId = orderId });
            return Ok(response.Message);
        }
        catch (RequestTimeoutException)
        {
            return StatusCode(504, "Validation service unavailable");
        }
    }
}
```

**Responder consumer:**

```csharp
public class ValidateOrderConsumer : IConsumer<ValidateOrder>
{
    public async Task Consume(ConsumeContext<ValidateOrder> context)
    {
        var result = await _validationService.Validate(context.Message.OrderId);

        if (result.IsValid)
            await context.RespondAsync<OrderValidationResult>(new
            {
                OrderId = context.Message.OrderId,
                IsValid = true
            });
        else
            await context.RespondAsync<OrderValidationFailed>(new
            {
                OrderId = context.Message.OrderId,
                Reason = result.FailureReason
            });
    }
}
```

**Multiple response types:**

```csharp
var response = await _client.GetResponse<OrderValidationResult, OrderValidationFailed>(
    new ValidateOrder { OrderId = orderId });

if (response.Is(out Response<OrderValidationResult> successResponse))
    return Ok(successResponse.Message);

if (response.Is(out Response<OrderValidationFailed> failedResponse))
    return BadRequest(failedResponse.Message);
```

### Internal Working

1. Caller creates a **temporary response queue** (auto-delete, exclusive).
2. Request message is sent with `ResponseAddress` header pointing to the temp queue.
3. Responder processes the request.
4. Responder uses `context.RespondAsync()` which sends response to the `ResponseAddress`.
5. If no response arrives within the timeout → `RequestTimeoutException`.

### ⚠️ Common Mistakes

1. Using `IRequestClient` for **fire-and-forget** operations — use Publish or Send instead.
2. Not handling **`RequestTimeoutException`**.
3. Calling `IRequestClient` **from within a consumer** — creates coupling and potential deadlocks.
4. Using it when **eventual consistency** would suffice — it adds latency and coupling.

---

## 3.4 Consumer Pipeline

**🔸 Intermediate**

Every message flows through a **pipeline of middleware filters** before reaching the consumer.

### Pipeline Order (outermost to innermost)

1. **Receive Transport Filter** — RabbitMQ connection/channel management
2. **Deserialization Filter** — converts wire format to CLR object
3. **Dead-letter Filter** — handles messages with no matching consumer
4. **Rescue Filter** — catches unhandled exceptions at pipeline level
5. **Delayed Redelivery Filter** (if configured)
6. **Retry Filter** (if configured)
7. **In-Memory Outbox Filter** (if configured)
8. **Concurrency Filter** — enforces `ConcurrentMessageLimit`
9. **Transaction/Scope Filter** — creates DI scope
10. **Consumer Factory** — resolves consumer from DI
11. **Consumer Method** — your `Consume()` method

### Configuration Example

```csharp
cfg.ReceiveEndpoint("my-queue", e =>
{
    // Outer to inner order
    e.UseDelayedRedelivery(r => r.Intervals(
        TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(60)));
    e.UseMessageRetry(r => r.Immediate(3));
    e.UseInMemoryOutbox();
    e.ConfigureConsumer<MyConsumer>(context);
});

// Resulting pipeline:
// Transport → Deserialize → Rescue → DelayedRedelivery
//   → Retry → InMemoryOutbox → Scope → Consumer
```

### Custom Filter Example

```csharp
public class TimingFilter<T> : IFilter<ConsumeContext<T>> where T : class
{
    public async Task Send(ConsumeContext<T> context, IPipe<ConsumeContext<T>> next)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            await next.Send(context);
        }
        finally
        {
            sw.Stop();
            LogProcessingTime(typeof(T).Name, sw.ElapsedMilliseconds);
        }
    }

    public void Probe(ProbeContext context) => context.CreateFilterScope("timing");
}
```

### Real-World Scenarios

**Scenario:** You need to log every message entering and leaving the consumer with timing. Add a custom filter at the appropriate position in the pipeline to capture these metrics, as shown in the `TimingFilter` example above.

### 💬 Follow-up Questions

**Q: In what order should retry and redelivery be configured?**  
Delayed redelivery **first** (outer), then retry (inner). Retry is tried first. If all retries fail, redelivery kicks in.

**Q: Where does the Outbox sit in the pipeline?**  
Inside retry but outside the consumer. Messages are held until consumer succeeds; on retry failure, held messages are discarded.

---

## 3.5 Middleware Pipeline in MassTransit

**🔸 Intermediate**

Middleware can be applied at **several levels**:

| Level | Scope | Example |
|-------|-------|---------|
| **Bus-level** | All messages, all endpoints | `cfg.UseFilter(new GlobalLoggingFilter())` |
| **Endpoint-level** | All messages on a specific endpoint | `e.UseFilter(new EndpointFilter())` |
| **Consumer-level** | Specific consumer only | `c.UseFilter(new ConsumerFilter())` |
| **Message-level** | Specific message type | `cfg.UseFilter(new Filter<IOrderPlaced>())` |

### Built-in Middleware

| Middleware | Purpose |
|-----------|---------|
| `UseMessageRetry` | Retry failed messages |
| `UseDelayedRedelivery` | Redeliver messages with delay |
| `UseInMemoryOutbox` | Buffer outgoing messages |
| `UseEntityFrameworkOutbox` | Transactional outbox with EF Core |
| `UseCircuitBreaker` | Prevent flooding a failing dependency |
| `UseRateLimit` | Throttle message processing |
| `UseTimeout` | Cancel consumer if it exceeds duration |
| `UseConcurrencyLimit` | Limit parallel processing |
| `UseKillSwitch` | Stop consumers when error rate exceeds threshold |

### Real-World Scenarios

**Scenario:** Multi-tenant application where each message must set the tenant context before processing.

```csharp
public class TenantContextFilter<T> : IFilter<ConsumeContext<T>> where T : class
{
    private readonly ITenantContextAccessor _tenantAccessor;

    public TenantContextFilter(ITenantContextAccessor tenantAccessor)
    {
        _tenantAccessor = tenantAccessor;
    }

    public async Task Send(ConsumeContext<T> context, IPipe<ConsumeContext<T>> next)
    {
        var tenantId = context.Headers.Get<string>("X-Tenant-Id");
        if (string.IsNullOrEmpty(tenantId))
            throw new InvalidOperationException("Tenant ID missing from message");

        _tenantAccessor.SetCurrentTenant(tenantId);
        await next.Send(context);
    }

    public void Probe(ProbeContext context) => context.CreateFilterScope("tenant");
}
```

---

## 3.6 Filters

**🔸 Intermediate**

### Scoped Filters

Scoped filters are resolved from the **DI container per message**, so they can use scoped services:

```csharp
services.AddScoped<LoggingFilter<IOrderPlaced>>();

// Open generic registration — applies to ALL message types
cfg.UseConsumeFilter(typeof(LoggingFilter<>), context);
```

### Observer Pattern (Alternative)

Observers do **not** participate in the pipeline (cannot short-circuit) but can observe events:

```csharp
public class ConsumeObserver : IConsumeObserver
{
    public Task PreConsume<T>(ConsumeContext<T> context) where T : class
    {
        // Before consumer executes
        return Task.CompletedTask;
    }

    public Task PostConsume<T>(ConsumeContext<T> context) where T : class
    {
        // After consumer succeeds
        return Task.CompletedTask;
    }

    public Task ConsumeFault<T>(ConsumeContext<T> context, Exception exception) where T : class
    {
        // After consumer throws
        return Task.CompletedTask;
    }
}

cfg.ConnectConsumeObserver(new ConsumeObserver());
```

### ⚠️ Common Mistakes

1. Throwing exceptions in filter `Probe` methods — this is for diagnostics and should never throw.
2. **Not calling `next.Send(context)`** in a filter — silently swallows messages.
3. Creating filters that depend on scoped services but registering them as **singletons**.
4. Heavy logic in bus-level filters that impacts ALL messages unnecessarily.

---

## 3.7 Retry Policies (MassTransit-specific)

**🔸 Intermediate**

> *See also Section 1.8 for general retry concepts. This section covers MassTransit-specific details.*

MassTransit retry operates **within the consumer pipeline**. The message is NOT returned to RabbitMQ during retries. The consumer thread is occupied during retry delays.

### Advanced Retry Configuration

```csharp
e.UseMessageRetry(r =>
{
    r.Exponential(5, TimeSpan.FromMilliseconds(100),
        TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(200));

    // Only retry these specific exceptions
    r.Handle<DbUpdateException>();
    r.Handle<HttpRequestException>();
    r.Handle<TimeoutException>();

    // Never retry these
    r.Ignore<ArgumentException>();
    r.Ignore<ValidationException>();
    r.Ignore<UnauthorizedAccessException>();
});

// Retry with callback
e.UseMessageRetry(r =>
{
    r.Interval(3, TimeSpan.FromSeconds(1));
    r.OnRetry((context, retryCount, exception) =>
    {
        _logger.LogWarning(exception,
            "Retry {RetryCount} for {MessageType}",
            retryCount, context.Message.GetType().Name);
    });
});
```

### Retry vs Redelivery Scope

| Aspect | **Retry** | **Redelivery** |
|--------|-----------|----------------|
| Consume context | Same | New |
| DI scope | Same | New |
| In-memory state | Preserved | Lost |
| Message location | In process | Back to broker |
| DB transactions | Shared | New transaction |
| Outbox held messages | Preserved | Discarded |

---

## 3.8 Circuit Breaker

**🔺 Advanced**

A **circuit breaker** prevents a system from repeatedly trying an operation that is likely to fail.

### States

| State | Behavior |
|-------|----------|
| **Closed** (normal) | Messages flow through; failures are counted |
| **Open** (tripped) | Messages are NOT processed; they accumulate in the queue |
| **Half-Open** (testing) | Limited messages processed; success → close, failure → reopen |

### Configuration

```csharp
cfg.ReceiveEndpoint("order-processing", e =>
{
    e.UseCircuitBreaker(cb =>
    {
        cb.TrackingPeriod = TimeSpan.FromMinutes(1);
        cb.TripThreshold = 15;     // Trip after 15% failure rate
        cb.ActiveThreshold = 10;   // Minimum messages before evaluating
        cb.ResetInterval = TimeSpan.FromMinutes(5); // Stay open for 5 min
    });
});
```

### Kill Switch (More Aggressive)

```csharp
cfg.ReceiveEndpoint("critical-processing", e =>
{
    e.UseKillSwitch(k =>
    {
        k.SetActivationThreshold(5);
        k.SetTripThreshold(0.1);         // 10% failure rate
        k.SetRestartTimeout(TimeSpan.FromMinutes(1));
        k.SetTrackingPeriod(TimeSpan.FromMinutes(5));
    });
});
```

> **Difference:** The **KillSwitch** actually stops the receive endpoint, returning prefetched messages to the queue. The **circuit breaker** holds messages in memory.

### Real-World Scenarios

**Scenario:** Consumer calls a payment gateway. The gateway goes down. Without a circuit breaker, every message in the queue is processed, fails, retried, and eventually errors. With a circuit breaker, after 10 messages fail (15% threshold with 10 active threshold), the breaker opens. Messages queue up in RabbitMQ (not lost). After 5 minutes, the breaker tests a few messages. If the gateway is back, processing resumes.

### ⚠️ Common Mistakes

1. Setting `TripThreshold` too low — tripping on normal error rates.
2. Setting `ResetInterval` too short — not giving dependency time to recover.
3. Not distinguishing **MassTransit circuit breaker** (endpoint level) from **Polly circuit breaker** (individual call level) — use both together.
4. Not monitoring circuit breaker state — open breaker means growing queue depth.

---

## 3.9 Outbox Pattern

**🔺 Advanced**

The Outbox pattern solves the **dual-write problem**: ensuring database changes and message publishing are atomic.

### The Problem

```
Scenario 1 (Database first):
  1. Write to database  → SUCCESS
  2. Publish message     → FAILURE (app crashes)
  Result: Database updated but event never published

Scenario 2 (Publish first):
  1. Publish message     → SUCCESS
  2. Write to database   → FAILURE (constraint violation)
  Result: Event published but database not updated
```

### Transactional Outbox (Entity Framework)

```csharp
services.AddMassTransit(x =>
{
    x.AddEntityFrameworkOutbox<AppDbContext>(o =>
    {
        o.UsePostgres();            // or UseSqlServer()
        o.UseBusOutbox();           // Enable background delivery service
        o.QueryDelay = TimeSpan.FromSeconds(1);
        o.QueryMessageLimit = 100;
        o.QueryTimeout = TimeSpan.FromSeconds(30);
        o.DuplicateDetectionWindow = TimeSpan.FromMinutes(30);
    });

    x.AddConsumer<OrderPlacedConsumer>();
});
```

### How It Works

1. Consumer starts processing a message.
2. Business logic writes to the database.
3. Messages published via `context.Publish` are **intercepted**.
4. Instead of sending to RabbitMQ, they are written to the `OutboxMessage` table.
5. The **database transaction commits** both business data and outbox messages atomically.
6. A **background `BusOutboxDeliveryService`** polls the `OutboxMessage` table.
7. It reads uncommitted entries and publishes to RabbitMQ.
8. After successful publishing, marks entries as delivered.

### Database Tables Created

| Table | Purpose |
|-------|---------|
| `OutboxMessage` | Stores serialized messages waiting to be published |
| `OutboxState` | Tracks delivery state per consumer endpoint |
| `InboxState` | Tracks processed incoming messages for deduplication |

### Real-World Scenarios

**Scenario 1:** OrderService creates an order in its database and publishes OrderPlaced. With the Transactional Outbox, the order row and the OrderPlaced message row are committed in the same database transaction. If the transaction fails, neither is persisted. The delivery service picks up the outbox entry and publishes to RabbitMQ.

**Scenario 2:** Consumer processes PaymentCompleted, updates the order status to "Paid," and publishes OrderPaid. Without the outbox, a crash between the database commit and the publish means OrderPaid is never sent. With the outbox, OrderPaid is atomically committed with the status update.

### ⚠️ Common Mistakes

1. Not running **database migrations** to create the outbox tables.
2. Not enabling **`UseBusOutbox()`** — the background delivery service.
3. Setting `QueryDelay` too high, causing delayed message delivery.
4. Not configuring `DuplicateDetectionWindow`.
5. Using the transactional outbox without **Entity Framework Core** — MassTransit's outbox requires EF Core.

---

## 3.10 In-Memory Outbox vs Transactional Outbox

**🔺 Advanced**

| Aspect | **In-Memory Outbox** | **Transactional Outbox** |
|--------|---------------------|--------------------------|
| Storage | Held in memory | Written to database |
| Survives crash | ❌ No | ✅ Yes |
| DB dependency | None | Requires Entity Framework Core |
| Latency | Lower | Higher (DB writes + polling) |
| Atomicity with DB | ❌ No | ✅ Yes (same transaction) |
| Deduplication | No | Yes (via `InboxState`) |
| When sent | After consumer completes | By background service after commit |

### When to Use Which

**In-Memory Outbox** — When you want to prevent downstream events if consumer fails, but don't need strict atomicity. Good for consumers that don't persist data (send email, call API).

**Transactional Outbox** — When you need atomicity between database changes and message publishing. Essential for event sourcing, CQRS, and any consumer that writes to a database.

### ⚠️ Common Mistakes

1. Thinking the In-Memory Outbox provides **atomicity with the database** — it does not.
2. **Using neither outbox** — by default, messages are sent DURING consumer processing; if consumer fails and retries, downstream messages are already sent.
3. **Timing confusion:** Without outbox → sent DURING. In-Memory → sent AFTER. Transactional → sent by BACKGROUND SERVICE after commit.

---

## 3.11 Consumer Definitions

**🔸 Intermediate**

Consumer Definitions encapsulate consumer configuration in a **reusable class** instead of configuring inline in `Program.cs`.

```csharp
public class OrderPlacedConsumerDefinition : ConsumerDefinition<OrderPlacedConsumer>
{
    public OrderPlacedConsumerDefinition()
    {
        EndpointName = "order-placed-processing";
        ConcurrentMessageLimit = 8;
    }

    protected override void ConfigureConsumer(
        IReceiveEndpointConfigurator endpointConfigurator,
        IConsumerConfigurator<OrderPlacedConsumer> consumerConfigurator,
        IRegistrationContext context)
    {
        endpointConfigurator.UseDelayedRedelivery(r =>
            r.Intervals(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15)));

        endpointConfigurator.UseMessageRetry(r =>
        {
            r.Immediate(3);
            r.Handle<TransientException>();
        });

        endpointConfigurator.UseInMemoryOutbox(context);
    }
}

// Registration
services.AddMassTransit(x =>
{
    x.AddConsumer<OrderPlacedConsumer, OrderPlacedConsumerDefinition>();
    // Or scan assembly for all consumers and definitions
    x.AddConsumers(typeof(Program).Assembly);
});
```

**Benefits:** Configuration lives with the consumer (cohesion), easy to test/reuse, cleaner `Program.cs`.

---

## 3.12 Endpoint Configuration

**🔸 Intermediate**

### Configuration Approaches

```csharp
// Auto endpoint configuration (recommended)
cfg.ConfigureEndpoints(context);
// Creates one endpoint per consumer with conventional naming

// Custom endpoint
cfg.ReceiveEndpoint("custom-queue-name", e =>
{
    e.ConcurrentMessageLimit = 16;
    e.PrefetchCount = 32;
    e.UseMessageRetry(r => r.Immediate(3));
    e.ConfigureConsumer<MyConsumer>(context);
});

// Endpoint name formatter
cfg.ConfigureEndpoints(context, new KebabCaseEndpointNameFormatter("app", false));
// Consumer "OrderPlacedConsumer" → queue "app-order-placed"

// Multi-consumer endpoint
cfg.ReceiveEndpoint("shared-queue", e =>
{
    e.ConfigureConsumer<ConsumerA>(context);
    e.ConfigureConsumer<ConsumerB>(context);
    // Both share the same queue; messages routed by type
});
```

### Real-World Scenarios

**Scenario:** Different processing priorities. Create separate endpoints with different concurrency limits:
```csharp
cfg.ReceiveEndpoint("high-priority-orders", e =>
{
    e.ConcurrentMessageLimit = 32;
    e.ConfigureConsumer<HighPriorityOrderConsumer>(context);
});
cfg.ReceiveEndpoint("low-priority-orders", e =>
{
    e.ConcurrentMessageLimit = 4;
    e.ConfigureConsumer<LowPriorityOrderConsumer>(context);
});
```

### ⚠️ Common Mistakes

1. Multiple consumer types on the same endpoint with **incompatible configurations**.
2. **Endpoint naming conflicts** between services — use a prefix or namespace.
3. Not using `ConfigureEndpoints()` automatic naming, leading to inconsistent queue names.

---

## 3.13 Competing Consumers

**🔹 Basic**

**Competing consumers** is the pattern where multiple consumer instances share the same queue. RabbitMQ distributes messages, and each message is processed by **exactly one instance**.

**Automatic in MassTransit** — every instance that configures the same receive endpoint becomes a competing consumer. No special configuration needed.

Distribution is based on:
- **Round-robin** across consumers with available prefetch slots
- Full prefetch buffer → no more messages sent to that consumer
- Slow consumer fills its buffer → RabbitMQ sends more to faster consumers

### ⚠️ Common Mistakes

1. Assuming **message ordering** with competing consumers — messages are processed out of order.
2. Using **in-memory state** not shared across instances.
3. Not considering **idempotency** when scaling up.

---

## 3.14 Fault Messages

**🔸 Intermediate**

When a consumer fails after all retries, MassTransit publishes a **`Fault<T>`** message containing the original message, exception details, host info, and timestamp.

### Consuming Faults

```csharp
public class OrderPlacedFaultConsumer : IConsumer<Fault<IOrderPlaced>>
{
    public async Task Consume(ConsumeContext<Fault<IOrderPlaced>> context)
    {
        var orderId = context.Message.Message.OrderId;
        var exception = context.Message.Exceptions.First();

        _logger.LogError("Order {OrderId} processing failed: {ExceptionType}: {Message}",
            orderId, exception.ExceptionType, exception.Message);

        // Compensating action
        await _orderService.MarkAsFailed(orderId, exception.Message);

        // Alert operations
        await _alertService.SendAlert($"Order processing failure: {orderId}");
    }
}
```

Faults are **published** (not sent), so any interested consumer can subscribe. This enables centralized error handling, compensating actions, and error analytics.

### Real-World Scenarios

**Scenario 1:** OrderService publishes OrderPlaced. PaymentService fails processing. PaymentService publishes Fault<IOrderPlaced>. OrderService has a Fault<IOrderPlaced> consumer that marks the order as "Payment Failed" and notifies the customer.

**Scenario 2:** Saga receives Fault<T> and transitions to a compensating state. The saga handles the fault event and triggers rollback logic.

### ⚠️ Common Mistakes

1. **Not consuming faults** — missing automated recovery opportunities.
2. Fault consumers **themselves throwing exceptions** — creating infinite fault chains. Always wrap in try-catch.
3. **Publishing faults manually** — MassTransit handles this automatically.

---

## 3.15 Scheduling Messages

**🔸 Intermediate**

Message scheduling allows sending a message at a **future time**:

```csharp
// Option 1: RabbitMQ Delayed Message Exchange Plugin (recommended)
services.AddMassTransit(x =>
{
    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.UseDelayedMessageScheduler();
        cfg.Host("localhost");
    });
});

// Scheduling a message
await context.SchedulePublish(
    TimeSpan.FromMinutes(30),
    new OrderPaymentTimeout { OrderId = orderId });

// At a specific time
await context.SchedulePublish(
    DateTime.UtcNow.AddHours(24),
    new SendFollowUpEmail { CustomerId = customerId });
```

### Cancelling Scheduled Messages

```csharp
var scheduledMessage = await context.SchedulePublish(
    TimeSpan.FromMinutes(30),
    new OrderPaymentTimeout { OrderId = orderId });

// Cancel if payment received before timeout
await context.CancelScheduledPublish<OrderPaymentTimeout>(
    scheduledMessage.TokenId);
```

### In a Saga

```csharp
Schedule(() => PaymentTimeout, x => x.PaymentTimeoutTokenId,
    s =>
    {
        s.Delay = TimeSpan.FromMinutes(30);
        s.Received = e => e.CorrelateById(ctx => ctx.Message.OrderId);
    });
```

### ⚠️ Common Mistakes

1. Not installing the RabbitMQ **delayed message exchange plugin**.
2. Scheduling a message but **not having a consumer** for it.
3. Not **cancelling** scheduled messages when no longer needed.
4. Using `Thread.Sleep` or `Task.Delay` inside consumers instead of scheduling.

---

## 3.16 Delayed Redelivery

**🔸 Intermediate**

> *Detailed in Section 1.9. Here we add MassTransit-specific implementation details.*

```csharp
e.UseDelayedRedelivery(r => r.Intervals(
    TimeSpan.FromMinutes(1),
    TimeSpan.FromMinutes(5),
    TimeSpan.FromMinutes(15),
    TimeSpan.FromHours(1)));

e.UseMessageRetry(r => r.Immediate(3));
```

### Execution Flow

```
Message arrives → Consumer throws
  → Retry 1 (immediate) → throws
  → Retry 2 (immediate) → throws
  → Retry 3 (immediate) → throws
  → All retries exhausted
  → Redeliver after 1 minute
  → Message arrives as "new" delivery
  → Consumer throws → Retry ×3 → All fail
  → Redeliver after 5 minutes
  → ... until all redelivery intervals exhausted
  → Move to _error queue
```

> **⚠️ Critical:** You MUST configure `UseDelayedRedelivery` **BEFORE** `UseMessageRetry` in the pipeline. Order of configuration determines pipeline nesting.

---

## 3.17 Message Versioning

**🔺 Advanced**

In a distributed system, services are deployed independently. When you change a message contract, you must handle **both old and new versions simultaneously**.

### Strategy 1: Additive-Only Changes (Preferred)

Only add new optional properties. Never remove or rename.

```csharp
// Version 1
public interface IOrderPlaced
{
    Guid OrderId { get; }
    decimal Amount { get; }
}

// Version 2 (backward compatible)
public interface IOrderPlaced
{
    Guid OrderId { get; }
    decimal Amount { get; }
    string Currency { get; }        // New, nullable/optional
    string CustomerTier { get; }    // New, nullable/optional
}
```

Old consumers handle V2 fine (extra properties ignored). New consumers handle V1 fine (new properties are null/default).

### Strategy 2: Multiple Interface Versions

```csharp
public interface IOrderPlacedV1
{
    Guid OrderId { get; }
    decimal Amount { get; }
}

public interface IOrderPlacedV2 : IOrderPlacedV1
{
    string Currency { get; }
}

// Consumer handles both versions
public class OrderConsumer :
    IConsumer<IOrderPlacedV1>,
    IConsumer<IOrderPlacedV2>
{
    public Task Consume(ConsumeContext<IOrderPlacedV1> context) { ... }
    public Task Consume(ConsumeContext<IOrderPlacedV2> context) { ... }
}
```

### ⚠️ Common Mistakes

1. **Removing properties** from message contracts, breaking existing consumers.
2. **Renaming properties** without backward compatibility.
3. **Changing property types** (int to string) without a new version.
4. Not sharing contracts via **NuGet packages**, leading to drift.
5. Using **concrete classes** instead of interfaces for contracts.

---

## 3.18 Correlation IDs

**🔸 Intermediate**

MassTransit uses several identifiers to trace and correlate messages:

| ID | Purpose | Set By |
|----|---------|--------|
| **`MessageId`** | Unique per message | Auto-generated by MassTransit |
| **`ConversationId`** | Shared across entire conversation chain | Auto-propagated |
| **`CorrelationId`** | Business entity identifier (e.g., OrderId) | Application |
| **`InitiatorId`** | MessageId of the message that initiated this one | Auto-set |
| **`RequestId`** | Matches responses to requests | Auto-set for request-response |

### Setting CorrelationId

```csharp
// Option 1: Property named CorrelationId (auto-mapped)
public interface IOrderPlaced
{
    Guid CorrelationId { get; }
}

// Option 2: Explicit correlation configuration
cfg.Send<IOrderPlaced>(x =>
{
    x.UseCorrelationId(m => m.OrderId);
});

// Option 3: Global correlation convention
MessageCorrelation.UseCorrelationId<IOrderPlaced>(x => x.OrderId);
```

### Real-World Scenarios

**Scenario:** Customer places order. OrderService generates ConversationId. This ID flows through OrderPlaced → PaymentProcessed → InventoryReserved → ShipmentCreated. In your log aggregation tool (Seq, ELK, Application Insights), filtering by ConversationId shows the entire business flow through all these microservices.

### ⚠️ Common Mistakes

1. Not setting `CorrelationId`, making it impossible to trace which entity a message relates to.
2. Generating **new `ConversationId`s** inside consumers, breaking the trace chain.
3. Confusing `CorrelationId` (business entity) with `ConversationId` (message chain).

---

## 3.19 ASP.NET Core DI Integration

**🔸 Intermediate**

### Full Registration Example

```csharp
services.AddMassTransit(x =>
{
    x.AddConsumers(typeof(Program).Assembly);
    x.AddConsumer<OrderPlacedConsumer, OrderPlacedConsumerDefinition>();

    x.AddSagaStateMachine<OrderSaga, OrderSagaState>()
        .EntityFrameworkRepository(r =>
        {
            r.ConcurrencyMode = ConcurrencyMode.Optimistic;
            r.AddDbContext<SagaDbContext, SagaDbContextFactory>();
        });

    x.AddRequestClient<ValidateOrder>();

    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.Host(Configuration.GetConnectionString("RabbitMq"));
        cfg.ConfigureEndpoints(context);
    });
});

// IHostedService is automatically registered to start/stop the bus
```

### Available Interfaces for Injection

| Interface | Purpose |
|-----------|---------|
| `IPublishEndpoint` | Publish events |
| `ISendEndpointProvider` | Send commands |
| `IRequestClient<T>` | Request-response |
| `IBus` | Bus control (rarely used in app code) |
| `ConsumeContext` | Available inside consumers only |

### Scoped Services in Consumers

Consumers are created within a **scoped DI container per message**:
- **Scoped services** (`DbContext`, `IUnitOfWork`) — fresh per message
- **Transient services** — fresh per resolution
- **Singleton services** — shared across all messages

### Health Checks

MassTransit registers ASP.NET Core health checks **automatically**:

```csharp
app.MapHealthChecks("/health");
// Reports: Bus state, Endpoint state, RabbitMQ connection state
```

---

## 3.20 Lifecycle of a Message

**🔺 Advanced**

Complete lifecycle of a published message in MassTransit + RabbitMQ:

| Step | Phase | Details |
|------|-------|---------|
| 1 | **Creation** | Producer calls `Publish<T>` or `Send<T>` |
| 2 | **Serialization** | JSON envelope with headers: `MessageId`, `ConversationId`, `CorrelationId`, `MessageType` URNs, timestamps |
| 3 | **Exchange Routing** | Publish → message type exchange (fanout). Send → destination queue exchange |
| 4 | **Queue Storage** | RabbitMQ stores in target queue(s). Persistent → disk. Otherwise → memory |
| 5 | **Delivery** | Consumer's channel pulls message (`basic.deliver`). Message enters "unacked" state |
| 6 | **Deserialization** | `Content-Type` and `MessageType` headers used to deserialize to CLR type |
| 7 | **Pipeline Execution** | Rescue → Redelivery → Retry → Outbox → Scope → Consumer Factory → `Consume()` |
| 8 | **Consumer Execution** | Your `Consume()` method runs |
| 9 | **Completion** | **Success:** ACK → message removed. **Failure:** Retry → Redelivery → `_error` queue → ACK |
| 10 | **Downstream** | Messages published during consumption are delivered, and the cycle repeats |

---

## 3.21 Message Serialization

**🔸 Intermediate**

Default serializer: **`System.Text.Json`** (MassTransit v8+). Previous versions used `Newtonsoft.Json`.

### Envelope Structure

```json
{
    "messageId": "a8000000-...",
    "conversationId": "a8000000-...",
    "correlationId": "...",
    "sourceAddress": "rabbitmq://localhost/source-queue",
    "destinationAddress": "rabbitmq://localhost/dest-queue",
    "messageType": [
        "urn:message:Contracts:IOrderPlaced",
        "urn:message:Contracts:IOrderEvent"
    ],
    "message": {
        "orderId": "...",
        "amount": 99.99,
        "timestamp": "2024-01-15T10:30:00Z"
    },
    "headers": {
        "custom-header": "value"
    },
    "host": {
        "machineName": "SERVER-01",
        "processName": "OrderService",
        "processId": 12345
    }
}
```

### Configuration

```csharp
cfg.UseRawJsonSerializer();            // Raw JSON without envelope (for interop)
cfg.UseSystemTextJsonSerializer();     // Default in v8+
cfg.UseNewtonsoftJsonSerializer();     // Legacy

cfg.ConfigureJsonSerializerOptions(options =>
{
    options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    return options;
});
```

### ⚠️ Common Mistakes

1. Assuming **concrete class names** matter — MassTransit uses `messageType` URN, not CLR class name.
2. Using **non-serializable types** in messages (Stream, DbContext).
3. Breaking serialization by **changing property names** without `JsonPropertyName` attributes.

---

## 3.22 MassTransit-RabbitMQ Interaction

**🔺 Advanced**

### Connection Management

- MassTransit creates a **single RabbitMQ connection** per bus instance.
- Each receive endpoint gets its own **channel** on the shared connection.
- Publishing uses a **separate channel** from consuming.
- Channels are **multiplexed** over the single TCP connection.
- MassTransit handles **automatic reconnection** with exponential backoff.

### Topology Creation (on bus start)

For each registered consumer, MassTransit declares:
1. A **fanout exchange** named after the queue
2. The **queue itself** (durable by default)
3. **Binding** from queue exchange to queue
4. For each message type the consumer handles:
   - A **fanout exchange** named after the message type
   - Binding from message type exchange to queue exchange
   - If the message has base types, exchanges for each with inter-exchange bindings
5. **Error and skipped queues** for each endpoint

### Production Configuration

```csharp
x.UsingRabbitMq((context, cfg) =>
{
    cfg.Host("rabbitmq-cluster", h =>
    {
        h.Username("app-user");
        h.Password("app-password");
        h.Heartbeat(TimeSpan.FromSeconds(30));
        h.RequestedChannelMax(100);
        h.UseCluster(c =>
        {
            c.Node("rabbit-1");
            c.Node("rabbit-2");
            c.Node("rabbit-3");
        });
    });

    cfg.UseDelayedMessageScheduler();

    cfg.ConfigureEndpoints(context, e =>
    {
        e.SetQuorumQueue(3);
    });
});
```

### Monitoring

```csharp
public class BusObserver : IBusObserver
{
    public Task PostCreate(IBus bus) => Task.CompletedTask;
    public Task CreateFaulted(Exception exception) => Task.CompletedTask;
    public Task PreStart(IBus bus) => Task.CompletedTask;
    public Task PostStart(IBus bus, BusReady busReady) => Task.CompletedTask;
    public Task StartFaulted(IBus bus, Exception exception) => Task.CompletedTask;
    public Task PreStop(IBus bus) => Task.CompletedTask;
    public Task PostStop(IBus bus) => Task.CompletedTask;
    public Task StopFaulted(IBus bus, Exception exception) => Task.CompletedTask;
}

cfg.ConnectBusObserver(new BusObserver());
```

---

*End of Section 3 — MassTransit Deep Dive*
