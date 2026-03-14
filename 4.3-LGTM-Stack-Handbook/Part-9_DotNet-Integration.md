# Part 9 — Integrating with .NET

> *"The best instrumentation is the one you forget you added. OpenTelemetry in .NET is designed to be invisible in your business logic and powerful in your operations."*

---

## 1. The Integration Goal

By the end of this part, you will have a .NET 8 Web API that:
- Exports **structured logs** to Loki (with Trace IDs automatically attached)
- Exports **metrics** to Prometheus (request rates, latencies, custom business metrics)
- Exports **distributed traces** to Tempo (HTTP requests, database queries, custom spans)
- Can be explored in **Grafana** with full cross-signal correlation

All using the LGTM stack from Part 8.

---

## 2. Required NuGet Packages

```xml
<!-- OpenTelemetry Core -->
<PackageReference Include="OpenTelemetry.Extensions.Hosting" Version="1.10.0" />

<!-- Traces -->
<PackageReference Include="OpenTelemetry.Instrumentation.AspNetCore" Version="1.10.1" />
<PackageReference Include="OpenTelemetry.Instrumentation.Http" Version="1.10.1" />
<PackageReference Include="OpenTelemetry.Instrumentation.EntityFrameworkCore" Version="1.0.0-beta.12" />

<!-- Metrics -->
<PackageReference Include="OpenTelemetry.Instrumentation.Runtime" Version="1.10.0" />
<PackageReference Include="OpenTelemetry.Instrumentation.Process" Version="0.5.0-beta.6" />

<!-- Exporters -->
<PackageReference Include="OpenTelemetry.Exporter.OpenTelemetryProtocol" Version="1.10.0" />

<!-- Optional: Prometheus scrape endpoint (if using pull model for metrics) -->
<PackageReference Include="OpenTelemetry.Exporter.Prometheus.AspNetCore" Version="1.10.0-rc.1" />
```

Install via CLI:

```bash
dotnet add package OpenTelemetry.Extensions.Hosting
dotnet add package OpenTelemetry.Instrumentation.AspNetCore
dotnet add package OpenTelemetry.Instrumentation.Http
dotnet add package OpenTelemetry.Instrumentation.EntityFrameworkCore
dotnet add package OpenTelemetry.Instrumentation.Runtime
dotnet add package OpenTelemetry.Exporter.OpenTelemetryProtocol
```

---

## 3. The Complete Setup — Program.cs

```csharp
using System.Diagnostics;
using System.Diagnostics.Metrics;
using OpenTelemetry;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

var builder = WebApplication.CreateBuilder(args);

// ──────────────────────────────────────────────────────────
// Define the service resource (who is this service?)
// ──────────────────────────────────────────────────────────
var serviceName = "OrderService";
var serviceVersion = "1.0.0";

Action<ResourceBuilder> configureResource = r => r
    .AddService(
        serviceName: serviceName,
        serviceVersion: serviceVersion,
        serviceInstanceId: Environment.MachineName)
    .AddAttributes(new Dictionary<string, object>
    {
        ["deployment.environment"] = builder.Environment.EnvironmentName
    });

// ──────────────────────────────────────────────────────────
// Configure OpenTelemetry
// ──────────────────────────────────────────────────────────
builder.Services.AddOpenTelemetry()
    .ConfigureResource(configureResource)

    // ── Traces ─────────────────────────────────────────────
    .WithTracing(tracing =>
    {
        tracing
            // Auto-instrumentation
            .AddAspNetCoreInstrumentation(options =>
            {
                // Filter out health check and metrics endpoints
                options.Filter = httpContext =>
                    !httpContext.Request.Path.StartsWithSegments("/health") &&
                    !httpContext.Request.Path.StartsWithSegments("/metrics") &&
                    !httpContext.Request.Path.StartsWithSegments("/ready");

                // Record exceptions as span events
                options.RecordException = true;
            })
            .AddHttpClientInstrumentation(options =>
            {
                // Record the request/response body sizes as attributes
                options.RecordException = true;
            })
            .AddEntityFrameworkCoreInstrumentation(options =>
            {
                options.SetDbStatementForText = true;  // Include SQL in spans
            })

            // Custom activity sources (your business logic)
            .AddSource("OrderService.*")

            // Export to OTel Collector via OTLP
            .AddOtlpExporter(options =>
            {
                options.Endpoint = new Uri(
                    builder.Configuration["Otel:Endpoint"] ?? "http://localhost:4317");
            });
    })

    // ── Metrics ────────────────────────────────────────────
    .WithMetrics(metrics =>
    {
        metrics
            // Auto-instrumentation
            .AddAspNetCoreInstrumentation()
            .AddHttpClientInstrumentation()
            .AddRuntimeInstrumentation()

            // Custom meters (your business metrics)
            .AddMeter("OrderService")

            // Export to OTel Collector via OTLP
            .AddOtlpExporter(options =>
            {
                options.Endpoint = new Uri(
                    builder.Configuration["Otel:Endpoint"] ?? "http://localhost:4317");
            });
    });

// ── Logs ──────────────────────────────────────────────────
builder.Logging.AddOpenTelemetry(logging =>
{
    logging
        .SetResourceBuilder(ResourceBuilder.CreateDefault().AddService(serviceName))
        .AddOtlpExporter(options =>
        {
            options.Endpoint = new Uri(
                builder.Configuration["Otel:Endpoint"] ?? "http://localhost:4317");
        });

    // Include formatted messages (not just structured data)
    logging.IncludeFormattedMessage = true;
    logging.IncludeScopes = true;
});

// ── Other Services ────────────────────────────────────────
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddHttpClient();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();
app.MapControllers();
app.MapGet("/health", () => Results.Ok("healthy"));

app.Run();
```

### What Each Section Does

| Section | Purpose |
|---|---|
| `ConfigureResource` | Tells all telemetry "I am OrderService v1.0.0 running on host X in environment Y" |
| `WithTracing` | Captures distributed traces — incoming HTTP, outgoing HTTP, EF Core queries, custom spans |
| `WithMetrics` | Captures metrics — request rates, latencies, runtime stats (GC, threads), custom counters |
| `AddOpenTelemetry` (logging) | Bridges ILogger to OTel, adds TraceId/SpanId to every log entry, exports via OTLP |
| `AddOtlpExporter` | Sends everything to the OTel Collector at `http://localhost:4317` |

---

## 4. Adding Custom Logs

Your existing `ILogger` calls work as-is. The OTel bridge automatically enriches them:

```csharp
public class OrdersController : ControllerBase
{
    private readonly ILogger<OrdersController> _logger;

    public OrdersController(ILogger<OrdersController> logger)
    {
        _logger = logger;
    }

    [HttpPost]
    public async Task<IActionResult> CreateOrder([FromBody] CreateOrderRequest request)
    {
        // Standard ILogger call — OTel automatically adds TraceId and SpanId
        _logger.LogInformation(
            "Creating order for customer {CustomerId}. Items: {ItemCount}, Total: {Total}",
            request.CustomerId,
            request.Items.Count,
            request.Total);

        try
        {
            var order = await _orderService.CreateAsync(request);

            _logger.LogInformation(
                "Order {OrderId} created successfully. PaymentMethod: {PaymentMethod}",
                order.Id,
                order.PaymentMethod);

            return CreatedAtAction(nameof(GetOrder), new { id = order.Id }, order);
        }
        catch (InsufficientInventoryException ex)
        {
            _logger.LogWarning(ex,
                "Insufficient inventory for order. CustomerId: {CustomerId}, " +
                "FailedItems: {@FailedItems}",
                request.CustomerId,
                ex.FailedItems);

            return Conflict(new { message = "Insufficient inventory", items = ex.FailedItems });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Unexpected error creating order for customer {CustomerId}",
                request.CustomerId);

            throw;
        }
    }
}
```

### What the Log Looks Like in Loki

When this log arrives in Loki (via OTel Collector), it will have:

```json
{
  "timestamp": "2024-03-14T10:23:45.123Z",
  "body": "Creating order for customer C-456. Items: 3, Total: 149.99",
  "severityText": "Information",
  "traceId": "abc123def456789...",
  "spanId": "1234567890abcdef",
  "attributes": {
    "CustomerId": "C-456",
    "ItemCount": 3,
    "Total": 149.99
  },
  "resource": {
    "service.name": "OrderService",
    "deployment.environment": "Development"
  }
}
```

**Key points:**
- `traceId` is automatically attached — you can click it in Grafana to jump to the trace in Tempo
- Structured parameters (`{CustomerId}`, `{ItemCount}`) are exported as attributes — you can filter/aggregate by them in LogQL
- The resource identifies the service — used as Loki labels for stream routing

---

## 5. Adding Custom Metrics

```csharp
public class OrderMetrics
{
    // Define a Meter that matches the .AddMeter("OrderService") registration
    private static readonly Meter _meter = new("OrderService", "1.0.0");

    // Counter — total events
    public static readonly Counter<long> OrdersCreated =
        _meter.CreateCounter<long>(
            "orders.created.total",
            unit: "orders",
            description: "Total number of orders created");

    public static readonly Counter<long> OrdersFailed =
        _meter.CreateCounter<long>(
            "orders.failed.total",
            unit: "orders",
            description: "Total number of failed order attempts");

    // Histogram — distribution of values
    public static readonly Histogram<double> OrderProcessingDuration =
        _meter.CreateHistogram<double>(
            "orders.processing.duration",
            unit: "ms",
            description: "Time taken to process an order");

    public static readonly Histogram<double> OrderAmount =
        _meter.CreateHistogram<double>(
            "orders.amount",
            unit: "USD",
            description: "Order amount distribution");

    // UpDownCounter — current state
    public static readonly UpDownCounter<int> OrdersInProgress =
        _meter.CreateUpDownCounter<int>(
            "orders.in_progress",
            unit: "orders",
            description: "Number of orders currently being processed");

    // Observable Gauge — read on demand
    private static int _queueDepth;
    public static void SetQueueDepth(int depth) => _queueDepth = depth;

    public static readonly ObservableGauge<int> QueueDepth =
        _meter.CreateObservableGauge<int>(
            "orders.queue.depth",
            () => _queueDepth,
            unit: "items",
            description: "Current order processing queue depth");
}
```

### Using the Metrics

```csharp
public class OrderService
{
    public async Task<Order> CreateAsync(CreateOrderRequest request)
    {
        OrderMetrics.OrdersInProgress.Add(1);
        var sw = Stopwatch.StartNew();

        try
        {
            var order = await ProcessOrder(request);

            // Record with dimensions (labels in Prometheus)
            OrderMetrics.OrdersCreated.Add(1,
                new("payment_method", request.PaymentMethod),
                new("region", request.Region),
                new("customer_tier", request.CustomerTier));

            OrderMetrics.OrderAmount.Record(order.Total,
                new("currency", "USD"),
                new("region", request.Region));

            return order;
        }
        catch (Exception)
        {
            OrderMetrics.OrdersFailed.Add(1,
                new("reason", "processing_error"));
            throw;
        }
        finally
        {
            sw.Stop();
            OrderMetrics.OrderProcessingDuration.Record(sw.Elapsed.TotalMilliseconds);
            OrderMetrics.OrdersInProgress.Add(-1);
        }
    }
}
```

### Querying These Metrics in Prometheus

```promql
# Order creation rate per second
rate(orders_created_total[5m])

# Order creation rate by payment method
sum by (payment_method) (rate(orders_created_total[5m]))

# P99 processing time
histogram_quantile(0.99, rate(orders_processing_duration_bucket[5m]))

# Average order amount
rate(orders_amount_sum[5m]) / rate(orders_amount_count[5m])

# Orders currently in progress
orders_in_progress
```

---

## 6. Adding Custom Traces

```csharp
public class OrderProcessingService
{
    // Define an ActivitySource matching the .AddSource("OrderService.*") pattern
    private static readonly ActivitySource _activitySource =
        new("OrderService.Processing", "1.0.0");

    private readonly ILogger<OrderProcessingService> _logger;
    private readonly IPaymentClient _paymentClient;
    private readonly IInventoryClient _inventoryClient;

    public async Task<Order> ProcessOrderAsync(CreateOrderRequest request)
    {
        // Create a custom span for the business operation
        using var activity = _activitySource.StartActivity(
            "ProcessOrder",
            ActivityKind.Internal);

        // Add business context as attributes (searchable in TraceQL)
        activity?.SetTag("order.customer_id", request.CustomerId);
        activity?.SetTag("order.item_count", request.Items.Count);
        activity?.SetTag("order.total", request.Total);
        activity?.SetTag("order.payment_method", request.PaymentMethod);

        // Step 1: Validate inventory
        activity?.AddEvent(new ActivityEvent("InventoryCheckStarted"));
        var inventoryResult = await CheckInventory(request.Items);
        activity?.AddEvent(new ActivityEvent("InventoryCheckCompleted",
            tags: new ActivityTagsCollection
            {
                { "inventory.all_available", inventoryResult.AllAvailable }
            }));

        if (!inventoryResult.AllAvailable)
        {
            activity?.SetStatus(ActivityStatusCode.Error, "Insufficient inventory");
            throw new InsufficientInventoryException(inventoryResult.UnavailableItems);
        }

        // Step 2: Process payment
        var paymentResult = await ProcessPayment(request);
        activity?.SetTag("payment.transaction_id", paymentResult.TransactionId);
        activity?.SetTag("payment.status", paymentResult.Status);

        // Step 3: Create order record
        var order = await CreateOrderRecord(request, paymentResult);
        activity?.SetTag("order.id", order.Id);
        activity?.SetStatus(ActivityStatusCode.Ok);

        return order;
    }

    private async Task<InventoryResult> CheckInventory(List<OrderItem> items)
    {
        // This creates a CHILD span under "ProcessOrder"
        using var activity = _activitySource.StartActivity(
            "CheckInventory",
            ActivityKind.Internal);

        activity?.SetTag("inventory.items_to_check", items.Count);

        // HttpClient call here will create ANOTHER child span automatically
        // (from AddHttpClientInstrumentation)
        return await _inventoryClient.CheckAsync(items);
    }

    private async Task<PaymentResult> ProcessPayment(CreateOrderRequest request)
    {
        using var activity = _activitySource.StartActivity(
            "ProcessPayment",
            ActivityKind.Internal);

        activity?.SetTag("payment.amount", request.Total);
        activity?.SetTag("payment.method", request.PaymentMethod);

        return await _paymentClient.ChargeAsync(
            request.CustomerId,
            request.Total,
            request.PaymentMethod);
    }
}
```

### The Resulting Trace in Tempo

```
OrderService: POST /api/orders                               ████████████████ 350ms
├── OrderService: ProcessOrder                                ███████████████ 330ms
│   ├── OrderService: CheckInventory                          ████ 85ms
│   │   └── HTTP GET inventory-service/api/stock/check        ███ 75ms
│   ├── OrderService: ProcessPayment                          ████████ 180ms
│   │   └── HTTP POST payment-service/api/payments            ███████ 165ms
│   └── OrderService: Database INSERT (EF Core)               ██ 45ms
```

Every span has the attributes you set — searchable in TraceQL:

```traceql
# Find traces for a specific customer
{ span.order.customer_id = "C-456" }

# Find traces where payment was credit card and over $100
{ span.order.payment_method = "credit_card" && span.order.total > 100 }

# Find traces where inventory check failed
{ name = "CheckInventory" && status = error }
```

---

## 7. Viewing in Grafana

### Viewing Logs (Loki)

1. Open Grafana → **Explore** → select **Loki**
2. Run: `{service_name="OrderService"}`
3. You see all logs from OrderService
4. Notice the **TraceID** field — click it to jump to the trace in Tempo

### Viewing Metrics (Prometheus)

1. Open Grafana → **Explore** → select **Prometheus**
2. Run: `rate(http_server_request_duration_seconds_count{service_name="OrderService"}[5m])`
3. You see the request rate graph
4. Add more panels: error rate, P99 latency, custom `orders_created_total`

### Viewing Traces (Tempo)

1. Open Grafana → **Explore** → select **Tempo**
2. Use **Search** tab → filter by service name: `OrderService`
3. Click a trace → see the full waterfall view
4. Click a span → see attributes, events, and correlated logs

### The Correlation Workflow

1. **Start at Metrics**: See a spike in error rate on Prometheus dashboard
2. **Jump to Traces**: Click an exemplar point → opens the specific trace in Tempo
3. **Drill into Span**: See which operation failed and how long it took
4. **See the Logs**: Click "Logs for this span" → Loki shows the exact error message/stack trace

This workflow is what makes the LGTM stack worth the setup effort.

---

## 8. Configuration via appsettings.json

```json
{
  "Otel": {
    "Endpoint": "http://localhost:4317"
  },
  "Logging": {
    "LogLevel": {
      "Default": "Information",
      "Microsoft.AspNetCore": "Warning",
      "Microsoft.EntityFrameworkCore": "Warning"
    }
  }
}
```

For Docker Compose, override via environment variable:

```yaml
# docker-compose.yml (your .NET service)
services:
  order-service:
    build: ./src/OrderService
    environment:
      - OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-collector:4317
      - OTEL_SERVICE_NAME=OrderService
      - ASPNETCORE_ENVIRONMENT=Docker
    networks:
      - lgtm
```

---

## Reflection Questions

### Question 1
You have added OpenTelemetry to your .NET service, but traces show up in Tempo without your custom spans (only HTTP and EF Core spans appear). Your `ProcessOrder` method has `ActivitySource.StartActivity` calls. What is the most likely issue, and how do you fix it?

### Question 2
A teammate adds `request.Body` as a span attribute for debugging. Explain three problems with this approach (think security, cardinality, and performance) and what they should do instead.

### Question 3
Your metrics show `orders_created_total` incrementing correctly, but when you create a Grafana dashboard panel with `orders_created_total`, the graph shows an ever-increasing line rather than a rate. What is wrong with the query, and how do you fix it?

---

## ✅ Part 9 Complete

You now know how to:
- **Add OTel packages** — the correct NuGet packages for .NET 8
- **Configure Program.cs** — complete setup for traces, metrics, and logs
- **Write structured logs** — ILogger calls that export to Loki with trace correlation
- **Create custom metrics** — counters, histograms, gauges with business dimensions
- **Add custom traces** — ActivitySource/Activity for business logic spans
- **View in Grafana** — explore logs, metrics, and traces with cross-signal correlation
- **Configure for Docker** — environment variables for containerized deployment

Next: **Part 10 — Real Microservice Example**
