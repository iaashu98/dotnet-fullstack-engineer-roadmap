# ASP.NET Core Middleware & Filters Handbook — Part 4

> **Scope:** Filters Mental Model → Filter Types → Custom Filters → Decision Framework → Common Mistakes → Real-World Examples  
> **Weight:** Filters (30% of handbook)  
> **Level:** Intermediate to Senior  
> **Runtime:** .NET 8 / ASP.NET Core 8

---

## 1. Filters Mental Model

### 1.1 Where Filters Sit Relative to Middleware

```
┌─────────────────────────────────────────────────────────────────────┐
│                       MIDDLEWARE PIPELINE                             │
│                                                                       │
│  Exception MW → Logging MW → Auth MW → Authorization MW → ...        │
│                                                                       │
│  ┌───────────────────────────────────────────────────────────────────┐ │
│  │                    ENDPOINT ROUTING                               │ │
│  │                                                                   │ │
│  │   ┌───────────────────────────────────────────────────────────┐   │ │
│  │   │                  MVC FILTER PIPELINE                      │   │ │
│  │   │                                                           │   │ │
│  │   │  ┌─ Authorization Filters ─────────────────────────────┐  │   │ │
│  │   │  │  ┌─ Resource Filters ────────────────────────────┐  │  │   │ │
│  │   │  │  │    MODEL BINDING happens here                  │  │  │   │ │
│  │   │  │  │  ┌─ Action Filters ────────────────────────┐  │  │  │   │ │
│  │   │  │  │  │                                          │  │  │  │   │ │
│  │   │  │  │  │    ┌── CONTROLLER ACTION ──────────┐     │  │  │  │   │ │
│  │   │  │  │  │    │   Your code runs here          │     │  │  │  │   │ │
│  │   │  │  │  │    └────────────────────────────────┘     │  │  │  │   │ │
│  │   │  │  │  │                                          │  │  │  │   │ │
│  │   │  │  │  └─ Action Filters (after) ────────────────┘  │  │  │   │ │
│  │   │  │  │    ┌─ Exception Filters ─────────────────┐    │  │  │   │ │
│  │   │  │  │    │  (only if exception occurred)        │    │  │  │   │ │
│  │   │  │  │    └────────────────────────────────────┘    │  │  │   │ │
│  │   │  │  │  ┌─ Result Filters ────────────────────────┐  │  │  │   │ │
│  │   │  │  │  │    RESULT EXECUTION (serialization)      │  │  │  │   │ │
│  │   │  │  │  └─ Result Filters (after) ───────────────┘  │  │  │   │ │
│  │   │  │  └─ Resource Filters (after) ───────────────────┘  │  │   │ │
│  │   │  └─────────────────────────────────────────────────────┘  │   │ │
│  │   └───────────────────────────────────────────────────────────┘   │ │
│  └───────────────────────────────────────────────────────────────────┘ │
└─────────────────────────────────────────────────────────────────────────┘
```

**Key insight:** Filters live **inside** the MVC pipeline, which itself lives inside the innermost middleware (endpoint dispatch). Middleware wraps the entire request lifecycle; filters wrap only the controller action execution.

### 1.2 Why Filters Exist When Middleware Already Does Cross-Cutting

Middleware operates on **raw HTTP**: `HttpContext`, request headers, response body stream. It has no concept of controllers, action parameters, or model state.

Filters operate on **MVC-level abstractions**: `ActionExecutingContext`, deserialized action arguments, `ModelState`, `IActionResult`. They exist because:

1. **Action arguments are available** — you can inspect the deserialized DTO before the action runs
2. **Model state is available** — validation has already run
3. **Result interception** — you can modify the `IActionResult` before it writes to the response
4. **Granular targeting** — attribute-based: apply to a single action, a controller, or globally
5. **Type safety** — you work with typed C# objects, not raw HTTP

**Mental model:** Middleware = HTTP plumbing engineer. Filter = business logic interceptor.

---

## 2. Types of Filters — Execution Order

### 2.1 Complete Execution Flow

```
Request arrives at MVC pipeline
│
├── (1) Authorization Filters — can short-circuit with 401/403
│       └── If fail → Response sent immediately, nothing else runs
│
├── (2) Resource Filters — OnResourceExecuting
│       └── Can short-circuit (e.g., response caching)
│       └── Can access endpoint metadata
│
├── (3) Model Binding — framework deserializes request data
│
├── (4) Action Filters — OnActionExecuting
│       └── Can inspect/modify action arguments
│       └── Can short-circuit by setting context.Result
│
├── (5) ACTION METHOD EXECUTES
│
├── (6) Action Filters — OnActionExecuted
│       └── Can inspect/modify the IActionResult
│       └── Can handle exceptions (set ExceptionHandled)
│
├── (7) Exception Filters (ONLY if exception was thrown)
│       └── Can convert exceptions to IActionResult
│       └── Sets ExceptionHandled = true to suppress propagation
│
├── (8) Result Filters — OnResultExecuting
│       └── Can modify or replace the result
│       └── Last chance before serialization
│
├── (9) RESULT EXECUTION — IActionResult writes to HttpResponse
│
├── (10) Result Filters — OnResultExecuted
│        └── Response is already written (observe only)
│
└── (11) Resource Filters — OnResourceExecuted
         └── Outermost filter, response path
```

### 2.2 Authorization Filters

Run first. Designed for access control within the MVC pipeline.

```csharp
public class RequiresPermissionFilter : IAuthorizationFilter
{
    private readonly string _permission;

    public RequiresPermissionFilter(string permission) => _permission = permission;

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var user = context.HttpContext.User;
        
        if (!user.Identity?.IsAuthenticated ?? true)
        {
            context.Result = new UnauthorizedResult();
            return; // Short-circuit — no further filters or action runs
        }

        if (!user.HasClaim("permission", _permission))
        {
            context.Result = new ForbidResult();
            return;
        }
        
        // Authorized — pipeline continues
    }
}

// Attribute wrapper
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public class RequiresPermissionAttribute : TypeFilterAttribute
{
    public RequiresPermissionAttribute(string permission) 
        : base(typeof(RequiresPermissionFilter))
    {
        Arguments = new object[] { permission };
    }
}

// Usage
[HttpDelete("{id}")]
[RequiresPermission("products:delete")]
public IActionResult Delete(int id) { }
```

**When to use authorization filter vs `[Authorize]` attribute:**
- `[Authorize]` → standard role/policy-based authorization
- Custom authorization filter → when you need custom logic (tenant checks, feature flags, dynamic permissions)

### 2.3 Resource Filters

Run after authorization, before model binding. Ideal for short-circuiting before expensive work.

```csharp
// Response caching at the filter level
public class CacheResourceFilter : IAsyncResourceFilter
{
    private readonly IDistributedCache _cache;
    private readonly int _cacheDurationSeconds;

    public CacheResourceFilter(IDistributedCache cache, int cacheDurationSeconds)
    {
        _cache = cache;
        _cacheDurationSeconds = cacheDurationSeconds;
    }

    public async Task OnResourceExecutionAsync(
        ResourceExecutingContext context, 
        ResourceExecutionDelegate next)
    {
        // Only cache GET requests
        if (context.HttpContext.Request.Method != HttpMethods.Get)
        {
            await next();
            return;
        }

        var cacheKey = GenerateCacheKey(context.HttpContext.Request);
        var cached = await _cache.GetStringAsync(cacheKey);

        if (cached is not null)
        {
            // Short-circuit: return cached response
            context.Result = new ContentResult
            {
                Content = cached,
                ContentType = "application/json",
                StatusCode = 200
            };
            return; // Model binding, action filters, action — NONE of this runs
        }

        var executedContext = await next();

        // Cache the result on the way out
        if (executedContext.Result is ObjectResult { StatusCode: 200 } objectResult)
        {
            var json = JsonSerializer.Serialize(objectResult.Value);
            await _cache.SetStringAsync(cacheKey, json, new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(_cacheDurationSeconds)
            });
        }
    }

    private static string GenerateCacheKey(HttpRequest request)
        => $"resource_cache:{request.Path}:{request.QueryString}";
}
```

**Why resource filters for caching:** Model binding hasn't happened yet. If you can serve from cache, you skip deserialization, validation, controller construction, DI resolution, and action execution — massive performance win.

### 2.4 Action Filters

The most commonly used filter type. Wrap the action method execution.

```csharp
// Audit logging filter — logs WHO did WHAT
public class AuditFilter : IAsyncActionFilter
{
    private readonly ILogger<AuditFilter> _logger;

    public AuditFilter(ILogger<AuditFilter> logger) => _logger = logger;

    public async Task OnActionExecutionAsync(
        ActionExecutingContext context,
        ActionExecutionDelegate next)
    {
        // BEFORE action
        var userId = context.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var action = context.ActionDescriptor.DisplayName;
        var args = context.ActionArguments;

        _logger.LogInformation(
            "Audit: User {UserId} invoking {Action} with args {@Arguments}",
            userId, action, args);

        var executedContext = await next(); // Execute the action

        // AFTER action
        if (executedContext.Exception is null)
        {
            var statusCode = (executedContext.Result as ObjectResult)?.StatusCode ?? 200;
            _logger.LogInformation(
                "Audit: User {UserId} completed {Action} with {StatusCode}",
                userId, action, statusCode);
        }
        else
        {
            _logger.LogWarning(
                "Audit: User {UserId} action {Action} failed: {Error}",
                userId, action, executedContext.Exception.Message);
        }
    }
}
```

**Short-circuiting from an action filter:**

```csharp
public class IdempotencyActionFilter : IAsyncActionFilter
{
    private readonly IDistributedCache _cache;

    public IdempotencyActionFilter(IDistributedCache cache) => _cache = cache;

    public async Task OnActionExecutionAsync(
        ActionExecutingContext context,
        ActionExecutionDelegate next)
    {
        if (context.HttpContext.Request.Method != HttpMethods.Post)
        {
            await next();
            return;
        }

        if (!context.HttpContext.Request.Headers
            .TryGetValue("Idempotency-Key", out var key) || string.IsNullOrEmpty(key))
        {
            await next();
            return;
        }

        var cached = await _cache.GetStringAsync($"idempotency:{key}");
        if (cached is not null)
        {
            // Short-circuit: set Result, don't call next()
            context.Result = new ContentResult
            {
                Content = cached,
                ContentType = "application/json",
                StatusCode = 200
            };
            return; // Action method never runs
        }

        var executedContext = await next();

        if (executedContext.Result is ObjectResult { StatusCode: >= 200 and < 300 } obj)
        {
            await _cache.SetStringAsync(
                $"idempotency:{key}",
                JsonSerializer.Serialize(obj.Value),
                new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(24)
                });
        }
    }
}
```

### 2.5 Exception Filters

Catch exceptions thrown from action methods, model binding, or action filters.

```csharp
public class DomainExceptionFilter : IExceptionFilter
{
    private readonly ILogger<DomainExceptionFilter> _logger;
    private readonly IHostEnvironment _env;

    public DomainExceptionFilter(
        ILogger<DomainExceptionFilter> logger, IHostEnvironment env)
    {
        _logger = logger;
        _env = env;
    }

    public void OnException(ExceptionContext context)
    {
        // Only handle domain exceptions — let infrastructure exceptions bubble up
        if (context.Exception is not DomainException domainEx)
            return;

        _logger.LogWarning(domainEx,
            "Domain exception in {Action}: {Message}",
            context.ActionDescriptor.DisplayName, domainEx.Message);

        var (statusCode, title) = domainEx switch
        {
            EntityNotFoundException =>       (404, "Not Found"),
            DuplicateEntityException =>      (409, "Conflict"),
            BusinessRuleException =>         (422, "Business Rule Violation"),
            InsufficientPermissionException => (403, "Forbidden"),
            _ =>                             (400, "Domain Error")
        };

        context.Result = new ObjectResult(new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = domainEx.Message,
            Instance = context.HttpContext.Request.Path,
            Extensions =
            {
                ["traceId"] = context.HttpContext.TraceIdentifier,
                ["errorCode"] = domainEx.ErrorCode
            }
        })
        {
            StatusCode = statusCode
        };

        context.ExceptionHandled = true; // Prevents propagation to middleware
    }
}
```

**Exception filter vs Middleware exception handler:**

| Aspect | Exception Filter | Middleware Exception Handler |
|--------|-----------------|----------------------------|
| Catches from | Actions, model binding, other filters | Everything including middleware |
| Returns | `IActionResult` (MVC-typed) | Writes directly to `HttpResponse` |
| Access to | `ExceptionContext` (action descriptor, model state) | `HttpContext` only |
| Scope | Global, controller, or action level | Global only |
| Use case | Business/domain exceptions | Infrastructure/catastrophic exceptions |

**Production pattern: Use both.** Exception filter for typed domain exceptions (returns proper `ProblemDetails`). Middleware for catching anything the filter doesn't handle (unexpected crashes).

### 2.6 Result Filters

Run around result execution (after action, before/after serialization).

```csharp
// Add envelope wrapper to all API responses
public class ResponseEnvelopeFilter : IAsyncResultFilter
{
    public async Task OnResultExecutionAsync(
        ResultExecutingContext context,
        ResultExecutionDelegate next)
    {
        if (context.Result is ObjectResult objectResult && 
            objectResult.Value is not ProblemDetails)
        {
            // Wrap in standard envelope
            objectResult.Value = new
            {
                Success = objectResult.StatusCode is >= 200 and < 300,
                Data = objectResult.Value,
                Meta = new
                {
                    Timestamp = DateTimeOffset.UtcNow,
                    TraceId = context.HttpContext.TraceIdentifier
                }
            };
        }

        await next(); // Execute result (serialization happens here)
    }
}
```

---

## 3. When to Use Filters Instead of Middleware

### 3.1 Decision Scenarios

#### Scenario: Log action parameters for an audit trail

```
Need deserialized action arguments? → YES → Action Filter ✅
```

Middleware sees raw request body (a stream of bytes). Only action filters see `ActionArguments` — the deserialized, validated C# objects.

#### Scenario: Validate that a tenant exists before any controller runs

```
Need for all requests (static files, health checks too)? → YES → Middleware ✅
Only for controller actions? → YES → Authorization Filter ✅
```

#### Scenario: Cache controller responses by key

```
Need to skip model binding and action entirely? → YES → Resource Filter ✅
Need to cache non-controller responses too? → YES → Middleware (response caching) ✅
```

#### Scenario: Transform exception to ProblemDetails

```
Only domain/business exceptions? → Exception Filter ✅
ALL exceptions (including from middleware)? → Middleware ✅
Both? → Use exception filter for typed responses + middleware as safety net ✅
```

#### Scenario: Add security headers to every response

```
All responses (static files, health checks, errors)? → Middleware ✅
Only controller responses? → Result Filter ✅ (but middleware is still better here)
```

### 3.2 Quick Reference

| Concern | Best Implementation | Why |
|---------|-------------------|-----|
| Request/response logging (HTTP level) | Middleware | Sees all traffic |
| Audit logging (who did what action) | Action Filter | Needs action arguments, user context |
| Global exception handling | Middleware | Catches everything |
| Domain exception → ProblemDetails | Exception Filter | Type-safe, returns IActionResult |
| Authentication | Middleware | HTTP-level concern |
| Custom authorization (per-action) | Authorization Filter | Needs endpoint metadata |
| Response caching | Resource Filter or Middleware | Resource filter skips model binding |
| Idempotency keys | Action Filter | Needs to cache action result |
| Request validation | Action Filter | Has access to ModelState |
| CORS | Middleware | Must handle preflight before routing |
| Rate limiting | Middleware | Reject before reaching controller |
| Response transformation | Result Filter | Can modify IActionResult before serialization |

---

## 4. Writing Custom Filters — Patterns

### 4.1 Dependency Injection in Filters

Filters need DI, but they're often applied as attributes — and attributes can't have constructor injection.

**Pattern 1: ServiceFilter** — filter is resolved from DI container

```csharp
// Register the filter itself in DI
builder.Services.AddScoped<AuditFilter>();

// Apply via attribute
[ServiceFilter(typeof(AuditFilter))]
[HttpPost]
public IActionResult Create(ProductDto dto) { }
```

**Pattern 2: TypeFilter** — filter is created with DI + extra arguments

```csharp
// No DI registration needed — TypeFilter handles creation
[TypeFilter(typeof(RequiresPermissionFilter), Arguments = new object[] { "admin:write" })]
[HttpDelete("{id}")]
public IActionResult Delete(int id) { }
```

**Pattern 3: Attribute + TypeFilter wrapper** (cleanest API)

```csharp
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public class AuditAttribute : ServiceFilterAttribute
{
    public AuditAttribute() : base(typeof(AuditFilter)) { }
}

// Clean usage
[Audit]
[HttpPost]
public IActionResult Create(ProductDto dto) { }
```

### 4.2 Filter Ordering

When multiple filters apply to the same action:

```csharp
// Global filter (lowest order = runs first)
builder.Services.AddControllers(options =>
{
    options.Filters.Add<GlobalLogFilter>(order: 1);
    options.Filters.Add<GlobalExceptionFilter>(order: 2);
});

// Controller-level
[ServiceFilter(typeof(AuditFilter), Order = 10)]
public class ProductsController : ControllerBase
{
    // Action-level
    [ServiceFilter(typeof(IdempotencyFilter), Order = 20)]
    [HttpPost]
    public IActionResult Create(ProductDto dto) { }
}
```

**Execution order:**
1. Global filters (by `Order`)
2. Controller filters (by `Order`)
3. Action filters (by `Order`)

**Nested execution:** For action filters with Before/After:

```
GlobalFilter.Before → ControllerFilter.Before → ActionFilter.Before
→ ACTION →
ActionFilter.After → ControllerFilter.After → GlobalFilter.After
```

---

## 5. Filters vs Middleware Decision Framework

### 5.1 The Architecture Decision Tree

```
┌─────────────────────────────────────────────────────────┐
│          Does this concern apply to ALL requests?        │
│          (static files, health checks, non-MVC)          │
├───────────────────────┬─────────────────────────────────┤
│         YES           │              NO                  │
│    → MIDDLEWARE        │     → Probably a FILTER         │
│                        │                                  │
│    Examples:           │  ┌──────────────────────────┐   │
│    - Exception handler │  │ Need action arguments    │   │
│    - Logging           │  │ or ModelState?           │   │
│    - CORS              │  ├──────┬───────────────────┤   │
│    - Auth              │  │ YES  │ → Action Filter   │   │
│    - Rate limiting     │  │      │   Resource Filter  │   │
│    - Security headers  │  ├──────┤───────────────────┤   │
│    - Compression       │  │ NO   │ Need to skip      │   │
│                        │  │      │ model binding?     │   │
│                        │  │      ├──────┬────────────┤   │
│                        │  │      │ YES  │ Resource   │   │
│                        │  │      │      │ Filter     │   │
│                        │  │      ├──────┴────────────┤   │
│                        │  │      │ Need to modify    │   │
│                        │  │      │ IActionResult?    │   │
│                        │  │      ├──────┬────────────┤   │
│                        │  │      │ YES  │ Result     │   │
│                        │  │      │      │ Filter     │   │
│                        │  │      ├──────┴────────────┤   │
│                        │  │      │ → Could use       │   │
│                        │  │      │   either, but     │   │
│                        │  │      │   filter is more  │   │
│                        │  │      │   targeted        │   │
│                        │  └──────┴───────────────────┘   │
└───────────────────────┴─────────────────────────────────┘
```

### 5.2 Anti-Patterns — When People Choose Wrong

**Anti-pattern 1: Filter that should be middleware**

```csharp
// ❌ This runs only for controller actions — health checks, static files miss it
public class RequestTimingFilter : IActionFilter
{
    public void OnActionExecuting(ActionExecutingContext context) { }
    public void OnActionExecuted(ActionExecutedContext context) { }
}

// ✅ Middleware sees ALL requests
public class RequestTimingMiddleware { /* ... */ }
```

**Anti-pattern 2: Middleware that should be a filter**

```csharp
// ❌ Middleware parsing action parameters from raw request body
public class MiddlewareThatParsesBody
{
    public async Task InvokeAsync(HttpContext context)
    {
        // Re-inventing model binding... action filter would just get the arguments
        context.Request.EnableBuffering();
        var body = await new StreamReader(context.Request.Body).ReadToEndAsync();
        var dto = JsonSerializer.Deserialize<ProductDto>(body);
        context.Request.Body.Position = 0;
        
        // Validate... (ModelState already would've done this)
        if (dto?.Name is null) { context.Response.StatusCode = 400; return; }
        
        await _next(context);
    }
}

// ✅ Action filter — gets arguments for free
public class ValidationFilter : IActionFilter
{
    public void OnActionExecuting(ActionExecutingContext context)
    {
        var product = context.ActionArguments["dto"] as ProductDto;
        // Already deserialized and model-validated!
    }
}
```

---

## 6. Common Filter Mistakes

### 6.1 Doing Heavy Work Inside Filters

```csharp
// ❌ Database call inside authorization filter — runs on EVERY request
public class HeavyAuthFilter : IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var dbContext = context.HttpContext.RequestServices
            .GetRequiredService<AppDbContext>();
        
        var user = dbContext.Users
            .Include(u => u.Roles)
            .Include(u => u.Permissions)  // Eager loading on EVERY request!
            .FirstOrDefault(u => u.Id == GetUserId(context));
        
        // Check permissions...
    }
}

// ✅ Use claims-based authorization or cache permission lookups
public class EfficientAuthFilter : IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var user = context.HttpContext.User;
        if (!user.HasClaim("permission", "products:write"))
        {
            context.Result = new ForbidResult();
        }
        // Claims are already in the JWT — no database call needed
    }
}
```

### 6.2 Misunderstanding Execution Timing

```csharp
// ❌ Trying to read action result in OnActionExecuting (it doesn't exist yet!)
public void OnActionExecuting(ActionExecutingContext context)
{
    // context.Result is only set if YOU set it (to short-circuit)
    // The action hasn't run yet, so there's no result to inspect
    var result = context.Result; // Always null here (unless you set it)
}

// ❌ Trying to modify action arguments in OnActionExecuted (too late!)
public void OnActionExecuted(ActionExecutedContext context)
{
    // Action already ran — modifying arguments does nothing
    // context.ActionArguments is not even available in OnActionExecuted
}
```

### 6.3 Overlapping Concerns with Middleware

```csharp
// ❌ Exception handling in BOTH middleware AND filter, returning different formats
// Middleware returns: { "error": "something went wrong" }
// Filter returns: { "status": 500, "title": "Server Error", "detail": "..." }
// Client gets inconsistent error shapes depending on where the exception occurs

// ✅ Single error format — domain exceptions in filter, everything else in middleware
// Both return ProblemDetails with consistent structure
```

### 6.4 Not Setting ExceptionHandled

```csharp
// ❌ Exception filter sets result but forgets to mark exception as handled
public void OnException(ExceptionContext context)
{
    context.Result = new ObjectResult(new ProblemDetails { Status = 500 });
    // Missing: context.ExceptionHandled = true;
    // The exception STILL propagates to middleware exception handler!
}

// ✅ Always set ExceptionHandled when you've handled it
public void OnException(ExceptionContext context)
{
    context.Result = new ObjectResult(new ProblemDetails { Status = 500 })
    {
        StatusCode = 500
    };
    context.ExceptionHandled = true; // Stops propagation
}
```

---

## 7. Real-World Filter Example — Compared with Middleware

### 7.1 Custom Validation Filter

```csharp
public class FluentValidationFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(
        ActionExecutingContext context,
        ActionExecutionDelegate next)
    {
        foreach (var (key, value) in context.ActionArguments)
        {
            if (value is null) continue;

            var validatorType = typeof(IValidator<>).MakeGenericType(value.GetType());
            
            if (context.HttpContext.RequestServices.GetService(validatorType) 
                is not IValidator validator)
                continue;

            var validationContext = new ValidationContext<object>(value);
            var result = await validator.ValidateAsync(validationContext);

            if (!result.IsValid)
            {
                foreach (var error in result.Errors)
                {
                    context.ModelState.AddModelError(
                        error.PropertyName, error.ErrorMessage);
                }
            }
        }

        if (!context.ModelState.IsValid)
        {
            context.Result = new BadRequestObjectResult(
                new ValidationProblemDetails(context.ModelState)
                {
                    Type = "https://api.example.com/errors/validation",
                    Title = "Validation Failed",
                    Status = 400,
                    Instance = context.HttpContext.Request.Path,
                    Extensions =
                    {
                        ["traceId"] = context.HttpContext.TraceIdentifier
                    }
                });
            return; // Short-circuit — action never runs
        }

        await next();
    }
}

// Registration
builder.Services.AddControllers(options =>
{
    options.Filters.Add<FluentValidationFilter>();
});
builder.Services.AddValidatorsFromAssemblyContaining<Program>();
```

**Why this is a filter, not middleware:**
- Needs `context.ActionArguments` — the deserialized action parameters
- Needs `context.ModelState` — to add validation errors in the standard way
- Only relevant for controller actions — middleware would waste cycles on health checks

### 7.2 Operation Result Exception Filter

```csharp
public class OperationResultExceptionFilter : IExceptionFilter
{
    private readonly ILogger<OperationResultExceptionFilter> _logger;

    public OperationResultExceptionFilter(ILogger<OperationResultExceptionFilter> logger)
        => _logger = logger;

    public void OnException(ExceptionContext context)
    {
        var (statusCode, title, errorCode) = context.Exception switch
        {
            EntityNotFoundException e => 
                (404, "Resource Not Found", e.EntityType),
            DuplicateEntityException e => 
                (409, "Duplicate Resource", e.ConflictingField),
            BusinessRuleException e => 
                (422, "Business Rule Violation", e.RuleCode),
            ConcurrencyException => 
                (409, "Concurrency Conflict", "CONCURRENCY"),
            _ => (0, "", "")
        };

        if (statusCode == 0) return; // Not our concern — let middleware handle it

        _logger.LogWarning(context.Exception,
            "Domain exception [{ErrorCode}]: {Message}", errorCode, context.Exception.Message);

        context.Result = new ObjectResult(new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = context.Exception.Message,
            Instance = context.HttpContext.Request.Path,
            Extensions =
            {
                ["traceId"] = context.HttpContext.TraceIdentifier,
                ["errorCode"] = errorCode,
                ["timestamp"] = DateTimeOffset.UtcNow
            }
        })
        {
            StatusCode = statusCode
        };

        context.ExceptionHandled = true;
    }
}
```

### 7.3 Comparison: What if These Were Middleware?

```csharp
// Validation as middleware (BAD — re-invents model binding)
public async Task InvokeAsync(HttpContext context)
{
    if (context.Request.Method is "POST" or "PUT" or "PATCH")
    {
        context.Request.EnableBuffering();
        var body = await new StreamReader(context.Request.Body, leaveOpen: true)
            .ReadToEndAsync();
        context.Request.Body.Position = 0;

        // Problem: we don't know which DTO type to deserialize to!
        // The routing hasn't even resolved the endpoint yet!
        // We'd need to parse the route, look up the action, find the parameter type...
        // This is literally re-implementing the MVC pipeline.
    }
    
    await _next(context);
}
```

**Conclusion:** Validation must be a filter. Middleware doesn't have enough context to know what type to validate against. By the time filters run, model binding has already deserialized the DTO and you have the typed `ActionArguments`.

### 7.4 Layered Architecture — Using Both

```csharp
// Program.cs — the clean, layered stack

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers(options =>
{
    // MVC-level filters (inside the controller pipeline)
    options.Filters.Add<FluentValidationFilter>();       // Input validation
    options.Filters.Add<OperationResultExceptionFilter>(); // Domain exceptions → ProblemDetails
    options.Filters.Add<AuditFilter>();                    // Business audit trail
});

builder.Services.AddExceptionHandler<GlobalExceptionHandler>(); // Infrastructure exceptions
builder.Services.AddProblemDetails();

var app = builder.Build();

// HTTP-level middleware (wraps everything)
app.UseExceptionHandler();          // Catches exceptions from middleware + filters
app.UseCorrelationId();             // Sets trace ID for all requests
app.UseSecurityHeaders();           // Security on all responses
app.UseRequestLogging();            // Logs all HTTP traffic
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();
```

**How exceptions flow in this architecture:**

```
Controller throws BusinessRuleException
    │
    ├── OperationResultExceptionFilter catches it
    │   └── Returns 422 ProblemDetails
    │   └── ExceptionHandled = true
    │   └── Response written cleanly ✅
    │
Controller throws NullReferenceException (unexpected)
    │
    ├── OperationResultExceptionFilter ignores it (not a domain exception)
    ├── Exception propagates out of MVC pipeline
    ├── GlobalExceptionHandler (middleware) catches it
    │   └── Returns 500 ProblemDetails
    │   └── Logs full stack trace ✅
    │
Middleware throws (e.g., DI resolution failure)
    │
    ├── No filters run (we never reached MVC pipeline)
    ├── GlobalExceptionHandler (outermost middleware) catches it
    │   └── Returns 500 ProblemDetails ✅
```

---

*This concludes the ASP.NET Core Middleware & Filters Handbook. For related deep dives, see the [Controller Handbook](../2.2-ASP-NET-Core-Controllers/) and the [REST API & GraphQL](../2.1-REST-API-and-GraphQL/) handbook.*
