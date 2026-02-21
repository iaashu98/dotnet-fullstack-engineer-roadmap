# Part 2 — Access Modifiers & Polymorphism Keywords

**Playbook:** Mastering Classes & Object Design in .NET Core  
**Series:** [Part 1](./Part-1-Foundations.md) → **Part 2** → [Part 3](./Part-3-OOP-and-Case-Studies.md)

---

## Section 3 — Access Modifiers: The Architecture of Visibility

Access modifiers are not just technical rules — they are **design decisions**. Every choice is a statement about who should be able to see, reach, and modify your code. In a layered architecture, they are the enforcement mechanism for dependency rules.

The mental model: **Visibility is responsibility boundary.**

---

### 3.1 `public`

Accessible from **anywhere** — same assembly, different assembly, derived class, extension method, reflection.

```csharp
public interface IOrderService
{
    Task<OrderResult> PlaceOrderAsync(OrderRequest request);
}

public class OrderDto
{
    public Guid Id { get; init; }
    public string Status { get; init; } = string.Empty;
}
```

**In architecture:** `public` means part of the **published contract**. Once something is public, changing it is a breaking change. Every public member is a promise.

**Layered architecture rules:**
- Domain contracts (interfaces, DTOs) → `public`
- Application layer ports (interfaces your use cases depend on) → `public`
- API models (request/response) → `public`
- Infrastructure implementations → **NOT public** (use `internal`)

**When NOT to use `public`:**
- Concrete implementation classes (repositories, HTTP clients, external adapters)
- Internal utility/helper classes
- Anything that is an implementation detail

**Common mistake:** Making every class `public` by default. This leaks internals and forces consumers to depend on concrete implementations rather than contracts.

---

### 3.2 `private`

Accessible only **within the declaring class or struct**. The strongest encapsulation barrier.

```csharp
public class LoyaltyCalculator
{
    private const decimal PointsPerDollar = 1.5m;
    private readonly ILoyaltyTierRepository _tierRepo;

    public LoyaltyCalculator(ILoyaltyTierRepository tierRepo) => _tierRepo = tierRepo;

    public async Task<decimal> CalculateAsync(decimal spendAmount)
    {
        var tier = await FetchTierAsync();
        return ApplyTierMultiplier(spendAmount * PointsPerDollar, tier);
    }

    private async Task<LoyaltyTier> FetchTierAsync() => await _tierRepo.GetCurrentTierAsync();

    private decimal ApplyTierMultiplier(decimal basePoints, LoyaltyTier tier)
        => basePoints * tier.Multiplier;
}
```

**In architecture:** `private` is your implementation firewall. Refactoring private members never breaks external callers. Always default field and helper methods to `private` first, and promote only when necessary.

**Rule:** If in doubt, make it `private`.

---

### 3.3 `protected`

Accessible within the **declaring class AND derived classes** — regardless of assembly.

```csharp
public abstract class BaseEventHandler<TEvent>
{
    protected readonly ILogger Logger;
    protected BaseEventHandler(ILogger logger) => Logger = logger;

    public async Task HandleAsync(TEvent @event)
    {
        Logger.LogInformation("Handling event {EventType}", typeof(TEvent).Name);
        await HandleCoreAsync(@event);
    }

    protected abstract Task HandleCoreAsync(TEvent @event);

    // Available to subclasses for shared retry logic
    protected async Task RetryAsync(Func<Task> action, int maxRetries = 3)
    {
        for (int i = 0; i < maxRetries; i++)
        {
            try { await action(); return; }
            catch when (i < maxRetries - 1) { await Task.Delay(100 * (i + 1)); }
        }
        await action(); // let final exception propagate
    }
}
```

**In architecture:** `protected` is the **extension surface for inheritance**. It is the API you expose to your subclasses. Design it as carefully as you design public APIs — it is a contract with future derived classes.

**When NOT to use:** When you have no intention of enabling inheritance (use `private` + composition instead). Don't spray `protected` "just in case" someone might want to subclass.

---

### 3.4 `internal`

Accessible only **within the declaring assembly**. The **assembly boundary enforcer**.

```csharp
// In the Infrastructure assembly
internal sealed class SqlCustomerRepository : ICustomerRepository
{
    private readonly AppDbContext _db;
    public SqlCustomerRepository(AppDbContext db) => _db = db;

    public Task<Customer?> GetByIdAsync(Guid id)
        => _db.Customers.FirstOrDefaultAsync(c => c.Id == id);
}
```

```csharp
// In the same Infrastructure assembly — registration is internal too
internal static class RepositoryExtensions
{
    internal static IServiceCollection AddRepositories(this IServiceCollection services)
    {
        services.AddScoped<ICustomerRepository, SqlCustomerRepository>();
        return services;
    }
}
```

**In architecture:** This is the **default you should be using** for concrete classes in library/module projects. It ensures only the DI registration is the entry point, not direct instantiation by callers.

**Assembly-level thinking:** In a solution with `Domain`, `Application`, `Infrastructure`, `API` projects:
- `Domain` entities and interfaces → `public`
- `Application` use cases (services, handlers) → `public` (consumed by API layer)
- `Infrastructure` implementations → `internal sealed`
- `API` controllers → `public` (required by the framework)

**Test access:** Use `[assembly: InternalsVisibleTo("MyProject.Tests")]` in the project's `AssemblyInfo.cs` or a `using` directive to expose internals to test assemblies without making them fully public.

---

### 3.5 `protected internal`

Accessible from **any class in the same assembly** OR **any derived class in any assembly** (the *union* of `protected` and `internal`).

```csharp
public abstract class BaseRepository<T>
{
    protected internal AppDbContext DbContext { get; }

    protected internal BaseRepository(AppDbContext db) => DbContext = db;
}
```

**When to use:** Rare in practice. Typically:
- Framework code where derived classes in external assemblies need access
- ASP.NET Core middleware components designed for extension
- Base class library types

**In typical application code, `protected internal` is rarely the right answer.** If you find yourself needing it, reconsider whether inheritance is the right design.

---

### 3.6 `private protected`

Accessible only from **derived classes within the same assembly** (the *intersection* of `protected` and `internal`). Added in C# 7.2.

```csharp
public abstract class BaseValidator
{
    // Only subclasses IN THIS ASSEMBLY can call this
    private protected ValidationContext CreateContext(object subject)
        => new(subject, ServiceProvider);

    private protected IServiceProvider ServiceProvider { get; init; } = null!;
}
```

**When to use:** Designing a class hierarchy where the base class has helpers that only internal concrete implementations should use — but not external consumers who might inherit.

**In practice:** Used in framework code more than application code. For most business logic services, you won't need this.

---

### Access Modifier Summary for Layered Architecture

| Context | Use |
|---------|-----|
| Domain entity / value object | `public` |
| Application interface (port) | `public` |
| Application use case class | `public sealed` |
| Infrastructure implementation | `internal sealed` |
| Shared utility with extension methods | `public static` |
| Internal helper class | `internal` or `private` |
| Base class extension API | `protected` |
| Field/dependency | `private readonly` |

---

## Section 4 — Polymorphism Keywords: How Method Dispatch Works

Polymorphism in C# is not just "override a method." It's a precise mechanism with compile-time vs. runtime implications, performance tradeoffs, and architecture consequences. You need to understand how the runtime resolves method calls.

---

### 4.1 How Method Dispatch Works — The Mental Model

When you call a method on an object, the runtime needs to decide: **which implementation runs?**

Two mechanisms:

**Compile-time dispatch (static dispatch):**  
The compiler resolves the method at compile time based on the **declared type** of the reference. No virtual dispatch. Fast.

**Runtime dispatch (virtual dispatch):**  
The runtime looks up the object's actual type at call time and dispatches to the correct override. This is how polymorphism works. Slightly slower than static dispatch.

```csharp
BaseService service = new ConcreteService(); // declared type: BaseService

service.Process(); // which Process() is called?

// If Process() is virtual → ConcreteService.Process() — runtime dispatch
// If Process() is NOT virtual → BaseService.Process() — compile-time dispatch
```

**The virtual table (vtable) — conceptual model:**  
Each class that has virtual methods gets a vtable — a lookup table of pointers to method implementations. When an object is created, it gets a pointer to its class's vtable. When you call a virtual method, the runtime follows the object's vtable pointer → finds the method pointer → calls it.

This is why virtual dispatch has a tiny overhead: one extra pointer dereference. In most backend code, this overhead is completely negligible. In extremely hot paths (millions of calls/sec), it matters.

---

### 4.2 `virtual`

Marks a method as **dispatchable at runtime** — derived classes *can* override it, but don't have to.

```csharp
public class AuditableRepository<T>
{
    public virtual async Task<T?> GetByIdAsync(Guid id)
    {
        var entity = await DbContext.Set<T>().FindAsync(id);
        LogAccess(id, entity != null);
        return entity;
    }

    protected virtual void LogAccess(Guid id, bool found)
    {
        // default: no-op; subclasses can override
    }
}
```

**When to use `virtual`:**
- When you're designing a base class that should be extensible by subclasses
- Template Method pattern — the algorithm skeleton calls virtual methods
- ASP.NET Core framework patterns (middleware, DI attributes)

**When NOT to make methods `virtual`:**
- When you don't intend the method to be overridden — you pay the dispatch cost with no gain
- In sealed classes — irrelevant (sealed removes the ability to override)
- Simple property accessors or thin delegating methods

**Performance consideration:** In ASP.NET Core hot path code (e.g., middleware, model binders), Kestrel and the framework itself are careful about which things are sealed and which are virtual for this reason.

---

### 4.3 `override`

Replaces a `virtual` or `abstract` method in the base class with a new implementation.

```csharp
public class CachedCustomerRepository : CustomerRepository
{
    private readonly IDistributedCache _cache;

    public CachedCustomerRepository(AppDbContext db, IDistributedCache cache) : base(db)
        => _cache = cache;

    public override async Task<Customer?> GetByIdAsync(Guid id)
    {
        var cached = await _cache.GetAsync<Customer>($"customer:{id}");
        if (cached is not null) return cached;

        var entity = await base.GetByIdAsync(id); // call base
        if (entity is not null)
            await _cache.SetAsync($"customer:{id}", entity, TimeSpan.FromMinutes(5));
        return entity;
    }
}
```

**Key rules:**
- You can only `override` a method marked `virtual` or `abstract`
- The signature (name + parameters + return type) must match
- `override` methods are themselves virtual — derived classes can override them further (unless sealed)
- Use `base.Method()` to call the base implementation when you want to extend, not replace

---

### 4.4 `abstract` (on methods)

An `abstract` method has **no implementation in the base class**. Derived classes are **required** to override it. You can only declare abstract methods in abstract classes.

```csharp
public abstract class PaymentGateway
{
    // Required — every concrete gateway must implement this
    public abstract Task<PaymentResult> ChargeAsync(PaymentRequest request);
    public abstract Task<RefundResult> RefundAsync(string transactionId, decimal amount);

    // Optional — has default, can be overridden
    public virtual string GetGatewayName() => GetType().Name;
}

public class StripeGateway : PaymentGateway
{
    public override async Task<PaymentResult> ChargeAsync(PaymentRequest request)
    {
        // Stripe-specific charge logic
    }

    public override async Task<RefundResult> RefundAsync(string transactionId, decimal amount)
    {
        // Stripe-specific refund logic
    }
}
```

**Abstract vs Virtual comparison:**

| | `virtual` | `abstract` |
|--|-----------|-----------|
| Has implementation | Yes | No |
| Derived class must override | No (optional) | Yes (mandatory) |
| Can be in concrete class | Yes | No — abstract class only |
| Purpose | Provide default, allow override | Enforce contract, force implementation |

---

### 4.5 `sealed override`

Prevents further overriding of an `override` method in subclasses. Seals a specific method without sealing the entire class.

```csharp
public abstract class BaseMiddleware
{
    protected abstract Task InvokeAsync(HttpContext context, RequestDelegate next);

    // Subclasses can override this to add custom error formatting
    public virtual IActionResult FormatError(Exception ex)
        => new ObjectResult(new { error = ex.Message }) { StatusCode = 500 };
}

public class GlobalExceptionMiddleware : BaseMiddleware
{
    protected override async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        try { await next(context); }
        catch (Exception ex) { context.Response.StatusCode = 500; }
    }

    // No further sub-classing of FormatError allowed from this class down
    public sealed override IActionResult FormatError(Exception ex)
        => new ObjectResult(new ProblemDetails { Title = ex.Message }) { StatusCode = 500 };
}
```

**When to use:** When you've provided a final, correct override that should not be further changed by subclasses who might not understand the contract being fulfilled.

---

### 4.6 `new` Keyword — Method Hiding

The `new` keyword on a method explicitly **hides** a base class member rather than overriding it. This is **NOT** polymorphism — it's name shadowing.

```csharp
public class BaseLogger
{
    public void Log(string message) => Console.WriteLine($"[Base] {message}");
}

public class DerivedLogger : BaseLogger
{
    public new void Log(string message) => Console.WriteLine($"[Derived] {message}");
}
```

```csharp
DerivedLogger d = new DerivedLogger();
d.Log("hello");                // "[Derived] hello"

BaseLogger b = new DerivedLogger();
b.Log("hello");                // "[Base] hello" — dispatch uses declared type!
```

**The critical point:** With `new`, the method called depends on the **declared type of the reference**, not the actual object type. This breaks polymorphism.

**When to use:** Almost never in business logic. Legitimate uses:
- Dealing with legacy base classes you don't control
- Framework version conflicts where a base class added a method you already had

**Warning sign:** If you're reaching for `new` on a method, either:
1. The base class design is flawed (fix the hierarchy), or
2. You shouldn't be inheriting from it at all (use composition)

---

### 4.7 `base` Keyword

Calls the **base class's version** of a method from within a derived class.

```csharp
public class EnhancedOrderService : OrderService
{
    private readonly IAuditLog _audit;

    public EnhancedOrderService(IOrderRepository repo, IAuditLog audit) : base(repo)
        => _audit = audit;

    public override async Task<OrderResult> PlaceOrderAsync(OrderRequest request)
    {
        var result = await base.PlaceOrderAsync(request); // call base logic
        await _audit.RecordAsync($"Order placed: {result.OrderId}");
        return result;
    }
}
```

**Important:** In constructors, `base(...)` chains to the parent constructor. The parent constructor always runs first.

**Design consideration:** Calling `base` creates a tight dependency on the base class implementation. If the base class changes its logic, your override is silently affected. This is one reason why **composition is often preferred over inheritance** — the dependencies are explicit and injectable.

---

### 4.8 Compile-Time vs Runtime Polymorphism Summary

| Mechanism | Dispatch time | Keyword | Overridable | Notes |
|-----------|--------------|---------|-------------|-------|
| Regular method | Compile-time | (none) | No | Fastest |
| Method hiding | Compile-time | `new` | No | Breaks polymorphism |
| Virtual method | Runtime | `virtual` + `override` | Yes (unless sealed) | True OOP polymorphism |
| Abstract method | Runtime | `abstract` + `override` | Yes (unless sealed) | Forces implementation |
| Interface dispatch | Runtime | (implicit) | Yes | Similar to virtual |

---

### 4.9 How ASP.NET Core Uses Virtual Methods

Understanding how the framework uses these keywords helps you extend it correctly:

- `Controller.OnActionExecuting()` — `virtual`, you can `override` for controller-wide filters
- `DbContext.OnModelCreating()` — `virtual`, you `override` to configure EF Core mappings
- `DbContext.OnConfiguring()` — `virtual`, you `override` for fallback configuration
- `IdentityUser` properties — `virtual`, allows EF Core lazy loading proxies
- `DbContext.SaveChanges()` / `SaveChangesAsync()` — `virtual`, lets you intercept to add auditing

This is a key pattern: **frameworks expose extension points as virtual methods**. When building your own extensible components, follow the same approach — use virtual for extension points, sealed for locking down final implementations.

---

**→ Continue to [Part 3: OOP Principles & Real Backend Case Studies](./Part-3-OOP-and-Case-Studies.md)**
