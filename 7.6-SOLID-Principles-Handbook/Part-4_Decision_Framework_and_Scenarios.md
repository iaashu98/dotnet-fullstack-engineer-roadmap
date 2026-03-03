# Part 4 — SOLID Decision Framework & Real-World Scenarios

> **SOLID Principles Handbook — Senior .NET Backend Engineer**
> C# 12 · .NET 8 · Real-World Backend Examples · Mental Models Over Definitions

---

## The SOLID Decision Flowchart

When you're writing or reviewing code, run through this mental checklist:

```
 START: You're adding a new feature or reviewing a PR.

 Step 1: SRP Check
 "Does this class/method do TOO MANY things?"
 ├── YES → Split into focused classes/methods
 └── NO → Continue

 Step 2: ISP Check
 "Am I forcing any implementer to write methods they don't need?"
 ├── YES → Split into smaller interfaces
 └── NO → Continue

 Step 3: DIP Check
 "Am I depending on a concrete class that should be swappable/testable?"
 ├── YES → Extract an interface, inject it
 └── NO → Continue

 Step 4: OCP Check
 "Will this area likely get MORE variants/types/rules in the future?"
 ├── YES, and we already have 2+ variants → Add interface + strategy pattern
 ├── YES, but only 1 variant today → Note it, apply when the 2nd arrives
 └── NO → Just write the code directly

 Step 5: LSP Check
 "Does every implementation of this interface behave as the caller expects?"
 ├── Check: Any NotSupportedException? → Fix the interface split
 ├── Check: Any surprise exceptions? → Normalize error types
 ├── Check: Any silently-ignored operations? → Log or make explicit
 └── Check: Any different return semantics? → Align with the contract
```

---

## Scenario 1: E-Commerce Order Processing

### The Requirements
You're building an order processing system. Orders go through validation, pricing, inventory check, payment, and notification.

### Where Each SOLID Principle Applies

```csharp
// The FULL picture — SOLID applied end-to-end

// ─── ISP: Focused interfaces ───
public interface IOrderValidator
{
    ValidationResult Validate(Order order);
}

public interface IPricingEngine
{
    PriceBreakdown CalculatePrice(Order order);
}

public interface IInventoryChecker
{
    Task<InventoryResult> CheckAvailabilityAsync(IEnumerable<OrderItem> items);
}

public interface IPaymentProcessor
{
    Task<PaymentResult> ProcessAsync(PaymentRequest request);
}

public interface IOrderNotifier
{
    Task NotifyAsync(Order order, OrderEvent eventType);
}

// ─── OCP: Multiple implementations, no if/switch in caller ───
public class CreditCardPayment : IPaymentProcessor { /* ... */ }
public class UpiPayment : IPaymentProcessor { /* ... */ }
public class WalletPayment : IPaymentProcessor { /* ... */ }

public class EmailNotifier : IOrderNotifier { /* ... */ }
public class SmsNotifier : IOrderNotifier { /* ... */ }
public class PushNotifier : IOrderNotifier { /* ... */ }

// ─── LSP: Every implementation honors the contract ───
// CreditCardPayment:  ProcessAsync ALWAYS returns PaymentResult (success or failure)
// UpiPayment:         ProcessAsync ALWAYS returns PaymentResult (never throws unknown exceptions)
// WalletPayment:      ProcessAsync ALWAYS returns PaymentResult (never silently fails)

// ─── SRP: OrderService only orchestrates ───
public class OrderService
{
    private readonly IOrderValidator _validator;
    private readonly IPricingEngine _pricing;
    private readonly IInventoryChecker _inventory;
    private readonly IPaymentProcessorFactory _payments;
    private readonly IEnumerable<IOrderNotifier> _notifiers;

    // ─── DIP: Depends on abstractions, not concrete implementations ───
    public OrderService(
        IOrderValidator validator,
        IPricingEngine pricing,
        IInventoryChecker inventory,
        IPaymentProcessorFactory payments,
        IEnumerable<IOrderNotifier> notifiers)
    {
        _validator = validator;
        _pricing = pricing;
        _inventory = inventory;
        _payments = payments;
        _notifiers = notifiers;
    }

    public async Task<OrderResult> PlaceOrderAsync(CreateOrderCommand cmd)
    {
        // 1. Validate (SRP: validator owns validation logic)
        var validationResult = _validator.Validate(cmd.ToOrder());
        if (!validationResult.IsValid) return OrderResult.Failed(validationResult.Errors);

        // 2. Price (SRP: pricing engine owns pricing logic)
        var price = _pricing.CalculatePrice(cmd.ToOrder());

        // 3. Inventory (SRP: inventory checker owns stock logic)
        var stock = await _inventory.CheckAvailabilityAsync(cmd.Items);
        if (!stock.AllAvailable) return OrderResult.OutOfStock(stock.UnavailableItems);

        // 4. Payment (OCP: new payment types = new class, not new if/else)
        var processor = _payments.GetProcessor(cmd.PaymentMethod);
        var payment = await processor.ProcessAsync(
            new PaymentRequest(price.Total, cmd.PaymentDetails));
        if (!payment.Success) return OrderResult.PaymentFailed(payment.Error);

        // 5. Notify ALL channels (OCP: new channels = new class + DI registration)
        var order = Order.Create(cmd, price, payment);
        foreach (var notifier in _notifiers)
            await notifier.NotifyAsync(order, OrderEvent.Created);

        return OrderResult.Success(order);
    }
}
```

**What did SOLID buy us?**
- **Change payment provider?** Swap ONE DI registration. `OrderService` untouched.
- **Add WhatsApp notifications?** Create `WhatsAppNotifier`, register in DI. `OrderService` untouched.
- **Change pricing rules?** Modify `IPricingEngine` implementation. `OrderService` untouched.
- **Can't test without a real database?** Mock `IInventoryChecker`. Everything is injectable.

---

## Scenario 2: The Reporting System

### The Problem
You have a reporting service that generates different report types. Currently 4 types, growing to 20+.

### ❌ Without SOLID

```csharp
public class ReportService
{
    public async Task<byte[]> GenerateReport(string type, ReportRequest request)
    {
        return type switch
        {
            "sales" => await GenerateSalesReport(request),
            "inventory" => await GenerateInventoryReport(request),
            "financial" => await GenerateFinancialReport(request),
            "customer" => await GenerateCustomerReport(request),
            // 16 more...
            _ => throw new ArgumentException($"Unknown report: {type}")
        };
    }

    // 500+ lines of methods for different report types...
}
```

**Problems:**
- SRP: One class handles 20 different report logics.
- OCP: Adding a new report = modifying this class.
- Testing: You test one report and risk breaking another.

### ✅ With SOLID

```csharp
// ISP: Focused interface
public interface IReportGenerator
{
    string ReportType { get; }
    Task<byte[]> GenerateAsync(ReportRequest request);
}

// OCP: Each report is a separate class
public class SalesReportGenerator : IReportGenerator
{
    public string ReportType => "sales";
    public async Task<byte[]> GenerateAsync(ReportRequest request)
    {
        var data = await _salesRepo.GetSalesData(request.DateRange);
        return _excelBuilder.Build(data, "Sales Report");
    }
}

public class InventoryReportGenerator : IReportGenerator
{
    public string ReportType => "inventory";
    public async Task<byte[]> GenerateAsync(ReportRequest request)
    {
        var data = await _inventoryRepo.GetCurrentStock();
        return _excelBuilder.Build(data, "Inventory Report");
    }
}

// SRP: ReportService only routes — doesn't generate
public class ReportService
{
    private readonly Dictionary<string, IReportGenerator> _generators;

    public ReportService(IEnumerable<IReportGenerator> generators)
    {
        _generators = generators.ToDictionary(g => g.ReportType);
    }

    public async Task<byte[]> GenerateReport(string type, ReportRequest request)
    {
        if (!_generators.TryGetValue(type, out var generator))
            throw new ArgumentException($"Unknown report type: {type}");

        return await generator.GenerateAsync(request); // LSP: all generators honor the contract
    }
}
```

---

## Scenario 3: OCP vs YAGNI — The Tension

### The Situation
You're writing a `TaxCalculator`. Currently India-only. PM says "we might expand internationally."

```csharp
// Version 1: Simple, no OCP abstractions
public class TaxCalculator
{
    public decimal CalculateGst(decimal amount) => amount * 0.18m;
}
```

### Should You Apply OCP Now?
**No.** "Might expand" ≠ "will expand." Adding `ITaxCalculator` with `GstCalc`, `VatCalc`, etc. is premature.

### When SHOULD You Apply OCP?
When the PM says: "We're launching in US and UK next quarter." NOW you have a concrete requirement for 3 tax systems.

```csharp
// Version 2: OCP applied when the SECOND variant arrives
public interface ITaxCalculator
{
    string CountryCode { get; }
    decimal Calculate(decimal amount, TaxContext context);
}

public class IndianGstCalculator : ITaxCalculator
{
    public string CountryCode => "IN";
    public decimal Calculate(decimal amount, TaxContext ctx) => amount * 0.18m;
}

public class UkVatCalculator : ITaxCalculator
{
    public string CountryCode => "GB";
    public decimal Calculate(decimal amount, TaxContext ctx) =>
        ctx.ItemCategory == "food" ? 0m : amount * 0.20m;
}
```

### The Rule of Two
> **Apply OCP when the SECOND variant appears.** The first time, write simple code. The second time, refactor to be extensible. This balances YAGNI with OCP.

---

## Scenario 4: LSP in Microservices — Interface Contracts Across Services

### The Problem
Your microservices communicate through an `IMessaging` interface. Different services use different implementations.

```csharp
public interface IMessagePublisher
{
    Task PublishAsync<T>(string topic, T message) where T : class;
}

public class RabbitMqPublisher : IMessagePublisher
{
    public async Task PublishAsync<T>(string topic, T message) where T : class
    {
        // Publishes to RabbitMQ. Throws AmqpException if broker is down. ✅
        // Guarantees at-least-once delivery. ✅
    }
}

public class InMemoryPublisher : IMessagePublisher
{
    public async Task PublishAsync<T>(string topic, T message) where T : class
    {
        // Stores in ConcurrentQueue. Never throws. ✅
        // BUT: Messages are lost on app restart. ← Is this an LSP violation?
    }
}
```

### The LSP Analysis
Is `InMemoryPublisher` an LSP violation? **It depends on the contract.**

- If `IMessagePublisher` promises **durable delivery** → Yes, violation. Messages must survive restarts.
- If `IMessagePublisher` only promises **publish will complete without error** → No violation. Durability is an implementation detail.

**The fix: Make the contract explicit.**

```csharp
/// <summary>
/// Publishes a message to the specified topic.
/// The message is delivered at-least-once to all subscribers.
/// Throws <see cref="MessagingException"/> if the message cannot be delivered.
/// 
/// NOTE: Durability depends on the implementation. In-memory publishers
/// do NOT guarantee durability across restarts. For production use,
/// use a durable implementation (RabbitMQ, Kafka).
/// </summary>
public interface IMessagePublisher
{
    bool IsDurable { get; }
    Task PublishAsync<T>(string topic, T message) where T : class;
}
```

---

## The Complete SOLID Decision Matrix

When you encounter a design decision, use this matrix:

| I See This... | It Violates... | I Should... |
|---------------|---------------|-------------|
| Class does 5 things | SRP | Split into 5 focused classes |
| Interface has 10 methods, some unused | ISP | Split into smaller interfaces |
| `new ConcreteClass()` inside a service | DIP | Extract interface, use DI |
| Growing switch/if on type/category | OCP | Strategy pattern + DI collection |
| `throw new NotSupportedException()` | LSP (+ISP) | Split interface, remove impossible operations |
| Subclass changes parent's behavior | LSP | Fix the hierarchy or use composition |
| "Might need this someday" | YAGNI | Wait for the 2nd variant, then apply OCP |
| Downcasting (`is`, `as`) on interface | LSP | Interface is too broad; add needed methods or split |
| Comment saying "this impl differs" | LSP | Align behavior or create separate contract |

---

## The Priority Stack

When principles conflict (and they will), prioritize:

```
 1. SRP  — Get this right first. Small, focused classes.
 2. DIP  — Inject dependencies. Makes everything testable.
 3. ISP  — Keep interfaces small. Enables correct LSP.
 4. LSP  — Every implementation honors the contract.
 5. OCP  — Design for extension, but ONLY when justified.
```

**Why this order?**
- You can't have good OCP without good interfaces (ISP).
- You can't have good LSP without the right interface granularity (ISP).
- You can't have good DIP without focused services (SRP).
- OCP is last because it's the most expensive to apply prematurely.

---

## The OCP vs LSP Quick Reference Card

Since these two were the ones causing confusion:

| Question | OCP Answer | LSP Answer |
|----------|-----------|------------|
| What does it prevent? | Modifying existing, tested code | Broken substitutions |
| When do I apply it? | When I have 2+ variants of same behavior | Always, for every interface implementation |
| What's the code smell? | Growing if/switch on a type | `NotSupportedException`, silent failures, wrong exception types |
| What pattern helps? | Strategy, Pipeline, Decorator | Proper interface design, exception normalization |
| What's the cost of ignoring it? | Every new feature touches old code → regressions | Swapping an implementation breaks the app |
| When is it YAGNI? | When there's only one variant and no plans for more | Never — LSP is never YAGNI. Every implementation must be correct. |

The key difference:
- **OCP is about STRUCTURE** — design so new behavior doesn't require changing old code.
- **LSP is about BEHAVIOR** — implementations must actually do what the interface promises.

---

## Interview Rapid Fire — O and L

**Q: Explain OCP with a real example from your codebase.**
"We had a notification service with if-else for email, SMS, and push. Adding WhatsApp meant modifying and retesting the whole class. We extracted `INotificationChannel`, made each channel its own class, and registered all in DI. Adding a new channel is now: one new class, one DI line, zero changes to existing code."

**Q: How do you decide WHEN to apply OCP?**
"I follow the Rule of Two. First implementation — write it simple. When the second variant arrives, refactor to OCP. Predicting future requirements is expensive and often wrong."

**Q: Give an LSP violation you've seen in production.**
"We had `IRepository<T>` with CRUD methods. `AuditLogRepository` implemented it but threw `NotSupportedException` for Update and Delete because audit logs are immutable. Any code calling `repo.DeleteAsync()` would crash at runtime. We split into `IReadRepository`, `IWriteRepository`, and `IAppendOnlyRepository`. Audit logs correctly implemented append-only."

**Q: Can a class violate LSP without throwing exceptions?**
"Yes. If `IDiscountCalculator.CalculateDiscount()` returns a negative value (a surcharge), it's an LSP violation. The method promises a discount (positive value), but the implementation silently returns the opposite. No crash, no exception — just wrong behavior. That's the most dangerous kind of LSP violation."

**Q: You're designing a file storage interface. How do you ensure LSP?**
"I define the behavioral contract, not just the method signatures. Explicitly document: what exceptions can be thrown, what the return value means, what side effects occur, what preconditions must be met. Then I write tests against the interface, and EVERY implementation must pass those same tests. If an implementation can't pass a test, either the implementation has a bug or the interface is too broad."
