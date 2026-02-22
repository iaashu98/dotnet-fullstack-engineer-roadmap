# Section 5 & 6: Dapper & LINQ

> **Part 6 of 8** — .NET Core Fundamentals Interview Guide
> For Senior .NET Developers preparing for top-tier product company interviews

---

# SECTION 5: DAPPER

---

## BASIC

---

### Q1. What is Dapper and how does it work internally?

Dapper is a **micro-ORM** — a thin layer over ADO.NET that maps SQL query results to C# objects. It extends `IDbConnection` with extension methods.

**How it works internally:**

```
1. You write raw SQL
2. Dapper takes SQL + parameters → creates DbCommand
3. Executes the command via ADO.NET
4. Reads the DbDataReader
5. Uses REFLECTION (first call) to build a mapping function
6. CACHES the mapping function (IL-emitted delegate)
7. Maps each row to your C# object
8. Returns IEnumerable<T>
```

```csharp
using var connection = new NpgsqlConnection(connectionString);

var orders = await connection.QueryAsync<Order>(
    "SELECT Id, Status, Total, CreatedAt FROM Orders WHERE CustomerId = @CustomerId",
    new { CustomerId = 123 });
```

**Key insight:** Dapper generates IL code at runtime using `ILGenerator` to create the fastest possible mapping delegate. This delegate is cached, so subsequent calls with the same SQL + type combination skip reflection entirely.

**Why Dapper is fast:**

| Aspect | EF Core | Dapper |
|--------|---------|--------|
| Query generation | LINQ → Expression Tree → SQL | You write SQL directly |
| Change tracking | Yes (snapshot overhead) | No |
| Object materialization | Complex (navigation fixup, identity map) | Simple (column → property) |
| Overhead per query | ~50-200μs (compilation) | ~10-30μs (cached IL delegate) |

**Common mistake:** Thinking Dapper is "raw ADO.NET." It is not. Dapper adds significant value: automatic parameter handling, result mapping, multi-mapping, and cached IL emission. It is just MINIMAL, not raw.

---

### Q2. How does parameterization work in Dapper?

Dapper automatically parameterizes queries using anonymous objects:

```csharp
// SAFE — parameters are parameterized (no SQL injection)
var orders = await connection.QueryAsync<Order>(
    "SELECT * FROM Orders WHERE Status = @Status AND Total > @MinTotal",
    new { Status = "Active", MinTotal = 100.0m });
```

**What Dapper does with parameters:**

1. Inspects the anonymous object's properties
2. Creates `DbParameter` objects for each property
3. Sets `DbParameter.Value`, `DbType`, and name
4. Attaches parameters to the command

**Dynamic parameters for more control:**

```csharp
var parameters = new DynamicParameters();
parameters.Add("@CustomerId", customerId, DbType.Int32);
parameters.Add("@TotalCount", dbType: DbType.Int32, direction: ParameterDirection.Output);

await connection.ExecuteAsync("GetOrderCount", parameters, commandType: CommandType.StoredProcedure);

int count = parameters.Get<int>("@TotalCount");
```

**IN clause handling:**

```csharp
// Dapper auto-expands lists into individual parameters
var orders = await connection.QueryAsync<Order>(
    "SELECT * FROM Orders WHERE Id IN @Ids",
    new { Ids = new[] { 1, 2, 3, 4, 5 } });
// Expanded to: WHERE Id IN (@Ids1, @Ids2, @Ids3, @Ids4, @Ids5)
```

**Common mistake:** String concatenation instead of parameters:

```csharp
// NEVER DO THIS — SQL injection vulnerability
var query = $"SELECT * FROM Orders WHERE Status = '{status}'";

// ALWAYS use parameters
var query = "SELECT * FROM Orders WHERE Status = @Status";
```

---

### Q3. Explain Dapper mapping — single and multi-mapping.

**Single mapping:**

```csharp
var customers = await connection.QueryAsync<Customer>(
    "SELECT Id, Name, Email FROM Customers");
// Maps columns to properties by name (case-insensitive)
```

**Column-to-property name mismatches:**

```csharp
// Use column aliases
var customers = await connection.QueryAsync<Customer>(
    "SELECT customer_id AS Id, full_name AS Name FROM customers");

// Or use custom type mapping
SqlMapper.SetTypeMap(typeof(Customer),
    new CustomPropertyTypeMap(typeof(Customer),
        (type, columnName) => type.GetProperties()
            .FirstOrDefault(prop =>
                prop.GetCustomAttributes(false)
                    .OfType<ColumnAttribute>()
                    .Any(attr => attr.Name == columnName))));
```

**Multi-mapping (joining tables):**

```csharp
var orders = await connection.QueryAsync<Order, Customer, Order>(
    @"SELECT o.Id, o.Total, o.Status,
             c.Id, c.Name, c.Email
      FROM Orders o
      JOIN Customers c ON o.CustomerId = c.Id",
    (order, customer) =>
    {
        order.Customer = customer;
        return order;
    },
    splitOn: "Id"  // tells Dapper where the second object starts
);
```

**`splitOn` explained:**

Dapper reads columns left-to-right. `splitOn: "Id"` means "when you encounter the SECOND column named `Id`, start mapping to the next type (`Customer`)."

For 3+ types:

```csharp
var results = await connection.QueryAsync<Order, Customer, Payment, Order>(
    sql,
    (order, customer, payment) =>
    {
        order.Customer = customer;
        order.Payment = payment;
        return order;
    },
    splitOn: "CustomerId,PaymentId");
// Split at CustomerId for Customer, PaymentId for Payment
```

**Common mistake:** Getting `splitOn` wrong. If your column order does not match the split points, Dapper maps columns to the wrong type — you get null properties with no error.

---

## INTERMEDIATE

---

### Q4. What is the difference between Buffered and Unbuffered queries?

```csharp
// Buffered (default) — entire result set loaded into memory
var orders = await connection.QueryAsync<Order>(sql, buffered: true);
// Returns IEnumerable<Order> backed by a List<Order>

// Unbuffered — streams one row at a time
var orders = await connection.QueryAsync<Order>(sql, buffered: false);
// Returns IEnumerable<Order> that reads from DbDataReader on iteration
```

| Aspect | Buffered | Unbuffered |
|--------|----------|------------|
| Memory usage | All rows in memory | One row at a time |
| Connection held | Released after loading | Held during iteration |
| Multiple iterations | Yes (it is a List) | No (reader exhausted) |
| Best for | Small-medium result sets | Large result sets (100K+) |

**Danger of unbuffered:**

```csharp
// DEADLOCK RISK — connection held open during entire foreach
var orders = connection.Query<Order>(sql, buffered: false);
foreach (var order in orders)
{
    // If this uses the SAME connection, deadlock or error
    connection.Execute("UPDATE Orders SET...", order);
}
```

**Best practice:** Use buffered (default) unless you know you have a very large result set and memory is a concern. For large sets, use unbuffered with a separate connection for writes.

---

### Q5. Explain `QueryMultiple` for multiple result sets.

```csharp
var sql = @"
    SELECT * FROM Customers WHERE Id = @Id;
    SELECT * FROM Orders WHERE CustomerId = @Id;
    SELECT COUNT(*) FROM Orders WHERE CustomerId = @Id;
";

using var multi = await connection.QueryMultipleAsync(sql, new { Id = customerId });

var customer = await multi.ReadSingleAsync<Customer>();   // first result set
var orders = (await multi.ReadAsync<Order>()).ToList();     // second result set
var orderCount = await multi.ReadSingleAsync<int>();        // third result set
```

**Benefits:**

- **Single round-trip** to the database for multiple queries
- **Reduced latency** — one network call instead of three
- Results must be read IN ORDER (cannot skip a result set)

**When to use:**

- Dashboard queries (user info + recent activity + statistics)
- Detail pages (entity + related data)
- Report generation (multiple aggregates)

**Common mistake:** Forgetting to call `Read()` for all result sets. If you skip a result set, subsequent reads fail or return wrong data.

---

### Q6. How does Dapper compare with EF Core for performance?

**Benchmark comparison (approximate, simple SELECT query):**

```
Raw ADO.NET:    ~0.05ms per query
Dapper:         ~0.07ms per query  (1.4x ADO.NET)
EF Core NoTrack: ~0.15ms per query (3x ADO.NET)
EF Core Track:   ~0.25ms per query (5x ADO.NET)
```

**But performance is nuanced:**

| Scenario | Winner | Why |
|----------|--------|-----|
| Simple SELECT by ID | Dapper | Less overhead |
| Complex JOIN with projections | Similar | Both generate similar SQL |
| Batch INSERT 10K rows | EF Core (.NET 7+) | Batching built-in |
| Raw SQL execution | Dapper | More natural |
| Dynamic query building | EF Core | LINQ is type-safe and composable |

**When to choose each:**

- **Dapper** — Performance-critical read paths, stored procedures, reporting, existing SQL expertise, microservices with simple data access
- **EF Core** — Complex domain models, change tracking needed, rapid development, team prefers LINQ, migration management

**Common mistake:** Choosing Dapper for "performance" when EF Core with `AsNoTracking()` + projections is within 10% and provides change tracking, migrations, and type safety for free.

---

### Q7. Transaction handling in Dapper.

```csharp
using var connection = new NpgsqlConnection(connectionString);
await connection.OpenAsync();

using var transaction = await connection.BeginTransactionAsync();

try
{
    var orderId = await connection.ExecuteScalarAsync<int>(
        "INSERT INTO Orders (CustomerId, Total) VALUES (@CustId, @Total) RETURNING Id",
        new { CustId = 123, Total = 99.99m },
        transaction: transaction);  // pass transaction to every call

    await connection.ExecuteAsync(
        "INSERT INTO OrderItems (OrderId, ProductId, Quantity) VALUES (@OrderId, @ProductId, @Qty)",
        new { OrderId = orderId, ProductId = 456, Qty = 2 },
        transaction: transaction);

    await transaction.CommitAsync();
}
catch
{
    await transaction.RollbackAsync();
    throw;
}
```

**Key rule:** Pass the `transaction` parameter to EVERY Dapper call within the transaction. If you forget, the command runs OUTSIDE the transaction and is immediately committed.

**With `TransactionScope` (for distributed transactions):**

```csharp
using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);

using var conn1 = new NpgsqlConnection(connStr1);
await conn1.ExecuteAsync("INSERT INTO Orders...");

using var conn2 = new NpgsqlConnection(connStr2);
await conn2.ExecuteAsync("INSERT INTO Audit...");

scope.Complete();  // both commits
```

**Common mistake:** Forgetting `TransactionScopeAsyncFlowOption.Enabled` when using async. Without it, the transaction does not flow across `await` boundaries.

---

# SECTION 6: LINQ

---

## BASIC

---

### Q8. What is deferred execution vs immediate execution?

**Deferred execution** — The query is NOT executed when defined. It executes when the results are enumerated (iterated).

```csharp
// Query is DEFINED but NOT executed
var query = numbers.Where(n => n > 5).OrderBy(n => n);

// Query EXECUTES here — when results are consumed
foreach (var n in query) { }     // executes
var list = query.ToList();        // executes
var first = query.First();        // executes
var count = query.Count();        // executes
```

**Immediate execution** — The query executes RIGHT NOW and caches the result.

Operators that trigger immediate execution:
- `ToList()`, `ToArray()`, `ToDictionary()`
- `Count()`, `Sum()`, `Average()`, `Min()`, `Max()`
- `First()`, `Single()`, `Last()`
- `Any()`, `All()`, `Contains()`

Operators that maintain deferred execution:
- `Where()`, `Select()`, `OrderBy()`, `Take()`, `Skip()`
- `GroupBy()`, `Join()`, `Distinct()`
- `SelectMany()`, `Zip()`

**Why deferred execution matters:**

```csharp
var numbers = new List<int> { 1, 2, 3 };
var query = numbers.Where(n => n > 1);

numbers.Add(4);  // added AFTER query definition

var result = query.ToList();  // [2, 3, 4] — includes 4!
```

The query captures the DATA SOURCE, not a snapshot. Changes to the source are reflected when the query executes.

**Common mistake:** Not understanding that deferred queries re-execute every time:

```csharp
var query = orders.Where(o => o.Total > 100);
var count = query.Count();   // executes the query
var list = query.ToList();    // executes the query AGAIN
// For IQueryable (database), this is TWO database queries
```

---

### Q9. What is the difference between `IQueryable<T>` and `IEnumerable<T>` in LINQ context?

This builds on the earlier C# question but focuses on LINQ behavior:

**`IEnumerable<T>` — LINQ to Objects:**

```csharp
IEnumerable<Order> orders = orderList;
var result = orders
    .Where(o => o.Total > 100)      // Func<Order, bool>
    .OrderBy(o => o.CreatedAt)       // Func<Order, DateTime>
    .Take(10);
// All operations run in YOUR process memory
// Extension methods from System.Linq.Enumerable
```

**`IQueryable<T>` — LINQ to SQL/Data:**

```csharp
IQueryable<Order> orders = _context.Orders;
var result = orders
    .Where(o => o.Total > 100)      // Expression<Func<Order, bool>>
    .OrderBy(o => o.CreatedAt)       // Expression<Func<Order, DateTime>>
    .Take(10);
// Builds expression tree → translated to SQL by the provider
// Extension methods from System.Linq.Queryable
```

**The critical pattern — Repository layer:**

```csharp
// WRONG — fetches ALL orders from database, filters in memory
public IEnumerable<Order> GetActiveOrders()
{
    return _context.Orders.Where(o => o.Status == "Active");
}

// The return type IEnumerable causes further .Where() calls to run in memory

// CORRECT — returns IQueryable, callers can add more filters
public IQueryable<Order> GetActiveOrders()
{
    return _context.Orders.Where(o => o.Status == "Active");
}

// Now callers can chain and it ALL translates to SQL
var recent = repo.GetActiveOrders()
    .Where(o => o.CreatedAt > cutoff)  // translated to SQL
    .Take(10)                          // translated to SQL
    .ToListAsync();
```

---

## INTERMEDIATE

---

### Q10. Explain expression trees in the LINQ context.

When you pass a lambda to `IQueryable`, the compiler does NOT compile it to IL. Instead, it creates an **expression tree** — a data structure representing the code:

```csharp
// For IEnumerable — compiled to executable delegate
Func<Order, bool> filter = o => o.Total > 100;
// Cannot inspect: it IS machine code

// For IQueryable — expression tree (data structure)
Expression<Func<Order, bool>> filter = o => o.Total > 100;
// CAN inspect: Binary(GreaterThan, Property(o.Total), Constant(100))
```

**How EF Core uses expression trees:**

```
C# Lambda: o => o.Total > 100 && o.Status == "Active"

Expression Tree:
    AndAlso
    ├── GreaterThan
    │   ├── MemberAccess: o.Total
    │   └── Constant: 100
    └── Equal
        ├── MemberAccess: o.Status
        └── Constant: "Active"

EF Core walks this tree and produces:
    WHERE Total > 100 AND Status = 'Active'
```

**Building dynamic queries with expression trees:**

```csharp
public static Expression<Func<T, bool>> And<T>(
    this Expression<Func<T, bool>> left,
    Expression<Func<T, bool>> right)
{
    var parameter = Expression.Parameter(typeof(T));
    var combined = Expression.AndAlso(
        Expression.Invoke(left, parameter),
        Expression.Invoke(right, parameter));
    return Expression.Lambda<Func<T, bool>>(combined, parameter);
}

// Usage: dynamically combine filters
Expression<Func<Order, bool>> filter = o => true;
if (statusFilter != null)
    filter = filter.And(o => o.Status == statusFilter);
if (minTotal.HasValue)
    filter = filter.And(o => o.Total >= minTotal.Value);

var results = await _context.Orders.Where(filter).ToListAsync();
```

---

### Q11. LINQ Grouping and Projections — advanced patterns.

**Grouping with aggregation:**

```csharp
var monthlySales = await _context.Orders
    .GroupBy(o => new { o.CreatedAt.Year, o.CreatedAt.Month })
    .Select(g => new MonthlySalesReport
    {
        Year = g.Key.Year,
        Month = g.Key.Month,
        OrderCount = g.Count(),
        TotalRevenue = g.Sum(o => o.Total),
        AverageOrderValue = g.Average(o => o.Total),
        LargestOrder = g.Max(o => o.Total)
    })
    .OrderByDescending(r => r.Year)
    .ThenByDescending(r => r.Month)
    .ToListAsync();
```

**Projection with nested objects:**

```csharp
var customerDetails = await _context.Customers
    .Select(c => new CustomerDetailDto
    {
        Id = c.Id,
        Name = c.Name,
        RecentOrders = c.Orders
            .OrderByDescending(o => o.CreatedAt)
            .Take(5)
            .Select(o => new OrderSummaryDto
            {
                OrderId = o.Id,
                Total = o.Total,
                ItemCount = o.Items.Count()
            })
            .ToList()
    })
    .ToListAsync();
```

**Let clause (intermediate variables):**

```csharp
var result = from c in _context.Customers
             let orderTotal = c.Orders.Sum(o => o.Total)
             where orderTotal > 10000
             select new { c.Name, Total = orderTotal };
```

**Common mistake:** Using `GroupBy` after `ToList()`. If you `ToList()` first, the grouping runs in memory instead of the database:

```csharp
// BAD — loads ALL orders, groups in memory
var result = _context.Orders.ToList().GroupBy(o => o.Status);

// GOOD — groups in the database
var result = await _context.Orders.GroupBy(o => o.Status)
    .Select(g => new { Status = g.Key, Count = g.Count() })
    .ToListAsync();
```

---

### Q12. LINQ Performance considerations.

**1. Use `Any()` instead of `Count() > 0`:**

```csharp
// BAD — counts ALL matching rows
if (_context.Orders.Count(o => o.Status == "Active") > 0) { }
// SQL: SELECT COUNT(*) FROM Orders WHERE Status = 'Active'

// GOOD — stops after finding first match
if (await _context.Orders.AnyAsync(o => o.Status == "Active")) { }
// SQL: SELECT CASE WHEN EXISTS (SELECT 1 FROM Orders WHERE Status = 'Active') ...
```

**2. Pagination — use `Skip/Take`:**

```csharp
var page = await _context.Products
    .OrderBy(p => p.Name)
    .Skip((pageNumber - 1) * pageSize)
    .Take(pageSize)
    .ToListAsync();
// SQL: OFFSET @skip ROWS FETCH NEXT @take ROWS ONLY
```

**3. Avoid `Select` N+1 in projections:**

```csharp
// BAD — N+1 if CustomerName requires lazy load
var result = orders.Select(o => new
{
    o.Id,
    CustomerName = o.Customer.Name  // may trigger lazy load per row
});

// GOOD — use Include or project from IQueryable
var result = _context.Orders
    .Select(o => new { o.Id, CustomerName = o.Customer.Name })
    .ToListAsync();
// Single SQL query with JOIN
```

**4. Use `FirstOrDefault` vs `SingleOrDefault` correctly:**

- `First` — Takes first row (SQL: `LIMIT 1`). Fast.
- `Single` — Verifies EXACTLY one row (SQL: `LIMIT 2` then checks). Slower, but enforces uniqueness.

**5. Avoid `.ToList()` inside `.Select()`:**

```csharp
// BAD — materializes nested queries in memory
var customers = _context.Customers
    .Select(c => new
    {
        c.Name,
        Orders = c.Orders.ToList()  // inner materialization
    })
    .ToList();

// BETTER — let EF Core handle materialization
var customers = _context.Customers
    .Include(c => c.Orders)
    .ToList();
```

---

## ADVANCED

---

### Q13. What are LINQ Providers?

A LINQ provider translates LINQ expression trees into a target query language:

| Provider | Translates to | Package |
|---------|---------------|---------|
| LINQ to Objects | In-memory iteration | Built-in |
| LINQ to Entities (EF Core) | SQL | Microsoft.EntityFrameworkCore |
| LINQ to XML | XePath/XQuery | System.Xml.Linq |
| LINQ to JSON (Newtonsoft) | JSON traversal | Newtonsoft.Json.Linq |
| LINQ to Cosmos DB | Cosmos SQL | Microsoft.Azure.Cosmos |

**How a provider works:**

1. Receives an `Expression` tree from `IQueryable`
2. Walks the tree using `ExpressionVisitor`
3. Translates each node to the target language
4. Executes the translated query
5. Maps results back to C# objects

**Why some LINQ queries "cannot be translated":**

```csharp
// This works with LINQ to Objects but fails with EF Core
.Where(o => MyCustomMethod(o.Name))
```

The EF Core provider walks the expression tree and encounters `MethodCallExpression` for `MyCustomMethod`. It does not know how to translate this to SQL → throws `InvalidOperationException`.

**Creating a custom LINQ provider is extremely advanced** and rarely necessary. Understanding HOW they work helps you write better `IQueryable` queries.

---

### Q14. Common LINQ pitfalls in production.

**1. Multiple enumeration:**

```csharp
IEnumerable<Order> orders = GetOrders();  // deferred

var count = orders.Count();      // enumerates entire sequence
var list = orders.ToList();       // enumerates AGAIN

// Fix: materialize once
var orderList = GetOrders().ToList();
var count = orderList.Count;      // from list, no re-enumeration
```

**2. Captured variables in closures:**

```csharp
var filters = new List<Func<int, bool>>();
for (int i = 0; i < 5; i++)
{
    filters.Add(n => n == i);  // ALL capture the SAME variable i
}
// All 5 filters check n == 5 (final value of i)

// Fix: capture a local copy
for (int i = 0; i < 5; i++)
{
    int local = i;
    filters.Add(n => n == local);  // each captures its own local
}
```

**3. OrderBy after Where changes nothing for IQueryable (it generates the correct SQL), but for IEnumerable on large sets, the ORDER matters:**

```csharp
// Filter first (reduces set), then sort — faster
data.Where(x => x.IsActive).OrderBy(x => x.Name);

// Sort first (sorts everything), then filter — slower
data.OrderBy(x => x.Name).Where(x => x.IsActive);
```

**4. Using `Contains` with large lists:**

```csharp
var ids = GetThousandIds();  // 1000 IDs

// EF Core: generates WHERE Id IN (1,2,3,...,1000) — very long SQL
var results = _context.Orders.Where(o => ids.Contains(o.Id));

// Better: use temp table or batch the IDs
```

---

*End of Sections 5 & 6. Continue to Section 7: Logging & Observability → File 7.*
