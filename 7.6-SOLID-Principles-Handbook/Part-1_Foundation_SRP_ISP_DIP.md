# Part 1 — Foundation + The Three You Already Know (S, I, D)

> **SOLID Principles Handbook — Senior .NET Backend Engineer**
> C# 12 · .NET 8 · Real-World Backend Examples · Mental Models Over Definitions

---

## The SOLID Mental Model

Before individual principles, understand what SOLID actually solves:

```
 Without SOLID:                              With SOLID:
 ┌──────────────────────────┐                ┌──────────────────────────┐
 │ OrderService             │                │ OrderService             │
 │   - Create order         │                │   - Create order (only)  │
 │   - Send email           │                └──────────────────────────┘
 │   - Generate invoice     │                          │
 │   - Update inventory     │                ┌─────────┴──────────────┐
 │   - Validate address     │                │                        │
 │   - Calculate shipping   │           INotification           IInventory
 │   - Log everything       │           EmailNotifier           WarehouseService
 └──────────────────────────┘
       God class                         Each class = one reason to change
```

**SOLID is about managing CHANGE.** Software changes constantly. SOLID makes those changes cheaper, safer, and more localized.

| Principle | One-liner | Change it manages |
|-----------|-----------|-------------------|
| **S** — Single Responsibility | One class = one reason to change | "I changed logging and broke orders" |
| **O** — Open/Closed | Extend behavior without modifying existing code | "I added a new discount type and broke existing ones" |
| **L** — Liskov Substitution | Subclasses must be drop-in replacements for their base | "I swapped the implementation and the system crashed" |
| **I** — Interface Segregation | Don't force implementations to depend on methods they don't use | "I implemented an interface and left 4 methods throwing NotImplementedException" |
| **D** — Dependency Inversion | Depend on abstractions, not concrete classes | "I can't unit test because the service calls the real database" |

---

## Quick Recall: Single Responsibility Principle (S)

### 🔹 The Rule
A class should have **one reason to change**. Not "one method" — one *actor* or *concern* that would cause you to modify it.

### 🔹 How You Spot Violations

```csharp
// ❌ VIOLATION — Three reasons to change: order logic, emails, database
public class OrderService
{
    public async Task<Order> CreateOrder(CreateOrderCommand cmd)
    {
        // Reason 1: Business rules change
        var order = new Order(cmd.CustomerId, cmd.Items);
        order.ApplyDiscount(cmd.DiscountCode);

        // Reason 2: Database schema/technology change
        using var conn = new SqlConnection(_connString);
        await conn.ExecuteAsync("INSERT INTO Orders ...", order);

        // Reason 3: Notification channel change (email → Slack)
        var smtp = new SmtpClient("mail.server.com");
        await smtp.SendMailAsync(BuildConfirmationEmail(order));

        return order;
    }
}
```

```csharp
// ✅ APPLIED — Each class has ONE reason to change
public class OrderService
{
    private readonly IOrderRepository _repo;
    private readonly IOrderNotifier _notifier;

    public OrderService(IOrderRepository repo, IOrderNotifier notifier)
    {
        _repo = repo;
        _notifier = notifier;
    }

    public async Task<Order> CreateOrder(CreateOrderCommand cmd)
    {
        var order = new Order(cmd.CustomerId, cmd.Items);
        order.ApplyDiscount(cmd.DiscountCode);
        await _repo.SaveAsync(order);
        await _notifier.NotifyOrderCreatedAsync(order);
        return order;
    }
}
```

### 🔹 The Trick You Already Know
If you're describing a class and use "AND" — it probably violates SRP:
- "This service creates orders AND sends emails AND writes audit logs" → 3 responsibilities.

---

## Quick Recall: Interface Segregation Principle (I)

### 🔹 The Rule
Don't force a class to implement methods it doesn't need. Many small, focused interfaces > one fat interface.

### 🔹 How You Spot Violations

```csharp
// ❌ VIOLATION — Fat interface
public interface IUserService
{
    Task<User> GetByIdAsync(int id);
    Task<User> CreateAsync(CreateUserRequest request);
    Task UpdateAsync(User user);
    Task DeleteAsync(int id);
    Task SendWelcomeEmailAsync(User user);
    Task ResetPasswordAsync(string email);
    Task<IEnumerable<User>> SearchAsync(string query);
    Task ExportToCsvAsync(Stream output);
    Task ImportFromCsvAsync(Stream input);
    Task SyncWithLdapAsync();
}

// A read-only reporting service has to implement CreateAsync, DeleteAsync,
// SyncWithLdapAsync... throws NotImplementedException for 7/10 methods.
```

```csharp
// ✅ APPLIED — Split by concern
public interface IUserReader
{
    Task<User> GetByIdAsync(int id);
    Task<IEnumerable<User>> SearchAsync(string query);
}

public interface IUserWriter
{
    Task<User> CreateAsync(CreateUserRequest request);
    Task UpdateAsync(User user);
    Task DeleteAsync(int id);
}

public interface IUserNotifier
{
    Task SendWelcomeEmailAsync(User user);
    Task ResetPasswordAsync(string email);
}

public interface IUserImportExport
{
    Task ExportToCsvAsync(Stream output);
    Task ImportFromCsvAsync(Stream input);
}
```

### 🔹 The "NotImplementedException" Test
If you see `throw new NotImplementedException()` in ANY method of a class implementing an interface — ISP is violated. The interface is too fat.

---

## Quick Recall: Dependency Inversion Principle (D)

### 🔹 The Rule
1. High-level modules should NOT depend on low-level modules. Both should depend on **abstractions**.
2. Abstractions should NOT depend on details. Details should depend on **abstractions**.

### 🔹 How You Already Live This

```csharp
// ❌ HIGH-LEVEL depends on LOW-LEVEL
public class OrderService
{
    private readonly SqlOrderRepository _repo; // Concrete class → can't test, can't swap
}

// ✅ BOTH depend on ABSTRACTION
public class OrderService
{
    private readonly IOrderRepository _repo; // Abstraction → testable, swappable
}

// DI container wires it up
builder.Services.AddScoped<IOrderRepository, SqlOrderRepository>();
```

### 🔹 The Mental Model

```
 Without DIP:                      With DIP:
 OrderService                      OrderService
       │                                 │
       │ depends on                      │ depends on
       ▼                                 ▼
 SqlOrderRepository              IOrderRepository (abstraction)
                                         ▲
                                         │ implements
                                         │
                                  SqlOrderRepository
```

The arrow flip is the key. In the "without" version, the high-level module (OrderService) depends DOWN on infrastructure. In the "with" version, infrastructure depends UP on the abstraction that the high-level module defines.

### 🔹 Why You Already Know This
If you're using .NET dependency injection (`builder.Services.AddScoped<IService, Implementation>()`), you're applying DIP. Every time you inject an interface instead of a concrete class, that's DIP.

---

## Why O and L Are Harder

S, I, and D are relatively concrete — you can see the violation immediately (god class, fat interface, `new` in service). **O** and **L** are harder because:

| Principle | Why It's Confusing |
|-----------|-------------------|
| **Open/Closed** | Sounds contradictory ("open AND closed?"). Hard to know WHEN a class needs to be open for extension vs when YAGNI applies. |
| **Liskov** | The definition sounds academic ("subtypes must be substitutable"). The real-world violations are subtle and often don't crash — they just cause wrong behavior silently. |

The next two parts are dedicated entirely to these two principles — with real .NET backend scenarios, code evolution stories, and practical decision frameworks.

---

## How S, I, D Support O and L

These five principles aren't independent — they reinforce each other:

```
 SRP (S) ──→ Small, focused classes
                │
                ▼
 ISP (I) ──→ Small, focused interfaces
                │
                ▼
 DIP (D) ──→ Depend on those interfaces
                │
                ▼
 OCP (O) ──→ Add new behavior by implementing the interface
                  (without changing existing code)
                │
                ▼
 LSP (L) ──→ Those implementations MUST behave correctly
                  when used through the interface
```

**S, I, D create the structure. O and L are the rules for using that structure correctly.**

If your code has good SRP, ISP, and DIP, you're already 70% of the way to OCP and LSP. The remaining 30% is knowing:
- **OCP:** WHEN and HOW to design for extension (Part 2).
- **LSP:** WHAT makes a subclass/implementation "correct" (Part 3).
