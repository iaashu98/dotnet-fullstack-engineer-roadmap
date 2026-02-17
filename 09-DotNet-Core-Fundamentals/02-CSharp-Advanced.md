# Section 1 (Continued): C# Language — Advanced

> **Part 2 of 8** — .NET Core Fundamentals Interview Guide
> For Senior .NET Developers preparing for top-tier product company interviews

---

## ADVANCED

---

### Q21. Explain `Span<T>` and `Memory<T>`.

`Span<T>` is a **stack-only** value type that provides a type-safe, memory-safe view over a contiguous region of memory — arrays, strings, native buffers — WITHOUT allocating.

```csharp
// Instead of creating a new substring (allocation)
string input = "2024-01-15";
string year = input.Substring(0, 4);          // new string allocation

// Span slicing — zero allocation
ReadOnlySpan<char> yearSpan = input.AsSpan(0, 4);  // just a pointer + length
```

**`Span<T>` vs `Memory<T>`:**

| Aspect | Span\<T\> | Memory\<T\> |
|--------|----------|------------|
| Storage | Stack only (`ref struct`) | Heap or stack |
| Can be field in class? | No | Yes |
| Can be used in async? | No | Yes |
| Can be boxed? | No | Yes |
| Performance | Fastest | Slightly slower |

**Why `Span<T>` cannot be used in async methods:**

`async` methods are compiled into state machines that are CLASSES (heap-allocated). Since `Span<T>` is a `ref struct` (stack-only), it cannot be stored as a field in the state machine class. Use `Memory<T>` if you need to pass memory across await boundaries.

**Real-world usage:**

1. **High-performance parsing:** Parse CSV, JSON, or log files without allocating substrings
2. **Buffer manipulation:** Process network packets by slicing the receive buffer
3. **String processing:** `int.TryParse(span)` — parse without creating substring

```csharp
// Parse a comma-separated line without any string allocation
ReadOnlySpan<char> line = "100,John,Delhi".AsSpan();
int firstComma = line.IndexOf(',');
ReadOnlySpan<char> id = line[..firstComma];           // "100" — no allocation
ReadOnlySpan<char> rest = line[(firstComma + 1)..];   // "John,Delhi" — no allocation
```

**Common mistake:** Trying to use `Span<T>` in LINQ queries or async methods. It is not possible because `Span<T>` cannot escape the stack frame. Use `Memory<T>` or materialize with `.ToArray()`.

---

### Q22. What are expression trees?

An expression tree is a **data structure that represents code** as a tree of nodes. Instead of compiling a lambda into executable code, the compiler produces a tree that can be inspected, modified, and translated to another language (like SQL).

```csharp
// Compiled delegate — executable code, opaque
Func<int, bool> isEven = x => x % 2 == 0;
// You cannot inspect what this lambda does at runtime

// Expression tree — inspectable data structure
Expression<Func<int, bool>> isEvenExpr = x => x % 2 == 0;
// You CAN inspect: "parameter x, modulo 2, equals 0"
```

**Tree structure of `x => x % 2 == 0`:**

```
        Equal
       /     \
    Modulo    Constant(0)
    /    \
 Param(x)  Constant(2)
```

**Where expression trees are used:**

1. **Entity Framework Core** — Your LINQ `.Where(x => x.City == "Delhi")` is an expression tree. EF Core walks the tree and translates it to `WHERE City = 'Delhi'` in SQL. This is WHY `IQueryable<T>` takes `Expression<Func<T, bool>>`, not `Func<T, bool>`.

2. **Dynamic LINQ** — Building queries at runtime: "sort by user-selected column"

3. **AutoMapper** — Inspects expressions to build optimized mapping functions

4. **Specification pattern** — Composing business rules as expression trees that can be combined and translated to SQL

**The critical IQueryable implication:**

```csharp
// This translates to SQL (expression tree)
dbContext.Orders.Where(o => o.Total > 100);

// This executes in memory (compiled delegate) — BAD
Func<Order, bool> filter = o => o.Total > 100;
dbContext.Orders.Where(filter);  // loads ALL orders, filters in memory
```

**Follow-up:** *"Can you build expression trees dynamically?"*

Yes. Use `Expression.Parameter()`, `Expression.Property()`, `Expression.Lambda()` etc. This is how dynamic filtering, sorting, and specification patterns work.

```csharp
var param = Expression.Parameter(typeof(Customer), "c");
var property = Expression.Property(param, "City");
var constant = Expression.Constant("Delhi");
var body = Expression.Equal(property, constant);
var lambda = Expression.Lambda<Func<Customer, bool>>(body, param);
// Produces: c => c.City == "Delhi"
```

**Common mistake:** Not understanding why LINQ queries behave differently with `IQueryable` vs `IEnumerable`. The answer is expression trees.

---

### Q23. Explain reflection in C#.

Reflection is the ability to **inspect and manipulate types, methods, properties, and attributes at runtime**. It uses metadata stored in the assembly.

```csharp
Type type = typeof(Customer);

// Get all public properties
PropertyInfo[] properties = type.GetProperties();

// Get a specific method
MethodInfo method = type.GetMethod("CalculateDiscount");

// Create an instance dynamically
object instance = Activator.CreateInstance(type);

// Invoke a method dynamically
method.Invoke(instance, new object[] { 0.1m });

// Read a property value
PropertyInfo nameProp = type.GetProperty("Name");
string name = (string)nameProp.GetValue(instance);
```

**Where reflection is used in .NET:**

| Use Case | Example |
|----------|---------|
| Serialization | `System.Text.Json` reads properties via reflection |
| Dependency Injection | Container discovers constructors and parameters |
| ORM mapping | EF Core maps classes to tables |
| Test frameworks | xUnit discovers `[Fact]` methods |
| Middleware/Filters | ASP.NET reads `[Authorize]`, `[Route]` attributes |

**Performance impact:**

Reflection is **50-100x slower** than direct calls. Every `GetProperty()` or `Invoke()` involves metadata lookup, type safety checks, and boxing.

**Mitigation strategies:**

1. **Cache `PropertyInfo`/`MethodInfo`** — don't look up repeatedly
2. **Source generators (C# 9+)** — `System.Text.Json` source generator generates serialization code at compile time, eliminating reflection
3. **Compiled expressions** — Build an expression tree once, compile to delegate, reuse
4. **`DynamicMethod` / IL Emit** — Ultimate performance but extremely complex

**Common mistake:** Using reflection in hot paths (per-request processing, tight loops). Cache all reflection results in static fields or use source generators.

**Follow-up:** *"What are source generators and how do they replace reflection?"*

Source generators run at compile time and emit C# code that does what reflection does at runtime — but with zero runtime cost. `System.Text.Json`, `LoggerMessage`, and `AutoMapper` all support source generation now.

---

### Q24. Explain pattern matching in C#.

Pattern matching has evolved significantly from C# 7 through C# 12:

**Type patterns (C# 7):**

```csharp
if (shape is Circle c)
{
    double area = Math.PI * c.Radius * c.Radius;
}
```

**Switch expressions (C# 8):**

```csharp
string description = shape switch
{
    Circle { Radius: > 10 } => "Large circle",
    Circle c => $"Circle with radius {c.Radius}",
    Rectangle { Width: var w, Height: var h } when w == h => "Square",
    Rectangle r => $"Rectangle {r.Width}x{r.Height}",
    null => "No shape",
    _ => "Unknown shape"
};
```

**Relational and logical patterns (C# 9):**

```csharp
string GetDiscount(decimal total) => total switch
{
    > 10000 => "20% off",
    > 5000 and <= 10000 => "10% off",
    > 1000 => "5% off",
    _ => "No discount"
};
```

**List patterns (C# 11):**

```csharp
int[] numbers = { 1, 2, 3, 4, 5 };

var result = numbers switch
{
    [1, 2, ..] => "Starts with 1, 2",
    [_, _, _, ..var rest] => $"Skip 3, rest has {rest.Length} items",
    [] => "Empty",
    _ => "Something else"
};
```

**Where pattern matching shines in production:**

- **Validation:** Replace deeply nested `if-else` with declarative `switch` expressions
- **State machines:** Match on `(currentState, event)` tuples
- **Polymorphic behavior without virtual dispatch:** Match on type without `visitor` pattern
- **API response handling:** Match on status code + body type

**Common mistake:** Over-using pattern matching in simple cases. `if (x != null)` is clearer than `if (x is not null)` in most contexts. Use pattern matching when it genuinely improves readability.

---

### Q25. What is `volatile` keyword and when do you use it?

`volatile` tells the compiler and CPU that a field can be modified by multiple threads simultaneously. It prevents two specific optimizations:

1. **Compiler optimization:** The compiler might cache a field value in a CPU register and never re-read from memory. `volatile` forces every read to go to memory.

2. **CPU reordering:** Modern CPUs reorder instructions for performance. `volatile` inserts memory barriers that prevent reads/writes from being reordered past the volatile access.

```csharp
private volatile bool _shouldStop;

// Thread 1
public void DoWork()
{
    while (!_shouldStop)  // without volatile, JIT might optimize to: if (!_shouldStop) while(true)
    {
        // process
    }
}

// Thread 2
public void Stop()
{
    _shouldStop = true;
}
```

**Limitations of `volatile`:**

- Does NOT make operations atomic. `volatile int _counter; _counter++` is NOT thread-safe (read-modify-write is 3 operations)
- Only works on fields, not local variables
- Only works with types 32 bits or smaller (and references)
- Does NOT provide mutual exclusion (no locking)

**When to use:**

- Simple boolean flags for cancellation/signaling between threads
- Status indicators that are written by one thread and read by many

**Prefer instead:**

- `Interlocked` — for atomic operations
- `lock` — for mutual exclusion
- `CancellationToken` — for cancellation (built on volatile internally)

**Common mistake:** Thinking `volatile` makes code thread-safe. It only guarantees visibility and ordering, not atomicity.

---

### Q26. Explain `lock`, `Monitor`, `SemaphoreSlim`, `Mutex` — when to use each.

These are all synchronization primitives for thread safety, but each serves a different purpose:

**`lock` (syntactic sugar for `Monitor`):**

```csharp
private readonly object _sync = new();

lock (_sync)
{
    _balance += amount;  // only one thread at a time
}
```

Best for: Simple mutual exclusion within a single process. Lightweight, re-entrant.

**`SemaphoreSlim`:**

```csharp
private readonly SemaphoreSlim _semaphore = new(maxCount: 3);

await _semaphore.WaitAsync();
try
{
    await CallExternalApiAsync();  // max 3 concurrent calls
}
finally
{
    _semaphore.Release();
}
```

Best for: Throttling / limiting concurrency. Supports async (`WaitAsync`). "Allow N threads at a time."

**`Mutex`:**

Best for: Cross-process synchronization. Ensure only one instance of your application runs. Heavier than `lock` (kernel object).

**`ReaderWriterLockSlim`:**

Best for: Multiple readers OR one writer. Cache scenarios where reads vastly outnumber writes.

**Decision matrix:**

| Need | Use |
|------|-----|
| Simple mutual exclusion (same process) | `lock` |
| Async-compatible locking | `SemaphoreSlim(1, 1)` |
| Limit concurrent access to N | `SemaphoreSlim(N)` |
| Cross-process locking | `Mutex` |
| Many readers, few writers | `ReaderWriterLockSlim` |

**Critical rule:** `lock` is NOT async-compatible. You CANNOT `await` inside a `lock` block. Use `SemaphoreSlim` for async code:

```csharp
// WRONG — deadlock risk
lock (_sync)
{
    await DoSomethingAsync();  // COMPILE ERROR
}

// CORRECT
await _semaphore.WaitAsync();
try { await DoSomethingAsync(); }
finally { _semaphore.Release(); }
```

**Common mistake:** Locking on `this` or a `string`. Lock on a dedicated `private readonly object`. Locking on `this` means external code holding a reference to your object can also lock on it, causing unexpected deadlocks.

---

### Q27. What are `ConcurrentDictionary` and other concurrent collections?

The `System.Collections.Concurrent` namespace provides thread-safe collections that avoid explicit locking:

| Collection | Purpose | Non-concurrent equivalent |
|-----------|---------|--------------------------|
| `ConcurrentDictionary<K,V>` | Thread-safe key-value | `Dictionary<K,V>` |
| `ConcurrentQueue<T>` | Thread-safe FIFO | `Queue<T>` |
| `ConcurrentStack<T>` | Thread-safe LIFO | `Stack<T>` |
| `ConcurrentBag<T>` | Thread-safe unordered | `List<T>` (loosely) |
| `BlockingCollection<T>` | Producer-consumer with blocking | N/A |

**`ConcurrentDictionary` key methods:**

```csharp
var cache = new ConcurrentDictionary<string, Customer>();

// Atomic add-or-get
var customer = cache.GetOrAdd("key123", key => LoadFromDatabase(key));

// Atomic add-or-update
cache.AddOrUpdate("key123",
    addValueFactory: key => new Customer(),
    updateValueFactory: (key, existing) => { existing.LastAccess = DateTime.UtcNow; return existing; });
```

**Important caveat with `GetOrAdd`:**

The factory delegate is NOT executed under a lock. If two threads call `GetOrAdd` for the same missing key simultaneously, BOTH may execute the factory. Only one result is stored. This is by design — locking during factory execution could cause deadlocks. If the factory is expensive (database call), use `Lazy<T>`:

```csharp
var cache = new ConcurrentDictionary<string, Lazy<Customer>>();
var lazy = cache.GetOrAdd("key", k => new Lazy<Customer>(() => LoadFromDatabase(k)));
var customer = lazy.Value;  // only one thread actually executes the factory
```

**Common mistake:** Wrapping `ConcurrentDictionary` operations in `lock`. This defeats the purpose — the collection is already thread-safe. Adding external locks can actually cause deadlocks or reduce performance.

---

### Q28. Explain `Channels` in .NET.

`System.Threading.Channels` is a high-performance, async-compatible producer-consumer pattern — think of it as an in-memory message queue between tasks.

```csharp
var channel = Channel.CreateBounded<WorkItem>(new BoundedChannelOptions(100)
{
    FullMode = BoundedChannelFullMode.Wait  // block producer when full
});

// Producer
async Task ProduceAsync(ChannelWriter<WorkItem> writer)
{
    foreach (var item in GetItems())
    {
        await writer.WriteAsync(item);  // backpressure if channel is full
    }
    writer.Complete();
}

// Consumer
async Task ConsumeAsync(ChannelReader<WorkItem> reader)
{
    await foreach (var item in reader.ReadAllAsync())
    {
        await ProcessAsync(item);
    }
}
```

**Bounded vs Unbounded:**

- **Bounded** — fixed capacity, producers wait when full (backpressure). Use for production workloads.
- **Unbounded** — unlimited, producers never wait. Risk of OOM if consumers are slower.

**Why Channels over `BlockingCollection<T>`:**

- Channels are async-native (`WriteAsync`, `ReadAsync`)
- `BlockingCollection` blocks threads (wastes ThreadPool threads in ASP.NET Core)
- Channels support `IAsyncEnumerable` with `ReadAllAsync()`
- Much better performance in benchmarks

**Real-world use cases:**

- Background processing pipeline (log aggregation, event processing)
- Rate limiting (bounded channel as natural throttle)
- Fan-out scenarios (one producer, multiple consumers)
- SignalR message dispatch

---

### Q29. What is `IAsyncEnumerable<T>` and how does it differ from `IEnumerable<T>`?

`IAsyncEnumerable<T>` allows streaming results one at a time asynchronously — the producer yields items as they become available, and the consumer processes them without waiting for the entire collection.

```csharp
// Returns items one by one as database returns them
async IAsyncEnumerable<Product> GetProductsAsync()
{
    await using var connection = new SqlConnection(_connectionString);
    await using var reader = await command.ExecuteReaderAsync();
    
    while (await reader.ReadAsync())
    {
        yield return MapToProduct(reader);  // yields ONE item at a time
    }
}

// Consumer processes as items arrive
await foreach (var product in GetProductsAsync())
{
    ProcessProduct(product);  // doesn't wait for all products to load
}
```

**Key difference from `Task<IEnumerable<T>>`:**

```csharp
// Task<List> — waits for ALL 10,000 products, THEN returns
Task<List<Product>> GetAllAsync();  // memory: all 10K in memory at once

// IAsyncEnumerable — streams one at a time
IAsyncEnumerable<Product> GetAllAsync();  // memory: one product at a time
```

**Used in ASP.NET Core:**

ASP.NET Core controller actions can return `IAsyncEnumerable<T>`, and the framework will stream the JSON response:

```csharp
[HttpGet]
public async IAsyncEnumerable<Product> GetProducts()
{
    await foreach (var product in _repository.GetAllAsync())
    {
        yield return product;
    }
}
```

**Common mistake:** Calling `.ToListAsync()` on everything. If the consumer only needs to iterate once and doesn't need random access, streaming with `IAsyncEnumerable` saves significant memory.

---

### Q30. Explain `Parallel.ForEachAsync` and when to use it.

Introduced in .NET 6, `Parallel.ForEachAsync` is the modern way to process items concurrently with controlled parallelism and async support:

```csharp
var urls = GetUrlsToProcess();

await Parallel.ForEachAsync(urls,
    new ParallelOptions { MaxDegreeOfParallelism = 10 },
    async (url, cancellationToken) =>
    {
        var response = await _httpClient.GetAsync(url, cancellationToken);
        await ProcessResponseAsync(response);
    });
```

**How it differs from alternatives:**

| Approach | Async? | Controls parallelism? | Backpressure? |
|----------|--------|-----------------------|---------------|
| `Parallel.ForEach` | No (blocks threads) | Yes | Yes |
| `Task.WhenAll` | Yes | No (all at once) | No |
| `Parallel.ForEachAsync` | Yes | Yes | Yes |
| `SemaphoreSlim` loop | Yes | Yes (manual) | Yes |

**When NOT to use in ASP.NET Core:**

`Parallel.ForEachAsync` uses ThreadPool threads. In ASP.NET Core, those same threads serve HTTP requests. Using aggressive parallelism (`MaxDegreeOfParallelism = 100`) in a web endpoint can starve the ThreadPool and reduce overall throughput.

Use it in:
- Background services / hosted services
- CLI tools
- Startup initialization
- Batch processing

**Common mistake:** Not setting `MaxDegreeOfParallelism`. The default goes up to `Environment.ProcessorCount`, which might overwhelm downstream services or databases.

---

### Q31. What is the `record` type's `with` expression and positional syntax?

**Positional syntax** — constructor-like declaration:

```csharp
public record OrderEvent(string OrderId, DateTime Timestamp, string EventType);

var created = new OrderEvent("ORD-123", DateTime.UtcNow, "Created");
```

The compiler generates:
- A constructor with all parameters
- `Deconstruct` method for tuple-like decomposition
- Init-only properties for each parameter

**`with` expression** — non-destructive mutation:

```csharp
var shipped = created with { EventType = "Shipped", Timestamp = DateTime.UtcNow };
// created is UNCHANGED
// shipped is a NEW object with modified EventType and Timestamp
```

**Deep copy behavior:**

`with` creates a SHALLOW copy. Reference-type properties share the same reference:

```csharp
public record Order(string Id, List<string> Items);

var order1 = new Order("1", new List<string> { "A", "B" });
var order2 = order1 with { Id = "2" };
order2.Items.Add("C");

// order1.Items ALSO contains "C" — same list reference!
```

**Follow-up:** *"How do records affect equality?"*

Records use **value-based equality** — two record instances are equal if ALL their properties are equal:

```csharp
var e1 = new OrderEvent("ORD-123", timestamp, "Created");
var e2 = new OrderEvent("ORD-123", timestamp, "Created");
Console.WriteLine(e1 == e2);  // true (value equality)

// Compare with class behavior:
var c1 = new OrderClass("ORD-123", timestamp, "Created");
var c2 = new OrderClass("ORD-123", timestamp, "Created");
Console.WriteLine(c1 == c2);  // false (reference equality)
```

---

### Q32. Explain covariance and contravariance in generics.

**Covariance (`out`)** — "output position." If `Dog` is a `Animal`, then `IEnumerable<Dog>` is an `IEnumerable<Animal>`.

```csharp
IEnumerable<Dog> dogs = GetDogs();
IEnumerable<Animal> animals = dogs;  // OK: covariance (out T)

// Works because IEnumerable only OUTPUTS T (returns it), never consumes it
```

**Contravariance (`in`)** — "input position." If `Dog` is an `Animal`, then `Action<Animal>` can be used as `Action<Dog>`.

```csharp
Action<Animal> feedAnimal = a => Console.WriteLine($"Feeding {a.Name}");
Action<Dog> feedDog = feedAnimal;  // OK: contravariance (in T)
feedDog(new Dog("Rex"));

// Works because Action only CONSUMES T (takes it as parameter), never returns it
```

**The rule:**

- `out T` — T appears only in **return** positions (covariant)
- `in T` — T appears only in **parameter** positions (contravariant)
- If T appears in BOTH positions, it must be **invariant** (no variance)

**Real .NET examples:**

```csharp
// Covariant (out) — only produces T
IEnumerable<out T>
IReadOnlyList<out T>
Func<out TResult>

// Contravariant (in) — only consumes T
Action<in T>
IComparer<in T>
IEqualityComparer<in T>

// Invariant — both produces and consumes T
List<T>            // has Add(T) and T this[int]
IList<T>           // same
```

**Why `List<T>` is invariant:**

`List<Dog>` cannot be a `List<Animal>` because you could do `animals.Add(new Cat())`, which would put a Cat in a List of Dogs.

**Common mistake:** Confusing variance with inheritance. Variance is about GENERIC TYPE PARAMETERS, not about the types themselves. `List<Dog>` does not inherit `List<Animal>`.

---

### Q33. What are `init` properties and `required` members?

**`init` (C# 9)** — An init-only property can be set during object initialization but becomes read-only afterward:

```csharp
public class Configuration
{
    public string ConnectionString { get; init; }
    public int MaxRetries { get; init; }
}

var config = new Configuration
{
    ConnectionString = "Server=...",
    MaxRetries = 3
};

// config.ConnectionString = "other";  // COMPILE ERROR — init only
```

**`required` (C# 11)** — Forces the caller to set the property during initialization:

```csharp
public class CreateOrderRequest
{
    public required string CustomerId { get; init; }
    public required string ProductId { get; init; }
    public string? Notes { get; init; }  // optional
}

// var order = new CreateOrderRequest();  // COMPILE ERROR — required members not set

var order = new CreateOrderRequest
{
    CustomerId = "C-123",
    ProductId = "P-456"
};  // OK
```

**Why these exist:**

Before `init` and `required`, you had two imperfect choices:
1. Constructor parameters — verbose for types with many properties
2. Public setters — mutable after creation, no way to enforce required fields

`required init` gives you: compile-time enforcement + object initializer syntax + immutability after construction.

**Production use case:** DTOs, configuration objects, command/query objects in CQRS — anywhere you want "set once during creation, never change."

---

### Q34. What is `ref struct` and `stackalloc`?

**`ref struct`** — A struct that is GUARANTEED to live on the stack only. It cannot be boxed, used as a field in a class, captured by a lambda, or used in async methods.

```csharp
public ref struct SpanWrapper
{
    private Span<byte> _data;
    
    public SpanWrapper(Span<byte> data) => _data = data;
}
```

`Span<T>` itself is a `ref struct`. This is WHY it has those restrictions.

**`stackalloc`** — Allocates memory on the stack. No GC pressure. Extremely fast. Automatically freed when the method returns.

```csharp
// Stack allocation — zero GC impact
Span<byte> buffer = stackalloc byte[256];

// Use for small, temporary buffers
Span<char> chars = stackalloc char[64];
input.AsSpan().ToLower(chars, CultureInfo.InvariantCulture);
```

**When to use `stackalloc`:**

- Small buffers (< 1KB generally)
- Performance-critical paths
- Parsing, encoding, hashing operations
- When you want ZERO heap allocations

**Danger:**

- **Stack overflow risk** — the stack is ~1MB by default. Allocating large amounts crashes
- C# 7.2+ allows `stackalloc` with `Span<T>`, which prevents the buffer from escaping the stack (safe)
- In older C#, `stackalloc` required `unsafe` context

**Common mistake:** Using `stackalloc` for large or variable-size buffers. Use a threshold pattern:

```csharp
Span<byte> buffer = size <= 256
    ? stackalloc byte[size]    // small: stack
    : new byte[size];          // large: heap
```

---

### Q35. Explain `static abstract` members in interfaces (C# 11).

This enables interfaces to define contracts for STATIC behavior — the type itself must satisfy the contract, not instances.

```csharp
public interface IParsable<TSelf> where TSelf : IParsable<TSelf>
{
    static abstract TSelf Parse(string s);
    static abstract bool TryParse(string s, out TSelf result);
}

public record Temperature : IParsable<Temperature>
{
    public double Value { get; init; }
    
    public static Temperature Parse(string s)
        => new() { Value = double.Parse(s) };
    
    public static bool TryParse(string s, out Temperature result)
    {
        if (double.TryParse(s, out var value))
        {
            result = new Temperature { Value = value };
            return true;
        }
        result = default;
        return false;
    }
}
```

**The killer use case — Generic Math (C# 11 / .NET 7):**

```csharp
// Before C# 11: impossible to write generic math
T Sum<T>(IEnumerable<T> values) where T : ???  // no constraint for "+"

// After C# 11:
T Sum<T>(IEnumerable<T> values) where T : INumber<T>
{
    T result = T.Zero;           // static abstract member
    foreach (var value in values)
        result += value;          // operator defined via static abstract
    return result;
}

// Works with int, double, decimal — any numeric type
var intSum = Sum(new[] { 1, 2, 3 });           // 6
var decimalSum = Sum(new[] { 1.5m, 2.5m });    // 4.0
```

**Why this matters:** Before this feature, you could not write generic algorithms over numeric types. You had to write separate methods for `int`, `double`, `decimal`, etc., or use ugly workarounds with `dynamic`.

---

### Q36. What are `global using` and `file-scoped namespaces`?

**`global using` (C# 10)** — A using directive that applies to ALL files in the project:

```csharp
// In GlobalUsings.cs (or any file)
global using System.Collections.Generic;
global using Microsoft.Extensions.Logging;
global using MyApp.Domain.Models;
```

Now every `.cs` file in the project can use `List<T>`, `ILogger`, and `Customer` without individual using statements.

**Implicit usings** — .NET 6+ projects auto-generate global usings for common namespaces:

```xml
<!-- In .csproj -->
<ImplicitUsings>enable</ImplicitUsings>
```

This auto-imports: `System`, `System.Collections.Generic`, `System.Linq`, `System.Threading.Tasks`, etc.

**File-scoped namespaces (C# 10):**

```csharp
// Before — indented block
namespace MyApp.Services
{
    public class OrderService
    {
        // everything indented one level
    }
}

// After — one line, no extra indentation
namespace MyApp.Services;

public class OrderService
{
    // saved one indentation level for the entire file
}
```

**Impact:** Saves one indentation level across the entire file. Every line in every file in your project shifts left by 4 characters. This is a massive readability improvement across a large codebase.

---

### Q37. Explain `ReadOnlySpan<T>`, `ReadOnlyMemory<T>`, and immutability guarantees.

These are the read-only counterparts to `Span<T>` and `Memory<T>`:

| Mutable | Immutable | Purpose |
|---------|-----------|---------|
| `Span<T>` | `ReadOnlySpan<T>` | Read-only view over contiguous memory |
| `Memory<T>` | `ReadOnlyMemory<T>` | Same, but can be stored on heap |

```csharp
string text = "Hello World";
ReadOnlySpan<char> span = text.AsSpan();   // cannot modify the characters
// span[0] = 'X';  // COMPILE ERROR

void ProcessData(ReadOnlySpan<byte> data)
{
    // caller guarantees we cannot modify the original buffer
    byte first = data[0];   // read OK
    // data[0] = 0;         // COMPILE ERROR
}
```

**Why this matters:**

When you pass `Span<T>` to a method, the callee can modify the original data. `ReadOnlySpan<T>` enforces immutability at the type system level — the compiler prevents writes.

**`string` is backed by `ReadOnlySpan<char>`:**

Since C# 10, strings and `ReadOnlySpan<char>` are deeply interoperable:

```csharp
ReadOnlySpan<char> span = "Hello";     // implicit conversion
bool starts = span.StartsWith("He");   // no allocation
```

**Production pattern — parsing without allocation:**

```csharp
void ParseLogLine(ReadOnlySpan<char> line)
{
    int pipeIndex = line.IndexOf('|');
    ReadOnlySpan<char> timestamp = line[..pipeIndex];
    ReadOnlySpan<char> message = line[(pipeIndex + 1)..];
    // zero allocations — working with slices of the original buffer
}
```

---

### Q38. What are source generators?

Source generators are **compile-time code generation** plugins. They inspect your code and produce additional C# files that become part of your compilation — no runtime reflection needed.

**How they work:**

```
Your Code → Compiler → Source Generator analyzes your code
                      → Generator emits new .cs files
                      → Compiler compiles everything together
```

**Built-in source generators in .NET:**

| Generator | What it replaces |
|-----------|-----------------|
| `System.Text.Json` source gen | Reflection-based JSON serialization |
| `LoggerMessage` source gen | Runtime string formatting for logging |
| `RegexGenerator` | Runtime regex compilation |
| `LibraryImport` | P/Invoke marshalling |

**Example — `LoggerMessage` source generator:**

```csharp
public static partial class LogMessages
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Processing order {OrderId}")]
    public static partial void ProcessingOrder(this ILogger logger, string orderId);
}

// Usage — zero allocation, fastest possible logging
logger.ProcessingOrder("ORD-123");
```

The source generator emits optimized code that:
- Skips string interpolation if the log level is disabled
- Avoids boxing of value type parameters
- Uses cached delegates

**Performance impact:** Source generators eliminate the 50-100x cost of reflection. `System.Text.Json` with source gen is 2-3x faster than reflection mode and produces zero garbage.

**Common mistake:** Not enabling source generators for `System.Text.Json` in production. The reflection-based serializer is fine for development, but in high-throughput services, it is a measurable performance bottleneck.

---

### Q39. Explain `Interlocked` operations and when to use them.

`Interlocked` provides atomic operations — thread-safe without locks. They compile to single CPU instructions that cannot be interrupted.

```csharp
private int _requestCount;

// Atomic increment — no lock needed
Interlocked.Increment(ref _requestCount);

// Atomic decrement
Interlocked.Decrement(ref _requestCount);

// Atomic exchange (set and return old value)
var previousValue = Interlocked.Exchange(ref _requestCount, 0);

// Atomic compare-and-swap (CAS)
Interlocked.CompareExchange(ref _requestCount, newValue: 100, comparand: 0);
// Sets to 100 ONLY IF current value is 0
```

**When to use Interlocked vs lock:**

- **Single variable, simple operation** → `Interlocked` (faster, no contention)
- **Multiple variables or complex logic** → `lock` (consistency across operations)

```csharp
// Interlocked: perfect for counters, flags
Interlocked.Increment(ref _count);

// lock: needed when multiple fields must be consistent
lock (_sync)
{
    _balance -= amount;
    _lastTransaction = DateTime.UtcNow;
    _transactionCount++;
}
// All three must update atomically — Interlocked cannot do this
```

**Common mistake:** Using `lock` for simple counters. `lock` involves a kernel transition if contended. `Interlocked` is a single CPU instruction and never blocks other threads.

---

### Q40. What are `Frozen` collections in .NET 8?

`FrozenDictionary<K,V>` and `FrozenSet<T>` are **read-only collections optimized for read performance after creation**.

```csharp
var config = new Dictionary<string, string>
{
    ["TimeoutMs"] = "5000",
    ["MaxRetries"] = "3",
    ["Region"] = "ap-south-1"
};

FrozenDictionary<string, string> frozen = config.ToFrozenDictionary();
// Creation is slow (optimizes internal structure)
// Lookups are FASTER than Dictionary after creation
```

**Performance characteristics:**

| Operation | Dictionary | FrozenDictionary |
|-----------|-----------|-----------------|
| Creation | Fast | Slow (optimizes layout) |
| Lookup | Fast | Faster (10-80% depending on data) |
| Add/Remove | Supported | Not supported (immutable) |

**When to use:**

- Configuration dictionaries loaded once at startup
- Static lookup tables (country codes, error mappings)
- Feature flags, permission maps
- Any dictionary that is populated once and read millions of times

**How it works internally:**

During creation, `FrozenDictionary` analyzes the key distribution and picks the optimal hash strategy. It might use length-based hashing, ordinal substring comparison, or other specialized strategies that `Dictionary` cannot use because `Dictionary` must support mutations.

**Common mistake:** Using `FrozenDictionary` for collections that change frequently. The creation cost is high — it only pays off when reads vastly outnumber writes.

---

*End of Section 1 (C# Language). Continue to Section 2: .NET Core Runtime & Architecture → File 3.*
