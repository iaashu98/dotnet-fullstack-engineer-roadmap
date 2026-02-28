# Part 4 — EF Core Deep Dive

> **Rapid Fire .NET Core Interview Handbook — Senior Backend Engineer (6 YOE)**
> This is the most interview-critical section. EF Core questions dominate senior .NET backend interviews.

---

## Question 26: What Is EF Core Really?

### 🔹 What
EF Core is an **ORM (Object-Relational Mapper)** — it maps C# objects to database tables and translates LINQ queries to SQL. Under the hood, it's three systems working together:

1. **Query Pipeline** — Translates LINQ expressions into SQL, executes them, materializes results into C# objects.
2. **Change Tracker** — Tracks modifications to entities loaded from the database. Knows which properties changed, which entities were added/deleted.
3. **SaveChanges Pipeline** — Reads the change tracker, generates INSERT/UPDATE/DELETE SQL, executes within a transaction.

Mental model: **DbContext = Unit of Work + Repository + Change Tracker**.

### 🔹 Why
Without an ORM, you write raw SQL, manually map results to objects, and manage transactions yourself. EF Core automates this while preserving the ability to drop to raw SQL when needed.

### 🔹 Common Interview Traps

1. **"EF Core is slow"** — Not inherently. Poorly written LINQ (N+1, client evaluation, over-tracking) is slow. Well-tuned EF Core is comparable to Dapper for most workloads.
2. **"EF Core generates bad SQL"** — Modern EF Core (7/8) generates efficient SQL. Check the generated SQL with `ToQueryString()` or logging.
3. **"EF Core is just an ORM"** — It's also a migration system, a change tracker, and includes interceptors, query filters, value converters, and more.

---

## Question 27: DbContext Lifecycle

### 🔹 What
`DbContext` is the primary class for interacting with EF Core. It should be **Scoped** (one per request/operation), NOT Singleton, NOT Transient.

### 🔹 Why

| Lifetime | Problem |
|----------|---------|
| Singleton | NOT thread-safe. Shared across requests = corrupted data, race conditions. Change tracker grows forever = memory leak. |
| Transient | Each injection gets a new instance. Two services in the same request get different DbContexts = can't share a transaction. |
| **Scoped** | One instance per request. All services in the request share the same DbContext = same transaction, same tracked entities. ✅ |

### 🔹 How

```csharp
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));
// Registered as Scoped by default

// In background services — create your own scope
using var scope = _scopeFactory.CreateScope();
var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
```

### 🔹 Common Interview Traps

1. **"AddDbContext registers as Transient"** — No. Scoped by default.
2. **"One DbContext for the entire app"** — Memory leak, concurrency issues. One per request.
3. **"Dispose DbContext manually in controllers"** — No. The DI container disposes it when the scope (request) ends.

---

## Question 28: Change Tracker Internals

### 🔹 What
The change tracker monitors the state of every entity loaded by the DbContext. Each tracked entity is in one of five states:

| State | Meaning | SaveChanges Action |
|-------|---------|-------------------|
| **Unchanged** | Loaded from DB, not modified | Nothing |
| **Modified** | Property value changed | UPDATE |
| **Added** | New entity, not in DB | INSERT |
| **Deleted** | Marked for deletion | DELETE |
| **Detached** | Not tracked by this context | Nothing |

### 🔹 How
When you load an entity, EF stores a **snapshot** of its original values. When `SaveChanges()` is called, EF compares current values to the snapshot. Any differences = `Modified` state.

```csharp
var order = await db.Orders.FindAsync(1);
// State: Unchanged
// EF stored a snapshot of all property values

order.Status = OrderStatus.Shipped;
// State: Modified (EF compares current vs snapshot)

await db.SaveChangesAsync();
// EF generates: UPDATE Orders SET Status = 'Shipped' WHERE Id = 1
// State: back to Unchanged
```

### 🔹 When — Performance Impact
The change tracker adds overhead:
- **Snapshot creation** on every entity load.
- **Comparison** on SaveChanges.
- **Memory** for tracked entities.

For **read-only queries**, disable tracking:
```csharp
var orders = await db.Orders
    .AsNoTracking()           // No snapshots, no change tracking
    .Where(o => o.Status == "active")
    .ToListAsync();
// 15-25% faster for read-heavy workloads
```

### 🔹 Common Interview Traps

1. **"AsNoTracking makes queries faster"** — For reads, yes (no snapshot overhead). But you can't call `SaveChanges()` on untracked entities without reattaching them.
2. **"Change tracker detects navigation property changes"** — It tracks scalar properties. For relationship changes (adding/removing from collections), EF detects via the collection's change notification.
3. **"DetectChanges is cheap"** — It compares every tracked entity's current values vs snapshot. With 10,000 tracked entities, this is expensive. Call `SaveChanges()` in smaller batches.

---

## Question 29: Query Pipeline — LINQ → Expression Tree → SQL

### 🔹 What
EF Core's query pipeline translates LINQ method calls into SQL:

```
C# LINQ → Expression Tree → Query Compilation → SQL Generation → ADO.NET Execution → Materialization
```

1. **LINQ methods** (`Where`, `Select`, `Include`) build an **Expression Tree** (a data structure representing the query, not executable code).
2. EF Core's **query compiler** walks the expression tree and translates nodes into SQL.
3. The SQL is sent to the database via **ADO.NET** (Npgsql for PostgreSQL, SqlClient for SQL Server).
4. Results are **materialized** — DataReader rows mapped to C# objects.

### 🔹 Why
LINQ provides compile-time type safety and intellisense. The expression tree allows EF Core to inspect the query structure and generate optimized SQL for the target database.

### 🔹 How — Client Evaluation

If EF Core can't translate a LINQ operation to SQL, it may evaluate it in memory (client evaluation). This pulls ALL matching rows into memory and filters them in C#.

```csharp
// ❌ Client evaluation — EF can't translate MyCustomMethod to SQL
var orders = await db.Orders
    .Where(o => MyCustomMethod(o.Status))
    .ToListAsync();
// EF loads ALL orders into memory, then filters in C# — TERRIBLE for 1M rows

// ✅ Server evaluation — everything translates to SQL
var orders = await db.Orders
    .Where(o => o.Status == "active" && o.Total > 100)
    .ToListAsync();
// SELECT * FROM Orders WHERE Status = 'active' AND Total > 100
```

EF Core 3+ throws by default for queries with client evaluation (except for the final `Select`). This prevents accidental full table scans.

### 🔹 Common Interview Traps

1. **"All LINQ translates to SQL"** — No. Only operations EF knows how to translate. Custom methods, unsupported string operations, and complex expressions may cause client evaluation.
2. **"ToList() runs on the server"** — `ToList()` triggers execution. The query UP TO that point runs on the server. But if you call `ToList()` early and then filter, you're filtering in memory.

---

## Question 30: Compiled Queries

### 🔹 What
Compiled queries cache the query compilation step (expression tree → SQL). For hot-path queries executed frequently, this eliminates the overhead of re-compiling the expression tree on every call.

### 🔹 When
Use for:
- Queries executed thousands of times (API endpoints called frequently).
- Simple, parameterized queries where compilation overhead is noticeable.

Don't bother for:
- One-off or infrequent queries.
- Complex dynamic queries (where the shape changes per call).

### 🔹 Example

```csharp
// Compiled query — static field, compiled once
private static readonly Func<AppDbContext, int, Task<Order?>> GetOrderById =
    EF.CompileAsyncQuery((AppDbContext db, int id) =>
        db.Orders
            .Include(o => o.Items)
            .FirstOrDefault(o => o.Id == id));

// Usage
var order = await GetOrderById(dbContext, orderId);
// Skips expression tree compilation — directly generates SQL from cache
```

### 🔹 Common Interview Traps

1. **"EF Core doesn't cache queries at all"** — It does have an implicit query cache (for non-compiled queries). But the cache lookup has overhead. `EF.CompileQuery` eliminates even that.
2. **"Compiled queries work with dynamic filters"** — No. The query shape must be fixed. Parameters can change, structure can't.

---

## Question 31: Include vs ThenInclude — Eager Loading

### 🔹 What
Eager loading fetches related data in the same query using JOINs or additional queries.

```csharp
// Include — first-level navigation
var order = await db.Orders
    .Include(o => o.Customer)
    .Include(o => o.Items)
    .FirstOrDefaultAsync(o => o.Id == id);
// Generates JOIN to Customers and Items tables

// ThenInclude — nested navigation
var order = await db.Orders
    .Include(o => o.Items)
        .ThenInclude(i => i.Product)
            .ThenInclude(p => p.Category)
    .FirstOrDefaultAsync(o => o.Id == id);
// Generates JOINs: Orders → Items → Products → Categories
```

### 🔹 When
**Use Include for:** Data you always display together (order + items, user + roles).
**Be careful with:** Deep nesting (3+ levels = cartesian explosion), large collections.

### 🔹 How — Cartesian Explosion

```csharp
// ❌ Cartesian explosion — multiple collection includes
var order = await db.Orders
    .Include(o => o.Items)       // 50 items
    .Include(o => o.Payments)    // 3 payments
    .Include(o => o.AuditLogs)   // 100 logs
    .FirstOrDefaultAsync(o => o.Id == id);
// SQL returns 50 * 3 * 100 = 15,000 rows (cross product!)

// ✅ Fix: Split queries
var order = await db.Orders
    .Include(o => o.Items)
    .Include(o => o.Payments)
    .Include(o => o.AuditLogs)
    .AsSplitQuery()  // Executes as separate queries, no cartesian product
    .FirstOrDefaultAsync(o => o.Id == id);
// 4 separate queries, each returns only its own rows
```

### 🔹 Common Interview Traps

1. **"Include always uses JOIN"** — By default yes. `AsSplitQuery()` uses separate queries.
2. **"More Includes = better"** — More Includes = larger result set, more memory, slower query. Only include what you need.
3. **"Lazy loading is better than eager loading"** — Lazy loading causes N+1 problems. Explicit eager loading is predictable and debuggable.

---

## Question 32: N+1 Problem

### 🔹 What
The N+1 problem occurs when you load a list of N entities and then access a navigation property on each — triggering N additional database queries.

```csharp
// ❌ N+1: 1 query for orders + N queries for each order's items
var orders = await db.Orders.ToListAsync(); // 1 query

foreach (var order in orders)
{
    var items = order.Items; // Each access = 1 query (lazy loading)
    // If 100 orders → 101 total queries
}

// ✅ Fix: Eager load
var orders = await db.Orders
    .Include(o => o.Items)
    .ToListAsync(); // 1 query with JOIN
```

### 🔹 How — Detection
- Enable EF Core logging (`options.LogTo(Console.WriteLine)`).
- Look for repeated queries with the same structure but different parameters.
- Use MiniProfiler or EF Core interceptors to count queries per request.

### 🔹 Common Interview Traps

1. **"N+1 only happens with lazy loading"** — It also happens with explicit loading in loops or when serializing entities with navigation properties.
2. **"Always use Include to avoid N+1"** — Over-including causes cartesian explosion. Use `Select` projections for the best performance.

---

## Question 33: Tracking vs NoTracking

### 🔹 What

| Mode | Change Detection | SaveChanges | Performance | Use Case |
|------|-----------------|------------|------------|----------|
| **Tracking** (default) | ✅ Snapshots stored | ✅ Works | Slower | Write operations |
| **NoTracking** | ❌ No snapshots | ❌ Can't save | Faster | Read-only queries |
| **NoTrackingWithIdentityResolution** | ❌ No snapshots but deduplicates | ❌ Can't save | Middle | Reads with JOINs that return duplicate entities |

### 🔹 Example

```csharp
// Global default for read-heavy DbContexts
protected override void OnConfiguring(DbContextOptionsBuilder options)
{
    options.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
}

// Per-query override
var order = await db.Orders
    .AsTracking() // Override global NoTracking for this specific query
    .FirstOrDefaultAsync(o => o.Id == id);
order.Status = OrderStatus.Shipped;
await db.SaveChangesAsync(); // Works because we tracked this entity
```

### 🔹 Common Interview Traps

1. **"NoTracking entities can't be saved"** — Correct. You must re-attach: `db.Attach(entity); db.Entry(entity).State = EntityState.Modified;`
2. **"NoTracking deduplicates entities"** — No. If a JOIN returns the same entity multiple times, you get duplicate objects. Use `AsNoTrackingWithIdentityResolution()` for deduplication without full tracking.

---

## Question 34: Transactions & SaveChanges Internals

### 🔹 What
`SaveChanges()` wraps all changes in a **single database transaction** by default. Either all changes commit or all roll back.

### 🔹 How
1. `DetectChanges()` — Compares current values to snapshots for all tracked entities.
2. Generate SQL — INSERT/UPDATE/DELETE based on entity states.
3. Open transaction (if not already in one).
4. Execute SQL commands.
5. Commit transaction.
6. Update entity states (all become `Unchanged`).

### 🔹 When — Explicit Transactions

```csharp
// When you need multiple SaveChanges in one atomic operation
using var transaction = await db.Database.BeginTransactionAsync();

try
{
    var order = new Order { CustomerId = 1, Total = 500 };
    db.Orders.Add(order);
    await db.SaveChangesAsync(); // Order gets its Id

    var payment = new Payment { OrderId = order.Id, Amount = 500 };
    db.Payments.Add(payment);
    await db.SaveChangesAsync(); // Payment created

    await transaction.CommitAsync();
}
catch
{
    await transaction.RollbackAsync(); // Both SaveChanges rolled back
    throw;
}
```

### 🔹 Common Interview Traps

1. **"SaveChanges doesn't use transactions"** — It does, implicitly. Every `SaveChanges` call = one transaction.
2. **"Multiple SaveChanges in one request = multiple transactions"** — Yes, unless you use explicit `BeginTransaction()`. Multiple independent transactions = partial commits possible.

---

## Question 35: Concurrency Control — RowVersion & Optimistic Concurrency

### 🔹 What
**Optimistic concurrency** assumes conflicts are rare. Two users can load the same entity simultaneously. On save, EF checks if the row was modified by someone else. If yes, it throws `DbUpdateConcurrencyException`.

**RowVersion** — An automatically-incremented `byte[]` column (`rowversion` in SQL Server, `xmin` in PostgreSQL) that changes on every UPDATE.

### 🔹 How

```csharp
public class Order
{
    public int Id { get; set; }
    public decimal Total { get; set; }

    [Timestamp] // Concurrency token
    public byte[] RowVersion { get; set; } = null!;
}

// EF generates:
// UPDATE Orders SET Total = @new WHERE Id = @id AND RowVersion = @original
// If 0 rows affected → someone else changed it → DbUpdateConcurrencyException
```

```csharp
// Handling the conflict
try
{
    order.Total = newTotal;
    await db.SaveChangesAsync();
}
catch (DbUpdateConcurrencyException ex)
{
    var entry = ex.Entries.Single();
    var dbValues = await entry.GetDatabaseValuesAsync();

    if (dbValues == null)
    {
        // Entity was deleted by another user
        throw new NotFoundException("Order was deleted");
    }

    // Option 1: Database wins — discard user's changes
    entry.OriginalValues.SetValues(dbValues);

    // Option 2: Client wins — overwrite database
    entry.OriginalValues.SetValues(dbValues); // Update RowVersion
    await db.SaveChangesAsync();              // Retry with new RowVersion

    // Option 3: Merge — combine changes
}
```

### 🔹 Common Interview Traps

1. **"Optimistic concurrency locks the row"** — No. There are no locks. It's a check-on-save pattern. The row is free for concurrent reads.
2. **"Pessimistic locking is better"** — For high-contention scenarios yes. But it blocks threads and doesn't scale. Optimistic concurrency is the default for web APIs.

---

## Question 36: Indexes, Performance Tuning & DbContext Pooling

### 🔹 What
**Indexes** — Critical for query performance. EF Core creates indexes on primary keys and foreign keys by default. You must manually add indexes for filtered/sorted columns.

**DbContext Pooling** — Reuses DbContext instances instead of creating new ones per request, reducing allocation overhead.

### 🔹 Example

```csharp
// Index via Fluent API
modelBuilder.Entity<Order>(entity =>
{
    entity.HasIndex(o => o.CustomerId);                        // Single column
    entity.HasIndex(o => new { o.Status, o.CreatedAt });       // Composite index
    entity.HasIndex(o => o.OrderNumber).IsUnique();            // Unique index
    entity.HasIndex(o => o.Email).HasFilter("[IsDeleted] = 0"); // Filtered index (SQL Server)
});

// DbContext pooling — reduced GC pressure
builder.Services.AddDbContextPool<AppDbContext>(options =>
    options.UseNpgsql(connectionString),
    poolSize: 128 // Default: 1024
);
// Reuses DbContext instances: reset state instead of allocating new objects
// ~23% throughput improvement under load
```

### 🔹 Common Interview Traps

1. **"EF creates indexes on all columns"** — No. Only PKs and FKs. Add indexes for columns used in `WHERE`, `ORDER BY`, `JOIN`.
2. **"DbContext pooling is always better"** — Pooled contexts have restrictions: no constructor injection of Scoped services directly. Use `OnConfiguring` or factory overloads.
3. **"More indexes = better"** — Each index slows down INSERTs/UPDATEs (index maintenance). Only index columns that are queried frequently.

---

## Question 37: Global Query Filters & Soft Delete

### 🔹 What
Global query filters automatically apply a `WHERE` clause to every query for an entity type. Perfect for soft delete and multi-tenancy.

### 🔹 Example

```csharp
// Soft delete with global query filter
public class Order
{
    public int Id { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
}

// In DbContext OnModelCreating
modelBuilder.Entity<Order>().HasQueryFilter(o => !o.IsDeleted);
// Every query automatically adds: WHERE IsDeleted = 0

// Soft delete implementation
public async Task SoftDeleteAsync(int orderId)
{
    var order = await db.Orders.FindAsync(orderId);
    order!.IsDeleted = true;
    order.DeletedAt = DateTime.UtcNow;
    await db.SaveChangesAsync();
    // Entity stays in database but is invisible to all queries
}

// Bypass filter when needed (admin view)
var allOrders = await db.Orders
    .IgnoreQueryFilters()
    .ToListAsync();

// Multi-tenancy filter
modelBuilder.Entity<Order>().HasQueryFilter(o => o.TenantId == _currentTenantId);
```

### 🔹 Common Interview Traps

1. **"Global filters apply to Include"** — Yes. If `Order` has a filter, `Include(c => c.Orders)` also applies the filter.
2. **"IgnoreQueryFilters is free"** — It bypasses ALL filters on the entity. If you have both soft-delete and multi-tenancy filters, both are removed. Be careful.
3. **"Soft delete is always the right choice"** — It complicates unique constraints, reporting, and query performance (filtered indexes needed). Hard delete with an audit log is often simpler.

---

## Question 38: Interceptors, Shadow Properties, Value Converters

### 🔹 What

**Interceptors** — Hook into EF Core's pipeline (before/after SaveChanges, before/after query execution). Useful for audit logging, soft delete automation, and query modification.

**Shadow Properties** — Properties that exist in the EF model but NOT in the C# class. Useful for metadata (CreatedAt, ModifiedBy) without polluting domain classes.

**Value Converters** — Convert property values between .NET types and database types. Useful for enums, custom types, encryption.

### 🔹 Example

```csharp
// Interceptor: auto-set audit fields on every save
public class AuditInterceptor : SaveChangesInterceptor
{
    private readonly ICurrentUserService _currentUser;

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct)
    {
        var context = eventData.Context!;
        foreach (var entry in context.ChangeTracker.Entries<IAuditable>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = DateTime.UtcNow;
                entry.Entity.CreatedBy = _currentUser.UserId;
            }
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.ModifiedAt = DateTime.UtcNow;
                entry.Entity.ModifiedBy = _currentUser.UserId;
            }
        }
        return base.SavingChangesAsync(eventData, result, ct);
    }
}

// Shadow property — metadata without cluttering domain model
modelBuilder.Entity<Order>().Property<DateTime>("LastModified");
// Accessed via: db.Entry(order).Property("LastModified").CurrentValue = DateTime.UtcNow;

// Value converter — store enum as string in database
modelBuilder.Entity<Order>()
    .Property(o => o.Status)
    .HasConversion<string>(); // OrderStatus.Active → "Active" in DB

// Custom converter — encrypt sensitive data
var encryptionConverter = new ValueConverter<string, string>(
    v => Encrypt(v),     // Writing to DB
    v => Decrypt(v));    // Reading from DB
modelBuilder.Entity<Customer>().Property(c => c.SSN).HasConversion(encryptionConverter);
```

### 🔹 Common Interview Traps

1. **"Interceptors are like middleware"** — Conceptually similar, but they operate within EF Core's pipeline (database operations), not the HTTP pipeline.
2. **"Value converters affect query translation"** — The database sees the converted value. `Where(o => o.Status == OrderStatus.Active)` generates `WHERE Status = 'Active'` if you use a string converter.
