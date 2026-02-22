# Part 1 — Foundations & All Class Types

**Playbook:** Mastering Classes & Object Design in .NET Core  
**Series:** [README](./README.md) → **Part 1** → [Part 2](./Part-2-Modifiers-and-Polymorphism.md)

---

## Section 1 — Foundations: What Classes Really Are

### 1.1 What Is a Class?

A class is a **blueprint** that defines state (fields/properties) and behavior (methods). At runtime, each `new` creates a distinct object — a concrete instance of that blueprint living on the managed heap.

```csharp
public class OrderProcessor
{
    private readonly IOrderRepository _repo;

    public OrderProcessor(IOrderRepository repo) => _repo = repo;

    public async Task ProcessAsync(Guid orderId) { /* ... */ }
}
```

That's not just syntax. That class defines:
- A **contract** — what it exposes to callers
- A **boundary** — what callers can't see (`private`)
- A **dependency surface** — what it needs to function
- A **lifecycle** — who creates it, who owns it, when it's disposed

Senior engineers think about all four. Junior engineers think only about the method body.

---

### 1.2 What Is an Object?

An object is a **live instance** of a class in heap memory. It has its own identity, its own state, and its own lifetime.

```csharp
var processor1 = new OrderProcessor(repo);
var processor2 = new OrderProcessor(repo);

// processor1 != processor2 — different identity, same shape
```

Objects are not just bags of data. In backend systems, an object often represents:
- A **domain concept** (`Order`, `Customer`, `LoyaltyAccount`)
- A **service** (`OrderService`, `EmailNotifier`)
- A **resource wrapper** (`DbContext`, `HttpClient`, `IDisposable` resource)

Each of these has different lifecycle expectations. More on this in 1.6.

---

### 1.3 Why Do Classes Exist?

Classes exist to solve two problems:

**1. Grouping related state and behavior (cohesion)**  
Without classes, you'd pass 8 parameters to every function and use global state — like early C code. Classes bundle the *what* (data) and *how* (behavior) together into a coherent unit.

**2. Hiding complexity behind a stable interface (encapsulation)**  
Every class is a wall. What's on its public surface is what the outside world can rely on. What's private is yours to change without breaking callers. This is the foundational contract of maintainability.

---

### 1.4 Memory Model — Stack vs Heap

This is frequently misunderstood. The accurate mental model:

| Storage | What goes there | Lifetime |
|---------|----------------|---------|
| **Stack** | Local variables, method parameters, value types (when not boxed), return addresses | Automatic — tied to method call frame |
| **Heap (Managed)** | All objects (instances of classes), strings, arrays, boxed value types | Controlled by GC |

```csharp
void ProcessOrder()
{
    int orderId = 42;                  // stack — int is a value type
    var order = new Order();           // 'order' reference on stack; Order object on heap
    var items = new List<OrderItem>(); // List object on heap; items reference on stack
}
// When method exits: stack frame is gone
// Order and List objects remain until GC collects them
```

**Why this matters for backend engineers:**

- Creating **many short-lived objects** in hot code paths (e.g., per-request middleware) contributes to GC pressure.
- Using `struct` (value types) for small, frequently-used data avoids heap allocations.
- `Span<T>`, `Memory<T>`, and `ArrayPool<T>` exist to help with high-throughput scenarios — but only matter at scale.
- In most business-logic backend code, you should **not optimize premature GC pressure**. Do not reach for `struct` unless you have profiler data demanding it.

---

### 1.5 Reference Types vs Value Types

| Aspect | Reference Types (class) | Value Types (struct, record struct) |
|--------|------------------------|-------------------------------------|
| Storage | Heap | Stack (or inline in parent struct) |
| Copy behavior | Copy of reference | Copy of full data |
| Default equality | Reference equality | Value equality |
| Nullability | Can be null | Cannot be null (unless `Nullable<T>`) |
| Inheritance | Yes | No (except interface) |
| Common use | Entities, services, repositories | DTOs, coordinates, money amounts, IDs |

```csharp
// Reference type — two variables share the same object
var a = new Order { Status = "Pending" };
var b = a;
b.Status = "Completed";
Console.WriteLine(a.Status); // "Completed" — same object!

// Value type — each has its own copy
var p1 = new Point(1, 2);
var p2 = p1;
// Modifying p2 doesn't affect p1
```

**Design implication:** Domain entities are almost always reference types. DTOs crossing service boundaries — especially read models — can be record types or value types for safe sharing.

---

### 1.6 Object Lifecycle in ASP.NET Core (DI Container Awareness)

One of the most practically critical topics for backend engineers. The DI container controls **when objects are created and destroyed**. Your class design must respect this.

#### Three Lifetimes

| Lifetime | Created | Destroyed | Use for |
|----------|---------|-----------|---------|
| **Singleton** | Once per app | App shutdown | Stateless services, caches, config, HttpClient wrappers |
| **Scoped** | Once per HTTP request | End of request | DbContext, unit-of-work, current user context |
| **Transient** | Every injection | Creator's scope ends | Lightweight stateless utilities |

#### The Captive Dependency Anti-Pattern

Injecting a **Scoped** service into a **Singleton** is a runtime bug waiting to happen:

```csharp
// BAD: Singleton captures a scoped DbContext — now DbContext is effectively a singleton
public class CacheService // registered as Singleton
{
    private readonly AppDbContext _db; // registered as Scoped — DANGEROUS

    public CacheService(AppDbContext db) => _db = db;
}
```

**What happens:** The `AppDbContext` injected at app startup is reused across all requests forever. EF Core's `DbContext` is not thread-safe. This causes query corruption or exceptions under concurrent load.

**Senior fix:** Inject `IServiceScopeFactory` instead and create a scope explicitly when you need a scoped service from a singleton:

```csharp
public class CacheService
{
    private readonly IServiceScopeFactory _scopeFactory;

    public CacheService(IServiceScopeFactory scopeFactory)
        => _scopeFactory = scopeFactory;

    public async Task RefreshAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        // safe: uses a fresh scope
    }
}
```

#### Lifecycle and Class Design

Your class's constructor signature IS your dependency declaration. Senior engineers design it to be:
- **Minimal** — only what the class truly needs
- **Interface-typed** — never concrete unless `sealed` and `internal` with specific reason
- **Scope-compatible** — no captive dependencies
- **Testable** — mockable, fakeable

---

## Section 2 — All Class Types in .NET

Every class type in C# is a specific tool. Using the wrong type creates either design debt or runtime surprises. Here is a complete, architect-level breakdown.

---

### 2.1 Normal Class (Instance Class)

**The default workhorse.**

```csharp
public class LoyaltyAccountService
{
    private readonly ILoyaltyRepository _repo;
    private readonly ILogger<LoyaltyAccountService> _logger;

    public LoyaltyAccountService(ILoyaltyRepository repo, ILogger<LoyaltyAccountService> logger)
    {
        _repo = repo;
        _logger = logger;
    }

    public async Task<decimal> GetBalanceAsync(Guid customerId)
    {
        _logger.LogInformation("Fetching balance for {CustomerId}", customerId);
        return await _repo.GetPointBalanceAsync(customerId);
    }
}
```

**When to use:** Services, repositories, controllers, middleware, domain entities — essentially everything that is stateful, has dependencies, or needs extension.

**When NOT to use:** When the type has no state and all methods are pure functions. Consider `static` or a `record` for pure transformations.

**Common mistake:** Making services stateful (storing request-specific data in fields). A service registered as Singleton with `private Guid _currentUserId` is a race condition.

**Interview framing:** *"Normal classes are instance-scoped state containers with behavior. I use them as the default and only deviate when there's a clear reason — like `static` for pure utilities or `abstract` for defining a family contract."*

---

### 2.2 Static Class

A class that **cannot be instantiated** and must contain only static members.

```csharp
public static class DateTimeProvider
{
    public static DateTime UtcNow => DateTime.UtcNow;
}

public static class HttpStatusMessages
{
    public const string NotFound = "The requested resource was not found.";
    public const string Unauthorized = "Authentication is required.";
}
```

**When to use:**
- Pure utility functions (extension methods, value parsers)
- Compile-time constants
- Application-level entry points (`Program.cs` helpers)
- Extension method containers

**When NOT to use:**
- Anything that has external dependencies (network, DB, file system) — untestable
- Anything that needs to be mocked in unit tests
- Service logic — you lose the ability to swap implementations

**The hidden cost:** Static classes are globally shared state. Any mutable static field is a potential race condition in a web server running under concurrent requests.

```csharp
// DANGEROUS in a web app
public static class RequestCounter
{
    public static int Count = 0; // race condition — use Interlocked.Increment
}
```

**Common mistake:** Writing all business logic as `static` methods because "it's simpler." It's simpler to write, but impossible to test and inflexible to change.

**Interview framing:** *"I use static classes for pure, stateless functions that will never need mocking or swapping. The moment something has a dependency or needs injection, it becomes a real class."*

---

### 2.3 Abstract Class

A class that **cannot be instantiated directly** and is meant to be inherited. It defines a template — some behavior is implemented, some is left to subclasses.

```csharp
public abstract class NotificationSender
{
    protected readonly ILogger Logger;

    protected NotificationSender(ILogger logger) => Logger = logger;

    // Template method — shared behavior
    public async Task SendAsync(NotificationPayload payload)
    {
        Logger.LogInformation("Sending via {Channel}", GetChannelName());
        await SendCoreAsync(payload);
        Logger.LogInformation("Sent successfully via {Channel}", GetChannelName());
    }

    // Subclasses must implement these
    protected abstract Task SendCoreAsync(NotificationPayload payload);
    protected abstract string GetChannelName();
}

public class EmailSender : NotificationSender
{
    private readonly ISmtpClient _smtp;

    public EmailSender(ISmtpClient smtp, ILogger<EmailSender> logger) : base(logger)
        => _smtp = smtp;

    protected override Task SendCoreAsync(NotificationPayload payload)
        => _smtp.SendAsync(payload.To, payload.Subject, payload.Body);

    protected override string GetChannelName() => "Email";
}
```

**When to use:**
- When multiple types share scaffolding code (logging, validation, lifecycle hooks) but differ in core logic
- Template Method pattern — define algorithm skeleton, leave steps to subclasses
- Base domain entities with auditing fields

**When NOT to use:**
- When subclasses don't share any implementation (use interface instead)
- When the hierarchy will go more than 2 levels deep (inheritance gets fragile fast)
- As a workaround for poor interface design

**Design implication:** Abstract class = shared state + contract enforcement. Interface = pure contract. When you need to share state or implementation, prefer abstract class. When you only need to define a contract, prefer interface.

**Common mistake:** Making an abstract class just to enforce a method signature. If there's no shared implementation, just use an interface.

**Interview framing:** *"Abstract class is for the Template Method pattern — I have common scaffolding code that should not be duplicated. The contract + shared skeleton lives in the abstract class, and subclasses fill in the variable parts."*

---

### 2.4 Sealed Class

A class marked `sealed` **cannot be inherited**. It is the final form.

```csharp
public sealed class AesEncryptionService : IEncryptionService
{
    private readonly byte[] _key;

    public AesEncryptionService(IOptions<EncryptionOptions> options)
        => _key = Convert.FromBase64String(options.Value.Key);

    public string Encrypt(string plaintext) { /* AES logic */ }
    public string Decrypt(string ciphertext) { /* AES logic */ }
}
```

**When to use:**
- Security-sensitive classes where behavior must not be overridden
- Value objects and small immutable helpers
- Performance-critical classes (JIT can devirtualize sealed class method calls)
- Any concrete leaf in a class hierarchy

**When NOT to use:**
- Classes you intend to extend in tests (e.g., sealing an entity class makes it harder to create test subclasses — though records handle this better)
- Framework base classes

**Performance note:** Sealed classes allow the JIT to use **direct dispatch** instead of virtual dispatch. This is meaningful in hot paths but negligible in business-logic code.

**Design rationale:** Every class you create should be either `abstract` (not final) or `sealed` (final). Leaving classes "open" by default is an implicit invitation to inherit, which creates hidden coupling. Prefer sealing by default unless you're designing for inheritance.

**Interview framing:** *"I seal classes by default in my library and infrastructure code. Inheritance is a strong coupling mechanism — it should be opted into explicitly, not accidentally enabled by leaving classes unsealed."*

---

### 2.5 Partial Class

A single class split across multiple `.cs` files. They are **merged at compile time** into one class.

```csharp
// OrderDbContext.cs
public partial class OrderDbContext : DbContext
{
    public DbSet<Order> Orders { get; set; }
    public DbSet<OrderItem> OrderItems { get; set; }
}

// OrderDbContext.Configuration.cs
public partial class OrderDbContext
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(OrderDbContext).Assembly);
    }
}
```

**When to use:**
- EF Core `DbContext` — split entity registrations from configuration
- Auto-generated code + manual extensions (scaffolded models, source generators)
- Very large classes that genuinely have distinct logical regions (though this can be a God Class smell)

**When NOT to use:**
- As a substitute for proper decomposition — if you need partials to manage complexity, your class has too many responsibilities
- Core business logic classes — makes code navigation confusing

**Common mistake:** Using partial classes to avoid splitting a God Class into proper services. Partial is a code-organization tool, not a design tool.

**Interview framing:** *"Partial classes exist primarily for tooling scenarios — auto-generated EF scaffolding, source generators, Blazor's code-behind pattern. In handwritten business logic, I treat partial class usage as a design smell."*

---

### 2.6 Record Class

Introduced in C# 9. A reference type with **value-based equality**, **immutability by default**, and built-in `with` expressions.

```csharp
// Immutable read model / DTO
public record CustomerSummary(Guid Id, string Name, string Email, decimal PointBalance);

// With expression — creates a new instance with modified fields
var updated = original with { PointBalance = original.PointBalance + 100 };
```

```csharp
// Mutable record (positional or property-based)
public record OrderRequest
{
    public required Guid CustomerId { get; init; }
    public required List<OrderItem> Items { get; init; }
    public string? PromoCode { get; init; }
}
```

**When to use:**
- Command and query objects (CQRS commands/queries)
- API request/response DTOs
- Domain value objects (Money, Address, DateRange)
- Read models returned from query handlers

**When NOT to use:**
- Entities with identity (an `Order` is not equal to another `Order` with the same data — it has identity)
- Mutable stateful objects
- Classes that need to participate in inheritance hierarchies

**Record vs Class tradeoff:**

| Aspect | `class` | `record` |
|--------|---------|---------|
| Equality | Reference | Value (all properties) |
| Mutability | Mutable by default | Immutable by default (`init`) |
| Inheritance | Yes | Yes (but limited) |
| Clone support | Manual | `with` expression |
| Use case | Entities, services | DTOs, value objects, commands |

**Common mistake:** Using `record` for domain entities because "it's cleaner." A `Customer` record with value equality means two customers with the same properties are considered equal — that's wrong. Customers have identity.

**Interview framing:** *"Records model value semantics. Entities have identity — two users with the same name are different people. DTOs and value objects have value semantics — two `Money(100, USD)` objects are equivalent. I use `record` for everything that models a value, not an identity."*

---

### 2.7 Nested Class

A class defined inside another class.

```csharp
public class OrderService
{
    // Private nested class — only OrderService knows about this
    private class ValidationResult
    {
        public bool IsValid { get; init; }
        public string[] Errors { get; init; } = Array.Empty<string>();

        public static ValidationResult Success() => new() { IsValid = true };
        public static ValidationResult Failure(params string[] errors)
            => new() { IsValid = false, Errors = errors };
    }

    public async Task<OrderResult> PlaceOrderAsync(OrderRequest request)
    {
        var validation = Validate(request);
        if (!validation.IsValid)
            return OrderResult.Failed(validation.Errors);
        // ...
    }

    private ValidationResult Validate(OrderRequest request) { /* ... */ }
}
```

**When to use:**
- Implementation details that belong exclusively to the outer class
- Builder pattern inner class
- `EventArgs` subclasses specific to their class

**When NOT to use:**
- Shared types that multiple classes need to understand
- Domain model types (they should be in their own files)
- Deep nesting (more than one level is almost always a smell)

---

### 2.8 Generic Class

A class parameterized by one or more type arguments, resolved at compile time.

```csharp
public class Repository<TEntity> : IRepository<TEntity>
    where TEntity : class, IEntity
{
    protected readonly AppDbContext _db;

    public Repository(AppDbContext db) => _db = db;

    public Task<TEntity?> GetByIdAsync(Guid id)
        => _db.Set<TEntity>().FindAsync(id).AsTask();

    public void Add(TEntity entity) => _db.Add(entity);
}
```

**When to use:**
- Repository pattern
- Result wrappers (`Result<T>`, `PagedList<T>`, `ApiResponse<T>`)
- Pipelines and handler chains (MediatR's `IRequestHandler<TRequest, TResponse>`)
- Caches and registries keyed by type

**When NOT to use:**
- When the type argument doesn't actually generalize behavior — you just end up with an empty generic
- Overusing generics makes code hard to understand and reason about

**Constraint power:**

```csharp
where TEntity : class           // must be reference type
where TEntity : IEntity         // must implement interface
where TEntity : new()           // must have parameterless constructor
where TEntity : BaseEntity, IIdentifiable  // multiple constraints
```

**Interview framing:** *"Generics are a compile-time abstraction — zero runtime cost, unlike reflection-based approaches. I use them for structural patterns (repository, pipeline, result wrapper) where the logic is identical but the type it operates on changes."*

---

### 2.9 Internal Class

Access is restricted to the declaring assembly. **The default accessibility for top-level types in C#.**

```csharp
// Infrastructure/Repositories/CustomerRepository.cs
// This is an internal implementation — callers use ICustomerRepository
internal sealed class CustomerRepository : ICustomerRepository
{
    private readonly AppDbContext _db;

    public CustomerRepository(AppDbContext db) => _db = db;

    public Task<Customer?> FindByIdAsync(Guid id)
        => _db.Customers.FindAsync(id).AsTask();
}
```

**When to use:**
- Infrastructure implementations (repos, external clients, adapters) — registered via DI, never newed directly
- Concrete classes whose interface is the public contract
- All implementation classes within a library/package

**Why it matters:** `internal` is the **assembly boundary**. A well-designed library or microservice should expose only the interfaces and models it intends to make public. Marking implementations `internal` means library consumers can't create or extend them accidentally.

**Common mistake:** Making all classes `public` because "it might be needed." This leaks implementation details and creates hidden coupling between components.

---

### 2.10 File-Scoped Types (C# 11+)

A new concept in C# 11: a type visible **only within the declaring file**, using the `file` modifier.

```csharp
// CustomerQueryHandler.cs

file sealed class QueryValidator  // visible ONLY in this .cs file
{
    public bool IsValid(GetCustomerQuery query) => query.CustomerId != Guid.Empty;
}

public class CustomerQueryHandler : IRequestHandler<GetCustomerQuery, CustomerDto>
{
    private static readonly QueryValidator _validator = new();

    public Task<CustomerDto> Handle(GetCustomerQuery request, CancellationToken ct)
    {
        if (!_validator.IsValid(request)) throw new ValidationException("Invalid query");
        // ...
    }
}
```

**When to use:**
- Source generators (primary use case — generated types that must not conflict)
- Private helper types that shouldn't even be `internal`
- Keeping tiny companions next to their single consumer

**When NOT to use:**
- Shared logic (it genuinely can't be shared)

---

### 2.11 Top-Level Statements vs Program Class

Since .NET 6, console apps and Web API use top-level statements:

```csharp
// Program.cs — top-level statements (C# 9+)
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();
builder.Services.AddDbContext<AppDbContext>(/* ... */);

var app = builder.Build();
app.UseHttpsRedirection();
app.MapControllers();
app.Run();
```

Behind the scenes, the compiler wraps this in a synthetic `Program` class with a `<Main>$` method. Practically:

- You can still use `args` (it's available)
- You can define methods below the top-level statements in `Program.cs`
- For test projects that need to reference types in `Program.cs`, use `partial class Program {}` at the bottom of `Program.cs`

```csharp
// Make Program accessible to integration test projects
public partial class Program { }
```

**Design implication:** Keep `Program.cs` as pure wiring — no business logic. Extract service registration extension methods into `ServiceCollectionExtensions.cs` classes per concern:

```csharp
// Infrastructure/Extensions/InfrastructureServiceExtensions.cs
public static class InfrastructureServiceExtensions
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services, IConfiguration config)
    {
        services.AddDbContext<AppDbContext>(opts =>
            opts.UseNpgsql(config.GetConnectionString("Default")));

        services.AddScoped<ICustomerRepository, CustomerRepository>();
        services.AddScoped<IOrderRepository, OrderRepository>();
        return services;
    }
}
```

This keeps `Program.cs` clean and organizes service registration by architectural layer.

---

**→ Continue to [Part 2: Access Modifiers & Polymorphism Keywords](./Part-2-Modifiers-and-Polymorphism.md)**
