# Section 7: Logging & Observability

> **Part 7 of 8** — .NET Core Fundamentals Interview Guide
> For Senior .NET Developers preparing for top-tier product company interviews

---

## BASIC

---

### Q1. How does `ILogger` work in ASP.NET Core?

`ILogger` is the abstraction for all logging in .NET. It is part of the `Microsoft.Extensions.Logging` framework and follows a provider-based architecture.

**Architecture:**

```
Your Code → ILogger<T>
                ↓
           LoggerFactory
           ↙    ↓     ↘
   Console   Debug   Serilog   (providers)
```

**Basic usage:**

```csharp
public class OrderService
{
    private readonly ILogger<OrderService> _logger;

    public OrderService(ILogger<OrderService> logger)
    {
        _logger = logger;
    }

    public async Task ProcessOrder(Order order)
    {
        _logger.LogInformation("Processing order {OrderId} for {CustomerId}",
            order.Id, order.CustomerId);

        try
        {
            await _paymentService.ChargeAsync(order);
            _logger.LogInformation("Payment successful for order {OrderId}", order.Id);
        }
        catch (PaymentException ex)
        {
            _logger.LogError(ex, "Payment failed for order {OrderId}", order.Id);
            throw;
        }
    }
}
```

**The generic `ILogger<T>` provides:**
- **Category** — The full type name becomes the log category (`MyApp.Services.OrderService`). This enables filtering by namespace.
- **DI integration** — Injected automatically, no manual setup needed.

**Log levels (from lowest to highest):**

| Level | Value | Use case |
|-------|-------|----------|
| Trace | 0 | Most detailed, internal debugging |
| Debug | 1 | Development troubleshooting |
| Information | 2 | Normal application flow |
| Warning | 3 | Unexpected but recoverable event |
| Error | 4 | Failure in current operation |
| Critical | 5 | Application-wide failure |
| None | 6 | Disables logging |

**Filtering in configuration:**

```json
{
    "Logging": {
        "LogLevel": {
            "Default": "Information",
            "Microsoft.AspNetCore": "Warning",
            "Microsoft.EntityFrameworkCore": "Warning",
            "MyApp.Services": "Debug"
        }
    }
}
```

**Common mistake:** Using string interpolation instead of structured logging:

```csharp
// BAD — string is allocated even if log level is disabled
_logger.LogInformation($"Processing order {order.Id}");

// GOOD — parameters are only formatted if the log level is enabled
_logger.LogInformation("Processing order {OrderId}", order.Id);
```

---

### Q2. What are Logging Providers?

Providers are the backends that actually WRITE log entries to a destination:

| Provider | Writes to | Built-in? |
|----------|-----------|-----------|
| Console | stdout/stderr | Yes |
| Debug | Debug output window | Yes |
| EventSource | ETW/EventPipe | Yes |
| EventLog | Windows Event Log | Yes |
| Serilog | File, Seq, Elastic, CloudWatch, etc. | NuGet |
| NLog | Similar to Serilog | NuGet |

**Multiple providers can be active simultaneously:**

```csharp
builder.Logging
    .AddConsole()          // write to console
    .AddDebug()            // write to debug output
    .AddEventSourceLogger(); // write to ETW for diagnostics
```

Each `_logger.LogInformation(...)` call is dispatched to ALL registered providers that accept that log level.

**Provider architecture:**

```csharp
// Each provider implements
public interface ILoggerProvider : IDisposable
{
    ILogger CreateLogger(string categoryName);
}

// The logger factory creates one ILogger per category
// Each ILogger delegates to ALL providers
```

---

### Q3. What is structured logging?

Structured logging captures log data as **key-value pairs** rather than flat text strings. This makes logs searchable, filterable, and analyzable.

**Flat logging (bad):**

```
[2024-01-15 10:23:45] Processing order 12345 for customer C-789, total: $99.99
```

To find all logs for customer C-789, you must use string matching / regex. Fragile and slow.

**Structured logging (good):**

```csharp
_logger.LogInformation(
    "Processing order {OrderId} for customer {CustomerId}, total: {Total}",
    order.Id, order.CustomerId, order.Total);
```

This produces a log entry with structured data:

```json
{
    "Timestamp": "2024-01-15T10:23:45Z",
    "Level": "Information",
    "Message": "Processing order 12345 for customer C-789, total: $99.99",
    "Properties": {
        "OrderId": 12345,
        "CustomerId": "C-789",
        "Total": 99.99,
        "SourceContext": "MyApp.Services.OrderService"
    }
}
```

Now you can query: `CustomerId == "C-789"` across millions of log entries in milliseconds (using Seq, Elasticsearch, CloudWatch Insights, etc.)

**Template syntax:**

The `{PropertyName}` placeholders in the message template are NOT `string.Format` positional arguments. They are NAMED properties:

```csharp
// The message template IS the structure
_logger.LogInformation("Order {OrderId} changed status from {OldStatus} to {NewStatus}",
    order.Id, previousStatus, newStatus);
// Properties: OrderId=123, OldStatus="Pending", NewStatus="Shipped"
```

**Common mistake:** Using `@` and `$` destructuring operators incorrectly:

```csharp
// {@Order} — destructures the entire object as properties
_logger.LogInformation("Processing order {@Order}", order);
// Property: Order = { Id: 123, Status: "Active", Total: 99.99, ... }

// {$Order} — captures only ToString()
_logger.LogInformation("Processing order {$Order}", order);
// Property: Order = "MyApp.Models.Order"
```

Use `@` sparingly — destructuring large objects creates large log entries.

---

## INTERMEDIATE

---

### Q4. Explain the Serilog pipeline architecture.

Serilog follows a pipeline model: **Sources → Enrichers → Sinks**

```
Log Event
    ↓
Enrichers (add properties to each log event)
    ↓
Filters (include/exclude based on conditions)
    ↓
Sinks (write to destinations)
```

**Configuration (appsettings.json):**

```json
{
    "Serilog": {
        "MinimumLevel": {
            "Default": "Information",
            "Override": {
                "Microsoft": "Warning",
                "System": "Warning"
            }
        },
        "Enrich": ["FromLogContext", "WithMachineName", "WithThreadId"],
        "WriteTo": [
            {
                "Name": "Console",
                "Args": {
                    "outputTemplate": "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}"
                }
            },
            {
                "Name": "File",
                "Args": {
                    "path": "logs/app-.log",
                    "rollingInterval": "Day",
                    "retainedFileCountLimit": 14
                }
            },
            {
                "Name": "Seq",
                "Args": {
                    "serverUrl": "http://localhost:5341"
                }
            }
        ]
    }
}
```

**Code-based configuration:**

```csharp
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .Enrich.WithMachineName()
    .Enrich.WithProperty("Application", "OrderService")
    .WriteTo.Console()
    .WriteTo.File("logs/app-.log", rollingInterval: RollingInterval.Day)
    .WriteTo.Seq("http://localhost:5341")
    .CreateLogger();

builder.Host.UseSerilog();
```

---

### Q5. What are Enrichers in Serilog?

Enrichers automatically add properties to EVERY log event without you explicitly including them:

**Built-in enrichers:**

| Enricher | Property Added |
|----------|---------------|
| `FromLogContext` | Properties pushed to `LogContext` |
| `WithMachineName` | `MachineName` |
| `WithThreadId` | `ThreadId` |
| `WithProcessId` | `ProcessId` |
| `WithEnvironmentName` | `EnvironmentName` |

**LogContext enrichment (per-request context):**

```csharp
// Middleware that adds request context to all logs
public async Task InvokeAsync(HttpContext context)
{
    using (LogContext.PushProperty("CorrelationId", context.TraceIdentifier))
    using (LogContext.PushProperty("UserId", context.User?.FindFirst("sub")?.Value))
    using (LogContext.PushProperty("TenantId", context.Request.Headers["X-Tenant-Id"]))
    {
        await _next(context);
    }
}

// Now every log message within this request automatically includes:
// CorrelationId, UserId, TenantId — without explicitly logging them
```

**Custom enricher:**

```csharp
public class VersionEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory factory)
    {
        logEvent.AddPropertyIfAbsent(
            factory.CreateProperty("AppVersion",
                Assembly.GetEntryAssembly()?.GetName().Version?.ToString()));
    }
}

// Registration
.Enrich.With<VersionEnricher>()
```

---

### Q6. What are Sinks and how do you choose them?

Sinks are the OUTPUT destinations for log events:

| Sink | Best for | Latency | Searchable? |
|------|----------|---------|-------------|
| Console | Development | Immediate | No |
| File | Backup/compliance | ~1ms (buffered) | grep only |
| Seq | .NET-specific analysis | ~10ms | Yes (structured) |
| Elasticsearch | Cross-platform, Kibana | ~50ms | Yes (full-text) |
| AWS CloudWatch | AWS deployments | ~100ms | Yes (Insights) |
| Application Insights | Azure deployments | ~100ms | Yes (KQL) |

**Async wrapper for production:**

```csharp
.WriteTo.Async(a => a.File("logs/app-.log", rollingInterval: RollingInterval.Day))
```

The async wrapper buffers log events and writes them on a background thread, preventing I/O from blocking your request processing.

**Multiple sinks with different levels:**

```csharp
.WriteTo.Console(restrictedToMinimumLevel: LogEventLevel.Information)
.WriteTo.File("logs/errors-.log",
    restrictedToMinimumLevel: LogEventLevel.Error,
    rollingInterval: RollingInterval.Day)
```

---

### Q7. What is a Correlation ID and how do you implement it?

A Correlation ID is a unique identifier that links all log entries and service calls belonging to a single user request — even across multiple services.

**Implementation in ASP.NET Core:**

```csharp
public class CorrelationIdMiddleware
{
    private const string CorrelationIdHeader = "X-Correlation-Id";

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = context.Request.Headers[CorrelationIdHeader].FirstOrDefault()
            ?? Guid.NewGuid().ToString("N");

        context.Response.Headers[CorrelationIdHeader] = correlationId;

        using (LogContext.PushProperty("CorrelationId", correlationId))
        {
            await _next(context);
        }
    }
}
```

**Propagating to downstream services:**

```csharp
// DelegatingHandler for HttpClient
public class CorrelationIdHandler : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!request.Headers.Contains("X-Correlation-Id"))
        {
            var correlationId = Activity.Current?.Id ?? Guid.NewGuid().ToString();
            request.Headers.Add("X-Correlation-Id", correlationId);
        }

        return await base.SendAsync(request, cancellationToken);
    }
}
```

**Without correlation IDs:**

```
Service A: [10:23:45] Processing order 123
Service B: [10:23:45] Charging payment
Service C: [10:23:45] Sending email
Service A: [10:23:46] Processing order 456
Service B: [10:23:46] Charging payment
// Which payment goes with which order? Impossible to tell.
```

**With correlation IDs:**

```
Service A: [10:23:45] {CorrelationId: abc123} Processing order 123
Service B: [10:23:45] {CorrelationId: abc123} Charging payment
Service C: [10:23:45] {CorrelationId: abc123} Sending email
// Query: CorrelationId == "abc123" → complete request trace
```

---

## ADVANCED

---

### Q8. `LoggerMessage` source generator for high-performance logging.

The `LoggerMessage` source generator (C# 9+ / .NET 6+) generates optimized logging code at compile time:

```csharp
public static partial class LogMessages
{
    [LoggerMessage(
        EventId = 1001,
        Level = LogLevel.Information,
        Message = "Processing order {OrderId} with total {Total}")]
    public static partial void ProcessingOrder(
        this ILogger logger, string orderId, decimal total);

    [LoggerMessage(
        EventId = 1002,
        Level = LogLevel.Error,
        Message = "Payment failed for order {OrderId}: {ErrorMessage}")]
    public static partial void PaymentFailed(
        this ILogger logger, Exception ex, string orderId, string errorMessage);
}

// Usage
_logger.ProcessingOrder(order.Id, order.Total);
_logger.PaymentFailed(ex, order.Id, ex.Message);
```

**What the source generator produces:**

```csharp
// The generator creates code that:
// 1. Checks if the log level is enabled FIRST (avoids work)
// 2. Uses cached delegates for formatting (no allocation)
// 3. Avoids boxing of value types
// 4. Zero allocation when log level is disabled
```

**Performance comparison:**

```
Standard logging (string interpolation):  ~200ns, 1 allocation per call
Standard logging (message template):      ~50ns, 0 allocations (if disabled)
LoggerMessage source generator:           ~20ns, 0 allocations always
```

**When to use:**

- High-throughput services logging thousands of events per second
- Hot paths where every nanosecond matters
- Libraries (minimize impact on consumers)

---

### Q9. Logging best practices for production .NET applications.

**1. Use structured logging everywhere:**

```csharp
// Always use message templates with named properties
_logger.LogInformation("User {UserId} placed order {OrderId}", userId, orderId);
```

**2. Log at the right level:**

```
Trace    → Internal algorithm steps (iteration counts, branching paths)
Debug    → Variable values, intermediate results
Info     → Business events (order created, payment processed)
Warning  → Recoverable issues (retry needed, fallback used, slow query)
Error    → Operation failed but app continues
Critical → Application shutdown, data corruption, unrecoverable
```

**3. Include context, not just messages:**

```csharp
// BAD
_logger.LogError("Something went wrong");

// GOOD
_logger.LogError(ex,
    "Failed to process payment for order {OrderId}, customer {CustomerId}, amount {Amount}",
    orderId, customerId, amount);
```

**4. Use scopes for ambient context:**

```csharp
using (_logger.BeginScope(new Dictionary<string, object>
{
    ["OrderId"] = orderId,
    ["CustomerId"] = customerId
}))
{
    _logger.LogInformation("Starting processing");
    // All logs within this scope include OrderId and CustomerId
    _logger.LogInformation("Validating inventory");
    _logger.LogInformation("Processing payment");
}
```

**5. Do not log sensitive data:**

```csharp
// NEVER log passwords, tokens, PII, credit card numbers
_logger.LogInformation("User login: {Email}, password: {Password}");  // NEVER!

// If you must reference sensitive data, hash or mask it
_logger.LogInformation("User login: {Email}", MaskEmail(email));
```

**6. Performance considerations:**

- Async sinks for file/network destinations
- Conditional logging: `if (_logger.IsEnabled(LogLevel.Debug))`
- Source generators for hot paths
- Batched writes to external systems
- Log sampling for extremely high-volume services

---

### Q10. How does logging impact application performance?

**Benchmarks (approximate cost per log call):**

| Scenario | Cost | Allocations |
|----------|------|-------------|
| Log level disabled, message template | ~2ns | 0 |
| Log level disabled, string interpolation | ~50ns | 1 (string) |
| Log level enabled, Console sink | ~5μs | 2-3 |
| Log level enabled, File sink (buffered) | ~1μs | 2-3 |
| Log level enabled, Network sink (Seq) | ~50μs | 5-10 |

**Key optimizations:**

**1. Guard clauses:**

```csharp
// Avoid allocating the log message when the level is disabled
if (_logger.IsEnabled(LogLevel.Debug))
{
    _logger.LogDebug("Expensive debug info: {Data}", 
        JsonSerializer.Serialize(complexObject));
}
```

**2. Buffered/async writing:**

Serilog's `Async` wrapper buffers events and writes on a background thread. Your request thread returns immediately.

**3. Sampling:**

For services handling millions of requests, log every Nth request or sample based on criteria:

```csharp
if (Random.Shared.NextDouble() < 0.01)  // 1% sample
{
    _logger.LogInformation("Sampled request: {Path}", context.Request.Path);
}
```

**4. Avoid destructuring large objects:**

```csharp
// BAD — serializes entire object graph on every call
_logger.LogInformation("Processing {@Order}", order);

// GOOD — log only what you need
_logger.LogInformation("Processing order {OrderId}, total {Total}", order.Id, order.Total);
```

**Common mistake:** Verbose logging in production with Debug level enabled. A single request might generate 50 log entries at Debug level. At 10,000 requests/second, that is 500,000 log writes per second — enough to saturate disk I/O and crash the application.

---

*End of Section 7. Continue to Section 8: Rapid Revision → File 8.*
