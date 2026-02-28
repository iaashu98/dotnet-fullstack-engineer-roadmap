# Part 5 — LINQ & Collections

> **Rapid Fire C# Interview Handbook — Senior Backend Engineer (6 YOE)**

---

## Question 48: Deferred vs Immediate Execution

### 🔹 What
**Deferred execution** — The LINQ query is NOT executed when it's defined. It's executed when you iterate over the result (`foreach`, `ToList()`, `Count()`, `First()`). The query is a *description* of what to do, not the result itself.

**Immediate execution** — The query executes immediately and returns a concrete result. Methods like `ToList()`, `ToArray()`, `Count()`, `First()`, `Sum()`, `Any()` trigger immediate execution.

### 🔹 Why
Deferred execution enables **query composition** — you can build up a query in parts:
```csharp
var query = _dbContext.Orders.Where(o => o.Status == "Active");
if (region != null) query = query.Where(o => o.Region == region);
if (sortByDate) query = query.OrderByDescending(o => o.CreatedAt);
var results = await query.ToListAsync(); // ONE SQL query with all conditions
```

Without deferred execution, each `Where` would run a separate query and filter in memory.

### 🔹 When
**Deferred operators**: `Where`, `Select`, `SelectMany`, `OrderBy`, `Take`, `Skip`, `GroupBy`, `Join`, `Distinct` — these return `IEnumerable<T>` / `IQueryable<T>` and don't execute.

**Immediate operators**: `ToList`, `ToArray`, `Count`, `Sum`, `First`, `FirstOrDefault`, `Single`, `Any`, `All`, `Max`, `Min`, `ToDictionary`, `Aggregate` — these force evaluation.

### 🔹 How
Deferred execution works because LINQ methods return an **iterator object** (a state machine implementing `IEnumerable<T>`) that only does work when `MoveNext()` is called. For `IQueryable`, they build an expression tree that the provider translates to SQL when enumerated.

### 🔹 Example

```csharp
// Deferred — query isn't executed yet
var expensiveOrders = orders.Where(o => o.Total > 1000);
// Nothing has happened yet — just created an iterator

// If `orders` changes before enumeration, results change too:
orders.Add(new Order { Total = 5000 });

// NOW it executes — and includes the newly added order
var list = expensiveOrders.ToList(); // Enumerates, executes Where predicate

// TRAP: Multiple enumeration
var filtered = orders.Where(o => o.IsActive);
var count = filtered.Count();      // Enumerates once
var first = filtered.FirstOrDefault(); // Enumerates AGAIN from scratch
// If the source is a DB query, this runs TWO SQL queries!

// FIX: Materialize once
var materialized = filtered.ToList();
var count2 = materialized.Count;   // Just reads .Count property
var first2 = materialized[0];       // Direct index access
```

### 🔹 Common Interview Traps

1. **"LINQ queries run when defined"** — No. Deferred execution means they run when enumerated.
2. **"Multiple enumeration is harmless"** — Not for `IQueryable`. Each enumeration sends a new SQL query. For `IEnumerable` over a file stream, the second enumeration might read a closed stream.
3. **"ToList() is wasteful"** — Sometimes, but materializing prevents multiple enumeration and makes the behavior predictable. Use it at the right boundary.
4. **ReSharper warning: "Possible multiple enumeration"** — Take this warning seriously. Materialize with `ToList()` or `ToArray()`.

---

## Question 49: `Select` vs `SelectMany`

### 🔹 What
- **`Select`** — Maps each element to a new form. One-to-one transformation. If the source has N elements, the result has N elements.
- **`SelectMany`** — Maps each element to a collection and flattens all collections into one sequence. One-to-many, then flatten.

### 🔹 Why
`SelectMany` is essential for navigating hierarchical data — orders with line items, users with addresses, departments with employees.

### 🔹 When
Use `Select` for projection (extract a property, create a DTO). Use `SelectMany` for flattening nested collections.

### 🔹 Example

```csharp
var orders = new[]
{
    new Order { Id = 1, Items = new[] { "Widget", "Gadget" } },
    new Order { Id = 2, Items = new[] { "Doohickey" } }
};

// Select — result: [["Widget", "Gadget"], ["Doohickey"]]
var itemLists = orders.Select(o => o.Items);
// Type: IEnumerable<string[]> — nested!

// SelectMany — result: ["Widget", "Gadget", "Doohickey"]
var allItems = orders.SelectMany(o => o.Items);
// Type: IEnumerable<string> — flattened!

// Real-world: Get all tags across all products
var allTags = products.SelectMany(p => p.Tags).Distinct().ToList();

// EF Core: SelectMany generates CROSS APPLY / INNER JOIN
var allLineItems = await _dbContext.Orders
    .SelectMany(o => o.LineItems)
    .Where(li => li.Quantity > 10)
    .ToListAsync();
```

### 🔹 Common Interview Traps

1. **"SelectMany is like a nested loop"** — Conceptually yes. It's equivalent to `foreach (var order in orders) foreach (var item in order.Items)`.
2. **"Can SelectMany produce fewer elements than Select?"** — No, it can produce more. If each element maps to a collection of 5 items, SelectMany returns 5× the elements.
3. **SQL translation**: `SelectMany` in EF Core translates to `JOIN` or `CROSS APPLY`.

---

## Question 50: `First` vs `FirstOrDefault` vs `Single` vs `SingleOrDefault`

### 🔹 What

| Method | Empty Sequence | Multiple Matches | Use Case |
|--------|---------------|-----------------|----------|
| `First` | Throws | Returns first | I know there's at least one |
| `FirstOrDefault` | Returns default | Returns first | Might be empty, I'll check |
| `Single` | Throws | **Throws** | Must be exactly one |
| `SingleOrDefault` | Returns default | **Throws** | Zero or exactly one |

### 🔹 Why
These methods express developer **intent**:
- `First` = "I expect at least one result. If there isn't one, something is wrong — throw."
- `SingleOrDefault` = "I expect zero or one result. Having two is a bug — throw."

### 🔹 When
**Use `FirstOrDefault` for:** General lookups where the result might not exist (find user by email).

**Use `Single` / `SingleOrDefault` for:** Lookups where uniqueness is a business invariant (find by primary key, unique constraint).

**Avoid `First()` in most cases** — it silently returns the first match even if there are duplicates. If duplicates are unexpected, `Single` catches the bug.

### 🔹 Example

```csharp
// FirstOrDefault — might not exist
var user = await _dbContext.Users.FirstOrDefaultAsync(u => u.Email == email);
if (user is null) return NotFound();

// Single — must be exactly one
var tenant = await _dbContext.Tenants.SingleAsync(t => t.Id == tenantId);
// Throws if no tenant or multiple tenants with same ID (should never happen)

// SingleOrDefault — zero or one
var discount = await _dbContext.Discounts
    .SingleOrDefaultAsync(d => d.Code == couponCode && d.IsActive);
// Returns null if no discount, throws if duplicate codes exist
```

### 🔹 Common Interview Traps

1. **"First is faster than Single"** — Yes. `First` stops at the first match. `Single` must scan the entire collection to verify uniqueness. In EF Core, `Single` generates `TOP 2` SQL.
2. **"What does `FirstOrDefault` return for value types?"** — `default(T)`. For `int`, that's `0`. Can't distinguish "not found" from "found with value 0." Use `FirstOrDefault()` with nullable: `FirstOrDefault()` returns `int?`.
3. **"Does EF Core translate these differently?"** — Yes. `First` → `TOP 1`. `Single` → `TOP 2` (to detect duplicates). `ToList` → no `TOP`.

---

## Question 51: `GroupBy` Internals & `ToList` Pitfalls

### 🔹 What
**`GroupBy`** partitions elements by a key and returns groups (`IGrouping<TKey, TElement>`). Internally, it builds a lookup table (essentially a dictionary of lists).

**`ToList` pitfalls** — Calling `ToList()` at the wrong place can dramatically impact performance.

### 🔹 Why
`GroupBy` in LINQ to Objects allocates intermediate collections for each group. In EF Core, `GroupBy` translates to SQL `GROUP BY` — but only for simple aggregations. Complex `GroupBy` with projections often gets evaluated client-side, loading entire tables into memory.

### 🔹 When
**In-memory `GroupBy`**: Fine for small collections. Be aware of allocation for groups.

**EF Core `GroupBy`**: Only simple aggregations translate to SQL: `.GroupBy(o => o.Region).Select(g => new { Region = g.Key, Count = g.Count() })`. Complex projections trigger client evaluation — potentially loading millions of rows.

### 🔹 Example

```csharp
// EF Core — these translate to SQL
var ordersByRegion = await _dbContext.Orders
    .GroupBy(o => o.Region)
    .Select(g => new { Region = g.Key, Total = g.Sum(o => o.Amount), Count = g.Count() })
    .ToListAsync();
// Generated: SELECT Region, SUM(Amount), COUNT(*) FROM Orders GROUP BY Region

// ToList pitfall: materializing too early
var allOrders = await _dbContext.Orders.ToListAsync(); // 💀 ALL rows loaded!
var grouped = allOrders.GroupBy(o => o.Region); // Grouping in C# memory
// Should have been done in SQL ☝️

// ToList at the right boundary
var query = _dbContext.Products
    .Where(p => p.IsActive)
    .OrderBy(p => p.Name)
    .Select(p => new ProductDto { Id = p.Id, Name = p.Name, Price = p.Price });
// No execution yet — still IQueryable

var results = await query.ToListAsync(); // Execute once, get results
```

### 🔹 Common Interview Traps

1. **"GroupBy in EF Core always runs in SQL"** — Wrong. Complex GroupBy (accessing navigation properties, non-translatable functions) gets evaluated client-side with a warning.
2. **"ToList is always needed"** — Only when you want to materialize. Return `IEnumerable<T>` or `IAsyncEnumerable<T>` when streaming is appropriate.
3. **"GroupBy preserves order"** — In LINQ to Objects, groups appear in the order their keys were first encountered. In SQL, `GROUP BY` doesn't guarantee order unless `ORDER BY` is added.

---

## Question 52: Dictionary Internals & Performance

### 🔹 What
`Dictionary<TKey, TValue>` is a hash table. Internally:
- An array of **buckets** (indices).
- An array of **entries** (hash code, key, value, next index for collision chains).

Lookup: Compute hash → find bucket → walk chain → compare keys with `Equals`.

### 🔹 Why
`Dictionary` provides O(1) average-case lookup, insertion, and deletion — the most versatile and frequently used collection in C# backend code.

### 🔹 When
**Use `Dictionary` for:** Key-value lookups, caches, configuration maps, any scenario where you need fast lookups by key.

**Use `HashSet<T>` for:** Membership testing ("does this set contain X?") without associated values.

**Use `SortedDictionary` for:** When you need keys in sorted order (uses a red-black tree, O(log n) operations).

**Use `FrozenDictionary` (.NET 8+) for:** Read-only dictionaries that never change after creation. Optimized for read performance compared to `Dictionary`.

### 🔹 How

```
Buckets:    [0] [1] [2] [3] [4] [5] [6] [7]
              |           |
              ↓           ↓
           Entry         Entry
           Key="a"       Key="c"
           Value=1       Value=3
           Next→Entry
           Key="b"    ← Collision chain
           Value=2
```

**Growth**: When the load factor exceeds a threshold (~72%), the dictionary resizes to the next prime number and rehashes everything. This is O(n) — pre-size with capacity to avoid.

### 🔹 Example

```csharp
// Pre-sizing for known capacity
var userCache = new Dictionary<string, UserDto>(expectedCount);

// FrozenDictionary for read-heavy config
var statusCodes = new Dictionary<int, string>
{
    [200] = "OK", [404] = "Not Found", [500] = "Internal Server Error"
}.ToFrozenDictionary();    // .NET 8+ — optimized for read performance

// Common pattern: TryGetValue (avoid double lookup)
// BAD:
if (dict.ContainsKey(key))    // Lookup 1
    var val = dict[key];       // Lookup 2

// GOOD:
if (dict.TryGetValue(key, out var val))  // Single lookup
    Process(val);

// List<T> growth strategy: doubles capacity (1→4→8→16→32→64...)
// Dictionary<K,V> growth: jumps to next prime (3→7→11→17→23→29→37→...)
```

### 🔹 Common Interview Traps

1. **"Dictionary is thread-safe for reads"** — It's safe for concurrent reads IF no one is writing. But one concurrent write during reads can corrupt the data structure. Use `ConcurrentDictionary` for concurrent access.
2. **"Dictionary order is guaranteed"** — Insertion order is preserved in practice (.NET Core), but it's NOT guaranteed. Don't rely on it.
3. **"ContainsKey + indexer is the same as TryGetValue"** — Two lookups vs one. Use `TryGetValue` always.
4. **"`FrozenDictionary` vs `ReadOnlyDictionary`"** — `ReadOnlyDictionary` is a wrapper that prevents mutation but has the same lookup perf. `FrozenDictionary` is a different implementation optimized for reads.
5. **Hash collision attack**: With a carefully crafted set of keys, all entries go to one bucket → O(n) lookup. .NET randomizes `string.GetHashCode()` per process to prevent this.
