# Section 4: Observability — Deep Dive Questions

> **Part 4 of 4** — Observability, Monitoring & Logging in .NET (AWS) Distributed Systems  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

### Deep Dive (Q36–Q40)
36. [Complete Distributed Trace Lifecycle](#q36-complete-distributed-trace-lifecycle)
37. [Custom Observability Middleware](#q37-custom-observability-middleware)
38. [Circuit Breaker Observability with Polly](#q38-circuit-breaker-observability-with-polly)
39. [Centralized Exception Tracking & Classification](#q39-centralized-exception-tracking--classification)
40. [OpenTelemetry Collector Pipeline Architecture](#q40-opentelemetry-collector-pipeline-architecture)

---

## Q36: Complete Distributed Trace Lifecycle

**🔬 Deep Dive**

### Step-by-Step Lifecycle

**Step 1 - Request Arrives at ALB:**
The ALB receives an HTTP request. If X-Ray tracing is enabled on the ALB, it generates an X-Ray trace ID and adds the `X-Amzn-Trace-Id` header to the request forwarded to the target.

**Step 2 - ASP.NET Core Receives the Request:**
The Kestrel server receives the request. The ASP.NET Core hosting layer creates a `System.Diagnostics.Activity`. If a `traceparent` header (W3C) or `X-Amzn-Trace-Id` header (X-Ray) is present, the Activity is created as a **child** of that context. Otherwise, a new **root** Activity is created with a new TraceId.
OpenTelemetry's ASP.NET Core instrumentation hooks into this and enriches it with `http.method`, `http.route`, `http.status_code`.

**Step 3 - Application Code Executes:**
The request passes through middleware and reaches the controller. If the application creates custom spans via `ActivitySource.StartActivity()`, these become child spans. Each child Activity inherits the TraceId from the parent and gets its ownSpanId.

**Step 4 - Downstream HTTP Call:**
When using `HttpClient` to call another service, OpenTelemetry's instrumentation creates a new child Activity. It injects the trace context into the outgoing HTTP request headers (`traceparent` and `tracestate`).

**Step 5 - Downstream Service Receives:**
The downstream service extracts the trace context. It creates a new Activity as a child of the propagated context (Same TraceId, new SpanId, ParentSpanId links back).

**Step 6 - Database Call:**
OpenTelemetry's SqlClient or Entity Framework instrumentation creates a child Activity for the database query. It captures `db.system`, `db.name`, `db.statement`, and duration.

**Step 7 - Span Completion and Export:**
As each Activity completes (disposal), OpenTelemetry's BatchActivityExportProcessor captures it.
*   **OTLP exporter:** Serializes to OTLP protobuf and sends to ADOT Collector (gRPC/HTTP).
*   **X-Ray SDK:** Sends segments over UDP to the X-Ray daemon.

**Step 8 - ADOT Collector Processing:**
The Collector receives spans, runs them through processors (batch, tail sampling, filtering), and exports them to X-Ray via the `awsxray` exporter. The exporter converts the OTel Root span to an X-Ray Segment, and Client spans to Subsegments.

**Step 9 - X-Ray Assembly:**
X-Ray receives segments from multiple services. It assembles them into a complete trace using the shared TraceId and computes the service graph.

**Step 10 - Visualization:**
The X-Ray console displays the trace as a waterfall view showing the timing of each span and the service map topology.

### Visual Flow
```
1. Request arrives at ALB
   └─ ALB generates X-Amzn-Trace-Id header

2. ASP.NET Core receives request
   └─ Kestrel → hosting layer creates Activity
   └─ OTel enriches: http.method, http.route

3. Application code executes
   └─ Custom spans via ActivitySource.StartActivity()

4. Downstream HTTP call
   └─ OTel HttpClient instrumentation → injects traceparent

5. Downstream service receives
   └─ Extracts trace context → creates child Activity

6. Database call
   └─ OTel SqlClient → captures db statement

7. Span completion & export
   └─ OTLP exporter → ADOT Collector

8. ADOT Collector processing
   └─ Processors: batch, tail sampling → awsxray exporter

9. X-Ray assembly
   └─ Assembles complete trace via shared TraceId
```

### Total Latency Added by Tracing

| Operation | Overhead |
|-----------|----------|
| Activity creation | Microseconds |
| Header injection/extraction | Microseconds |
| Span processing + batching | Async, no request-path impact |
| OTLP export to collector | Async (background) |
| **Total per-request** | **< 1ms** |

> **Key Insight:** OpenTelemetry registers an **ActivityListener**. If no listener is registered, `StartActivity()` returns **null**, making instrumented code effectively **zero-cost** when tracing is off.

---

## Q37: Custom Observability Middleware

**🔬 Deep Dive**

The goal is a single middleware that produces **correlated logs, metrics, and trace enrichments** for every HTTP request.

### Implementation

```csharp
public class ObservabilityMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ObservabilityMiddleware> _logger;
    private readonly Meter _meter;
    private readonly Counter<long> _requestCounter;
    private readonly Histogram<double> _requestDuration;
    private readonly UpDownCounter<long> _activeRequests;

    public ObservabilityMiddleware(RequestDelegate next,
        ILogger<ObservabilityMiddleware> logger,
        IMeterFactory meterFactory)
    {
        _next = next;
        _logger = logger;
        _meter = meterFactory.Create("App.Http");
        _requestCounter = _meter.CreateCounter<long>("http.server.requests");
        _requestDuration = _meter.CreateHistogram<double>("http.server.duration", "ms");
        _activeRequests = _meter.CreateUpDownCounter<long>("http.server.active_requests");
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var activity = Activity.Current;
        var path = context.Request.Path.Value;
        var method = context.Request.Method;

        // Add business context to the current trace span
        activity?.SetTag("http.route.template", GetRouteTemplate(context));
        activity?.SetTag("tenant.id", context.User?.FindFirst("tenant_id")?.Value);

        // Create log scope with correlation context
        using var scope = _logger.BeginScope(new Dictionary<string, object>
        {
            ["RequestPath"] = path,
            ["HttpMethod"] = method,
            ["CorrelationId"] = context.Request.Headers["X-Correlation-Id"]
                .FirstOrDefault() ?? activity?.TraceId.ToString(),
            ["ClientIP"] = context.Connection.RemoteIpAddress?.ToString()
        });

        _activeRequests.Add(1);
        var sw = Stopwatch.StartNew();

        try
        {
            _logger.LogInformation("HTTP {Method} {Path} started", method, path);
            await _next(context);
            sw.Stop();

            var statusCode = context.Response.StatusCode;
            var tags = new TagList
            {
                { "http.method", method },
                { "http.route", GetRouteTemplate(context) },
                { "http.status_code", statusCode.ToString() },
                { "http.status_class", (statusCode / 100) + "xx" }
            };

            _requestCounter.Add(1, tags);
            _requestDuration.Record(sw.Elapsed.TotalMilliseconds, tags);

            activity?.SetTag("http.response.status_code", statusCode);

            _logger.LogInformation(
                "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs}ms",
                method, path, statusCode, sw.Elapsed.TotalMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.RecordException(ex);

            var tags = new TagList
            {
                { "http.method", method },
                { "http.route", GetRouteTemplate(context) },
                { "http.status_code", "500" },
                { "error.type", ex.GetType().Name }
            };

            _requestCounter.Add(1, tags);
            _requestDuration.Record(sw.Elapsed.TotalMilliseconds, tags);

            _logger.LogError(ex,
                "HTTP {Method} {Path} failed with {ExceptionType} in {ElapsedMs}ms",
                method, path, ex.GetType().Name, sw.Elapsed.TotalMilliseconds);

            throw; // Re-throw to let exception handling middleware deal with it
        }
        finally
        {
            _activeRequests.Add(-1);
        }
    }
}
```

### What This Produces

| Pillar | Output |
|--------|--------|
| **Logs** | Structured start + completion log with all correlation context |
| **Metrics** | Request count, duration histogram, active request gauge |
| **Traces** | Enriched spans with status code, route, tenant ID, exceptions |

All three are correlated via `TraceId` in log scope + trace span + metric exemplars.

### Performance Considerations
*   `Stopwatch`: high-resolution and negligible overhead.
*   Structured log templates: avoid string allocation.
*   `TagList`: stack-allocated struct (up to 8 tags).
*   Route template extraction: should be cached.
*   **Avoid logging request/response bodies:** adds significant latency and cost, plus security risks.

> ⚠️ **Common Mistakes:**
> - Not using `GetRouteTemplate`: logging `/api/users/123` creates **high-cardinality metrics** (use template `/api/users/{id}`).
> - Not re-throwing the exception after logging.
> - Not using a log scope, so downstream logs lack correlation context.

---

## Q38: Circuit Breaker Observability with Polly

**🔬 Deep Dive**

A circuit breaker protects a service from wasting resources calling a dependency that is known to be failing.

### Polly v8 Implementation (.NET 8+)

```csharp
builder.Services.AddHttpClient("PaymentGateway")
    .AddResilienceHandler("payment-pipeline", builder =>
    {
        builder.AddCircuitBreaker(new CircuitBreakerStrategyOptions<HttpResponseMessage>
        {
            FailureRatio = 0.5,
            SamplingDuration = TimeSpan.FromSeconds(30),
            MinimumThroughput = 10,
            BreakDuration = TimeSpan.FromSeconds(30),
            ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                .HandleResult(r => r.StatusCode >= HttpStatusCode.InternalServerError)
                .Handle<HttpRequestException>()
                .Handle<TimeoutRejectedException>(),
            OnOpened = args =>
            {
                logger.LogWarning("Circuit breaker OPENED for PaymentGateway. "
                    + "Failure ratio: {FailureRatio}", args.BreakDuration);
                circuitBreakerStateGauge.Record(1, new("target", "PaymentGateway"));
                return ValueTask.CompletedTask;
            },
            OnClosed = args =>
            {
                logger.LogInformation("Circuit breaker CLOSED for PaymentGateway");
                circuitBreakerStateGauge.Record(0, new("target", "PaymentGateway"));
                return ValueTask.CompletedTask;
            },
            OnHalfOpened = args =>
            {
                logger.LogInformation("Circuit breaker HALF-OPEN for PaymentGateway");
                circuitBreakerStateGauge.Record(2, new("target", "PaymentGateway"));
                return ValueTask.CompletedTask;
            }
        });
    });
```

### Observability Integration

1.  **Logging:** Log every state transition with the target dependency name and failure ratio.
2.  **Metrics:**
    *   `circuit_breaker.state` gauge (0=closed, 1=open, 2=half-open).
    *   `circuit_breaker.rejected` counter.
    *   `circuit_breaker.success_in_half_open` counter.
3.  **Traces:** When a call is rejected, record it as a span with `circuit_breaker.state` tag and Error status.
4.  **Alerting:** Alert when circuit opens (immediate Slack). Alert when open > 5 min (PagerDuty).
5.  **Dashboard:** Graph the state metric overlaid with the dependency's error rate.

### Debugging Scenario: Circuit Opens in Production
1.  **Alert fires:** "Circuit breaker opened for PaymentGateway".
2.  **Check Timeline:** When did failures start?
3.  **Check Dependency:** Is PaymentGateway actually down?
4.  **Check Traces:** What errors triggered the break? (Timeout vs 500).
5.  **Decision:** Wait for auto-recovery (half-open probe) or escalate.

> ⚠️ **Common Mistakes:**
> - Not logging state transitions.
> - Not setting `MinimumThroughput` (a single failure opens the circuit).
> - Setting `BreakDuration` too long (downtime) or too short (flapping).

---

## Q39: Centralized Exception Tracking & Classification

**🔬 Deep Dive**

Exception tracking goes beyond logging errors. It involves deduplication, classification, trending, and actionable alerting.

### Layer 1 - Exception Capture
Global exception handling via `ExceptionHandler` middleware or `IExceptionFilter`. Capture: Class, Message, Stack Trace, Inner Exceptions, Request Context, Service Context, TraceId.

### Layer 2 - Exception Classification
Classify exceptions to determine handling:

| Category | Examples | Alert? |
|----------|----------|--------|
| **Transient** | `TimeoutException`, `HttpRequestException` | Only if persistent |
| **Client Error** | `ValidationException`, `ArgumentException` | ❌ (No alert) |
| **Infrastructure** | `SqlException`, `RedisConnectionException` | ✅ If persistent |
| **Business Logic** | `InsufficientFundsException` | Maybe |
| **Unknown** | `NullReferenceException`, `IndexOutOfRangeException` | ✅ Always |

### Layer 3 - Deduplication and Trending
Create a **fingerprint** for each error: `ExceptionType + Top 3 Stack Frames`.
Track the frequency of each fingerprint over time.
Alert on **new fingerprints** (regressions).

### Layer 4 - Alerting
*   **Metric Filter:** `{ $.Level = "Error" }` → `ErrorCount`. Alarm > 10 errors / 5 min.
*   **New Error Detection:** Lambda triggered by log subscription → checks DynamoDB for known fingerprints → SNS alert if new.

### Layer 5 - Third-Party Tools (Optional)
Tools like **Sentry**, **Datadog Error Tracking**, or **Rollbar** provide advanced grouping and release tracking out of the box.

> ⚠️ **Common Mistakes:**
> - Logging exceptions at Warning level instead of Error.
> - Not capturing inner exceptions.
> - Alerting on every error equally (alert fatigue).
> - Not tracking error trends.

---

## Q40: OpenTelemetry Collector Pipeline Architecture

**🔬 Deep Dive**

The ADOT Collector is the central hub. It receives telemetry, processes it, and exports to backends.

### Collector Architecture
`Receivers -> Processors -> Exporters` (organized in Pipelines)

### Full Configuration Example

```yaml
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
    send_batch_size: 256
  memory_limiter:
    check_interval: 1s
    limit_mib: 512
    spike_limit_mib: 128
  resource:
    attributes:
      - key: deployment.environment
        value: production
        action: upsert
  filter:
    traces:
      span:
        - name == "health" # Drop health check spans
  tail_sampling:
    decision_wait: 10s
    policies:
      - name: error-traces
        type: status_code
        status_code: { status_codes: [ERROR] }
      - name: slow-traces
        type: latency
        latency: { threshold_ms: 2000 }
      - name: default-sampling
        type: probabilistic
        probabilistic: { sampling_percentage: 10 }

exporters:
  awsxray:
    region: us-east-1
    indexed_attributes: [order.id, tenant.id]
  awsemf:
    region: us-east-1
    namespace: MyApp
    log_group_name: /metrics/myapp
  otlp/grafana:
    endpoint: tempo.grafana.net:443
    headers:
      Authorization: Basic <base64-encoded-credentials>

service:
  pipelines:
    traces:
      receivers: [otlp]
      processors: [memory_limiter, filter, tail_sampling, batch, resource]
      exporters: [awsxray, otlp/grafana]
    metrics:
      receivers: [otlp]
      processors: [memory_limiter, batch, resource]
      exporters: [awsemf]
```

### Key Components

*   **Receivers (OTLP):** Accepts gRPC/HTTP from .NET apps.
*   **Processors:**
    *   `batch`: Reduces export calls.
    *   `memory_limiter`: Prevents OOM.
    *   `filter`: Drops noisy data (health checks).
    *   `tail_sampling`: Decisions based on full trace (errors/latency).
*   **Exporters:** Sends to X-Ray, CloudWatch (EMF), Grafana.

### Deployment on ECS
Run as a **Sidecar**: One collector per application container.
*   **App:** Sends to `localhost:4317`.
*   **Collector:** Configured via `AOT_CONFIG_CONTENT` environment variable.

### Scaling Considerations
*   **Sidecar (Pattern 1):** Simple, no shared state.
*   **Gateway (Pattern 2):** Central pool. Better for tail-based sampling but requires **trace-ID-based routing** (load balancer).

> ⚠️ **Common Mistakes:**
> - Not configuring `memory_limiter` (OOM crashes).
> - Setting batch timeout too high (delayed visibility).
> - Running tail sampling without trace-ID routing (broken traces).
> - Not monitoring the collector itself (`otelcol_*` metrics).

---

## Summary of All Sections

| Section | Questions | Coverage |
|---------|-----------|----------|
| **Part 1** (Basic/Intermediate) | Q1–Q13 | Fundamentals, OTel, Logging, Tracing, Metrics, X-Ray |
| **Part 2** (Advanced) | Q14–Q18 | Sampling, Alerting, Async Flows, Lambda, SLOs |
| **Part 3** (Scenarios) | Q19–Q35 | Debugging Latency/Queues, Stack Design, Rapid Fire |
| **Part 4** (Deep Dive) | Q36–Q40 | Trace Internal Lifecycle, Custom Middleware, Circuit Breakers, Exception Tracking, Collector Pipeline |

---

*End of Section 4 — Deep Dive Questions*  
*Observability, Monitoring & Logging Guide Complete — 40 Questions*
