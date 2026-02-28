# Part 7 — Advanced Language Features

> **Rapid Fire C# Interview Handbook — Senior Backend Engineer (6 YOE)**

---

## Question 57: Delegates vs Events

### 🔹 What
- **Delegate** — A type-safe function pointer. It holds a reference to a method (or multiple methods via multicast). You can invoke it, pass it as a parameter, and combine multiple delegates.
- **Event** — A delegate with restrictions: only the declaring class can invoke (raise) it. External code can only subscribe (`+=`) and unsubscribe (`-=`). It's essentially a delegate with access protection.

### 🔹 Why
Events prevent external code from invoking the delegate directly, which could cause unintended side effects. Without the `event` keyword, any subscriber could fire the event, invoke other subscribers, or reassign the delegate entirely.

### 🔹 When
**Use delegates for:** Callbacks, strategy pattern, LINQ predicates, method references.
**Use events for:** Publisher-subscriber notification within a class library (button clicks, state changes, domain events).

### 🔹 How
`event` compiles down to a delegate field with compiler-generated `add` and `remove` accessors. The backing field is private — only the declaring class can invoke it.

### 🔹 Example

```csharp
// Delegate — callback pattern
public class RetryHandler
{
    public async Task<T> ExecuteAsync<T>(Func<Task<T>> operation, Action<int, Exception> onRetry)
    {
        for (int i = 0; i < 3; i++)
        {
            try { return await operation(); }
            catch (Exception ex)
            {
                onRetry(i + 1, ex);  // Invoke the delegate
                await Task.Delay(1000);
            }
        }
        throw new InvalidOperationException("Retries exhausted");
    }
}

// Event — domain event notification
public class OrderService
{
    public event EventHandler<OrderCreatedEventArgs>? OrderCreated;

    public async Task<Order> CreateAsync(CreateOrderRequest request)
    {
        var order = new Order(request);
        await _repository.SaveAsync(order);

        OrderCreated?.Invoke(this, new OrderCreatedEventArgs(order));
        // Only OrderService can invoke this — external code can't

        return order;
    }
}

// External code can only subscribe
orderService.OrderCreated += (sender, args) => Console.WriteLine($"Order {args.Order.Id} created");
// orderService.OrderCreated.Invoke(...) ← COMPILE ERROR — can't invoke from outside
```

### 🔹 Common Interview Traps

1. **"Events prevent memory leaks"** — No. They CAUSE them. If subscriber B subscribes to publisher A's event and A lives longer, B can't be GC'd. Always unsubscribe.
2. **"Can you have async event handlers?"** — `async void` is the only way (fire-and-forget). Exceptions in async event handlers crash the process. Consider using `Func<Task>` delegate instead.
3. **"Multicast delegates execute in order"** — Yes, in subscription order. But if one throws, subsequent handlers don't run.
4. **Thread safety**: `event?.Invoke(...)` — the `?.` is NOT fully thread-safe. Another thread could unsubscribe between the null check and invocation. Capture the delegate first: `var handler = OrderCreated; handler?.Invoke(...);`

---

## Question 58: `Func<T>` vs `Action` vs `Predicate<T>`

### 🔹 What
Built-in generic delegate types:
- **`Func<TResult>`** — Takes 0-16 parameters, returns a value. Last generic parameter is the return type.
- **`Action`** — Takes 0-16 parameters, returns void.
- **`Predicate<T>`** — Takes one parameter, returns `bool`. Essentially `Func<T, bool>`.

### 🔹 Why
Before these existed, you had to define custom delegate types for every callback signature. `Func` and `Action` standardize the most common patterns.

### 🔹 When
```csharp
// Func — when you need a return value
Func<Order, decimal> calculateTotal = order => order.Items.Sum(i => i.Price);
Func<string, CancellationToken, Task<User>> fetchUser = _userService.GetByIdAsync;

// Action — when you need side effects without return
Action<string> log = message => Console.WriteLine(message);
Action<Order> sendNotification = order => _emailService.Send(order.CustomerEmail);

// Predicate — for boolean conditions (mostly legacy, use Func<T,bool>)
Predicate<Order> isHighValue = order => order.Total > 1000m;
```

### 🔹 Example

```csharp
// Func in service layer — injectable behavior
public class CacheService<T>
{
    private readonly ConcurrentDictionary<string, T> _cache = new();

    public T GetOrAdd(string key, Func<string, T> factory)
    {
        return _cache.GetOrAdd(key, factory);
    }

    public async Task<T> GetOrAddAsync(string key, Func<string, Task<T>> asyncFactory)
    {
        if (_cache.TryGetValue(key, out var cached)) return cached;
        var value = await asyncFactory(key);
        _cache.TryAdd(key, value);
        return value;
    }
}
```

### 🔹 Common Interview Traps

1. **"Predicate<T> and Func<T,bool> are interchangeable"** — Semantically yes, but not for implicit conversion. LINQ uses `Func<T,bool>`, not `Predicate<T>`. `List<T>.Find()` uses `Predicate<T>`.
2. **"Func allocates"** — Creating a `Func` from a lambda allocates a delegate object. In hot paths, cache the delegate or use static lambdas: `static (x) => x.Name`.
3. **"Can Func be async?"** — Use `Func<Task<T>>` or `Func<CancellationToken, Task<T>>` for async delegates.

---

## Question 59: Lambda Capture and Closure Traps

### 🔹 What
When a lambda references a variable from its enclosing scope, the compiler creates a **closure** — a compiler-generated class that captures the variable by reference, not by value. The captured variable lives on the heap (in the closure class), and the lambda and the enclosing scope share the SAME variable.

### 🔹 Why
Closures enable LINQ, callbacks, and functional patterns in C#. But they introduce subtle bugs because:
1. The captured variable is shared — changes in one place affect the lambda.
2. The variable's lifetime is extended — it lives as long as the delegate.
3. In loops, all iterations capture the SAME variable.

### 🔹 When
**Closure traps matter in:**
- Loops with lambdas (Task.Run in a for loop).
- Event handler subscriptions (captured variables outlive their intended scope).
- Hot paths (closures allocate — the closure class is a heap object).

### 🔹 How
```csharp
int x = 10;
Func<int> getX = () => x;

// Compiler generates:
class ClosureClass
{
    public int x;
    public int GetX() => x;
}

var closure = new ClosureClass { x = 10 }; // Heap allocation!
Func<int> getX = closure.GetX;
```

### 🔹 Example

```csharp
// ❌ THE CLASSIC TRAP — loop variable capture
var tasks = new List<Task>();
for (int i = 0; i < 5; i++)
{
    tasks.Add(Task.Run(() => Console.WriteLine(i))); // All print 5!
}
await Task.WhenAll(tasks);
// Output: 5, 5, 5, 5, 5 — all lambdas capture the SAME 'i' variable

// ✅ FIX — capture a copy
for (int i = 0; i < 5; i++)
{
    int local = i; // Each iteration creates a new 'local'
    tasks.Add(Task.Run(() => Console.WriteLine(local)));
}
// Output: 0, 1, 2, 3, 4

// NOTE: foreach over collections does NOT have this problem in C# 5+
foreach (var item in items)
{
    tasks.Add(Task.Run(() => Process(item))); // Each iteration captures a new 'item'
}

// ❌ Closure allocation in hot path
public decimal CalculateTotal(IEnumerable<Order> orders, decimal taxRate)
{
    // This lambda captures 'taxRate' → allocates a closure class
    return orders.Sum(o => o.Amount * (1 + taxRate));
}

// ✅ Avoid closure in hot path with static lambda + struct
public static decimal CalculateTotalBetter(IEnumerable<Order> orders, decimal taxRate)
{
    decimal total = 0;
    foreach (var order in orders)
        total += order.Amount * (1 + taxRate);
    return total;
}
```

### 🔹 Common Interview Traps

1. **"`foreach` has the same loop capture bug"** — Not anymore (since C# 5). Each `foreach` iteration captures a fresh variable. But `for` loops still have the bug.
2. **"Closures capture by value"** — NO. They capture by reference. Changes to the original variable are visible through the lambda.
3. **"Static lambdas prevent closures"** — Yes. `static (x) => x.Name` is a C# 9 feature that prevents accidental capture. Compiler error if you try to reference enclosing variables.
4. **Memory leaks**: A closure keeps the entire closure class alive. If the closure captures a large object alongside a small one, the large object stays alive as long as the delegate.

---

## Question 60: Expression Trees

### 🔹 What
Expression trees represent code as data — a tree structure that can be inspected, modified, and compiled at runtime. They're the mechanism behind `IQueryable<T>` — LINQ providers inspect the expression tree to translate C# logic into SQL.

```csharp
// Lambda — compiled to a delegate (executable code)
Func<Order, bool> filter = o => o.Total > 100;

// Expression tree — compiled to data (inspectable structure)
Expression<Func<Order, bool>> filterExpr = o => o.Total > 100;
// This is NOT a delegate. It's a tree: GreaterThan(MemberAccess(o, "Total"), Constant(100))
```

### 🔹 Why
Expression trees are what make EF Core possible. When you write `.Where(o => o.Total > 100)` on an `IQueryable`, EF receives an expression tree that it walks to generate `WHERE Total > 100` in SQL.

### 🔹 When
**You consume expression trees when:** Using LINQ with EF Core, building dynamic queries.

**You create expression trees when:** Building custom query providers, dynamic filtering APIs, or rule engines.

### 🔹 Example

```csharp
// Dynamic query building
public Expression<Func<Product, bool>> BuildFilter(ProductSearchRequest request)
{
    Expression<Func<Product, bool>> filter = p => true;

    if (request.MinPrice.HasValue)
        filter = filter.And(p => p.Price >= request.MinPrice.Value);
    if (request.MaxPrice.HasValue)
        filter = filter.And(p => p.Price <= request.MaxPrice.Value);
    if (!string.IsNullOrEmpty(request.Category))
        filter = filter.And(p => p.Category == request.Category);

    return filter; // EF Core translates the entire combined expression to SQL
}

var products = await _dbContext.Products
    .Where(BuildFilter(searchRequest))
    .ToListAsync();
```

### 🔹 Common Interview Traps

1. **"Can you call any C# method inside an expression tree?"** — No. Only methods that the query provider can translate. Calling `MyCustomHelper()` inside a LINQ-to-EF expression throws at runtime.
2. **"Expression trees and lambdas are the same"** — No. Lambdas compile to delegates (executable code). Expression trees compile to data structures.
3. **Performance**: Compiling an expression tree to a delegate (`expr.Compile()`) is expensive. Cache compiled delegates.
4. **"Why does EF Core sometimes evaluate client-side?"** — When it encounters an expression it can't translate to SQL, it falls back to client evaluation (loading data into memory first). .NET 5+ throws instead of silently evaluating client-side.

---

## Question 61: Reflection

### 🔹 What
Reflection is the ability to inspect and manipulate type metadata at runtime — find types, get properties, invoke methods, create instances. Everything in `System.Reflection`.

### 🔹 Why
Reflection enables frameworks (DI containers, ORM mapping, serializers, test runners) to work with types they don't know at compile time.

### 🔹 When
**Legitimate uses:** DI containers, serializers, test discovery, plugin systems, source generators (which replace some reflection uses).

**Avoid in:** Business logic, hot paths, anywhere performance matters. Reflection is 100-1000x slower than direct calls.

### 🔹 Example

```csharp
// Getting type info
var type = typeof(OrderService);
var methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance);
var properties = type.GetProperties();

// Dynamic invocation (slow — avoid in hot paths)
var service = Activator.CreateInstance(type);
var method = type.GetMethod("ProcessOrder");
method?.Invoke(service, new object[] { orderId });

// Real-world: Custom attribute-based authorization
[RequireRole("Admin")]
public class AdminController { }

public bool IsAuthorized(Type controllerType, string userRole)
{
    var attr = controllerType.GetCustomAttribute<RequireRoleAttribute>();
    return attr is null || attr.Role == userRole;
}
```

### 🔹 Common Interview Traps

1. **"Reflection is always slow"** — First-time reflection is slow (metadata loading). Cached reflection (storing `PropertyInfo`) is faster. Compiled expression trees from reflection are near-native speed.
2. **"Source generators replace reflection"** — For many scenarios, yes. Source generators run at compile time and emit code, avoiding runtime reflection.
3. **"Can reflection access private members?"** — Yes, with `BindingFlags.NonPublic`. This bypasses encapsulation — use sparingly and only in framework code.
4. **Security**: Reflection can bypass access modifiers, which has security implications. In trimmed/AOT apps, reflection may not work if types are stripped.

---

## Question 62: Attributes

### 🔹 What
Attributes are metadata annotations applied to types, methods, properties, parameters, etc. They don't change runtime behavior by themselves — code must read them (via reflection or source generators) to act on them.

```csharp
[ApiController]
[Route("api/[controller]")]
public class OrdersController : ControllerBase
{
    [HttpGet("{id}")]
    [Authorize(Roles = "Admin")]
    [ResponseCache(Duration = 60)]
    public async Task<IActionResult> GetOrder(int id) { }
}
```

### 🔹 Why
Attributes provide a declarative way to configure behavior without mixing configuration into business logic. ASP.NET Core's routing, authorization, validation, serialization — all driven by attributes.

### 🔹 When
**Consume attributes:** Most of the time (ASP.NET attributes, EF Core attributes, validation).

**Create custom attributes:** For cross-cutting concerns in your app: feature flags, audit logging markers, rate limit configuration.

### 🔹 Example

```csharp
// Custom attribute for rate limiting
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public class RateLimitAttribute : Attribute
{
    public int MaxRequests { get; }
    public int WindowSeconds { get; }

    public RateLimitAttribute(int maxRequests, int windowSeconds)
    {
        MaxRequests = maxRequests;
        WindowSeconds = windowSeconds;
    }
}

// Usage
[HttpPost("submit")]
[RateLimit(maxRequests: 10, windowSeconds: 60)]
public async Task<IActionResult> SubmitOrder([FromBody] OrderRequest request) { }

// Read in middleware
var attr = context.GetEndpoint()?.Metadata.GetMetadata<RateLimitAttribute>();
if (attr is not null)
{
    // Enforce rate limit: attr.MaxRequests in attr.WindowSeconds
}
```

### 🔹 Common Interview Traps

1. **"Attributes are instantiated once"** — No. Attributes are instantiated each time they're read via `GetCustomAttribute`. Cache if reading frequently.
2. **"Attributes run automatically"** — No. They're just metadata. Framework code must read and act on them.
3. **"Can attributes have logic?"** — Minimal. Attributes should be simple data carriers. Complex logic goes in the handler that reads the attribute.
4. **`[Conditional("DEBUG")]`** — This special attribute makes the entire method call disappear in release builds. Not the method body — the call sites.
