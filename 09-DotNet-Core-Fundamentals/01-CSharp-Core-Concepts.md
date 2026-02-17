# Section 1: C# Language — Basic & Intermediate

> **Part 1 of 8** — .NET Core Fundamentals Interview Guide
> For Senior .NET Developers preparing for top-tier product company interviews

---

## BASIC

---

### Q1. Explain the four pillars of OOP with real .NET examples.

**Encapsulation** — Hiding internal state and requiring interaction through public methods. A `BankAccount` class exposes `Deposit()` and `Withdraw()` while keeping `_balance` private. The caller cannot arbitrarily set the balance to negative.

**Abstraction** — Exposing only what matters. `HttpClient` lets you call `GetAsync()` without knowing anything about TCP sockets, DNS resolution, or connection pooling. You work with the abstraction, not the implementation.

**Inheritance** — Creating specialized types from general ones. `ControllerBase` in ASP.NET Core provides `Ok()`, `BadRequest()`, and your controller inherits it. But in production .NET, you rarely build deep inheritance hierarchies — prefer composition.

**Polymorphism** — Same interface, different behavior. `ILogger` can be backed by Console, Serilog, or NLog. Your code calls `_logger.LogInformation()` and does not know or care which provider runs behind it.

**Common follow-up:** *"When would you prefer composition over inheritance?"*

Inheritance creates tight coupling. If `PremiumCustomer : Customer` and you later need `PremiumVendor`, you cannot reuse `Premium` behavior because it is locked inside the `Customer` hierarchy. Composition (`IPremiumBehavior` as a dependency) allows you to attach the behavior to any entity.

**Common mistake:** Candidates describe OOP textbook definitions without connecting them to actual .NET code. Interviewers want to see that you USE these concepts daily, not that you memorized them.

---

### Q2. What is the difference between `interface` and `abstract class` in C#?

| Aspect | Interface | Abstract Class |
|--------|-----------|----------------|
| Multiple inheritance | A class can implement multiple interfaces | A class can inherit only one abstract class |
| Default implementation | Supported since C# 8 (default interface members) | Always supported |
| Fields | Cannot have instance fields | Can have instance fields |
| Constructors | Cannot have constructors | Can have constructors |
| Access modifiers | All members are public by default (C# 8+ allows others) | Members can have any access modifier |
| State | Cannot hold state | Can hold state |
| Versioning | Adding members breaks implementers (unless default) | Adding virtual members does not break inheritors |

**When to use which:**

Use **interfaces** when you define a contract that multiple unrelated types implement. `IRepository<T>` might be implemented by `SqlRepository`, `MongoRepository`, `InMemoryRepository` — these share no inheritance relationship.

Use **abstract classes** when you have shared state or behavior across related types. If every `PaymentProcessor` needs a `_retryPolicy` field and a `ValidateAmount()` method, an abstract class avoids duplication.

**Since C# 8, interfaces can have default implementations.** This blurs the line. The key difference is still STATE — interfaces cannot hold instance fields.

**Follow-up:** *"Can you have a static abstract member in an interface?"*

Yes, since C# 11. `static abstract` members in interfaces enable generic math (`INumber<T>`) and other patterns where the contract requires a static method.

```csharp
public interface IParsable<TSelf> where TSelf : IParsable<TSelf>
{
    static abstract TSelf Parse(string s);
}
```

---

### Q3. Explain value types vs reference types.

**Value types** (`struct`, `int`, `bool`, `enum`, `DateTime`, `decimal`) are stored on the stack (when local variables) or inline within the containing object. Assignment copies the entire value.

**Reference types** (`class`, `string`, `array`, `delegate`, `object`) are stored on the managed heap. Variables hold a reference (pointer) to the heap object. Assignment copies the reference, not the object.

```
Value type:
    int a = 5;
    int b = a;    // b gets its own copy of 5
    b = 10;       // a is still 5

Reference type:
    var list1 = new List<int> { 1, 2, 3 };
    var list2 = list1;    // list2 points to the SAME object
    list2.Add(4);         // list1 now also contains 4
```

**Why this matters in production:**

1. **Method parameters:** Passing a `struct` copies it. Passing a `class` passes the reference. If a method modifies a struct parameter, the caller's copy is unaffected (unless `ref`).

2. **Collections:** A `List<DateTime>` stores values inline (contiguous memory, cache-friendly). A `List<Customer>` stores references (objects scattered on heap, cache-unfriendly).

3. **Equality:** Value types use structural equality by default (`Equals` compares fields). Reference types use referential equality by default (`Equals` compares pointer addresses).

**Common mistake:** Saying "value types are always on the stack." Not true. A `DateTime` field inside a class lives on the heap WITH the class object. Stack vs heap is about the variable's lifetime, not the type.

**Follow-up:** *"What about `record struct` vs `record class`?"*

`record class` — reference type with value-based equality (default since C# 9).
`record struct` — value type with value-based equality (C# 10+).
Both generate `Equals`, `GetHashCode`, and `ToString` automatically.

---

### Q4. What is boxing and unboxing? Why does it matter?

**Boxing** — Converting a value type to `object` or an interface type. The runtime allocates a new object on the heap, copies the value into it, and returns a reference.

**Unboxing** — Extracting the value type from the boxed object. Requires an explicit cast and type check.

```csharp
int x = 42;
object boxed = x;        // boxing: heap allocation
int y = (int)boxed;      // unboxing: type check + copy
```

**Why it matters in production:**

1. **Performance:** Each boxing operation allocates ~16 bytes on the heap (object header + value). In a hot loop processing millions of items, this creates enormous GC pressure.

2. **Hidden boxing:** This is the real danger. Examples:
   - `string.Format("{0}", myInt)` — boxes the int
   - `ArrayList.Add(42)` — boxes (ArrayList stores `object`)
   - `Dictionary<string, object>` — any value type stored here gets boxed
   - Calling `GetHashCode()` or `ToString()` on a struct through an interface reference can box

3. **Generics eliminate boxing:** `List<int>` stores ints inline, no boxing. This is why generic collections replaced non-generic ones.

**Common mistake:** Not recognizing hidden boxing in LINQ queries: `.Where(x => x.Equals(someValue))` on a `List<int>` can trigger boxing if the compiler resolves to `object.Equals`.

**Follow-up:** *"How do you detect boxing in production code?"*

Use a .NET analyzer like `Microsoft.CodeAnalysis.BannedApiAnalyzers`, or tools like BenchmarkDotNet and dotMemory. The `CA1859` analyzer specifically flags boxing in common patterns.

---

### Q5. Explain `ref`, `out`, and `in` parameters.

All three pass parameters by reference (the method receives a pointer to the variable, not a copy). The difference is the CONTRACT:

| Modifier | Caller must initialize? | Method can read? | Method must assign? |
|----------|------------------------|-------------------|---------------------|
| `ref` | Yes | Yes | No |
| `out` | No | No (before assignment) | Yes |
| `in` | Yes | Yes | No (read-only) |

**`ref`** — Bidirectional. Both caller and method can read and write. Used when you need the method to modify the caller's variable.

```csharp
void Swap(ref int a, ref int b)
{
    (a, b) = (b, a);
}
```

**`out`** — Output only. The method MUST assign before returning. The caller does not need to initialize. Used for the "Try" pattern.

```csharp
if (int.TryParse(input, out int result))
{
    // result is guaranteed to be assigned here
}
```

**`in`** — Read-only reference. Prevents the method from modifying the value. Used for large structs to avoid copying while guaranteeing immutability.

```csharp
double CalculateDistance(in Point3D a, in Point3D b)
{
    // a and b are passed by reference (no copy)
    // but cannot be modified
}
```

**When to use `in`:**

Only for large value types (generally > 16 bytes). For `int` or `bool`, passing by value is faster than passing a pointer because the pointer itself is 8 bytes, and there is no copy-saving benefit.

**Common mistake:** Using `ref` when `out` is appropriate. If the method fully assigns the variable and the caller does not need to pre-initialize, use `out` — it communicates intent better.

---

### Q6. What is the difference between `String` and `StringBuilder`?

`String` is **immutable**. Every modification (concatenation, replace, trim) creates a NEW string object on the heap. The old string becomes garbage.

```csharp
string s = "Hello";
s += " World";    // "Hello" becomes garbage, new "Hello World" allocated
s += "!";         // "Hello World" becomes garbage, new "Hello World!" allocated
```

`StringBuilder` is **mutable**. It maintains an internal `char[]` buffer and modifies it in place. When the buffer is full, it doubles in size (amortized O(1) append).

**When to use which:**

- **Few concatenations (2-3):** Use `string`. The allocation cost is negligible and the code is clearer.
- **Loop concatenation or many appends:** Use `StringBuilder`. Building an HTML template with 50 appends creates 50 garbage strings with `+` but zero garbage with `StringBuilder`.
- **String interpolation (`$""`):** Fine for a few variables. The compiler optimizes simple cases.
- **C# 10+ with `DefaultInterpolatedStringHandler`:** String interpolation in .NET 6+ is now optimized to avoid allocations in many cases, making it faster than `StringBuilder` for simple scenarios.

**Performance numbers (approximate):**

```
Concatenating 10,000 strings:
    string +=         : ~50ms, 10,000 allocations
    StringBuilder     : ~0.2ms, ~5 allocations (buffer resizes)
```

**Common mistake:** Using `StringBuilder` for 2-3 concatenations. The overhead of creating the `StringBuilder` object and its buffer outweighs the benefit. Also, candidates forget that `string.Concat()` and `string.Join()` are optimized and often better than both.

---

### Q7. Explain `IEnumerable<T>` vs `IQueryable<T>`.

This is one of the most important distinctions in .NET.

**`IEnumerable<T>`** — In-memory iteration. Operations execute in YOUR process using LINQ to Objects. The entire dataset must be loaded into memory before filtering.

**`IQueryable<T>`** — Remote query composition. Operations build an **expression tree** that is translated to a query language (SQL, etc.) and executed on the REMOTE system (database). Only matching results are transferred.

```csharp
// IEnumerable: loads ALL 1 million customers, then filters in memory
IEnumerable<Customer> customers = dbContext.Customers.AsEnumerable();
var result = customers.Where(c => c.City == "Mumbai");
// SQL: SELECT * FROM Customers   (ALL rows transferred)

// IQueryable: database filters, only matching rows transferred
IQueryable<Customer> customers = dbContext.Customers;
var result = customers.Where(c => c.City == "Mumbai");
// SQL: SELECT * FROM Customers WHERE City = 'Mumbai'
```

**Key differences:**

| Aspect | IEnumerable | IQueryable |
|--------|------------|------------|
| Execution | In-process | Remote (database, API) |
| Filtering | App filters after loading all data | Data source filters before returning |
| Expression type | `Func<T, bool>` (compiled delegate) | `Expression<Func<T, bool>>` (expression tree) |
| Extension methods | `System.Linq.Enumerable` | `System.Linq.Queryable` |
| Performance | O(n) always | Depends on database indexing |

**When this bites you in production:**

Repository methods returning `IEnumerable<T>` instead of `IQueryable<T>` mean that ANY `.Where()`, `.OrderBy()`, or `.Take()` added by the caller runs in memory. You load 1 million rows to return 10.

**Follow-up:** *"Can you convert between them?"*

`IQueryable<T>` inherits from `IEnumerable<T>`, so any `IQueryable` IS an `IEnumerable`. Calling `.AsEnumerable()` forces subsequent operations to run in memory. Calling `.AsQueryable()` wraps an in-memory sequence as `IQueryable` but does NOT magically make it query a database.

**Common mistake:** Calling `.ToList()` too early in a query chain, which materializes results and forces all subsequent operations into memory.

---

### Q8. What are `delegates` in C#?

A delegate is a **type-safe function pointer**. It holds a reference to a method (or multiple methods) and allows you to invoke that method indirectly.

```csharp
// Define a delegate type
public delegate bool Predicate(int value);

// Use it
Predicate isPositive = x => x > 0;
bool result = isPositive(5);  // true
```

**Built-in delegate types (you should almost never define custom delegates):**

| Delegate | Signature | Use case |
|----------|-----------|----------|
| `Action` | `void Method()` | Fire-and-forget callbacks |
| `Action<T>` | `void Method(T arg)` | Side effects with input |
| `Func<TResult>` | `TResult Method()` | Computation returning a value |
| `Func<T, TResult>` | `TResult Method(T arg)` | Transformation / predicate |
| `Predicate<T>` | `bool Method(T arg)` | Boolean test (specialized Func) |

**Multicast delegates** — A delegate can hold references to MULTIPLE methods. Invoking it calls them all in order. Events are built on this.

```csharp
Action<string> logChain = Console.WriteLine;
logChain += msg => File.AppendAllText("log.txt", msg);
logChain("Hello");  // writes to console AND file
```

**Where delegates are used in production:**

- LINQ (`.Where(x => x.IsActive)` — the lambda IS a delegate)
- Callbacks (`HttpClient.SendAsync` with completion handler)
- Strategy pattern (injecting behavior without creating a class)
- Event handlers

**Follow-up:** *"What is the difference between `Func<T, bool>` and `Expression<Func<T, bool>>`?"*

`Func` is a compiled delegate — executable code. `Expression<Func>` is a data structure (expression tree) representing the code structure. EF Core needs expression trees to translate your C# lambda into SQL. If you pass `Func` to `IQueryable.Where()`, it cannot be translated to SQL and evaluates in memory.

---

### Q9. What are events and how do they differ from delegates?

An **event** is a delegate with restrictions. It is a wrapper that enforces the publisher-subscriber pattern:

| Aspect | Delegate field | Event |
|--------|---------------|-------|
| Outside class can invoke? | Yes | No (only the declaring class can raise) |
| Outside class can assign `=`? | Yes (replaces all subscribers) | No (only `+=` and `-=` allowed) |
| Encapsulation | None | Enforced |

```csharp
public class Button
{
    // Event — outsiders can subscribe but cannot invoke or replace
    public event EventHandler Clicked;

    public void SimulateClick()
    {
        Clicked?.Invoke(this, EventArgs.Empty);  // only Button can raise
    }
}

// Usage
button.Clicked += (sender, e) => Console.WriteLine("Clicked!");
// button.Clicked();        // COMPILE ERROR — cannot invoke from outside
// button.Clicked = null;   // COMPILE ERROR — cannot replace from outside
```

**Why events exist:**

Without the `event` keyword, any subscriber could accidentally write `button.Clicked = myHandler` (using `=` instead of `+=`), which REPLACES all other subscribers. In a large system, this bug is catastrophic and nearly impossible to debug.

**Common mistake:** Not unsubscribing from events, causing memory leaks. If object A subscribes to object B's event, B holds a reference to A. Even if A is "done," B's event delegate keeps A alive. In long-lived objects (singletons, static events), this causes memory leaks.

**Follow-up:** *"How do you prevent event memory leaks?"*

Use `WeakEventManager` (WPF), implement `IDisposable` and unsubscribe in `Dispose()`, or use newer patterns like `IObservable<T>` (Reactive Extensions).

---

### Q10. Explain `sealed` classes.

A `sealed` class cannot be inherited. You are declaring "this class is the final version — no subclassing allowed."

```csharp
public sealed class ConnectionStringValidator
{
    // No one can inherit and override behavior
}
```

**Why use sealed:**

1. **Performance:** The JIT compiler can devirtualize method calls on sealed types. Instead of a virtual dispatch (indirect jump through vtable), it can emit a direct call. This saves ~2-5 nanoseconds per call, which matters in hot paths.

2. **Security:** Prevents subclasses from overriding security-critical methods. If `PasswordHasher` is sealed, no one can create `WeakPasswordHasher : PasswordHasher` that silently weakens hashing.

3. **Design clarity:** Not every class is designed for inheritance. Inheritance requires careful design (virtual methods, protected state). If you have not designed for it, seal the class.

**Real-world examples in .NET:** `String`, `StringBuilder`, `HttpClient` (many framework types are sealed).

**C# team recommendation:** Make classes sealed by default unless you specifically design for inheritance. This is the opposite of the default behavior (classes are unsealed by default), which is why many consider it a language design mistake.

**Follow-up:** *"Can you seal individual methods?"*

Yes. In a derived class, you can `sealed override` a method to prevent further overriding:

```csharp
public class Base
{
    public virtual void Process() { }
}

public class Middle : Base
{
    public sealed override void Process() { }  // no further overriding
}
```

---

## INTERMEDIATE

---

### Q11. Explain `Func`, `Action`, and `Predicate` with real-world examples.

These are the three built-in generic delegate types that cover 99% of delegate needs:

**`Action<T...>`** — Takes input, returns `void`. Used for side effects.

```csharp
// Logging callback
Action<string> log = message => Console.WriteLine($"[{DateTime.UtcNow}] {message}");

// Event handler for order processing
Action<Order> processOrder = order =>
{
    order.Status = "Processing";
    _repository.Save(order);
    _emailService.SendConfirmation(order);
};
```

**`Func<T..., TResult>`** — Takes input, returns a value. Used for transformations and computations.

```csharp
// Price calculator
Func<decimal, decimal, decimal> calculateTotal =
    (price, taxRate) => price * (1 + taxRate);

// Retry delay strategy
Func<int, TimeSpan> exponentialBackoff =
    attempt => TimeSpan.FromSeconds(Math.Pow(2, attempt));
```

**`Predicate<T>`** — Takes input, returns `bool`. Specialized `Func<T, bool>`.

```csharp
// Validation rule
Predicate<string> isValidEmail =
    email => email.Contains("@") && email.Contains(".");

// Used in List<T>.FindAll
var activeUsers = users.FindAll(u => u.IsActive);
```

**Why Predicate exists if we have Func<T, bool>:**

Historical reasons. `Predicate<T>` was introduced in .NET 2.0 (before `Func` existed). Today, LINQ uses `Func<T, bool>` everywhere. `Predicate<T>` is mainly used by `List<T>` methods (`Find`, `FindAll`, `Exists`, `RemoveAll`).

**Common mistake:** Defining custom delegates when `Func`/`Action` work perfectly. Custom delegates only make sense when the delegate name communicates domain meaning (rare).

---

### Q12. What is `record` in C#? When would you use it?

A `record` is a reference type (by default) that provides **value-based equality** and **immutability** by design.

```csharp
public record CustomerDto(string Name, string Email, string City);

var c1 = new CustomerDto("Ashutosh", "ash@email.com", "Delhi");
var c2 = new CustomerDto("Ashutosh", "ash@email.com", "Delhi");

Console.WriteLine(c1 == c2);       // true (value equality, not reference)
Console.WriteLine(c1.ToString());   // CustomerDto { Name = Ashutosh, Email = ash@email.com, City = Delhi }
```

**What the compiler generates for you:**

- `Equals()` and `GetHashCode()` — based on ALL property values
- `==` and `!=` operators — delegate to `Equals`
- `ToString()` — human-readable with all property values
- `Deconstruct()` — enables pattern matching
- `with` expression — creates a copy with modifications

```csharp
var updated = c1 with { City = "Mumbai" };
// c1 is unchanged, updated has City = "Mumbai"
```

**When to use records:**

| Use Case | Use Record? |
|----------|------------|
| DTOs / API response models | ✅ Yes |
| Domain events | ✅ Yes |
| Value objects (DDD) | ✅ Yes |
| Configuration objects | ✅ Yes |
| Entity with identity (database row) | ❌ No (identity-based equality needed) |
| Mutable state objects | ❌ No |

**`record` vs `record struct` vs `record class`:**

- `record` / `record class` — reference type, heap allocated (C# 9)
- `record struct` — value type, stack allocated (C# 10)

**Common mistake:** Using records for EF Core entities. EF Core uses reference equality for change tracking. Records use value equality, which breaks change tracking — the context thinks two different objects with the same properties are the "same" entity.

---

### Q13. Explain nullable reference types.

Introduced in C# 8, nullable reference types are a **compile-time safety feature** that helps you catch `NullReferenceException` before runtime.

When enabled (`<Nullable>enable</Nullable>` in `.csproj`), reference types are non-nullable by default:

```csharp
string name = null;          // WARNING: assigning null to non-nullable
string? nickname = null;     // OK: explicitly nullable

void Greet(string name)      // name is guaranteed non-null by contract
{
    Console.WriteLine(name.Length);  // safe, no null check needed
}

void Process(string? input)  // input might be null
{
    Console.WriteLine(input.Length);   // WARNING: possible null dereference
    Console.WriteLine(input?.Length);  // OK: null-conditional
    
    if (input is not null)
    {
        Console.WriteLine(input.Length);  // OK: compiler tracks null state
    }
}
```

**Critical insight:** This is a COMPILER FEATURE, not a runtime feature. There is no runtime enforcement. You can still pass null to a non-nullable parameter using `null!` (null-forgiving operator) or from code that does not have nullable enabled. The annotations are a *contract*, not a *guarantee*.

**Why this matters in production:**

- APIs receiving external data (HTTP requests, database results, deserialization) can always produce null regardless of annotations
- Always validate external inputs at the trust boundary
- Internal code within your project CAN rely on annotations because the compiler enforces them

**Common mistake:** Thinking `string name` is guaranteed non-null at runtime. It is only guaranteed at compile-time within nullable-enabled code. Interop with libraries, reflection, or deserialization can violate the contract.

**Follow-up:** *"What is the null-forgiving operator `!`?"*

`string name = GetName()!` — tells the compiler "I know this is not null, trust me." Use sparingly, only when you have external knowledge the compiler cannot infer.

---

### Q14. Explain `async` / `await` fundamentals.

`async`/`await` is a **compiler-generated state machine** that allows writing asynchronous code that looks synchronous.

```csharp
public async Task<Customer> GetCustomerAsync(int id)
{
    var customer = await _repository.FindByIdAsync(id);  // yields thread
    var orders = await _orderService.GetOrdersAsync(id); // yields thread
    customer.Orders = orders;
    return customer;
}
```

**What actually happens:**

1. Method runs synchronously until the first `await` that encounters an incomplete `Task`
2. The method returns to the caller immediately, giving back the thread
3. When the awaited operation completes, the **continuation** (rest of the method) is scheduled
4. The continuation may run on a different thread (in ASP.NET Core, which has no `SynchronizationContext`)

**What `async` does NOT do:**

- It does NOT create a new thread
- It does NOT make CPU-bound work faster
- It does NOT parallelize code (sequential `await` is still sequential)

**What `async` DOES do:**

- Frees threads during I/O waits (database calls, HTTP calls, file I/O)
- In ASP.NET Core, this means the thread that handled your request goes back to the thread pool and can handle OTHER requests while your database call is in flight
- Enables massive scalability for I/O-bound workloads

**The scalability math:**

Without async: 100 threads in ThreadPool, each request holds a thread for 200ms database call = max 500 requests/second.

With async: Same 100 threads, but they are released during the 200ms database call. Each thread handles many more requests = potentially 10,000+ requests/second.

**Common mistake:** Using `async void`. This should ONLY be used for event handlers. `async void` methods cannot be awaited, swallow exceptions (crash the process), and cannot be tested.

**Follow-up:** *"What is `ConfigureAwait(false)` and when do you use it?"*

In library code, `await task.ConfigureAwait(false)` tells the runtime "I do not need to resume on the original synchronization context." In ASP.NET Core, this is irrelevant because there IS no synchronization context. In library code that MIGHT be used by WPF/WinForms, it prevents deadlocks.

---

### Q15. What is the difference between `Task.Run()` and `async/await`?

**`async/await`** — For I/O-bound operations. The thread is RELEASED during the wait. No thread is consumed while waiting for the database/HTTP response.

**`Task.Run()`** — For CPU-bound operations. Moves work to a ThreadPool thread. A thread IS consumed for the duration.

```csharp
// CORRECT: I/O-bound — use async/await
var data = await _httpClient.GetStringAsync(url);

// CORRECT: CPU-bound — offload to ThreadPool
var hash = await Task.Run(() => ComputeExpensiveHash(input));

// WRONG: wrapping async in Task.Run — wastes a thread
var data = await Task.Run(async () => await _httpClient.GetStringAsync(url));
```

**The critical rule for ASP.NET Core:**

Do NOT use `Task.Run()` in ASP.NET Core web applications for I/O work. You are taking a thread from the ThreadPool (which handles requests) and blocking it. This REDUCES scalability. In ASP.NET Core, you are already on a ThreadPool thread — there is no UI thread to unblock.

`Task.Run()` in ASP.NET Core is appropriate ONLY for genuine CPU-bound work that exceeds ~50ms and you want to prevent the request thread from being blocked.

**Common mistake:** `return await Task.Run(() => _dbContext.SaveChanges())` — this does NOT make `SaveChanges` async. It blocks a ThreadPool thread on a synchronous db call. Use `SaveChangesAsync()` instead.

---

### Q16. Explain `IDisposable` and the dispose pattern.

`IDisposable` is a contract that says "this object holds unmanaged resources (file handles, database connections, network sockets) that must be explicitly released."

```csharp
// CORRECT: using statement ensures Dispose is called
using var connection = new SqlConnection(connectionString);
await connection.OpenAsync();
// connection.Dispose() is called automatically at end of scope

// ALSO CORRECT: using block
using (var stream = File.OpenRead("data.txt"))
{
    // stream.Dispose() called at closing brace
}
```

**Why the GC is not enough:**

The garbage collector frees MANAGED memory. But unmanaged resources (OS file handles, database connections, network sockets) are limited and expensive. If you open 1000 `SqlConnection` objects without disposing, you exhaust the connection pool long before the GC runs.

**The full dispose pattern (for classes with unmanaged resources):**

```csharp
public class FileProcessor : IDisposable
{
    private FileStream _stream;
    private bool _disposed;

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed) return;

        if (disposing)
        {
            // Free managed resources
            _stream?.Dispose();
        }

        // Free unmanaged resources (if any)
        _disposed = true;
    }

    ~FileProcessor()  // Finalizer — safety net
    {
        Dispose(disposing: false);
    }
}
```

**`IAsyncDisposable`** (C# 8+) — For asynchronous cleanup:

```csharp
await using var connection = new SqlConnection(connectionString);
```

**Common mistake:** Not disposing `HttpClient`. But also creating new `HttpClient` per request (causes socket exhaustion). Use `IHttpClientFactory` which manages the handler lifecycle for you.

**Follow-up:** *"What does `GC.SuppressFinalize` do?"*

When `Dispose()` is called explicitly, the object's resources are already cleaned up. `SuppressFinalize` tells the GC "do not call the finalizer — cleanup is already done." This avoids the performance cost of finalization.

---

### Q17. What are generics and why do they matter?

Generics allow you to write type-safe, reusable code without sacrificing performance.

```csharp
// Without generics (pre-.NET 2.0)
ArrayList list = new ArrayList();
list.Add(42);                    // boxing: int → object
int value = (int)list[0];       // unboxing + risk of InvalidCastException

// With generics
List<int> list = new List<int>();
list.Add(42);                    // no boxing
int value = list[0];             // no cast needed, compile-time type safety
```

**Benefits:**

1. **Type safety** — compile-time errors instead of runtime `InvalidCastException`
2. **No boxing** — value types stored directly, no heap allocation
3. **Code reuse** — one `Repository<T>` serves all entity types
4. **Performance** — JIT generates specialized code per type (for value types)

**Generic constraints** — Limit what types can be used:

```csharp
public class Repository<T> where T : class, IEntity, new()
{
    // T must be: a reference type, implement IEntity, have parameterless constructor
}
```

| Constraint | Meaning |
|-----------|---------|
| `where T : class` | Reference type only |
| `where T : struct` | Value type only |
| `where T : new()` | Must have parameterless constructor |
| `where T : IInterface` | Must implement interface |
| `where T : BaseClass` | Must inherit from class |
| `where T : notnull` | Must not be nullable |

**Covariance and Contravariance:**

- `IEnumerable<out T>` — covariant. `IEnumerable<Dog>` can be assigned to `IEnumerable<Animal>`
- `Action<in T>` — contravariant. `Action<Animal>` can be assigned to `Action<Dog>`

**Common mistake:** Over-constraining generics. If your method only needs to iterate, constrain to `IEnumerable<T>`, not `List<T>`.

---

### Q18. Explain `static` classes, methods, and when to avoid them.

**Static class** — Cannot be instantiated. All members must be static. Used for utility/helper methods.

```csharp
public static class StringExtensions
{
    public static bool IsNullOrEmpty(this string? value)
        => string.IsNullOrEmpty(value);
}
```

**When static is appropriate:**
- Extension methods (must be in static class)
- Pure utility functions (math calculations, string helpers)
- Constants and configuration (when truly global)

**When static is dangerous:**

1. **Testing:** Static methods cannot be mocked. If `OrderService` calls `EmailHelper.Send()`, you cannot test `OrderService` without actually sending emails.

2. **State:** Static fields are shared across ALL requests in ASP.NET Core. A `static List<string> _cache` is a thread-safety nightmare and a memory leak.

3. **DI incompatibility:** Static classes cannot participate in dependency injection. You lose lifetime management, logging, and configuration.

**The senior .NET pattern:**

Instead of `static class EmailHelper`, create `IEmailService` → `EmailService`, register it in DI, and inject it. Now you can:
- Mock it in tests
- Swap implementations (SendGrid → SES)
- Control lifetime (scoped, singleton)
- Inject `ILogger`, `IOptions`, etc.

**Common mistake:** Making service classes static for convenience. This creates hidden dependencies, prevents testing, and makes the codebase rigid.

---

### Q19. What are extension methods?

Extension methods let you add methods to existing types WITHOUT modifying the original type or creating a derived type.

```csharp
public static class DateTimeExtensions
{
    public static bool IsWeekend(this DateTime date)
        => date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    public static string ToIso8601(this DateTime date)
        => date.ToString("yyyy-MM-ddTHH:mm:ssZ");
}

// Usage — looks like it is part of DateTime
var now = DateTime.UtcNow;
if (now.IsWeekend()) { /* ... */ }
string formatted = now.ToIso8601();
```

**Rules:**
- Must be in a `static class`
- Must be a `static method`
- First parameter uses `this` keyword
- If an instance method with the same name exists, it takes priority

**Where they are used in .NET:**

ALL of LINQ is extension methods. `Where()`, `Select()`, `OrderBy()` — none of these are defined on `IEnumerable<T>`. They are extension methods in the `System.Linq.Enumerable` class.

**Best practices:**
- Use for cross-cutting concerns (`.ToDto()`, `.Validate()`, `.ToIso8601()`)
- Keep them pure (no side effects, no dependencies)
- Group by the type they extend (not by feature)
- Do not overuse — if the method needs dependencies (ILogger, IRepository), make it a service method instead

**Common mistake:** Creating extension methods that need DI services. You cannot inject dependencies into static methods. If your extension needs `ILogger`, it is not an extension method — it is a service method.

---

### Q20. Explain `enum` and its advanced usage.

An `enum` is a named set of constants backed by an integral type (default `int`).

```csharp
public enum OrderStatus
{
    Pending = 0,
    Processing = 1,
    Shipped = 2,
    Delivered = 3,
    Cancelled = 4
}
```

**Flags enum** — Represents combinations using bitwise operations:

```csharp
[Flags]
public enum Permissions
{
    None    = 0,
    Read    = 1,
    Write   = 2,
    Delete  = 4,
    Admin   = Read | Write | Delete  // 7
}

var perms = Permissions.Read | Permissions.Write;
bool canRead = perms.HasFlag(Permissions.Read);  // true
```

**Common interview patterns:**

1. **Enum to string:** `status.ToString()` or `nameof(OrderStatus.Pending)` (compile-time)
2. **String to enum:** `Enum.Parse<OrderStatus>("Pending")` or `Enum.TryParse`
3. **Iterating all values:** `Enum.GetValues<OrderStatus>()`

**Production concerns:**

- Always handle unknown/unexpected enum values in `switch` with a `default` case
- When serializing to JSON, decide: number or string? Use `[JsonConverter(typeof(JsonStringEnumConverter))]` for readability
- Avoid "magic number" enums where the int value has business meaning (fragile)

**Common mistake:** Not defining a default value (`= 0`). If a field is `OrderStatus status` and is never assigned, it defaults to `0`. If `0` is not a defined enum member, you get undefined behavior without compile-time warnings.

---

*End of Part 1 — continues in Part 2 with C# Advanced topics.*
