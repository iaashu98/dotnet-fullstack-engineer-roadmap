# Section 3: ASP.NET Core (Non-API Focus)

> **Part 4 of 8** — .NET Core Fundamentals Interview Guide
> For Senior .NET Developers preparing for top-tier product company interviews

---

## BASIC

---

### Q1. What is the difference between Middleware and Filters?

Both intercept the request pipeline, but at different levels:

**Middleware** — Operates on the RAW HTTP pipeline. Sees every request. Has access to `HttpContext`. Defined in `Program.cs` / `Startup.cs`.

**Filters** — Operate at the MVC/controller level. Only execute for requests that reach a controller action. Have access to MVC-specific context (ActionContext, model binding results, etc.).

```
Request → [Middleware 1] → [Middleware 2] → [Routing] → [Auth] →
  → [Authorization Filter] → [Resource Filter] → [Model Binding] →
    → [Action Filter Before] → [Action Method] → [Action Filter After] →
  → [Result Filter] → [Exception Filter (on error)] →
← Response
```

**Decision matrix:**

| Need | Use |
|------|-----|
| Logging every HTTP request (including static files) | Middleware |
| Authentication / CORS / compression | Middleware |
| Per-action validation | Action Filter |
| Per-action authorization logic | Authorization Filter |
| Caching action results | Resource Filter |
| Global exception handling for MVC | Exception Filter |
| Modifying the response body after action execution | Result Filter |

**Key difference:** If a request does not reach an MVC endpoint (returns from middleware earlier, or hits a static file), filters NEVER execute. Middleware ALWAYS executes (unless short-circuited by earlier middleware).

**Common mistake:** Using a middleware for logic that only applies to controller actions. This wastes processing on non-MVC requests (health checks, static files, etc.).

---

### Q2. Explain the filter pipeline in ASP.NET Core.

Filters execute in a specific order around the action method:

```
1. Authorization Filters     → can short-circuit before anything runs
2. Resource Filters (before)  → can cache or short-circuit
3. Model Binding              → binds request data to action parameters
4. Action Filters (before)    → runs before the action
5. ACTION METHOD              → your code
6. Action Filters (after)     → runs after the action
7. Exception Filters          → catches unhandled exceptions from 5-6
8. Result Filters (before)    → runs before result execution
9. RESULT EXECUTION           → serializes response
10. Result Filters (after)    → runs after result execution
```

**Authorization Filter:**

```csharp
public class ApiKeyAuthFilter : IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (!context.HttpContext.Request.Headers.ContainsKey("X-API-Key"))
        {
            context.Result = new UnauthorizedResult();
            // short-circuits — no further filters or action execution
        }
    }
}
```

**Action Filter (most common):**

```csharp
public class LogActionFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(
        ActionExecutingContext context,
        ActionExecutionDelegate next)
    {
        // BEFORE action
        var stopwatch = Stopwatch.StartNew();

        var result = await next();  // executes the action

        // AFTER action
        stopwatch.Stop();
        // result.Exception contains any thrown exception
    }
}
```

**Exception Filter:**

```csharp
public class GlobalExceptionFilter : IExceptionFilter
{
    public void OnException(ExceptionContext context)
    {
        var response = new ProblemDetails
        {
            Status = 500,
            Title = "Internal Server Error",
            Detail = context.Exception.Message
        };

        context.Result = new ObjectResult(response) { StatusCode = 500 };
        context.ExceptionHandled = true;  // prevents further propagation
    }
}
```

**Filter scope and ordering:**

```
Global Filters (registered in Program.cs)
  → Controller Filters ([ServiceFilter] on controller)
    → Action Filters ([ServiceFilter] on action)
```

Global runs first (before), action runs last (before). On the way out, it reverses.

**Common mistake:** Using an exception filter to handle ALL exceptions. Exception filters only catch exceptions from action execution and filters. Middleware exceptions (before MVC) are not caught. Use `app.UseExceptionHandler()` middleware for truly global exception handling.

---

### Q3. How does Model Binding work internally?

Model binding converts HTTP request data into .NET objects that your action method receives as parameters.

**Binding sources (checked in order):**

1. **Form values** — from POST body (form data)
2. **Route values** — from URL segments (`/orders/{id}`)
3. **Query string** — from URL parameters (`?page=1&size=20`)
4. **Headers** — with `[FromHeader]`
5. **Body** — with `[FromBody]` (JSON/XML deserialization)
6. **Services** — with `[FromServices]` (DI container)

```csharp
public async Task<ActionResult> GetOrders(
    [FromRoute] int customerId,           // from URL: /customers/123/orders
    [FromQuery] int page = 1,             // from query: ?page=2
    [FromQuery] int pageSize = 20,        // from query: ?pageSize=50
    [FromHeader(Name = "X-Tenant")] string tenant,  // from header
    [FromBody] OrderFilterRequest filter, // from JSON body
    [FromServices] IOrderService service) // from DI container
{ }
```

**Complex type binding:**

For complex types without `[FromBody]`, the binder tries to bind EACH PROPERTY individually from all sources:

```csharp
public class OrderFilter
{
    public string? Status { get; set; }     // from query: ?Status=shipped
    public DateTime? FromDate { get; set; } // from query: ?FromDate=2024-01-01
}

// Bound automatically from query string
public ActionResult Search([FromQuery] OrderFilter filter) { }
```

**Custom model binders:**

```csharp
public class CommaSeparatedBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        var value = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        var ids = value.FirstValue?.Split(',').Select(int.Parse).ToList();
        bindingContext.Result = ModelBindingResult.Success(ids);
        return Task.CompletedTask;
    }
}

// Usage: /api/orders?ids=1,2,3,4
public ActionResult GetMany([ModelBinder(typeof(CommaSeparatedBinder))] List<int> ids)
```

**Common mistake:** Not differentiating `[FromBody]` and `[FromQuery]` for complex types. Without annotation, complex types default to `[FromBody]` in API controllers (`[ApiController]`) and `[FromQuery]` in MVC controllers.

---

### Q4. What is the Validation pipeline?

After model binding, ASP.NET Core validates the bound model using:

1. **Data Annotations** — `[Required]`, `[Range]`, `[MaxLength]`, etc.
2. **`IValidatableObject`** — Object-level custom validation
3. **`ModelState`** — Accumulates all validation errors

```csharp
public class CreateOrderRequest
{
    [Required(ErrorMessage = "Customer ID is required")]
    public string CustomerId { get; set; }

    [Range(0.01, 100000, ErrorMessage = "Total must be between 0.01 and 100000")]
    public decimal Total { get; set; }

    [MaxLength(500)]
    public string? Notes { get; set; }
}
```

**`IValidatableObject` for cross-property validation:**

```csharp
public class DateRangeRequest : IValidatableObject
{
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (EndDate <= StartDate)
        {
            yield return new ValidationResult(
                "End date must be after start date",
                new[] { nameof(EndDate) });
        }
    }
}
```

**With `[ApiController]`:**

ASP.NET Core automatically returns `400 Bad Request` with validation details when `ModelState` is invalid. You do NOT need to check `ModelState.IsValid` manually.

```csharp
// [ApiController] does this automatically:
if (!ModelState.IsValid)
    return BadRequest(ModelState);  // auto-generated for API controllers
```

**FluentValidation (popular alternative):**

```csharp
public class CreateOrderValidator : AbstractValidator<CreateOrderRequest>
{
    public CreateOrderValidator()
    {
        RuleFor(x => x.CustomerId).NotEmpty();
        RuleFor(x => x.Total).GreaterThan(0).LessThan(100000);
        RuleFor(x => x.Notes).MaximumLength(500);
    }
}
```

**Common mistake:** Trusting client-side validation alone. Always validate on the server. Client-side validation improves UX; server-side validation enforces security.

---

## INTERMEDIATE

---

### Q5. Explain DI lifetimes in depth — Scoped vs Transient in practice.

Beyond definitions, here is how lifetimes affect real application behavior:

**Scenario 1: Repository + DbContext**

```csharp
builder.Services.AddScoped<AppDbContext>();
builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.AddScoped<ICustomerRepository, CustomerRepository>();
```

Both repositories receive the SAME DbContext instance within a request. This enables:
- Change tracking across repositories
- Single `SaveChangesAsync()` commits ALL changes atomically
- Unit of Work pattern naturally

If repositories were **Transient**, each would get a different DbContext. Changes made in OrderRepository would NOT be visible to CustomerRepository. `SaveChanges()` on one does not include changes from the other.

**Scenario 2: Event publisher**

```csharp
builder.Services.AddScoped<EventCollector>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
```

Both services use the same `EventCollector` (scoped). Each records domain events. At the end of the request, a middleware publishes all collected events. This only works because they share the SAME `EventCollector` instance.

**Scenario 3: When Transient is correct**

```csharp
builder.Services.AddTransient<IDateTimeProvider, DateTimeProvider>();
```

A `DateTimeProvider` that returns `DateTime.UtcNow` has no state. Every instance is equivalent. Transient avoids holding references in the DI container. Perfect for:
- Factories
- Stateless formatters
- Value generators

**Memory implications:**

- **Scoped** objects are tracked by the DI scope and disposed at request end. The scope holds references to all resolved scoped services.
- **Transient** objects with `IDisposable` are ALSO tracked by the scope (for disposal). If you resolve 100 transient disposable objects per request, the scope holds 100 references.
- **Transient non-disposable** objects are NOT tracked — they are garbage collected normally.

**Common mistake:** Making a Transient service that holds a Scoped dependency. The transient instance holds a reference to the scoped object, but the transient may outlive the scope if stored elsewhere.

---

### Q6. What is `IMiddleware` vs convention-based middleware?

**Convention-based middleware (common pattern):**

```csharp
public class TimingMiddleware
{
    private readonly RequestDelegate _next;

    public TimingMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, ILogger<TimingMiddleware> logger)
    {
        var sw = Stopwatch.StartNew();
        await _next(context);
        sw.Stop();
        logger.LogInformation("Request took {Elapsed}ms", sw.ElapsedMilliseconds);
    }
}

// Registration
app.UseMiddleware<TimingMiddleware>();
```

- Constructor gets `RequestDelegate` (next middleware)
- Additional dependencies can be injected into `InvokeAsync` (per-request resolution)
- The middleware instance is a **Singleton** — created once

**`IMiddleware` (strongly-typed):**

```csharp
public class TimingMiddleware : IMiddleware
{
    private readonly ILogger<TimingMiddleware> _logger;

    public TimingMiddleware(ILogger<TimingMiddleware> logger)
    {
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        var sw = Stopwatch.StartNew();
        await next(context);
        sw.Stop();
        _logger.LogInformation("Request took {Elapsed}ms", sw.ElapsedMilliseconds);
    }
}

// Registration — must also register in DI
builder.Services.AddScoped<TimingMiddleware>();
app.UseMiddleware<TimingMiddleware>();
```

**Key difference:** `IMiddleware` respects DI lifetime. If registered as Scoped, a new instance is created per request. Convention-based middleware is always Singleton.

| Aspect | Convention-based | IMiddleware |
|--------|-----------------|-------------|
| DI lifetime | Always Singleton | Matches registration |
| Constructor DI | Singleton only | Any lifetime |
| Method DI | Via InvokeAsync parameters | Via constructor |
| Registration | Just `app.UseMiddleware<T>()` | Also needs `services.Add*<T>()` |

**When to use `IMiddleware`:**

When your middleware needs Scoped services (like `DbContext`) injected via constructor rather than per-invoke.

---

### Q7. Explain the request lifecycle end-to-end.

When an HTTP request arrives at an ASP.NET Core application:

```
1. KESTREL receives raw bytes from the network socket
   → Parses HTTP (method, path, headers, body)
   → Creates HttpContext

2. HOST passes HttpContext to the MIDDLEWARE PIPELINE

3. MIDDLEWARE PIPELINE executes in order:
   → ExceptionHandler middleware (wraps everything)
   → HTTPS Redirection
   → Static Files (may short-circuit here)
   → Routing middleware (matches URL to endpoint)
   → CORS middleware
   → Authentication middleware (reads token, sets User)
   → Authorization middleware (checks policies)

4. ENDPOINT ROUTING dispatches to the matched endpoint

5. If MVC endpoint → FILTER PIPELINE:
   → Authorization Filters
   → Resource Filters
   → MODEL BINDING (deserialize request → parameters)
   → VALIDATION (DataAnnotations, FluentValidation)
   → Action Filters (before)
   → ACTION METHOD executes (your code)
   → Action Filters (after)
   → Result Filters
   → RESULT EXECUTION (serialize response → JSON/HTML)

6. RESPONSE flows back through middleware (reverse order):
   → Each middleware can modify response headers
   → Compression middleware compresses body
   → Logging middleware logs completion

7. KESTREL writes response bytes to the network socket
```

**Performance implications:**

- Middleware order directly affects latency
- Static file middleware should be early (avoids unnecessary processing)
- Authentication should be lazy (only run when needed)
- Response caching middleware can short-circuit the entire pipeline

---

### Q8. What is the Options pattern? Explain `IOptions`, `IOptionsSnapshot`, `IOptionsMonitor`.

**Configuration binding hierarchy:**

```
appsettings.json → IConfiguration → Options Pattern → Strongly-typed class → Your code
```

**The three interfaces:**

```csharp
// IOptions<T> — Singleton, never reloads
public class StartupService(IOptions<AppSettings> options)
{
    // options.Value is computed ONCE, never changes
}

// IOptionsSnapshot<T> — Scoped, reloads per request
public class RequestService(IOptionsSnapshot<AppSettings> options)
{
    // options.Value reflects appsettings.json changes on next request
}

// IOptionsMonitor<T> — Singleton, notifies on change
public class BackgroundWorker(IOptionsMonitor<AppSettings> options)
{
    public BackgroundWorker(IOptionsMonitor<AppSettings> options)
    {
        _settings = options.CurrentValue;
        options.OnChange(newValue =>
        {
            _settings = newValue;
            // react to config change in real-time
        });
    }
}
```

**Practical decision tree:**

```
Is the consuming service a Singleton?
  → Yes: Use IOptionsMonitor (can react to changes)
  → No: Does config change at runtime?
      → Yes: Use IOptionsSnapshot (scoped, reloads per request)
      → No: Use IOptions (simplest, good enough)
```

**Post-configure and named options:**

```csharp
// Post-configure runs AFTER normal configure — good for computed defaults
builder.Services.PostConfigure<SmtpOptions>(opts =>
{
    if (string.IsNullOrEmpty(opts.Host))
        opts.Host = "localhost";
});

// Named options — multiple instances of the same type
builder.Services.Configure<ConnectionOptions>("Primary", config.GetSection("PrimaryDb"));
builder.Services.Configure<ConnectionOptions>("ReadReplica", config.GetSection("ReplicaDb"));
```

---

### Q9. Explain caching strategies in ASP.NET Core.

**In-Memory Cache (`IMemoryCache`):**

```csharp
builder.Services.AddMemoryCache();

public class ProductService(IMemoryCache cache, IProductRepository repo)
{
    public async Task<Product> GetProductAsync(int id)
    {
        return await cache.GetOrCreateAsync($"product:{id}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            entry.SlidingExpiration = TimeSpan.FromMinutes(2);
            entry.Priority = CacheItemPriority.High;
            
            return await repo.GetByIdAsync(id);
        });
    }
}
```

**Expiration policies:**

| Policy | Behavior |
|--------|----------|
| Absolute | Expires at a fixed time regardless of access |
| Sliding | Resets timer on each access. Expires after N minutes of inactivity |
| Both | Sliding within absolute maximum. Prevents "eternal" sliding cache |

**Distributed Cache (`IDistributedCache`):**

```csharp
builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = "localhost:6379";
    options.InstanceName = "myapp:";
});

// Interface is serialization-based (byte[])
await _distributedCache.SetStringAsync("key", JsonSerializer.Serialize(data),
    new DistributedCacheEntryOptions
    {
        AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30)
    });
```

**In-Memory vs Distributed:**

| Aspect | In-Memory | Distributed (Redis) |
|--------|-----------|-------------------|
| Speed | Fastest (~ns) | Fast (~1ms network) |
| Shared across instances | No | Yes |
| Survives app restart | No | Yes |
| Memory limit | App process memory | Redis server memory |
| Serialization | None (stores objects) | Required (byte[]) |

**Cache-Aside pattern (most common):**

```
1. Check cache → found? → return cached value
2. Not found → query database
3. Store result in cache
4. Return result
```

**Cache Stampede problem:**

If the cache expires and 1000 concurrent requests hit the same key, ALL 1000 query the database simultaneously. Solution: use `SemaphoreSlim` or the `GetOrCreateAsync` pattern which handles this internally for `IMemoryCache`.

**Common mistake:** Caching null results. If a product does not exist, caching `null` prevents repeated database lookups for invalid IDs. But the cache entry needs a shorter TTL to handle the case where the product is created later.

---

### Q10. What are Background Services vs Hosted Services?

**`IHostedService`** — Base interface for host-managed services:

```csharp
public interface IHostedService
{
    Task StartAsync(CancellationToken cancellationToken);
    Task StopAsync(CancellationToken cancellationToken);
}
```

**`BackgroundService`** — Abstract class implementing `IHostedService` for long-running background tasks:

```csharp
public class QueueProcessor : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var message = await _queue.DequeueAsync(stoppingToken);
            await ProcessMessageAsync(message);
        }
    }
}
```

**Common patterns:**

**Periodic work:**

```csharp
protected override async Task ExecuteAsync(CancellationToken stoppingToken)
{
    using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
    
    while (await timer.WaitForNextTickAsync(stoppingToken))
    {
        await CleanupExpiredSessionsAsync();
    }
}
```

**Queue processing (with Channels):**

```csharp
protected override async Task ExecuteAsync(CancellationToken stoppingToken)
{
    await foreach (var item in _channel.Reader.ReadAllAsync(stoppingToken))
    {
        try
        {
            await ProcessAsync(item);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to process {ItemId}", item.Id);
            // don't rethrow — keep processing other items
        }
    }
}
```

**Multiple concurrent consumers:**

```csharp
protected override async Task ExecuteAsync(CancellationToken stoppingToken)
{
    var workers = Enumerable.Range(0, 3)
        .Select(_ => ProcessQueueAsync(stoppingToken));
    
    await Task.WhenAll(workers);
}
```

**Common mistake:** Not handling exceptions inside `ExecuteAsync`. An unhandled exception silently kills the background service. Always wrap in try-catch and log the error.

---

## ADVANCED

---

### Q11. Explain the difference between `Session` and `TempData`.

**Session** — Server-side storage scoped to a user's browser session. Requires session middleware and a backing store.

```csharp
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(20);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

// Store
HttpContext.Session.SetString("theme", "dark");
HttpContext.Session.SetInt32("cartCount", 5);

// Retrieve
var theme = HttpContext.Session.GetString("theme");
```

**TempData** — Data that persists for ONE subsequent request only. Used for redirect scenarios (Post-Redirect-Get pattern).

```csharp
// In POST action
TempData["SuccessMessage"] = "Order created successfully!";
return RedirectToAction("Index");

// In GET action (next request) — TempData is available
var message = TempData["SuccessMessage"];  // available
// On the NEXT request after this — TempData is gone
```

| Aspect | Session | TempData |
|--------|---------|----------|
| Lifespan | Until timeout or session end | Until read (one request) |
| Backing store | In-memory, Redis, SQL Server | Cookie or Session |
| Use case | User preferences, cart | Flash messages, PRG pattern |
| Performance impact | Server memory / network | Minimal (cookie-based) |

**TempData with `Peek` and `Keep`:**

```csharp
TempData.Peek("key");  // read WITHOUT marking for deletion
TempData.Keep("key");  // keep for the NEXT request too
```

**Common mistake:** Using Session for everything. Session requires affinity (sticky sessions) or distributed storage in multi-instance deployments. Prefer stateless approaches (JWT, query parameters) where possible.

---

### Q12. Explain custom middleware patterns for cross-cutting concerns.

**Pattern 1: Request/Response logging middleware:**

```csharp
public class RequestLoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestLoggingMiddleware> _logger;

    public async Task InvokeAsync(HttpContext context)
    {
        var requestId = Guid.NewGuid().ToString("N")[..8];
        
        using (_logger.BeginScope(new Dictionary<string, object>
        {
            ["RequestId"] = requestId,
            ["Method"] = context.Request.Method,
            ["Path"] = context.Request.Path
        }))
        {
            var sw = Stopwatch.StartNew();
            
            try
            {
                await _next(context);
            }
            finally
            {
                sw.Stop();
                _logger.LogInformation(
                    "HTTP {Method} {Path} → {StatusCode} in {Elapsed}ms",
                    context.Request.Method,
                    context.Request.Path,
                    context.Response.StatusCode,
                    sw.ElapsedMilliseconds);
            }
        }
    }
}
```

**Pattern 2: Tenant resolution middleware:**

```csharp
public class TenantMiddleware
{
    public async Task InvokeAsync(HttpContext context, ITenantContext tenantContext)
    {
        var tenantId = context.Request.Headers["X-Tenant-Id"].FirstOrDefault()
                    ?? context.Request.Query["tenantId"].FirstOrDefault();

        if (string.IsNullOrEmpty(tenantId))
        {
            context.Response.StatusCode = 400;
            await context.Response.WriteAsync("Tenant ID is required");
            return;  // short-circuit
        }

        tenantContext.SetTenant(tenantId);
        await _next(context);
    }
}
```

**Pattern 3: Circuit breaker middleware:**

```csharp
public class CircuitBreakerMiddleware
{
    private int _failureCount;
    private DateTime _lastFailure;
    private const int Threshold = 5;
    private static readonly TimeSpan ResetTimeout = TimeSpan.FromSeconds(30);

    public async Task InvokeAsync(HttpContext context)
    {
        if (_failureCount >= Threshold && 
            DateTime.UtcNow - _lastFailure < ResetTimeout)
        {
            context.Response.StatusCode = 503;
            await context.Response.WriteAsync("Service temporarily unavailable");
            return;
        }

        try
        {
            await _next(context);
            Interlocked.Exchange(ref _failureCount, 0);
        }
        catch
        {
            Interlocked.Increment(ref _failureCount);
            _lastFailure = DateTime.UtcNow;
            throw;
        }
    }
}
```

---

### Q13. How does `UseExceptionHandler` work internally?

`UseExceptionHandler` is a middleware that wraps the ENTIRE downstream pipeline in a try-catch:

```csharp
// Simplified internal implementation
public async Task InvokeAsync(HttpContext context)
{
    try
    {
        await _next(context);  // entire downstream pipeline
    }
    catch (Exception ex)
    {
        context.Response.Clear();
        context.Response.StatusCode = 500;
        
        // Store the exception for the error handler
        context.Features.Set<IExceptionHandlerFeature>(
            new ExceptionHandlerFeature { Error = ex, Path = context.Request.Path });
        
        // Re-execute the pipeline with the error handler path
        context.Request.Path = _errorHandlerPath;
        await _next(context);  // calls the error handler endpoint
    }
}
```

**Custom error handling with `IExceptionHandler` (.NET 8):**

```csharp
public class GlobalExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext context, Exception exception, CancellationToken ct)
    {
        var problemDetails = new ProblemDetails
        {
            Status = exception switch
            {
                NotFoundException => StatusCodes.Status404NotFound,
                ValidationException => StatusCodes.Status400BadRequest,
                _ => StatusCodes.Status500InternalServerError
            },
            Title = "An error occurred",
            Detail = exception.Message
        };

        context.Response.StatusCode = problemDetails.Status.Value;
        await context.Response.WriteAsJsonAsync(problemDetails, ct);
        return true;  // exception handled
    }
}

// Registration
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
app.UseExceptionHandler();
```

**Why `UseExceptionHandler` must be FIRST:**

```csharp
app.UseExceptionHandler();  // FIRST — catches everything below
app.UseHttpsRedirection();
app.UseAuthentication();
app.MapControllers();        // if controller throws, ExceptionHandler catches it
```

If placed later, exceptions from earlier middleware are not caught.

---

### Q14. How does Response Caching vs Output Caching work?

**Response Caching Middleware** — HTTP-based caching that respects `Cache-Control` headers:

```csharp
app.UseResponseCaching();

[ResponseCache(Duration = 60, VaryByQueryKeys = new[] { "page" })]
public ActionResult GetProducts(int page) { }
// Adds: Cache-Control: public, max-age=60
```

**Output Caching (.NET 7+)** — Server-side caching that is MORE flexible:

```csharp
builder.Services.AddOutputCache(options =>
{
    options.AddBasePolicy(builder => builder.Expire(TimeSpan.FromMinutes(5)));
    options.AddPolicy("products", builder => 
        builder.Tag("products").Expire(TimeSpan.FromMinutes(10)));
});

app.UseOutputCache();

[OutputCache(PolicyName = "products")]
public ActionResult GetProducts() { }

// Cache invalidation by tag
app.MapPost("/products", async (IOutputCacheStore store) =>
{
    await store.EvictByTagAsync("products", default);
});
```

| Feature | Response Caching | Output Caching |
|---------|-----------------|----------------|
| Cache location | CDN, browser, middleware | Server only |
| Invalidation | Time-based only | Tag-based, programmatic |
| Vary by | Headers, query string | Query, headers, custom |
| POST support | No | Yes |
| Authenticated | No | Yes (with configuration) |

**Common mistake:** Using Response Caching for authenticated content. Cached responses could be served to the wrong user. Use Output Caching with proper VaryBy policies or disable caching for authenticated endpoints.

---

*End of Section 3. Continue to Section 4: Entity Framework Core → File 5.*
