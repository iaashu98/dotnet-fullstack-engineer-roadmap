# ASP.NET Core Middleware & Filters Handbook — Part 3

> **Scope:** Advanced Middleware Patterns → Performance & System Design → Common Mistakes → Production Example  
> **Weight:** Middleware (70% of handbook)  
> **Level:** Intermediate to Senior  
> **Runtime:** .NET 8 / ASP.NET Core 8

---

## 7. Advanced Middleware Patterns

### 7.1 Branching — Map, MapWhen, UseWhen

Branching creates **separate middleware pipelines** for different request paths:

#### Map — Branch by path prefix

```csharp
app.Map("/api", apiApp =>
{
    // This pipeline only runs for /api/* requests
    apiApp.UseAuthentication();
    apiApp.UseAuthorization();
    apiApp.UseMiddleware<RateLimiterMiddleware>();
    apiApp.UseMiddleware<ApiLoggingMiddleware>();
    // endpoint registration in branch
});

app.Map("/health", healthApp =>
{
    // This pipeline runs for /health — no auth, no rate limiting
    healthApp.Run(async context =>
    {
        context.Response.StatusCode = 200;
        await context.Response.WriteAsJsonAsync(new { status = "healthy" });
    });
});

// Requests not matching /api or /health fall through to the main pipeline
app.MapControllers();
```

**How it works internally:** `Map` strips the matched prefix from `HttpContext.Request.Path` and moves it to `HttpContext.Request.PathBase`. The branched pipeline sees the remaining path.

```
Request: GET /api/products
  ├── Map("/api") matches → Path becomes /products, PathBase becomes /api
  │   └── Inner pipeline processes /products
  └── If no match → continues main pipeline
```

#### MapWhen — Branch by predicate

```csharp
// Branch for WebSocket requests
app.MapWhen(
    context => context.WebSockets.IsWebSocketRequest,
    wsApp =>
    {
        wsApp.UseMiddleware<WebSocketMiddleware>();
    }
);

// Branch for mobile clients
app.MapWhen(
    context => context.Request.Headers.UserAgent.ToString().Contains("Mobile"),
    mobileApp =>
    {
        mobileApp.UseMiddleware<MobileOptimizationMiddleware>();
    }
);
```

**Critical difference:** `Map` and `MapWhen` create a **terminal branch**. If the branch runs, the main pipeline does NOT continue. The request is handled entirely within the branch.

#### UseWhen — Conditional middleware (non-terminal)

```csharp
// Add extra logging for admin routes — but DON'T create a separate branch
app.UseWhen(
    context => context.Request.Path.StartsWithSegments("/admin"),
    adminApp =>
    {
        adminApp.UseMiddleware<AdminAuditMiddleware>();
    }
);
// ↑ Unlike MapWhen, the main pipeline CONTINUES after UseWhen's middleware
```

**UseWhen vs MapWhen:**

| Behavior | `MapWhen` | `UseWhen` |
|----------|-----------|-----------|
| Creates separate pipeline? | Yes (terminal) | No (rejoins main) |
| Main pipeline continues? | No | Yes |
| Use case | Completely different handling | Add extra processing conditionally |

### 7.2 Conditional Pipelines

Build sophisticated pipelines based on environment or configuration:

```csharp
var app = builder.Build();

app.UseExceptionHandler("/error");

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
    app.UseDeveloperExceptionPage(); // Detailed errors in dev
}
else
{
    app.UseHsts();
    app.UseResponseCompression(); // Compression only in production
}

// Feature-flag driven middleware
if (builder.Configuration.GetValue<bool>("Features:EnableRateLimit"))
{
    app.UseRateLimiter();
}

// Environment-specific middleware
app.UseWhen(
    context => !app.Environment.IsDevelopment(),
    prodApp =>
    {
        prodApp.UseMiddleware<SecurityHeadersMiddleware>();
    }
);

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
```

### 7.3 Custom Extension Methods — The Professional Pattern

Never expose `UseMiddleware<T>()` directly. Always wrap in an extension:

```csharp
// Middleware with options pattern
public static class SecurityHeadersExtensions
{
    public static IApplicationBuilder UseSecurityHeaders(
        this IApplicationBuilder builder)
    {
        return builder.UseMiddleware<SecurityHeadersMiddleware>();
    }

    public static IApplicationBuilder UseSecurityHeaders(
        this IApplicationBuilder builder,
        Action<SecurityHeadersOptions> configure)
    {
        var options = new SecurityHeadersOptions();
        configure(options);
        
        // Validate options eagerly
        if (options.MaxAge < 0)
            throw new ArgumentException("MaxAge must be non-negative");
        
        return builder.UseMiddleware<SecurityHeadersMiddleware>(
            Options.Create(options));
    }

    // Service registration (if middleware has DI needs)
    public static IServiceCollection AddSecurityHeaders(
        this IServiceCollection services,
        Action<SecurityHeadersOptions>? configure = null)
    {
        if (configure is not null)
            services.Configure(configure);
        else
            services.Configure<SecurityHeadersOptions>(_ => { });
        
        return services;
    }
}

public class SecurityHeadersOptions
{
    public int MaxAge { get; set; } = 31536000; // 1 year
    public bool IncludeSubDomains { get; set; } = true;
    public string ContentSecurityPolicy { get; set; } = "default-src 'self'";
    public bool EnableFrameGuard { get; set; } = true;
}

public class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;
    private readonly SecurityHeadersOptions _options;

    public SecurityHeadersMiddleware(RequestDelegate next, 
        IOptions<SecurityHeadersOptions> options)
    {
        _next = next;
        _options = options.Value;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            
            headers["X-Content-Type-Options"] = "nosniff";
            headers["X-XSS-Protection"] = "1; mode=block";
            headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
            headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            
            if (_options.EnableFrameGuard)
                headers["X-Frame-Options"] = "DENY";
            
            var hsts = $"max-age={_options.MaxAge}";
            if (_options.IncludeSubDomains)
                hsts += "; includeSubDomains";
            headers["Strict-Transport-Security"] = hsts;
            
            headers["Content-Security-Policy"] = _options.ContentSecurityPolicy;

            return Task.CompletedTask;
        });

        await _next(context);
    }
}

// Clean usage in Program.cs
builder.Services.AddSecurityHeaders(options =>
{
    options.MaxAge = 86400;
    options.ContentSecurityPolicy = "default-src 'self'; script-src 'self'";
});

app.UseSecurityHeaders();
```

### 7.4 Injecting Scoped Services — The Correct Way

Convention-based middleware is **singleton**. If you inject a scoped service in the constructor, you get the captive dependency problem.

```csharp
// ❌ WRONG: Constructor injection of scoped service in singleton middleware
public class BadMiddleware
{
    private readonly RequestDelegate _next;
    private readonly AppDbContext _dbContext; // SCOPED → CAPTURED BY SINGLETON!

    public BadMiddleware(RequestDelegate next, AppDbContext dbContext)
    {
        _next = next;
        _dbContext = dbContext; // This instance lives forever, DbContext is disposed
    }
}

// ✅ CORRECT: Resolve scoped services per-request via InvokeAsync parameters
public class GoodMiddleware
{
    private readonly RequestDelegate _next;

    public GoodMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, AppDbContext dbContext)
    {
        // dbContext is resolved from the request's DI scope
        // Automatically disposed at end of request
        var settings = await dbContext.Settings.FirstOrDefaultAsync();
        await _next(context);
    }
}

// ✅ ALSO CORRECT: Resolve from HttpContext.RequestServices
public class AlsoGoodMiddleware
{
    private readonly RequestDelegate _next;

    public AlsoGoodMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var dbContext = context.RequestServices.GetRequiredService<AppDbContext>();
        var settings = await dbContext.Settings.FirstOrDefaultAsync();
        await _next(context);
    }
}
```

### 7.5 Avoiding Memory Leaks in Middleware

**Leak 1: Capturing HttpContext in a closure that outlives the request**

```csharp
// ❌ DANGEROUS: Timer holds reference to HttpContext
public async Task InvokeAsync(HttpContext context)
{
    _ = Task.Run(async () =>
    {
        await Task.Delay(5000);
        // context may be disposed/recycled by now!
        await context.Response.WriteAsync("Delayed response"); // CRASH
    });
    
    await _next(context);
}
```

**Leak 2: Accumulating data in middleware singleton fields**

```csharp
// ❌ LEAK: List grows forever — singleton middleware, list never cleared
public class LeakyMiddleware
{
    private readonly List<RequestLog> _logs = new(); // Grows forever!
    private readonly RequestDelegate _next;

    public LeakyMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        _logs.Add(new RequestLog(context.Request.Path, DateTime.UtcNow));
        await _next(context);
    }
}
```

**Fix:** Use `IMemoryCache` with expiration, or `Channel<T>` for producer-consumer patterns.

**Leak 3: Not disposing streams when capturing the response body**

```csharp
// ❌ LEAK: MemoryStream not disposed on exception path
public async Task InvokeAsync(HttpContext context)
{
    var originalBody = context.Response.Body;
    var memoryStream = new MemoryStream(); // Not in 'using' or try/finally
    context.Response.Body = memoryStream;

    await _next(context); // If this throws, memoryStream leaks

    memoryStream.Seek(0, SeekOrigin.Begin);
    await memoryStream.CopyToAsync(originalBody);
    context.Response.Body = originalBody;
    // memoryStream still not disposed!
}

// ✅ FIXED:
public async Task InvokeAsync(HttpContext context)
{
    var originalBody = context.Response.Body;
    using var memoryStream = new MemoryStream();
    context.Response.Body = memoryStream;

    try
    {
        await _next(context);
    }
    finally
    {
        memoryStream.Seek(0, SeekOrigin.Begin);
        await memoryStream.CopyToAsync(originalBody);
        context.Response.Body = originalBody;
    }
}
```

### 7.6 Async Best Practices in Middleware

```csharp
// ❌ Blocking async — starves thread pool
public Task InvokeAsync(HttpContext context)
{
    var data = _httpClient.GetAsync("https://api.example.com").Result; // BLOCKS!
    return _next(context);
}

// ❌ async void — exceptions lost, crashes process
public async void InvokeAsync(HttpContext context)
{
    await _next(context); // Exception goes unobserved
}

// ❌ Unnecessary Task.Run — wastes thread pool
public async Task InvokeAsync(HttpContext context)
{
    await Task.Run(() => DoSyncWork()); // Context switches for no benefit
    await _next(context);
}

// ✅ Proper async
public async Task InvokeAsync(HttpContext context)
{
    var data = await _httpClient.GetAsync("https://api.example.com");
    await _next(context);
}

// ✅ Sync work — just do it synchronously, no async overhead
public async Task InvokeAsync(HttpContext context)
{
    var header = context.Request.Headers["X-Custom"].ToString(); // No async needed
    context.Items["CustomValue"] = header;
    await _next(context);
}
```

---

## 8. Performance & System Design Implications

### 8.1 Allocation Costs

Every middleware invocation allocates:
- The `Task` returned by `InvokeAsync` (if not completed synchronously)
- Any closures captured in `Use()` lambdas
- String concatenations for logging

**Minimizing allocations:**

```csharp
// ❌ String interpolation allocates new strings
_logger.LogInformation($"Request started: {context.Request.Method} {context.Request.Path}");

// ✅ Structured logging with templates — no allocation if log level is off
_logger.LogInformation("Request started: {Method} {Path}", 
    context.Request.Method, context.Request.Path);

// ❌ Allocating arrays/lists per request
var headers = context.Request.Headers.Select(h => h.Key).ToList();

// ✅ Use Span<T> or avoid allocation
if (context.Request.Headers.TryGetValue("X-Api-Key", out var apiKey))
{
    // No allocation — apiKey is StringValues (struct)
}
```

### 8.2 Async Pipeline Overhead

Each `await` in the pipeline introduces a potential state machine transition. For a typical pipeline with 8 middleware components:

```
16 async state machine transitions (8 forward + 8 backward)
```

This overhead is **negligible** for I/O-bound APIs (database calls take 1-10ms vs ~0.001ms for state machine). But for ultra-low-latency APIs, consider:

```csharp
// High-performance: skip async if the operation completes synchronously
public Task InvokeAsync(HttpContext context)
{
    if (ShouldShortCircuit(context))
    {
        context.Response.StatusCode = 403;
        return context.Response.WriteAsync("Blocked"); // Returns Task directly
    }

    return _next(context); // Returns Task directly, no await/async overhead
}
```

### 8.3 Blocking Calls Inside Middleware

**This is production suicide:**

```csharp
// ❌ Blocking call in middleware — under load, ALL thread pool threads park
public Task InvokeAsync(HttpContext context)
{
    var result = _httpClient.GetAsync("https://slow-api.com").Result;
    // Thread pool thread is BLOCKED for the duration of this call
    // 100 concurrent requests = 100 blocked threads = thread pool starvation
    return _next(context);
}
```

**Thread pool starvation cascade:**
1. Thread pool runs out of available threads
2. New requests queue up waiting for threads
3. Timeouts start firing
4. Health checks fail (they queue too)
5. Load balancer marks the server as unhealthy
6. Traffic shifts to remaining servers → they overload too
7. Full system outage

**Always use `await`** for any I/O operation in middleware.

### 8.4 Large Payload Handling

```csharp
// ❌ Reading entire request body into memory
public async Task InvokeAsync(HttpContext context)
{
    using var reader = new StreamReader(context.Request.Body);
    var body = await reader.ReadToEndAsync(); // 100MB file = 100MB string in memory!
    
    // Process body...
    
    // Problem: body stream is consumed — downstream middleware can't read it
    await _next(context);
}

// ✅ Enable request buffering for middleware that needs to read the body
public async Task InvokeAsync(HttpContext context)
{
    // Enable buffering — allows multiple reads AND uses temp file for large bodies
    context.Request.EnableBuffering(
        bufferThreshold: 1024 * 64,           // 64KB in memory
        bufferLimit: 1024 * 1024 * 50);       // 50MB max total

    // Read what you need
    using var reader = new StreamReader(context.Request.Body, leaveOpen: true);
    var body = await reader.ReadToEndAsync();
    
    // Reset position so downstream middleware can also read
    context.Request.Body.Position = 0;
    
    await _next(context);
}
```

**`EnableBuffering` internals:** For small bodies (under `bufferThreshold`), the body is buffered in a `MemoryStream`. For larger bodies, it writes to a temporary file on disk, avoiding memory pressure. The stream supports `Seek`, allowing multiple reads.

### 8.5 Streaming Responses

```csharp
// Middleware that needs to observe the COMPLETE response (problematic for streaming)
public async Task InvokeAsync(HttpContext context)
{
    var originalBody = context.Response.Body;
    using var buffer = new MemoryStream();
    context.Response.Body = buffer;

    await _next(context);

    // Problem: if the controller streams a 500MB file, this buffer holds 500MB!
    buffer.Seek(0, SeekOrigin.Begin);
    
    // Observe response
    var responseSize = buffer.Length;
    _logger.LogInformation("Response size: {Size} bytes", responseSize);

    await buffer.CopyToAsync(originalBody);
    context.Response.Body = originalBody;
}

// ✅ Better: use response headers without buffering the body
public async Task InvokeAsync(HttpContext context)
{
    context.Response.OnStarting(() =>
    {
        // Headers are available BEFORE body starts writing
        // No buffering needed
        if (context.Response.ContentLength.HasValue)
        {
            _logger.LogInformation("Response size: {Size}", 
                context.Response.ContentLength);
        }
        return Task.CompletedTask;
    });

    await _next(context);
}
```

---

## 9. Common Middleware Mistakes

### 9.1 Wrong Ordering

```csharp
// ❌ Authorization before Authentication — context.User is never populated
app.UseAuthorization();
app.UseAuthentication();

// ❌ Exception handler inside the pipeline — can't catch outer exceptions
app.UseAuthentication();
app.UseExceptionHandler("/error"); // Auth exceptions escape!

// ❌ CORS after routing — preflight OPTIONS rejected before CORS runs
app.UseRouting();
app.UseAuthorization();
app.UseCors(); // Too late — OPTIONS requests get 401

// ✅ Correct
app.UseExceptionHandler("/error");
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
```

### 9.2 Multiple Reads of Request Body

```csharp
// ❌ Middleware A reads the body, Middleware B gets an empty stream
public class MiddlewareA
{
    public async Task InvokeAsync(HttpContext context)
    {
        using var reader = new StreamReader(context.Request.Body);
        var body = await reader.ReadToEndAsync(); // Consumes the stream
        await _next(context);
    }
}

public class MiddlewareB
{
    public async Task InvokeAsync(HttpContext context)
    {
        using var reader = new StreamReader(context.Request.Body);
        var body = await reader.ReadToEndAsync(); // EMPTY — already consumed!
        await _next(context);
    }
}

// ✅ Enable buffering in the FIRST middleware that reads
public class MiddlewareA
{
    public async Task InvokeAsync(HttpContext context)
    {
        context.Request.EnableBuffering(); // Must be called before first read
        
        using var reader = new StreamReader(context.Request.Body, leaveOpen: true);
        var body = await reader.ReadToEndAsync();
        context.Request.Body.Position = 0; // Reset for next reader
        
        await _next(context);
    }
}
```

### 9.3 Not Calling next()

```csharp
// ❌ Forgot to call next — ALL requests return empty 200
public async Task InvokeAsync(HttpContext context)
{
    _logger.LogInformation("Request received");
    // Where's next(context)? Pipeline dies here!
}

// ✅ Always call next unless intentionally short-circuiting
public async Task InvokeAsync(HttpContext context)
{
    _logger.LogInformation("Request received");
    await _next(context); // Don't forget this!
}
```

### 9.4 Blocking the Thread

```csharp
// ❌ Thread.Sleep in middleware — parks the thread pool thread
public async Task InvokeAsync(HttpContext context)
{
    Thread.Sleep(1000); // NEVER do this
    await _next(context);
}

// ✅ Use Task.Delay for async waiting (though you rarely should delay in middleware)
public async Task InvokeAsync(HttpContext context)
{
    await Task.Delay(1000); // At least doesn't block the thread
    await _next(context);
}
```

### 9.5 Swallowing Exceptions

```csharp
// ❌ Catching and swallowing — downstream has no idea something failed
public async Task InvokeAsync(HttpContext context)
{
    try
    {
        await _next(context);
    }
    catch (Exception)
    {
        // Silently swallowed — no logging, no response, no trace
    }
}

// ✅ Catch, log, respond, or rethrow
public async Task InvokeAsync(HttpContext context)
{
    try
    {
        await _next(context);
    }
    catch (Exception ex)
    {
        _logger.LogError(ex, "Unhandled exception");
        
        if (!context.Response.HasStarted)
        {
            context.Response.StatusCode = 500;
            await context.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = 500,
                Title = "Internal Server Error"
            });
        }
        // Note: we DON'T rethrow because we HANDLED it with a response
        // If we rethrew, the exception would propagate to outer middleware
    }
}
```

### 9.6 Misusing Scoped Services

```csharp
// ❌ Resolving scoped service from root provider
public class BadMiddleware
{
    private readonly IServiceProvider _rootProvider;
    
    public BadMiddleware(RequestDelegate next, IServiceProvider provider)
    {
        _rootProvider = provider; // This is the ROOT provider, not the request scope!
    }

    public async Task InvokeAsync(HttpContext context)
    {
        // ❌ This either throws (ValidateScopes=true) or creates a leaked instance
        var dbContext = _rootProvider.GetRequiredService<AppDbContext>();
        await _next(context);
    }
}

// ✅ Use HttpContext.RequestServices for scoped services
public class GoodMiddleware
{
    private readonly RequestDelegate _next;
    
    public GoodMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var dbContext = context.RequestServices.GetRequiredService<AppDbContext>(); // ✅
        await _next(context);
    }
}
```

### 9.7 Modifying Response After Headers Sent

```csharp
// ❌ Setting status code after body started writing
public async Task InvokeAsync(HttpContext context)
{
    await _next(context); // Controller wrote the response body
    
    // CRASH: InvalidOperationException — headers already sent
    context.Response.StatusCode = 200; 
    context.Response.Headers.Append("X-Custom", "value");
}

// ✅ Use OnStarting callback (runs BEFORE headers are sent)
public async Task InvokeAsync(HttpContext context)
{
    context.Response.OnStarting(() =>
    {
        context.Response.Headers.Append("X-Custom", "value");
        return Task.CompletedTask;
    });
    
    await _next(context);
}

// ✅ Or check HasStarted before modifying
public async Task InvokeAsync(HttpContext context)
{
    await _next(context);
    
    if (!context.Response.HasStarted)
    {
        context.Response.Headers.Append("X-Custom", "value");
    }
}
```

---

## 10. Real Production Example — Complete Middleware Stack

### 10.1 The Middleware Components

#### CorrelationIdMiddleware

```csharp
public class CorrelationIdMiddleware
{
    private const string Header = "X-Correlation-Id";
    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = context.Request.Headers[Header].FirstOrDefault()
            ?? Activity.Current?.Id
            ?? Guid.NewGuid().ToString("N");

        context.Items["CorrelationId"] = correlationId;
        context.TraceIdentifier = correlationId;

        context.Response.OnStarting(() =>
        {
            context.Response.Headers.Append(Header, correlationId);
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await _next(context);
        }
    }
}
```

#### RequestLoggingMiddleware

```csharp
public class RequestLoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestLoggingMiddleware> _logger;
    private static readonly HashSet<string> ExcludedPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        "/health", "/health/ready", "/health/live", "/metrics"
    };

    public RequestLoggingMiddleware(RequestDelegate next, 
        ILogger<RequestLoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (ExcludedPaths.Contains(context.Request.Path))
        {
            await _next(context);
            return;
        }

        var stopwatch = Stopwatch.StartNew();

        try
        {
            await _next(context);
        }
        finally
        {
            stopwatch.Stop();
            var level = context.Response.StatusCode >= 500 ? LogLevel.Error 
                      : context.Response.StatusCode >= 400 ? LogLevel.Warning 
                      : LogLevel.Information;

            _logger.Log(level,
                "HTTP {Method} {Path}{Query} → {StatusCode} in {Duration}ms " +
                "[ContentLength: {ContentLength}]",
                context.Request.Method,
                context.Request.Path,
                context.Request.QueryString,
                context.Response.StatusCode,
                stopwatch.ElapsedMilliseconds,
                context.Response.ContentLength ?? -1);
        }
    }
}
```

#### GlobalExceptionMiddleware

```csharp
public class GlobalExceptionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<GlobalExceptionMiddleware> _logger;
    private readonly IHostEnvironment _env;

    public GlobalExceptionMiddleware(
        RequestDelegate next,
        ILogger<GlobalExceptionMiddleware> logger,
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
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // Client disconnected — not an error
            _logger.LogInformation(
                "Request cancelled by client: {Method} {Path}",
                context.Request.Method, context.Request.Path);
            context.Response.StatusCode = 499;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Unhandled exception processing {Method} {Path}: {ExceptionType} - {Message}",
                context.Request.Method, context.Request.Path,
                ex.GetType().Name, ex.Message);

            if (context.Response.HasStarted)
            {
                _logger.LogWarning("Response already started, rethrowing");
                throw; // Let Kestrel handle it
            }

            await WriteErrorResponse(context, ex);
        }
    }

    private async Task WriteErrorResponse(HttpContext context, Exception exception)
    {
        var (status, title, type) = exception switch
        {
            NotFoundException =>          (404, "Not Found", "not-found"),
            ValidationException =>        (422, "Validation Error", "validation"),
            ConflictException =>          (409, "Conflict", "conflict"),
            ForbiddenException =>         (403, "Forbidden", "forbidden"),
            RateLimitExceededException => (429, "Too Many Requests", "rate-limit"),
            _ =>                          (500, "Internal Server Error", "server-error")
        };

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Type = $"https://api.example.com/errors/{type}",
            Instance = context.Request.Path,
            Extensions =
            {
                ["traceId"] = context.TraceIdentifier,
                ["timestamp"] = DateTimeOffset.UtcNow
            }
        };

        if (_env.IsDevelopment())
        {
            problem.Detail = exception.Message;
            problem.Extensions["exception"] = new
            {
                type = exception.GetType().FullName,
                message = exception.Message,
                stackTrace = exception.StackTrace?.Split(Environment.NewLine)
            };
        }

        context.Response.StatusCode = status;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(problem);
    }
}
```

#### SecurityHeadersMiddleware

```csharp
public class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;

    public SecurityHeadersMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        context.Response.OnStarting(() =>
        {
            var h = context.Response.Headers;
            h["X-Content-Type-Options"] = "nosniff";
            h["X-Frame-Options"] = "DENY";
            h["X-XSS-Protection"] = "0"; // Modern recommendation: disabled
            h["Referrer-Policy"] = "strict-origin-when-cross-origin";
            h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
            h["Content-Security-Policy"] = "default-src 'self'";
            return Task.CompletedTask;
        });

        await _next(context);
    }
}
```

### 10.2 Extension Methods

```csharp
public static class MiddlewareExtensions
{
    public static IApplicationBuilder UseCorrelationId(this IApplicationBuilder app)
        => app.UseMiddleware<CorrelationIdMiddleware>();

    public static IApplicationBuilder UseRequestLogging(this IApplicationBuilder app)
        => app.UseMiddleware<RequestLoggingMiddleware>();

    public static IApplicationBuilder UseGlobalExceptionHandling(this IApplicationBuilder app)
        => app.UseMiddleware<GlobalExceptionMiddleware>();

    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app)
        => app.UseMiddleware<SecurityHeadersMiddleware>();
}
```

### 10.3 Clean Program.cs Registration

```csharp
var builder = WebApplication.CreateBuilder(args);

// ── Services ──
builder.Services.AddControllers();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options => { /* JWT config */ });
builder.Services.AddAuthorization();
builder.Services.AddHealthChecks();
builder.Services.AddProblemDetails();

// Application services
builder.Services.AddScoped<IProductService, ProductService>();

var app = builder.Build();

// ──────────────────────────────────────────
//  MIDDLEWARE PIPELINE — ORDER IS CRITICAL
// ──────────────────────────────────────────

// TIER 1: Error handling (outermost — catches everything)
app.UseGlobalExceptionHandling();

// TIER 2: Security & observability
app.UseCorrelationId();
app.UseSecurityHeaders();
app.UseHsts();
app.UseHttpsRedirection();

// TIER 3: Logging (after correlation ID is set)
app.UseRequestLogging();

// TIER 4: Authentication & Authorization
app.UseAuthentication();
app.UseAuthorization();

// TIER 5: Endpoint dispatch
app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
```

**Why this exact order:**

```
1. GlobalExceptionHandling  → Outermost wrapper, catches EVERYTHING
2. CorrelationId            → Sets trace ID before any logging occurs
3. SecurityHeaders          → Security headers on ALL responses
4. HSTS + HTTPS             → Transport security
5. RequestLogging           → Logs with correlation ID attached
6. Authentication           → Populate User identity
7. Authorization            → Check access policies
8. Controller dispatch      → Innermost — business logic
```

Each layer's reasoning flows from what it depends on (CorrelationId must exist before logging) and what it protects (exception handling must wrap everything).

---

*Continue to [Part 4](./Filters-Pipeline-and-Patterns.md) for the complete Filters deep dive — mental model, filter types, custom filters, decision framework, and real-world examples.*
