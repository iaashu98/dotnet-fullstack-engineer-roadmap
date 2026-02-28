# Part 5 — Microservices & Architecture

> **Rapid Fire .NET Core Interview Handbook — Senior Backend Engineer (6 YOE)**

---

## Question 39: Clean Architecture in .NET

### 🔹 What
Clean Architecture organizes code into concentric layers where **dependencies point inward** — outer layers depend on inner layers, never the reverse.

```
[Controllers / API]  → depends on →  [Application]  → depends on →  [Domain]
         ↓                                                             ↑
[Infrastructure]  ─────────── implements interfaces from ──────────────┘
```

| Layer | Contains | Depends On |
|-------|---------|------------|
| **Domain** | Entities, Value Objects, Domain Events, Interfaces | Nothing |
| **Application** | Use cases, Commands/Queries, DTOs, Validators | Domain |
| **Infrastructure** | EF Core, Repositories, External services, Email | Domain, Application |
| **API / Presentation** | Controllers, Minimal APIs, Middleware | Application |

### 🔹 Why
- **Testability** — Business logic (Domain + Application) has zero dependency on EF Core, HTTP, or external services. Pure unit tests.
- **Flexibility** — Swap PostgreSQL for MongoDB by changing Infrastructure only. Business logic untouched.
- **Maintainability** — Clear boundaries. New developers know where code lives.

### 🔹 When
**Use for:** Medium to large applications with 6+ month lifetimes, multiple developers, complex business logic.

**Overkill for:** Simple CRUD APIs, prototypes, microservices with 3 endpoints.

### 🔹 Common Interview Traps

1. **"Domain layer references EF Core"** — Anti-pattern. Domain defines `IOrderRepository`; Infrastructure implements it with EF Core.
2. **"Clean Architecture means more folders"** — It means dependency direction. You can have Clean Architecture in a single project with proper namespacing.
3. **"Every project needs Clean Architecture"** — No. A 5-endpoint microservice doesn't need 4 projects. Use Vertical Slices or simple layering.

---

## Question 40: CQRS Pattern & MediatR

### 🔹 What
**CQRS (Command Query Responsibility Segregation)** — Separate read and write operations into different models. Commands mutate state; Queries read state.

**MediatR** — A library that implements the Mediator pattern. Requests (commands/queries) are dispatched to handlers via a central mediator, decoupling sender from handler.

```csharp
// Command (write)
public record CreateOrderCommand(int CustomerId, List<OrderItem> Items) : IRequest<int>;

public class CreateOrderHandler : IRequestHandler<CreateOrderCommand, int>
{
    private readonly AppDbContext _db;
    public CreateOrderHandler(AppDbContext db) => _db = db;

    public async Task<int> Handle(CreateOrderCommand request, CancellationToken ct)
    {
        var order = new Order { CustomerId = request.CustomerId, Items = request.Items };
        _db.Orders.Add(order);
        await _db.SaveChangesAsync(ct);
        return order.Id;
    }
}

// Query (read)
public record GetOrderQuery(int OrderId) : IRequest<OrderDto>;

public class GetOrderHandler : IRequestHandler<GetOrderQuery, OrderDto>
{
    private readonly AppDbContext _db;
    public async Task<OrderDto> Handle(GetOrderQuery request, CancellationToken ct)
    {
        return await _db.Orders
            .AsNoTracking()
            .Where(o => o.Id == request.OrderId)
            .Select(o => new OrderDto { Id = o.Id, Total = o.Total })
            .FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException($"Order {request.OrderId} not found");
    }
}

// Controller
[HttpPost]
public async Task<IActionResult> Create(CreateOrderRequest request)
{
    var orderId = await _mediator.Send(new CreateOrderCommand(request.CustomerId, request.Items));
    return CreatedAtAction(nameof(GetById), new { id = orderId }, null);
}
```

### 🔹 Why
- **Separation of concerns** — Read models can be optimized independently (denormalized views, caching).
- **Scalability** — Scale read replicas independently from write databases.
- **Pipeline behaviors** — Cross-cutting concerns (validation, logging, transactions) as pipeline middleware.

### 🔹 Example — Pipeline Behaviors

```csharp
// Validation behavior — runs BEFORE every command handler
public class ValidationBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    private readonly IEnumerable<IValidator<TRequest>> _validators;

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        var failures = _validators
            .Select(v => v.Validate(request))
            .SelectMany(result => result.Errors)
            .Where(f => f != null)
            .ToList();

        if (failures.Any())
            throw new ValidationException(failures);

        return await next(); // Call the actual handler
    }
}
```

### 🔹 Common Interview Traps

1. **"CQRS requires Event Sourcing"** — No. CQRS is about separating read/write models. Event Sourcing is an optional addition.
2. **"MediatR is required for CQRS"** — No. MediatR is convenient but optional. You can implement CQRS with plain interfaces.
3. **"CQRS for every project"** — Overkill for simple CRUD. The overhead of commands/queries/handlers isn't justified when a controller calling a service is sufficient.

---

## Question 41: Event-Driven Architecture & MassTransit

### 🔹 What
**Event-driven architecture (EDA)** — Services communicate by publishing and subscribing to events through a message broker (RabbitMQ, Azure Service Bus, Amazon SQS).

**MassTransit** — A .NET abstraction layer over message brokers. It provides: transport abstraction, consumer pipeline, retry/circuit breaker, saga orchestration, and outbox pattern support.

```csharp
// Event contract (shared project)
public record OrderCreatedEvent(int OrderId, int CustomerId, decimal Total, DateTime CreatedAt);

// Publisher (Orders service)
await _publishEndpoint.Publish(new OrderCreatedEvent(order.Id, order.CustomerId, order.Total, DateTime.UtcNow));

// Consumer (Notifications service)
public class OrderCreatedConsumer : IConsumer<OrderCreatedEvent>
{
    public async Task Consume(ConsumeContext<OrderCreatedEvent> context)
    {
        var orderId = context.Message.OrderId;
        await _emailService.SendOrderConfirmation(context.Message.CustomerId, orderId);
    }
}
```

### 🔹 Why
- **Decoupling** — Orders service doesn't know about Notifications, Inventory, or Analytics services.
- **Resilience** — If Notifications is down, messages queue in RabbitMQ. Processed when it recovers.
- **Scalability** — Independent scaling. High-volume events don't block low-volume services.

### 🔹 When
**Use EDA for:** Cross-service communication, eventual consistency, background processing, event-driven workflows.

**Don't use for:** Operations requiring immediate consistency (payment authorization — use synchronous call or Saga).

### 🔹 Common Interview Traps

1. **"Events guarantee delivery"** — Depends on broker config. At-least-once delivery requires idempotent consumers.
2. **"MassTransit is RabbitMQ"** — MassTransit abstracts the broker. Switch from RabbitMQ to Azure Service Bus by changing configuration.

---

## Question 42: BackgroundService & IHostedService

### 🔹 What
**`IHostedService`** — Interface for long-running background tasks. `StartAsync` is called on app start, `StopAsync` on shutdown.

**`BackgroundService`** — Abstract base class implementing `IHostedService` with a simpler API: override `ExecuteAsync` for your long-running loop.

### 🔹 When
- Polling queues/databases for pending work.
- Running scheduled jobs.
- Processing background tasks (email sending, report generation).
- Health monitoring or metric collection.

### 🔹 Example

```csharp
public class PaymentRetryWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PaymentRetryWorker> _logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("PaymentRetryWorker starting");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                var failedPayments = await db.Payments
                    .Where(p => p.Status == PaymentStatus.Failed && p.RetryCount < 3)
                    .Take(50)
                    .ToListAsync(stoppingToken);

                foreach (var payment in failedPayments)
                {
                    await RetryPaymentAsync(payment, stoppingToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in PaymentRetryWorker");
            }

            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }
}
```

### 🔹 Common Interview Traps

1. **"ExecuteAsync blocks startup"** — If you `await` synchronous work before the first `await` in `ExecuteAsync`, it blocks the host from starting. Always use `Task.Yield()` or ensure quick first await.
2. **"Unhandled exceptions crash the host"** — In .NET 6+, unhandled exceptions in `ExecuteAsync` crash the entire host by default. Always wrap in try-catch.

---

## Question 43: Outbox Pattern

### 🔹 What
The outbox pattern ensures **reliable event publishing** in the face of failures. Instead of publishing directly to the message broker after a database write, you write the event to an **outbox table** in the same database transaction. A separate process reads the outbox and publishes events.

```
1. Business Operation + Event → Same DB Transaction → COMMIT
2. Background Worker reads Outbox → Publishes to RabbitMQ → Marks as Published
```

### 🔹 Why
Without outbox:
```
1. SaveChanges() → SUCCESS
2. Publish event to RabbitMQ → FAILS (broker down)
→ Database has the change, but no event was published → inconsistency
```

With outbox, both the business data and the event record are in the same transaction. Even if the broker is temporarily down, the event is safe in the database and will be published later.

### 🔹 How — MassTransit Outbox

```csharp
// Configuration
builder.Services.AddMassTransit(x =>
{
    x.AddEntityFrameworkOutbox<AppDbContext>(o =>
    {
        o.UsePostgres();
        o.UseBusOutbox(); // Processes outbox automatically
    });
});

// Usage — events are stored in outbox, not sent directly
public class CreateOrderHandler : IRequestHandler<CreateOrderCommand, int>
{
    private readonly AppDbContext _db;
    private readonly IPublishEndpoint _publisher;

    public async Task<int> Handle(CreateOrderCommand request, CancellationToken ct)
    {
        var order = new Order { ... };
        _db.Orders.Add(order);

        // This doesn't send to RabbitMQ yet — it writes to the outbox table
        await _publisher.Publish(new OrderCreatedEvent(order.Id), ct);

        await _db.SaveChangesAsync(ct);
        // Both the order AND the outbox message are committed atomically
        return order.Id;
    }
}
```

### 🔹 Common Interview Traps

1. **"Just publish and SaveChanges"** — If SaveChanges fails after Publish, the event is sent but the data isn't saved. Inconsistency.
2. **"Outbox guarantees exactly-once delivery"** — No. The outbox publisher might crash after publishing but before marking as sent → duplicate. Consumers must be idempotent.

---

## Question 44: Saga Orchestration (MassTransit)

### 🔹 What
A Saga coordinates a multi-step business process across multiple services. Each step may succeed or fail, and the saga defines compensating actions for failures.

**Orchestrated Saga** — A central coordinator (the saga state machine) tells each service what to do and handles responses.

### 🔹 Example

```csharp
// State machine saga — Order processing
public class OrderStateMachine : MassTransitStateMachine<OrderState>
{
    public State Submitted { get; private set; }
    public State PaymentPending { get; private set; }
    public State InventoryReserved { get; private set; }
    public State Completed { get; private set; }
    public State Faulted { get; private set; }

    public OrderStateMachine()
    {
        InstanceState(x => x.CurrentState);

        Event(() => OrderSubmitted, x => x.CorrelateById(m => m.Message.OrderId));
        Event(() => PaymentProcessed, x => x.CorrelateById(m => m.Message.OrderId));
        Event(() => PaymentFailed, x => x.CorrelateById(m => m.Message.OrderId));

        Initially(
            When(OrderSubmitted)
                .Then(ctx => { ctx.Saga.OrderId = ctx.Message.OrderId; })
                .Publish(ctx => new ProcessPaymentCommand(ctx.Saga.OrderId, ctx.Message.Total))
                .TransitionTo(PaymentPending));

        During(PaymentPending,
            When(PaymentProcessed)
                .Publish(ctx => new ReserveInventoryCommand(ctx.Saga.OrderId))
                .TransitionTo(InventoryReserved),
            When(PaymentFailed)
                .Publish(ctx => new CancelOrderCommand(ctx.Saga.OrderId))
                .TransitionTo(Faulted));
    }
}
```

### 🔹 Common Interview Traps

1. **"Sagas use distributed transactions"** — No. Sagas use compensating actions. If step 3 fails, steps 1 and 2 are compensated (undo) — not rolled back.
2. **"Saga state is in memory"** — It should be persisted (EF Core, Redis, MongoDB) for durability across restarts.

---

## Question 45: Idempotency

### 🔹 What
An operation is **idempotent** if executing it multiple times produces the same result as executing it once. Critical for at-least-once delivery systems (message brokers, retries).

### 🔹 How

```csharp
// Strategy 1: Idempotency key (from client or message ID)
[HttpPost]
public async Task<IActionResult> CreatePayment(
    [FromHeader(Name = "Idempotency-Key")] string idempotencyKey,
    CreatePaymentRequest request)
{
    // Check if this key was already processed
    var existing = await _db.Payments.FirstOrDefaultAsync(p => p.IdempotencyKey == idempotencyKey);
    if (existing != null)
        return Ok(existing); // Return the original result

    var payment = new Payment { IdempotencyKey = idempotencyKey, ... };
    _db.Payments.Add(payment);
    await _db.SaveChangesAsync();
    return CreatedAtAction(...);
}

// Strategy 2: For MassTransit consumers — use MessageId
public class OrderCreatedConsumer : IConsumer<OrderCreatedEvent>
{
    public async Task Consume(ConsumeContext<OrderCreatedEvent> context)
    {
        var messageId = context.MessageId; // Unique per message
        if (await _processed.ContainsAsync(messageId)) return; // Already processed

        // Process...
        await _processed.AddAsync(messageId);
    }
}
```

### 🔹 Common Interview Traps

1. **"All APIs are idempotent by default"** — GET/PUT/DELETE are semantically idempotent. POST is not. You must make POST idempotent explicitly.
2. **"Idempotency key never expires"** — It should. Store keys with a TTL (e.g., 24 hours) to prevent unbounded storage growth.

---

## Question 46: Health Checks & Observability

### 🔹 What
Health checks expose endpoints that report the health of your application and its dependencies.

```csharp
builder.Services.AddHealthChecks()
    .AddNpgSql(connectionString, name: "database")
    .AddRedis(redisConnectionString, name: "redis")
    .AddRabbitMQ(rabbitConnectionString, name: "rabbitmq")
    .AddCheck<CustomHealthCheck>("custom-check");

app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false // No dependency checks — just "is the app running?"
});

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = _ => true // Check all dependencies
});
```

**Observability pillars:**
- **Logging** — What happened (structured logs, correlation IDs).
- **Metrics** — How much (request count, latency p99, error rate).
- **Tracing** — How long and where (distributed trace across services — OpenTelemetry).

### 🔹 Common Interview Traps

1. **"Liveness = Readiness"** — Liveness: "is the process alive?" Readiness: "can it serve traffic?" Kubernetes uses both differently.
2. **"Health checks should be fast"** — They're called frequently (every 10-30s). Don't run expensive queries. Simple connectivity checks only.
