# ASP.NET Core Middleware & Filters Handbook — Part 2

> **Scope:** Execution Order & Short-Circuiting → Cross-Cutting Concerns → Middleware vs MVC Pipeline  
> **Weight:** Middleware (70% of handbook)  
> **Level:** Intermediate to Senior  
> **Runtime:** .NET 8 / ASP.NET Core 8

---

## 4. Execution Order & Short-Circuiting

### 4.1 How the Response Pipeline Unwinds

When the innermost middleware (endpoint) finishes, execution **returns** through each middleware in reverse order. Every middleware that called `await next()` resumes after that line.

```csharp
app.Use(async (context, next) =>
{
    Console.WriteLine("MW1: Request");    // 1st
    await next(context);
    Console.WriteLine("MW1: Response");   // 6th
});

app.Use(async (context, next) =>
{
    Console.WriteLine("MW2: Request");    // 2nd
    await next(context);
    Console.WriteLine("MW2: Response");   // 5th
});

app.Use(async (context, next) =>
{
    Console.WriteLine("MW3: Request");    // 3rd
    await next(context);
    Console.WriteLine("MW3: Response");   // 4th
});

app.Run(async context =>
{
    Console.WriteLine("Terminal");        // ← This is the innermost point
    await context.Response.WriteAsync("Hello");
});
```

Output:
```
MW1: Request
MW2: Request
MW3: Request
Terminal
MW3: Response
MW2: Response
MW1: Response
```

**Mental model:** Think of it as a stack trace unwinding. When `next()` returns, you're on the "way out" — you can observe what happened (status code, response headers, timing), but be careful about modifying the response body (it may already be flushed).

### 4.2 Short-Circuiting Patterns

#### Pattern 1: Hard Rejection (Security)

```csharp
public class IpBlocklistMiddleware
{
    private readonly RequestDelegate _next;
    private readonly HashSet<string> _blockedIps;

    public IpBlocklistMiddleware(RequestDelegate next, IOptions<IpBlocklistOptions> options)
    {
        _next = next;
        _blockedIps = options.Value.BlockedIps;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var clientIp = context.Connection.RemoteIpAddress?.ToString();
        
        if (clientIp is not null && _blockedIps.Contains(clientIp))
        {
            context.Response.StatusCode = 403;
            await context.Response.WriteAsJsonAsync(new
            {
                Error = "Access denied",
                ClientIp = clientIp
            });
            return; // SHORT-CIRCUIT: pipeline stops dead
        }
        
        await _next(context);
    }
}
```

#### Pattern 2: Early Response (Caching)

```csharp
public class SimpleCacheMiddleware
{
    private readonly RequestDelegate _next;
    private readonly IMemoryCache _cache;

    public SimpleCacheMiddleware(RequestDelegate next, IMemoryCache cache)
    {
        _next = next;
        _cache = cache;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Method != HttpMethods.Get)
        {
            await _next(context);
            return;
        }

        var cacheKey = $"response:{context.Request.Path}{context.Request.QueryString}";
        
        if (_cache.TryGetValue(cacheKey, out CachedResponse? cached))
        {
            // Short-circuit: serve from cache
            context.Response.StatusCode = cached!.StatusCode;
            context.Response.ContentType = cached.ContentType;
            await context.Response.WriteAsync(cached.Body);
            return; // No next() — cache hit
        }

        // Cache miss: capture the response
        var originalBody = context.Response.Body;
        using var memoryStream = new MemoryStream();
        context.Response.Body = memoryStream;

        await _next(context); // Let inner middleware produce the response

        memoryStream.Seek(0, SeekOrigin.Begin);
        var body = await new StreamReader(memoryStream).ReadToEndAsync();

        if (context.Response.StatusCode == 200)
        {
            _cache.Set(cacheKey, new CachedResponse(
                context.Response.StatusCode,
                context.Response.ContentType ?? "application/json",
                body
            ), TimeSpan.FromMinutes(5));
        }

        memoryStream.Seek(0, SeekOrigin.Begin);
        await memoryStream.CopyToAsync(originalBody);
        context.Response.Body = originalBody;
    }

    private record CachedResponse(int StatusCode, string ContentType, string Body);
}
```

#### Pattern 3: Conditional Bypass (Feature Flags)

```csharp
public class MaintenanceModeMiddleware
{
    private readonly RequestDelegate _next;

    public MaintenanceModeMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, IFeatureManager featureManager)
    {
        // Allow health checks even during maintenance
        if (context.Request.Path.StartsWithSegments("/health"))
        {
            await _next(context);
            return;
        }

        if (await featureManager.IsEnabledAsync("MaintenanceMode"))
        {
            context.Response.StatusCode = 503;
            context.Response.Headers.Append("Retry-After", "3600");
            await context.Response.WriteAsJsonAsync(new
            {
                Title = "Service Unavailable",
                Detail = "The system is undergoing maintenance. Please try again later.",
                RetryAfterSeconds = 3600
            });
            return; // Short-circuit
        }

        await _next(context);
    }
}
```

### 4.3 Performance Impact of Ordering

Middleware ordering directly affects performance:

```
Request: GET /api/products
```

**Optimal order (cheap checks first):**

```csharp
app.UseIpBlocklist();        // O(1) HashSet lookup — instant rejection
app.UseRateLimiter();         // O(1) counter check — fast rejection
app.UseAuthentication();      // JWT validation (CPU cost: ~1ms)
app.UseAuthorization();       // Policy evaluation (~0.1ms)
app.MapControllers();         // Full processing (~5-50ms)
```

**Suboptimal order (expensive checks first):**

```csharp
app.UseAuthentication();      // JWT validation runs for BLOCKED IPs too
app.UseAuthorization();       // Authorization runs for RATE-LIMITED requests too
app.UseIpBlocklist();         // Rejection after wasting auth resources
app.UseRateLimiter();         // Rate limiting after wasting auth resources
app.MapControllers();
```

**Rule:** Middleware that rejects the most requests for the least cost should be outermost (earliest). Expensive middleware should be innermost (latest), so rejected requests never reach it.

---

## 5. Designing Cross-Cutting Concerns as Middleware

### 5.1 Structured Logging Middleware

```csharp
public class RequestLoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestLoggingMiddleware> _logger;

    public RequestLoggingMiddleware(RequestDelegate next, 
        ILogger<RequestLoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var requestId = context.TraceIdentifier;
        var method = context.Request.Method;
        var path = context.Request.Path;
        var query = context.Request.QueryString;
        var clientIp = context.Connection.RemoteIpAddress?.ToString();
        var userAgent = context.Request.Headers.UserAgent.ToString();

        using (_logger.BeginScope(new Dictionary<string, object>
        {
            ["RequestId"] = requestId,
            ["ClientIp"] = clientIp ?? "unknown",
            ["UserAgent"] = userAgent
        }))
        {
            _logger.LogInformation(
                "HTTP {Method} {Path}{Query} started from {ClientIp}",
                method, path, query, clientIp);

            var stopwatch = Stopwatch.StartNew();

            try
            {
                await _next(context);
            }
            finally
            {
                stopwatch.Stop();
                var statusCode = context.Response.StatusCode;
                var level = statusCode >= 500 ? LogLevel.Error :
                            statusCode >= 400 ? LogLevel.Warning :
                            LogLevel.Information;

                _logger.Log(level,
                    "HTTP {Method} {Path} completed with {StatusCode} in {Duration}ms",
                    method, path, statusCode, stopwatch.ElapsedMilliseconds);
            }
        }
    }
}
```

**Design decisions:**
- Uses `BeginScope` for structured logging — all log entries within the scope include `RequestId` and `ClientIp`
- `try/finally` ensures completion logs even on exceptions
- Log level varies by status code — errors get `LogLevel.Error`
- Captures timing with `Stopwatch`

### 5.2 Global Exception Handling Middleware

```csharp
public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;
    private readonly IHostEnvironment _env;

    public ExceptionHandlingMiddleware(
        RequestDelegate next,
        ILogger<ExceptionHandlingMiddleware> logger,
        IHostEnvironment env)
    {
        _next = next;
        _logger = logger;
        _env = env;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, 
                "Unhandled exception during {Method} {Path}: {Message}",
                context.Request.Method, context.Request.Path, ex.Message);

            await HandleExceptionAsync(context, ex);
        }
    }

    private async Task HandleExceptionAsync(HttpContext context, Exception exception)
    {
        // Don't overwrite a response that's already started
        if (context.Response.HasStarted)
        {
            _logger.LogWarning(
                "Response already started, cannot write error response for {ExceptionType}",
                exception.GetType().Name);
            return;
        }

        var (statusCode, title, type) = exception switch
        {
            NotFoundException =>         (404, "Not Found",     "not-found"),
            ValidationException =>       (422, "Validation Error", "validation-error"),
            UnauthorizedAccessException => (403, "Forbidden",    "forbidden"),
            ConflictException =>         (409, "Conflict",      "conflict"),
            TimeoutException =>          (504, "Gateway Timeout", "timeout"),
            OperationCanceledException => (499, "Client Closed Request", "cancelled"),
            _ =>                         (500, "Internal Server Error", "internal-error")
        };

        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "application/problem+json";

        var problemDetails = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Type = $"https://api.example.com/errors/{type}",
            Detail = _env.IsDevelopment() ? exception.Message : null,
            Instance = context.Request.Path,
            Extensions =
            {
                ["traceId"] = context.TraceIdentifier,
                ["timestamp"] = DateTime.UtcNow
            }
        };

        // Add stack trace only in development
        if (_env.IsDevelopment())
        {
            problemDetails.Extensions["stackTrace"] = exception.StackTrace;
        }

        await context.Response.WriteAsJsonAsync(problemDetails);
    }
}
```

**Why middleware, not a filter?** Exception filters only catch exceptions from the MVC pipeline (controller actions, model binding, filters). They don't catch exceptions from middleware, Kestrel, or DI resolution. Middleware exception handling catches **everything**.

**Critical check: `Response.HasStarted`** — If any middleware has already started writing to the response (flushed headers), you cannot change the status code or write a new body. This happens when:
- A middleware called `context.Response.WriteAsync()` before the exception
- Streaming responses were being sent
- Static file middleware started serving a file

### 5.3 Correlation ID Middleware

Correlation IDs trace a single request across distributed services.

```csharp
public class CorrelationIdMiddleware
{
    private const string CorrelationIdHeader = "X-Correlation-Id";
    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        // Check if the caller already provided a correlation ID
        if (!context.Request.Headers.TryGetValue(
            CorrelationIdHeader, out var correlationId) 
            || string.IsNullOrWhiteSpace(correlationId))
        {
            correlationId = Guid.NewGuid().ToString("N"); // Generate new
        }

        // Make it available throughout the request
        context.Items["CorrelationId"] = correlationId.ToString();
        
        // Add to response headers so the caller can trace it
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.Append(CorrelationIdHeader, correlationId.ToString());
            return Task.CompletedTask;
        });

        // Add to logging scope — all logs within this request include the ID
        using (context.RequestServices
            .GetRequiredService<ILoggerFactory>()
            .CreateLogger<CorrelationIdMiddleware>()
            .BeginScope(new Dictionary<string, object>
            {
                ["CorrelationId"] = correlationId.ToString()
            }))
        {
            await _next(context);
        }
    }
}
```

**Design decisions:**
- Accepts an existing correlation ID from upstream services (distributed tracing)
- Generates a new one if none provided
- Uses `Response.OnStarting()` instead of setting the header directly — this callback runs *just before* headers are flushed, ensuring the header is always set even if exceptions occur
- Adds to `ILogger.BeginScope()` for structured logging integration

**Integration with HttpClient (outgoing calls):**

```csharp
// In DI registration
builder.Services.AddHttpClient("downstream", client =>
{
    client.BaseAddress = new Uri("https://api.downstream.com");
})
.AddHttpMessageHandler<CorrelationIdDelegatingHandler>();

public class CorrelationIdDelegatingHandler : DelegatingHandler
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CorrelationIdDelegatingHandler(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (_httpContextAccessor.HttpContext?.Items["CorrelationId"] is string correlationId)
        {
            request.Headers.TryAddWithoutValidation("X-Correlation-Id", correlationId);
        }

        return base.SendAsync(request, cancellationToken);
    }
}
```

### 5.4 Rate Limiting Middleware (Custom)

While .NET 8 has built-in `UseRateLimiter()`, understanding a custom implementation teaches the pattern:

```csharp
public class SlidingWindowRateLimiter
{
    private readonly RequestDelegate _next;
    private readonly IDistributedCache _cache;
    private readonly RateLimitOptions _options;
    private readonly ILogger<SlidingWindowRateLimiter> _logger;

    public SlidingWindowRateLimiter(
        RequestDelegate next,
        IDistributedCache cache,
        IOptions<RateLimitOptions> options,
        ILogger<SlidingWindowRateLimiter> logger)
    {
        _next = next;
        _cache = cache;
        _options = options.Value;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var clientId = GetClientIdentifier(context);
        var key = $"rate_limit:{clientId}";
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var windowStart = now - _options.WindowSeconds;

        // Use sorted set pattern in distributed cache
        var requestCount = await GetRequestCountAsync(key, windowStart, now);

        if (requestCount >= _options.MaxRequests)
        {
            _logger.LogWarning("Rate limit exceeded for {ClientId}: {Count}/{Max}",
                clientId, requestCount, _options.MaxRequests);

            context.Response.StatusCode = 429;
            context.Response.Headers.Append("Retry-After", 
                _options.WindowSeconds.ToString());
            context.Response.Headers.Append("X-RateLimit-Limit", 
                _options.MaxRequests.ToString());
            context.Response.Headers.Append("X-RateLimit-Remaining", "0");

            await context.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = 429,
                Title = "Too Many Requests",
                Detail = $"Rate limit of {_options.MaxRequests} requests " +
                         $"per {_options.WindowSeconds} seconds exceeded.",
                Extensions = { ["retryAfterSeconds"] = _options.WindowSeconds }
            });
            return; // Short-circuit
        }

        // Record this request
        await RecordRequestAsync(key, now);

        // Add rate limit headers to successful responses
        context.Response.OnStarting(() =>
        {
            context.Response.Headers.Append("X-RateLimit-Limit", 
                _options.MaxRequests.ToString());
            context.Response.Headers.Append("X-RateLimit-Remaining",
                Math.Max(0, _options.MaxRequests - requestCount - 1).ToString());
            return Task.CompletedTask;
        });

        await _next(context);
    }

    private string GetClientIdentifier(HttpContext context)
    {
        // Prefer authenticated user, fall back to IP
        return context.User?.Identity?.IsAuthenticated == true
            ? $"user:{context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value}"
            : $"ip:{context.Connection.RemoteIpAddress}";
    }

    // Cache interaction methods abbreviated for clarity
    private Task<int> GetRequestCountAsync(string key, long windowStart, long now) 
        => Task.FromResult(0); // Implementation depends on cache provider
    private Task RecordRequestAsync(string key, long now) 
        => Task.CompletedTask;
}

public class RateLimitOptions
{
    public int MaxRequests { get; set; } = 100;
    public int WindowSeconds { get; set; } = 60;
}
```

### 5.5 Response Caching Middleware (Custom Headers)

```csharp
public class ApiCacheHeaderMiddleware
{
    private readonly RequestDelegate _next;

    public ApiCacheHeaderMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        await _next(context);

        // Only add cache headers for successful GET requests
        if (context.Request.Method == HttpMethods.Get && 
            context.Response.StatusCode == 200)
        {
            var endpoint = context.GetEndpoint();
            var cachePolicy = endpoint?.Metadata.GetMetadata<CacheControlAttribute>();

            if (cachePolicy is not null)
            {
                context.Response.Headers.CacheControl = 
                    $"public, max-age={cachePolicy.MaxAgeSeconds}";
                context.Response.Headers.Vary = "Accept, Accept-Encoding";
            }
            else
            {
                // Default: no caching for API responses
                context.Response.Headers.CacheControl = "no-store, no-cache";
                context.Response.Headers.Pragma = "no-cache";
            }
        }
    }
}

[AttributeUsage(AttributeTargets.Method)]
public class CacheControlAttribute : Attribute
{
    public int MaxAgeSeconds { get; }
    public CacheControlAttribute(int maxAgeSeconds) => MaxAgeSeconds = maxAgeSeconds;
}

// Usage on controller
[HttpGet]
[CacheControl(300)] // Cache for 5 minutes
public IActionResult GetProducts() => Ok();
```

### 5.6 Multi-Tenancy Middleware

```csharp
public class TenantMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<TenantMiddleware> _logger;

    public TenantMiddleware(RequestDelegate next, ILogger<TenantMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, ITenantStore tenantStore)
    {
        var tenantId = ResolveTenantId(context);

        if (string.IsNullOrEmpty(tenantId))
        {
            context.Response.StatusCode = 400;
            await context.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = 400,
                Title = "Missing Tenant",
                Detail = "X-Tenant-Id header or tenant subdomain is required."
            });
            return;
        }

        var tenant = await tenantStore.GetTenantAsync(tenantId);
        if (tenant is null)
        {
            context.Response.StatusCode = 404;
            await context.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = 404,
                Title = "Tenant Not Found",
                Detail = $"Tenant '{tenantId}' does not exist."
            });
            return;
        }

        // Store tenant in request context
        context.Items["TenantId"] = tenant.Id;
        context.Items["Tenant"] = tenant;

        // Enrich logging scope
        using (_logger.BeginScope(new Dictionary<string, object>
        {
            ["TenantId"] = tenant.Id,
            ["TenantName"] = tenant.Name
        }))
        {
            await _next(context);
        }
    }

    private static string? ResolveTenantId(HttpContext context)
    {
        // Strategy 1: Header
        if (context.Request.Headers.TryGetValue("X-Tenant-Id", out var headerTenant))
            return headerTenant.ToString();

        // Strategy 2: Subdomain (e.g., acme.api.example.com)
        var host = context.Request.Host.Host;
        var parts = host.Split('.');
        if (parts.Length >= 3)
            return parts[0]; // First subdomain segment

        // Strategy 3: Route prefix (e.g., /tenants/{tenantId}/...)
        if (context.Request.Path.StartsWithSegments("/tenants", out var remaining))
        {
            var segments = remaining.Value?.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments?.Length > 0)
                return segments[0];
        }

        return null;
    }
}
```

---

## 6. Middleware vs MVC Pipeline

### 6.1 Where Endpoint Routing Attaches

This is the most architecturally important distinction to understand:

```
┌─────────────────────────────────────────────────────────────────┐
│                       MIDDLEWARE PIPELINE                         │
│                                                                   │
│  ExceptionHandler → CORS → Auth → Authorization → ...            │
│                                                                   │
│  ┌─────────────────────────────────────────────────────────────┐ │
│  │              ENDPOINT ROUTING MIDDLEWARE                     │ │
│  │                                                             │ │
│  │  Matches URL to endpoint                                    │ │
│  │  ┌───────────────────────────────────────────────────────┐  │ │
│  │  │              MVC PIPELINE (for controller endpoints)   │  │ │
│  │  │                                                        │  │ │
│  │  │  Authorization Filters                                 │  │ │
│  │  │  Resource Filters                                      │  │ │
│  │  │  Model Binding                                         │  │ │
│  │  │  Action Filters                                        │  │ │
│  │  │  ┌──────────────────────────────────┐                  │  │ │
│  │  │  │   CONTROLLER ACTION               │                  │  │ │
│  │  │  └──────────────────────────────────┘                  │  │ │
│  │  │  Exception Filters                                     │  │ │
│  │  │  Result Filters                                        │  │ │
│  │  │  Result Execution                                      │  │ │
│  │  └───────────────────────────────────────────────────────┘  │ │
│  └─────────────────────────────────────────────────────────────┘ │
└─────────────────────────────────────────────────────────────────┘
```

### 6.2 Controllers Are Just Endpoints

A controller action is **not** special. It's just one type of endpoint that the routing middleware can match. Other endpoint types include:

- **Minimal APIs** (`app.MapGet("/api/products", handler)`)
- **gRPC services** (`app.MapGrpcService<MyService>()`)
- **SignalR hubs** (`app.MapHub<ChatHub>("/chat")`)
- **Health checks** (`app.MapHealthChecks("/health")`)
- **Razor pages** (`app.MapRazorPages()`)

All of them go through the **same** middleware pipeline. The middleware doesn't know or care which endpoint type will handle the request.

### 6.3 What Middleware Sees vs What Filters See

| Aspect | Middleware | Filter |
|--------|-----------|--------|
| **Scope** | ALL requests (controllers, minimal APIs, static files, health checks) | Controller actions ONLY |
| **Sees** | `HttpContext` (raw HTTP) | `ActionExecutingContext`, `ActionArguments`, `ModelState`, `IActionResult` |
| **Can access** | Request headers, body stream, connection info | Deserialized action parameters, model validation results |
| **Runs for** | Every request type | Only MVC-dispatched requests |
| **Injection** | Constructor (singleton) or `InvokeAsync` params (scoped) | Constructor (resolved per-request for filters) |
| **Return type** | Writes directly to `HttpResponse` | Returns `IActionResult` (or sets `context.Result`) |
| **Order control** | Registration order in `Program.cs` | Order property + global/controller/action scope |

### 6.4 The Decision Chain

```
Need to intercept ALL HTTP requests?
├── Yes → MIDDLEWARE
│
├── Need to intercept only controller actions?
│   ├── Yes → Need access to action arguments or ModelState?
│   │   ├── Yes → FILTER (Action or Resource filter)
│   │   └── No → Could be either, but FILTER is more targeted
│   └── No → MIDDLEWARE
│
├── Need to handle CORS, authentication, compression?
│   └── Yes → MIDDLEWARE (these are HTTP-level concerns)
│
├── Need to handle validation or authorization on specific actions?
│   └── Yes → FILTER (attribute-based targeting)
│
└── Need to modify response AFTER controller returns?
    ├── Before serialization → RESULT FILTER
    └── After serialization → MIDDLEWARE (response path)
```

### 6.5 Overlap Zone — Where Both Could Work

Some concerns can be implemented as either middleware or filters. Here's when each is preferred:

#### Exception Handling

```csharp
// Middleware: catches EVERYTHING (middleware exceptions, DI errors, routing failures)
app.UseExceptionHandler("/error");

// Filter: catches only controller-level exceptions, can return IActionResult
options.Filters.Add<DomainExceptionFilter>();

// Production recommendation: Use BOTH
// Middleware for catastrophic/infrastructure exceptions
// Filter for domain-specific business exceptions with typed responses
```

#### Logging

```csharp
// Middleware: logs all requests including static files, health checks, 404s
app.UseMiddleware<RequestLoggingMiddleware>();

// Filter: logs only controller actions with action name, arguments, result
options.Filters.Add<ActionLoggingFilter>();

// Production recommendation: Middleware for HTTP-level logging, filter for
// business-level audit logging that needs action parameters
```

#### Authorization

```csharp
// Middleware: global auth policy evaluation
app.UseAuthorization();

// Filter: per-action authorization logic
[TypeFilter(typeof(RequiresTenantAccessFilter))]
public IActionResult SensitiveAction() { }

// Production recommendation: UseAuthorization() for standard auth
// Filters for custom, per-action policies that need action context
```

---

*Continue to [Part 3](./Advanced-Middleware-Patterns.md) for advanced patterns, branching, performance, common mistakes, and a complete production example.*
