# Unit of Work Pattern in .NET Backend Systems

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

**Business Problem: Atomic "Customer Onboarding" Workflow**

You are building a B2B SaaS platform. When a new company signs up (`TenantOnboardingService`), you must execute three distinct, critical data operations:
1.  **Create the Tenant:** Insert a record into the `Tenants` table.
2.  **Create the Admin User:** Insert the initial user into the `Users` table and link them to the new Tenant.
3.  **Allocate Subscription Credits:** Insert a starting balance of 500 API credits into the `Wallets` table.

These three operations span three different Domain Aggregates (Tenant, Identity, Billing). Therefore, they are managed by three distinct Repositories (`ITenantRepository`, `IUserRepository`, `IWalletRepository`). 

However, this entire onboarding workflow must be **Atomic**. If the `Users` insertion succeeds but the `Wallets` network request times out, the database is in a corrupted state (a user with no billing wallet). All three database operations must succeed together, or fail and roll back entirely. The Application layer needs a way to orchestrate multiple repository writes within a single, unified database transaction.

⸻

### 2. THE CODE SMELL / PROBLEM SHAPE

⸻

The classic mistake is allowing individual repositories to manage their own transactions (e.g., calling `.SaveChanges()` inside the Repository method), resulting in partial failures and corrupted relational data.

**The "Partial Failure / Fractured Transaction" Approach:**

```csharp
// SMELL 1: The Repositories manage their own transactions!
public class TenantRepository : ITenantRepository
{
    public async Task AddAsync(Tenant tenant)
    {
        _dbContext.Tenants.Add(tenant);
        // Terrible: Committing the transaction inside the repo!
        await _dbContext.SaveChangesAsync(); 
    }
}

// Inside the Application Service
public class TenantOnboardingService
{
    private readonly ITenantRepository _tenantRepo;
    private readonly IUserRepository _userRepo;
    private readonly IWalletRepository _walletRepo;

    public TenantOnboardingService(...) { /* DI Setup */ }

    public async Task OnboardCustomerAsync(OnboardingRequest request)
    {
        var tenant = new Tenant(request.CompanyName);
        var user = new User(request.AdminEmail, tenant.Id);
        var wallet = new Wallet(tenant.Id, 500);

        // SMELL 2: Fractured Data Integrity
        // If getting to Wallet throws a DB Unique Constraint Exception, 
        // the Tenant and User were ALREADY physically committed to the database!
        await _tenantRepo.AddAsync(tenant);    // Saves to DB
        await _userRepo.AddAsync(user);        // Saves to DB
        await _walletRepo.AddAsync(wallet);    // THROWS EXCEPTION -> Corrupted State!
    }
}
```

**Why it works initially:** 
When your app is simple and you only ever update one Aggregate at a time, hiding `.SaveChanges()` inside the repository is wonderfully convenient.

**Why it becomes a maintenance nightmare:**
*   **Data Corruption (Lack of ACID compliance):** The system suffers from terrible "partial successes". You will spend hours manually cleaning up orphaned database rows.
*   **Performance Death (The N+1 Commit):** Calling `.SaveChanges()` three times requires three separate physical network round-trips to SQL Server, slowing down the API request immensely.
*   **Context Passing Hell:** Attempting to fix this without a Unit of Work usually results in developers manually opening a `SqlTransaction` in the Controller and frantically passing it as an argument down through 5 layers of method parameters.

⸻

### 3. PATTERN RECOGNITION TRIGGERS

⸻

**Mental signals that scream "Use the Unit of Work Pattern":**
*   "I have to update three different SQL tables, and if any of them fail, I need them all to roll back."
*   "I'm passing `IDbTransaction` or `SqlTransaction` explicitly through method arguments just so my repositories can share it."
*   "My repositories are calling `.SaveChanges()` internally, and now I can't compose them."
*   "I want to batch 50 database INSERTS into a single network round-trip for performance."

**Keywords in Requirements:**
*   "Atomic operation"
*   "Transaction boundary"
*   "All-or-nothing"
*   "Batch saving"

**When NOT to use it:**
*   **Creating an abstraction over Entity Framework Core without extending it.** EF Core's `DbContext` *is* a fully realized Unit of Work. Creating an `IUnitOfWork` interface that literally just exposes `Task CommitAsync() => _context.SaveChangesAsync()` is a heavily debated anti-pattern if done mindlessly. Only create an explicit `IUnitOfWork` if you need to decouple from EF Core, support Domain Event dispatching during the commit phase, or coordinate distributed transactions.
*   **NoSQL Databases:** Unit of Work heavily implies relational ACID transactions. In Document databases (like CosmosDB without transaction batches or MongoDB), transactions are inherently boundary-scoped to a single Document. The pattern loses its primary meaning here.

⸻

### 4. REFACTORED DESIGN (REALISTIC C#)

⸻

We will implement standard `IUnitOfWork` that coordinates the `DbContext` transaction boundary, ensuring repositories only *stage* changes in memory, while the Application Service acts as the orchestrator to physically commit them as one atomic block.

**1. The Interfaces (Core Domain):**
```csharp
// Repositories ONLY stage changes. They never commit.
public interface ITenantRepository { void Add(Tenant tenant); }
public interface IUserRepository { void Add(User user); }
public interface IWalletRepository { void Add(Wallet wallet); }

public interface IUnitOfWork
{
    // The explicit transaction boundary
    Task<int> SaveChangesAsync(CancellationToken ct = default);
}
```

**2. The Implementation (Infrastructure Layer):**
Notice how the repositories simply add to the tracked graph.

```csharp
public class EfTenantRepository : ITenantRepository
{
    private readonly AppDbContext _context;
    public EfTenantRepository(AppDbContext context) => _context = context;
    
    // NO SaveChanges() here!
    public void Add(Tenant tenant) => _context.Tenants.Add(tenant);
}

// The UoW explicitly wraps the DbContext's save capabilities.
public class UnitOfWork : IUnitOfWork
{
    private readonly AppDbContext _context;

    public UnitOfWork(AppDbContext context)
    {
        _context = context;
    }

    public async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        // Bonus: A real production UoW often dispatches Domain Events here!
        await DispatchDomainEventsAsync();

        // This single call wraps everything into a single SQL Transaction 
        // and a single network round-trip batch.
        return await _context.SaveChangesAsync(ct);
    }

    private async Task DispatchDomainEventsAsync() { /* MediatR logic */ }
}
```

**3. The Cleaned Application Service:**
The service dictates the boundary of the transaction. It reads beautifully.

```csharp
public class TenantOnboardingService
{
    private readonly ITenantRepository _tenantRepo;
    private readonly IUserRepository _userRepo;
    private readonly IWalletRepository _walletRepo;
    private readonly IUnitOfWork _uow; // Explicit UoW Injection

    public TenantOnboardingService(
        ITenantRepository tenantRepo, 
        IUserRepository userRepo, 
        IWalletRepository walletRepo,
        IUnitOfWork uow)
    {
        // DI Setup...
    }

    public async Task OnboardCustomerAsync(OnboardingRequest request)
    {
        var tenant = new Tenant(request.CompanyName);
        var user = new User(request.AdminEmail, tenant.Id);
        var wallet = new Wallet(tenant.Id, 500);

        // 1. Stage all changes in memory across multiple aggregates.
        // Even if Wallet throws a domain exception during instantiation, 
        // the database is unharmed because nothing has been sent yet.
        _tenantRepo.Add(tenant);
        _userRepo.Add(user);
        _walletRepo.Add(wallet);

        // 2. The Atomic Commit
        // If this fails, the DbContext aborts the entire transaction.
        await _uow.SaveChangesAsync();
    }
}
```

⸻

### 5. PERFORMANCE & TRADE-OFF ANALYSIS

⸻

*   **Atomic Data Integrity:** Massive architectural improvement. Eliminates "partial successes" and corrupted relational states safely.
*   **Network Performance:** Combines what used to be three separate `INSERT` statements into a single batched SQL command sent over one TCP/IP round trip, massively reducing database latency.
*   **Memory Footprint:** The `DbContext` holds all staged entities (Tenant, User, Wallet) in its `ChangeTracker` RAM until `SaveChangesAsync()` is called. If you stage 50,000 entities in a single Unit of Work, you will likely cause an OutOfMemoryException. (For massive batches, use specialized `SqlBulkCopy` tools, not UoW).
*   **The "Double UoW" Debate:** Because Microsoft designed EF Core `DbContext` to intrinsically *be* a Unit of Work, creating your own `IUnitOfWork` interface that just forwards to `_context.SaveChangesAsync()` is often criticized as redundant boilerplate. The counter-argument (and why Senior Developers use it) is that `IUnitOfWork` acts as a seam to mock database commits away from application logic, and serves as the perfect injection point to dispatch MediatR Domain Events *before* the SQL commit.

⸻

### 6. WHERE THIS EXISTS IN REAL .NET

⸻

The Unit of Work is natively baked into almost all data-access technologies in the .NET ecosystem:

*   **Entity Framework Core (`DbContext`):** As stated, `DbContext` is a textbook Unit of Work. It tracks changes in-memory via the `ChangeTracker` and atomically writes them all to the database when `SaveChanges()` is called.
*   **Dapper with `SqlTransaction`:** When writing raw ADO.NET/Dapper, opening a `using var transaction = connection.BeginTransaction();`, executing multiple `connection.Execute()` calls, and finally calling `transaction.Commit();` is the pure, raw form of the Unit of Work.
*   **NServiceBus & MassTransit (Outbox Pattern):** Message brokers implement highly sophisticated Units of Work. When a consumer receives a message, the framework opens a "Transaction Boundary." If your consumer logic completes without an exception, it atomically shifts the message off the queue AND saves your database changes. If your code throws, the message is returned to the queue and the DB rolls back.

⸻

### 7. INTERVIEW LENS (60-SECOND EXPLANATION)

⸻

**The 60-Second Explanation:**
"The Unit of Work pattern coordinates multiple data-access operations into a single, atomic transaction boundary. It prevents data corruption by ensuring that if an Application Service modifies three different Repositories, they all succeed or fail together as a single unit. In .NET, EF Core's `DbContext` intrinsically implements this pattern via its Change Tracker and `SaveChanges` method. We explicitly define an `IUnitOfWork` interface in our Clean Architecture not to duplicate EF Core, but rather to invert dependencies—it allows our core application services to orchestrate database commits and dispatch Domain Events without ever referencing the `Microsoft.EntityFrameworkCore` package directly."

**Typical Follow-Up Questions:**
*   *"If EF Core is already a Unit of Work, why do we create an `IUnitOfWork` interface?"*
    *   **Answer:** Two reasons: 1) To adhere to the Dependency Inversion Principle, keeping `Microsoft.EntityFrameworkCore` out of the Core Domain. 2) To implement 'pre-commit' hooks, like looping through entities, plucking off Domain Events they generated, and publishing them via MediatR directly before hitting the database.
*   *"How does Unit of Work relate to the Repository pattern?"*
    *   **Answer:** They are siblings. A Repository manages fetching and staging state for a single Aggregate Root (like Orders). The Unit of Work manages the overarching transaction across *multiple* Repositories, finalizing the staged memory into persistent storage.
*   *"What happens if an external HTTP POST to Stripe is inside your Unit of Work?"*
    *   **Answer:** This is a deadly anti-pattern! Never put external network calls inside a Database Transaction. If Stripe takes 5 seconds to respond, you lock database tables for 5 seconds. To solve this, you use the **Transactional Outbox Pattern**—the Unit of Work saves the Domain state AND an "Intent to charge Stripe" message to the database atomically, and a background worker handles the 5-second API call later.
