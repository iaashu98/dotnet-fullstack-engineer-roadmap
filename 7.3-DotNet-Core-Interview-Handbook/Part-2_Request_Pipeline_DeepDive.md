# Part 2 — Request Pipeline Deep Dive

> **Rapid Fire .NET Core Interview Handbook — Senior Backend Engineer (6 YOE)**

---

## Question 10: Middleware Concept — Deep Dive

### 🔹 What
Middleware is a **composable pipeline of request/response handlers**. Each middleware component:
1. Receives the HTTP request.
2. Can process it, modify it, or short-circuit it.
3. Calls `next()` to pass control to the next middleware.
4. Can process the response on the way back.

Mental model: **Russian nesting dolls**. Each middleware wraps around the next. The request goes IN through the layers, hits the endpoint, and the response comes BACK OUT through the same layers in reverse.

```
Request  → [Exception Handler] → [HTTPS Redirect] → [Auth] → [CORS] → [Routing] → [Endpoint]
Response ← [Exception Handler] ← [HTTPS Redirect] ← [Auth] ← [CORS] ← [Routing] ← [Endpoint]
```

### 🔹 Why
Middleware gives you cross-cutting concerns (logging, auth, error handling, compression) without coupling them to your business logic. Each middleware is a single-responsibility unit.

### 🔹 When
Use middleware for concerns that apply to ALL (or most) requests. Use filters for concerns specific to controller actions.

### 🔹 How
Under the hood, each middleware is a `RequestDelegate` — a function of type `Func<HttpContext, Task>`. The pipeline is built by composing these delegates:

```csharp
// Inline middleware — for understanding the concept
app.Use(async (context, next) =>
{
    var stopwatch = Stopwatch.StartNew();
    
    await next(context); // Call next middleware
    
    stopwatch.Stop();
    context.Response.Headers["X-Response-Time"] = $"{stopwatch.ElapsedMilliseconds}ms";
});

// Terminal middleware — doesn't call next()
app.Run(async context =>
{
    await context.Response.WriteAsync("Hello World");
    // This is the END of the pipeline — no next() call
});
```

### 🔹 Common Interview Traps

1. **"Middleware is like a filter"** — Not exactly. Middleware operates on the raw HTTP pipeline (before routing). Filters operate within the MVC pipeline (after routing, on specific endpoints).
2. **"Order of app.UseXxx() doesn't matter"** — Critical mistake. `UseAuthentication()` must come before `UseAuthorization()`. `UseRouting()` must come before `UseCors()` and `UseAuthorization()`.
3. **"Middleware can access route data"** — Only after `UseRouting()`. Middleware registered before routing doesn't know which endpoint was selected.

---

## Question 11: Middleware Order — Why It's Critical

### 🔹 What
The recommended middleware order for a typical ASP.NET Core API:

```csharp
app.UseExceptionHandler();      // 1. Catch all exceptions (outermost)
app.UseHsts();                   // 2. HSTS header
app.UseHttpsRedirection();       // 3. Redirect HTTP → HTTPS
app.UseStaticFiles();            // 4. Serve static files (short-circuits if hit)
app.UseRouting();                // 5. Match request to endpoint
app.UseCors();                   // 6. CORS check (needs routing to know which policies apply)
app.UseAuthentication();         // 7. Who are you?
app.UseAuthorization();          // 8. Are you allowed?
app.UseRateLimiter();            // 9. Rate limiting
app.MapControllers();            // 10. Execute the matched endpoint
```

### 🔹 Why
Each middleware relies on work done by prior middleware:
- **Exception handler first** — catches exceptions from ALL subsequent middleware.
- **Routing before auth** — authorization needs to know WHICH endpoint to check policies for.
- **Authentication before authorization** — you must know WHO the user is before checking WHAT they can do.
- **CORS after routing** — endpoint-specific CORS policies need routing data.

### 🔹 How — What Goes Wrong

```csharp
// ❌ BAD: Auth before routing
app.UseAuthentication();
app.UseAuthorization();
app.UseRouting();
// Problem: Authorization doesn't know which endpoint was matched
// All endpoints get the default policy or none at all

// ❌ BAD: Exception handler in the middle
app.UseRouting();
app.UseExceptionHandler(); // Only catches exceptions from middleware AFTER this point
app.UseAuthorization();
// Problem: Exceptions in routing or prior middleware are NOT caught
```

### 🔹 Common Interview Traps

1. **"UseRouting is automatic in .NET 6+"** — Yes, it's called implicitly. But if you add it manually (e.g., for middleware placement), the explicit call takes precedence.
2. **"CORS doesn't need routing"** — It does for endpoint-specific CORS policies. Without routing, CORS can only apply application-wide policies.

---

## Question 12: Short-Circuiting the Pipeline

### 🔹 What
A middleware can **short-circuit** the pipeline by NOT calling `next()`. The request doesn't reach downstream middleware or the endpoint. Response is returned immediately.

### 🔹 When
Short-circuit for:
- Health check endpoints (no need for auth/routing).
- Static files (serve directly if file exists).
- Rate limiting (return 429 without processing).
- Request validation (reject malformed requests early).

### 🔹 Example

```csharp
// Custom middleware that blocks requests missing an API key
public class ApiKeyMiddleware
{
    private readonly RequestDelegate _next;
    private const string ApiKeyHeader = "X-Api-Key";

    public ApiKeyMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Headers.TryGetValue(ApiKeyHeader, out var apiKey)
            || apiKey != "my-secret-key")
        {
            context.Response.StatusCode = 401;
            await context.Response.WriteAsJsonAsync(new { error = "Invalid API key" });
            return; // SHORT-CIRCUIT — don't call _next
        }

        await _next(context); // Continue pipeline
    }
}
```

### 🔹 Common Interview Traps

1. **"Short-circuiting skips the response pipeline too"** — Yes. Response middleware (logging, headers) registered AFTER the short-circuiting middleware still runs on the way back. But middleware registered BEFORE it won't see the response from downstream.
2. **"Static file middleware should be after auth"** — Only if you need to protect static files. Typically, static files are public — put `UseStaticFiles()` early for performance.

---

## Question 13: Exception Handling Middleware

### 🔹 What
`UseExceptionHandler()` catches unhandled exceptions from ANY downstream middleware and converts them into proper HTTP error responses.

### 🔹 Why
Without it, Kestrel sends a generic 500 with a stack trace (in Development) or an empty response (in Production). The exception handler middleware gives you control over error response format, logging, and error correlation IDs.

### 🔹 Example

```csharp
// Global exception handler — Production-grade
app.UseExceptionHandler(errorApp =>
{
    errorApp.Run(async context =>
    {
        var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
        var logger = context.RequestServices.GetRequiredService<ILogger<Program>>();
        var correlationId = Guid.NewGuid().ToString();

        logger.LogError(exception, "Unhandled exception. CorrelationId: {CorrelationId}", correlationId);

        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/json";

        await context.Response.WriteAsJsonAsync(new
        {
            error = "An unexpected error occurred",
            correlationId,
            // NEVER expose stack traces or exception details in production
        });
    });
});

// .NET 8+ — IExceptionHandler interface (cleaner)
public class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) => _logger = logger;

    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        _logger.LogError(exception, "Unhandled exception");

        var problemDetails = new ProblemDetails
        {
            Status = StatusCodes.Status500InternalServerError,
            Title = "Internal Server Error",
            Type = "https://httpstatuses.com/500"
        };

        context.Response.StatusCode = 500;
        await context.Response.WriteAsJsonAsync(problemDetails, ct);
        return true; // Exception handled
    }
}

// Registration
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();
app.UseExceptionHandler();
```

### 🔹 Common Interview Traps

1. **"Try-catch in every controller"** — Anti-pattern. Use global exception handling middleware. Controllers should throw; the middleware catches.
2. **"Return stack traces in production"** — Security vulnerability. Exposes internal code paths. Return a correlation ID instead.
3. **"Exception middleware position"** — Must be FIRST in the pipeline. If it's after other middleware, exceptions in those middleware won't be caught.

---

## Question 14: Filters vs Middleware

### 🔹 What

| Aspect | Middleware | Filters |
|--------|-----------|---------|
| Scope | ALL requests | Specific controllers/actions |
| Pipeline | HTTP pipeline (before routing) | MVC pipeline (after routing) |
| Access to | `HttpContext` only | `HttpContext` + MVC context (ModelState, ActionArguments, ActionResult) |
| Order | Registration order in `Program.cs` | Attribute order + global registration |
| Types | — | Authorization, Resource, Action, Exception, Result |

### 🔹 When
**Middleware:** Cross-cutting concerns (logging, CORS, compression, auth, rate limiting).
**Filters:** MVC-specific logic (validation, action-level caching, audit logging per action, transforming results).

### 🔹 How — Filter Pipeline

```
Request
  ↓ Authorization Filter   (check permissions)
  ↓ Resource Filter         (caching, model binding shortcut)
  ↓ Model Binding           (bind request to parameters)
  ↓ Action Filter (Before)  (pre-processing — validate, log)
  ↓ Action Execution        (your controller method)
  ↓ Action Filter (After)   (post-processing — transform result)
  ↓ Exception Filter        (catch exceptions from action + action filters)
  ↓ Result Filter (Before)  (before result execution)
  ↓ Result Execution        (serialize response)
  ↓ Result Filter (After)   (after result execution)
Response
```

### 🔹 Example

```csharp
// Action filter for audit logging
public class AuditLogFilter : IAsyncActionFilter
{
    private readonly ILogger<AuditLogFilter> _logger;

    public AuditLogFilter(ILogger<AuditLogFilter> logger) => _logger = logger;

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var userId = context.HttpContext.User.FindFirst("sub")?.Value;
        var action = context.ActionDescriptor.DisplayName;
        var args = context.ActionArguments;

        _logger.LogInformation("User {UserId} executing {Action} with {@Args}",
            userId, action, args);

        var result = await next(); // Execute the action

        if (result.Exception != null)
            _logger.LogWarning("Action {Action} threw {Exception}", action, result.Exception.Message);
    }
}

// Apply globally
builder.Services.AddControllers(options =>
{
    options.Filters.Add<AuditLogFilter>();
});

// Apply per-action
[ServiceFilter(typeof(AuditLogFilter))]
[HttpPost]
public IActionResult CreateOrder(CreateOrderRequest request) { ... }
```

### 🔹 Common Interview Traps

1. **"Use middleware for validation"** — Middleware doesn't have access to model binding results. Use Action Filters for input validation.
2. **"Exception filters catch all exceptions"** — They catch exceptions in actions and action filters ONLY. Exceptions in middleware are caught by the exception handling middleware.
3. **"Filters are only attribute-based"** — No. You can register them globally, per-controller, or per-action. `ServiceFilter` and `TypeFilter` support DI injection.

---

## Question 15: Model Binding Internals

### 🔹 What
Model binding converts HTTP request data into .NET objects (action method parameters). It reads from multiple sources in order:
1. **Route values** (`/api/orders/{id}`)
2. **Query string** (`?page=1&size=20`)
3. **Request body** (JSON, form data)
4. **Headers** (with `[FromHeader]`)
5. **Services** (with `[FromServices]` — DI injection)

### 🔹 How
For `[ApiController]`:
- Complex types: bound from body (`[FromBody]` is implicit).
- Simple types: bound from route/query.
- `[ApiController]` automatically validates model state and returns 400 if invalid.

```csharp
// Body binding (implicit for complex types)
[HttpPost]
public IActionResult Create(CreateOrderRequest request)
// Equivalent to: Create([FromBody] CreateOrderRequest request)

// Explicit binding
[HttpGet("{id}")]
public IActionResult Get(
    [FromRoute] int id,           // From URL path
    [FromQuery] bool includeItems, // From query string
    [FromHeader(Name = "X-Correlation-Id")] string correlationId) // From header
```

### 🔹 Common Interview Traps

1. **"[ApiController] doesn't affect validation"** — It does. `[ApiController]` automatically returns `400 ValidationProblemDetails` for invalid model state. Without it, you must check `ModelState.IsValid` manually.
2. **"JSON deserialization uses Newtonsoft by default"** — In .NET 6+, `System.Text.Json` is the default. Add `Microsoft.AspNetCore.Mvc.NewtonsoftJson` if you need Newtonsoft features.
3. **"FromBody can be called multiple times"** — No. The request body stream is read once. Reading it again requires `EnableBuffering()`.

---

## Question 16: Endpoint Routing Internals

### 🔹 What
Endpoint routing is a two-phase process:
1. **Route matching** (`UseRouting()`) — Examines the URL and HTTP method, matches to an endpoint.
2. **Endpoint execution** (`MapControllers()` / `MapGet()`) — Executes the matched endpoint's delegate.

Between these phases, middleware can inspect which endpoint was selected (e.g., authorization middleware checks the endpoint's `[Authorize]` metadata).

### 🔹 How
ASP.NET Core builds a **route table** at startup — a trie-like data structure of all registered endpoints. At runtime:
1. `UseRouting()` inspects the request URL, walks the route table, finds the best match.
2. The matched endpoint's metadata (`[Authorize]`, `[EnableCors]`, etc.) is attached to `HttpContext`.
3. Middleware between routing and endpoint execution can read this metadata.
4. The endpoint's `RequestDelegate` is invoked.

```csharp
// Attribute routing
[Route("api/orders")]
[HttpGet("{id:int:min(1)}")] // Route with constraint: id must be int >= 1

// Conventional routing (less common for APIs)
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");
```

### 🔹 Common Interview Traps

1. **"Route matching is simple string comparison"** — No. It uses a precedence algorithm: literal segments > constrained parameters > unconstrained parameters > catch-all.
2. **"Attribute routing and conventional routing work together"** — You can mix them, but `[ApiController]` requires attribute routing.

---

## Question 17: Output Caching & Response Caching

### 🔹 What

| Feature | Response Caching | Output Caching (.NET 7+) |
|---------|-----------------|------------------------|
| Where | Client / CDN / Proxy | Server-side (in-process or distributed) |
| Mechanism | HTTP cache headers (`Cache-Control`) | Server stores the serialized response |
| Control | Client can ignore headers | Server fully controls caching |
| Vary | By headers (Accept, Authorization) | By headers, query, route values, custom |
| Invalidation | TTL-based, `no-cache`, `max-age` | Tag-based eviction, programmatic invalidation |

### 🔹 When
**Response caching**: Public content served through CDNs (product images, blog posts). Limited control — relies on clients/proxies honoring headers.

**Output caching**: API responses that are expensive to compute but acceptable to serve stale for a short period (dashboard data, search results).

### 🔹 Example

```csharp
// Output caching (.NET 7+)
builder.Services.AddOutputCache(options =>
{
    options.AddBasePolicy(builder => builder.Expire(TimeSpan.FromMinutes(5)));
    options.AddPolicy("ProductCatalog", builder =>
        builder.Expire(TimeSpan.FromMinutes(30))
               .Tag("products")
               .SetVaryByQuery("category", "page"));
});

app.UseOutputCache();

// Apply to endpoint
[HttpGet]
[OutputCache(PolicyName = "ProductCatalog")]
public async Task<IActionResult> GetProducts(string category, int page) { ... }

// Invalidate by tag
public async Task<IActionResult> UpdateProduct(int id, UpdateRequest request)
{
    await _service.UpdateAsync(id, request);
    await _cache.EvictByTagAsync("products", default); // Invalidate all product cache
    return NoContent();
}
```

### 🔹 Common Interview Traps

1. **"Response caching caches on the server"** — By default, no. It sets HTTP headers. The server-side `ResponseCaching` middleware stores responses but has limitations (doesn't cache authenticated responses).
2. **"Output caching works for POST"** — No. It only caches GET/HEAD by default.

---

## Question 18: Rate Limiting Middleware (.NET 7+)

### 🔹 What
Built-in rate limiting middleware that throttles requests based on configurable algorithms:
- **Fixed window** — X requests per Y seconds.
- **Sliding window** — Like fixed window but smoothed over time.
- **Token bucket** — Requests consume tokens; tokens replenish at a rate.
- **Concurrency** — Limits concurrent requests (not per-time-window).

### 🔹 Example

```csharp
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    // Global policy: 100 requests per minute per IP
    options.AddFixedWindowLimiter("fixed", opt =>
    {
        opt.PermitLimit = 100;
        opt.Window = TimeSpan.FromMinutes(1);
        opt.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        opt.QueueLimit = 10;
    });

    // Per-user policy
    options.AddSlidingWindowLimiter("per-user", opt =>
    {
        opt.PermitLimit = 50;
        opt.Window = TimeSpan.FromMinutes(1);
        opt.SegmentsPerWindow = 6; // 10-second sliding windows
    });

    // Partition by IP or user
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        return RateLimitPartition.GetFixedWindowLimiter(ip, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 100,
            Window = TimeSpan.FromMinutes(1)
        });
    });
});

app.UseRateLimiter();

// Apply to specific endpoints
[HttpGet]
[EnableRateLimiting("per-user")]
public IActionResult GetOrders() { ... }
```

### 🔹 Common Interview Traps

1. **"Rate limiting is only for external APIs"** — Internal microservices also benefit (prevent cascading failures, protect shared resources).
2. **"In-memory rate limiting works in load-balanced setups"** — No. Each server has its own counter. Use a distributed store (Redis) for accurate cross-server limiting.
