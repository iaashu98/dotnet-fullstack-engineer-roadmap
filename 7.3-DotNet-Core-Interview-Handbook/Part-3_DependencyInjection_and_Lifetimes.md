# Part 3 — Dependency Injection & Lifetimes

> **Rapid Fire .NET Core Interview Handbook — Senior Backend Engineer (6 YOE)**

---

## Question 19: Built-in DI Container Internals

### 🔹 What
ASP.NET Core ships with a **built-in IoC (Inversion of Control) container** — `Microsoft.Extensions.DependencyInjection`. It's a constructor-injection-only, no-frills container. You register services in `IServiceCollection`, build it into a `ServiceProvider`, and resolve services via constructor injection.

Mental model: **DI Container = a factory that knows how to create any registered type, managing their lifetimes**.

### 🔹 Why
Without DI, classes create their own dependencies (`new DbContext()`, `new HttpClient()`). This creates:
- Tight coupling (can't swap implementations).
- Untestable code (can't mock dependencies).
- Lifecycle management nightmares (who disposes the DbContext?).

DI inverts this: classes DECLARE what they need (constructor parameters), the container PROVIDES it.

### 🔹 How
Registration happens in `IServiceCollection` — a list of `ServiceDescriptor` objects. Each descriptor holds:
- **Service type** (interface or abstract class).
- **Implementation type** (concrete class).
- **Lifetime** (Singleton, Scoped, Transient).

At `Build()`, the collection is compiled into a `ServiceProvider`. The provider uses the descriptors to create instances on demand, respecting lifetimes.

```csharp
// Registration
builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.AddSingleton<ICacheService, RedisCacheService>();
builder.Services.AddTransient<IEmailSender, SmtpEmailSender>();

// Resolution (automatic via constructor injection)
public class OrderService
{
    private readonly IOrderRepository _repo;       // Scoped — new per request
    private readonly ICacheService _cache;          // Singleton — shared across all requests
    private readonly IEmailSender _emailSender;     // Transient — new every time resolved

    public OrderService(IOrderRepository repo, ICacheService cache, IEmailSender emailSender)
    {
        _repo = repo;
        _cache = cache;
        _emailSender = emailSender;
    }
}
```

### 🔹 Common Interview Traps

1. **"The built-in container supports property injection"** — No. Constructor injection only. For property/method injection, use a third-party container (Autofac, Scrutor).
2. **"You can resolve services after Build()"** — You can resolve, but not register. The provider is immutable after compilation.
3. **"Multiple registrations of the same interface"** — The LAST registration wins for single resolution. All registrations are returned for `IEnumerable<T>` resolution.

---

## Question 20: Singleton vs Scoped vs Transient — Production Implications

### 🔹 What

| Lifetime | Instance Count | Created When | Disposed When | Usage |
|----------|---------------|-------------|---------------|-------|
| **Singleton** | 1 per app | First resolution | App shutdown | Caches, config, HTTP clients |
| **Scoped** | 1 per scope (request) | First resolution within scope | End of scope (request end) | DbContext, UnitOfWork, per-request state |
| **Transient** | New every resolution | Every time requested | GC (if IDisposable → scope disposal) | Lightweight, stateless services |

### 🔹 Why

**Singleton:**
- Shared across all requests, all threads. MUST be thread-safe.
- Example: `HttpClient` (via `IHttpClientFactory`), `IMemoryCache`, configuration objects.
- Danger: A Singleton holding mutable state without locks = race conditions.

**Scoped:**
- One instance per HTTP request. Perfect for request-scoped state.
- Example: `DbContext` (must NOT be shared across requests — not thread-safe).
- The DI container creates a new scope per request via `IServiceScopeFactory`.

**Transient:**
- New instance every time it's injected. No sharing, no thread-safety concerns.
- Example: Validators, formatters, lightweight stateless services.
- Warning: Transient `IDisposable` objects are tracked by the scope and disposed when the scope ends. This can cause memory pressure if many are created.

### 🔹 Example — Why This Matters

```csharp
// ❌ DISASTER: Singleton DbContext
builder.Services.AddSingleton<AppDbContext>(); // NEVER
// DbContext is NOT thread-safe. Shared Singleton = corrupted data, crashes

// ❌ HIDDEN BUG: Scoped service with mutable state in Singleton
builder.Services.AddSingleton<OrderProcessor>();
builder.Services.AddScoped<IOrderRepository, OrderRepository>();

public class OrderProcessor
{
    // OrderRepository is Scoped, but injected into Singleton
    // This is a CAPTIVE DEPENDENCY — the Singleton holds the first request's repository forever
    private readonly IOrderRepository _repo; // Stale! Wrong request scope!
}

// ✅ CORRECT: Match lifetimes or use factory
builder.Services.AddSingleton<OrderProcessor>();
public class OrderProcessor
{
    private readonly IServiceScopeFactory _scopeFactory;
    
    public async Task ProcessAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
        // Fresh Scoped instance per operation
    }
}
```

### 🔹 Common Interview Traps

1. **"Singleton is always best for performance"** — Only if the service is thread-safe and stateless (or safely manages shared state). A Singleton with unsynchronized mutable state is a ticking time bomb.
2. **"Transient means no disposal"** — Wrong. The scope tracks Transient `IDisposable` instances and disposes them at scope end.
3. **"DbContext can be Singleton for read-only queries"** — Still no. Change tracker state accumulates, and it's not thread-safe.

---

## Question 21: Captive Dependency Problem

### 🔹 What
A **captive dependency** occurs when a longer-lived service captures a shorter-lived dependency. The shorter-lived service is "held captive" beyond its intended lifetime.

```
Singleton (lives forever) → captures → Scoped (should die per request)
```

The Scoped service is created once (during the first request) and held by the Singleton forever. All subsequent requests use the same stale instance.

### 🔹 Why
This causes:
- **Stale data** — The DbContext from request #1 is used in request #10,000.
- **Memory leaks** — The Scoped service (and everything it references) never gets garbage collected.
- **Thread-safety violations** — The Scoped service wasn't designed for concurrent access.

### 🔹 How — Detection

```csharp
// Enable validation in Development
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateScopes = true;     // Throws if Scoped resolved from root
    options.ValidateOnBuild = true;    // Validates all registrations at startup
});
// In Production, these are off by default for performance
```

### 🔹 How — Fixes

```csharp
// Fix 1: Use IServiceScopeFactory
public class BackgroundOrderProcessor // Singleton
{
    private readonly IServiceScopeFactory _scopeFactory;

    public async Task ProcessAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // dbContext is properly scoped, disposed after using block
    }
}

// Fix 2: Factory-based registration
builder.Services.AddSingleton<IOrderProcessor>(sp =>
{
    // This factory is called once for Singleton
    // But it captures the ServiceProvider, which is wrong!
    // Use IServiceScopeFactory instead
});
```

### 🔹 Common Interview Traps

1. **"ValidateScopes catches all captive dependencies"** — It catches Scoped resolved from root provider. But it can't catch all logical misuses (e.g., Transient holding state).
2. **"Just make everything Singleton"** — Then you lose per-request isolation. Every request shares the same DbContext, same state. Data leaks between requests.

---

## Question 22: Factory-Based Registration

### 🔹 What
Instead of a simple `AddScoped<IService, Service>()`, you provide a factory function that controls HOW the service is created.

### 🔹 When
- Service needs constructor arguments that aren't in DI.
- You need conditional logic (e.g., different implementation based on config).
- Service needs manual configuration before use.

### 🔹 Example

```csharp
// Factory with configuration
builder.Services.AddScoped<IPaymentGateway>(sp =>
{
    var config = sp.GetRequiredService<IOptions<PaymentOptions>>().Value;
    return config.Provider switch
    {
        "stripe" => new StripeGateway(config.StripeApiKey),
        "razorpay" => new RazorpayGateway(config.RazorpayKey),
        _ => throw new InvalidOperationException($"Unknown provider: {config.Provider}")
    };
});

// Keyed services (.NET 8+)
builder.Services.AddKeyedScoped<INotificationSender, EmailSender>("email");
builder.Services.AddKeyedScoped<INotificationSender, SmsSender>("sms");
builder.Services.AddKeyedScoped<INotificationSender, PushSender>("push");

public class NotificationService
{
    public NotificationService(
        [FromKeyedServices("email")] INotificationSender emailSender,
        [FromKeyedServices("sms")] INotificationSender smsSender)
    { }
}
```

### 🔹 Common Interview Traps

1. **"Factory functions are called once for Singleton"** — Yes. The factory runs once, and the result is cached for the app's lifetime. For Transient, it runs on every resolution.
2. **"Factory captures wrong scope"** — If your factory lambda captures `sp` (the ServiceProvider), be aware: for Singleton factories, `sp` is the root provider.

---

## Question 23: Open Generics & Decorator Pattern

### 🔹 What
**Open generics** let you register a generic interface with a generic implementation — the container closes the generic at resolution time.

```csharp
// Open generic registration
builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));

// Resolution
// IRepository<Order>  → Repository<Order>  (container fills in Order)
// IRepository<Product> → Repository<Product> (container fills in Product)
```

**Decorator pattern via DI** — Wrapping a service with another service of the same interface (logging, caching, retry around an existing service). Not natively supported; use **Scrutor** library.

### 🔹 Example

```csharp
// Scrutor decorator
builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.Decorate<IOrderRepository, CachingOrderRepository>();
builder.Services.Decorate<IOrderRepository, LoggingOrderRepository>();

// Resolution: LoggingOrderRepository → CachingOrderRepository → OrderRepository
// Each wraps the previous

public class CachingOrderRepository : IOrderRepository
{
    private readonly IOrderRepository _inner;     // The actual repository
    private readonly IMemoryCache _cache;

    public CachingOrderRepository(IOrderRepository inner, IMemoryCache cache)
    {
        _inner = inner;
        _cache = cache;
    }

    public async Task<Order?> GetByIdAsync(int id)
    {
        return await _cache.GetOrCreateAsync($"order:{id}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
            return await _inner.GetByIdAsync(id);
        });
    }
}
```

### 🔹 Common Interview Traps

1. **"The built-in container supports decorators"** — Not natively. Use Scrutor or manual factory registration.
2. **"Open generics work with constraints"** — Yes. If `Repository<T>` has `where T : class`, it only matches requests for reference types.

---

## Question 24: Scoped Services in Background Services

### 🔹 What
`BackgroundService` / `IHostedService` are **Singleton** by nature. They're created once and run for the app's lifetime. You CANNOT directly inject Scoped services (like `DbContext`) into them.

### 🔹 How

```csharp
public class OrderProcessingWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OrderProcessingWorker> _logger;

    public OrderProcessingWorker(IServiceScopeFactory scopeFactory, ILogger<OrderProcessingWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            using var scope = _scopeFactory.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var processor = scope.ServiceProvider.GetRequiredService<IOrderProcessor>();

            try
            {
                var pendingOrders = await dbContext.Orders
                    .Where(o => o.Status == OrderStatus.Pending)
                    .Take(50)
                    .ToListAsync(stoppingToken);

                foreach (var order in pendingOrders)
                {
                    await processor.ProcessAsync(order, stoppingToken);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing orders");
            }

            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }
}
```

### 🔹 Common Interview Traps

1. **"Just inject DbContext into BackgroundService"** — Throws at runtime (with `ValidateScopes = true`) or causes captive dependency.
2. **"One scope per worker lifetime"** — No. Create a new scope per iteration/batch. Otherwise the DbContext grows unbounded (change tracker accumulates entities).
3. **"BackgroundService starts before the app is ready"** — `ExecuteAsync` is called during host startup but runs concurrently. Don't assume the HTTP pipeline is ready.

---

## Question 25: Circular Dependencies

### 🔹 What
Service A depends on Service B, and Service B depends on Service A. The container can't create either because each requires the other.

```
ServiceA → needs ServiceB
ServiceB → needs ServiceA
→ Stack overflow or container error
```

### 🔹 How — Fixes

```csharp
// Fix 1: Introduce an interface to break the cycle
// Instead of A → B → A, use A → B → IEventPublisher (implemented by C)

// Fix 2: Use Lazy<T>
public class ServiceA
{
    private readonly Lazy<ServiceB> _b;
    public ServiceA(Lazy<ServiceB> b) => _b = b;
    // ServiceB is only created when _b.Value is first accessed
}

// Fix 3: Restructure — extract shared logic into a third service
// A → SharedService ← B  (no cycle)

// Fix 4: Use IServiceProvider (last resort — service locator anti-pattern)
public class ServiceA
{
    private readonly IServiceProvider _sp;
    public void DoWork()
    {
        var b = _sp.GetRequiredService<ServiceB>();
    }
}
```

### 🔹 Common Interview Traps

1. **"Circular dependencies are normal"** — They signal a design problem. Restructure your code to break the cycle.
2. **"Lazy<T> is automatically supported"** — Not by the built-in container. Register a factory: `services.AddTransient(sp => new Lazy<ServiceB>(() => sp.GetRequiredService<ServiceB>()))`. Or use Scrutor/Autofac.
