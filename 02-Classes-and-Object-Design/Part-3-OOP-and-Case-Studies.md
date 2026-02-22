# Part 3 — OOP Principles & Real Backend Case Studies

**Playbook:** Mastering Classes & Object Design in .NET Core  
**Series:** [Part 2](./Part-2-Modifiers-and-Polymorphism.md) → **Part 3** → [Part 4](./Part-4-Decision-Framework-and-AntiPatterns.md)

---

## Section 5 — OOP Principles: What They Actually Mean in Backend Code

The four OOP principles aren't academic concepts — they are engineering disciplines. Here's how they map to real C# keywords and backend decisions.

---

### 5.1 Encapsulation

**Principle:** Bundle state and behavior together; hide internal implementation; expose only intentional contracts.

**What it prevents:** Caller code reaching into your objects, reading or mutating internal state freely, or depending on implementation details.

**C# mechanisms:**
- `private` fields / `private readonly` fields
- Properties with asymmetric access (`public get; private set;`, `init`)
- Constructor injection (callers can't build you without giving you what you need)
- `internal sealed class` for implementation types

```csharp
// BAD — fully exposed
public class Order
{
    public Guid Id;
    public List<OrderItem> Items = new();
    public decimal Total;

    public void AddItem(OrderItem item)
    {
        Items.Add(item);
        Total += item.Price; // fragile: what if caller modifies Items directly after?
    }
}

// GOOD — encapsulated
public class Order
{
    private readonly List<OrderItem> _items = new();

    public Guid Id { get; }
    public IReadOnlyList<OrderItem> Items => _items.AsReadOnly();
    public decimal Total { get; private set; }

    public Order(Guid id) => Id = id;

    public void AddItem(OrderItem item)
    {
        _items.Add(item);
        Total += item.Price;
    }
}
```

**Why it matters:** In the bad version, any caller can add to `Items` directly without the total being updated. This is a data integrity bug disguised as simplicity. Encapsulation prevents inconsistent state.

**Backend rule:** Domain entities should never expose raw mutable collections. Expose `IReadOnlyList<T>` and route all mutations through behavior methods.

---

### 5.2 Abstraction

**Principle:** Expose only what the caller needs. Hide complexity behind a stable interface.

**What it prevents:** Callers knowing HOW something works, not just WHAT it does.

**C# mechanisms:**
- `interface` — the purest form of abstraction
- `abstract class` — abstraction + shared scaffolding
- Dependency injection (callers receive an interface, not a concrete type)

```csharp
// The abstraction — what the application layer sees
public interface ILoyaltyEngine
{
    Task<PointsResult> CalculateEarnedPointsAsync(OrderSummary order);
    Task<bool> CanRedeemAsync(Guid customerId, int pointsRequested);
}

// The concrete implementation — in the infrastructure layer
internal sealed class TieredLoyaltyEngine : ILoyaltyEngine
{
    private readonly ICustomerRepository _customers;
    private readonly ITierRepository _tiers;

    // ... complex tier calculation logic the caller never sees
}
```

**Abstraction is NOT about having lots of interfaces.** It's about the right caller knowing the right level of detail. A controller doesn't need to know if loyalty is calculated using a flat rate, tiers, or an ML model. It calls the interface and trusts the contract.

---

### 5.3 Inheritance

**Principle:** Derive a new type from a base type, inheriting its interface and (some of) its implementation.

**What it prevents (when used well):** Code duplication in a family of related types with shared scaffolding.

**C# mechanisms:**
- Extends from a class: `: BaseClass`
- Calls parent init: `base(...)`
- Overrides behavior: `override`

**The inheritance trap:** Most problems with inheritance come from using it to **share code** instead of to **model an is-a relationship**.

```csharp
// CORRECT — genuine "is-a"
// EmailNotificationSender IS-A NotificationSender
public class EmailNotificationSender : NotificationSender { }

// WRONG — sharing code, not modeling identity
// OrderService IS NOT A BaseService
// Use composition + shared dependencies instead
public class OrderService : BaseService { } // just to get LogError()?
```

**Composition over inheritance (C# way):**

```csharp
// DON'T — inherit just to get shared behavior
public class OrderService : BaseService
{
    public override Task ProcessAsync() { ... }
}

// DO — inject the shared behavior
public class OrderService
{
    private readonly IValidator<OrderRequest> _validator;
    private readonly IAuditLogger _audit;
    private readonly ILogger<OrderService> _logger;

    // Each dependency is explicit, testable, swappable
}
```

**Rule:** Inheritance depth beyond 2 levels is almost always a design error. Flatten with composition.

---

### 5.4 Polymorphism

**Principle:** Different types can be treated uniformly through a shared interface, with concrete behavior resolved at runtime.

**C# mechanisms:**
- `virtual` + `override` / `abstract` + `override` — class polymorphism
- Interface implementation — interface polymorphism (more common in modern .NET)

```csharp
// Polymorphism via interface (preferred in .NET)
public interface INotificationChannel
{
    Task SendAsync(NotificationMessage message);
}

public class EmailChannel : INotificationChannel { ... }
public class SmsChannel : INotificationChannel { ... }
public class PushChannel : INotificationChannel { ... }

// Consumer doesn't care which — polymorphic dispatch at runtime
public class NotificationRouter
{
    private readonly IEnumerable<INotificationChannel> _channels;

    public NotificationRouter(IEnumerable<INotificationChannel> channels)
        => _channels = channels;

    public async Task NotifyAsync(NotificationMessage message, string[] targetChannels)
    {
        foreach (var channel in _channels.Where(c => targetChannels.Contains(c.GetType().Name)))
            await channel.SendAsync(message);
    }
}
```

---

### 5.5 Composition vs Inheritance — The Practical Rule

| Scenario | Choose |
|----------|--------|
| Types genuinely share identity hierarchy | Inheritance |
| Types share behavior but not identity | Composition |
| You can't modify the base class | Composition |
| You need to mix multiple "behaviors" | Composition (interface segregation) |
| Framework requires inheritance (controllers, DbContext) | Inheritance (no choice, keep it thin) |
| Building a reusable library with clear extension points | Inheritance (template method) |

**The correct question:** "Is `DerivedClass` a kind of `BaseClass`?" If the answer is "kind of" or "for code sharing," use composition.

---

## Section 6 — Real Backend Case Studies

Five scenario-based designs. For each: which class type, which modifiers, why, and the contrast between senior and junior approaches.

---

### Case Study 1 — Loyalty Program Service Layer

**Scenario:** Design the service layer for calculating and awarding loyalty points when a customer places an order.

#### What a junior might do:

```csharp
// Junior: one big class with everything
public class LoyaltyService
{
    private AppDbContext _db;

    public async Task<decimal> GetPoints(Guid customerId)
    {
        var customer = await _db.Customers.FindAsync(customerId);
        return customer.Points; // direct DB access from service
    }

    public async Task AwardPoints(Guid customerId, decimal orderTotal)
    {
        var customer = await _db.Customers.FindAsync(customerId);
        customer.Points += orderTotal * 1.5m; // hard-coded business rule
        await _db.SaveChangesAsync();
    }

    public async Task SendEmail(Guid customerId)
    {
        // Email logic mixed with points logic — no separation
    }
}
```

#### What a senior does:

```csharp
// Domain: immutable value object for rules
public sealed record LoyaltyRate(decimal PointsPerDollar)
{
    public decimal Calculate(decimal spendAmount) => spendAmount * PointsPerDollar;
}

// Domain: entity behavior is explicit
public class LoyaltyAccount
{
    private readonly List<PointTransaction> _transactions = new();

    public Guid CustomerId { get; }
    public decimal Balance { get; private set; }
    public IReadOnlyList<PointTransaction> Transactions => _transactions.AsReadOnly();

    public void AwardPoints(decimal amount, string reason)
    {
        if (amount <= 0) throw new DomainException("Award amount must be positive.");
        Balance += amount;
        _transactions.Add(new PointTransaction(amount, reason, DateTime.UtcNow));
    }
}

// Application: thin orchestrator
public sealed class LoyaltyPointsService : ILoyaltyPointsService
{
    private readonly ILoyaltyAccountRepository _repo;
    private readonly ILoyaltyRateProvider _rateProvider;
    private readonly IEventPublisher _events;

    public LoyaltyPointsService(
        ILoyaltyAccountRepository repo,
        ILoyaltyRateProvider rateProvider,
        IEventPublisher events)
    {
        _repo = repo;
        _rateProvider = rateProvider;
        _events = events;
    }

    public async Task AwardForOrderAsync(Guid customerId, decimal orderTotal, CancellationToken ct)
    {
        var account = await _repo.GetByCustomerIdAsync(customerId, ct)
            ?? throw new DomainException($"No loyalty account for customer {customerId}");

        var rate = await _rateProvider.GetCurrentRateAsync(ct);
        var points = rate.Calculate(orderTotal);

        account.AwardPoints(points, $"Order spend: {orderTotal:C}");

        await _repo.UpdateAsync(account, ct);
        await _events.PublishAsync(new PointsAwardedEvent(customerId, points), ct);
    }
}
```

**Design choices:**
- `LoyaltyAccount` is a **normal class** — has identity, mutable state through explicit behavior
- `LoyaltyRate` is a **sealed record** — value semantics, immutable calculation rule
- `LoyaltyPointsService` is **sealed** — final implementation, no subclassing needed
- All dependencies are **interfaces** — testable, swappable
- Email notification is NOT here — it's decoupled via events

---

### Case Study 2 — Repository Layer Design

**Scenario:** Design a repository layer for a multi-entity ASP.NET Core Web API.

#### What a junior might do:
```csharp
// Junior: concrete dependency everywhere
public class OrderController : ControllerBase
{
    private readonly OrderRepository _repo = new(new AppDbContext()); // nightmare
}
```

#### What a senior does:

```csharp
// Generic base — reduces boilerplate
public abstract class EfRepository<TEntity> : IRepository<TEntity>
    where TEntity : class, IEntity
{
    protected readonly AppDbContext DbContext;

    protected EfRepository(AppDbContext dbContext) => DbContext = dbContext;

    public virtual Task<TEntity?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => DbContext.Set<TEntity>().FindAsync(new object[] { id }, ct).AsTask();

    public void Add(TEntity entity) => DbContext.Add(entity);
    public void Remove(TEntity entity) => DbContext.Remove(entity);
}

// Specialized — concrete, internal, sealed
internal sealed class OrderRepository : EfRepository<Order>, IOrderRepository
{
    public OrderRepository(AppDbContext db) : base(db) { }

    public Task<List<Order>> GetByCustomerIdAsync(Guid customerId, CancellationToken ct)
        => DbContext.Orders
            .Where(o => o.CustomerId == customerId)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync(ct);
}
```

```csharp
// Registration: also internal in the Infrastructure project
internal static class RepositoryServiceExtensions
{
    internal static IServiceCollection AddRepositories(this IServiceCollection services)
    {
        services.AddScoped<IOrderRepository, OrderRepository>();
        services.AddScoped<ICustomerRepository, CustomerRepository>();
        return services;
    }
}
```

**Design choices:**
- `EfRepository<T>` is **abstract** — template with shared CRUD, can't be instantiated
- `OrderRepository` is **internal sealed** — callers use `IOrderRepository`, never the concrete
- Methods on base are **virtual** — concrete repos can override if caching or special handling needed
- `Add`/`Remove` are NOT virtual — tracking logic should not vary

---

### Case Study 3 — Domain Entity Design

**Scenario:** Design domain entities for an e-commerce order system.

```csharp
public abstract class BaseEntity
{
    public Guid Id { get; protected init; } = Guid.NewGuid();
    public DateTime CreatedAt { get; protected init; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; protected set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>(); // optimistic concurrency
}

public abstract class AuditableEntity : BaseEntity
{
    public Guid CreatedBy { get; protected init; }
    public Guid? LastModifiedBy { get; protected set; }
}

public sealed class Order : AuditableEntity
{
    private readonly List<OrderItem> _items = new();

    public Guid CustomerId { get; private init; }
    public OrderStatus Status { get; private set; } = OrderStatus.Pending;
    public decimal TotalAmount { get; private set; }
    public string? ShippingAddressSnapshot { get; private init; }

    public IReadOnlyList<OrderItem> Items => _items.AsReadOnly();

    // Factory method — controlled construction
    public static Order Create(Guid customerId, Guid createdBy, string shippingAddress)
        => new()
        {
            CustomerId = customerId,
            CreatedBy = createdBy,
            ShippingAddressSnapshot = shippingAddress
        };

    public void AddItem(ProductId productId, int quantity, decimal unitPrice)
    {
        var item = new OrderItem(Id, productId, quantity, unitPrice);
        _items.Add(item);
        TotalAmount += item.LineTotal;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Confirm()
    {
        if (Status != OrderStatus.Pending)
            throw new DomainException("Can only confirm a pending order.");
        Status = OrderStatus.Confirmed;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Cancel(string reason)
    {
        if (Status is OrderStatus.Shipped or OrderStatus.Completed)
            throw new DomainException("Cannot cancel a shipped or completed order.");
        Status = OrderStatus.Cancelled;
        UpdatedAt = DateTime.UtcNow;
    }
}
```

**Design choices:**
- `BaseEntity` is **abstract** (never instantiated directly), exposes `protected init` (only derived classes set these during construction)
- `Order` is **sealed** — no more derivation; it's a final domain object
- `_items` is **private** — callers use `Items` (read-only projection)
- Factory method `Create` — controlled construction prevents invalid states at birth
- Behavior methods (`Confirm`, `Cancel`) — domain state machines, not data bags

---

### Case Study 4 — Middleware Design

**Scenario:** Design a request correlation ID middleware for ASP.NET Core.

```csharp
// The correlation context — scoped, immutable after creation
public sealed class CorrelationContext
{
    public string CorrelationId { get; }
    public CorrelationContext(string correlationId) => CorrelationId = correlationId;
}

// The middleware — not abstract, not sealed (ASP.NET Core convention)
public class CorrelationIdMiddleware
{
    private const string HeaderName = "X-Correlation-ID";
    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var id = context.Request.Headers.TryGetValue(HeaderName, out var existing)
            ? existing.ToString()
            : Guid.NewGuid().ToString();

        // Register in DI scope — makes it available to all services in this request
        var correlationCtx = new CorrelationContext(id);
        context.RequestServices
            .GetRequiredService<ICorrelationContextAccessor>()
            .Set(correlationCtx);

        context.Response.Headers[HeaderName] = id;

        using (LogContext.PushProperty("CorrelationId", id))
        {
            await _next(context);
        }
    }
}

// Extension for clean registration
public static class CorrelationIdMiddlewareExtensions
{
    public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder app)
        => app.UseMiddleware<CorrelationIdMiddleware>();
}
```

**Design choices:**
- `CorrelationContext` is **sealed** — final, no extension
- The middleware itself is an **ordinary class** — ASP.NET Core convention; framework discovers it by convention, not hierarchy
- `CorrelationContext` properties use `init` — set once, read-only thereafter
- `LogContext.PushProperty` — Serilog enrichment scoped to the request pipeline

---

### Case Study 5 — SDK Client Wrapper Design

**Scenario:** Design a wrapper around a third-party payment SDK.

```csharp
// The port (application layer defines it)
public interface IPaymentGateway
{
    Task<ChargeResult> ChargeAsync(ChargeRequest request, CancellationToken ct = default);
    Task<RefundResult> RefundAsync(string chargeId, decimal amount, CancellationToken ct = default);
}

// Infrastructure layer: SDK wrapper — internal + sealed
internal sealed class StripePaymentGateway : IPaymentGateway
{
    private readonly StripeClient _client;
    private readonly ILogger<StripePaymentGateway> _logger;

    public StripePaymentGateway(StripeClient client, ILogger<StripePaymentGateway> logger)
    {
        _client = client;
        _logger = logger;
    }

    public async Task<ChargeResult> ChargeAsync(ChargeRequest request, CancellationToken ct)
    {
        try
        {
            var options = new PaymentIntentCreateOptions
            {
                Amount = (long)(request.Amount * 100), // Stripe uses cents
                Currency = request.Currency.ToLower(),
                CustomerId = request.GatewayCustomerId
            };

            var service = new PaymentIntentService(_client);
            var intent = await service.CreateAsync(options, cancellationToken: ct);

            _logger.LogInformation("Stripe charge {IntentId} created", intent.Id);
            return ChargeResult.Success(intent.Id);
        }
        catch (StripeException ex)
        {
            _logger.LogError(ex, "Stripe charge failed: {Code}", ex.StripeError?.Code);
            return ChargeResult.Failure(ex.StripeError?.Code ?? "unknown", ex.Message);
        }
    }

    public async Task<RefundResult> RefundAsync(string chargeId, decimal amount, CancellationToken ct)
    {
        // ... refund logic
    }
}
```

```csharp
// Registration — hides StripeClient configuration inside Infrastructure
internal static class PaymentServiceExtensions
{
    internal static IServiceCollection AddPaymentGateway(
        this IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton(new StripeClient(config["Stripe:SecretKey"]));
        services.AddScoped<IPaymentGateway, StripePaymentGateway>();
        return services;
    }
}
```

**Design choices:**
- `StripePaymentGateway` is `internal sealed` — consumers must use `IPaymentGateway`; Stripe is a detail
- The interface is designed by the application layer — NOT by Stripe's SDK shape. This is the Dependency Inversion Principle in action
- `ChargeResult` is a **sealed record** — value type, carries status + data, immutable
- Scoped lifetime — fresh client context per request is safe

---

**→ Continue to [Part 4: Decision Framework & Anti-Patterns](./Part-4-Decision-Framework-and-AntiPatterns.md)**
