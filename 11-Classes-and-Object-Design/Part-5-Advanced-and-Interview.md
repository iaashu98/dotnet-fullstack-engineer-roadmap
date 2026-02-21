# Part 5 — Advanced Topics, Interview Rapid-Fire & Summary

**Playbook:** Mastering Classes & Object Design in .NET Core  
**Series:** [Part 4](./Part-4-Decision-Framework-and-AntiPatterns.md) → **Part 5 (Final)**

---

## Section 9 — Advanced Topics

---

### 9.1 `init`-Only Setters

Introduced in C# 9. Allows a property to be set during **object initialization only** — not after the object is fully constructed.

```csharp
public class OrderRequest
{
    public Guid CustomerId { get; init; }
    public List<LineItem> Items { get; init; } = new();
    public string? PromoCode { get; init; }
}

var request = new OrderRequest
{
    CustomerId = Guid.NewGuid(),
    PromoCode = "SUMMER10"
};

// This is now a compile error:
// request.CustomerId = Guid.NewGuid(); // ERROR: init-only
```

**When to use:**
- API request DTOs — set during deserialization, never mutated after
- Command objects in CQRS
- Configuration binding classes

**Why not just use `readonly` fields?** Properties with `init` work with object initializer syntax and serializers (like `System.Text.Json`) natively. `readonly` fields don't.

---

### 9.2 `readonly` Fields

A field marked `readonly` can only be assigned in the constructor or at field declaration. Afterward, it is immutable.

```csharp
public class OrderService
{
    // Immutable after construction — always use readonly for injected deps
    private readonly IOrderRepository _repo;
    private readonly ILogger<OrderService> _logger;
    private readonly decimal _taxRate = 0.18m;

    public OrderService(IOrderRepository repo, ILogger<OrderService> logger)
    {
        _repo = repo;
        _logger = logger;
    }
}
```

**Rule:** Every injected dependency should be `private readonly`. This communicates intent ("this never changes") and prevents accidental reassignment.

**`readonly` on structs:** When you mark a `struct` field as `readonly`, the entire struct must honor the constraint. This leads to defensive copies in some scenarios — be aware of this in performance-critical code.

---

### 9.3 The `required` Keyword (C# 11+)

Marks a property as mandatory during object initialization. If not set, the compiler emits an error.

```csharp
public class CreateCustomerCommand
{
    public required string Email { get; init; }
    public required string Name { get; init; }
    public string? PhoneNumber { get; init; } // optional
}

// Correct
var cmd = new CreateCustomerCommand { Email = "a@b.com", Name = "Alice" };

// Compiler error — required properties not set
var cmd = new CreateCustomerCommand { Email = "a@b.com" }; // ERROR: Name required
```

**When to use:** Command objects, configuration objects, any DTO where missing fields should be a compile-time error rather than a null-check runtime error.

**`required` vs constructor parameters:**
- Constructor params: enforced at ALL construction sites, even in tests
- `required` props: enforced at object init sites, compatible with serializers

For commands and DTOs: `required init` is the modern pattern.  
For domain entities with invariants: constructor enforcement is safer.

---

### 9.4 `record` vs `class` — The Full Tradeoff

| Dimension | `class` | `record` |
|-----------|---------|---------|
| Equality | Reference equality | Value equality (all properties) |
| Mutability | Mutable by default | `init` properties → immutable by default |
| Clone/copy | Manual | `with` expression |
| `ToString()` | Type name only | Pretty-prints all properties |
| Pattern matching | Standard | Positional deconstruction supported |
| Inheritance | Full | Limited (records can't inherit classes/vice versa) |
| EF Core mapping | Full support | Partial (extra config needed) |
| Use case | Entities, services | DTOs, commands, value objects, events |

**Critical warning:** Using `record` for EF Core entities can work but needs careful configuration — EF Core's change tracking works on reference equality by default, not value equality. Records can confuse the change tracker.

---

### 9.5 Immutability Strategies in .NET

**Three levels of immutability:**

1. **Shallow immutability — `init` properties + `readonly` fields**
   ```csharp
   public record PaymentIntent(Guid Id, decimal Amount, string Currency);
   ```
   The record itself can't be mutated, but if a property is a `List<T>`, its contents can be.

2. **Deep immutability — immutable collections**
   ```csharp
   using System.Collections.Immutable;

   public record Order(Guid Id, ImmutableList<OrderItem> Items);
   ```
   `ImmutableList<T>` — any modification returns a new instance, original unchanged.

3. **Enforced immutability via behavior — domain entity approach**
   ```csharp
   public sealed class LoyaltyAccount
   {
       private readonly List<PointTransaction> _transactions = new();
       public IReadOnlyList<PointTransaction> Transactions => _transactions.AsReadOnly();

       public void AwardPoints(decimal amount, string reason) { /* mutations are controlled */ }
   }
   ```

**Which to use when:**
- Event payloads → record (deep immutability)
- Domain value objects → record
- Domain entities → class with controlled mutation (behavior methods)
- Shared read models across threads → `ImmutableDictionary<>`, `ImmutableList<>`

---

### 9.6 SOLID Principle Mapping

| Principle | C# Expression |
|-----------|--------------|
| **S** — Single Responsibility | One class, one reason to change. Split God Classes. `sealed` concrete service classes. |
| **O** — Open/Closed | Extend behavior via new implementations (new `IPaymentGateway` impl), not by modifying existing code. |
| **L** — Liskov Substitution | Every `override` must satisfy the base contract. Never strengthen preconditions or weaken postconditions. |
| **I** — Interface Segregation | Small, focused interfaces. `IOrderReader` ≠ `IOrderWriter`. Callers depend only on what they use. |
| **D** — Dependency Inversion | High-level modules depend on abstractions (interfaces). `internal sealed` concrete classes registered via DI. |

**SOLID in a concrete class design:**

```csharp
// S: one class, one responsibility
public sealed class PointsCalculationService : IPointsCalculationService
{
    // O: open to new rate strategies, closed for modification
    private readonly IEnumerable<ILoyaltyRateStrategy> _strategies;

    // D: depends on abstraction, not Stripe or any concrete
    private readonly ILoyaltyRepository _repo;

    public async Task<decimal> CalculateAsync(OrderSummary order, CancellationToken ct)
    {
        // L: any ILoyaltyRateStrategy substitution must work correctly
        var strategy = _strategies.First(s => s.Applies(order));
        return await strategy.CalculateAsync(order, ct);
    }
}

// I: segregated interfaces — callers take only what they need
public interface IPointsCalculationService { Task<decimal> CalculateAsync(OrderSummary, CancellationToken); }
public interface IPointsRedemptionService { Task<bool> RedeemAsync(Guid customerId, decimal points, CancellationToken); }
```

---

### 9.7 Testability Considerations

Class design decisions directly affect how easily you can test units:

| Design Choice | Testability Impact |
|--------------|-------------------|
| Constructor injection | ✅ Easy to mock dependencies |
| `internal sealed` implementations | ✅ Use `InternalsVisibleTo` for tests |
| `static` dependencies | ❌ Cannot mock without wrapper |
| `new` inside methods | ❌ Tight coupling, untestable |
| `virtual` methods | ✅ Can override in test doubles |
| `record` DTOs | ✅ Simple to construct in tests |
| `required` properties | ✅ Compiler enforces test data completeness |

**Pattern — test double without Moq:**

```csharp
// For simple cases, a handcrafted fake is often cleaner than a mock
internal sealed class FakeOrderRepository : IOrderRepository
{
    private readonly List<Order> _store = new();

    public Task<Order?> GetByIdAsync(Guid id, CancellationToken ct)
        => Task.FromResult(_store.FirstOrDefault(o => o.Id == id));

    public void Add(Order order) => _store.Add(order);

    public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
}
```

---

### 9.8 DI Container Interaction Patterns

| Pattern | Implementation | Note |
|---------|----------------|------|
| Constructor injection | `public MyService(IDep dep)` | Standard, preferred |
| Property injection | Avoid unless framework-required | Hides dependencies |
| Method injection | `void Handle(T cmd, IDep dep)` | For optional/contextual deps |
| Factory pattern | `IServiceProvider`, `Func<T>` | For runtime-determined types |
| Named implementations | `Keyed services` (.NET 8+) | Multiple implementations of same interface |

**Keyed services (.NET 8+):**
```csharp
// Register
builder.Services.AddKeyedScoped<IPaymentGateway, StripeGateway>("stripe");
builder.Services.AddKeyedScoped<IPaymentGateway, PayPalGateway>("paypal");

// Resolve
public class PaymentRouter([FromKeyedServices("stripe")] IPaymentGateway stripe,
                           [FromKeyedServices("paypal")] IPaymentGateway paypal) { }
```

---

### 9.9 Reflection Impact on Class Design

Reflection is used by:
- JSON serializers (`System.Text.Json`, `Newtonsoft.Json`)
- EF Core (entity discovery, query translation)
- ASP.NET Core model binding
- DI containers (constructor scanning)
- MediatR (handler discovery)

**Reflection-unfriendly patterns:**
- `private` constructors without a factory — some serializers can't create the object
- Complex initialization logic in constructors — serializers bypass them
- `internal` records used as API models — serializers may not find them

**Reflection-friendly patterns for DTOs:**
```csharp
// System.Text.Json friendly: public, init setters, parameterless constructor available
public sealed class CustomerDto
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
}
```

**For domain entities not crossing the wire:** don't compromise domain design for serialization. Use dedicated DTO types for the boundary.

---

### 9.10 Performance Tradeoffs Summary

| Feature | Cost | When it matters |
|---------|------|----------------|
| Virtual method dispatch | ~1-2 CPU cycles overhead vs direct call | Only in 10M+/sec hot paths |
| Object allocation (heap) | GC pressure at scale | High-throughput pipelines; use `struct` or pooling |
| `record` `with` expression | Allocates a new object on heap | In tight loops — consider mutable approach |
| `ImmutableList<T>` | Higher allocation vs `List<T>` | Avoid in per-request hot paths; ideal for shared config |
| Static constructors | One-time cost, thread-safe | Negligible |
| Reflection (per-call) | Significant overhead | Cache `MethodInfo`/`PropertyInfo` if called repeatedly |

**Rule:** Do not optimize class design for performance without profiler data. Correctness and maintainability first. Optimize the measured bottleneck.

---

## Section 10 — Interview Rapid-Fire Section

---

### 10.1 Senior-Level Crisp Definitions

| Term | Senior Answer |
|------|--------------|
| **Class** | A compile-time blueprint that defines state and behavior; each `new` creates a heap-allocated identity |
| **Abstract class** | A partial contract + shared scaffold; cannot be instantiated; enforces a family contract |
| **Sealed class** | A final concrete type; no inheritance allowed; enables JIT devirtualization |
| **Record** | A reference type with value-based equality, immutability by default, and `with`-clone support; models values, not identities |
| **Virtual method** | Runtime-dispatched method; the actual implementation is resolved from the vtable of the live object's type |
| **Abstract method** | A declaration without implementation; any non-abstract subclass must override it |
| **`new` on method** | Method hiding — breaks polymorphism; compile-time dispatch on declared type; avoid in business code |
| **`internal`** | Assembly-scoped visibility; the correct default for implementation classes |
| **`required`** | Compile-time enforcement that a property must be set during initialization |
| **Composition** | Building behavior by holding references to injected collaborators rather than inheriting from them |

---

### 10.2 Common Tricky Interview Questions

#### Q: What's the difference between an abstract class and an interface?

| | Abstract Class | Interface |
|--|----------------|-----------|
| Implementation | Can provide | Cannot provide (though C# 8+ default methods exist) |
| State | Can have fields | Cannot have fields |
| Inheritance | Single | Multiple |
| Constructor | Can have | Cannot have |
| When to use | Shared scaffolding + family contract | Pure contract; polymorphism across unrelated types |

**Senior answer:** "I use an abstract class when I have shared implementation (lifecycle, logging, retry) to provide to a family of types. I use an interface when I need a pure contract that unrelated types can implement. In modern .NET I lean heavily on interfaces + composition, using abstract classes only for genuine Template Method scenarios."

---

#### Q: Can you override a non-virtual method?

No. You can only **hide** it with `new`. The difference: `override` is runtime-dispatched (polymorphic), `new` is compile-time-dispatched (not polymorphic). Using `new` breaks the Liskov Substitution Principle.

---

#### Q: When would you use `sealed override` vs having a sealed class?

`sealed override` lets you seal one specific method's override chain without sealing the entire class. Use it when you want to prevent further overriding of a specific behavior while still allowing the class to be subclassed for other extension points.

---

#### Q: Why are records inappropriate for domain entities?

Records use value-based equality. Two `Customer` records with the same data are considered equal. But in domain terms, two different customers with the same name are different people — they have distinct identity. Using records for entities violates the fundamental domain model invariant that entity equality is identity-based, not data-based.

---

#### Q: What's a captive dependency?

When a singleton captures a shorter-lived dependency (e.g., a scoped `DbContext`) in its constructor. The shorter-lived object gets "captured" and lives for the lifetime of the singleton — much longer than intended. Leads to stale data, thread safety issues, and EF Core errors. Fix: inject `IServiceScopeFactory` and create scopes explicitly.

---

#### Q: static vs Singleton — what's the difference?

| | Static | Singleton (DI) |
|--|--------|----------------|
| Testability | Cannot mock | Can inject via interface mock |
| Lifetime control | App forever | Controlled by DI container |
| Dependency injection | Not possible | Full DI support |
| Thread safety | Fully your problem | DI container handles creation safely |
| Use case | Pure functions, constants | Stateful shared services (caches, HTTP clients) |

---

### 10.3 Scenario Questions with Ideal Answers

#### Scenario 1:
> "Your team is designing a notification system with Email, SMS, and Push channels. How do you model it?"

**Junior answer:** "I'd create a base `Notification` class that other classes inherit from."

**Senior answer:** "I'd design `INotificationChannel` as the abstraction — each channel (`EmailChannel`, `SmsChannel`, `PushChannel`) implements it. They're registered in DI as an `IEnumerable<INotificationChannel>`. A `NotificationDispatcher` receives the collection via constructor injection and applies routing logic. No inheritance needed — each channel is final (`sealed`). The dispatcher is also sealed. This allows adding new channels without modifying existing code (Open/Closed Principle)."

---

#### Scenario 2:
> "A junior engineer on your team added `public virtual` to every method on your service classes 'just in case they need to be overridden.' What do you do?"

**Senior answer:** "I'd raise it in a code review and explain that virtual has two costs: a philosophical one (you're promising the method can be safely overridden, which is hard to guarantee without knowing all subclasses) and a runtime one (vtable dispatch overhead — small but real). Every `virtual` declaration is an extension contract that must be maintained. Since these are application services sealed to the DI container, there's no scenario where they'd be subclassed. I'd change them to `sealed` and remove all `virtual`. If we later identify an extension point, we'd make it explicit and deliberate."

---

#### Scenario 3:
> "You're reviewing code and find that `CustomerService` inherits from `BaseService` which inherits from `CoreService`. What questions do you ask?"

1. Does each level of the hierarchy genuinely _IS-A_ the one above?
2. Is there shared implementation being reused, or just shared interface?
3. Can the shared logic be extracted into injected dependencies instead?
4. How does this affect testability — do you need to construct 3 base classes for every unit test?
5. What happens when `CoreService` changes?

"In most cases I'd flatten this to a single sealed class with injected collaborators."

---

### 10.4 Comparison Tables for Quick Review

#### Abstract vs Virtual vs Override

| Keyword | Declares | Where | Derived class must override? | Has implementation? |
|---------|----------|-------|---------------------------|-------------------|
| `abstract` | An obligation | Abstract class only | Yes | No |
| `virtual` | An extension point | Any non-sealed class | No (optional) | Yes |
| `override` | A fulfillment | Derived class | — (it IS the override) | Yes |
| `sealed override` | Final fulfillment | Derived class | No (blocked) | Yes |

#### Sealed vs Not Sealed

| Aspect | Sealed | Not Sealed |
|--------|--------|-----------|
| Can be inherited | No | Yes |
| JIT optimization | Devirtualization possible | Must dispatch via vtable |
| Design signal | "This is the final form" | "This is a base" |
| Default for services | ✅ Should be sealed | ❌ Avoid leaving open |

---

## Section 11 — One-Page Mental Summary

```
CLASSES IN .NET — SENIOR MENTAL MAP

TYPE SELECTION
  Normal class   → stateful services, entities, repositories (default)
  Static class   → pure utilities, extension methods, constants
  Abstract class → shared scaffolding + contract for a type family
  Sealed class   → final implementation, no inheritance (default for concretes)
  Record class   → DTOs, commands, events, value objects (value semantics)
  Generic class  → repository, pipeline, result wrapper, registry

VISIBILITY DEFAULTS
  Fields         → private readonly
  Methods        → private (promote only when needed)
  Implementations → internal sealed
  Interfaces/contracts → public
  Helpers within assembly → internal

POLYMORPHISM RULES
  virtual   → deliberate extension point, not a default
  abstract  → forces contract fulfillment, no usable base impl
  override  → runtime dispatch (real polymorphism)
  new       → compile-time only (NOT polymorphism) — almost never correct
  sealed    → block further overrides on a specific method

OBJECT LIFECYCLE (DI)
  Singleton  → stateless shared services, HttpClient wrappers
  Scoped     → DbContext, unit of work, current user context
  Transient  → small, cheap, stateless helpers
  WARNING    → never inject Scoped into Singleton (captive dependency)

COMPOSITION > INHERITANCE
  Default to composition. Inherit only when:
    - Genuine is-a relationship exists
    - Shared scaffolding would otherwise duplicate
    - Hierarchy stays ≤ 2 levels

IMMUTABILITY SIGNALS
  private readonly field  → constructor-set, never reassigned
  init property           → set at object init, frozen after
  required property       → must be set — compile enforced
  record                  → value equality + with expression
```

---

## Senior Engineer Checklist

Use this during code reviews and design sessions:

### Class Design
- [ ] Does every class have a single, clear responsibility?
- [ ] Are all concrete implementation classes `internal sealed`?
- [ ] Are all injected dependencies declared as `private readonly`?
- [ ] Is `public` used only for genuine published contracts (interfaces, DTOs)?
- [ ] Are domain entity collections exposed as `IReadOnlyList<T>`, not raw `List<T>`?
- [ ] Are factory methods used for domain entities with invariants?

### Polymorphism
- [ ] Are virtual methods used deliberately, not "just in case"?
- [ ] Is there any use of `new` on methods? (almost always wrong — remove or redesign)
- [ ] Does every `override` satisfy the base class contract (Liskov)?
- [ ] Are sealed overrides used to protect final behavior?

### DI Lifetime
- [ ] Are there no Scoped dependencies injected into Singletons?
- [ ] Do Singleton services use `IServiceScopeFactory` for short-lived resources?
- [ ] Are DbContext instances Scoped (never Singleton, never Transient)?
- [ ] Are all service lifetimes registered once per assembly extension method?

### Inheritance
- [ ] Is inheritance depth ≤ 2 levels?
- [ ] Is each inheritance relationship a genuine "is-a" (not just code sharing)?
- [ ] Could this be replaced with composition + injection without loss of clarity?

### Records & Immutability
- [ ] Are `record` types used for DTOs, commands, and value objects?
- [ ] Are domain entities using `class` (not `record`) for identity semantics?
- [ ] Are `required init` properties used for mandatory command fields?
- [ ] Are mutable collections in shared/async contexts replaced with immutable collections?

---

## Self-Assessment

Rate yourself 1–5 for each. Reread the relevant Part if you score 1–2.

| Topic | Q | Score |
|-------|---|-------|
| **Foundations** | Can I explain heap vs stack, why objects live there, and GC implications? | /5 |
| **Class types** | Can I choose the right class type (abstract, sealed, record, generic) without hesitation? | /5 |
| **Access modifiers** | Do I default to `internal sealed` for implementations and `private readonly` for fields? | /5 |
| **Polymorphism** | Do I understand virtual vs abstract vs new and can explain vtable dispatch? | /5 |
| **OOP principles** | Can I map Encapsulation, Abstraction, Inheritance, and Polymorphism to specific C# keywords? | /5 |
| **Case studies** | Can I design a layered service+repo+entity structure that a senior would not refactor? | /5 |
| **Decision trees** | Can I answer "should I seal/abstract/inherit/compose?" in under 30 seconds? | /5 |
| **Anti-patterns** | Can I spot God classes, captive dependencies, and method hiding in a code review? | /5 |
| **Advanced** | Do I understand `required`, `init`, `record`, SOLID mapping, and DI interactions? | /5 |
| **Interview** | Can I explain the difference between abstract class and interface with real backend context? | /5 |

**Score guide:**
- 40-50: Senior-level mastery
- 30-39: Strong mid-senior. Revisit scored-low topics.
- 20-29: Mid-level. Reread Parts 3-5 and apply in a real project.
- < 20: Start from Part 1. This playbook is your guide.

---

*End of Playbook — [Back to README](./README.md)*
