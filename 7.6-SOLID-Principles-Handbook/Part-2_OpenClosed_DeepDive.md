# Part 2 — Open/Closed Principle (The Deep Dive)

> **SOLID Principles Handbook — Senior .NET Backend Engineer**
> C# 12 · .NET 8 · Real-World Backend Examples · Mental Models Over Definitions

---

## The One-Liner That Confuses Everyone

> "Software entities should be **open for extension** but **closed for modification**."

This sounds contradictory. How can something be BOTH open and closed? Here's the actual meaning:

```
 CLOSED for modification:
   → The existing code (the class, its methods) should NOT need to change
     when new behavior is added.

 OPEN for extension:
   → You CAN add new behavior by writing NEW code
     (new classes, new implementations) WITHOUT touching the old code.
```

**Think of it as a plugin system.** Your phone is closed (you don't open the hardware to add features) but open (you install new apps to extend functionality).

---

## The Evolution Story — Why OCP Matters

Let's walk through a real scenario. You'll feel the pain that makes OCP obvious.

### Chapter 1: The First Requirement

*"We need to calculate shipping costs. Standard shipping is ₹50 for orders under 500g, ₹100 for heavier ones."*

```csharp
public class ShippingCalculator
{
    public decimal Calculate(Order order)
    {
        return order.WeightInGrams < 500 ? 50m : 100m;
    }
}
```

Clean. Simple. Works. No problem.

### Chapter 2: Express Shipping

*"Add express shipping — 2x the standard rate."*

```csharp
public class ShippingCalculator
{
    public decimal Calculate(Order order, string shippingType)
    {
        if (shippingType == "standard")
            return order.WeightInGrams < 500 ? 50m : 100m;
        else if (shippingType == "express")
            return (order.WeightInGrams < 500 ? 50m : 100m) * 2;
        else
            throw new ArgumentException("Unknown shipping type");
    }
}
```

Still manageable. You **modified** the existing method. Added an `else if`.

### Chapter 3: Free Shipping for Premium Members

*"Premium members get free standard shipping on orders over ₹2000."*

```csharp
public class ShippingCalculator
{
    public decimal Calculate(Order order, string shippingType)
    {
        if (shippingType == "standard")
        {
            if (order.Customer.IsPremium && order.Total > 2000)
                return 0m;
            return order.WeightInGrams < 500 ? 50m : 100m;
        }
        else if (shippingType == "express")
        {
            return (order.WeightInGrams < 500 ? 50m : 100m) * 2;
        }
        else
            throw new ArgumentException("Unknown shipping type");
    }
}
```

Getting messy. You **modified** the existing code again. The `if` nesting is growing.

### Chapter 4: International Shipping, Same-Day Delivery, Warehouse Pickup...

*"Add international shipping (zone-based pricing), same-day delivery (distance-based), and warehouse pickup (free but only certain items)."*

Now the method becomes a **200-line switch statement**. Every new shipping type means:
1. Modifying `ShippingCalculator` — risk breaking existing logic.
2. The method grows linearly with every new type.
3. Testing one type requires understanding ALL types.
4. Two developers adding different shipping types → **merge conflicts**.

**This is the pain OCP prevents.**

---

## The OCP Solution

### Step 1: Define the Abstraction

```csharp
// The contract — "what" a shipping strategy does
public interface IShippingStrategy
{
    string Name { get; }
    decimal Calculate(Order order);
    bool CanHandle(string shippingType); // Self-identification
}
```

### Step 2: Implement Each Strategy as a Separate Class

```csharp
public class StandardShipping : IShippingStrategy
{
    public string Name => "standard";

    public bool CanHandle(string shippingType) =>
        shippingType.Equals("standard", StringComparison.OrdinalIgnoreCase);

    public decimal Calculate(Order order)
    {
        if (order.Customer.IsPremium && order.Total > 2000)
            return 0m;
        return order.WeightInGrams < 500 ? 50m : 100m;
    }
}

public class ExpressShipping : IShippingStrategy
{
    public string Name => "express";

    public bool CanHandle(string shippingType) =>
        shippingType.Equals("express", StringComparison.OrdinalIgnoreCase);

    public decimal Calculate(Order order)
    {
        var baseRate = order.WeightInGrams < 500 ? 50m : 100m;
        return baseRate * 2;
    }
}

public class InternationalShipping : IShippingStrategy
{
    public string Name => "international";

    public bool CanHandle(string shippingType) =>
        shippingType.Equals("international", StringComparison.OrdinalIgnoreCase);

    public decimal Calculate(Order order)
    {
        var zone = GetZone(order.Destination);
        return zone switch
        {
            ShippingZone.Asia => 200m + (order.WeightInGrams * 0.5m),
            ShippingZone.Europe => 500m + (order.WeightInGrams * 0.8m),
            ShippingZone.Americas => 800m + (order.WeightInGrams * 1.2m),
            _ => 1000m
        };
    }

    private ShippingZone GetZone(Address address) => /* zone lookup */;
}
```

### Step 3: The "Closed" Calculator

```csharp
// THIS CLASS NEVER CHANGES when you add new shipping types
public class ShippingCalculator
{
    private readonly IEnumerable<IShippingStrategy> _strategies;

    public ShippingCalculator(IEnumerable<IShippingStrategy> strategies)
    {
        _strategies = strategies;
    }

    public decimal Calculate(Order order, string shippingType)
    {
        var strategy = _strategies.FirstOrDefault(s => s.CanHandle(shippingType))
            ?? throw new ArgumentException($"Unknown shipping type: {shippingType}");

        return strategy.Calculate(order);
    }
}
```

### Step 4: Register in DI

```csharp
// Program.cs
builder.Services.AddScoped<IShippingStrategy, StandardShipping>();
builder.Services.AddScoped<IShippingStrategy, ExpressShipping>();
builder.Services.AddScoped<IShippingStrategy, InternationalShipping>();
builder.Services.AddScoped<ShippingCalculator>();
```

### Now Adding "Same-Day Delivery"

```csharp
// NEW FILE. No existing code modified.
public class SameDayShipping : IShippingStrategy
{
    public string Name => "same-day";

    public bool CanHandle(string shippingType) =>
        shippingType.Equals("same-day", StringComparison.OrdinalIgnoreCase);

    public decimal Calculate(Order order)
    {
        var distanceFee = CalculateDistanceFee(order.Destination);
        return 300m + distanceFee;
    }
}

// Program.cs — add ONE line
builder.Services.AddScoped<IShippingStrategy, SameDayShipping>(); // ← Only change
```

**ShippingCalculator? Untouched. StandardShipping? Untouched. Tests for existing strategies? Still pass. Zero merge conflicts.**

---

## The Three OCP Patterns You'll Use in .NET

### Pattern 1: Strategy + DI Collection (Most Common)

What we just saw. You inject `IEnumerable<IStrategy>` and pick the right one. Perfect for:
- Shipping calculators
- Payment processors
- Discount engines
- Notification channels
- Report generators
- Validation rule engines

```
 When to use: "There are multiple WAYS to do the same THING,
               and the list of ways grows over time."
```

### Pattern 2: Pipeline / Middleware (Ordered Processing)

When you need multiple processors to run in sequence:

```csharp
// Each processor handles ONE concern
public interface IOrderProcessor
{
    Task ProcessAsync(OrderContext context);
}

public class InventoryCheckProcessor : IOrderProcessor
{
    public async Task ProcessAsync(OrderContext context)
    {
        var available = await CheckInventory(context.Order.Items);
        if (!available) context.AddError("Insufficient inventory");
    }
}

public class FraudCheckProcessor : IOrderProcessor
{
    public async Task ProcessAsync(OrderContext context)
    {
        var score = await AnalyzeFraud(context.Order);
        if (score > 0.8) context.AddError("Fraud detected");
    }
}

public class PriceCalculationProcessor : IOrderProcessor
{
    public async Task ProcessAsync(OrderContext context)
    {
        context.Order.Total = CalculateTotal(context.Order);
    }
}

// Pipeline runner — NEVER changes
public class OrderPipeline
{
    private readonly IEnumerable<IOrderProcessor> _processors;

    public OrderPipeline(IEnumerable<IOrderProcessor> processors)
    {
        _processors = processors;
    }

    public async Task<OrderContext> RunAsync(Order order)
    {
        var context = new OrderContext(order);
        foreach (var processor in _processors)
        {
            await processor.ProcessAsync(context);
            if (context.HasErrors) break; // Short-circuit on error
        }
        return context;
    }
}
```

```
 When to use: "Requests pass through multiple STEPS,
               and new steps get added/removed over time."
```

### Pattern 3: Decorator (Wrapping Behavior)

When you want to ADD behavior to an existing class without changing it:

```csharp
// Base implementation
public class OrderRepository : IOrderRepository
{
    public async Task<Order?> GetByIdAsync(int id)
    {
        // Database query
    }
}

// Decorator — adds caching WITHOUT modifying OrderRepository
public class CachedOrderRepository : IOrderRepository
{
    private readonly IOrderRepository _inner;
    private readonly IDistributedCache _cache;

    public CachedOrderRepository(IOrderRepository inner, IDistributedCache cache)
    {
        _inner = inner;
        _cache = cache;
    }

    public async Task<Order?> GetByIdAsync(int id)
    {
        var cached = await _cache.GetAsync<Order>($"order:{id}");
        if (cached is not null) return cached;

        var order = await _inner.GetByIdAsync(id);
        if (order is not null)
            await _cache.SetAsync($"order:{id}", order, TimeSpan.FromMinutes(5));

        return order;
    }
}

// DI registration — OrderRepository is untouched, yet now it has caching
builder.Services.AddScoped<OrderRepository>();
builder.Services.AddScoped<IOrderRepository>(sp =>
    new CachedOrderRepository(sp.GetRequiredService<OrderRepository>(),
                              sp.GetRequiredService<IDistributedCache>()));
```

```
 When to use: "I need to add cross-cutting behavior (caching, logging, retry, metrics)
               to an existing class WITHOUT modifying it."
```

---

## When NOT to Apply OCP

OCP is **not** "never modify existing code." That's impossible. OCP is about designing **extension points** where you KNOW requirements will grow.

### 🔴 Don't Apply OCP When:

1. **The behavior changes, not extends**
   - If the business rule changes from "₹50 flat rate" to "₹80 flat rate" — just change the number. That's a modification, not an extension. OCP doesn't apply.

2. **There's only one implementation and you don't expect more**
   - If there's only ever going to be ONE way to calculate tax (VAT for India), don't create an interface + strategy. Just write the code.

3. **You're speculating about future requirements**
   - YAGNI (You Ain't Gonna Need It) overrides OCP. Don't build extension points for imaginary requirements.

4. **The class is simple and changes are cheap**
   - A 20-line utility class doesn't need an interface + multiple implementations. Just modify it.

### 🟢 Apply OCP When:

1. **You already have 2+ variants of the same behavior** ("Standard and Express shipping exist — more will come")
2. **The area changes frequently** (pricing rules, discount logic, notification channels)
3. **Different teams own different variants** (each team owns their payment processor)
4. **You're building a framework or library** (users extend your code without forking it)

### The Trigger Question

> **"If a new [type/variant/channel/rule] is added, will I need to modify an existing class with if/switch?"**
>
> If YES → Apply OCP. Create an interface, implement each variant separately.
> If NO → Don't bother.

---

## OCP in Your .NET Codebase — Spotting Opportunities

### 🔍 Smell 1: Growing switch/if Chains

```csharp
// ❌ OCP violation — every new payment type modifies this
public decimal ProcessPayment(PaymentRequest request)
{
    return request.Type switch
    {
        "credit_card" => ProcessCreditCard(request),
        "upi" => ProcessUpi(request),
        "net_banking" => ProcessNetBanking(request),
        "wallet" => ProcessWallet(request), // ← someone will add another
        _ => throw new NotSupportedException()
    };
}
```

**Fix:** Extract each case into an `IPaymentProcessor` implementation.

### 🔍 Smell 2: Method Parameters That Change the Behavior

```csharp
// ❌ Parameter controls which code path runs
public async Task SendNotification(User user, string channel)
{
    if (channel == "email") { /* email logic */ }
    else if (channel == "sms") { /* sms logic */ }
    else if (channel == "push") { /* push logic */ }
    // → WhatsApp, Slack, Teams... this grows forever
}
```

**Fix:** `INotificationChannel` with `EmailChannel`, `SmsChannel`, `PushChannel` implementations.

### 🔍 Smell 3: Feature Flags Controlling Logic Branches

```csharp
// ❌ Feature flags inside business logic
public decimal CalculateDiscount(Order order)
{
    var discount = 0m;

    if (_featureFlags.IsEnabled("seasonal_discount"))
        discount += order.Total * 0.1m;

    if (_featureFlags.IsEnabled("loyalty_discount"))
        discount += CalculateLoyaltyDiscount(order);

    if (_featureFlags.IsEnabled("bulk_discount"))
        discount += order.Items.Count > 10 ? order.Total * 0.05m : 0;

    return discount;
}
```

**Fix:** `IDiscountRule` implementations, each with their own applicability check. Feature flags control which rules are registered in DI — not embedded in business logic.

---

## OCP Common Interview Questions

### Q: "How is OCP different from just using interfaces?"
Interfaces are a MECHANISM. OCP is the PRINCIPLE. You can have interfaces and still violate OCP if the class that uses them has a growing switch/if to select which implementation to call.

### Q: "Doesn't OCP violate KISS?"
Yes, if applied prematurely. OCP adds complexity (interfaces, DI, abstractions). Only apply when the payoff (avoiding modifications to tested code) exceeds the cost (extra classes and wiring).

### Q: "Give me a real-world .NET example where OCP saved you."
"We had a `ReportGenerator` with 12 `else if` branches for different report types. Adding a new report meant modifying and retesting the entire class. We extracted `IReportGenerator`, made each report type its own class, and registered them in DI. After that, adding a new report was: create one class, add one DI registration line, write tests for just that one report. Existing reports were never touched."
