# Part 1 — ASP.NET Core Foundation

> **Rapid Fire .NET Core Interview Handbook — Senior Backend Engineer (6 YOE)**

---

## Question 1: What Is ASP.NET Core Really?

### 🔹 What
ASP.NET Core is a **cross-platform, high-performance web framework** for building HTTP-based services. It's NOT a runtime — it's a framework that runs ON TOP of the .NET runtime.

Mental model: **ASP.NET Core = Kestrel (HTTP server) + Middleware Pipeline + DI Container + Routing + Hosting Infrastructure**.

It's fundamentally a pipeline: an HTTP request enters, flows through middleware, hits an endpoint (controller/minimal API/Razor page), and a response flows back through the same middleware in reverse.

```
Request → [Middleware 1] → [Middleware 2] → [Routing] → [Endpoint] → Response
                ↑                                              |
                └──────────── Response flows back ─────────────┘
```

### 🔹 Why
The old ASP.NET (System.Web) was tightly coupled to IIS and Windows. It was monolithic — you got everything even if you needed nothing. ASP.NET Core was a ground-up rewrite with:
- Cross-platform (Linux containers in production).
- Modular (pay for what you use).
- Kestrel as a standalone HTTP server (no IIS dependency).
- Built-in DI (not bolted on).
- Middleware pipeline (not the rigid IIS module/handler model).

### 🔹 When
**Use ASP.NET Core for:** REST APIs, gRPC services, real-time (SignalR), background processing, microservices — essentially any .NET backend workload.

**Don't use for:** You'd only avoid it if your team has no .NET expertise. The framework itself has no significant technical limitations for backend work.

### 🔹 How
At startup:
1. `WebApplicationBuilder` creates the hosting infrastructure.
2. Services are registered in the DI container (`builder.Services`).
3. `builder.Build()` creates the `WebApplication` (compiles the service collection into a `ServiceProvider`).
4. Middleware is added to the pipeline (`app.UseXxx()`).
5. Endpoints are mapped (`app.MapControllers()`, `app.MapGet()`).
6. `app.Run()` starts Kestrel and begins listening for requests.

### 🔹 Example

```csharp
var builder = WebApplication.CreateBuilder(args);

// 1. Service registration phase
builder.Services.AddControllers();
builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connectionString));
builder.Services.AddScoped<IOrderService, OrderService>();

var app = builder.Build();
// ServiceProvider is now created — no more service registration

// 2. Middleware pipeline configuration (ORDER MATTERS)
app.UseExceptionHandler("/error");
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run(); // Starts Kestrel, begins listening
```

### 🔹 Common Interview Traps

1. **"ASP.NET Core is the same as .NET Core"** — No. .NET Core is the runtime. ASP.NET Core is a framework for web apps that runs on .NET.
2. **"ASP.NET Core needs IIS"** — No. Kestrel is the built-in server. IIS/Nginx are optional reverse proxies.
3. **"You can register services after Build()"** — No. `Build()` compiles the DI container. Any registration after that is ignored or throws.
4. **"Middleware order doesn't matter"** — Critical mistake. Authentication before Authorization, CORS before routing. Wrong order = broken security.

---

## Question 2: Hosting Model — Kestrel, IIS, Reverse Proxy

### 🔹 What
**Kestrel** is ASP.NET Core's built-in, cross-platform HTTP server. It handles raw HTTP connections, TLS, HTTP/2, HTTP/3.

In production, you almost always put Kestrel behind a **reverse proxy** (Nginx, IIS, AWS ALB, Envoy):

```
Client → [Reverse Proxy (Nginx/IIS/ALB)] → [Kestrel] → [ASP.NET Core Pipeline]
```

### 🔹 Why
Kestrel is optimized for speed but lacks features that production-grade edge servers provide:
- **SSL termination** at the load balancer level.
- **Request buffering** (absorb slow clients, protect Kestrel).
- **Static file serving** (Nginx is faster for static assets).
- **Load balancing** across multiple instances.
- **IP filtering, rate limiting** at the network edge.
- **DDoS protection** (WAF, CloudFront).

### 🔹 When
**Direct Kestrel (no reverse proxy):** Internal microservices behind a service mesh, development, container-to-container communication within a private network.

**Kestrel + Reverse Proxy:** Any internet-facing API. Always.

### 🔹 How
**In-process hosting (IIS only):** ASP.NET Core runs inside the IIS worker process (`w3wp.exe`). Marginally faster (no inter-process hop) but couples your app to IIS.

**Out-of-process hosting:** IIS forwards requests to Kestrel via a local TCP connection. Kestrel runs in its own process. This is the standard for IIS deployments.

**Linux/Docker:** Kestrel runs standalone, behind Nginx or a cloud load balancer.

```csharp
// Kestrel configuration
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxConcurrentConnections = 1000;
    options.Limits.MaxRequestBodySize = 10 * 1024 * 1024; // 10 MB
    options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(30);
    options.ListenAnyIP(5000); // HTTP
    options.ListenAnyIP(5001, listenOptions => listenOptions.UseHttps()); // HTTPS
});
```

### 🔹 Common Interview Traps

1. **"Kestrel is production-ready alone"** — Technically yes, but you lose edge security, load balancing, and SSL termination. Always use a reverse proxy for internet-facing services.
2. **"IIS hosts ASP.NET Core directly"** — With in-process, sort of. With out-of-process, IIS is just a reverse proxy to Kestrel.
3. **"Forwarded headers are automatic"** — No. Behind a reverse proxy, the client's real IP is in `X-Forwarded-For`. You must call `app.UseForwardedHeaders()` or your app sees the proxy's IP.

---

## Question 3: Minimal API vs Controller

### 🔹 What
Two approaches to defining API endpoints:

**Controllers (MVC pattern):**
```csharp
[ApiController]
[Route("api/[controller]")]
public class OrdersController : ControllerBase
{
    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id) => Ok(await _service.GetAsync(id));
}
```

**Minimal APIs (introduced .NET 6):**
```csharp
app.MapGet("/api/orders/{id}", async (int id, IOrderService service) =>
    Results.Ok(await service.GetAsync(id)));
```

### 🔹 Why
Controllers give you the full MVC filter pipeline, model validation, API conventions, and a familiar structure for large teams. Minimal APIs strip away the ceremony for small services and microservices — fewer allocations, faster startup, less boilerplate.

### 🔹 When

| Factor | Controllers | Minimal APIs |
|--------|-----------|-------------|
| Team size | Large teams, conventions matter | Small teams, microservices |
| Filter pipeline | Full (action/resource/exception filters) | Limited (endpoint filters in .NET 7+) |
| Model validation | Built-in with `[ApiController]` | Manual or FluentValidation |
| Swagger/OpenAPI | Automatic with conventions | Needs explicit metadata |
| Performance | Slightly more overhead (MVC pipeline) | Less overhead |
| Project size | Large APIs (50+ endpoints) | Small, focused services |

### 🔹 How
Under the hood, both resolve to **endpoint routing**. The difference is the abstraction layer:
- Controllers go through the MVC pipeline: model binding → filters → action execution → result execution.
- Minimal APIs use `RequestDelegate` directly with `RequestDelegateFactory` for parameter binding — fewer layers.

### 🔹 Common Interview Traps

1. **"Minimal APIs are always faster"** — Marginally. The bottleneck is your business logic and database, not the routing layer.
2. **"Minimal APIs can't do everything controllers can"** — In .NET 7+, endpoint filters, route groups, and metadata close most gaps. But controllers still have a richer filter pipeline.
3. **"Choose one or the other"** — You can use both in the same project. Controllers for complex endpoints, Minimal APIs for simple ones.

---

## Question 4: WebApplicationBuilder Internals

### 🔹 What
`WebApplicationBuilder` is the entry point for configuring an ASP.NET Core application. It consolidates what used to be `HostBuilder` + `Startup.cs` into a single fluent API in `Program.cs`.

```csharp
var builder = WebApplication.CreateBuilder(args);
// builder.Services  → IServiceCollection (DI registration)
// builder.Configuration → ConfigurationManager (reads appsettings, env vars)
// builder.Environment → IWebHostEnvironment (Development/Staging/Production)
// builder.Host → IHostBuilder (configure generic host)
// builder.WebHost → IWebHostBuilder (Kestrel, server config)
// builder.Logging → ILoggingBuilder
```

### 🔹 Why
Before .NET 6, you had `Program.cs` (host setup) + `Startup.cs` (ConfigureServices + Configure). Two files, two classes, indirection. `WebApplicationBuilder` merges them into one file with a top-level statement pattern.

### 🔹 How
`CreateBuilder(args)`:
1. Creates a `ConfigurationManager` and loads default sources (appsettings.json, env vars, command line args).
2. Creates an `IServiceCollection` for DI registration.
3. Configures defaults: Kestrel, logging, content root path.
4. Reads `ASPNETCORE_ENVIRONMENT` or `DOTNET_ENVIRONMENT` to set the environment.

`builder.Build()`:
1. Builds the `IConfiguration` tree (freezes configuration sources).
2. Builds the `ServiceProvider` from the service collection.
3. Builds the middleware pipeline.
4. Returns a `WebApplication` (which is both `IHost` and `IEndpointRouteBuilder`).

### 🔹 Common Interview Traps

1. **"You can add services after Build()"** — No. The container is compiled at `Build()`. Adding services after throws or is silently ignored.
2. **"WebApplicationBuilder is mandatory"** — No. You can still use `HostBuilder` for non-HTTP workloads (background workers, console apps).

---

## Question 5: IConfiguration Internals & appsettings Loading Order

### 🔹 What
`IConfiguration` is a key-value provider that merges multiple configuration sources into a unified, queryable interface. Sources are loaded in order — **later sources override earlier ones**.

Default loading order (each overrides the previous):
1. `appsettings.json`
2. `appsettings.{Environment}.json` (e.g., `appsettings.Production.json`)
3. User secrets (Development only)
4. Environment variables
5. Command-line arguments

### 🔹 Why
This layering model enables: base config in `appsettings.json`, environment-specific overrides in `appsettings.Production.json`, and secrets injected via environment variables (never committed to source control).

### 🔹 How
`IConfiguration` is a tree of key-value pairs. Nested JSON maps to colon-delimited keys:

```json
// appsettings.json
{
  "Database": {
    "ConnectionString": "Host=localhost;Database=orders",
    "MaxPoolSize": 100
  }
}
// Accessed as: configuration["Database:ConnectionString"]
// Or: configuration.GetSection("Database")["ConnectionString"]
```

Environment variables use `__` (double underscore) or `:` as separator:
```bash
Database__ConnectionString="Host=prod-db;Database=orders"
```

### 🔹 Example

```csharp
// Binding configuration to strongly-typed class
public class DatabaseOptions
{
    public string ConnectionString { get; set; } = string.Empty;
    public int MaxPoolSize { get; set; } = 50;
}

builder.Services.Configure<DatabaseOptions>(
    builder.Configuration.GetSection("Database"));

// Injecting via IOptions<T>
public class OrderRepository
{
    private readonly DatabaseOptions _options;
    public OrderRepository(IOptions<DatabaseOptions> options)
    {
        _options = options.Value; // Reads from configuration at resolution time
    }
}
```

### 🔹 Common Interview Traps

1. **"appsettings.json is the only config source"** — No. Environment variables and secrets override it. In production, connection strings should NEVER be in appsettings.json.
2. **"Environment variables can't override nested values"** — They can. Use `__` (double underscore): `Database__ConnectionString`.
3. **"Configuration is read once at startup"** — `IConfiguration` supports reloading (`reloadOnChange: true`), but `IOptions<T>` caches the value. Use `IOptionsMonitor<T>` for live updates.

---

## Question 6: IOptions Pattern — IOptions vs IOptionsSnapshot vs IOptionsMonitor

### 🔹 What

| Interface | Lifetime | Reloading | When |
|-----------|----------|-----------|------|
| `IOptions<T>` | Singleton | ❌ Never reloads | Config that never changes at runtime |
| `IOptionsSnapshot<T>` | Scoped | ✅ Per request | Config that may change between requests |
| `IOptionsMonitor<T>` | Singleton | ✅ Live notifications | Config that must react immediately (feature flags) |

### 🔹 Why
Different use cases require different reactivity. A database connection string shouldn't change mid-request (`IOptions`). A feature flag should update without restart (`IOptionsMonitor`).

### 🔹 When
- **`IOptions<T>`** — 90% of cases. Injected into services that read config once.
- **`IOptionsSnapshot<T>`** — When config changes per request (e.g., multitenancy with different config per tenant).
- **`IOptionsMonitor<T>`** — Background services that run continuously and need live config updates.

### 🔹 How

```csharp
// IOptions — cached forever after first resolution
public class PaymentService
{
    private readonly PaymentOptions _options;
    public PaymentService(IOptions<PaymentOptions> options)
    {
        _options = options.Value; // Read once, cached for app lifetime
    }
}

// IOptionsMonitor — live updates, change callback
public class FeatureFlagService
{
    private FeatureFlags _flags;
    public FeatureFlagService(IOptionsMonitor<FeatureFlags> monitor)
    {
        _flags = monitor.CurrentValue;
        monitor.OnChange(updated => _flags = updated); // React to changes
    }
}
```

### 🔹 Common Interview Traps

1. **"IOptions reloads when appsettings changes"** — No. Only `IOptionsSnapshot` (per-request scope) and `IOptionsMonitor` (live callback) react to changes.
2. **"IOptionsSnapshot works in Singleton services"** — No. It's Scoped. Injecting a Scoped service into a Singleton throws (captive dependency).
3. **"Named options are for IOptionsMonitor only"** — All three support named options. Named options let you register multiple configurations of the same type (e.g., different HTTP client configs).

---

## Question 7: Logging Pipeline & Structured Logging

### 🔹 What
ASP.NET Core has a built-in logging abstraction: `ILogger<T>`. You inject it, call methods like `LogInformation`, `LogWarning`, `LogError`, and the framework routes log messages to configured **providers** (console, debug, EventSource, third-party).

**Structured logging** means log messages carry structured data (key-value pairs), not just flat strings:

```csharp
// ❌ Unstructured — impossible to query
_logger.LogInformation($"Order {orderId} created for user {userId}");

// ✅ Structured — queryable in log aggregators
_logger.LogInformation("Order {OrderId} created for user {UserId}", orderId, userId);
// The template placeholders become structured properties in the log event
```

### 🔹 Why
In production, you have thousands of requests per second. Searching for `"Order 12345"` in flat text logs is impossible. Structured logging lets you query: `WHERE OrderId = 12345 AND Level = Error` in tools like Seq, DataDog, or CloudWatch Insights.

### 🔹 When
**Always use structured logging.** Never use string interpolation in log methods.

### 🔹 How
**Log levels hierarchy:**
`Trace < Debug < Information < Warning < Error < Critical < None`

The minimum level is set per provider and per category. Production typically uses `Information` as the minimum, filtering out `Debug` and `Trace`.

**Serilog integration (conceptual):**
Serilog replaces the built-in logging providers with "sinks" — destinations like Console, File, Seq, ElasticSearch, CloudWatch. It enriches log events with properties (machine name, thread ID, request ID).

```csharp
builder.Host.UseSerilog((context, config) =>
{
    config
        .ReadFrom.Configuration(context.Configuration)
        .Enrich.FromLogContext()
        .Enrich.WithMachineName()
        .WriteTo.Console()
        .WriteTo.Seq("http://seq:5341");
});
```

### 🔹 Example

```csharp
public class OrderService
{
    private readonly ILogger<OrderService> _logger;

    public async Task<Order> CreateOrderAsync(CreateOrderCommand command)
    {
        _logger.LogInformation("Creating order for {CustomerId} with {ItemCount} items",
            command.CustomerId, command.Items.Count);

        try
        {
            var order = await _repository.CreateAsync(command);

            _logger.LogInformation("Order {OrderId} created successfully. Total: {OrderTotal}",
                order.Id, order.Total);

            return order;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create order for {CustomerId}", command.CustomerId);
            throw;
        }
    }
}
```

### 🔹 Common Interview Traps

1. **"Use string interpolation for logging"** — No. `$"Order {orderId}"` allocates a string even if the log level is filtered out. The template syntax defers formatting AND preserves structured data.
2. **"ILogger is Serilog"** — No. `ILogger` is the abstraction. Serilog, NLog, log4net are implementations. You code against `ILogger<T>`.
3. **"Log everything at Information level"** — Over-logging kills performance and costs money (CloudWatch, DataDog billing). Use appropriate levels: `Debug` for dev diagnostics, `Information` for business events, `Warning` for recoverable issues, `Error` for failures.
4. **High-performance logging (source generators):**
```csharp
// .NET 6+ — zero-allocation logging
public static partial class LogMessages
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Order {OrderId} created")]
    public static partial void OrderCreated(ILogger logger, int orderId);
}
```

---

## Question 8: Configuration Providers

### 🔹 What
Configuration providers are sources that feed key-value pairs into `IConfiguration`. ASP.NET Core ships with:
- **JSON file provider** (`appsettings.json`)
- **Environment variables provider**
- **Command-line provider**
- **User secrets provider** (dev only)
- **In-memory provider** (testing)

Third-party providers:
- **AWS Systems Manager Parameter Store**
- **AWS Secrets Manager**
- **Azure Key Vault**
- **HashiCorp Vault**
- **Consul**

### 🔹 Why
Different environments need different configuration sources. Dev uses `appsettings.Development.json` + user secrets. Production uses environment variables + AWS Secrets Manager. The abstraction layer makes your code environment-agnostic.

### 🔹 When
**Sensitive secrets (connection strings, API keys):** Environment variables, AWS Secrets Manager, Azure Key Vault. NEVER in `appsettings.json` in production.

**Non-sensitive config (feature flags, paging sizes):** `appsettings.json` with environment overrides.

**Dynamic config (A/B tests, rollout percentages):** Remote providers (Parameter Store, Consul) with `IOptionsMonitor`.

### 🔹 Example

```csharp
var builder = WebApplication.CreateBuilder(args);

// Custom provider: AWS Secrets Manager
builder.Configuration.AddSecretsManager(region: RegionEndpoint.APSouth1, configurator: options =>
{
    options.SecretFilter = entry => entry.Name.StartsWith("myapp/");
    options.PollingInterval = TimeSpan.FromMinutes(5); // Refresh every 5 min
});

// Override loading order
builder.Configuration
    .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
    .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true)
    .AddEnvironmentVariables()
    .AddCommandLine(args);
```

### 🔹 Common Interview Traps

1. **"Last provider wins"** — Yes. If both `appsettings.json` and an environment variable define the same key, the environment variable wins (it's added later).
2. **"User secrets work in production"** — No. They're development-only, stored in a local JSON file outside the project.

---

## Question 9: API Versioning

### 🔹 What
Managing multiple versions of your API simultaneously so existing clients don't break when you ship new features or breaking changes.

Strategies:
- **URL path versioning:** `/api/v1/orders`, `/api/v2/orders` — most common, most explicit.
- **Query string versioning:** `/api/orders?api-version=2.0`
- **Header versioning:** `X-Api-Version: 2.0`
- **Media type versioning:** `Accept: application/vnd.myapp.v2+json`

### 🔹 Why
APIs are contracts. Once a client integrates with `GET /api/v1/orders` and expects `{ items: [...], total: 100 }`, you can't change it to `{ data: [...], count: 100 }` without breaking them. Versioning lets you evolve API responses while keeping old clients working.

### 🔹 When
**Version when:** You introduce breaking changes (response shape, removed fields, renamed fields, behavior changes).

**Don't version for:** Additive changes (new optional fields, new endpoints). Additive changes are backward-compatible.

### 🔹 How

```csharp
// Using Asp.Versioning.Http (modern package)
builder.Services.AddApiVersioning(options =>
{
    options.DefaultApiVersion = new ApiVersion(1, 0);
    options.AssumeDefaultVersionWhenUnspecified = true;
    options.ReportApiVersions = true; // Adds api-supported-versions header
    options.ApiVersionReader = ApiVersionReader.Combine(
        new UrlSegmentApiVersionReader(),
        new HeaderApiVersionReader("X-Api-Version")
    );
});

// Controller versioning
[ApiController]
[Route("api/v{version:apiVersion}/orders")]
[ApiVersion("1.0")]
public class OrdersV1Controller : ControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok(new { items = orders, total = orders.Count });
}

[ApiController]
[Route("api/v{version:apiVersion}/orders")]
[ApiVersion("2.0")]
public class OrdersV2Controller : ControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok(new { data = orders, count = orders.Count, page = 1 });
}
```

### 🔹 Common Interview Traps

1. **"Header versioning is best"** — It's hidden. Developers and testers can't see the version in the URL. URL path versioning is more discoverable and cache-friendly.
2. **"Just always use the latest version"** — Not possible when you have external clients, mobile apps with different release cycles, or partner integrations.
3. **"Sunset old versions immediately"** — Provide deprecation headers (`Sunset`, `Deprecation`), communicate timelines, and give clients migration time.
