# Section 4: Entity Framework Core

> **Part 5 of 8** — .NET Core Fundamentals Interview Guide
> For Senior .NET Developers preparing for top-tier product company interviews

---

## BASIC

---

### Q1. What is Change Tracking and how does it work?

Change tracking is EF Core's mechanism for detecting what has changed in your entities between when they were loaded and when you call `SaveChanges()`.

**Entity states:**

| State | Meaning | SaveChanges action |
|-------|---------|-------------------|
| `Unchanged` | Loaded from DB, not modified | Nothing |
| `Added` | New entity, not yet in DB | INSERT |
| `Modified` | Loaded from DB, property changed | UPDATE |
| `Deleted` | Marked for deletion | DELETE |
| `Detached` | Not tracked by the context | Nothing |

**How tracking works internally:**

When you query entities (without `AsNoTracking()`), EF Core:
1. Creates a **snapshot** of every tracked entity's property values
2. Stores these snapshots in the `ChangeTracker`
3. On `SaveChanges()`, compares current property values against snapshots
4. Generates SQL only for properties that actually changed

```csharp
var order = await _context.Orders.FindAsync(orderId);
// State: Unchanged — snapshot taken

order.Status = "Shipped";
// State: Modified — detected on SaveChanges via snapshot comparison

await _context.SaveChangesAsync();
// SQL: UPDATE Orders SET Status = 'Shipped' WHERE Id = @orderId
// ONLY Status column is updated, not all columns
```

**Snapshot detection vs Notification:**

EF Core uses **snapshot change detection** by default — it compares original snapshot with current values when `DetectChanges()` is called (automatically during `SaveChanges()`). This means:

- No proxy classes needed (unlike EF6 lazy loading proxies)
- Works with any POCO class
- Cost: O(n) comparison of all tracked entity properties

**Common mistake:** Loading thousands of entities and expecting change tracking to be free. Each tracked entity has a snapshot. 10,000 entities = 10,000 snapshots + 10,000 comparisons on save. Use `AsNoTracking()` for read-only queries.

**Follow-up:** *"Can you manually control entity state?"*

```csharp
_context.Entry(entity).State = EntityState.Modified;  // force UPDATE
_context.Entry(entity).State = EntityState.Detached;   // stop tracking
```

---

### Q2. Explain `DbContext` lifecycle and best practices.

**DbContext is designed to be SHORT-LIVED** — one per unit of work (typically one per HTTP request in web apps).

**Why DbContext should be Scoped:**

1. **Change tracking accumulates** — A long-lived DbContext tracks every entity ever loaded. Memory grows unbounded.
2. **Stale data** — Tracked entities do not auto-refresh from the database. A singleton DbContext serves stale data.
3. **Thread safety** — DbContext is NOT thread-safe. Multiple concurrent requests sharing a DbContext causes data corruption.

```csharp
// CORRECT — Scoped lifetime (one per request)
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));

// WRONG — Singleton (shared across requests)
builder.Services.AddSingleton<AppDbContext>();  // data corruption!
```

**DbContext pooling (.NET 6+):**

```csharp
builder.Services.AddDbContextPool<AppDbContext>(options =>
    options.UseNpgsql(connectionString), poolSize: 128);
```

Pooling reuses DbContext instances instead of creating new ones. When a request completes:
- Change tracker is reset
- Context is returned to the pool
- Next request gets the same instance (cleaned)
- Avoids allocation/GC cost of creating new contexts (~40% faster for simple queries)

**Caveat:** Pooled contexts cannot have constructor dependencies beyond `DbContextOptions`. If your DbContext takes `ICurrentUser` in the constructor, pooling will not work.

**Common mistake:** Injecting DbContext into a Singleton service. The DbContext becomes a de facto singleton — stale data, memory leaks, thread-safety violations.

---

### Q3. What is `Tracking` vs `NoTracking`?

**Tracking query (default):**

```csharp
var orders = await _context.Orders.ToListAsync();
// EF Core creates snapshots, tracks all entities
// Subsequent changes to these objects are detected by SaveChanges
```

**No-tracking query:**

```csharp
var orders = await _context.Orders.AsNoTracking().ToListAsync();
// No snapshots, no change tracking
// Faster, less memory, but changes are NOT detected
```

**Performance comparison:**

```
Loading 10,000 entities:
  Tracking:    ~120ms, ~50MB memory (entities + snapshots)
  NoTracking:  ~70ms,  ~25MB memory (entities only)
```

**When to use each:**

| Scenario | Tracking? |
|----------|-----------|
| Read-only display (lists, reports) | `AsNoTracking()` |
| Read-then-update in same request | Tracking (default) |
| API GET endpoints | `AsNoTracking()` |
| Background batch processing | `AsNoTracking()` with manual attach |

**`AsNoTrackingWithIdentityResolution()`** — No change tracking, BUT resolves duplicate entities. If an Order references the same Customer twice (in different navigation properties), you get ONE Customer instance instead of two copies.

**Setting default tracking behavior:**

```csharp
protected override void OnConfiguring(DbContextOptionsBuilder options)
{
    options.UseQueryTrackingBehavior(QueryTrackingBehavior.NoTracking);
}
// Now all queries are NoTracking by default
// Use .AsTracking() explicitly when you need it
```

**Common mistake:** Using tracking for read-heavy scenarios. An API that serves 1000 requests/second displaying product lists creates 1000 × N snapshots unnecessarily.

---

### Q4. Explain Lazy Loading vs Eager Loading vs Explicit Loading.

These are three strategies for loading RELATED entities (navigation properties):

**Eager Loading (`Include`)** — Load related data IN THE SAME query:

```csharp
var orders = await _context.Orders
    .Include(o => o.Customer)
    .Include(o => o.OrderItems)
        .ThenInclude(oi => oi.Product)
    .ToListAsync();
// ONE query with JOINs — all data loaded at once
```

**Explicit Loading** — Load related data ON DEMAND with a separate query:

```csharp
var order = await _context.Orders.FindAsync(orderId);

// Separate query when you need the items
await _context.Entry(order)
    .Collection(o => o.OrderItems)
    .LoadAsync();
```

**Lazy Loading** — Automatically loads related data when you access the property:

```csharp
// Requires proxy setup
var order = await _context.Orders.FindAsync(orderId);
var items = order.OrderItems;  // triggers a SELECT query automatically
```

| Strategy | Queries | When data loads | Network trips |
|----------|---------|-----------------|---------------|
| Eager | 1 (with JOINs) | All at once | 1 |
| Explicit | N+1 (controlled) | When you ask | As needed |
| Lazy | N+1 (automatic) | When property accessed | Unpredictable |

**Why lazy loading is dangerous in production:**

The **N+1 problem**: Loading 100 orders and then accessing `order.Customer` for each triggers 100 separate database queries (1 for orders + 100 for customers). This is invisible in code — it looks like a simple property access.

```csharp
// LOOKS innocent
var orders = await _context.Orders.ToListAsync();
foreach (var order in orders)
{
    // HIDDEN: 1 SQL query per iteration
    Console.WriteLine(order.Customer.Name);
}
// 1 query for orders + 100 queries for customers = 101 queries!
```

**Best practice:** Use Eager Loading by default. Use Explicit Loading when you conditionally need related data. Avoid Lazy Loading in production services.

**Common mistake:** Not profiling queries. Use EF Core query logging to see exactly how many SQL queries each operation generates.

---

## INTERMEDIATE

---

### Q5. What is the N+1 problem and how do you solve it?

The N+1 problem occurs when you load N entities and then trigger 1 additional query for each entity to load related data.

**Detection:**

```csharp
// Generates N+1 queries
var customers = await _context.Customers.ToListAsync();  // 1 query
foreach (var customer in customers)
{
    var total = customer.Orders.Sum(o => o.Total);  // N queries
}
```

**Solutions:**

**1. Eager loading (best for known relationships):**

```csharp
var customers = await _context.Customers
    .Include(c => c.Orders)
    .ToListAsync();
// ONE query with JOIN
```

**2. Split query (for complex includes):**

```csharp
var customers = await _context.Customers
    .Include(c => c.Orders)
    .Include(c => c.Addresses)
    .AsSplitQuery()  // separate queries instead of massive JOIN
    .ToListAsync();
// 3 queries instead of 1 huge cartesian product
```

**3. Projection (best for read-only scenarios):**

```csharp
var customerSummaries = await _context.Customers
    .Select(c => new CustomerSummary
    {
        Name = c.Name,
        OrderCount = c.Orders.Count(),
        TotalSpent = c.Orders.Sum(o => o.Total)
    })
    .ToListAsync();
// ONE query, only the data you need, no tracking overhead
```

**When cartesian explosion happens:**

```csharp
// Each customer has 10 orders and 5 addresses
// Include both: 10 × 5 = 50 rows per customer (cartesian product)
.Include(c => c.Orders)
.Include(c => c.Addresses)
```

Use `.AsSplitQuery()` to avoid cartesian explosion — it runs 3 separate queries instead.

**Common mistake:** Not knowing your query count. Enable sensitive data logging in development:

```csharp
options.UseNpgsql(connectionString)
    .LogTo(Console.WriteLine, LogLevel.Information)
    .EnableSensitiveDataLogging();
```

---

### Q6. Explain migrations and how they work internally.

Migrations are EF Core's mechanism for evolving the database schema as your model changes.

**Workflow:**

```
1. Modify C# model (add property, change type, add entity)
2. dotnet ef migrations add AddOrderStatusColumn
3. EF Core compares current model with last migration snapshot
4. Generates a migration file with Up() and Down() methods
5. dotnet ef database update
6. Executes the SQL against the database
```

**What gets generated:**

```csharp
public partial class AddOrderStatusColumn : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "Status",
            table: "Orders",
            type: "character varying(50)",
            maxLength: 50,
            nullable: false,
            defaultValue: "Pending");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Status",
            table: "Orders");
    }
}
```

**The Model Snapshot:**

EF Core maintains a `ModelSnapshot.cs` file that represents the current state of the model. When you add a new migration, EF Core diffs the current model against this snapshot.

**Migration internals:**

- Migrations are stored in `__EFMigrationsHistory` table in the database
- Each migration has a unique ID (timestamp + name)
- EF Core only runs migrations that are not in the history table
- `dotnet ef database update TargetMigration` can rollback to a specific migration

**Production considerations:**

- ALWAYS review generated SQL before applying to production
- Use `dotnet ef migrations script` to generate SQL scripts for DBA review
- Never use `EnsureCreated()` in production — it does not create migrations
- Consider Blue-Green deployment for zero-downtime migrations

**Common mistake:** Modifying an existing migration after it has been applied. This causes the snapshot to go out of sync. Always create a new migration for new changes.

---

### Q7. What are Global Query Filters?

Global query filters automatically apply a `WHERE` clause to ALL queries for a specific entity:

```csharp
protected override void OnModelCreating(ModelBuilder modelBuilder)
{
    // Soft delete — all queries exclude deleted records
    modelBuilder.Entity<Order>()
        .HasQueryFilter(o => !o.IsDeleted);

    // Multi-tenancy — all queries filter by tenant
    modelBuilder.Entity<Order>()
        .HasQueryFilter(o => o.TenantId == _tenantId);
}
```

**Effect:**

```csharp
// Your code
var orders = await _context.Orders.ToListAsync();

// Generated SQL
SELECT * FROM Orders WHERE IsDeleted = false AND TenantId = @tenantId
// Filter is ALWAYS applied — you cannot accidentally load deleted records
```

**Ignoring filters when needed:**

```csharp
// Admin needs to see deleted records
var allOrders = await _context.Orders
    .IgnoreQueryFilters()
    .ToListAsync();
// SQL: SELECT * FROM Orders (no WHERE clause)
```

**Multi-tenancy pattern with DI:**

```csharp
public class AppDbContext : DbContext
{
    private readonly string _tenantId;

    public AppDbContext(DbContextOptions options, ITenantContext tenant) : base(options)
    {
        _tenantId = tenant.TenantId;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Order>()
            .HasQueryFilter(o => o.TenantId == _tenantId);
    }
}
```

**Common mistake:** Forgetting that query filters apply to `Include()` as well. If `Customer` has a soft-delete filter and you do `.Include(o => o.Customer)`, deleted customers are excluded — which may cause null references.

---

### Q8. Explain Compiled Queries and when to use them.

Compiled queries pre-compile the LINQ expression tree to SQL ONCE and reuse the compiled version for subsequent calls:

```csharp
// Standard query — expression tree is compiled to SQL every time
var order = await _context.Orders
    .Where(o => o.Id == orderId)
    .FirstOrDefaultAsync();

// Compiled query — compiled once, reused
private static readonly Func<AppDbContext, int, Task<Order?>> _getOrder =
    EF.CompileAsyncQuery((AppDbContext ctx, int id) =>
        ctx.Orders.FirstOrDefault(o => o.Id == id));

// Usage — skips expression tree compilation
var order = await _getOrder(_context, orderId);
```

**Performance benefit:**

For simple queries, expression tree compilation takes ~50-200μs. The compiled query skips this, directly producing the SQL command. For high-throughput services (thousands of queries per second), this adds up.

**When to use:**

- Hot-path queries called thousands of times per second
- Simple queries where compilation overhead is a significant percentage of total cost
- Performance-critical read operations

**When NOT to use:**

- Dynamic queries (different WHERE clauses based on conditions)
- Complex queries where compilation is a small fraction of total database time
- Queries called infrequently

**Compiled models (.NET 8):**

For even faster startup, you can pre-compile the entire model:

```bash
dotnet ef dbcontext optimize
```

This generates optimized code for model building, reducing `DbContext` startup time by 50-80% for large models.

---

### Q9. How does Concurrency handling work in EF Core?

EF Core supports **optimistic concurrency** — it assumes conflicts are rare and detects them at save time.

**Configuration:**

```csharp
public class Order
{
    public int Id { get; set; }
    public string Status { get; set; }
    
    [ConcurrencyCheck]  // included in WHERE clause of UPDATE
    public decimal Total { get; set; }

    [Timestamp]  // rowversion — auto-incremented by database
    public byte[] RowVersion { get; set; }
}
```

**How it works:**

```
User A loads Order #123 (RowVersion = 1)
User B loads Order #123 (RowVersion = 1)

User A saves: UPDATE Orders SET Status='Shipped' WHERE Id=123 AND RowVersion=1
  → Succeeds, RowVersion becomes 2

User B saves: UPDATE Orders SET Status='Cancelled' WHERE Id=123 AND RowVersion=1
  → Fails! RowVersion is now 2, not 1
  → EF Core throws DbUpdateConcurrencyException
```

**Handling the exception:**

```csharp
try
{
    await _context.SaveChangesAsync();
}
catch (DbUpdateConcurrencyException ex)
{
    foreach (var entry in ex.Entries)
    {
        var currentValues = entry.CurrentValues;          // what User B set
        var databaseValues = await entry.GetDatabaseValuesAsync();  // current DB values
        var originalValues = entry.OriginalValues;         // what User B originally loaded

        // Strategy 1: Database wins
        entry.OriginalValues.SetValues(databaseValues);
        
        // Strategy 2: Client wins
        entry.OriginalValues.SetValues(databaseValues);
        // keep current values as-is
        
        // Strategy 3: Merge
        // compare field-by-field and merge
    }
    await _context.SaveChangesAsync();  // retry
}
```

**Common mistake:** Not implementing concurrency handling for entities modified by multiple users or processes. Without `[Timestamp]`, the last save silently overwrites previous changes (last-write-wins).

---

## ADVANCED

---

### Q10. What are Interceptors in EF Core?

Interceptors allow you to hook into EF Core's internal operations — you can modify commands before execution, log queries, add soft-delete behavior, etc.

**Types of interceptors:**

| Interceptor | What it intercepts |
|-------------|-------------------|
| `DbCommandInterceptor` | SQL commands (before/after execution) |
| `SaveChangesInterceptor` | SaveChanges calls |
| `DbConnectionInterceptor` | Connection open/close |
| `DbTransactionInterceptor` | Transaction begin/commit/rollback |

**Soft-delete interceptor (practical example):**

```csharp
public class SoftDeleteInterceptor : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken ct = default)
    {
        var context = eventData.Context!;

        foreach (var entry in context.ChangeTracker.Entries<ISoftDeletable>())
        {
            if (entry.State == EntityState.Deleted)
            {
                entry.State = EntityState.Modified;
                entry.Entity.IsDeleted = true;
                entry.Entity.DeletedAt = DateTime.UtcNow;
            }
        }

        return base.SavingChangesAsync(eventData, result, ct);
    }
}

// Registration
options.AddInterceptors(new SoftDeleteInterceptor());
```

**Audit trail interceptor:**

```csharp
public class AuditInterceptor : SaveChangesInterceptor
{
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken ct)
    {
        var context = eventData.Context!;

        foreach (var entry in context.ChangeTracker.Entries<IAuditable>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = DateTime.UtcNow;
                entry.Entity.CreatedBy = _currentUser.Id;
            }
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.ModifiedAt = DateTime.UtcNow;
                entry.Entity.ModifiedBy = _currentUser.Id;
            }
        }

        return await base.SavingChangesAsync(eventData, result, ct);
    }
}
```

**Command interceptor for query timing:**

```csharp
public class SlowQueryInterceptor : DbCommandInterceptor
{
    public override async ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, 
        DbDataReader result, CancellationToken ct)
    {
        if (eventData.Duration.TotalMilliseconds > 500)
        {
            _logger.LogWarning("Slow query ({Duration}ms): {Sql}",
                eventData.Duration.TotalMilliseconds,
                command.CommandText);
        }
        return result;
    }
}
```

---

### Q11. What are Shadow Properties?

Shadow properties exist in the EF Core model but NOT in the entity class. They are stored in the database and managed by EF Core's change tracker.

```csharp
// Entity class — no LastModified property
public class Order
{
    public int Id { get; set; }
    public string Status { get; set; }
}

// Configuration — shadow property defined in OnModelCreating
modelBuilder.Entity<Order>()
    .Property<DateTime>("LastModified");

modelBuilder.Entity<Order>()
    .Property<string>("CreatedBy");
```

**Setting shadow property values:**

```csharp
_context.Entry(order).Property("LastModified").CurrentValue = DateTime.UtcNow;
_context.Entry(order).Property("CreatedBy").CurrentValue = currentUser;
```

**Querying shadow properties:**

```csharp
var recentOrders = await _context.Orders
    .Where(o => EF.Property<DateTime>(o, "LastModified") > DateTime.UtcNow.AddDays(-7))
    .ToListAsync();
```

**Why use shadow properties:**

1. **Audit fields** — Keep entity classes clean. `CreatedAt`, `ModifiedAt`, `CreatedBy` exist in the database but not in your domain model
2. **Foreign keys** — EF Core can create shadow FK properties automatically. If `Order` has `Customer` navigation property but no `CustomerId` property, EF creates a shadow `CustomerId`
3. **Database-only columns** — Columns that the application should not access directly

**Common mistake:** Not knowing that shadow FKs exist. If you do `entity.Include(e => e.Customer)` but there is no `CustomerId` property, EF still creates the FK column — it is a shadow property.

---

### Q12. Explain Transactions in EF Core.

**Implicit transactions:**

`SaveChanges()` wraps ALL changes in a single transaction automatically:

```csharp
_context.Orders.Add(order);
_context.OrderItems.AddRange(items);
await _context.SaveChangesAsync();
// One transaction: either ALL inserts succeed or NONE do
```

**Explicit transactions:**

```csharp
await using var transaction = await _context.Database.BeginTransactionAsync();

try
{
    var order = new Order { Status = "Created" };
    _context.Orders.Add(order);
    await _context.SaveChangesAsync();  // INSERT order

    // Use the generated ID
    var payment = new Payment { OrderId = order.Id, Amount = 99.99m };
    _context.Payments.Add(payment);
    await _context.SaveChangesAsync();  // INSERT payment

    await transaction.CommitAsync();
}
catch
{
    await transaction.RollbackAsync();
    throw;
}
```

**Cross-context transactions:**

```csharp
await using var connection = new NpgsqlConnection(connectionString);
await connection.OpenAsync();
await using var transaction = await connection.BeginTransactionAsync();

var options1 = new DbContextOptionsBuilder<OrderContext>()
    .UseNpgsql(connection).Options;
var options2 = new DbContextOptionsBuilder<PaymentContext>()
    .UseNpgsql(connection).Options;

using var orderContext = new OrderContext(options1);
using var paymentContext = new PaymentContext(options2);

orderContext.Database.UseTransaction(transaction);
paymentContext.Database.UseTransaction(transaction);

// Both contexts share the same transaction
await orderContext.SaveChangesAsync();
await paymentContext.SaveChangesAsync();
await transaction.CommitAsync();
```

**Isolation levels:**

```csharp
await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);
```

| Level | Dirty reads | Non-repeatable | Phantom |
|-------|------------|----------------|---------|
| ReadUncommitted | Yes | Yes | Yes |
| ReadCommitted (default) | No | Yes | Yes |
| RepeatableRead | No | No | Yes |
| Serializable | No | No | No |

**Common mistake:** Using Serializable isolation "just to be safe." It locks aggressively and dramatically reduces concurrency. Use ReadCommitted (default) and handle conflicts with optimistic concurrency.

---

### Q13. How does the `IQueryable` execution pipeline work in EF Core?

When you write a LINQ query against `DbSet<T>`, here is what happens internally:

```
1. LINQ query composition
   var query = _context.Orders
       .Where(o => o.Status == "Active")
       .OrderBy(o => o.CreatedAt)
       .Take(20);
   // Nothing executes yet — just building an Expression Tree

2. Materialization trigger
   var results = await query.ToListAsync();
   // NOW execution begins

3. Expression tree processing
   → EF Core's QueryCompiler receives the expression tree
   → Walks the tree nodes
   → ConsultsIQueryTranslationPreprocessor → simplifies expressions
   → QueryTranslation → converts C# expressions to SQL AST
   → QueryOptimizer → SQL-level optimizations
   → SqlGenerator → generates actual SQL string

4. SQL execution
   → SqlCommand is created with parameters
   → Sent to the database via ADO.NET (DbConnection/DbCommand)
   → ResultSet returned

5. Materialization
   → Results are materialized into C# objects
   → If tracking enabled: snapshots created, identity map checked
   → If no-tracking: just object creation
```

**What can and cannot be translated to SQL:**

```csharp
// CAN be translated — maps to SQL functions
.Where(o => o.Name.Contains("phone"))     // LIKE '%phone%'
.Where(o => o.CreatedAt.Year == 2024)     // YEAR(CreatedAt) = 2024
.Where(o => EF.Functions.Like(o.Name, "%phone%"))

// CANNOT be translated — evaluates client-side (WARNING!)
.Where(o => MyCustomMethod(o.Name))       // client evaluation
.Where(o => o.Tags.Any(t => ProcessTag(t)))  // client evaluation
```

**Client evaluation:**

In EF Core 3.0+, untranslatable expressions throw an exception (no silent client evaluation). This is a GOOD thing — it forces you to write translatable queries.

**Common mistake:** Writing complex LINQ that looks clean but generates terrible SQL. Always inspect the generated SQL for critical queries using `.ToQueryString()`:

```csharp
var sql = _context.Orders
    .Where(o => o.Status == "Active")
    .ToQueryString();
// Shows the exact SQL that will be sent to the database
```

---

### Q14. EF Core Performance Tuning — comprehensive checklist.

**1. Use `AsNoTracking()` for read-only queries:**

```csharp
var products = await _context.Products.AsNoTracking().ToListAsync();
// 40-50% faster for large result sets
```

**2. Use projections instead of loading full entities:**

```csharp
// BAD: loads ALL 20 columns
var customers = await _context.Customers.ToListAsync();

// GOOD: loads only 3 columns
var customerNames = await _context.Customers
    .Select(c => new { c.Id, c.Name, c.Email })
    .ToListAsync();
```

**3. Avoid N+1 — use `Include()` or `Select()`:**

```csharp
// BAD: 1 + N queries
var orders = await _context.Orders.ToListAsync();
foreach (var o in orders) Console.WriteLine(o.Customer.Name);

// GOOD: 1 query with JOIN
var orders = await _context.Orders.Include(o => o.Customer).ToListAsync();
```

**4. Use `AsSplitQuery()` for multiple includes:**

```csharp
// Avoids cartesian explosion
var orders = await _context.Orders
    .Include(o => o.Items)
    .Include(o => o.Payments)
    .AsSplitQuery()
    .ToListAsync();
```

**5. Use compiled queries for hot paths:**

```csharp
private static readonly Func<AppDbContext, int, Task<Order?>> GetOrder =
    EF.CompileAsyncQuery((AppDbContext ctx, int id) =>
        ctx.Orders.FirstOrDefault(o => o.Id == id));
```

**6. Batch operations (.NET 7+) — `ExecuteUpdate` / `ExecuteDelete`:**

```csharp
// Update without loading entities
await _context.Orders
    .Where(o => o.Status == "Pending" && o.CreatedAt < cutoff)
    .ExecuteUpdateAsync(o => o.SetProperty(x => x.Status, "Cancelled"));

// Delete without loading entities
await _context.Orders
    .Where(o => o.IsDeleted && o.DeletedAt < archiveCutoff)
    .ExecuteDeleteAsync();
// Direct SQL, no change tracking, no loading into memory
```

**7. Use appropriate indexes (model configuration):**

```csharp
modelBuilder.Entity<Order>()
    .HasIndex(o => o.CustomerId)
    .HasIndex(o => new { o.Status, o.CreatedAt });
```

**Common mistake:** Calling `.ToList()` before `.Where()`. This loads the entire table into memory and filters in C#.

---

*End of Section 4. Continue to Section 5: Dapper & LINQ → File 6.*
