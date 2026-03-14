# Part 6 — OpenTelemetry Deep Dive

> *"OpenTelemetry is the TCP/IP of observability. It defines the protocol, not the destination. Instrument once, export anywhere."*

---

## 1. What OpenTelemetry Actually Is

### The Problem It Solves

Before OpenTelemetry, every observability vendor had its own SDK:

```
# To send traces to Jaeger:
Install Jaeger.Client, use Jaeger's API

# To send traces to Zipkin:
Install Zipkin.Client, use Zipkin's API

# To send metrics to Datadog:
Install Datadog.StatsD, use Datadog's API

# To send logs to Splunk:
Install Splunk.Client, use Splunk's API
```

Switching vendors meant rewriting instrumentation code across every service. Vendor lock-in was not a business decision — it was an engineering constraint.

### OpenTelemetry's Answer

OpenTelemetry (OTel) provides:

1. **A single API** for creating traces, metrics, and logs — your code calls this API, not a vendor SDK
2. **A single SDK** that processes telemetry and exports it — configurable at startup, not in business logic
3. **A single protocol (OTLP)** for transmitting telemetry — all vendors accept OTLP
4. **A Collector** that receives, processes, and routes telemetry — the traffic controller
5. **Semantic Conventions** that standardize attribute names — `http.request.method`, not `httpMethod` vs `http_method` vs `method`

### The .NET Advantage

.NET has a unique relationship with OpenTelemetry. Microsoft designed .NET's `System.Diagnostics` APIs to align with OTel concepts:

| OTel Concept | .NET API | Namespace |
|---|---|---|
| Span | `Activity` | `System.Diagnostics` |
| Tracer | `ActivitySource` | `System.Diagnostics` |
| Meter | `Meter` | `System.Diagnostics.Metrics` |
| Counter | `Counter<T>` | `System.Diagnostics.Metrics` |
| Histogram | `Histogram<T>` | `System.Diagnostics.Metrics` |
| Log Record | `ILogger` | `Microsoft.Extensions.Logging` |

This means **you are already using OTel-compatible APIs** if you use modern .NET. The OpenTelemetry .NET SDK does not replace your APIs — it plugs into them and exports the data they generate.

---

## 2. The Three Signals in Depth

### Traces: Activities and Sources

In .NET, a trace is composed of `Activity` objects:

```csharp
// Define an ActivitySource (equivalent to OTel's Tracer)
private static readonly ActivitySource _activitySource =
    new("OrderService.Processing", "1.0.0");

public async Task<Order> ProcessOrderAsync(CreateOrderRequest request)
{
    // Start a new activity (equivalent to OTel's Span)
    using var activity = _activitySource.StartActivity("ProcessOrder");

    // Add attributes (equivalent to OTel's Span Attributes)
    activity?.SetTag("order.customer_id", request.CustomerId);
    activity?.SetTag("order.item_count", request.Items.Count);

    // Add events (equivalent to OTel's Span Events)
    activity?.AddEvent(new ActivityEvent("ValidationStarted"));

    var order = await ValidateAndCreateOrder(request);

    activity?.AddEvent(new ActivityEvent("OrderCreated",
        tags: new ActivityTagsCollection { { "order.id", order.Id } }));

    // Set status
    activity?.SetStatus(ActivityStatusCode.Ok);

    return order;
}
```

**Key concepts:**

- `ActivitySource` is a factory for creating activities. Each logical component has its own source: `"OrderService.Processing"`, `"PaymentService.Charging"`, etc.
- `Activity` represents one unit of work (one span). The `using` statement ensures the span is ended when the block completes.
- `SetTag` adds key-value attributes that are searchable in Tempo via TraceQL.
- `AddEvent` adds timestamped events within the span — useful for marking milestones.
- Child spans are created automatically when you start a new activity while one is already active.

### Metrics: Meters and Instruments

```csharp
// Define a Meter (groups related instruments)
private static readonly Meter _meter = new("OrderService", "1.0.0");

// Counter — monotonically increasing value
private static readonly Counter<long> _ordersCreated =
    _meter.CreateCounter<long>("orders.created", "orders", "Total orders created");

// Histogram — distribution of values
private static readonly Histogram<double> _orderProcessingTime =
    _meter.CreateHistogram<double>("order.processing.duration", "ms", "Order processing time");

// UpDownCounter — value that can increase or decrease
private static readonly UpDownCounter<int> _activeOrders =
    _meter.CreateUpDownCounter<int>("orders.active", "orders", "Currently processing orders");

// ObservableGauge — value read on demand
private static readonly ObservableGauge<int> _queueDepth =
    _meter.CreateObservableGauge<int>("order.queue.depth", () => _queue.Count);

public async Task<Order> ProcessOrderAsync(CreateOrderRequest request)
{
    _activeOrders.Add(1);
    var sw = Stopwatch.StartNew();

    try
    {
        var order = await CreateOrder(request);
        _ordersCreated.Add(1,
            new("payment_method", request.PaymentMethod),
            new("region", request.Region));
        return order;
    }
    finally
    {
        sw.Stop();
        _orderProcessingTime.Record(sw.Elapsed.TotalMilliseconds);
        _activeOrders.Add(-1);
    }
}
```

**Instrument selection guide:**

| Instrument | When to Use | Example |
|---|---|---|
| `Counter<T>` | Something happened, count it | Requests processed, orders created, errors |
| `Histogram<T>` | Something happened, measure its magnitude | Response time, payload size, batch size |
| `UpDownCounter<T>` | Track current count of something | Active connections, in-flight requests |
| `ObservableGauge<T>` | Report current state on demand | Queue depth, memory usage, pool size |

### Logs: ILogger Bridge

OpenTelemetry bridges .NET's `ILogger` to its log pipeline:

```csharp
// Standard ILogger usage — no OTel-specific code
_logger.LogInformation("Order {OrderId} created for customer {CustomerId}. Amount: {Amount}",
    order.Id, order.CustomerId, order.Amount);

_logger.LogError(ex, "Failed to process payment for order {OrderId}", order.Id);
```

When OpenTelemetry is configured, these log calls:
1. Are intercepted by the OTel log bridge
2. Automatically enriched with the current `TraceId` and `SpanId`
3. Exported via OTLP alongside traces and metrics

**The critical point**: You do not change your logging code. You keep using `ILogger`. OTel just adds correlation context and exports the logs.

---

## 3. Auto-Instrumentation

### What Gets Instrumented Automatically

One of OTel's most powerful features is **auto-instrumentation** — libraries that automatically create spans and metrics for common frameworks without any code changes:

```csharp
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing =>
    {
        tracing
            .AddAspNetCoreInstrumentation()    // Incoming HTTP requests
            .AddHttpClientInstrumentation()     // Outgoing HTTP calls
            .AddEntityFrameworkCoreInstrumentation()  // EF Core queries
            .AddGrpcClientInstrumentation()     // gRPC calls
            .AddSqlClientInstrumentation()      // SQL queries
            .AddMassTransitInstrumentation();    // MassTransit messaging
    });
```

**ASP.NET Core instrumentation** automatically creates a span for every incoming HTTP request with attributes:
- `http.request.method` (GET, POST, etc.)
- `url.path` (/orders, /payments)
- `http.response.status_code` (200, 500)
- `server.address`, `server.port`
- Timing (start, duration)

**HttpClient instrumentation** automatically creates child spans for every outgoing HTTP call and injects the `traceparent` header for context propagation.

**EF Core instrumentation** creates spans for database queries with:
- `db.system` (postgresql, sqlserver)
- `db.statement` (the SQL query text, optionally)
- `db.name` (database name)
- Query timing

### What You SHOULD Instrument Manually

Auto-instrumentation covers the boundaries (HTTP, DB, messaging). But your business logic — the part only you understand — needs manual instrumentation:

```csharp
// The framework instruments the HTTP request and DB call automatically.
// But only YOU know the business context.

using var activity = _activitySource.StartActivity("ProcessLoyaltyRewards");
activity?.SetTag("loyalty.customer_tier", customer.Tier);
activity?.SetTag("loyalty.points_earned", pointsEarned);
activity?.SetTag("loyalty.promotion_applied", promotionId);

// Now when you see this span in Tempo, you know the business context,
// not just the technical operations.
```

**Rule of thumb**: Auto-instrument the infrastructure. Manually instrument the business logic.

---

## 4. The OpenTelemetry Collector

### Why the Collector Exists

The Collector is a standalone binary that sits between your applications and your backends:

```
┌─────────────────────────────────────────────────────┐
│              OPENTELEMETRY COLLECTOR                  │
│                                                       │
│  ┌───────────┐   ┌───────────┐   ┌───────────┐      │
│  │ Receivers │   │ Processors│   │ Exporters │      │
│  │           │──►│           │──►│           │      │
│  │ OTLP      │   │ Batch     │   │ OTLP      │      │
│  │ Jaeger    │   │ Filter    │   │ Prometheus │      │
│  │ Zipkin    │   │ Attributes│   │ Loki       │      │
│  │ Prometheus│   │ Sampling  │   │ Jaeger     │      │
│  │ Kafka     │   │ Transform │   │ Kafka      │      │
│  └───────────┘   └───────────┘   └───────────┘      │
│                                                       │
│        Pipelines connect receivers → processors       │
│                          → exporters                  │
└─────────────────────────────────────────────────────┘
```

### The Three-Stage Pipeline

**Receivers** accept telemetry data in various formats:
- `otlp` — the standard OpenTelemetry Protocol (gRPC and HTTP)
- `jaeger` — Jaeger's native format
- `prometheus` — Prometheus scrape format
- `kafka` — read from Kafka topics

**Processors** transform telemetry in flight:
- `batch` — group data points into batches for efficient export
- `filter` — drop telemetry that matches conditions (e.g., health check spans)
- `attributes` — add, modify, or remove attributes
- `tail_sampling` — keep only interesting traces (errors, slow requests)
- `resource` — add resource attributes (service name, environment)
- `memory_limiter` — prevent the Collector from using too much memory

**Exporters** send telemetry to backends:
- `otlp` — send via OTLP to any OTel-compatible backend (Tempo)
- `prometheusremotewrite` — push metrics to Prometheus
- `loki` — push logs to Loki
- `debug` — print telemetry to stdout (development only)

### A Complete Collector Configuration for LGTM

```yaml
# otel-collector-config.yaml

receivers:
  otlp:
    protocols:
      grpc:
        endpoint: 0.0.0.0:4317
      http:
        endpoint: 0.0.0.0:4318

processors:
  batch:
    timeout: 5s
    send_batch_size: 1024

  memory_limiter:
    check_interval: 1s
    limit_mib: 512
    spike_limit_mib: 128

  resource:
    attributes:
      - key: deployment.environment
        value: production
        action: upsert

  filter/health:
    traces:
      span:
        - 'attributes["http.route"] == "/health"'
        - 'attributes["http.route"] == "/ready"'

  attributes/loki:
    actions:
      - key: level
        action: upsert
        from_attribute: severity_text
      - key: service
        action: upsert
        from_attribute: service.name

exporters:
  otlp/tempo:
    endpoint: tempo:4317
    tls:
      insecure: true

  prometheusremotewrite:
    endpoint: http://prometheus:9090/api/v1/write
    resource_to_telemetry_conversion:
      enabled: true

  loki:
    endpoint: http://loki:3100/loki/api/v1/push
    default_labels_enabled:
      exporter: false
      job: true

  debug:
    verbosity: basic

service:
  pipelines:
    traces:
      receivers: [otlp]
      processors: [memory_limiter, filter/health, batch]
      exporters: [otlp/tempo]

    metrics:
      receivers: [otlp]
      processors: [memory_limiter, batch]
      exporters: [prometheusremotewrite]

    logs:
      receivers: [otlp]
      processors: [memory_limiter, attributes/loki, batch]
      exporters: [loki]
```

### Pipeline Architecture

Each signal type (traces, metrics, logs) has its own pipeline:

```
TRACES:   otlp receiver → memory_limiter → filter/health → batch → otlp/tempo exporter
METRICS:  otlp receiver → memory_limiter → batch → prometheusremotewrite exporter
LOGS:     otlp receiver → memory_limiter → attributes/loki → batch → loki exporter
```

This separation means you can process each signal type differently — drop health check traces but keep all metrics, add Loki-specific attributes to logs but not traces, etc.

### Collector Deployment Patterns

**Agent mode**: One Collector per node/pod (DaemonSet in Kubernetes). Receives telemetry from local applications. Lightweight, handles batching and basic processing.

**Gateway mode**: A centralized Collector cluster that receives telemetry from agents or directly from applications. Handles heavy processing (tail sampling, enrichment) and exports to backends.

**Combined**: Agent collectors on each node forward to a gateway collector cluster.

```
Agent Pattern (simple):
  App → Collector (sidecar/DaemonSet) → Backends

Gateway Pattern (scalable):
  App → Collector Agent → Collector Gateway → Backends

Direct (simplest, for small setups):
  App → Backends (no Collector)
```

For local development (Parts 8–10), we use the direct-to-Collector pattern. For production (Part 11), we use the agent + gateway pattern.

---

## 5. Semantic Conventions

### Why Naming Matters

Without conventions, every team invents its own attribute names:

```
Team A: http_method, http_status, http_url
Team B: request.method, response.code, request.path
Team C: httpMethod, statusCode, endpoint
```

Dashboards, alerts, and queries break when attribute names are inconsistent. You cannot build a universal "HTTP latency by status code" dashboard if every service names the status code differently.

### OTel Semantic Conventions

OpenTelemetry defines standardized attribute names for common operations:

**HTTP Server:**
- `http.request.method` — GET, POST, PUT, DELETE
- `url.path` — /orders, /payments
- `http.response.status_code` — 200, 404, 500
- `server.address` — hostname
- `http.route` — /orders/{id} (the route template, not the actual path)

**HTTP Client:**
- `http.request.method` — method of the outgoing request
- `url.full` — full URL of the target
- `server.address` — target hostname
- `http.response.status_code` — response status

**Database:**
- `db.system` — postgresql, mysql, redis
- `db.name` — database name
- `db.statement` — SQL query (optional, can be sensitive)
- `db.operation` — SELECT, INSERT, UPDATE

**Messaging:**
- `messaging.system` — rabbitmq, kafka
- `messaging.operation` — publish, receive, process
- `messaging.destination.name` — queue or topic name

**Resource Attributes (describe the service itself):**
- `service.name` — OrderService
- `service.version` — 1.2.3
- `deployment.environment` — production
- `host.name` — pod-xyz-123

Auto-instrumentation libraries use these conventions automatically. When you build custom instrumentation, follow the same conventions for consistency.

---

## 6. Configuring OTel in .NET — The Complete Picture

### The Registration Pattern

```csharp
// Program.cs — complete OTel configuration
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenTelemetry()
    // Resource: describes this service
    .ConfigureResource(resource => resource
        .AddService(
            serviceName: "OrderService",
            serviceVersion: "1.0.0",
            serviceInstanceId: Environment.MachineName)
        .AddAttributes(new Dictionary<string, object>
        {
            ["deployment.environment"] = builder.Environment.EnvironmentName
        }))

    // Traces
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation(options =>
        {
            options.Filter = httpContext =>
                !httpContext.Request.Path.StartsWithSegments("/health");
            options.RecordException = true;
        })
        .AddHttpClientInstrumentation()
        .AddEntityFrameworkCoreInstrumentation()
        .AddSource("OrderService.*")  // Listen to custom ActivitySources
        .AddOtlpExporter(options =>
        {
            options.Endpoint = new Uri("http://otel-collector:4317");
        }))

    // Metrics
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddRuntimeInstrumentation()
        .AddMeter("OrderService")  // Listen to custom Meters
        .AddOtlpExporter(options =>
        {
            options.Endpoint = new Uri("http://otel-collector:4317");
        }))

    // Logs
    .WithLogging(logging => logging
        .AddOtlpExporter(options =>
        {
            options.Endpoint = new Uri("http://otel-collector:4317");
        }));
```

### What Happens At Runtime

1. **HTTP request arrives** → ASP.NET Core instrumentation creates a root span (Activity)
2. **Your code runs** → custom ActivitySources create child spans, Meters record metrics, ILogger emits logs
3. **HTTP client calls** → HttpClient instrumentation creates child spans and injects `traceparent` headers
4. **EF Core queries** → EF instrumentation creates spans with SQL details
5. **All telemetry** → the OTel SDK batches and exports via OTLP to the Collector
6. **The Collector** → routes traces to Tempo, metrics to Prometheus, logs to Loki
7. **Grafana** → queries all three backends, enabling cross-signal correlation

---

## Reflection Questions

### Question 1
Explain the difference between the OpenTelemetry API and SDK. Why does OTel separate them? What happens if a library uses the OTel API but the hosting application has not installed the SDK?

### Question 2
Your team has 20 microservices. A senior engineer proposes sending telemetry directly from each service to Loki/Prometheus/Tempo, skipping the Collector. List three operational problems this would cause and explain how the Collector solves each.

### Question 3
You notice that your traces show HTTP requests and database calls but no spans for your business logic (e.g., "CalculateDiscount", "ValidateInventory"). What is missing from your instrumentation, and how would you add it?

### Question 4
A team member adds `customer.email` as a span attribute for debugging. Explain why this is problematic and what semantic convention or practice should guide attribute selection.

---

## ✅ Part 6 Complete

You now understand:
- **OpenTelemetry's purpose** — vendor-neutral instrumentation standard
- **.NET's native alignment** — Activity, Meter, and ILogger are OTel-compatible
- **Three signals** — how traces, metrics, and logs are created in .NET code
- **Auto-instrumentation** — what's covered automatically and what needs manual spans
- **The Collector** — receivers, processors, exporters, pipeline architecture
- **Semantic conventions** — standardized attribute names for interoperability
- **Complete .NET configuration** — registration pattern for traces, metrics, and logs

Next: **Part 7 — Architecture View**
