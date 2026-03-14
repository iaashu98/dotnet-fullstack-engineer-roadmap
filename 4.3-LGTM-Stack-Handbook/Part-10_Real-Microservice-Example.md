# Part 10 — Real Microservice Example

> *"Theory is important. But the moment you see a trace spanning three services, with correlated logs and metrics, all visible in one dashboard — that's when observability stops being abstract and becomes a superpower."*

---

## 1. The Architecture

We build a realistic microservice system with three components:

```
┌──────────────┐     HTTP      ┌──────────────┐     HTTP      ┌──────────────┐
│   API        │──────────────►│   Worker     │──────────────►│              │
│   Gateway    │               │   Service    │               │  PostgreSQL  │
│              │               │              │               │              │
│  POST /orders│               │  Processes   │               │  Orders DB   │
│  GET /orders │               │  orders      │               │              │
│              │               │  Calls DB    │               │              │
└──────┬───────┘               └──────┬───────┘               └──────────────┘
       │                              │
       │         OTLP                 │         OTLP
       └──────────────┬───────────────┘
                      │
                      ▼
             ┌────────────────┐
             │ OTel Collector │
             └───┬────┬────┬──┘
                 │    │    │
           ┌─────┘    │    └─────┐
           ▼          ▼          ▼
         Loki    Prometheus    Tempo
                      │
                      ▼
                   Grafana
```

### Service Responsibilities

| Service | Role | Endpoints |
|---|---|---|
| **API Gateway** | Entry point — validates requests, forwards to Worker Service | `POST /api/orders`, `GET /api/orders/{id}` |
| **Worker Service** | Business logic — processes orders, writes to database | `POST /api/process`, `GET /api/status/{id}` |
| **PostgreSQL** | Data persistence — stores orders | Tables: `orders`, `order_items` |

---

## 2. Shared Telemetry Setup

Create a shared extension method both services use:

```csharp
// Shared/TelemetryExtensions.cs
using System.Diagnostics;
using System.Diagnostics.Metrics;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

public static class TelemetryExtensions
{
    public static IServiceCollection AddServiceTelemetry(
        this IServiceCollection services,
        IConfiguration configuration,
        string serviceName,
        string serviceVersion = "1.0.0")
    {
        var otelEndpoint = configuration["Otel:Endpoint"] ?? "http://otel-collector:4317";

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource
                .AddService(serviceName, serviceVersion: serviceVersion,
                    serviceInstanceId: Environment.MachineName))

            .WithTracing(tracing => tracing
                .AddAspNetCoreInstrumentation(o =>
                {
                    o.Filter = ctx => !ctx.Request.Path.StartsWithSegments("/health");
                    o.RecordException = true;
                })
                .AddHttpClientInstrumentation()
                .AddEntityFrameworkCoreInstrumentation(o => o.SetDbStatementForText = true)
                .AddSource($"{serviceName}.*")
                .AddOtlpExporter(o => o.Endpoint = new Uri(otelEndpoint)))

            .WithMetrics(metrics => metrics
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddRuntimeInstrumentation()
                .AddMeter(serviceName)
                .AddOtlpExporter(o => o.Endpoint = new Uri(otelEndpoint)));

        return services;
    }

    public static ILoggingBuilder AddServiceLogging(
        this ILoggingBuilder logging,
        IConfiguration configuration,
        string serviceName)
    {
        var otelEndpoint = configuration["Otel:Endpoint"] ?? "http://otel-collector:4317";

        logging.AddOpenTelemetry(otel =>
        {
            otel.SetResourceBuilder(ResourceBuilder.CreateDefault().AddService(serviceName));
            otel.IncludeFormattedMessage = true;
            otel.IncludeScopes = true;
            otel.AddOtlpExporter(o => o.Endpoint = new Uri(otelEndpoint));
        });

        return logging;
    }
}
```

---

## 3. API Gateway Service

```csharp
// ApiGateway/Program.cs
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddServiceTelemetry(builder.Configuration, "ApiGateway");
builder.Logging.AddServiceLogging(builder.Configuration, "ApiGateway");
builder.Services.AddHttpClient("WorkerService", client =>
{
    client.BaseAddress = new Uri(
        builder.Configuration["Services:WorkerService"] ?? "http://worker-service:8081");
});

var app = builder.Build();
app.MapPost("/api/orders", OrderEndpoints.CreateOrder);
app.MapGet("/api/orders/{id}", OrderEndpoints.GetOrder);
app.MapGet("/health", () => Results.Ok("healthy"));
app.Run();
```

```csharp
// ApiGateway/OrderEndpoints.cs
using System.Diagnostics;

public static class OrderEndpoints
{
    private static readonly ActivitySource _source = new("ApiGateway.Orders");
    private static readonly Meter _meter = new("ApiGateway");
    private static readonly Counter<long> _ordersReceived =
        _meter.CreateCounter<long>("gateway.orders.received");

    public static async Task<IResult> CreateOrder(
        CreateOrderRequest request,
        IHttpClientFactory httpClientFactory,
        ILogger<OrderEndpoints> logger)
    {
        using var activity = _source.StartActivity("RouteOrderToWorker");
        activity?.SetTag("order.customer_id", request.CustomerId);
        activity?.SetTag("order.items_count", request.Items.Count);

        logger.LogInformation(
            "Received order request from customer {CustomerId} with {ItemCount} items",
            request.CustomerId, request.Items.Count);

        _ordersReceived.Add(1, new("source", "api"));

        // Validate
        if (string.IsNullOrEmpty(request.CustomerId) || request.Items.Count == 0)
        {
            logger.LogWarning("Invalid order request: missing customer or items");
            activity?.SetStatus(ActivityStatusCode.Error, "Validation failed");
            return Results.BadRequest("CustomerId and Items are required");
        }

        // Forward to Worker Service
        // HttpClient instrumentation AUTOMATICALLY:
        //   - Creates a child span for this HTTP call
        //   - Injects traceparent header
        //   - Records timing and status
        var client = httpClientFactory.CreateClient("WorkerService");
        var response = await client.PostAsJsonAsync("/api/process", request);

        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadAsStringAsync();
            logger.LogError("Worker service returned {StatusCode}: {Error}",
                response.StatusCode, error);
            activity?.SetStatus(ActivityStatusCode.Error, "Worker failed");
            return Results.StatusCode((int)response.StatusCode);
        }

        var result = await response.Content.ReadFromJsonAsync<OrderResult>();
        logger.LogInformation("Order {OrderId} created successfully", result?.OrderId);
        activity?.SetTag("order.id", result?.OrderId);

        return Results.Created($"/api/orders/{result?.OrderId}", result);
    }

    public static async Task<IResult> GetOrder(
        int id,
        IHttpClientFactory httpClientFactory,
        ILogger<OrderEndpoints> logger)
    {
        logger.LogInformation("Fetching order {OrderId}", id);

        var client = httpClientFactory.CreateClient("WorkerService");
        var response = await client.GetAsync($"/api/status/{id}");

        if (!response.IsSuccessStatusCode)
            return Results.NotFound();

        var order = await response.Content.ReadFromJsonAsync<OrderResult>();
        return Results.Ok(order);
    }
}
```

---

## 4. Worker Service

```csharp
// WorkerService/Program.cs
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddServiceTelemetry(builder.Configuration, "WorkerService");
builder.Logging.AddServiceLogging(builder.Configuration, "WorkerService");
builder.Services.AddDbContext<OrderDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("OrdersDb")));

var app = builder.Build();
app.MapPost("/api/process", ProcessEndpoints.ProcessOrder);
app.MapGet("/api/status/{id}", ProcessEndpoints.GetStatus);
app.MapGet("/health", () => Results.Ok("healthy"));
app.Run();
```

```csharp
// WorkerService/ProcessEndpoints.cs
using System.Diagnostics;

public static class ProcessEndpoints
{
    private static readonly ActivitySource _source = new("WorkerService.Processing");
    private static readonly Meter _meter = new("WorkerService");
    private static readonly Counter<long> _ordersProcessed =
        _meter.CreateCounter<long>("worker.orders.processed");
    private static readonly Histogram<double> _processingDuration =
        _meter.CreateHistogram<double>("worker.orders.processing_duration_ms");

    public static async Task<IResult> ProcessOrder(
        CreateOrderRequest request,
        OrderDbContext db,
        ILogger<ProcessEndpoints> logger)
    {
        using var activity = _source.StartActivity("ProcessOrder", ActivityKind.Internal);
        activity?.SetTag("order.customer_id", request.CustomerId);
        var sw = Stopwatch.StartNew();

        try
        {
            // Step 1: Validate business rules
            using (var validateSpan = _source.StartActivity("ValidateBusinessRules"))
            {
                logger.LogInformation(
                    "Validating business rules for customer {CustomerId}",
                    request.CustomerId);

                // Simulate validation logic
                await Task.Delay(Random.Shared.Next(10, 50));

                validateSpan?.SetTag("validation.passed", true);
            }

            // Step 2: Calculate pricing
            using (var pricingSpan = _source.StartActivity("CalculatePricing"))
            {
                var total = request.Items.Sum(i => i.Price * i.Quantity);
                var tax = total * 0.08m;

                pricingSpan?.SetTag("pricing.subtotal", (double)total);
                pricingSpan?.SetTag("pricing.tax", (double)tax);
                pricingSpan?.SetTag("pricing.total", (double)(total + tax));

                logger.LogInformation(
                    "Calculated pricing: Subtotal={Subtotal}, Tax={Tax}, Total={Total}",
                    total, tax, total + tax);
            }

            // Step 3: Persist to database
            // EF Core instrumentation AUTOMATICALLY creates a span with SQL details
            var order = new Order
            {
                CustomerId = request.CustomerId,
                Status = "created",
                CreatedAt = DateTime.UtcNow,
                Items = request.Items.Select(i => new OrderItem
                {
                    ProductId = i.ProductId,
                    Quantity = i.Quantity,
                    Price = i.Price
                }).ToList()
            };

            db.Orders.Add(order);
            await db.SaveChangesAsync();

            logger.LogInformation("Order {OrderId} persisted to database", order.Id);

            // Record metrics
            sw.Stop();
            _ordersProcessed.Add(1,
                new("status", "success"),
                new("customer_tier", "standard"));
            _processingDuration.Record(sw.Elapsed.TotalMilliseconds);

            activity?.SetTag("order.id", order.Id);
            activity?.SetStatus(ActivityStatusCode.Ok);

            return Results.Ok(new OrderResult
            {
                OrderId = order.Id,
                Status = order.Status,
                CreatedAt = order.CreatedAt
            });
        }
        catch (Exception ex)
        {
            sw.Stop();
            _processingDuration.Record(sw.Elapsed.TotalMilliseconds);
            _ordersProcessed.Add(1, new("status", "failed"));

            logger.LogError(ex, "Failed to process order for customer {CustomerId}",
                request.CustomerId);

            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.RecordException(ex);

            return Results.StatusCode(500);
        }
    }

    public static async Task<IResult> GetStatus(int id, OrderDbContext db)
    {
        var order = await db.Orders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.Id == id);

        return order is null
            ? Results.NotFound()
            : Results.Ok(new OrderResult
            {
                OrderId = order.Id,
                Status = order.Status,
                CreatedAt = order.CreatedAt
            });
    }
}
```

---

## 5. Docker Compose — Adding Services to LGTM

Add the following services to the `docker-compose.yml` from Part 8:

```yaml
  # ── PostgreSQL ────────────────────────────────────────────
  postgres:
    image: postgres:16
    container_name: postgres
    environment:
      POSTGRES_DB: ordersdb
      POSTGRES_USER: orders
      POSTGRES_PASSWORD: orders_secret
    ports:
      - "5432:5432"
    volumes:
      - postgres-data:/var/lib/postgresql/data
    networks:
      - lgtm

  # ── API Gateway ───────────────────────────────────────────
  api-gateway:
    build:
      context: ./src/ApiGateway
      dockerfile: Dockerfile
    container_name: api-gateway
    ports:
      - "5000:8080"
    environment:
      - ASPNETCORE_ENVIRONMENT=Docker
      - Otel__Endpoint=http://otel-collector:4317
      - Services__WorkerService=http://worker-service:8081
    depends_on:
      - otel-collector
      - worker-service
    networks:
      - lgtm

  # ── Worker Service ────────────────────────────────────────
  worker-service:
    build:
      context: ./src/WorkerService
      dockerfile: Dockerfile
    container_name: worker-service
    ports:
      - "5001:8081"
    environment:
      - ASPNETCORE_ENVIRONMENT=Docker
      - ASPNETCORE_URLS=http://+:8081
      - Otel__Endpoint=http://otel-collector:4317
      - ConnectionStrings__OrdersDb=Host=postgres;Port=5432;Database=ordersdb;Username=orders;Password=orders_secret
    depends_on:
      - otel-collector
      - postgres
    networks:
      - lgtm

# Add to volumes section:
  postgres-data:
```

---

## 6. Tracing a Request Across Services

### What You See in Tempo

When you send `POST /api/orders`, the resulting trace shows:

```
Trace ID: 7a8b9c0d1e2f3a4b

ApiGateway: POST /api/orders                              ██████████████████████ 280ms
├── ApiGateway: RouteOrderToWorker                        █████████████████████ 270ms
│   └── HTTP POST worker-service:8081/api/process         ████████████████████ 260ms
│       └── WorkerService: POST /api/process              ███████████████████ 250ms
│           ├── WorkerService: ValidateBusinessRules      ██ 35ms
│           ├── WorkerService: CalculatePricing           █ 5ms
│           └── WorkerService: db.Orders.Add (EF Core)    ████ 85ms
│               └── PostgreSQL: INSERT INTO orders...     ███ 70ms
```

### Key Observations

1. **Trace ID is shared** — the same trace spans both services because HttpClient instrumentation injected the `traceparent` header
2. **Parent-child relationships are correct** — each span knows its parent, creating the tree
3. **Timing is captured** — you can see that the DB insert took 70ms of the 250ms total worker processing time
4. **Custom business spans** — `ValidateBusinessRules` and `CalculatePricing` give you business-level visibility
5. **EF Core auto-instrumented** — database queries appear as spans without any manual instrumentation

### What You See in Loki

Query: `{service_name=~"ApiGateway|WorkerService"} | json | traceId = "7a8b9c0d1e2f3a4b"`

```
14:23:45.001 [ApiGateway] INFO  Received order request from customer C-456 with 3 items
14:23:45.012 [WorkerService] INFO  Validating business rules for customer C-456
14:23:45.050 [WorkerService] INFO  Calculated pricing: Subtotal=149.99, Tax=12.00, Total=161.99
14:23:45.135 [WorkerService] INFO  Order 42 persisted to database
14:23:45.140 [ApiGateway] INFO  Order 42 created successfully
```

All logs share the same `traceId` — the correlation was automatic.

### What You See in Prometheus

```promql
# Gateway order rate
rate(gateway_orders_received_total[5m])

# Worker processing P99 time
histogram_quantile(0.99, rate(worker_orders_processing_duration_ms_bucket[5m]))

# Worker success vs failure rate
sum by (status) (rate(worker_orders_processed_total[5m]))
```

---

## 7. Building a Grafana Dashboard

Create a dashboard with these panels for the complete system view:

| Panel | Type | Query | Purpose |
|---|---|---|---|
| Request Rate | Time Series | `rate(http_server_request_duration_seconds_count{service_name="ApiGateway"}[5m])` | Traffic volume |
| Error Rate | Stat | Error rate PromQL from Part 5 | Current health |
| P99 Latency | Time Series | `histogram_quantile(0.99, ...)` for both services | Performance |
| Orders Created | Counter | `increase(worker_orders_processed_total{status="success"}[1h])` | Business KPI |
| Recent Errors | Logs | `{service_name=~".+"} \|= "error"` | Latest errors |
| Service Map | Node Graph | Tempo service graph | Architecture view |

---

## Reflection Questions

### Question 1
You notice that traces show the ApiGateway span but not the WorkerService spans — the trace breaks at the HTTP call boundary. What is the most likely cause, and how do you debug it?

### Question 2
The `ValidateBusinessRules` custom span takes 35ms per the trace, but your team suspects the actual business logic takes much less time and the overhead is from span creation. How do you measure the true instrumentation overhead? When would the overhead matter?

### Question 3
Your team adds a third service (NotificationService) that sends emails after order creation. How would you modify the architecture to ensure the notification's telemetry is part of the same trace without making the notification synchronous?

---

## ✅ Part 10 Complete

You have built:
- **A real multi-service system** — API Gateway + Worker Service + PostgreSQL
- **Shared telemetry setup** — reusable extension method for consistent OTel configuration
- **Cross-service tracing** — a single trace spanning two services and a database
- **Correlated logs** — all services' logs linked by Trace ID
- **Business metrics** — custom counters and histograms alongside auto-instrumented metrics
- **Docker Compose integration** — services running alongside the LGTM stack

Next: **Part 11 — Production Setup**
