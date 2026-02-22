# Part 4 — Decision Framework & Anti-Patterns

**Playbook:** Mastering Classes & Object Design in .NET Core  
**Series:** [Part 3](./Part-3-OOP-and-Case-Studies.md) → **Part 4** → [Part 5](./Part-5-Advanced-and-Interview.md)

---

## Section 7 — Decision Framework: Mental Trees for Senior Engineers

The goal of this section is to give you rapid, principled answers to design questions that arise daily in code reviews and architecture sessions. Think of each tree as a flowchart you run in your head before making a decision.

---

### 7.1 "When should I make something abstract?"

```
Is this type meant to be instantiated on its own?
  └── NO → abstract class or interface

Does it share implementation (fields, methods) across subtypes?
  └── YES → abstract class (defines scaffold + contract)
  └── NO → interface (pure contract, no implementation)

Do derived types in other assemblies need to extend it?
  └── YES → public abstract class
  └── NO → internal abstract class

Are you just guessing "someone might extend this later"?
  └── Yes → DON'T make it abstract. Start concrete + sealed.
```

**Principle:** Abstract should be justified by an existing family of related types, not speculative future extension.

---

### 7.2 "When should I seal a class?"

```
Am I writing a concrete implementation (not a base class)?
  └── YES → seal it by default

Is this a security-sensitive or critical-path class?
  └── YES → seal it

Is someone ACTIVELY designing a class hierarchy that uses this as a base?
  └── NO → seal it

Is this a domain entity or application service?
  └── YES → seal it (unless clear base class pattern exists)

Is this a framework convention class (Controller, Middleware)?
  └── NO → don't seal (framework may need to extend)
```

**Default rule:** **Seal everything that isn't designed as a base.** Unseal only when you have a concrete, present use case for inheritance — not a hypothetical one.

---

### 7.3 "When should I use inheritance?"

```
Does the derived class genuinely represent a subtype of the base?
  └── NO → do NOT use inheritance. Use composition.

Is there shared scaffolding (lifecycle, logging, retry, auditing) that would
be duplicated across all implementing types?
  └── YES → abstract class with template methods

Can this relationship be expressed via an interface + composition?
  └── YES → prefer it, unless scaffolding code duplication is the driver

Will the hierarchy go deeper than 2 levels?
  └── YES → stop. Redesign. Deep hierarchies are fragile.

Do you control the base class?
  └── NO → NEVER inherit. Wrap it instead.
```

**The Liskov Substitution test:** Can you use `DerivedClass` in any place `BaseClass` is expected without surprises? If not — don't inherit.

---

### 7.4 "When should I use composition?"

Use composition when:

| Situation | Why composition |
|-----------|----------------|
| Behavior is a "has-a" not an "is-a" | Inheritance models kind-of, not capability |
| Base class is from a library you don't control | Inheritance creates brittle coupling to external change |
| You need to combine multiple behaviors | C# has single inheritance — compose multiple services |
| The sharing is just code reuse, not type identity | Inject a shared service instead |
| You want to mock/swap in tests | Constructor injection is directly testable |

```csharp
// Instead of inheriting to get "Audit" and "Cache" behavior:
public class EnrichedOrderService
{
    private readonly IOrderService _inner;
    private readonly IAuditLogger _audit;
    private readonly ICache _cache;

    // Compose — mix multiple capabilities cleanly
}
```

---

### 7.5 "When should I make methods virtual?"

```
Are you writing a base class designed for inheritance?
  └── YES → only methods that ARE intended to be overridden

Will derived classes need to change just this specific behavior?
  └── YES → virtual

Can this be extracted to an injected dependency instead?
  └── YES → prefer injection — don't make it virtual

Is this in a hot path (10k+ calls/sec)?
  └── YES → consider whether virtual overhead is acceptable

Is this in a sealed class?
  └── YES → virtual is pointless (no one can override it)
```

**Default:** Non-virtual. Make it virtual only when you have a present, concrete reason for derived class to change it.

---

### 7.6 Quick Reference: Type Choice Matrix

| Your need | Type to use |
|-----------|------------|
| Service, repository, middleware, controller | Normal `class` |
| Utility functions, extension methods | `static class` |
| Family of types with shared scaffolding | `abstract class` |
| Final concrete implementation | `sealed class` |
| DTO, API request/response, value object | `record` |
| Domain entity with identity | `class` (NOT `record`) |
| High-performance value type, small struct | `struct` or `record struct` |
| Generated code companion | `partial class` |
| Repository, pipeline, result wrapper | `generic class` with constraints |
| Private implementation detail of outer class | `nested class` (private) |

---

## Section 8 — Common Anti-Patterns

Every anti-pattern here has been seen in real codebases at scale.

---

### 8.1 God Class

A single class that knows and does too much — often recognized by:
- Class over 500 lines
- Methods that have no cohesive relationship
- "Service" or "Manager" in the name with 15+ public methods
- High fan-in (every other class depends on it)

```csharp
// ANTI-PATTERN
public class CustomerManager
{
    public Task CreateCustomerAsync();
    public Task SendWelcomeEmail();
    public Task CalculateLoyaltyPoints();
    public Task ValidateCreditCard();
    public Task UpdateShippingAddress();
    public Task GenerateReport();
    public Task ExportToCsv();
    // 20 more methods...
}
```

**Fix:** Apply Single Responsibility. Split by business capability. Each class has one reason to change.

```
CustomerRegistrationService — registration, validation
LoyaltyAccountService — points and tiers
CustomerNotificationService — email/SMS
CustomerReportingService — reports and exports
```

---

### 8.2 Overusing Inheritance

Inheritance used for code sharing instead of type modeling creates brittle, untestable hierarchies.

```csharp
// ANTI-PATTERN: 4-level inheritance to share logger
public abstract class LoggingBase { protected ILogger Logger; }
public abstract class ValidationBase : LoggingBase { }
public abstract class ServiceBase : ValidationBase { }
public class CustomerService : ServiceBase { }
```

**Problem:** `CustomerService` is now coupled to every change in three base classes. Testing requires constructing the entire chain. Changes at level 2 ripple into all leaves.

**Fix:** Inject `ILogger`, `IValidator` as dependencies. Zero inheritance needed.

---

### 8.3 Making Everything `public`

```csharp
// ANTI-PATTERN
public class SqlOrderRepository { }   // should be internal
public class StripeGateway { }        // should be internal
public class PdfReportBuilder { }     // should be internal
```

When everything is `public`, your assembly has no private surface. Every class is a public API. Every refactoring becomes a potential breaking change. Internal coupling is invisible.

**Fix:** Default to `internal`. Only make things `public` that are genuinely part of your module's published contract.

---

### 8.4 Overusing `static`

```csharp
// ANTI-PATTERN
public static class OrderService
{
    private static AppDbContext _db = new(); // shared mutable state

    public static async Task<Order> GetOrderAsync(Guid id)
        => await _db.Orders.FindAsync(id); // thread-unsafe, untestable
}
```

Statics cannot be injected. They cannot be mocked. Mutable statics are race conditions. They bypass the DI container's lifetime management.

**Fix:** Make it an instance class registered with DI. Use `static` only for pure, stateless utility functions.

---

### 8.5 Not Sealing Classes

Leaving concrete implementation classes unsealed is an implicit invitation for mistakes:

```csharp
// ANTI-PATTERN: unsealed concrete service
public class OrderService : IOrderService
{
    public virtual Task<OrderResult> PlaceOrderAsync(OrderRequest request) { ... }
}

// Someone adds this later — unintended, fragile
public class ExtendedOrderService : OrderService
{
    public override Task<OrderResult> PlaceOrderAsync(OrderRequest request)
    {
        // Adds behavior that bypasses base validation — silent bug
    }
}
```

**Fix:** Seal concrete services by default. Design extension points explicitly (via interfaces, events, or hooks — not open inheritance).

---

### 8.6 Premature Abstraction

Creating interfaces for every class before you know if they'll be swapped is waste:

```csharp
// ANTI-PATTERN: interface for a class that will never be mocked or swapped
public interface IGreetingFormatter { string Format(string name); }
public class GreetingFormatter : IGreetingFormatter
{
    public string Format(string name) => $"Hello, {name}!";
}
```

Creating abstractions prematurely adds indirection without real benefit. Every interface adds a layer of navigation cost for developers.

**Principle (YAGNI — You Aren't Gonna Need It):** Create abstractions when you have two things to abstract, not one. Extract interfaces when:
- You need to mock in tests (and the class touches external systems)
- You anticipate a real alternative implementation
- The interface is a published port (DIP in Clean Architecture)

---

### 8.7 Misusing `partial` Classes

```csharp
// ANTI-PATTERN: Splitting a God Class across files instead of decomposing it
// OrderService.cs — 400 lines
// OrderService.Validation.cs — 300 lines
// OrderService.Email.cs — 200 lines
// OrderService.Reporting.cs — 250 lines

// Still one class! Still 1150 lines of coupled logic.
```

`partial` is a file-organization tool, not a design tool. Using it to manage complexity is hiding the God Class problem.

**Fix:** Those are four separate concerns. Create four separate classes, each with a clear interface.

---

**→ Continue to [Part 5: Advanced Topics, Interview & Summary](./Part-5-Advanced-and-Interview.md)**
