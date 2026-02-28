# Part 1 — Core Language Fundamentals

> **Rapid Fire C# Interview Handbook — Senior Backend Engineer (6 YOE)**
> Target: Confidently answer 90%+ of real-world C# interview questions.

---

## Question 1: Value Types vs Reference Types

### 🔹 What
Every type in C# falls into one of two categories: **value type** or **reference type**. The distinction is about **where the data lives** and **how assignment/copy behaves**.

- **Value types** hold their data directly in the variable's memory location. When you assign one value-type variable to another, you get a **full, independent copy** of the data. Think of it like photocopying a document — changing the copy doesn't affect the original.
- **Reference types** hold a **pointer (reference)** to the actual data on the heap. When you assign one reference-type variable to another, both variables now point to the **same object**. Think of it like two people holding the same TV remote — either person pressing a button affects the same TV.

Value types: `int`, `double`, `bool`, `char`, `decimal`, `struct`, `enum`, `Span<T>`, tuples (`ValueTuple`).
Reference types: `class`, `interface`, `delegate`, `string`, `object`, `array`, `record class`.

> `record struct` is a value type. `record` (or `record class`) is a reference type. This trips up a lot of people.

### 🔹 Why
This distinction exists because of **performance** and **semantic intent**.

- Value types are designed for small, lightweight data that represents a single value (a number, a coordinate, a flag). They live on the stack (when local) which means they're allocated and deallocated almost for free — no GC pressure.
- Reference types are designed for complex objects with identity. They live on the heap and are tracked by the GC.

Without this distinction, every `int` would be heap-allocated, and you'd have GC pressure from millions of integer operations. The runtime would crawl.

### 🔹 When
**Use value types when:**
- The data is small (Microsoft guideline: under 16 bytes).
- It logically represents a single value (money amount, coordinate, date).
- You want copy semantics — each consumer gets their own independent copy.
- You want to avoid heap allocation / GC pressure in hot paths.

**Use reference types when:**
- The object has identity (a `User`, an `Order`, a `DbConnection`).
- It's large or complex.
- You want multiple parts of your code to share and mutate the same instance.
- You need inheritance hierarchies.

**Don't use structs when:**
- The struct is large (copies become expensive).
- You frequently box it (passing to `object` or interface-typed parameters).
- You need mutability across shared state — mutable structs are a notorious footgun.

### 🔹 How
Internally, the CLR treats value types and reference types very differently:

**Stack allocation (value types as locals):**
When you declare `int x = 42;` inside a method, the CLR pushes 4 bytes onto the current thread's stack frame. When the method returns, the stack pointer moves back — instant deallocation, zero GC involvement.

**Heap allocation (reference types):**
When you write `var user = new User()`, the CLR allocates space on the managed heap: an object header (8 bytes on x64 — containing the sync block index and method table pointer), followed by the object's fields. The variable `user` on the stack holds a pointer (8 bytes on x64) to this heap location.

**Important nuance:** Value types are NOT always on the stack. A value type that is a field inside a reference type lives on the heap (inside the containing object). A value type captured by a closure (lambda) gets hoisted to a compiler-generated class and ends up on the heap.

```
Stack                    Heap
┌──────────┐            ┌────────────────────────┐
│ x = 42   │            │ [Object Header]        │
│ user ──────────────►  │ [Method Table Ptr]     │
│          │            │ Name = "Alice"         │
│          │            │ Age = 30               │
└──────────┘            └────────────────────────┘
```

### 🔹 Example

```csharp
// Value type — independent copies
int a = 10;
int b = a;      // b is a COPY
b = 20;
Console.WriteLine(a); // 10 — a is unaffected

// Reference type — shared reference
var list1 = new List<int> { 1, 2, 3 };
var list2 = list1;    // list2 points to SAME object
list2.Add(4);
Console.WriteLine(list1.Count); // 4 — list1 is affected!

// Struct as API DTO — practical use
public readonly struct GeoCoordinate
{
    public double Latitude { get; init; }
    public double Longitude { get; init; }
}

// In a high-throughput API endpoint processing GPS data:
[HttpPost("track")]
public IActionResult TrackLocation([FromBody] GeoCoordinate coord)
{
    // coord is a value type — no heap allocation for the struct itself
    // Great for endpoints handling thousands of GPS pings per second
    _locationService.Process(coord);
    return Ok();
}
```

### 🔹 Common Interview Traps

1. **"Are value types always on the stack?"** — NO. Only local value-type variables live on the stack. Fields of a class, boxed values, and captured variables live on the heap.
2. **"Is `string` a value type because it's immutable?"** — NO. `string` is a reference type. Immutability ≠ value type. Strings live on the heap.
3. **"Structs can't have constructors"** — Wrong. They can have parameterized constructors. In C# 10+, they can even have parameterless constructors.
4. **Mutable struct trap:** Modifying a struct through a property returns a copy, not the original. This silently discards changes (the "lost update" problem).
5. **"What's the default of a reference type vs value type?"** — Reference type default is `null`. Value type default is zero/false/zeroed fields (never null, unless `Nullable<T>`).

---

## Question 2: Stack vs Heap

### 🔹 What
The **stack** and **heap** are two regions of memory used by the CLR, and they serve fundamentally different purposes.

- **Stack**: A per-thread, LIFO (last-in, first-out) memory structure. Each thread gets its own stack (default ~1 MB on Windows). It stores method call frames: local variables, parameters, return addresses. Allocation and deallocation is just moving a pointer — essentially free.
- **Heap**: A shared memory region managed by the Garbage Collector. All reference-type instances, boxed value types, and large data structures live here. Allocation requires finding free space, and deallocation requires GC to identify unreachable objects.

Think of the stack like a stack of plates at a restaurant — you add and remove from the top, very fast and predictable. The heap is like a warehouse — you can put stuff anywhere, but you need someone (GC) to periodically clean up abandoned items.

### 🔹 Why
Two regions exist because they solve fundamentally different lifetime problems:

- **Stack** is perfect for data whose lifetime matches the method call — when the method exits, the data is gone. No cleanup needed.
- **Heap** is for data that outlives the method that created it (returned objects, shared state, data passed between services).

If everything lived on the heap, every local `int` would trigger GC tracking. If everything lived on the stack, you couldn't return objects from methods (the stack frame would be gone).

### 🔹 When
You don't choose stack vs heap directly — the compiler and CLR decide based on the type:
- Local value types → stack
- Reference types → heap (always)
- Value type fields in a class → heap (they live inside the heap-allocated object)
- `stackalloc` → explicitly puts arrays on the stack (advanced perf optimization)

**Performance-critical scenarios where this matters:**
- Game loops / real-time systems — minimize heap allocations to avoid GC pauses.
- High-throughput APIs processing 10K+ req/s — struct DTOs avoid GC pressure.
- Tight loops processing millions of records in memory.

### 🔹 How
**Stack mechanics:**
```
Thread Stack (growing downward)
┌────────────────────────────┐
│ Main() frame               │
│   int x = 5                │
│   reference to user ───────────► Heap
├────────────────────────────┤
│ ProcessOrder() frame       │
│   decimal total = 99.99    │
│   int quantity = 3         │
├────────────────────────────┤
│ CalculateDiscount() frame  │  ◄── Stack Pointer (SP)
│   double rate = 0.15       │
└────────────────────────────┘
```
When `CalculateDiscount()` returns, the SP moves up — that memory is instantly "freed." No GC, no finalizer, nothing.

**Heap mechanics:**
The managed heap has three generations (Gen 0, Gen 1, Gen 2) plus the Large Object Heap (LOH). When `new` is called, the CLR bumps an allocation pointer on Gen 0. When Gen 0 fills up, a GC collection scans for unreachable objects, compacts memory, and promotes survivors to Gen 1.

### 🔹 Example

```csharp
public class OrderService
{
    // This method demonstrates stack vs heap allocation
    public OrderSummary CalculateOrderSummary(int quantity, decimal unitPrice)
    {
        // quantity (int) → STACK — 4 bytes, gone when method returns
        // unitPrice (decimal) → STACK — 16 bytes, gone when method returns

        decimal total = quantity * unitPrice;  // STACK
        bool isLargeOrder = quantity > 100;    // STACK

        // OrderSummary is a class → HEAP allocation
        var summary = new OrderSummary
        {
            Total = total,
            IsLargeOrder = isLargeOrder,
            CreatedAt = DateTime.UtcNow  // DateTime is a struct, but lives inside the heap object
        };

        return summary; // The reference (pointer) is returned; the object survives on the heap
    }
}

// Optimization: if OrderSummary is short-lived and small, make it a struct
public readonly record struct OrderSummary(decimal Total, bool IsLargeOrder, DateTime CreatedAt);
```

### 🔹 Common Interview Traps

1. **"Value types are always faster"** — Not true. Large structs get copied on every assignment/parameter pass, which can be slower than passing a reference (8 bytes).
2. **"The stack is unlimited"** — No, it's typically ~1 MB per thread. Deep recursion or large `stackalloc` can cause `StackOverflowException`.
3. **"Heap allocation is slow"** — Modern CLR heap allocation is actually very fast (just bumping a pointer). The cost is in GC *collection*, not allocation.
4. **"Can you force a reference type onto the stack?"** — No. You can use `ref struct` (like `Span<T>`) which is stack-only, but that's a value type with restrictions.
5. **Async methods change everything** — In `async` methods, local variables get hoisted into a compiler-generated state machine class on the heap. Your "stack" variables end up on the heap.

---

## Question 3: Boxing and Unboxing

### 🔹 What
**Boxing** is the process of wrapping a value type inside an `object` on the heap. **Unboxing** is extracting the value type back out of that object.

When you box an `int`, the CLR: (1) allocates space on the heap for an object header + the int's data, (2) copies the int's value into that heap location, (3) returns a reference. Unboxing does the reverse: the CLR verifies the type, then copies the value back out.

Think of boxing as putting a letter (value) into an envelope (object on heap). Unboxing is opening the envelope to get the letter back. Both operations involve copying and heap activity.

### 🔹 Why
Boxing exists because C#'s type system is unified — everything derives from `object`. Before generics existed (pre-C# 2.0), collections like `ArrayList` stored `object`, so every `int` you added got boxed. Generics (`List<int>`) eliminated most boxing, but it still lurks in certain patterns.

### 🔹 When
**Boxing happens (often invisibly) when:**
- Assigning a value type to an `object` or `dynamic` variable.
- Passing a value type to a parameter typed as `object` (e.g., `string.Format("{0}", myInt)`).
- Calling interface methods on a value type through an interface reference: `IComparable c = 42;`
- Using value types in non-generic collections (`ArrayList`, `Hashtable`).
- Interpolated strings in older .NET — `$"Value: {myInt}"` used to box (fixed in .NET 6+ with `DefaultInterpolatedStringHandler`).

**Avoid boxing when:**
- You're in a hot path / tight loop. Each box is a heap allocation → GC pressure.
- You're processing millions of records.

### 🔹 How
```
Before boxing:          After boxing:
Stack                   Stack                     Heap
┌──────────┐            ┌──────────┐            ┌──────────────────┐
│ x = 42   │            │ obj ─────────────────►│ [Object Header]  │
└──────────┘            └──────────┘            │ [MethodTable*]   │
                                                │ Value = 42       │
                                                └──────────────────┘
```

The boxed object is a full managed object with sync block index and method table pointer — that's at least 12 bytes overhead on x86, 24 bytes on x64, just to store a 4-byte int.

### 🔹 Example

```csharp
// HIDDEN BOXING — the dangerous kind
public void LogMetrics(string endpoint, int statusCode, long elapsedMs)
{
    // BAD: Each value type arg to string.Format gets boxed (pre-.NET 6)
    var message = string.Format("Endpoint: {0}, Status: {1}, Time: {2}ms",
        endpoint, statusCode, elapsedMs);
    // statusCode (int) → boxed to object → heap allocation
    // elapsedMs (long) → boxed to object → heap allocation

    // GOOD: Use string interpolation on .NET 6+ (no boxing)
    var message2 = $"Endpoint: {endpoint}, Status: {statusCode}, Time: {elapsedMs}ms";
}

// HIDDEN BOXING via interface
public interface IMetric
{
    double Value { get; }
}

public struct CpuMetric : IMetric
{
    public double Value { get; init; }
}

// This boxes!
IMetric metric = new CpuMetric { Value = 85.5 };

// This does NOT box — constrained generic call
public void Report<T>(T metric) where T : IMetric
{
    Console.WriteLine(metric.Value); // No boxing — constrained call
}
```

### 🔹 Common Interview Traps

1. **"Does casting int to long cause boxing?"** — NO. That's a widening conversion between value types. No heap involved.
2. **"Does `List<int>` cause boxing?"** — NO. Generic collections store value types directly, no boxing.
3. **"How many boxing operations here: `object o = 5; int x = (int)o;`"** — ONE boxing (the assignment to `object`). Unboxing is not called "boxing."
4. **"Can unboxing to the wrong type throw?"** — YES. `object o = 42; long x = (long)o;` throws `InvalidCastException`. You must unbox to the **exact** type, then widen: `long x = (int)o;`
5. **"Is boxing expensive?"** — Each box is a small heap allocation (~24 bytes on x64 for an int). One box is nothing. Millions of boxes in a loop is a GC catastrophe.

---

## Question 4: `var` vs `dynamic`

### 🔹 What
They look similar but are fundamentally different:

- **`var`** is **compile-time type inference**. The compiler figures out the type and replaces `var` with the actual type. After compilation, `var x = 5` is identical to `int x = 5`. You get full IntelliSense, compile-time checks, and zero runtime cost. It's syntactic sugar, nothing more.

- **`dynamic`** is **runtime type resolution**. The compiler skips all type checking and defers member resolution to runtime using the DLR (Dynamic Language Runtime). No IntelliSense, no compile-time safety. If you call a method that doesn't exist, it compiles fine and explodes at runtime with `RuntimeBinderException`.

### 🔹 Why
- `var` exists for convenience and readability, especially with complex generic types: `var dict = new Dictionary<string, List<Tuple<int, string>>>();` is much cleaner than spelling out the type twice.
- `dynamic` exists for interop scenarios: COM interop (Office APIs), calling Python/IronPython, working with JSON where structure isn't known at compile time, or reflection-heavy scenarios.

### 🔹 When
**Use `var`**: Almost everywhere for local variables. It's idiomatic modern C#. The only time to avoid it is when the type isn't obvious from the right-hand side (e.g., `var result = GetData();` — what's the type?).

**Use `dynamic`**: Almost never in backend code. Legitimate uses:
- COM interop with Excel/Word.
- Deserializing unknown JSON schemas (though `JsonElement` or `JsonNode` is preferred).
- Plugin systems where types aren't known at compile time.

**Never use `dynamic`**: In domain logic, service layers, or API controllers. It defeats the entire purpose of C#'s type system.

### 🔹 How
`var` is erased at compile time. The IL code is identical to explicitly typed code.

`dynamic` works through the DLR's call site caching mechanism. When you write `dynamic x = GetSomething(); x.Foo();`, the compiler emits a `CallSite<T>` that, at runtime, uses reflection + caching to resolve `Foo()`. First call is slow (reflection), subsequent calls are faster (cached delegate).

### 🔹 Example

```csharp
// var — compile-time, zero cost
var orders = await _dbContext.Orders
    .Where(o => o.Status == OrderStatus.Active)
    .ToListAsync();
// Type is List<Order> — compiler knows, IntelliSense works, full safety

// dynamic — runtime resolution, risky
dynamic config = LoadExternalPluginConfig();
config.Initialize();  // Compiles fine even if Initialize() doesn't exist
// Throws RuntimeBinderException at runtime if method is missing

// Real-world COM interop (the one valid use case)
dynamic excel = Activator.CreateInstance(Type.GetTypeFromProgID("Excel.Application"));
excel.Visible = true;
excel.Workbooks.Add();
```

### 🔹 Common Interview Traps

1. **"`var` makes the variable dynamically typed"** — WRONG. `var` is statically typed, resolved at compile time. This is the #1 misconception.
2. **"Can you use `var` for method parameters?"** — No. `var` is only for local variables (and since C# 9, `var` pattern in pattern matching).
3. **"`dynamic` is the same as `object`?"** — No. `object` requires explicit casting. `dynamic` allows you to call any member without casting, but at runtime risk.
4. **"What happens if you mix `var` and `dynamic`?"** — `var x = GetDynamic();` → `x` is typed as `dynamic`. The `var` infers the `dynamic` type. A subtle trap.
5. **Performance**: `dynamic` is 10-100x slower than static dispatch on first call due to DLR resolution. Cached calls are faster but never as fast as static.

---

## Question 5: `readonly` vs `const`

### 🔹 What
Both make values unchangeable, but they work at completely different stages:

- **`const`** is a **compile-time constant**. The value must be known at compile time, must be a primitive type or string, and is baked directly into the IL. Everywhere you reference a `const`, the compiler replaces it with the literal value. It's like find-and-replace in your source code before compilation.

- **`readonly`** is a **runtime constant**. The value is set once — either at declaration or in the constructor — and cannot be changed after that. It can be any type, can be computed at runtime, and is read from memory at runtime.

### 🔹 Why
- `const` is for values that are truly universal and will never change: `Math.PI`, `int.MaxValue`, HTTP status codes.
- `readonly` is for values that are fixed per instance or fixed per deployment but not known at compile time: connection strings from config, injected dependencies, computed values.

### 🔹 When
**Use `const` for:**
- Mathematical constants, magic numbers, status codes.
- Values that will NEVER change across versions of your assembly.

**Use `readonly` for:**
- Configuration values loaded at startup.
- Dependencies injected via constructor.
- Any value computed at runtime that shouldn't change after initialization.

**Critical versioning trap with `const`:**
If Assembly A defines `public const int Version = 1;` and Assembly B references it, the value `1` is baked into Assembly B's IL. If you update Assembly A to `Version = 2` and redeploy without recompiling Assembly B, Assembly B still sees `1`. This is a **real production bug** in microservice architectures with shared NuGet packages.

### 🔹 How
- `const` fields are `static` by definition (you can't have an instance `const`). They're embedded as literal values in IL.
- `readonly` fields are instance-level by default (but can be `static readonly`). They're read from the object's memory at runtime.

At the IL level:
- `const int X = 5;` → anywhere you use `X`, the IL contains `ldc.i4.5` (push literal 5).
- `readonly int Y = 5;` → the IL contains `ldfld` (load field from object).

### 🔹 Example

```csharp
public class PaymentService
{
    // const — baked into IL, cannot be changed after compilation
    private const decimal TaxRate = 0.18m;
    private const int MaxRetries = 3;
    private const string DefaultCurrency = "USD";

    // readonly — set once in constructor, can be different per instance
    private readonly IPaymentGateway _gateway;
    private readonly string _merchantId;
    private readonly DateTime _initializedAt;

    public PaymentService(IPaymentGateway gateway, IConfiguration config)
    {
        _gateway = gateway;
        _merchantId = config["MerchantId"]; // Runtime value
        _initializedAt = DateTime.UtcNow;    // Computed at runtime
    }

    public decimal CalculateTotal(decimal amount)
    {
        return amount * (1 + TaxRate); // TaxRate is replaced with 0.18m in IL
    }
}

// static readonly — for complex constants
public static class HttpHeaders
{
    // Can't be const — arrays aren't compile-time constants
    public static readonly string[] AllowedOrigins = { "https://app.example.com", "https://admin.example.com" };

    // CAN be const — it's a string literal
    public const string ApiKeyHeader = "X-Api-Key";
}
```

### 🔹 Common Interview Traps

1. **"Can `const` be any type?"** — No. Only primitives (`int`, `double`, `bool`, etc.), `string`, and `null`. No `DateTime`, no objects, no arrays.
2. **"Is `const` instance-level or static?"** — Always static. You can't use `static` keyword with `const` (it's redundant), but it behaves as static.
3. **"Can `readonly` be modified in methods?"** — No. Only in declaration or constructor. Even the object's own methods can't modify `readonly` fields. (Exception: C# 11 `required` members can be set via init.)
4. **Cross-assembly `const` versioning bug** — This is a favorite senior interview question. `const` values are inlined at compile time into the consuming assembly. Changing the `const` in the source assembly requires recompiling all dependent assemblies.
5. **`readonly` structs** — A `readonly struct` guarantees no field mutations, allowing the compiler to optimize by avoiding defensive copies.

---

## Question 6: `ref`, `out`, `in` Parameters

### 🔹 What
These are parameter modifiers that change how arguments are passed to methods:

- **`ref`**: Pass by reference, bidirectional. The variable **must be initialized** before passing. The method can read and modify it. The caller sees the modification.
- **`out`**: Pass by reference, output-only. The variable **does not need to be initialized** before passing. The method **must assign it** before returning. Used for methods that need to return multiple values.
- **`in`**: Pass by readonly reference. The variable is passed by reference (no copy), but the method **cannot modify it**. Used for large value types to avoid copy overhead while guaranteeing immutability.

### 🔹 Why
- **`ref`** exists for cases where a method needs to modify the caller's variable directly. Rare in modern C#, but critical for performance-sensitive code.
- **`out`** exists as a pattern for "try" methods (`TryParse`, `TryGetValue`) that need to return both a success flag and a result without throwing exceptions.
- **`in`** was added in C# 7.2 to solve the "large struct copy" problem. Passing a 64-byte struct by value copies 64 bytes. Passing it by `in` copies 8 bytes (a reference), and the compiler guarantees no mutation.

### 🔹 When
**Use `ref`**: Very rarely. Mainly in high-performance code, interop, or when working with `Span<T>` and ref returns.

**Use `out`**: For `TryXxx` patterns. Don't use it to "return multiple values" in business logic — use tuples or result objects instead.

**Use `in`**: When passing large readonly structs to methods in hot paths. The struct should be `readonly struct` to avoid defensive copies.

### 🔹 How
All three pass the **memory address** of the variable, not the value. The difference is the compiler-enforced contract:

| Modifier | Must init before call? | Method can read? | Method must assign? | Method can modify? |
|----------|----------------------|-------------------|--------------------|--------------------|
| `ref`    | Yes                  | Yes               | No                 | Yes                |
| `out`    | No                   | No (before assign)| Yes                | Yes (after assign) |
| `in`     | Yes                  | Yes               | No                 | No                 |

Under the hood, all three generate the same IL: passing a managed pointer (`&`). The differences are enforced by the C# compiler, not the runtime.

### 🔹 Example

```csharp
// out — the TryParse pattern (most common real-world use)
public bool TryGetCachedUser(string userId, out UserDto user)
{
    if (_cache.TryGetValue(userId, out var cached))
    {
        user = cached;
        return true;
    }
    user = default!;
    return false;
}

// Usage in API controller
[HttpGet("{id}")]
public IActionResult GetUser(string id)
{
    if (_cache.TryGetCachedUser(id, out var user))
        return Ok(user);
    return NotFound();
}

// in — avoiding large struct copies in hot path
public readonly struct MarketDataTick
{
    public decimal Price { get; init; }
    public long Volume { get; init; }
    public DateTime Timestamp { get; init; }
    public decimal Open { get; init; }
    public decimal High { get; init; }
    public decimal Low { get; init; }
    // ~48 bytes — too large to copy in a tight loop
}

public decimal CalculateSpread(in MarketDataTick tick)
{
    // tick is passed by reference — no 48-byte copy
    // Compiler guarantees we can't modify tick here
    return tick.High - tick.Low;
}

// ref — modifying caller's variable (rare, perf-sensitive)
public void IncrementCounter(ref int counter)
{
    counter++; // Modifies the caller's variable directly
}
```

### 🔹 Common Interview Traps

1. **"What's the difference between `ref` and `out` at the IL level?"** — Almost nothing. Both pass a managed pointer. The distinction is compiler-enforced, not runtime.
2. **"`in` always avoids copies"** — Not true. If the struct is NOT `readonly struct`, the compiler makes **defensive copies** to prevent mutation through readonly methods. This can make `in` *slower* than pass-by-value. Always pair `in` with `readonly struct`.
3. **"Can you overload methods differing only by `ref`/`out`/`in`?"** — `ref` and `out` can't be used to overload each other. `in` can be overloaded against neither of them. Tricky edge case.
4. **"Can `out` parameters be used with async methods?"** — No. `out` parameters are not allowed in `async` methods. Use `ValueTuple` return types instead: `async Task<(bool Success, UserDto User)>`.
5. **Modern alternative**: C# 7+ tuples often replace `out` parameters: `var (success, user) = TryGetUser(id);` is cleaner than `out` for multiple return values.

---

## Question 7: `record` vs `class` vs `struct`

### 🔹 What
C# gives you three main ways to define a custom type, each with different semantics:

- **`class`**: Reference type with identity. Two instances with identical fields are NOT equal by default (reference equality). Mutable by default. Lives on the heap. This is your workhorse for domain entities, services, repositories — anything with behavior and identity.

- **`struct`**: Value type with copy semantics. Designed for small, data-only, short-lived values. No inheritance (except interface implementation). Lives on the stack when local. Default equality compares all fields (via reflection, which is slow).

- **`record`** (or `record class`): Reference type with **value-based equality** built in. The compiler auto-generates `Equals`, `GetHashCode`, `ToString`, `==`/`!=` operators, and a `with` expression for non-destructive mutation. Ideal for DTOs, events, commands, and anything where "two objects with the same data should be considered equal."

- **`record struct`** (C# 10+): Value type with value-based equality AND the nice record features (auto-generated `ToString`, `with` expressions). Best of both worlds for small data carriers.

### 🔹 Why
Before records, creating a proper DTO with value equality required you to manually override `Equals`, `GetHashCode`, `ToString`, and implement `IEquatable<T>`. That's 30-50 lines of boilerplate for something conceptually simple. Records eliminate this boilerplate.

Structs exist for performance — avoiding heap allocation for small, transient values.

Classes exist for objects with identity and behavior where the same data in two different instances doesn't mean they're "the same thing" (two Users with the same name are still different users).

### 🔹 When
| Scenario | Use |
|----------|-----|
| Domain entity (User, Order) | `class` |
| DTO / API response | `record` |
| Event / Command in CQRS | `record` |
| Small value (coordinate, money) | `readonly record struct` |
| DI service | `class` |
| EF Core entity | `class` (EF needs reference type identity tracking) |
| Cache key | `record` (value equality for dictionary keys) |
| Background job payload | `record` |
| High-perf inner loop data | `readonly struct` |

### 🔹 How
When you write `public record OrderCreated(int OrderId, decimal Amount);`, the compiler generates:
1. A `class` with `OrderId` and `Amount` as `init`-only properties.
2. `Equals(object)` and `Equals(OrderCreated)` comparing all properties.
3. `GetHashCode()` combining all property hashes.
4. `ToString()` → `OrderCreated { OrderId = 42, Amount = 99.99 }`
5. `==` and `!=` operators using value equality.
6. A `protected virtual` clone method for `with` expressions.
7. A deconstruct method: `var (id, amount) = orderCreated;`

Under the hood, `record class` is still a heap-allocated reference type. The magic is all compiler-generated code.

### 🔹 Example

```csharp
// record — perfect for events in event-driven architecture
public record OrderPlacedEvent(
    Guid OrderId,
    string CustomerId,
    decimal TotalAmount,
    DateTime PlacedAt);

// Non-destructive mutation with 'with'
var original = new OrderPlacedEvent(Guid.NewGuid(), "cust-123", 99.99m, DateTime.UtcNow);
var modified = original with { TotalAmount = 79.99m };
// original is unchanged, modified is a new instance

// Value equality
var event1 = new OrderPlacedEvent(Guid.Parse("abc"), "c1", 50m, DateTime.UnixEpoch);
var event2 = new OrderPlacedEvent(Guid.Parse("abc"), "c1", 50m, DateTime.UnixEpoch);
Console.WriteLine(event1 == event2); // TRUE — value equality

// class — same data, different identity
var user1 = new User { Name = "Alice" };
var user2 = new User { Name = "Alice" };
Console.WriteLine(user1 == user2); // FALSE — reference equality

// readonly record struct — best for small value objects
public readonly record struct Money(decimal Amount, string Currency);
// Stack allocated + value equality + nice ToString + 'with' support
```

### 🔹 Common Interview Traps

1. **"Are records immutable?"** — `record class` with positional syntax has `init` properties (immutable after creation). But you CAN define a record with mutable `set` properties. Records don't guarantee immutability — they guarantee value equality.
2. **"Can records inherit?"** — `record class` supports inheritance (from other records only). `record struct` does NOT support inheritance.
3. **"Should I use records for EF Core entities?"** — Generally no. EF Core relies on reference identity for change tracking. Value equality can confuse the tracker. Use classes for EF entities.
4. **`with` creates a shallow copy** — If your record has a `List<T>` property, the `with` expression copies the reference to the list, not the list itself. Mutating the list affects both copies.
5. **Performance**: `record struct` is faster than `record class` (no heap allocation), but copying a large `record struct` is more expensive than copying a reference.

---

## Question 8: Immutability in C#

### 🔹 What
Immutability means once an object is created, its state cannot change. In C#, immutability isn't one feature — it's a combination of language features that together make objects unchangeable:

- `readonly` fields — can't be reassigned after construction.
- `init` properties (C# 9) — can be set only during object initialization.
- `required` properties (C# 11) — must be set during initialization, enforced by compiler.
- `readonly struct` — all fields in the struct are `readonly`.
- `record` types — encourage immutable design with `init` properties and `with` expressions.
- Immutable collections (`ImmutableList<T>`, `ImmutableDictionary<K,V>`).
- `string` — immutable by design; every "modification" creates a new string object.

### 🔹 Why
Immutability solves three massive problems in production systems:

1. **Thread safety for free** — If an object can't change, multiple threads can read it concurrently with zero locks, zero race conditions, zero bugs. This is enormous in high-throughput APIs.
2. **Predictability** — When you pass an immutable object to a method, you know it won't be modified. No defensive copies needed. No "who changed my object?" debugging.
3. **Cache safety** — Immutable objects are safe to cache and share without worrying about one consumer corrupting the cached value for everyone else.

### 🔹 When
**Make immutable:**
- DTOs, events, commands, messages — anything that flows between layers or services.
- Configuration objects loaded at startup.
- Cache entries.
- Domain value objects (Money, Address, DateRange).

**Don't force immutability on:**
- EF Core entities (change tracker needs to mutate properties).
- Builder patterns (inherently mutable during construction).
- Performance-sensitive hot-loop variables where creating new instances per iteration is wasteful.

### 🔹 How
The CLR doesn't have a first-class "immutable" concept — it's enforced through the combination of `readonly` fields, `init` accessors, and sealed types. The JIT can sometimes optimize `readonly` fields more aggressively (e.g., caching the value in a register across method calls).

`init` accessors compile down to regular `set` accessors with a flag that the compiler checks. At runtime, they're just setters — but Roslyn prevents you from calling them outside init context.

### 🔹 Example

```csharp
// Fully immutable API request model
public record CreateOrderRequest
{
    public required string CustomerId { get; init; }
    public required IReadOnlyList<OrderItem> Items { get; init; }
    public string? CouponCode { get; init; }
}

public readonly record struct OrderItem(string ProductId, int Quantity, decimal UnitPrice);

// Usage in controller — fully immutable pipeline
[HttpPost]
public async Task<IActionResult> CreateOrder([FromBody] CreateOrderRequest request)
{
    // request is immutable — safe to pass to multiple services
    var validationResult = _validator.Validate(request);
    var order = await _orderService.Create(request); // request can't be modified
    await _eventBus.Publish(new OrderCreatedEvent(order.Id, request.CustomerId));
    return Created($"/orders/{order.Id}", order);
}

// Immutable configuration
public class RateLimitOptions
{
    public required int MaxRequestsPerMinute { get; init; }
    public required TimeSpan Window { get; init; }
    public IReadOnlyList<string> WhitelistedIps { get; init; } = Array.Empty<string>();
}
```

### 🔹 Common Interview Traps

1. **"Is `readonly` the same as immutable?"** — No. `readonly` prevents reassignment of the field, but if the field is a `List<T>`, you can still `Add()` items to it. The reference is readonly, not the object.
2. **"Aren't immutable objects expensive?"** — They can be if you're creating new instances in tight loops. Use `with` expressions for records, and `StringBuilder` instead of string concatenation. But for request/response objects, the cost is negligible.
3. **"How do you update an immutable object?"** — You don't. You create a new one: `var updated = original with { Status = "Shipped" };`
4. **`IReadOnlyList<T>` is NOT truly immutable** — It's an interface that hides mutation methods. You can cast it back to `List<T>` and mutate. For true immutability, use `ImmutableList<T>` from `System.Collections.Immutable`.
5. **`init` vs `set`** — `init` allows setting only during object initialization (`new X { Prop = value }`). `set` allows setting anytime. Use `init` for immutability.

---

## Question 9: String Internals

### 🔹 What
`string` in C# is a **reference type** that behaves like a value type in many ways. It's **immutable** — every operation that appears to modify a string actually creates a new string object on the heap. A `string` is internally a sequence of UTF-16 `char` values with a cached length.

Key internal structure:
- Object header (8 bytes on x64)
- Method table pointer (8 bytes)
- `_stringLength` field (4 bytes)
- Buffer of `char` values (2 bytes per character)

So `"Hello"` occupies 8 + 8 + 4 + (5 × 2) + 2 (null terminator) = **32 bytes** on the heap (x64), plus padding.

### 🔹 Why
Strings are immutable for three critical reasons:
1. **Thread safety** — Strings are shared everywhere (dictionary keys, config values, URLs). Immutability means they're safe to share across threads without locks.
2. **String interning** — The CLR maintains an intern pool of unique string literals. Two identical string literals in your code share the same object reference. This only works because strings can't change.
3. **Security** — Connection strings, file paths, usernames — if these could be mutated after validation, it would create security vulnerabilities.

### 🔹 When
**String behavior matters when:**
- Concatenating strings in loops (O(n²) trap — use `StringBuilder` or `string.Join`).
- Comparing strings (culture-sensitive vs ordinal).
- Using strings as dictionary keys (interning and `GetHashCode` implications).
- Building high-throughput systems (excessive string allocation = GC pressure).

### 🔹 How
**String interning:** The CLR automatically interns all string literals at compile time. Runtime-created strings are NOT interned unless you explicitly call `string.Intern()`.

```csharp
string a = "hello";
string b = "hello";
Console.WriteLine(ReferenceEquals(a, b)); // TRUE — same interned instance

string c = new string("hello".ToCharArray());
Console.WriteLine(ReferenceEquals(a, c)); // FALSE — 'c' is a new heap object

string d = string.Intern(c);
Console.WriteLine(ReferenceEquals(a, d)); // TRUE — 'd' points to interned instance
```

**Comparison pitfall:**
- `==` on strings calls `Equals` (value comparison) — NOT reference comparison. This is because `string` overloads `==`.
- `string.Compare` and `string.Equals` have overloads for `StringComparison` — always use `StringComparison.Ordinal` or `StringComparison.OrdinalIgnoreCase` in backend code for predictable behavior.

### 🔹 Example

```csharp
// High-throughput API — string allocation awareness
[HttpGet("search")]
public IActionResult Search([FromQuery] string query)
{
    // BAD: Creates new string on every request, even for identical queries
    var normalizedBad = query.ToLower(); // Allocates new string

    // BETTER: Use ordinal comparison instead of normalizing
    var results = _products.Where(p =>
        p.Name.Contains(query, StringComparison.OrdinalIgnoreCase));

    // BAD: String concatenation in a loop
    string csv = "";
    foreach (var r in results)
        csv += r.Name + ","; // O(n²) — creates new string each iteration

    // GOOD: Use StringBuilder or string.Join
    var csvGood = string.Join(",", results.Select(r => r.Name));

    return Ok(csvGood);
}

// String.Create for zero-copy string building (.NET 6+)
string formatted = string.Create(11, 42, (span, value) =>
{
    "Value: ".AsSpan().CopyTo(span);
    value.TryFormat(span[7..], out _);
});
```

### 🔹 Common Interview Traps

1. **"Is `string` a value type?"** — No. It's a reference type with value-type semantics (immutability, `==` overloaded for value equality).
2. **"Does `string.ToLower()` modify the string?"** — No. It returns a new string. The original is unchanged. Every "modification" method returns a new instance.
3. **"What does `string.Empty` vs `""` do?"** — They're the same interned instance. `ReferenceEquals(string.Empty, "")` is `true`. Prefer `string.IsNullOrEmpty()`.
4. **"Why is string concatenation in a loop O(n²)?"** — Each `+=` creates a new string, copies the old content plus the new part. For N iterations with average string size growing linearly, total work is 1+2+3+...+N = O(n²).
5. **`Span<char>` and `ReadOnlySpan<char>`** — Modern C# lets you slice strings without allocation: `"Hello World".AsSpan(0, 5)` gives you a view into the original string with zero allocation.

---

## Question 10: `string` vs `StringBuilder`

### 🔹 What
- **`string`**: Immutable. Every modification creates a new string object on the heap. Simple and safe, but expensive for repeated modifications.
- **`StringBuilder`**: Mutable, resizable buffer of characters. Appending to a `StringBuilder` modifies an internal `char[]` buffer in-place (until it needs to grow). When you're done, call `.ToString()` to get the final immutable string.

Think of `string` concatenation as rewriting an entire letter every time you add a sentence. `StringBuilder` is like writing on a whiteboard — you just add to the end.

### 🔹 Why
`StringBuilder` exists because the most common performance trap in C# is string concatenation in loops. In a loop with 10,000 iterations, `+=` creates 10,000 intermediate string objects, each of which becomes garbage immediately. That's catastrophic GC pressure.

### 🔹 When
**Use `string` concatenation when:**
- Combining 2-3 strings: `firstName + " " + lastName` — the compiler optimizes this to `string.Concat()`, which is efficient for small numbers.
- Interpolation: `$"Order {orderId} status: {status}"` — single allocation for small templates.

**Use `StringBuilder` when:**
- Building strings in loops.
- Building dynamic SQL or HTML (though parameterized queries are preferred for SQL).
- Any scenario with more than ~5-10 concatenation operations.

**Use `string.Join` when:** Concatenating a collection with a separator — often better than `StringBuilder` because it pre-calculates the required length.

### 🔹 How
`StringBuilder` maintains an internal `char[]` buffer (default capacity 16). When the buffer is full, it doubles in size (allocates a new array, copies content). This gives amortized O(1) append operations.

Internally, for very large strings, `StringBuilder` uses a linked list of chunks rather than a single array, avoiding LOH (Large Object Heap) allocations.

### 🔹 Example

```csharp
// Real-world: Building a dynamic query log for diagnostics
public string BuildAuditLog(IEnumerable<AuditEntry> entries)
{
    // BAD — O(n²) time, massive GC pressure
    string log = "";
    foreach (var entry in entries)
    {
        log += $"[{entry.Timestamp:O}] {entry.Action}: {entry.Details}\n";
    }

    // GOOD — O(n) time, minimal allocations
    var sb = new StringBuilder(entries.Count() * 100); // Pre-size for efficiency
    foreach (var entry in entries)
    {
        sb.Append('[')
          .Append(entry.Timestamp.ToString("O"))
          .Append("] ")
          .Append(entry.Action)
          .Append(": ")
          .Append(entry.Details)
          .AppendLine();
    }
    return sb.ToString();

    // ALSO GOOD — for simple joining
    return string.Join(Environment.NewLine,
        entries.Select(e => $"[{e.Timestamp:O}] {e.Action}: {e.Details}"));
}
```

### 🔹 Common Interview Traps

1. **"Always use StringBuilder"** — Overkill for 2-3 concatenations. The compiler already optimizes `a + b + c` into `string.Concat(a, b, c)`.
2. **"What's the default capacity?"** — 16 characters. Always pre-size with an estimated capacity to avoid repeated resizing.
3. **"Is StringBuilder thread-safe?"** — No. Use `lock` or create separate builders per thread.
4. **"The + operator in a loop is fine in other languages"** — In Java, the compiler auto-converts to StringBuilder. C# does NOT do this.
5. **Interpolation in a loop**: `$"..."` inside a loop still creates new strings per iteration. Wrap in `StringBuilder.Append($"...")` or better, use individual `Append` calls.

---

## Question 11: `object` Class Methods

### 🔹 What
Every type in C# inherits from `System.Object` (aliased as `object`). This base class provides four virtual methods that every type has:

1. **`Equals(object obj)`** — Determines if two objects are equal. Default: reference equality for classes, field-by-field comparison (via reflection) for structs.
2. **`GetHashCode()`** — Returns an integer hash code. Used by hash-based collections (`Dictionary`, `HashSet`). Must be consistent with `Equals`.
3. **`ToString()`** — Returns a string representation. Default: fully qualified type name (useless). Override for meaningful output.
4. **`GetType()`** — Returns the runtime `Type` of the object. This is NOT virtual — cannot be overridden. The CLR guarantees type identity.

Plus two static methods:
- `ReferenceEquals(object a, object b)` — checks if two references point to the same heap object. Cannot be overridden or faked.
- `Equals(object a, object b)` — null-safe wrapper around `a.Equals(b)`.

### 🔹 Why
These methods define the **contract** for how objects behave in fundamental scenarios: equality checks, hash tables, debugging/logging, and type inspection. If you don't override them correctly, your objects will behave unexpectedly in collections, assertions, and any code that relies on equality.

### 🔹 When
**Override `Equals` + `GetHashCode`:**
- When your type will be used as a dictionary key or in a HashSet.
- When you need value-based equality (two objects with the same data are "equal").
- Value objects in DDD.

**Override `ToString`:**
- Always. The default output is useless for debugging.
- Especially for domain objects, DTOs, and anything that appears in logs.

**Call `GetType`:**
- When you need runtime type checking (usually better to use `is` pattern matching).
- Logging, serialization, or building generic frameworks.

### 🔹 How
**`Equals` default behavior:**
- For `class`: reference equality (same pointer = equal).
- For `struct`: uses `ValueType.Equals()`, which compares field-by-field via reflection. This is both **slow** and **allocates** (boxing the struct to call `.Equals(object)`). Always override for structs.

**`GetHashCode` contract:**
- If `a.Equals(b)` is true, then `a.GetHashCode()` MUST equal `b.GetHashCode()`.
- If hash codes are equal, objects are NOT necessarily equal (hash collision).
- Hash code should remain stable for the lifetime of the object in a collection.

### 🔹 Example

```csharp
// Proper implementation for a value object used as cache key
public class CacheKey : IEquatable<CacheKey>
{
    public string Region { get; }
    public string Key { get; }
    public int Version { get; }

    public CacheKey(string region, string key, int version)
    {
        Region = region ?? throw new ArgumentNullException(nameof(region));
        Key = key ?? throw new ArgumentNullException(nameof(key));
        Version = version;
    }

    public override bool Equals(object? obj) => Equals(obj as CacheKey);

    public bool Equals(CacheKey? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        return Region == other.Region
            && Key == other.Key
            && Version == other.Version;
    }

    public override int GetHashCode() => HashCode.Combine(Region, Key, Version);

    public override string ToString() => $"CacheKey({Region}:{Key}:v{Version})";

    public static bool operator ==(CacheKey? left, CacheKey? right) =>
        left?.Equals(right) ?? right is null;
    public static bool operator !=(CacheKey? left, CacheKey? right) => !(left == right);
}
```

### 🔹 Common Interview Traps

1. **"If I override `Equals`, do I have to override `GetHashCode`?"** — YES. The compiler even warns you (CS0659). If you don't, your objects will behave incorrectly in `Dictionary` and `HashSet`.
2. **"Can `GetType()` be overridden?"** — No. It's non-virtual. The CLR guarantees truthful type identity.
3. **"Struct `Equals` uses reflection"** — True for the default implementation. This is why it's both slow AND causes boxing allocation. Always override for performance-sensitive structs.
4. **"What does `HashCode.Combine` do?"** — It's .NET's built-in hash combiner (available since .NET Core 2.1). Use it instead of hand-rolling XOR-based hash functions.
5. **Mutable fields in `GetHashCode`** — If you include mutable fields in `GetHashCode`, and the object is already in a `Dictionary`, changing those fields makes the object unfindable. The hash code changes, but the bucket it was stored in doesn't.

---

## Question 12: `Equals` vs `==` vs `ReferenceEquals`

### 🔹 What
Three ways to compare objects, each with different semantics:

| Method | Default for `class` | Default for `struct` | Can be overridden? |
|--------|--------------------|--------------------|-------------------|
| `Equals(object)` | Reference equality | Field-by-field (reflection) | Yes (virtual) |
| `==` | Reference equality | Not defined (compile error unless overloaded) | Yes (operator overload) |
| `ReferenceEquals` | Reference equality | Always reference (boxes structs) | No (static) |

- **`Equals`** is a virtual method — polymorphic, respects overrides.
- **`==`** is a static operator — resolved at compile time based on the declared type, not the runtime type.
- **`ReferenceEquals`** always checks if two references point to the exact same object on the heap. Period. No overrides, no tricks.

### 🔹 Why
You need multiple comparison mechanisms because different contexts need different behavior:
- Business logic needs **value equality**: "Are these two orders the same?"
- Identity tracking needs **reference equality**: "Is this the exact object I cached?"
- `string` overloads both `Equals` and `==` for value comparison, which feels natural but is actually special behavior.

### 🔹 When
- Use `==` for most comparisons (it does the right thing for strings, numbers, and types that overload it).
- Use `Equals` when you have an `object`-typed variable and want polymorphic equality.
- Use `ReferenceEquals` when you explicitly need to check identity (caching, change detection, event handler deregistration).

### 🔹 How
The critical trap is that `==` is resolved at **compile time**:

```csharp
object a = "hello";
object b = "hello";
Console.WriteLine(a == b);      // TRUE — string interning means same reference
Console.WriteLine(a.Equals(b)); // TRUE — string.Equals does value comparison

object c = new string("hello".ToCharArray());
object d = new string("hello".ToCharArray());
Console.WriteLine(c == d);      // FALSE — == on object type uses reference equality
Console.WriteLine(c.Equals(d)); // TRUE — Equals is virtual, calls string.Equals
```

Because `c` and `d` are declared as `object`, the `==` operator uses `object.==` (reference equality), not `string.==`. But `Equals` is virtual and dispatches to `string.Equals`.

### 🔹 Example

```csharp
// Demonstrating the pitfall in a real API scenario
public class ApiKeyValidator
{
    private readonly string _validKey;

    public ApiKeyValidator(IConfiguration config)
    {
        _validKey = config["ApiKey"]!;
    }

    public bool IsValid(string providedKey)
    {
        // CORRECT: string == does value comparison
        return _validKey == providedKey; // Works correctly

        // ALSO CORRECT:
        return string.Equals(_validKey, providedKey, StringComparison.Ordinal);

        // DANGEROUS: If either is cast to object
        object key1 = _validKey;
        object key2 = providedKey;
        return key1 == key2; // FAILS! Reference equality on object type
    }
}
```

### 🔹 Common Interview Traps

1. **"`==` always calls `Equals`"** — WRONG. `==` is a static operator, resolved at compile time. It only calls `Equals` if the type overloads `==` to do so.
2. **"String `==` is special"** — Yes. String overloads `==` for value comparison. But when both operands are typed as `object`, you get reference equality.
3. **"`ReferenceEquals` is useless for structs"** — It always returns `false` for value types because each argument is boxed separately, creating two different heap objects.
4. **"What if `Equals` is overridden but `==` isn't?"** — They can disagree: `a.Equals(b)` returns true while `a == b` returns false. This is a common bug in custom types.
5. **Null safety**: `a.Equals(b)` throws `NullReferenceException` if `a` is null. `a == b` handles null correctly when the operator is properly overloaded. `ReferenceEquals(null, null)` returns true.

---

## Question 13: `GetHashCode` Contract

### 🔹 What
`GetHashCode()` returns an `int` that represents the object for use in hash-based data structures (`Dictionary<K,V>`, `HashSet<T>`, `ConcurrentDictionary<K,V>`). It's how these collections achieve O(1) lookup — they use the hash code to compute a bucket index, then use `Equals` to find the exact match within the bucket.

The **contract** is:
1. **Consistency rule**: If `a.Equals(b)` is `true`, then `a.GetHashCode() == b.GetHashCode()` MUST be `true`.
2. **The reverse is NOT required**: Equal hash codes do NOT imply equality (collisions are normal and expected).
3. **Stability**: The hash code must not change while the object is stored in a hash-based collection.

### 🔹 Why
Without a correct `GetHashCode`, hash-based collections break silently:
- Objects get placed in wrong buckets → `Dictionary.TryGetValue` returns false even though the key exists.
- `HashSet.Contains` misses elements.
- Deduplication fails.

This is one of those bugs that's nearly impossible to diagnose in production because everything looks correct but the collection "can't find" your object.

### 🔹 When
**You MUST override `GetHashCode` whenever you override `Equals`.** No exceptions.

**Use `HashCode.Combine()`** (.NET Core 2.1+) for combining multiple fields. It uses an xxHash-based algorithm that produces well-distributed hash codes.

**Properties used in `GetHashCode` should be immutable** — or at least never change while the object is in a hash-based collection.

### 🔹 How
Hash-based collections work like this:
1. Compute `GetHashCode()` → e.g., returns `394782`.
2. Map to bucket index: `bucketIndex = hashCode % bucketCount` → e.g., bucket 7.
3. Search bucket 7 for an entry where `Equals(key)` returns true.

If `GetHashCode` violates the contract (equal objects return different hash codes), step 2 sends them to different buckets, and step 3 never finds a match.

**Good hash function properties:**
- Fast to compute.
- Well-distributed (minimizes collisions).
- Deterministic (same input → same output within the process lifetime).

### 🔹 Example

```csharp
// BAD — violates the contract
public class Product
{
    public string Name { get; set; }
    public decimal Price { get; set; }

    public override bool Equals(object? obj) =>
        obj is Product p && Name == p.Name && Price == p.Price;

    // WRONG: Returns constant → every object goes to the same bucket → O(n) lookup
    public override int GetHashCode() => 42;
}

// BAD — uses mutable field
public class MutableKey
{
    public string Name { get; set; }

    public override bool Equals(object? obj) =>
        obj is MutableKey k && Name == k.Name;

    public override int GetHashCode() => Name?.GetHashCode() ?? 0;
}

// This silently breaks:
var dict = new Dictionary<MutableKey, string>();
var key = new MutableKey { Name = "original" };
dict[key] = "value";
key.Name = "changed"; // Hash code changes!
dict.TryGetValue(key, out var result); // FALSE — looks in wrong bucket!

// CORRECT implementation
public sealed class TenantId : IEquatable<TenantId>
{
    public string Region { get; }
    public int Id { get; }

    public TenantId(string region, int id) => (Region, Id) = (region, id);

    public override bool Equals(object? obj) => Equals(obj as TenantId);
    public bool Equals(TenantId? other) =>
        other is not null && Region == other.Region && Id == other.Id;

    public override int GetHashCode() => HashCode.Combine(Region, Id);
}
```

### 🔹 Common Interview Traps

1. **"Can `GetHashCode` return negative numbers?"** — YES. Hash codes are `int`, which includes negatives. Collections handle this correctly.
2. **"Should `GetHashCode` be unique?"** — No. Hash collisions are normal. With 4 billion possible values and millions of objects, collisions are inevitable (birthday problem).
3. **"Is the default `GetHashCode` for structs good?"** — No. It uses the first field's hash code AND involves boxing. Always override for structs.
4. **"Can `GetHashCode` change between process runs?"** — Yes, for `string.GetHashCode()`. .NET Core randomizes string hash codes per process for security (hash DoS protection). Don't persist hash codes.
5. **XOR trap**: `GetHashCode() => X.GetHashCode() ^ Y.GetHashCode()` is bad because `XOR` is symmetric (`(A,B)` and `(B,A)` produce the same hash) and `XOR` with itself produces `0`. Use `HashCode.Combine()` instead.

---

## Question 14: `is` vs `as`

### 🔹 What
Both are used for type checking and type conversion, but they behave differently:

- **`is`**: Returns a `bool` indicating whether an object is compatible with a given type. In modern C# (7+), it also supports **pattern matching** — you can declare a variable inline: `if (obj is string s)`.
- **`as`**: Attempts a cast and returns `null` if the cast fails (instead of throwing). Only works with reference types and nullable value types.

### 🔹 Why
- Direct casts `(string)obj` throw `InvalidCastException` on failure. In many scenarios, you don't want an exception — you want to check compatibility and branch accordingly.
- `is` + pattern matching replaced the old pattern of `if (obj is Type) { var x = (Type)obj; }` which performed the type check twice (once for `is`, once for the cast).

### 🔹 When
**Use `is` with pattern matching** — It's the modern, idiomatic approach. One check, one variable, no double evaluation.

**Use `as`** — Mostly legacy. Still useful when you want to attempt a cast and check for null: `var handler = obj as IEventHandler;`

**Don't use direct casts `(Type)obj`** unless you're 100% certain the type is correct and want an exception if it's not.

### 🔹 How
- `is` compiles to an `isinst` IL instruction followed by a null check.
- `as` compiles to an `isinst` IL instruction (returns null if incompatible, no exception).
- Direct cast `(Type)obj` compiles to `castclass` IL instruction (throws on failure).

With pattern matching, `if (obj is Type t)` combines `isinst` + null check + local variable assignment into one operation — no redundant work.

### 🔹 Example

```csharp
// Modern pattern matching — preferred
public decimal CalculateDiscount(object promotion)
{
    return promotion switch
    {
        PercentageDiscount p => p.Percentage,
        FlatDiscount f when f.Amount > 0 => f.Amount,
        BundleDeal b => b.Items.Count * 5m,
        null => 0m,
        _ => throw new ArgumentException($"Unknown promotion type: {promotion.GetType().Name}")
    };
}

// 'as' pattern — still seen in middleware / plugin systems
public async Task InvokeAsync(HttpContext context, RequestDelegate next)
{
    var feature = context.Features.Get<IRequestCultureFeature>() as RequestCultureFeature;
    if (feature is not null)
    {
        // Use feature
    }
    await next(context);
}
```

### 🔹 Common Interview Traps

1. **"`as` works with value types"** — No. `as` only works with reference types and `Nullable<T>`. You can't write `obj as int` — use `obj is int i` instead.
2. **"`is` performs the check twice"** — Only in old C# without pattern variables. `if (obj is string s)` checks once.
3. **"`as` with struct"** — `obj as int?` works (nullable value type), but `obj as int` doesn't compile.
4. **Null behavior**: `null is Type` always returns false. `null as Type` always returns null.
5. **Performance**: `is` with pattern matching is the same speed as `as` + null check — both use `isinst` IL.

---

## Question 15: Pattern Matching

### 🔹 What
Pattern matching is a set of syntax features that let you test an expression against a pattern and extract information from it. C# has progressively added more powerful patterns across versions:

- **Type patterns** (C# 7): `if (obj is int i)` — check type and assign.
- **Switch expressions** (C# 8): `x switch { pattern => result, ... }` — concise branching.
- **Property patterns** (C# 8): `obj is { Name: "Admin", Age: > 18 }` — match on properties.
- **Relational patterns** (C# 9): `x is > 0 and < 100` — comparisons in patterns.
- **Logical patterns** (C# 9): `x is not null`, `x is TypeA or TypeB`.
- **List patterns** (C# 11): `arr is [1, 2, ..]` — match array/list structure.

### 🔹 Why
Before pattern matching, type checking and branching required verbose `if-else` chains with casts, nested conditions, and temporary variables. Pattern matching makes code more declarative, readable, and less error-prone.

It's especially powerful for handling polymorphic data (different event types, command types, API responses) without violating the Open/Closed Principle or resorting to visitor patterns.

### 🔹 When
**Use pattern matching for:**
- Command/event dispatching in CQRS.
- Handling polymorphic responses from external APIs.
- Validation logic with complex conditions.
- Replacing chains of `if`/`else if` with type checking.

**Don't use when:**
- A simple `if` with one condition is clearer.
- The pattern is so complex it becomes unreadable (nested property patterns 3-4 levels deep).

### 🔹 How
Pattern matching compiles down to efficient type checks (`isinst`), null checks, and conditional branches. The JIT can optimize switch expressions with type patterns into jump tables or cascaded checks depending on the number of cases.

### 🔹 Example

```csharp
// CQRS command handler dispatching
public async Task<IActionResult> Handle(ICommand command) => command switch
{
    CreateOrderCommand c => await HandleCreate(c),
    CancelOrderCommand { Reason: var r } when r.Length > 0 => await HandleCancel(command as CancelOrderCommand),
    UpdateOrderCommand { OrderId: var id, Items.Count: > 0 } => await HandleUpdate(id),
    _ => BadRequest("Unknown command")
};

// Validation with relational patterns
public string ClassifyOrder(decimal amount, int itemCount) => (amount, itemCount) switch
{
    ( > 10000m, _) => "Enterprise",
    ( > 1000m, > 50) => "Bulk",
    ( > 100m, _) => "Standard",
    ( > 0m, > 0) => "Small",
    _ => "Invalid"
};

// Property pattern for API response handling
public string GetStatusMessage(ApiResponse response) => response switch
{
    { StatusCode: 200, Data: not null } => "Success",
    { StatusCode: 401 or 403 } => "Unauthorized",
    { StatusCode: >= 500 } => "Server Error",
    { StatusCode: 404, ErrorMessage: var msg } => $"Not found: {msg}",
    _ => "Unknown response"
};
```

### 🔹 Common Interview Traps

1. **Order matters in switch expressions** — The first matching pattern wins. Put more specific patterns before general ones, or you'll get unreachable code warnings.
2. **Exhaustiveness** — Switch expressions must be exhaustive (cover all cases) or include a discard `_` pattern. The compiler warns about non-exhaustive switches.
3. **`not null` vs `!= null`** — `is not null` uses pattern matching (calls `object.ReferenceEquals`). `!= null` uses the `!=` operator (which can be overloaded). `is not null` is more reliable.
4. **Property patterns work with nested properties** — `is { Address: { City: "NYC" } }` or the shorter `is { Address.City: "NYC" }` (C# 10+).
5. **Performance**: Pattern matching switch expressions can be faster than `if-else` chains because the compiler generates optimized decision trees.

---

## Question 16: Nullable Reference Types (NRT)

### 🔹 What
Starting with C# 8, you can enable **Nullable Reference Types** — a compile-time feature that distinguishes between:
- `string` — non-nullable reference (the compiler warns if you might assign null).
- `string?` — explicitly nullable reference (the compiler expects you to handle null).

This is purely a **compile-time analysis**. The CLR doesn't enforce it at runtime. You can still pass null to a `string` parameter — the compiler just warns you.

Enable it with `<Nullable>enable</Nullable>` in the `.csproj` file.

### 🔹 Why
`NullReferenceException` is the single most common runtime exception in .NET. It's been called the "billion-dollar mistake." NRTs force developers to think about nullability at design time, making null flows explicit and catching potential `NullReferenceException` at compile time rather than production.

### 🔹 When
**Always enable NRT in new projects.** It's the default in .NET 6+ project templates.

**Migrating legacy code:** Enable gradually per file with `#nullable enable` directive. Fix warnings incrementally. Don't suppress them — they're revealing real bugs.

### 🔹 How
The compiler uses **flow analysis** to track null state. It understands null checks, pattern matching, and null-coalescing operations:

```csharp
string? name = GetName(); // Might be null
int length = name.Length; // ⚠️ WARNING: possible null dereference

if (name is not null)
{
    int length2 = name.Length; // ✅ OK — compiler knows it's not null here
}

int length3 = name?.Length ?? 0; // ✅ OK — null propagation + coalescing
int length4 = name!.Length; // ✅ Compiles (! suppresses warning) — BUT dangerous at runtime
```

### 🔹 Example

```csharp
// API model with NRT
public class CreateUserRequest
{
    public string Name { get; init; }       // Compiler warns: non-nullable not initialized
    public string Email { get; init; }      // Same warning
    public string? PhoneNumber { get; init; } // OK — explicitly nullable
}

// Service layer respecting nullability
public class UserService
{
    public async Task<UserDto?> GetByIdAsync(string userId)
    {
        var user = await _repository.FindAsync(userId);
        if (user is null) return null; // Return type is UserDto? — caller knows to check

        return new UserDto { Name = user.Name, Email = user.Email };
    }
}

// Controller handling nullable return
[HttpGet("{id}")]
public async Task<IActionResult> GetUser(string id)
{
    var user = await _userService.GetByIdAsync(id);
    return user is not null ? Ok(user) : NotFound();
}
```

### 🔹 Common Interview Traps

1. **"NRTs prevent NullReferenceException at runtime"** — No. It's compile-time only. You can still get NRE. NRTs reduce the likelihood by making null flows visible.
2. **"The `!` operator (null-forgiving) makes it safe"** — No. `!` suppresses the warning but doesn't add a null check. It's telling the compiler "trust me" — and you might be wrong.
3. **"Does `string?` allocate differently than `string`?"** — No. There's no runtime difference. It's purely metadata for the compiler.
4. **NRTs don't work across assembly boundaries without annotations** — External libraries must opt in. Unannotated libraries are treated as "oblivious" to nullability.
5. **`default!` pattern**: `string name = default!;` suppresses the uninitialized warning. Common in DTOs deserialized by JSON, but masks actual null risks.

---

## Question 17: Null Propagation (`?.` and `??`)

### 🔹 What
C# provides two operators for safe null handling:

- **`?.` (null-conditional operator)**: Short-circuits to null if the left side is null. `user?.Address?.City` returns null if `user` or `Address` is null, without throwing.
- **`??` (null-coalescing operator)**: Returns the left operand if it's not null, otherwise returns the right operand. `name ?? "Unknown"` returns "Unknown" if `name` is null.
- **`??=` (null-coalescing assignment)**: Assigns the right value only if the left is null. `_cache ??= LoadCache();` — lazy initialization pattern.
- **`!.` (null-forgiving + member access)**: Not a real operator — it's `!` (null-forgiving) followed by `.` (member access). Suppresses NRT warnings but adds no safety.

### 🔹 Why
Before these operators, null checks required verbose nested `if` statements:
```csharp
// Old way
string city = null;
if (user != null && user.Address != null)
    city = user.Address.City;
if (city == null)
    city = "Unknown";

// Modern way
string city = user?.Address?.City ?? "Unknown";
```

### 🔹 When
**Use `?.` everywhere** you access members on potentially null references. It's idiomatic and safe.

**Use `??` for defaults** — providing fallback values for nullable data.

**Use `??=` for lazy initialization** — thread-safe when used on local variables, but NOT thread-safe on shared fields (use `Lazy<T>` for that).

### 🔹 How
`?.` compiles to a null check + conditional member access. The result type is always nullable:
- `user?.Age` where `Age` is `int` → result type is `int?`
- `user?.Name` where `Name` is `string` → result type is `string?`

`??` compiles to a simple conditional: `left != null ? left : right`.

### 🔹 Example

```csharp
// API response transformation with null safety
public OrderSummaryDto MapToSummary(Order? order)
{
    return new OrderSummaryDto
    {
        OrderId = order?.Id ?? Guid.Empty,
        CustomerName = order?.Customer?.FullName ?? "Guest",
        ItemCount = order?.Items?.Count ?? 0,
        Total = order?.Items?.Sum(i => i.Price * i.Quantity) ?? 0m,
        ShippingCity = order?.ShippingAddress?.City?.ToUpperInvariant() ?? "N/A"
    };
}

// Lazy initialization with ??=
public class ConfigService
{
    private Dictionary<string, string>? _settingsCache;

    public Dictionary<string, string> GetSettings()
    {
        return _settingsCache ??= LoadSettingsFromDatabase();
        // Only calls LoadSettingsFromDatabase() on first access
    }
}

// Null-conditional with method invocation
public void NotifyIfSubscribed(User? user, string message)
{
    user?.NotificationPreferences?.EmailEnabled?.Equals(true);
    // If any part is null, entire chain returns null — no exception
    
    user?.OnNotification?.Invoke(message); // Safe delegate invocation
}
```

### 🔹 Common Interview Traps

1. **"`?.` prevents all NullReferenceExceptions"** — Only for the chain it's used in. `var x = user?.Name; x.Length` still throws if `x` is null.
2. **Thread safety of `??=`** — For shared fields, `??=` is NOT atomic. Two threads can both evaluate the right side. Use `Lazy<T>` or `Interlocked.CompareExchange` for thread-safe lazy init.
3. **`?.` changes the return type** — `user?.Age` returns `int?`, not `int`. You need `?? 0` or `.GetValueOrDefault()` to get back to `int`.
4. **Chaining limitation**: You can't use `?.` with value-type members in all contexts. `user?.Address?.ZipCode.ToString()` — if `ZipCode` is an int, this is fine because `?.` on `Address` already short-circuits.
5. **`?.[]` indexer syntax**: `array?[0]` is valid. Returns null if array is null. But if the array is not null and index is out of range, it still throws `IndexOutOfRangeException`.

---

## Question 18: `init` Keyword

### 🔹 What
`init` (C# 9) is a property accessor that allows setting a property **only during object initialization** — either in the constructor, in an object initializer (`new X { Prop = value }`), or in a `with` expression. After initialization, the property becomes readonly.

```csharp
public class Order
{
    public string OrderId { get; init; } // Can set during init, readonly after
    public decimal Total { get; init; }
}

var order = new Order { OrderId = "ORD-001", Total = 99.99m };
order.Total = 50m; // ❌ COMPILE ERROR — can't set after initialization
```

### 🔹 Why
Before `init`, you had two options:
1. `get; set;` — mutable, anyone can change it anytime (bad for immutability).
2. `get;` only + constructor parameter — immutable, but forces every property through the constructor (verbose for types with many properties).

`init` gives you the best of both: you can use object initializers (clean, readable) while still getting immutability after construction.

### 🔹 When
**Use `init` for:**
- DTOs and API request/response models.
- Configuration objects bound from `appsettings.json`.
- Event and command classes in CQRS/event-driven architectures.
- Any property that should be set once and never modified.

**Don't use `init` for:**
- EF Core entity properties (EF needs `set` for change tracking and materialization — though EF Core 7+ supports `init`).
- Properties that legitimately need to change over time (e.g., `Status` on a mutable entity).

### 🔹 How
At the IL level, `init` compiles to a regular `set` accessor decorated with a `modreq(IsExternalInit)` modifier. The CLR doesn't enforce immutability — the C# compiler does. This means other languages calling your code (VB.NET, F#) might bypass the `init` restriction.

### 🔹 Example

```csharp
// Clean API request model
public record CreateProductRequest
{
    public required string Name { get; init; }
    public required decimal Price { get; init; }
    public string? Description { get; init; }
    public IReadOnlyList<string> Tags { get; init; } = Array.Empty<string>();
}

// Combining init with 'with' expressions on records
var original = new CreateProductRequest
{
    Name = "Widget", Price = 29.99m, Description = "A fine widget"
};
var discounted = original with { Price = 19.99m };
// original.Price is still 29.99m
```

### 🔹 Common Interview Traps

1. **"Can you set `init` properties in methods?"** — No. Only in constructors, object initializers, and `with` expressions. Any other location is a compile error.
2. **"Is `init` enforced at runtime?"** — No. It's compiler-enforced. Reflection can bypass it. Other languages might bypass it.
3. **"Does `init` work with `required`?"** — Yes. `required init` is the strongest combination: the compiler forces you to set it during initialization, and prevents changes after.
4. **"EF Core compatibility"** — EF Core 7+ supports `init` properties. Earlier versions require `set`.
5. **JSON deserialization** — `System.Text.Json` supports `init` properties out of the box. Newtonsoft.Json requires `[JsonProperty]` or a custom contract resolver.

---

## Question 19: `required` Keyword

### 🔹 What
`required` (C# 11) forces callers to set a property or field during object initialization. If you don't set a `required` property, the compiler emits an error — not a warning, an error.

```csharp
public class UserRegistration
{
    public required string Email { get; init; }
    public required string Password { get; init; }
    public string? DisplayName { get; init; } // Optional
}

var reg = new UserRegistration { Email = "a@b.com" };
// ❌ COMPILE ERROR: 'Password' is required
```

### 🔹 Why
Before `required`, you had two ways to enforce that properties are set:
1. Constructor parameters — works but gets unwieldy with 5+ parameters.
2. Runtime validation — catches bugs late (integration tests, staging, production).

`required` moves this validation to compile time. The compiler guarantees the property is set. No more "forgot to set the email" bugs shipping to production.

### 🔹 When
**Use `required` for:**
- Properties that must always have a value but don't fit naturally into a constructor.
- DTOs where certain fields are mandatory.
- Configuration classes where missing values would cause runtime failures.

**Don't use `required` when:**
- The type has a constructor that already sets all mandatory values.
- The property has a sensible default value.
- You need to support older C# versions or cross-language interop (the attribute isn't universally recognized).

### 🔹 How
`required` works through a `[RequiredMember]` attribute on the property and a `[SetsRequiredMembers]` attribute on constructors that satisfy all requirements. The compiler checks that all `required` members are set in object initializers.

### 🔹 Example

```csharp
// API configuration with required and optional settings
public class DatabaseOptions
{
    public required string ConnectionString { get; init; }
    public required string DatabaseName { get; init; }
    public int MaxPoolSize { get; init; } = 100;           // Optional with default
    public TimeSpan CommandTimeout { get; init; } = TimeSpan.FromSeconds(30);
}

// Usage in Program.cs
builder.Services.Configure<DatabaseOptions>(options =>
{
    options.ConnectionString = builder.Configuration.GetConnectionString("Default")!;
    options.DatabaseName = "production_db";
    // MaxPoolSize and CommandTimeout use defaults — fine
});

// Constructor that satisfies required members
public class ApiClient
{
    public required string BaseUrl { get; init; }
    public required string ApiKey { get; init; }

    [SetsRequiredMembers]
    public ApiClient(string baseUrl, string apiKey)
    {
        BaseUrl = baseUrl;
        ApiKey = apiKey;
    }
}
```

### 🔹 Common Interview Traps

1. **"Does `required` add runtime checks?"** — No. It's purely compile-time. Reflection or dynamic code can bypass it.
2. **"`required` vs constructor injection"** — For DI services, constructor injection is still preferred. `required` shines for data objects with many properties.
3. **"Can `required` be used with `set`?"** — Yes. `required set` works but allows mutation after init. `required init` is the safe combination.
4. **Serialization support** — `System.Text.Json` in .NET 7+ respects `required`. If a JSON payload misses a `required` property, deserialization throws.
5. **`[SetsRequiredMembers]` bypass** — A constructor decorated with this attribute tells the compiler "I set all required members." The compiler trusts it — if you lie, you get runtime bugs.
