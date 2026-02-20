# Repository Pattern in .NET Backend Systems

> **Design Patterns Interview Guide**  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents
1. [Real-World Backend Scenario](#1-real-world-backend-scenario)
2. [The Code Smell / Problem Shape](#2-the-code-smell--problem-shape)
3. [Pattern Recognition Triggers](#3-pattern-recognition-triggers)
4. [Refactored Design (Realistic C#)](#4-refactored-design-realistic-c)
5. [Performance & Trade-Off Analysis](#5-performance--trade-off-analysis)
6. [Where This Exists in Real .NET](#6-where-this-exists-in-real-net)
7. [Interview Lens (60-Second Explanation)](#7-interview-lens-60-second-explanation)

---

⸻

### 1. REAL-WORLD BACKEND SCENARIO

⸻

**Business Problem: Domain Logic Pollution and Database Lock-in**

You are building the core back-office application for a logistics company. A critical use case is the `CancelOrderService`. When an order is cancelled, the system must:
1.  Verify the Order is in a valid state to be cancelled.
2.  Release the allocated items back to inventory.
3.  Calculate a cancellation fee based on the customer's tier.
4.  Update the Order status to `Cancelled`.

The development team uses Entity Framework Core (`DbContext`). Because `DbContext` makes database access so incredibly easy, developers start injecting it directly into every application service. 

Over time, the `CancelOrderService` stops reading like a pure business process and starts looking like a database management script. It becomes littered with `.Include(x => x.OrderItems)`, `.AsSplitQuery()`, `.FirstOrDefaultAsync()`, and manual `SaveChanges` calls.

Worse, when the security team mandates that all `Order` reads must append a tenant-level `WHERE TenantId = @tenant` security filter, you have to find and modify 300 different LINQ queries scattered across 50 different service classes.

⸻

### 2. THE CODE SMELL / PROBLEM SHAPE

⸻

The classic mistake is **DataAccess Leakage**. The Application Service knows exactly *how* data is stored, fetched, and optimized.

**The "Leaky / Tightly Coupled" Approach:**

```csharp
public class CancelOrderService
{
    // SMELL: Injecting the database infrastructure directly into the business layer.
    // This tightly couples your core business logic to Entity Framework Core.
    private readonly LogisticsDbContext _dbContext;

    public CancelOrderService(LogisticsDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task CancelOrderAsync(Guid orderId)
    {
        // SMELL: Data Access logic (Includes, tracking) leaking into the service.
        var order = await _dbContext.Orders
            .Include(o => o.Items)
            .Include(o => o.Customer)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.TenantId == CurrentTenant.Id);

        if (order == null) throw new NotFoundException();

        // --- Pure Domain Logic ---
        if (order.Status == OrderStatus.Shipped) throw new InvalidOperationException();
        
        foreach(var item in order.Items) { item.Status = ItemStatus.Released; }
        order.Status = OrderStatus.Cancelled;
        order.CancellationFee = order.Customer.Tier == "VIP" ? 0 : 50.0m;
        // -------------------------

        // SMELL: The service dictates when the transaction commits.
        await _dbContext.SaveChangesAsync();
    }
}
```

**Why it works initially:** 
Injecting `DbContext` directly is the fastest way to build an API. It gets the job done in minutes.

**Why it becomes a maintenance nightmare:**
*   **Zero Testability:** You cannot unit test the VIP fee logic or the `OrderStatus.Shipped` check without spinning up an InMemory Database or SQLite provider. The business rules are held hostage by the database connection.
*   **Duplication of Queries:** The `.Include(o => o.Items).Include(o => o.Customer)` logic will be copy-pasted into the `ShipOrderService`, the `UpdateOrderService`, and the `RefundOrderService`. If the schema changes, fixing it is a nightmare.
*   **Infrastructure Bleed:** The core Application Layer now depends on `Microsoft.EntityFrameworkCore`. If you ever want to move `Orders` to a MongoDB document collection or an external HTTP microservice, you have to rewrite the entire business layer from scratch.

⸻

### 3. PATTERN RECOGNITION TRIGGERS

⸻

**Mental signals that scream "Use the Repository Pattern":**
*   "My business services are tightly bound to a specific ORM (`DbContext`, `ISession`, `IDbConnection`)."
*   "I want to unit test my core business logic, but I'm forced to write brittle database integration tests because I can't mock the data access."
*   "I copy-paste the exact same incredibly complex LINQ query (with 5 `.Include()` statements) across multiple controllers."
*   "I need a centralized place to enforce global query rules (like Soft Delete or Tenant Isolation) so junior developers don't accidentally bypass them."

**Keywords in Requirements:**
*   "Data abstraction layer"
*   "Decoupling from Entity Framework"
*   "Domain-Driven Design (DDD)"
*   "Aggregate Root"

**When NOT to use it:**
*   **The "Generic Repository Wrapper" Anti-Pattern:** Creating an `IRepository<T>` that just wraps `DbContext.Set<T>()` and exposes `IQueryable<T>` offers exactly **zero** abstraction. You just created a middleman. If your repository exposes `IQueryable`, the Application layer *still* has to write EF Core LINQ queries, completely defeating the purpose of the pattern. Let `DbContext` be your generic repository.
*   **CQRS Read Models (Dapper / SQL):** If you are just querying exactly what you need to display on a UI screen (a List of ViewModels), do not use a Repository. Repositories are for fetching complete, rich Domain Objects (Aggregate Roots) to execute business rules (Writes). For complex, read-heavy screens, use Raw SQL or Dapper directly on the controller/query handler.

⸻

### 4. REFACTORED DESIGN (REALISTIC C#)

⸻

We will implement a true **Domain-Driven Repository**. It only deals with Aggregate Roots, it completely hides Entity Framework, and it does *not* expose `IQueryable`. It provides collection-like semantics.

**1. The Repository Interface (Belongs in the Core Domain Layer):**
Notice there is no mention of `Task` or `IEnumerable`. We speak the language of the ubiquitous domain.

```csharp
// The Application/Domain layer ONLY knows about this interface.
public interface IOrderRepository
{
    // Fetches the complete aggregate graph needed for business logic
    Task<Order> GetByIdAsync(Guid id, CancellationToken ct = default);
    
    // Abstracting complex business-specific queries
    Task<List<Order>> GetUnfulfilledVIPOrdersAsync(CancellationToken ct = default);

    void Add(Order order);
    
    // Note: No Update() method is usually needed in EF Core if entities are tracked,
    // but useful for clarity or if using stateless ORMs like Dapper.
}
```

**2. The Concrete Implementation (Belongs in the Infrastructure Layer):**
```csharp
// This class references Microsoft.EntityFrameworkCore. 
// The Domain layer does NOT reference this class.
public class EfOrderRepository : IOrderRepository
{
    private readonly LogisticsDbContext _dbContext;

    public EfOrderRepository(LogisticsDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<Order> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        // Centralized data access logic. 
        // Security checks (TenantId) and Includes are hidden from the business.
        return await _dbContext.Orders
            .Include(o => o.Items)
            .Include(o => o.Customer)
            .SingleOrDefaultAsync(o => o.Id == id && o.TenantId == CurrentTenant.Id, ct);
    }

    public async Task<List<Order>> GetUnfulfilledVIPOrdersAsync(CancellationToken ct = default)
    {
         return await _dbContext.Orders
            .Include(o => o.Customer)
            .Where(o => o.Status == OrderStatus.Pending && o.Customer.Tier == "VIP")
            .ToListAsync(ct);
    }

    public void Add(Order order)
    {
        _dbContext.Orders.Add(order);
    }
}
```

**3. The Clean Application Service:**
The service now orchestrates a completely agnostic workflow. It reads like plain English.

```csharp
public class CancelOrderService
{
    private readonly IOrderRepository _orderRepo;
    private readonly IUnitOfWork _uow; // Often paired with Repositories

    // DI is clean. No EF Core dependencies.
    public CancelOrderService(IOrderRepository orderRepo, IUnitOfWork uow)
    {
        _orderRepo = orderRepo;
        _uow = uow;
    }

    public async Task CancelOrderAsync(Guid orderId)
    {
        // 1. Fetch the Aggregate Root
        var order = await _orderRepo.GetByIdAsync(orderId);
        if (order == null) throw new NotFoundException();

        // 2. Pure Domain Logic Execution
        order.Cancel(); // Let the rich domain model handle its own state changes!

        // 3. Commit the transaction
        await _uow.SaveChangesAsync();
    }
}
```

⸻

### 5. PERFORMANCE & TRADE-OFF ANALYSIS

⸻

*   **The "Over-Fetching" Problem:** A true DDD Repository returns complete Aggregate Roots. If `_orderRepo.GetByIdAsync` always includes Order Items and Customers, but a specific service *only* needs to check the `OrderStatus`, you are fetching 50Kb of SQL data into RAM unnecessarily. 
    *   *Solution:* This is why Repositories are terrible for Reads (Queries) and meant for Writes (Commands). When reading for display, bypass the repository and use Dapper/EF Projections directly.
*   **DI Box-in / Allocation:** Adding 5 Repositories to a service creates a heavily allocated constructor.
*   **Testability:** Perfect. You can write hundreds of Unit Tests for `CancelOrderService` simply by passing a mocked `IOrderRepository` that returns in-memory C# `Order` objects. Your business tests run in 0.1 milliseconds.
*   **Abstraction Leaks:** Achieving a "pure" Repository in C# is hard. Do you return an `IReadOnlyList<T>`? An `IEnumerable<T>`? The moment you expose `IQueryable<T>`, you have leaked the database (because IQueryable compiles to SQL at the caller site). If you expose `Specification<T>`, you are bridging the gap, but it still hints at underlying database technology.

⸻

### 6. WHERE THIS EXISTS IN REAL .NET

⸻

This pattern is the subject of intense debate in the .NET community, primarily because Microsoft’s ORM is so powerful.

*   **`DbContext` in Entity Framework Core:** Microsoft explicitly states that `DbContext` *is* a combination of the Unit of Work and Repository patterns. `DbSet<T>` is effectively a generic repository out-of-the-box. This is why building a "Generic Repository Wrapper" (`class Repository<T> { _dbContext.Set<T>() }`) is widely mocked by Senior Developers—it adds an abstraction over an abstraction for zero gain.
*   **Custom / Tailored Repositories:** The pattern shines when it is *not* generic. You implement `IUserRepository` to isolate the messy logic (Dapper queries, Redis caching, complex EF Core multi-table joins) entirely away from your Clean Architecture Application layer.
*   **Azure Cosmos DB SDK / MongoDB C# Driver:** When migrating from SQL to NoSQL, if your application was tightly coupled to `DbContext`, the rewrite takes months. If you used `IOrderRepository`, you simply write a new `CosmosOrderRepository` implementation and change one line in `Program.cs`.

⸻

### 7. INTERVIEW LENS (60-SECOND EXPLANATION)

⸻

**The 60-Second Explanation:**
"The Repository pattern acts as an in-memory collection-like interface that mediates between the domain and the data mapping layers. It isolates Application and Domain code from the specific persistence mechanism (like Entity Framework Core or Dapper). A common trap in .NET is creating 'Generic Repositories' that merely wrap `DbSet<T>` and expose `IQueryable`—this is a leaky abstraction that provides zero value because the caller still authors database queries. Instead, a true Repository in a Domain-Driven Design context is purpose-built per Aggregate (e.g., `IOrderRepository`). It hides complex `.Include()` logic, eager-loads completely valid object graphs for business rule execution, and drastically improves unit testability by allowing us to completely mock the database out of our Application Services."

**Typical Follow-Up Questions:**
*   *"Is Entity Framework already a Repository? Why build one?"*
    *   **Answer:** Yes, `DbSet<T>` is a generic repository. We build custom repositories (like `IOrderRepository`) *not* to abstract the basic CRUD, but to **hide** domain-specific data access complexities (like Tenant IDs, global filters, and complex graph `.Includes()`) and to break the physical package dependency on `Microsoft.EntityFrameworkCore` in our core domain assembly.
*   *"What is the difference between Repository and Unit of Work?"*
    *   **Answer:** A Repository manages a single type of Aggregate (e.g., Orders). The Unit of Work manages the overarching transaction. You might use `OrderRepo` and `CustomerRepo` to stage changes in memory, but you call `.SaveChanges()` on the `IUnitOfWork` to commit them all atomically to the database.
*   *"Why is the Repository pattern bad for reading data?"*
    *   **Answer:** Because a strict Repository is designed to enforce business invariants, it always returns fully populated, tracking objects (Aggregate Roots). If you just want to populate a grid with 'CustomerName' and 'OrderDate', fetching the entire object graph via the repository causes massive SQL over-fetching and memory bloat. This is why we split architectures using CQRS—Repositories for Writes, Dapper/Projections for Reads.
