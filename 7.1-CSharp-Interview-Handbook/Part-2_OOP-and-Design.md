# Part 2 — OOP & Design

> **Rapid Fire C# Interview Handbook — Senior Backend Engineer (6 YOE)**

---

## Question 20: Abstraction vs Encapsulation vs Polymorphism

### 🔹 What

**Abstraction** — Hiding complexity behind a simple interface. You expose *what* something does, not *how*. When you call `_emailService.SendAsync(to, body)`, you don't care if it uses SMTP, SendGrid, or a pigeon. The implementation is abstracted away behind an `IEmailService` interface.

**Encapsulation** — Hiding internal state and requiring interaction through controlled access points. A `BankAccount` class exposes `Deposit()` and `Withdraw()` methods but keeps `_balance` private. You can't directly set `_balance = 1000000` — you must go through the rules (overdraft check, audit logging, etc.).

**Polymorphism** — One interface, many implementations. A method that accepts `INotificationSender` can work with `EmailSender`, `SmsSender`, `PushNotificationSender` without knowing the concrete type. The correct behavior is selected at runtime based on the actual type.

### 🔹 Why
- **Abstraction** reduces cognitive load. A team of 10 engineers can work on different parts of a system because each part exposes a clear contract.
- **Encapsulation** prevents bugs. If `_balance` were public, any code could set it, bypassing validation, audit trails, and business rules.
- **Polymorphism** enables extensibility. Adding a new notification channel means creating a new class — zero changes to existing code (Open/Closed Principle).

### 🔹 When
These aren't features you "turn on." They're design principles baked into every decision:
- **Abstraction**: Define interfaces for services, repositories, external integrations.
- **Encapsulation**: Use `private`/`protected` access modifiers. Expose behavior, not data.
- **Polymorphism**: Use when you have varying behavior for the same operation (payment processors, notification channels, serialization formats).

### 🔹 How
- Abstraction is achieved through `interface`, `abstract class`, and access modifiers.
- Encapsulation is achieved through `private` fields + public methods/properties.
- Polymorphism in C# comes in two flavors:
  - **Compile-time (static)**: Method overloading, generics, operator overloading.
  - **Runtime (dynamic)**: Virtual methods, interface dispatch, `override`.

At the CLR level, runtime polymorphism uses the **virtual method table (vtable)**. Each type has a method table, and when you call a virtual method, the CLR looks up the actual implementation in the vtable of the runtime type, not the declared type.

### 🔹 Example

```csharp
// All three principles in a real-world payment processing system

// ABSTRACTION — what, not how
public interface IPaymentProcessor
{
    Task<PaymentResult> ProcessAsync(PaymentRequest request);
}

// ENCAPSULATION — internal state is protected
public class StripePaymentProcessor : IPaymentProcessor
{
    private readonly string _apiKey;        // Private — can't be accessed externally
    private readonly HttpClient _client;     // Private — managed internally
    private int _retryCount;                 // Private — internal retry state

    public StripePaymentProcessor(string apiKey, HttpClient client)
    {
        _apiKey = apiKey ?? throw new ArgumentNullException(nameof(apiKey));
        _client = client;
    }

    // Public method — the only way to interact
    public async Task<PaymentResult> ProcessAsync(PaymentRequest request)
    {
        ValidateRequest(request);  // Private validation logic
        return await ExecuteWithRetry(request);  // Private retry logic
    }

    private void ValidateRequest(PaymentRequest request) { /* ... */ }
    private async Task<PaymentResult> ExecuteWithRetry(PaymentRequest request) { /* ... */ }
}

// POLYMORPHISM — same interface, different behavior
public class PayPalPaymentProcessor : IPaymentProcessor { /* ... */ }
public class CryptoPaymentProcessor : IPaymentProcessor { /* ... */ }

// The controller doesn't know or care which processor it gets
[HttpPost("pay")]
public async Task<IActionResult> Pay(
    [FromBody] PaymentRequest request,
    [FromServices] IPaymentProcessor processor)  // Injected — could be any implementation
{
    var result = await processor.ProcessAsync(request);
    return result.Success ? Ok(result) : BadRequest(result);
}
```

### 🔹 Common Interview Traps

1. **"Abstraction is using abstract classes"** — No. Abstraction is a concept. Abstract classes are ONE mechanism. Interfaces, methods, and even well-named functions are abstraction.
2. **"Encapsulation means using private"** — Partly. Encapsulation is about hiding internal state AND providing controlled access. A class with all private fields but no useful methods is just hidden, not encapsulated.
3. **"What's the difference between abstraction and encapsulation?"** — Abstraction is about hiding complexity (WHAT vs HOW). Encapsulation is about hiding state (protecting internal data). They overlap but aren't the same.
4. **"Is method overloading polymorphism?"** — Yes, compile-time (static) polymorphism. But interviewers usually mean runtime polymorphism when they ask about it.

---

## Question 21: Method Overloading vs Overriding

### 🔹 What

**Overloading** — Same method name, different parameter lists (different types, count, or order). Resolved at **compile time** based on the arguments you pass. All overloads can exist in the same class.

**Overriding** — A derived class provides a new implementation for a method defined in the base class. The method must be `virtual`, `abstract`, or `override` in the base. Resolved at **runtime** based on the actual object type.

### 🔹 Why
- **Overloading** provides convenience — one method name for similar operations with different inputs: `Log(string message)`, `Log(string message, Exception ex)`, `Log(LogLevel level, string message)`.
- **Overriding** enables polymorphism — derived classes customize behavior while maintaining a uniform interface.

### 🔹 When
**Overload when:** You're providing multiple ways to call the same logical operation with different parameter combinations.

**Override when:** You're specializing behavior in a derived class.

### 🔹 How
**Overloading** — The compiler picks the best-matching overload based on argument types using a process called **overload resolution**. If ambiguous, it's a compile error.

**Overriding** — The CLR uses the vtable (virtual method dispatch). When you call `animal.Speak()` on a variable typed as `Animal`, the CLR looks at the actual runtime type's vtable to find the correct `Speak` implementation.

### 🔹 Example

```csharp
// OVERLOADING — multiple ways to log
public class Logger
{
    public void Log(string message) => Log(LogLevel.Info, message, null);

    public void Log(string message, Exception ex) => Log(LogLevel.Error, message, ex);

    public void Log(LogLevel level, string message, Exception? ex = null)
    {
        var entry = new LogEntry { Level = level, Message = message, Exception = ex };
        _sink.Write(entry);
    }
}

// OVERRIDING — different notification behavior
public abstract class NotificationSender
{
    public virtual async Task SendAsync(string recipient, string message)
    {
        await ValidateRecipient(recipient);
        await DeliverAsync(recipient, message);
        await LogDeliveryAsync(recipient);
    }

    protected abstract Task DeliverAsync(string recipient, string message);
}

public class EmailSender : NotificationSender
{
    protected override async Task DeliverAsync(string recipient, string message)
    {
        await _smtpClient.SendMailAsync(new MailMessage("noreply@app.com", recipient, "Notification", message));
    }
}

public class SmsSender : NotificationSender
{
    protected override async Task DeliverAsync(string recipient, string message)
    {
        await _twilioClient.SendSmsAsync(recipient, message);
    }
}
```

### 🔹 Common Interview Traps

1. **"Can you overload by return type only?"** — No. Return type is not part of the method signature for overload resolution. Two methods differing only in return type cause a compile error.
2. **"Can you override a static method?"** — No. Static methods aren't virtual. They belong to the type, not the instance.
3. **"Can you override without `virtual`?"** — No. The base method MUST be `virtual`, `abstract`, or `override`. Otherwise, use `new` (which hides, not overrides).
4. **`params` trap in overloading** — `void Foo(params int[] args)` and `void Foo(int a, int b)` — `Foo(1, 2)` calls the second overload (more specific match), not the `params` version.
5. **"Overloading with optional parameters"** — `void Foo(int a, int b = 0)` and `void Foo(int a)` — `Foo(5)` is ambiguous. The compiler picks the more specific overload (the one without default).

---

## Question 22: `virtual` vs `override` vs `new`

### 🔹 What

- **`virtual`** — Marks a method in a base class as overridable. It has a default implementation that derived classes CAN (but don't have to) replace.
- **`override`** — In a derived class, replaces the base class's virtual method. Runtime dispatch ensures the overridden version is called, regardless of the variable's declared type.
- **`new`** — In a derived class, HIDES the base class's method (instead of overriding). The method called depends on the **declared type** of the variable, not the runtime type. This breaks polymorphism.

### 🔹 Why
`virtual` + `override` is the mechanism for **runtime polymorphism** — the cornerstone of the Strategy pattern, Template Method pattern, and most OOP design.

`new` exists as a safety valve for when a base class adds a method that coincidentally has the same name as your derived class method. It's a versioning escape hatch, not a design tool.

### 🔹 When
**Use `virtual` + `override`** — When you want polymorphic behavior. Always.

**Use `new`** — Almost never intentionally. If you're using `new`, you're probably making a design mistake. The one legitimate use is when you can't modify the base class and it adds a conflicting method name.

### 🔹 How

```csharp
Base b = new Derived();
b.Method(); // virtual+override → calls Derived.Method() (runtime dispatch)
b.Method(); // new → calls Base.Method() (compile-time dispatch based on declared type)
```

Under the hood:
- `virtual` + `override`: The CLR checks the object's method table (vtable) and calls the most-derived implementation. This is a pointer lookup — extremely fast.
- `new`: The compiler directly binds to the method based on the declared type. No vtable lookup.

### 🔹 Example

```csharp
public class BaseRepository
{
    public virtual async Task<IEnumerable<T>> GetAllAsync<T>()
    {
        return await _dbContext.Set<T>().ToListAsync();
    }
}

public class CachedRepository : BaseRepository
{
    // OVERRIDE — polymorphically replaces GetAllAsync
    public override async Task<IEnumerable<T>> GetAllAsync<T>()
    {
        var cached = await _cache.GetAsync<IEnumerable<T>>(typeof(T).Name);
        if (cached != null) return cached;

        var data = await base.GetAllAsync<T>();
        await _cache.SetAsync(typeof(T).Name, data, TimeSpan.FromMinutes(5));
        return data;
    }
}

// Demonstrates the new keyword pitfall
public class ShadowingRepository : BaseRepository
{
    // NEW — HIDES base method. Breaks polymorphism!
    public new async Task<IEnumerable<T>> GetAllAsync<T>()
    {
        // This is only called when variable is typed as ShadowingRepository
        return await _dbContext.Set<T>().AsNoTracking().ToListAsync();
    }
}

// The danger:
BaseRepository repo = new ShadowingRepository();
await repo.GetAllAsync<User>(); // Calls BASE method, not ShadowingRepository's!
// The 'new' version is invisible through a base-typed reference
```

### 🔹 Common Interview Traps

1. **"What happens without `virtual` or `new`?"** — The compiler warns that you're hiding the base method and suggests adding `new`. Without `new`, it behaves like `new` but with a warning.
2. **"Can you override a `new` method?"** — No. `new` breaks the virtual chain. A further derived class cannot `override` a `new` method — it can only `new` it again.
3. **"Is `new` ever useful?"** — Rarely. Microsoft added it for binary compatibility — when a base class in a framework adds a method with the same name as one in your derived class, your code still compiles.
4. **"Performance difference?"** — `virtual` methods have a tiny overhead (vtable lookup — typically one pointer dereference). In practice, the JIT can de-virtualize calls when it knows the concrete type.
5. **`sealed override`** — You can seal an override to prevent further overriding: `public sealed override void Method()`. This also allows the JIT to de-virtualize, improving performance.

---

## Question 23: `sealed` Keyword

### 🔹 What
`sealed` prevents further inheritance or overriding:
- **On a class**: The class cannot be inherited. No derived classes allowed.
- **On a method**: An overridden method cannot be further overridden in more-derived classes.

### 🔹 Why
1. **Performance** — The JIT can de-virtualize method calls on sealed classes/methods, turning a vtable lookup into a direct call. This is measurably faster in hot paths.
2. **Security/Correctness** — Prevents unexpected subclassing that could break invariants. If `AuthenticationService` is sealed, no one can subclass it and bypass your security checks.
3. **API design** — Communicates intent: "This class is complete. Don't extend it."

### 🔹 When
**Seal classes when:**
- The class is a leaf in the hierarchy with no intent for extension (most service classes, handlers, validators).
- Performance matters (sealed enables devirtualization).
- You want to prevent unintended inheritance in a library/NuGet package.

**Seal methods when:**
- You want to stop the override chain at a specific level.

**Don't seal when:**
- The class is specifically designed for extension (base classes, template method patterns).
- You're building a framework where consumers need to extend your classes.

### 🔹 How
The JIT detects sealed types and can emit direct `call` IL instead of `callvirt`. This eliminates the vtable lookup. Modern .NET's tiered compilation and PGO (Profile-Guided Optimization) can often de-virtualize even non-sealed types, but sealing guarantees it.

### 🔹 Example

```csharp
// Sealed service — performance + design intent
public sealed class OrderValidationService
{
    private readonly IReadOnlyList<IOrderValidator> _validators;

    public OrderValidationService(IEnumerable<IOrderValidator> validators)
    {
        _validators = validators.ToList();
    }

    public async Task<ValidationResult> ValidateAsync(Order order)
    {
        var errors = new List<string>();
        foreach (var validator in _validators)
        {
            var result = await validator.ValidateAsync(order);
            errors.AddRange(result.Errors);
        }
        return new ValidationResult(errors);
    }
}

// Sealed override — stops the chain
public class AuditableRepository : BaseRepository
{
    public sealed override async Task SaveAsync<T>(T entity)
    {
        entity.ModifiedAt = DateTime.UtcNow;
        entity.ModifiedBy = _currentUser.Id;
        await base.SaveAsync(entity);
    }
    // No further derived class can override SaveAsync
}
```

### 🔹 Common Interview Traps

1. **"Why are strings sealed?"** — Security and immutability. If you could subclass `string`, you could create mutable strings that break every API that assumes immutability.
2. **"Does sealed affect interfaces?"** — No. You can't seal an interface implementation to prevent other classes from implementing the same interface.
3. **"Performance impact?"** — In microbenchmarks, sealed classes can show 10-30% improvement for virtual method calls. In real apps, PGO often achieves similar results.
4. **"`sealed` on a non-virtual method?"** — You can only seal an `override`. You can't seal a method that isn't virtual in the first place.
5. **Testability concern** — Sealed classes can't be mocked with class-based mocking frameworks (like Moq). Always depend on interfaces, not sealed concrete classes.

---

## Question 24: `abstract class` vs `interface`

### 🔹 What

| Feature | Abstract Class | Interface |
|---------|---------------|-----------|
| Multiple inheritance | No (single inheritance) | Yes (implement many) |
| Fields | Can have fields | No fields (until C# 8 static fields) |
| Constructors | Yes | No |
| Access modifiers on members | Any (`private`, `protected`, etc.) | `public` by default (C# 8+ allows others) |
| Default implementation | Yes (abstract + non-abstract members) | Yes (C# 8+ Default Interface Methods) |
| State | Can hold instance state | Cannot hold instance state |

**Abstract class** = "IS-A" relationship with shared state and behavior. Use when you have a base concept with common implementation.

**Interface** = "CAN-DO" contract. Use when you want to define capabilities that multiple unrelated types can fulfill.

### 🔹 Why
- **Abstract class** is for when derived types share implementation, not just a contract. `HttpHandler` base class with common request parsing, error handling, and logging.
- **Interface** is for defining contracts that enable DI, testing, and polymorphism across unrelated type hierarchies. `IEmailSender` can be implemented by `SmtpSender`, `SendGridSender`, `MockSender`.

### 🔹 When
**Use abstract class when:**
- You need shared state (fields) across derived types.
- You want to provide a partial implementation (Template Method pattern).
- You need constructor logic that all derived types share.
- You want `protected` members accessible only to derived types.

**Use interface when:**
- You need multiple inheritance of contracts.
- You want to enable DI and unit testing (mock interfaces).
- The contract spans unrelated type hierarchies.
- You're defining a plugin / extension point.

**In modern .NET**: Prefer interfaces for service contracts (DI), abstract classes for framework building. Most backend services should program to interfaces.

### 🔹 How
- Abstract class methods use the same vtable mechanism as virtual methods.
- Interface dispatch uses a different mechanism: the CLR maintains an **interface map** for each type. When calling through an interface, the CLR looks up the interface map to find the implementing method. This is slightly slower than direct vtable dispatch but still fast (one extra indirection).

### 🔹 Example

```csharp
// ABSTRACT CLASS — shared behavior + state
public abstract class BackgroundJobBase
{
    private readonly ILogger _logger;
    private int _executionCount;

    protected BackgroundJobBase(ILogger logger) => _logger = logger;

    public async Task ExecuteAsync(CancellationToken ct)
    {
        _executionCount++;
        _logger.LogInformation("Job {Name} starting (run #{Count})", GetType().Name, _executionCount);

        try { await RunAsync(ct); }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Job {Name} failed", GetType().Name);
            await OnFailureAsync(ex);
        }
    }

    protected abstract Task RunAsync(CancellationToken ct);
    protected virtual Task OnFailureAsync(Exception ex) => Task.CompletedTask;
}

// INTERFACE — DI + testing contract
public interface IOrderNotifier
{
    Task NotifyOrderPlacedAsync(Order order);
    Task NotifyOrderShippedAsync(Order order, string trackingNumber);
}

public class EmailOrderNotifier : IOrderNotifier { /* SMTP implementation */ }
public class SlackOrderNotifier : IOrderNotifier { /* Slack webhook implementation */ }
public class CompositeOrderNotifier : IOrderNotifier
{
    private readonly IEnumerable<IOrderNotifier> _notifiers;
    public CompositeOrderNotifier(IEnumerable<IOrderNotifier> notifiers) => _notifiers = notifiers;

    public async Task NotifyOrderPlacedAsync(Order order)
    {
        await Task.WhenAll(_notifiers.Select(n => n.NotifyOrderPlacedAsync(order)));
    }
    // ...
}
```

### 🔹 Common Interview Traps

1. **"Interfaces can't have implementations"** — Wrong since C# 8. Default interface methods (DIMs) can provide default implementations. But they can't be called through the concrete type — only through the interface reference.
2. **"Use abstract classes for code sharing"** — Consider composition over inheritance. A shared behavior can often be a separate class injected into consumers rather than a base class.
3. **"Abstract classes are obsolete in modern C#"** — No. Template Method pattern, framework base classes, and scenarios requiring shared state still benefit from abstract classes.
4. **"Can you have an abstract class without abstract methods?"** — Yes. It just can't be instantiated. Useful for future-proofing or forcing developers to derive.
5. **Performance**: Interface dispatch is slightly slower than virtual dispatch (one extra indirection). In practice, PGO and devirtualization eliminate this difference.

---

## Question 25: Default Interface Methods (DIMs)

### 🔹 What
C# 8 added the ability to provide method implementations directly in interfaces. Any class implementing the interface gets the default implementation automatically, without needing to implement it themselves.

```csharp
public interface ILogger
{
    void Log(string message);

    // Default implementation — implementing classes don't HAVE to override
    void LogWarning(string message) => Log($"[WARNING] {message}");
    void LogError(string message) => Log($"[ERROR] {message}");
}
```

### 🔹 Why
DIMs solve the **interface evolution problem**. Before C# 8, adding a method to a published interface broke all implementing classes. With DIMs, you can add new methods with default behavior, and existing implementations continue to work.

### 🔹 When
**Use DIMs for:**
- Evolving published interfaces in NuGet packages/frameworks.
- Providing convenience overloads that delegate to a core method.
- Adding new optional capabilities to existing contracts.

**Don't use DIMs for:**
- Replacing abstract classes. DIMs can't access instance state.
- Every interface method. Keep interfaces focused (ISP).
- Core behavior that every implementation SHOULD customize.

### 🔹 How
Critical behavior: DIMs are only accessible through the **interface type**, not the concrete type:

```csharp
public class ConsoleLogger : ILogger
{
    public void Log(string message) => Console.WriteLine(message);
    // LogWarning and LogError use the default implementation
}

var logger = new ConsoleLogger();
logger.LogWarning("test");  // ❌ COMPILE ERROR — LogWarning isn't on ConsoleLogger

ILogger iLogger = logger;
iLogger.LogWarning("test"); // ✅ Works — accessed through interface
```

### 🔹 Example

```csharp
// Evolving an interface without breaking existing code
public interface IPaymentGateway
{
    Task<PaymentResult> ChargeAsync(decimal amount, string currency);

    // Added later — existing implementations don't need to change
    Task<PaymentResult> ChargeAsync(decimal amount, string currency, CancellationToken ct)
        => ChargeAsync(amount, currency);

    // New capability with sensible default
    Task<bool> SupportsRefundAsync() => Task.FromResult(false);
}
```

### 🔹 Common Interview Traps

1. **"DIMs make interfaces like abstract classes"** — Similar but different. DIMs can't have state (fields). Abstract classes can.
2. **"Diamond problem"** — If a class implements two interfaces with the same default method, you get a compile error. You must provide an explicit implementation.
3. **"Can you call the default implementation from the implementing class?"** — Not directly with `base.Method()`. You must cast `this` to the interface: `((ILogger)this).LogWarning(message)`.
4. **"Are DIMs a good practice?"** — Controversial. They're great for interface evolution but can lead to "fat interfaces" that violate ISP.

---

## Question 26: Explicit Interface Implementation

### 🔹 What
Explicit interface implementation means implementing an interface method such that it's ONLY accessible through the interface type, not through the concrete class:

```csharp
public class Widget : IDisposable, IResettable
{
    // Implicit implementation — accessible through class AND interface
    public void Reset() => Console.WriteLine("Reset");

    // Explicit implementation — only accessible through IDisposable reference
    void IDisposable.Dispose() => Console.WriteLine("Disposing");
}

var w = new Widget();
w.Reset();       // ✅ Works
w.Dispose();     // ❌ Compile error
((IDisposable)w).Dispose(); // ✅ Works
```

### 🔹 Why
1. **Resolve conflicts** — When two interfaces have methods with the same signature, explicit implementation lets you provide different implementations for each.
2. **Hide rarely-used methods** — Keep the public API clean. `IDisposable.Dispose()` is infrastructure; users of `Widget` shouldn't see it directly.
3. **Prevent unintended calls** — Force consumers to go through the interface, ensuring they handle the object according to the contract.

### 🔹 When
**Use explicit implementation when:**
- Two interfaces have conflicting method signatures.
- The interface method is infrastructure, not part of the logical public API.
- You want to force callers to use the interface pattern (like `using` statement for `IDisposable`).

### 🔹 How
Explicit implementations don't have access modifiers — they're always effectively `private` to direct class access. They can only be invoked through the interface. This is enforced by the compiler.

### 🔹 Example

```csharp
// Resolving two interface conflicts
public interface IReadable { string Read(); }
public interface IWritable { string Read(); } // Same signature, different intent

public class DataNode : IReadable, IWritable
{
    string IReadable.Read() => _data;                    // Read from storage
    string IWritable.Read() => _pendingWrites.ToString(); // Read pending writes
}

// Real-world: Collection that implements both ICollection<T> and IReadOnlyCollection<T>
public class OrderCollection : ICollection<Order>, IReadOnlyCollection<Order>
{
    private readonly List<Order> _orders = new();

    public int Count => _orders.Count;

    // ICollection<T>.IsReadOnly — always false for this mutable collection
    bool ICollection<Order>.IsReadOnly => false;

    // ... other members
}
```

### 🔹 Common Interview Traps

1. **"Can explicit implementations be virtual?"** — No. They can't be `virtual`, `abstract`, or `override`. They can't have access modifiers.
2. **"Does explicit implementation break serialization?"** — Potentially. Serializers that reflect on the class (not the interface) won't see explicit members.
3. **"Is explicit implementation slower?"** — No. Same performance as implicit at runtime.
4. **"When must you use it?"** — When implementing two interfaces with the same method signature and you need different behavior for each.

---

## Question 27: SOLID Principles in C#

### 🔹 What

**S — Single Responsibility Principle (SRP)**: A class should have only one reason to change. One class, one job.

**O — Open/Closed Principle (OCP)**: Open for extension, closed for modification. Add new behavior without changing existing code.

**L — Liskov Substitution Principle (LSP)**: Derived types must be substitutable for their base types without breaking behavior.

**I — Interface Segregation Principle (ISP)**: Clients shouldn't depend on interfaces they don't use. Many small interfaces > one fat interface.

**D — Dependency Inversion Principle (DIP)**: High-level modules shouldn't depend on low-level modules. Both should depend on abstractions.

### 🔹 Why
SOLID prevents the "big ball of mud" — codebases where changing one feature breaks three others, adding a feature requires modifying 15 files, and testing requires spinning up the entire system.

### 🔹 When
Apply SOLID at design time. It's not something you "add" to existing code — it's a mindset for structuring code. In practice:
- **SRP** applies everywhere. Every new class.
- **OCP** applies when you have varying behavior (strategies, handlers, decorators).
- **LSP** applies when designing inheritance hierarchies.
- **ISP** applies when designing contracts/interfaces.
- **DIP** applies when connecting layers (controller → service → repository).

### 🔹 How + Example

```csharp
// ❌ VIOLATES SRP — one class doing validation, persistence, notification
public class OrderService
{
    public async Task CreateOrder(Order order)
    {
        if (order.Items.Count == 0) throw new Exception("Empty");  // Validation
        await _db.SaveAsync(order);                                 // Persistence
        await _smtp.SendAsync(order.CustomerEmail, "Order created"); // Notification
    }
}

// ✅ SRP — each concern in its own class
public class OrderValidator { public void Validate(Order order) { /* ... */ } }
public class OrderRepository { public Task SaveAsync(Order order) { /* ... */ } }
public class OrderNotifier { public Task NotifyCreatedAsync(Order order) { /* ... */ } }

// ✅ OCP — new payment methods without changing existing code
public interface IPaymentMethod { Task<bool> ProcessAsync(decimal amount); }
public class CreditCardPayment : IPaymentMethod { /* ... */ }
public class PayPalPayment : IPaymentMethod { /* ... */ }
// Adding CryptoPayment? Just add a new class. Zero changes to existing code.

// ✅ ISP — focused interfaces
// ❌ FAT interface
public interface IUserRepository
{
    Task<User> GetAsync(int id);
    Task SaveAsync(User user);
    Task DeleteAsync(int id);
    Task<byte[]> ExportToCsvAsync(); // Why is CSV export here?!
}

// ✅ SEGREGATED
public interface IUserReader { Task<User> GetAsync(int id); }
public interface IUserWriter { Task SaveAsync(User user); Task DeleteAsync(int id); }
public interface IUserExporter { Task<byte[]> ExportToCsvAsync(); }

// ✅ DIP — depend on abstractions, not concretions
public class OrderController
{
    private readonly IOrderService _orderService; // Interface, not concrete class
    public OrderController(IOrderService orderService) => _orderService = orderService;
}
```

### 🔹 Common Interview Traps

1. **"SRP means a class should do one thing"** — Not exactly. It means a class should have ONE REASON TO CHANGE. A facade class can coordinate multiple things but only changes when the coordination logic changes.
2. **"DIP means inject everything"** — DIP is about depending on abstractions. Not every class needs an interface — only boundaries between layers or components.
3. **"LSP is just about inheritance"** — It also applies to interface implementations. If `FastCache : ICache` silently drops writes, it violates LSP — callers expect `ICache` to persist data.
4. **"OCP means never modify code"** — Unrealistic. OCP means design for extension so MOST changes can be additions, not modifications.
5. **"ISP means one method per interface"** — No. Interfaces should be cohesive. `IUserReader` with `GetById` and `GetByEmail` is fine — both are read operations.

---

## Question 28: Dependency Injection Internals

### 🔹 What
Dependency Injection (DI) in .NET is a built-in IoC (Inversion of Control) container provided by `Microsoft.Extensions.DependencyInjection`. It manages object creation, lifetime, and dependency resolution.

Three lifetimes:
- **Transient**: New instance every time it's requested. For stateless, lightweight services.
- **Scoped**: One instance per scope (typically per HTTP request in ASP.NET Core). Perfect for `DbContext` — one per request, shared across services within that request.
- **Singleton**: One instance for the entire application lifetime. For caches, configuration, HttpClient factories.

### 🔹 Why
Without DI:
- Classes create their own dependencies (`new SmtpEmailService()`) → tight coupling → can't test, can't swap implementations.
- Lifetime management is manual and error-prone (when to dispose `DbContext`?).
- Configuration is scattered instead of centralized.

### 🔹 When
**Use Transient for:** Stateless services, validators, mappers — anything that doesn't hold state between calls.

**Use Scoped for:** `DbContext`, unit-of-work patterns, per-request caches, current user context.

**Use Singleton for:** `IConfiguration`, `HttpClient` (via `IHttpClientFactory`), in-memory caches, connection pools.

### 🔹 How
The DI container is essentially a dictionary of `Type → Factory<object>` mappings with lifetime management:

1. At startup, you register: `services.AddScoped<IOrderService, OrderService>();`
2. This creates a `ServiceDescriptor` mapping `IOrderService` → factory for `OrderService`, lifetime = Scoped.
3. When a controller constructor requests `IOrderService`, the container:
   - Checks if a Scoped instance exists for this scope → returns it.
   - If not, uses reflection (or compiled expression trees) to find `OrderService`'s constructor.
   - Recursively resolves all constructor parameters.
   - Creates the instance, caches it for the scope, and returns it.

**Captive dependency trap:** A Singleton holding a reference to a Scoped service keeps the Scoped service alive forever (memory leak, stale data). ASP.NET Core validates this by default and throws if detected.

### 🔹 Example

```csharp
// Program.cs — registration
builder.Services.AddScoped<IOrderRepository, PostgresOrderRepository>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddSingleton<IDistributedCache, RedisCache>();
builder.Services.AddTransient<IValidator<CreateOrderRequest>, OrderValidator>();

// Open generics — one registration for all generic types
builder.Services.AddScoped(typeof(IRepository<>), typeof(EfRepository<>));
// This satisfies IRepository<Order>, IRepository<Product>, IRepository<User>, etc.

// Keyed services (.NET 8+)
builder.Services.AddKeyedSingleton<IPaymentProcessor, StripeProcessor>("stripe");
builder.Services.AddKeyedSingleton<IPaymentProcessor, PayPalProcessor>("paypal");

// Usage with [FromKeyedServices]
public class CheckoutService([FromKeyedServices("stripe")] IPaymentProcessor processor) { }
```

### 🔹 Common Interview Traps

1. **"Scoped inside Singleton"** — Classic captive dependency. Singleton outlives the scope → the scoped service is never disposed → connection leaks. ASP.NET Core throws `InvalidOperationException` by default.
2. **"Is the built-in container sufficient?"** — For 95% of apps, yes. Use third-party (Autofac, Scrutor) only if you need named registrations (pre .NET 8), property injection, or assembly scanning.
3. **"Does DI use reflection?"** — Yes, for discovering constructors and parameters. But ASP.NET Core caches this information after the first resolution, so subsequent resolutions are fast.
4. **"Multiple registrations of the same interface"** — The LAST registration wins for `IService`. Use `IEnumerable<IService>` to get ALL registrations (decorator/composite pattern).
5. **"Dispose behavior"** — The container disposes `IDisposable` services it created when the scope ends. But if you register an instance directly (`services.AddSingleton(myInstance)`), the container does NOT dispose it.

---

## Question 29: Generics — Open Generics & Constraints

### 🔹 What
**Generics** let you write type-safe, reusable code without boxing or casting: `List<T>`, `Dictionary<K,V>`, `Task<T>`.

**Open generics** are unresolved generic types: `IRepository<>`. Used in DI registration to register one implementation for all possible type arguments.

**Generic constraints** restrict what types can be used as type arguments:
- `where T : class` — reference types only.
- `where T : struct` — value types only.
- `where T : new()` — must have parameterless constructor.
- `where T : IComparable<T>` — must implement an interface.
- `where T : BaseClass` — must derive from a specific class.
- `where T : notnull` — non-nullable types.
- `where T : unmanaged` — unmanaged types (primitives, structs with no reference-type fields).

### 🔹 Why
Constraints serve two purposes:
1. **Compile-time safety** — `where T : IComparable<T>` means the compiler guarantees `T` has `CompareTo`. No runtime surprises.
2. **Enable operations** — Without `where T : new()`, you can't write `var obj = new T()` inside a generic method. The compiler doesn't know if `T` has a parameterless constructor.

### 🔹 When
**Use open generics in DI** — Instead of registering `IRepository<Order>` → `EfRepository<Order>`, register `IRepository<>` → `EfRepository<>`. One line covers all entity types.

**Use constraints when** your generic code calls specific methods, creates instances, or needs to distinguish value/reference behavior.

### 🔹 How
At the CLR level, generics for reference types share one compiled method (type erasure of sorts — all references are pointers of the same size). For value types, the JIT generates specialized code for each type argument (different sizes, no boxing).

### 🔹 Example

```csharp
// Generic repository with constraints
public interface IRepository<T> where T : class, IEntity
{
    Task<T?> GetByIdAsync(Guid id);
    Task<IReadOnlyList<T>> GetAllAsync();
    Task AddAsync(T entity);
}

public class EfRepository<T> : IRepository<T> where T : class, IEntity
{
    private readonly AppDbContext _context;

    public async Task<T?> GetByIdAsync(Guid id) =>
        await _context.Set<T>().FindAsync(id);

    public async Task<IReadOnlyList<T>> GetAllAsync() =>
        await _context.Set<T>().ToListAsync();

    public async Task AddAsync(T entity)
    {
        await _context.Set<T>().AddAsync(entity);
        await _context.SaveChangesAsync();
    }
}

// DI registration — open generics
builder.Services.AddScoped(typeof(IRepository<>), typeof(EfRepository<>));
// Now IRepository<Order>, IRepository<Product> etc. are all resolved automatically

// New() constraint — factory pattern
public T CreateDefault<T>() where T : new()
{
    return new T(); // Only possible because of the new() constraint
}
```

### 🔹 Common Interview Traps

1. **"Can you have multiple constraints?"** — Yes. `where T : class, IComparable<T>, new()`. But `class` and `struct` are mutually exclusive.
2. **"Order of constraints"** — `class`/`struct`/`unmanaged` must come first, then interfaces/classes, then `new()` last.
3. **"Does `where T : new()` work with structs?"** — Structs always have a parameterless constructor, so `new()` is redundant with `struct`.
4. **"Open generics in DI — what if I need specific behavior for one type?"** — Register the specific one explicitly: the DI container prefers specific over open generic registrations.
5. **"Generic variance"** — `IEnumerable<out T>` is covariant. `IComparable<in T>` is contravariant. This is the next question.

---

## Question 30: Covariance & Contravariance

### 🔹 What
**Covariance** (`out T`) — You can use a more derived type than originally specified. `IEnumerable<Dog>` can be assigned to `IEnumerable<Animal>`. Think "output" — the generic type only comes OUT of the interface.

**Contravariance** (`in T`) — You can use a less derived type than originally specified. `Action<Animal>` can be assigned to `Action<Dog>`. Think "input" — the generic type only goes IN.

### 🔹 Why
Without variance, you'd get frustrating compile errors:
```csharp
IEnumerable<Dog> dogs = GetDogs();
IEnumerable<Animal> animals = dogs; // ❌ Without covariance, this fails
// Even though every Dog IS an Animal!
```

### 🔹 When
**You mostly consume variance** rather than define it. The BCL already defines variance on common interfaces:
- Covariant: `IEnumerable<out T>`, `IReadOnlyList<out T>`, `Task<out T>`, `Func<out TResult>`
- Contravariant: `Action<in T>`, `IComparer<in T>`, `Predicate<in T>`

**Define your own** when creating generic interfaces that are either purely producers (covariant) or purely consumers (contravariant).

### 🔹 How
- **Covariant** (`out`): `T` can only appear in return positions (output). Can't be used as method parameter.
- **Contravariant** (`in`): `T` can only appear in parameter positions (input). Can't be used as return type.

The CLR verifies these constraints. If you try to use `out T` as a parameter, the compiler rejects it.

### 🔹 Example

```csharp
// Covariance — IEventHandler<out TEvent>
public interface IEventProducer<out TEvent>
{
    TEvent Produce();  // T in return position — OK for 'out'
}

IEventProducer<OrderEvent> orderProducer = GetOrderProducer();
IEventProducer<DomainEvent> generalProducer = orderProducer; // ✅ Covariance

// Contravariance — IEventHandler<in TEvent>
public interface IEventHandler<in TEvent>
{
    Task HandleAsync(TEvent @event);  // T in parameter position — OK for 'in'
}

IEventHandler<DomainEvent> generalHandler = GetGeneralHandler();
IEventHandler<OrderEvent> orderHandler = generalHandler; // ✅ Contravariance
// A handler of DomainEvent CAN handle OrderEvent (because OrderEvent IS DomainEvent)
```

### 🔹 Common Interview Traps

1. **"Why can't `List<T>` be covariant?"** — Because `List<T>` has both input (`Add(T)`) and output (`T this[int]`) operations. Variance requires the type to be used in only one direction.
2. **"Variance only works with interfaces and delegates"** — Correct. Classes and structs cannot be variant.
3. **"Arrays are covariant in C#"** — Yes, and it's unsafe! `Animal[] animals = new Dog[5]; animals[0] = new Cat();` compiles but throws `ArrayTypeMismatchException` at runtime. This is a design mistake from C# 1.0.
4. **"Can you have both `in` and `out` on the same type parameter?"** — No. A type parameter is either covariant, contravariant, or invariant.

---

## Question 31: `IEnumerable<T>` vs `IQueryable<T>`

### 🔹 What

- **`IEnumerable<T>`** — Represents an in-memory collection that supports forward-only iteration. LINQ operators (`Where`, `Select`, etc.) execute in C# process memory using delegates (`Func<T, bool>`). Also known as **LINQ to Objects**.

- **`IQueryable<T>`** — Represents a queryable data source (usually a database). LINQ operators build an **expression tree** that is translated into SQL (or another query language) and executed on the server. Also known as **LINQ to Entities** (with EF Core).

### 🔹 Why
The distinction exists for **performance**. If you have a table with 10 million rows:
- `IEnumerable<T>`: Loads ALL 10M rows into memory, then filters in C#. Catastrophic.
- `IQueryable<T>`: Translates `Where(x => x.Status == "Active")` to `SELECT * FROM Orders WHERE Status = 'Active'`. Only matching rows are sent over the network.

### 🔹 When
**Use `IQueryable<T>` when:**
- Querying a database (EF Core, Dapper with expression-based queries).
- You want filtering, sorting, and paging to happen on the database server.
- You're building dynamic queries with composed conditions.

**Use `IEnumerable<T>` when:**
- Data is already in memory (list, array, cached data).
- You need operations that can't be translated to SQL (complex C# logic, regex, custom methods).

**WARNING:** Calling `.AsEnumerable()` or `.ToList()` on an `IQueryable` materializes the query — everything from that point runs in memory.

### 🔹 How
`IQueryable<T>` stores queries as **expression trees** (`Expression<Func<T, bool>>`), not compiled delegates. The query provider (EF Core's `SqlServerQueryProvider`) visits this tree and generates SQL.

`IEnumerable<T>` uses compiled delegates (`Func<T, bool>`). There's no expression tree — it's just C# code running against objects.

### 🔹 Example

```csharp
// IQueryable — runs as SQL on the database
public async Task<List<OrderDto>> GetActiveOrdersAsync(string region, int page, int pageSize)
{
    return await _dbContext.Orders
        .Where(o => o.Status == OrderStatus.Active)   // Translated to SQL WHERE
        .Where(o => o.Region == region)               // Translated to SQL AND
        .OrderByDescending(o => o.CreatedAt)          // Translated to SQL ORDER BY
        .Skip((page - 1) * pageSize)                  // Translated to SQL OFFSET
        .Take(pageSize)                               // Translated to SQL FETCH NEXT
        .Select(o => new OrderDto { Id = o.Id, Total = o.Total }) // SQL SELECT
        .ToListAsync();  // Executes the SQL query
}

// BAD: Accidentally materializing too early
public async Task<List<OrderDto>> GetActiveOrdersBad()
{
    var allOrders = await _dbContext.Orders.ToListAsync(); // 💀 Loads ALL orders into memory!
    return allOrders
        .Where(o => o.Status == OrderStatus.Active)  // Filtering 10M objects in C# :(
        .Select(o => new OrderDto { Id = o.Id, Total = o.Total })
        .ToList();
}
```

### 🔹 Common Interview Traps

1. **"What happens if you use a C# method inside IQueryable Where?"** — `_context.Orders.Where(o => MyCustomMethod(o.Name))` — EF can't translate `MyCustomMethod` to SQL → throws at runtime. Either rewrite as a translatable expression or materialize first.
2. **"IQueryable extends IEnumerable"** — True. `IQueryable<T> : IEnumerable<T>`. That's why you can accidentally switch to in-memory evaluation when passing `IQueryable` to a method expecting `IEnumerable`.
3. **"Is deferred execution the same as IQueryable?"** — No. Both `IEnumerable` and `IQueryable` support deferred execution. The difference is where execution happens (memory vs database).
4. **"ToList() on IQueryable"** — Sends the query to the database and materializes all results into memory. After `ToList()`, everything is in-memory (`IEnumerable`).
5. **Return type in repository** — Return `IQueryable<T>` if you want callers to compose additional filters. Return `IEnumerable<T>` or `List<T>` if the query is fully formed.
