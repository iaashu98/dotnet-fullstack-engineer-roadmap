# Part 3 — Liskov Substitution Principle (The Deep Dive)

> **SOLID Principles Handbook — Senior .NET Backend Engineer**
> C# 12 · .NET 8 · Real-World Backend Examples · Mental Models Over Definitions

---

## The Definition That Doesn't Help

> "If S is a subtype of T, then objects of type T may be replaced with objects of type S without altering any of the desirable properties of the program."

This is technically correct but doesn't help you write better code. Let me translate:

> **If your code works with `IPaymentProcessor`, then EVERY class implementing `IPaymentProcessor` must work correctly when plugged in. No surprises, no exceptions the caller doesn't expect, no broken assumptions.**

---

## The Mental Model That Actually Works

Think of LSP as a **contract guarantee**:

```
 Interface IPaymentProcessor says:
 ┌─────────────────────────────────────────┐
 │ "I can process a payment.               │
 │  I return a PaymentResult.              │
 │  I throw PaymentException on failure.   │
 │  I don't modify the order.              │
 │  I work for any amount > 0."            │
 └─────────────────────────────────────────┘

 CreditCardProcessor: ✅ Fulfills all promises
 UpiProcessor:        ✅ Fulfills all promises
 WalletProcessor:     ❌ Throws NotImplementedException for amounts > 10,000
                         → LSP VIOLATION (doesn't work for "any amount > 0")
```

**LSP says: If you implement an interface, you must honor ALL the promises that interface implies — not just the method signatures, but the BEHAVIORAL contract.**

---

## The Classic Violation: Rectangle and Square

This is the textbook example, but I'll explain WHY it matters:

```csharp
public class Rectangle
{
    public virtual int Width { get; set; }
    public virtual int Height { get; set; }
    public int Area => Width * Height;
}

public class Square : Rectangle
{
    public override int Width
    {
        get => base.Width;
        set { base.Width = value; base.Height = value; } // ← Surprise!
    }

    public override int Height
    {
        get => base.Height;
        set { base.Height = value; base.Width = value; } // ← Surprise!
    }
}
```

**Now watch the code break:**

```csharp
void ResizeAndPrint(Rectangle rect)
{
    rect.Width = 5;
    rect.Height = 10;
    Console.WriteLine($"Expected area: 50, Actual: {rect.Area}");
}

// With Rectangle: Expected area: 50, Actual: 50 ✅
ResizeAndPrint(new Rectangle());

// With Square: Expected area: 50, Actual: 100 ❌
// Why? Setting Height to 10 also set Width to 10 → 10 × 10 = 100
ResizeAndPrint(new Square());
```

The caller expected: "Setting width and height independently gives me width × height."
The subclass (Square) broke that expectation: "Setting one changes the other."

**This is LSP:** The subclass can't be safely substituted for the parent without changing the program's behavior.

**Lesson:** Mathematically, a square IS a rectangle. In code, a Square class is NOT a valid substitute for a Rectangle class because it changes the behavior of setters.

---

## Real-World .NET Backend Violations (These Are Subtle!)

### Violation 1: The "Half-Implemented" Interface

```csharp
public interface IRepository<T>
{
    Task<T?> GetByIdAsync(int id);
    Task<IEnumerable<T>> GetAllAsync();
    Task AddAsync(T entity);
    Task UpdateAsync(T entity);
    Task DeleteAsync(int id);
}

// Works fine
public class OrderRepository : IRepository<Order>
{
    public async Task<Order?> GetByIdAsync(int id) => /* query */;
    public async Task<IEnumerable<Order>> GetAllAsync() => /* query */;
    public async Task AddAsync(Order entity) => /* insert */;
    public async Task UpdateAsync(Order entity) => /* update */;
    public async Task DeleteAsync(int id) => /* delete */;
}

// ❌ LSP VIOLATION — AuditLogRepository
public class AuditLogRepository : IRepository<AuditLog>
{
    public async Task<AuditLog?> GetByIdAsync(int id) => /* works */;
    public async Task<IEnumerable<AuditLog>> GetAllAsync() => /* works */;
    public async Task AddAsync(AuditLog entity) => /* works */;

    public Task UpdateAsync(AuditLog entity) =>
        throw new NotSupportedException("Audit logs are immutable!");

    public Task DeleteAsync(int id) =>
        throw new NotSupportedException("Audit logs cannot be deleted!");
}
```

**Why it's a violation:** Any code using `IRepository<T>` expects ALL operations to work. If you pass `AuditLogRepository`, calling `UpdateAsync` crashes at runtime. The caller can't trust the interface anymore.

**The fix — split the interface (ISP + LSP work together):**

```csharp
public interface IReadRepository<T>
{
    Task<T?> GetByIdAsync(int id);
    Task<IEnumerable<T>> GetAllAsync();
}

public interface IWriteRepository<T> : IReadRepository<T>
{
    Task AddAsync(T entity);
    Task UpdateAsync(T entity);
    Task DeleteAsync(int id);
}

public interface IAppendOnlyRepository<T> : IReadRepository<T>
{
    Task AddAsync(T entity);
}

// Now AuditLogRepository implements ONLY what it truly supports
public class AuditLogRepository : IAppendOnlyRepository<AuditLog>
{
    public async Task<AuditLog?> GetByIdAsync(int id) => /* works */;
    public async Task<IEnumerable<AuditLog>> GetAllAsync() => /* works */;
    public async Task AddAsync(AuditLog entity) => /* works */;
    // No UpdateAsync, no DeleteAsync — not even in the contract
}
```

Now, code that needs read+write depends on `IWriteRepository<T>`. Code that only needs read depends on `IReadRepository<T>`. Audit logs correctly implement `IAppendOnlyRepository<T>`. **No lies. No surprises.**

---

### Violation 2: The "Special Case" That Changes Behavior

```csharp
public interface IDiscountCalculator
{
    decimal CalculateDiscount(Order order);
}

public class PercentageDiscount : IDiscountCalculator
{
    private readonly decimal _percentage;

    public PercentageDiscount(decimal percentage) => _percentage = percentage;

    public decimal CalculateDiscount(Order order) =>
        order.Total * _percentage; // Returns positive discount amount ✅
}

// ❌ LSP VIOLATION — returns NEGATIVE value (surcharge, not discount!)
public class PremiumSurcharge : IDiscountCalculator
{
    public decimal CalculateDiscount(Order order) =>
        -50m; // Negative! This ADDS to the price instead of reducing it
}
```

**Why it's a violation:** The interface name and method name promise "calculate a DISCOUNT" — a reduction. Callers assume:
```csharp
var finalPrice = order.Total - calculator.CalculateDiscount(order);
```

If `CalculateDiscount` returns `-50`, the final price INCREASES by 50. The caller's assumption is broken.

**The fix — be explicit about the contract:**

```csharp
public interface IPriceAdjustment
{
    decimal CalculateAdjustment(Order order); // Can be positive (discount) or negative (surcharge)
    PriceAdjustmentType Type { get; }         // Discount or Surcharge — caller knows what to expect
}

// OR if discounts should ONLY be positive:
public interface IDiscountCalculator
{
    /// <summary>
    /// Returns the discount amount. MUST be >= 0.
    /// </summary>
    decimal CalculateDiscount(Order order);
}

// Surcharge is a SEPARATE concept — not a "negative discount"
public interface ISurchargeCalculator
{
    decimal CalculateSurcharge(Order order);
}
```

---

### Violation 3: Silently Ignoring Operations

```csharp
public interface INotificationService
{
    Task SendAsync(Notification notification);
}

public class EmailNotificationService : INotificationService
{
    public async Task SendAsync(Notification notification)
    {
        await _emailClient.SendAsync(notification.To, notification.Body);
        _logger.LogInformation("Email sent to {To}", notification.To);
    }
}

// ❌ LSP VIOLATION — silently does NOTHING
public class NullNotificationService : INotificationService
{
    public Task SendAsync(Notification notification)
    {
        // Does nothing. Silently. No logging. No indication.
        return Task.CompletedTask;
    }
}
```

**Why it's a violation:** The caller expects that after `SendAsync` completes, a notification WAS sent. The `NullNotificationService` silently swallows the call. This can cause bugs like "users say they never received notifications" that are extremely hard to debug.

**The fix — if null behavior is intentional, make it explicit:**

```csharp
// Option 1: Null Object Pattern — but LOG what happened
public class NoOpNotificationService : INotificationService
{
    private readonly ILogger<NoOpNotificationService> _logger;

    public Task SendAsync(Notification notification)
    {
        _logger.LogWarning(
            "Notification to {To} was suppressed (NoOp mode)",
            notification.To
        );
        return Task.CompletedTask;
    }
}

// Option 2: Make the interface expose whether it's active
public interface INotificationService
{
    bool IsActive { get; }
    Task SendAsync(Notification notification);
}
```

---

### Violation 4: Exceptions the Caller Doesn't Expect

```csharp
public interface IFileStorage
{
    Task<Stream> ReadAsync(string path);
    Task WriteAsync(string path, Stream content);
}

public class LocalFileStorage : IFileStorage
{
    public async Task<Stream> ReadAsync(string path) =>
        File.OpenRead(path); // Throws FileNotFoundException ← expected

    public async Task WriteAsync(string path, Stream content) =>
        await File.WriteAllBytesAsync(path, await content.ReadAsBytesAsync());
}

// ❌ LSP VIOLATION — throws DIFFERENT exceptions
public class S3FileStorage : IFileStorage
{
    public async Task<Stream> ReadAsync(string path)
    {
        // Throws AmazonS3Exception, HttpRequestException (network errors)
        // Caller only catches FileNotFoundException → unhandled crash
        var response = await _s3Client.GetObjectAsync(_bucket, path);
        return response.ResponseStream;
    }

    public async Task WriteAsync(string path, Stream content)
    {
        // What if the bucket doesn't exist?
        // Throws AmazonS3Exception — caller didn't expect this
        await _s3Client.PutObjectAsync(new PutObjectRequest { ... });
    }
}
```

**Why it's a violation:** The caller wrote error handling for `FileNotFoundException`. S3 throws `AmazonS3Exception`. The exception contract changes based on which implementation is used — not substitutable.

**The fix — normalize exceptions:**

```csharp
public class S3FileStorage : IFileStorage
{
    public async Task<Stream> ReadAsync(string path)
    {
        try
        {
            var response = await _s3Client.GetObjectAsync(_bucket, path);
            return response.ResponseStream;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            throw new FileNotFoundException($"File not found: {path}", path, ex);
        }
        catch (AmazonS3Exception ex)
        {
            throw new IOException($"Storage error reading {path}", ex);
        }
    }
}
```

Now the caller handles `FileNotFoundException` and `IOException` regardless of whether the storage is local or S3.

---

## The LSP Checklist (Use This in Code Reviews)

When reviewing a class that implements an interface, check these:

| Rule | Question | Example Violation |
|------|----------|-------------------|
| **No surprises** | Does the implementation do what the method name implies? | `CalculateDiscount` returning a surcharge |
| **No new exceptions** | Does it throw exception types the caller doesn't expect? | S3 throwing `AmazonS3Exception` when caller expects `FileNotFoundException` |
| **No stricter preconditions** | Does it reject inputs that the interface says are valid? | `WalletProcessor` rejecting amounts > ₹10,000 when `IPaymentProcessor` doesn't mention limits |
| **No weaker postconditions** | Does it promise less than what the interface implies? | `SendAsync` silently doing nothing |
| **No NotSupportedException** | Does it throw `NotSupportedException` for interface methods? | `AuditLogRepository.DeleteAsync()` throwing `NotSupportedException` |
| **No state surprises** | Does it change state that the caller doesn't expect to change? | Square's Width setter also changing Height |

---

## How LSP and OCP Work Together

```
 OCP says: "Add new behavior by creating new implementations."
 LSP says: "Those new implementations must ACTUALLY WORK as promised."

 OCP without LSP:
   You create new IPaymentProcessor implementations...
   but WalletProcessor crashes for amounts > ₹10,000.
   The system breaks in production. OCP is useless without LSP.

 LSP without OCP:
   All implementations work correctly...
   but adding a new one requires modifying the existing service
   with another if/else. You have correctness but no extensibility.

 OCP + LSP together:
   New implementations are added without modifying existing code (OCP)
   AND each implementation correctly fulfills the interface contract (LSP).
   ← This is the sweet spot.
```

---

## LSP in Your .NET Codebase — Spotting Violations

### 🔍 Smell 1: `throw new NotSupportedException()` or `NotImplementedException()`
Every instance is a potential LSP violation. The class promises to support an operation but doesn't.

### 🔍 Smell 2: Downcasting / `is` Checks on Interface Types

```csharp
// ❌ If you need to check the concrete type, the abstraction is leaky
void ProcessPayment(IPaymentProcessor processor, PaymentRequest request)
{
    if (processor is CreditCardProcessor ccProcessor)
    {
        ccProcessor.Set3DSecure(true); // Only credit cards need this
    }
    processor.Process(request);
}
```

If you need to know the concrete type, the interface doesn't capture the full contract. Either:
- Add what's needed to the interface (e.g., `bool Requires3DSecure { get; }`).
- Split into separate interfaces.

### 🔍 Smell 3: Comments That Say "This implementation differs from..."

```csharp
// NOTE: Unlike other calculators, this one may return negative values
public class SpecialDiscount : IDiscountCalculator { ... }
```

If you need a comment to warn about different behavior, LSP is violated. The implementation should behave consistently with the interface contract.

### 🔍 Smell 4: Unit Tests That Only Pass for Some Implementations

```csharp
[Theory]
[MemberData(nameof(AllRepositories))]
public async Task Delete_ShouldRemoveEntity(IRepository<T> repo)
{
    // This test FAILS for AuditLogRepository — LSP violation
}
```

If a test written against the interface fails for one implementation but passes for others, that implementation violates LSP.

---

## LSP Common Interview Questions

### Q: "Explain LSP with a real-world analogy."
"A vending machine contractually promises: insert ₹20, get a drink. If I swap the machine, the replacement must ALSO give a drink for ₹20. If the replacement takes ₹20 and gives nothing, or only works for ₹50 coins, it breaks LSP — it can't substitute the original."

### Q: "How does LSP differ from just implementing an interface correctly?"
"Implementing an interface means your code compiles. LSP means your code BEHAVES correctly. Compilation checks method signatures. LSP checks behavioral contracts — no unexpected exceptions, no ignored operations, no different return semantics. A class can compile perfectly and still violate LSP."

### Q: "How would you detect LSP violations in a code review?"
"I look for 5 red flags:
1. `throw new NotSupportedException()` anywhere in an interface implementation.
2. Downcasts (`is`, `as`) on interface types — means the abstraction leaks.
3. Comments warning about unexpected behavior in specific implementations.
4. Tests written against the interface that fail for some implementations.
5. Different exception types thrown by different implementations for the same error condition."

### Q: "Can you have LSP without inheritance?"
"Yes. LSP applies to ANY subtype relationship — including interfaces. In .NET, we rarely use class inheritance (composition over inheritance). LSP applies whenever a class implements an interface. The implementation must honor the interface's behavioral contract."
