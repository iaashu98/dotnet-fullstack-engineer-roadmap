# ASP.NET Core Middleware & Filters Handbook — Part 1

> **Scope:** Request Pipeline Mental Model → Writing Middleware from Scratch → Built-in Middleware Architecture  
> **Weight:** Middleware (70% of handbook)  
> **Level:** Intermediate to Senior  
> **Runtime:** .NET 8 / ASP.NET Core 8

---

## 1. The ASP.NET Core Request Pipeline Mental Model

### 1.1 The Pipeline Is a Russian Doll, Not a Conveyor Belt

Most developers think of the middleware pipeline as a conveyor belt — request goes in one end, passes through stations, comes out the other end. **This is wrong.**

The correct mental model is a **Russian doll** (matryoshka). Each middleware **wraps** the next one. The request goes *inward* through layers, hits the innermost layer (your controller action), and the response comes *outward* through the same layers in reverse.

```
           ┌── MIDDLEWARE 1 ───────────────────────────────────────┐
           │  ↓ Request processing                                 │
           │    ┌── MIDDLEWARE 2 ─────────────────────────────────┐ │
           │    │  ↓ Request processing                           │ │
           │    │    ┌── MIDDLEWARE 3 ──────────────────────────┐  │ │
           │    │    │  ↓ Request processing                    │  │ │
           │    │    │    ┌── ROUTING ────────────────────────┐ │  │ │
           │    │    │    │    ┌── ENDPOINT (Controller) ───┐ │ │  │ │
           │    │    │    │    │  Action executes             │ │ │  │ │
           │    │    │    │    │  Returns IActionResult       │ │ │  │ │
           │    │    │    │    └──────────────────────────────┘ │ │  │ │
           │    │    │    └────────────────────────────────────┘ │  │ │
           │    │    │  ↑ Response processing                    │  │ │
           │    │    └─────────────────────────────────────────┘  │ │
           │    │  ↑ Response processing                          │ │
           │    └────────────────────────────────────────────────┘  │
           │  ↑ Response processing                                │
           └───────────────────────────────────────────────────────┘
```

**Why this matters:**
- Each middleware sees the request on the way *in* and the response on the way *out*
- A middleware can modify the response **after** all inner middleware have executed
- A middleware can **short-circuit** — never call the next middleware, preventing inward penetration
- The order you register middleware determines the nesting order

### 1.2 How the Pipeline Is Built

At application startup, `WebApplication.Build()` compiles your middleware registrations into a **single delegate chain**. This is not interpreted at runtime — it's baked into compiled delegates.

```csharp
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// Each Use/Map call adds a layer to the Russian doll
app.UseExceptionHandler("/error");   // Outermost layer
app.UseHttpsRedirection();           // Layer 2
app.UseAuthentication();             // Layer 3
app.UseAuthorization();              // Layer 4
app.MapControllers();                // Innermost layer (endpoint dispatch)

app.Run();
```

**Internally, `Build()` does this:**

1. Takes the last middleware registered and creates a terminal `RequestDelegate`
2. Wraps it with the second-to-last middleware
3. Wraps *that* with the third-to-last
4. Continues until the first middleware wraps everything
5. The result is a single `RequestDelegate` — the **application pipeline**

```csharp
// Conceptually, the pipeline compiles to:
RequestDelegate pipeline = async (HttpContext context) =>
{
    // Exception handler (outermost)
    try
    {
        // HTTPS redirect
        if (!context.Request.IsHttps) { /* redirect */ return; }
        
        // Authentication
        await AuthenticateAsync(context);
        
        // Authorization
        await AuthorizeAsync(context);
        
        // Endpoint dispatch (innermost)
        await endpoint.Invoke(context);
    }
    catch (Exception ex)
    {
        // Exception handler response path
        await HandleExceptionAsync(context, ex);
    }
};
```

### 1.3 RequestDelegate — The Fundamental Type

Every middleware fundamentally deals with one type:

```csharp
public delegate Task RequestDelegate(HttpContext context);
```

That's it. A `RequestDelegate` is a function that takes an `HttpContext` and returns a `Task`. The **entire pipeline** is a `RequestDelegate`. Each middleware is a function that receives the *next* `RequestDelegate` and decides whether to call it.

```csharp
// The simplest possible middleware — inline
app.Use(async (HttpContext context, RequestDelegate next) =>
{
    // Request path: runs before inner middleware
    Console.WriteLine("Before");
    
    await next(context);  // Call the next middleware
    
    // Response path: runs after inner middleware
    Console.WriteLine("After");
});
```

### 1.4 Short-Circuiting — The Power of Not Calling `next()`

Short-circuiting means a middleware **writes a response directly** and does not call `next()`. All inner middleware never execute.

```csharp
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/blocked"))
    {
        context.Response.StatusCode = 403;
        await context.Response.WriteAsync("Forbidden: This path is blocked.");
        return; // No next() call — pipeline stops here
    }
    
    await next(context); // All other requests proceed normally
});
```

**When short-circuiting is correct:**
- Health check endpoints (respond immediately, skip all processing)
- IP blocking / rate limiting (reject before wasting resources)
- CORS preflight responses (no need to reach the controller)
- Maintenance mode (return 503 for everything)

**When short-circuiting is dangerous:**
- Exception handler middleware that accidentally short-circuits on non-error requests
- Authentication middleware that forgets to call `next()` on valid requests
- Logging middleware that writes a response when it should only observe

### 1.5 The Forward and Backward Flow

Every middleware that calls `next()` has **two execution phases**:

```
FORWARD (Request) ──────────────────────────────►
MW1(before) → MW2(before) → MW3(before) → Controller

◄────────────────────────────────── BACKWARD (Response)
MW1(after) ← MW2(after) ← MW3(after) ← Controller
```

```csharp
app.Use(async (context, next) =>
{
    // PHASE 1: Request path (forward)
    var stopwatch = Stopwatch.StartNew();
    
    await next(context);  // ← Everything below is PHASE 2
    
    // PHASE 2: Response path (backward)
    stopwatch.Stop();
    context.Response.Headers.Append("X-Response-Time", 
        $"{stopwatch.ElapsedMilliseconds}ms");
});
```

**Critical insight:** Response headers can only be modified **before the response body starts writing**. If a previous middleware already started writing the body (via `context.Response.WriteAsync`), modifying headers throws `InvalidOperationException`. This is why response timing headers must be added carefully.

---

## 2. Writing Middleware from Scratch (Without Templates)

### 2.1 Approach 1 — Inline Middleware (Quick, Limited)

```csharp
// app.Use — participates in the chain (calls next)
app.Use(async (context, next) =>
{
    context.Response.Headers.Append("X-Custom", "inline-middleware");
    await next(context);
});

// app.Run — terminal middleware (never calls next)
app.Run(async context =>
{
    await context.Response.WriteAsync("Terminal — pipeline stops here.");
});
// WARNING: Any middleware registered after app.Run() is NEVER reached
```

### 2.2 Approach 2 — Convention-Based Middleware Class (Standard)

This is how production middleware should be written:

```csharp
public class RequestTimingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestTimingMiddleware> _logger;

    // Constructor: receives next delegate and SINGLETON-lifetime services
    public RequestTimingMiddleware(RequestDelegate next, ILogger<RequestTimingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    // InvokeAsync: called per-request
    public async Task InvokeAsync(HttpContext context)
    {
        var stopwatch = Stopwatch.StartNew();
        
        // Any scoped service must be resolved from HttpContext, NOT constructor
        // var scopedService = context.RequestServices.GetRequiredService<IScopedService>();
        
        await _next(context);
        
        stopwatch.Stop();
        
        _logger.LogInformation(
            "Request {Method} {Path} completed in {Duration}ms with {StatusCode}",
            context.Request.Method,
            context.Request.Path,
            stopwatch.ElapsedMilliseconds,
            context.Response.StatusCode);
    }
}

// Registration
app.UseMiddleware<RequestTimingMiddleware>();
```

**Convention rules:**

| Rule | Details |
|------|---------|
| Constructor | Receives `RequestDelegate next` + any **singleton** services |
| Method name | Must be `Invoke` or `InvokeAsync` (both work, prefer `InvokeAsync`) |
| Method signature | `public Task InvokeAsync(HttpContext context)` |
| Scoped services | Pass as **parameters to InvokeAsync**, not constructor |
| Return type | `Task` (always async) |
| Lifetime | **Singleton** — one instance for the entire application |

### 2.3 Approach 3 — Factory-Based Middleware via IMiddleware

When you need **scoped lifetime** for middleware itself:

```csharp
public class TenantResolutionMiddleware : IMiddleware
{
    private readonly ITenantService _tenantService; // Can be scoped!

    public TenantResolutionMiddleware(ITenantService tenantService)
    {
        _tenantService = tenantService;
    }

    public async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        var tenantId = context.Request.Headers["X-Tenant-Id"].FirstOrDefault();
        
        if (string.IsNullOrEmpty(tenantId))
        {
            context.Response.StatusCode = 400;
            await context.Response.WriteAsJsonAsync(new { error = "Tenant ID is required" });
            return;
        }

        var tenant = await _tenantService.ResolveAsync(tenantId);
        if (tenant is null)
        {
            context.Response.StatusCode = 404;
            await context.Response.WriteAsJsonAsync(new { error = "Tenant not found" });
            return;
        }

        // Set tenant in request context for downstream use
        context.Items["Tenant"] = tenant;
        
        await next(context);
    }
}

// MUST register in DI container (unlike convention-based)
builder.Services.AddScoped<TenantResolutionMiddleware>();
app.UseMiddleware<TenantResolutionMiddleware>();
```

**Convention-based vs IMiddleware:**

| Aspect | Convention-Based | IMiddleware |
|--------|-----------------|-------------|
| Lifetime | Singleton (always) | You control (Scoped, Transient, Singleton) |
| Constructor DI | Only Singleton services | Any lifetime |
| Scoped services | Via `InvokeAsync` parameters | Via constructor |
| Registration | `app.UseMiddleware<T>()` | `services.Add*<T>()` + `app.UseMiddleware<T>()` |
| Performance | Slightly faster (no DI resolution per request) | Slightly slower (resolved from DI per request) |

**Rule of thumb:** Use convention-based for 95% of middleware. Use `IMiddleware` only when you need scoped dependencies in the middleware constructor.

### 2.4 RequestDelegate — Invoke vs InvokeAsync

Both names are valid. ASP.NET Core convention checks for either `Invoke` or `InvokeAsync`:

```csharp
// Both are valid — framework discovers either
public Task Invoke(HttpContext context) { ... }
public Task InvokeAsync(HttpContext context) { ... }
```

**Convention:** Use `InvokeAsync` for clarity — it's always async (returns `Task`).

**Additional parameters beyond HttpContext:**

Convention-based middleware can accept additional parameters on `InvokeAsync` — they are resolved from DI **per request** (scoped resolution):

```csharp
public class AuditMiddleware
{
    private readonly RequestDelegate _next;

    public AuditMiddleware(RequestDelegate next) => _next = next;

    // IAuditService is resolved per-request from DI as scoped
    public async Task InvokeAsync(HttpContext context, IAuditService auditService)
    {
        await _next(context);
        await auditService.LogRequestAsync(context);
    }
}
```

### 2.5 Extension Method Convention

Production middleware should expose a clean extension method:

```csharp
public static class RequestTimingMiddlewareExtensions
{
    public static IApplicationBuilder UseRequestTiming(this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<RequestTimingMiddleware>();
    }
    
    // With options
    public static IApplicationBuilder UseRequestTiming(
        this IApplicationBuilder builder, 
        Action<RequestTimingOptions> configure)
    {
        var options = new RequestTimingOptions();
        configure(options);
        return builder.UseMiddleware<RequestTimingMiddleware>(Options.Create(options));
    }
}

public class RequestTimingOptions
{
    public bool IncludeResponseSize { get; set; } = false;
    public int SlowRequestThresholdMs { get; set; } = 500;
    public HashSet<string> ExcludedPaths { get; set; } = new() { "/health", "/metrics" };
}

// Clean registration
app.UseRequestTiming();
app.UseRequestTiming(options =>
{
    options.SlowRequestThresholdMs = 1000;
    options.IncludeResponseSize = true;
});
```

### 2.6 Order Sensitivity — Why Registration Order Is Your Architecture

```csharp
// ✅ CORRECT ORDER — each middleware wraps the ones below it
var app = builder.Build();

app.UseExceptionHandler("/error");     // 1. Outermost — catches EVERYTHING
app.UseHsts();                          // 2. Security headers
app.UseHttpsRedirection();             // 3. Redirect HTTP → HTTPS
app.UseCors();                          // 4. CORS preflight handling
app.UseAuthentication();                // 5. WHO are you?
app.UseAuthorization();                 // 6. CAN you do this?
app.UseRateLimiter();                   // 7. Rate limiting (needs auth identity)
app.UseResponseCaching();               // 8. Cache responses
app.UseResponseCompression();           // 9. Compress responses
app.MapControllers();                   // 10. Endpoint dispatch
```

**Why this order:**

| Position | Middleware | Reasoning |
|----------|-----------|-----------|
| 1 | Exception Handler | Must be outermost to catch exceptions from ALL middleware |
| 2-3 | HSTS + HTTPS | Security before any processing |
| 4 | CORS | Must handle preflight OPTIONS requests before auth rejects them |
| 5 | Authentication | Must run before authorization (auth*n* before auth*z*) |
| 6 | Authorization | Needs authentication result; must run before endpoint |
| 7 | Rate Limiter | After auth so rate limits can be per-user |
| 8-9 | Caching + Compression | Response optimization, close to endpoint |
| 10 | Endpoints | Innermost — actual request handling |

**What happens if you swap Authentication and Authorization?**

Authorization middleware checks `[Authorize]` attributes. If authentication hasn't run yet, `context.User` is empty (anonymous). The authorization check either fails (401 for everything) or succeeds incorrectly (misconfigured `AllowAnonymous` inference).

---

## 3. Built-in Middleware Explained Architecturally

### 3.1 UseRouting() — The Matchmaker

```csharp
app.UseRouting(); // Implicit in .NET 6+ but understanding it is critical
```

**What it does:**
- Examines the incoming URL and HTTP method
- Walks the compiled endpoint routing table (DFA-based matcher)
- Selects the best matching endpoint
- Stores the match in `context.SetEndpoint(endpoint)` via `IEndpointFeature`
- **Does NOT execute the endpoint**

**What it does NOT do:**
- Does not execute controllers
- Does not invoke filters
- Does not perform model binding

**Why it exists as a separate step:** To allow middleware between routing and execution to inspect which endpoint matched. This is how `UseAuthorization()` can check `[Authorize]` metadata on the matched endpoint *before* it executes.

```csharp
// Middleware between routing and endpoint execution can inspect the match
app.UseRouting();

app.Use(async (context, next) =>
{
    var endpoint = context.GetEndpoint();
    if (endpoint is not null)
    {
        Console.WriteLine($"Matched endpoint: {endpoint.DisplayName}");
        
        // Access metadata
        var authMetadata = endpoint.Metadata.GetMetadata<AuthorizeAttribute>();
        if (authMetadata is not null)
            Console.WriteLine("This endpoint requires authorization");
    }
    
    await next(context);
});

app.UseAuthorization();
app.MapControllers();
```

### 3.2 MapControllers() / UseEndpoints() — The Dispatcher

```csharp
app.MapControllers(); // Shorthand for UseEndpoints + MapControllers
```

**What it does:**
- Registers controller actions as endpoints in the routing table (at startup)
- At runtime, executes the matched endpoint (the controller action)
- Invokes the MVC pipeline: filters → model binding → validation → action → result execution

**The terminal nature:** `MapControllers()` is the **innermost layer**. When the matched endpoint executes, the request has reached the bottom of the Russian doll. The response then unwinds outward.

### 3.3 UseAuthentication() — Identity Resolution

```csharp
app.UseAuthentication();
```

**What it does:**
1. Iterates through registered authentication schemes (JWT, Cookies, OAuth)
2. For each scheme, calls `IAuthenticationHandler.AuthenticateAsync()`
3. If a scheme succeeds, sets `context.User` to the authenticated `ClaimsPrincipal`
4. **Always calls `next()`** — authentication middleware does NOT reject requests

**Critical insight:** Authentication middleware does not reject unauthenticated requests. It only **populates identity**. It's the `UseAuthorization()` middleware (or `[Authorize]` attributes) that rejects requests based on the populated identity.

```csharp
// Authentication flow internally:
public async Task InvokeAsync(HttpContext context)
{
    var result = await context.AuthenticateAsync(defaultScheme);
    
    if (result.Succeeded)
    {
        context.User = result.Principal;   // Set claims principal
    }
    // Note: does NOT short-circuit on failure — always calls next
    
    await _next(context);
}
```

### 3.4 UseAuthorization() — Access Control

```csharp
app.UseAuthorization();
```

**What it does:**
1. Checks if `UseRouting()` has set an endpoint on the context
2. Reads `[Authorize]`, `[AllowAnonymous]`, and policy metadata from the endpoint
3. Evaluates authorization policies against `context.User`
4. If authorization fails → short-circuits with `401 Unauthorized` or `403 Forbidden`
5. If no authorization metadata → passes through (public endpoint)

**Why it must come after UseRouting():** Authorization needs endpoint metadata (`[Authorize]` attributes) to make decisions. Without routing, there's no endpoint metadata to inspect.

**Why it must come after UseAuthentication():** Authorization evaluates `context.User`, which is populated by authentication. Without authentication, `context.User` is always anonymous.

### 3.5 UseExceptionHandler() — The Safety Net

```csharp
app.UseExceptionHandler("/error");
// or
app.UseExceptionHandler(app => app.Run(async ctx => { ... }));
```

**What it does:**
1. Wraps everything in a `try-catch`
2. If any inner middleware throws, catches the exception
3. Stores the exception in `IExceptionHandlerFeature`
4. Re-executes the pipeline at the specified path (or inline handler)
5. Clears the response if writing hasn't started

**Must be first (outermost):** If any middleware sits *outside* the exception handler, exceptions from those middleware will go unhandled, resulting in Kestrel returning a bare 500 with no body.

```csharp
// ❌ WRONG: ExceptionHandler can't catch exceptions from CORS
app.UseCors();
app.UseExceptionHandler("/error");

// ✅ CORRECT: ExceptionHandler wraps everything
app.UseExceptionHandler("/error");
app.UseCors();
```

**Production insight:** In .NET 8, prefer `IExceptionHandler` interface over the `/error` re-execute pattern. It's more testable and doesn't require re-executing the entire pipeline:

```csharp
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();
app.UseExceptionHandler();
```

### 3.6 UseStaticFiles() — Bypassing the MVC Pipeline

```csharp
app.UseStaticFiles(); // Serves from wwwroot by default
```

**What it does:**
1. Checks if the request path matches a file in the static file directory
2. If yes → **short-circuits** entirely: serves the file, pipeline stops
3. If no → calls `next()`, request continues to routing/controllers

**Why it's placed before routing:** Static files (CSS, JS, images) don't need authentication, authorization, or routing. Serving them as early as possible avoids unnecessary processing.

```csharp
// For APIs: usually not needed. But if you serve Swagger UI:
app.UseStaticFiles(); // Before routing — serves swagger-ui static assets
app.UseRouting();
app.UseAuthorization();
app.MapControllers();
```

### 3.7 UseResponseCompression() — Wire-Level Optimization

```csharp
app.UseResponseCompression(); // Must be before any middleware that writes responses
```

**Placement reasoning:** Compression wraps the response stream. It must be in place *before* any downstream middleware starts writing to the response. If placed after `UseStaticFiles()`, static files won't be compressed.

### 3.8 The Complete Ordering Cheat Sheet

```csharp
var app = builder.Build();

// ── TIER 1: Error handling & Security (outermost) ──
app.UseExceptionHandler("/error");       // Catch all exceptions
app.UseHsts();                            // HTTP Strict Transport Security
app.UseHttpsRedirection();               // Force HTTPS

// ── TIER 2: Static & pre-processing ──
app.UseStaticFiles();                     // Short-circuit for static assets
app.UseResponseCompression();            // Wrap response stream

// ── TIER 3: Routing ──
app.UseRouting();                         // Resolve endpoint (implicit in .NET 6+)
app.UseCors();                            // Handle preflight (needs endpoint metadata)

// ── TIER 4: Security (endpoint-aware) ──
app.UseAuthentication();                  // Populate User identity
app.UseAuthorization();                   // Check [Authorize] on matched endpoint

// ── TIER 5: Custom middleware ──
app.UseRateLimiter();                     // Per-user rate limits (needs auth)
app.UseOutputCache();                     // Response caching
app.UseRequestLocalization();             // Content language

// ── TIER 6: Endpoint execution ──
app.MapControllers();                     // Dispatch to controller actions
```

---

*Continue to [Part 2](./Middleware-Execution-and-Cross-Cutting.md) for execution order deep dive, short-circuiting patterns, cross-cutting concern implementations, and Middleware vs MVC Pipeline.*
