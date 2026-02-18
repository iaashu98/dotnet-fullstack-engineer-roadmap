# Section 1: Observability, Monitoring & Logging — Core Concepts

> **Part 1 of 4** — Observability, Monitoring & Logging in .NET (AWS) Distributed Systems  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

### Basic (Q1–Q6)
1. [Observability vs Monitoring](#q1-observability-vs-monitoring)
2. [Three Pillars of Observability](#q2-the-three-pillars-of-observability)
3. [OpenTelemetry in .NET + AWS](#q3-opentelemetry-in-net-and-aws)
4. [Structured Logging in .NET](#q4-structured-logging-in-net)
5. [AWS CloudWatch Components](#q5-aws-cloudwatch-components)
6. [ILogger Abstraction Internals](#q6-ilogger-abstraction-internals)

### Intermediate (Q7–Q13)
7. [Distributed Tracing with OTel + X-Ray](#q7-distributed-tracing-with-otel--x-ray)
8. [Centralized Logging Architecture](#q8-centralized-logging-architecture)
9. [CloudWatch Logs Insights Queries](#q9-cloudwatch-logs-insights-queries)
10. [Health Checks & Readiness Probes](#q10-health-checks--readiness-probes)
11. [Custom CloudWatch Metrics](#q11-custom-cloudwatch-metrics)
12. [Cross-Pillar Correlation](#q12-cross-pillar-correlation)
13. [AWS X-Ray Architecture](#q13-aws-x-ray-architecture)

---

## Q1: Observability vs Monitoring

**🔹 Basic**

### Deep Dive
**Monitoring** is the practice of collecting predefined metrics and watching for known failure modes. You set up dashboards, define thresholds, and get alerts when something crosses a boundary. It answers the question **"Is my system healthy right now?"**

**Observability** goes deeper. It is the ability to understand the internal state of your system by examining its external outputs, specifically logs, metrics, and traces. Observability answers the question **"Why is my system behaving this way?"** even for failure modes you did not anticipate.

In a **distributed .NET system running on AWS**, the distinction is critical. Monitoring alone breaks down when you have 15 microservices communicating via SQS, SNS, and API Gateway. A latency spike in Service A might be caused by a slow database query in Service C, triggered by a message from Service B. Monitoring can tell you Service A is slow. Observability, through distributed tracing and correlated logs, tells you the entire chain of events.

The three pillars of observability are:
*   **Logs:** Discrete events with context (structured logs in .NET via Serilog or Microsoft.Extensions.Logging)
*   **Metrics:** Numerical measurements over time (request latency, error rates, queue depth)
*   **Traces:** The journey of a single request across service boundaries

In .NET, the modern approach uses **OpenTelemetry** as the unified framework for all three pillars. AWS provides CloudWatch for metrics and logs, X-Ray for distributed tracing, and CloudWatch Logs Insights for log analytics.

### Summary Comparison
| Aspect | Monitoring | Observability |
|--------|-----------|---------------|
| **Question answered** | "Is my system healthy right now?" | "Why is my system behaving this way?" |
| **Approach** | Predefined metrics, thresholds, dashboards | Understand internal state from external outputs |
| **Failure modes** | Catches **known** issues | Explains **unknown** issues |
| **Distributed systems** | Tells you Service A is slow | Tells you the entire causal chain across services |
| **Common Mistake** | Treating them as the same thing | Implementing metrics without traces |

---

## Q2: The Three Pillars of Observability

**🔹 Basic**

### 1. Logs (Event Data)
In .NET, **structured logging** is the standard. You use `ILogger` from `Microsoft.Extensions.Logging` as the abstraction, with providers like **Serilog**, NLog, or the built-in console logger. Structured logs emit **key-value pairs** rather than flat strings.

*Example flow:* Your ASP.NET Core app writes structured logs via Serilog. Serilog sinks push logs to AWS CloudWatch Logs. Each log entry contains a `TraceId`, `SpanId`, `CorrelationId`, `UserId`, and whatever contextual data you push via log scopes.

**AWS Backend:** Logs go to **CloudWatch Log Groups**. You use **CloudWatch Logs Insights** to query them with a SQL-like syntax. For more advanced analysis, you can stream logs to **OpenSearch** (formerly ElasticSearch Service) via a CloudWatch Logs subscription filter.

### 2. Metrics (Aggregatable Data)
Metrics are numerical time-series data. In .NET, you use **`System.Diagnostics.Metrics`** (the modern API introduced in .NET 6+) or the older `EventCounters`. You create Counters, Histograms, Gauges, and UpDownCounters.

**AWS Backend:** Metrics land in **CloudWatch Metrics**. You can publish custom metrics via the CloudWatch SDK, or use the CloudWatch agent to scrape them. AWS also provides **Embedded Metric Format (EMF)** which lets you embed metrics directly in log lines, and CloudWatch automatically extracts them.

**Key .NET metrics to track:** request duration (histogram), active requests (up-down counter), error count (counter), queue processing time (histogram), database query duration (histogram).

### 3. Traces (Request Lifecycle)
**Distributed tracing** tracks a request as it flows across service boundaries. Each trace consists of spans. A span represents a unit of work (an HTTP call, a database query, a message publish).

In .NET, **`System.Diagnostics.Activity`** is the native tracing API. `ActivitySource` creates spans, `Activity` represents a span. **OpenTelemetry** for .NET builds on top of this. **AWS X-Ray** is the managed tracing service. You can use the AWS X-Ray SDK for .NET, or use OpenTelemetry with the AWS X-Ray exporter.

The trace context propagates via HTTP headers (`traceparent`/`tracestate` for W3C Trace Context, or `X-Amzn-Trace-Id` for X-Ray). In message-based systems (SQS, SNS), you propagate trace context via **message attributes**.

### Summary Table
| Pillar | What | .NET Implementation | AWS Backend |
|--------|------|---------------------|-------------|
| **Logs** | Discrete events with context | Serilog / `ILogger` | CloudWatch Logs |
| **Metrics** | Numerical measurements over time | `System.Diagnostics.Metrics` | CloudWatch Metrics |
| **Traces** | Request journey across services | `System.Diagnostics.Activity` | X-Ray |

> ⚠️ **Common Mistakes:**
> - Using unstructured string interpolation in logs instead of structured log templates
> - Not publishing custom business metrics, relying only on infrastructure metrics
> - Not propagating trace context through message queues, breaking the trace chain

---

## Q3: OpenTelemetry in .NET and AWS

**🔹 Basic**

### Deep Dive
**OpenTelemetry (OTel)** is a vendor-neutral, open-source observability framework. It provides APIs, SDKs, and tools to instrument, generate, collect, and export telemetry data (logs, metrics, and traces). It is a CNCF project and is the industry standard for instrumentation.

**In .NET, OpenTelemetry provides:**
*   `OpenTelemetry.Api`: The core API for creating spans and metrics.
*   `OpenTelemetry.Sdk`: The SDK that processes and exports telemetry.
*   **Instrumentation libraries:** Auto-instrumentation for ASP.NET Core, HttpClient, SQL Client, Entity Framework, gRPC, MassTransit, and more.
*   **Exporters:** OTLP (OpenTelemetry Protocol), AWS X-Ray, Jaeger, Zipkin, Prometheus, Console.

**Integration with .NET is seamless** because OpenTelemetry for .NET builds on top of `System.Diagnostics`. `ActivitySource` maps to OTel Tracer, `Activity` maps to OTel Span, `System.Diagnostics.Metrics` maps to OTel Metrics.

**For AWS integration:**
*   **AWS Distro for OpenTelemetry (ADOT)** is AWS's distribution of OpenTelemetry. It includes an **ADOT Collector** that can receive OTLP data and export to X-Ray, CloudWatch, and other AWS services.
*   You can run the ADOT Collector as a sidecar in ECS/EKS or as a Lambda layer.
*   The `OpenTelemetry.Contrib.Extensions.AWSXRay` package provides ID generation compatible with X-Ray trace ID format.

### Code Setup (`Program.cs`)
```csharp
builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("OrderService", serviceVersion: "1.0.0"))
    .WithTracing(t => t
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddSqlClientInstrumentation()
        .AddSource("OrderService.CustomActivities")
        .AddOtlpExporter())       // sends to ADOT Collector
    .WithMetrics(m => m
        .AddAspNetCoreInstrumentation()
        .AddRuntimeInstrumentation()
        .AddOtlpExporter());
```

> ⚠️ **Common Mistakes:**
> - Not configuring the X-Ray ID generator, resulting in traces that X-Ray cannot parse
> - Adding too many instrumentation libraries without filtering, causing performance overhead
> - Not setting resource attributes (`service.name`, `service.version`, `deployment.environment`) which are critical for filtering in backends

---

## Q4: Structured Logging in .NET

**🔹 Basic**

### Structured vs Flat Logging
**Structured logging** means emitting log events as structured data (key-value pairs) rather than flat strings. Instead of logging `"User 123 placed order 456"`, you log an event with properties `UserId=123`, `OrderId=456`, `Action=OrderPlaced`.

**Why it is essential in distributed systems:**
1.  **Queryability:** You can filter logs by `UserId`, `CorrelationId`, `ServiceName`. CloudWatch Logs Insights lets you run queries like `filter @message like /OrderPlaced/ | stats count() by UserId`.
2.  **Correlation:** You can join logs across services using a `CorrelationId` or `TraceId`.
3.  **Aggregation:** You can compute metrics from logs (count of errors per service per minute).
4.  **Machine readability:** Log aggregation tools can parse structured data automatically.

### Implementation in .NET
The `ILogger` interface in `Microsoft.Extensions.Logging` supports structured logging natively. The key is using **message templates** with named placeholders:

```csharp
// ✅ CORRECT — structured template with named placeholders
logger.LogInformation("Order {OrderId} placed by user {UserId}", orderId, userId);

// ❌ WRONG — string interpolation → flat string, loses structured properties
logger.LogInformation($"Order {orderId} placed by user {userId}");
```
The placeholders `{OrderId}` and `{UserId}` become structured properties. **String interpolation creates a flat string and loses the structured properties.** This is the number one mistake developers make.

**Serilog** is the most popular structured logging library for .NET. It adds:
*   **Enrichers:** Automatically add properties like `MachineName`, `ThreadId`, `EnvironmentName`.
*   **Destructuring:** Log complex objects as structured data.
*   **Sinks:** Output to CloudWatch, Seq, ElasticSearch, Console with JSON formatting.
*   **Log context:** Push properties onto a context that applies to all logs within a scope.

### High-Performance Logging (`LoggerMessage`)
The `LoggerMessage` source generator (introduced in .NET 6) creates high-performance logging methods at compile time, avoiding **boxing and allocations**:

```csharp
[LoggerMessage(Level = LogLevel.Information, Message = "Order {OrderId} placed by user {UserId}")]
static partial void LogOrderPlaced(ILogger logger, int orderId, int userId);
```

> ⚠️ **Common Mistakes:**
> - Logging sensitive data (passwords, tokens, PII) without redaction
> - Not setting up log correlation (`TraceId`, `CorrelationId`) in distributed systems
> - Logging at `Debug` level in production, causing excessive log volume and cost

---

## Q5: AWS CloudWatch Components

**🔹 Basic**

### Core Components for .NET
**AWS CloudWatch** is a monitoring and observability service. For .NET applications, the relevant components are:

**1. CloudWatch Metrics:**
*   Time-series data points organized into namespaces (e.g., `AWS/ECS`, `AWS/RDS`).
*   Each metric has a name, dimensions, and a statistical set.
*   Standard resolution is 1-minute, high resolution is 1-second.
*   You can publish custom metrics via **PutMetricData API**, or use **Embedded Metric Format (EMF)**.

**2. CloudWatch Logs:**
*   Log groups contain log streams; log events are the individual entries.
*   Retention is configurable per log group (1 day to never expire).
*   **CloudWatch Logs Insights** provides a query language for searching and aggregating logs.
*   Subscription filters can stream logs to Lambda, Kinesis, or OpenSearch.

**3. CloudWatch Alarms:**
*   **Metric alarms** watch a single metric and trigger actions.
*   **Composite alarms** combine multiple alarms with AND/OR logic.
*   Actions include SNS notifications, Auto Scaling, EC2 actions, Lambda invocations.

**4. CloudWatch ServiceLens:**
*   Integrates CloudWatch with **X-Ray traces**.
*   Provides a service map showing dependencies between services.
*   Links metrics, logs, and traces for a unified view.

**5. CloudWatch Container Insights:**
*   Collects metrics from ECS and EKS clusters (CPU, memory, network, disk) at cluster, service, task, and pod level.
*   Requires the CloudWatch agent or ADOT Collector.

> ⚠️ **Common Mistakes:**
> - Not setting log retention, leading to unbounded storage costs
> - Using standard resolution metrics when high resolution is needed for spike detection
> - Not using **composite alarms**, leading to alert storms from correlated failures
> - Not using metric math or anomaly detection for dynamic thresholds

---

## Q6: ILogger Abstraction Internals

**🔹 Basic**

### Architecture
`ILogger` is the core logging abstraction in `Microsoft.Extensions.Logging`. Understanding its internals is important for production systems.

```
ILogger<T> (injected) → Logger (internal) → [ILoggerProvider 1, ILoggerProvider 2, ...]
                                                 ↓              ↓
                                              Console        Serilog
```

*   **`ILogger`**: The interface you inject and call (`LogInformation`, `LogWarning`).
*   **`ILoggerFactory`**: Creates `ILogger` instances. Registered as a singleton in DI.
*   **`ILoggerProvider`**: A logging backend (Console, Debug, Serilog, EventSource). Multiple providers can be registered.
*   **`LoggerFilterOptions`**: Rules that determine which log entries pass to which providers based on category and level.

### Internal Flow
1.  You call `logger.LogInformation("message {Param}", value)`.
2.  The `Logger` class checks if the log level is enabled for any provider. If no provider accepts this level, it returns immediately (**fast path**, almost zero cost).
3.  If enabled, it creates a `LogEntry` struct containing the log level, event ID, state (structured data), exception, and formatter.
4.  It iterates through all registered `ILoggerProvider` instances and calls their respective `ILogger.Log` method.
5.  Each provider processes the entry according to its own logic (format as JSON, write to file, send to CloudWatch).

### Log Scopes
`logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlationId })` creates a scope. **All log entries within that scope include the `CorrelationId` property.** This is how you propagate context in distributed systems. The ASP.NET Core request pipeline automatically creates a scope with `RequestId`, `SpanId`, and `TraceId`.

> ⚠️ **Common Mistakes:**
> - Injecting `ILoggerFactory` instead of `ILogger<T>` and manually creating loggers
> - Not understanding that log filters are evaluated **per provider**, not globally
> - Assuming that logging is free even at disabled levels (it is nearly free, but not if you do expensive work to compute the parameters)

---

## Q7: Distributed Tracing with OTel + X-Ray

**🔸 Intermediate**

### Implementation Guide
Distributed tracing in .NET microservices on AWS involves three concerns: instrumentation, context propagation, and backend integration.

#### Step 1: Instrumentation
In each .NET microservice, you configure OpenTelemetry tracing in `Program.cs`:

```csharp
builder.Services.AddOpenTelemetry()
    .ConfigureResource(r => r.AddService("OrderService", serviceVersion: "1.0.0"))
    .WithTracing(t => t
        .AddAspNetCoreInstrumentation()    // creates span for incoming HTTP requests
        .AddHttpClientInstrumentation()    // creates span for outgoing HTTP calls
        .AddSqlClientInstrumentation(o => o.SetDbStatementForText = true)
        .AddSource("OrderService.CustomActivities")
        .AddOtlpExporter());               // sends to ADOT Collector
```

**For custom business operations**, you create an `ActivitySource`:
```csharp
private static readonly ActivitySource MyActivitySource = new("OrderService.CustomActivities");
// ...
using var activity = MyActivitySource.StartActivity("ProcessOrder");
activity?.SetTag("order.id", orderId);
```

#### Step 2: Context Propagation
*   **HTTP:** OpenTelemetry automatically injects W3C Trace Context headers (`traceparent`, `tracestate`) into outgoing HTTP requests and extracts them from incoming requests.
*   **Message Queues (SQS):** SQS does not natively support trace context. You need to **inject trace context into SQS message attributes** when publishing and extract it when consuming.
*   **MassTransit:** Has built-in OpenTelemetry support. Just add MassTransit's ActivitySource (`.AddSource("MassTransit")`) to OTel.

#### Step 3: Backend Integration (AWS X-Ray)
*   **Option A (Direct X-Ray SDK):** Use AWS X-Ray SDK for .NET to send segments directly to X-Ray daemon sidecar over UDP.
*   **Option B (ADOT Collector - Recommended):** Your .NET app sends OTLP data to the ADOT Collector. ADOT Collector processes and exports to X-Ray and CloudWatch. This is vendor-neutral.

**Important:** X-Ray has its own trace ID format (`1-{timestamp}-{unique}`). If you use OpenTelemetry, you need the **AWS X-Ray ID generator**:
`.WithTracing(t => t.AddXRayTraceId())`

> ⚠️ **Common Mistakes:**
> - Forgetting to propagate trace context through message queues
> - Not using X-Ray-compatible trace ID generation, resulting in broken traces
> - Running ADOT Collector with default sampling (which may drop traces for low-traffic services)

---

## Q8: Centralized Logging Architecture

**🔸 Intermediate**

### Deployment Architectures

1.  **CloudWatch Logs Direct (Simple):**
    *   Each .NET service writes logs to stdout as JSON.
    *   ECS `awslogs` driver or EKS Fluent Bit forwards logs to CloudWatch Log Groups.
    *   **Pros:** Simple, managed, pay-per-use.
    *   **Cons:** Limited query performance at scale, 15-month max queryable retention.

2.  **CloudWatch Logs + OpenSearch (Advanced):**
    *   CloudWatch Subscription Filter streams logs to Amazon OpenSearch (via Lambda or Firehose).
    *   **Pros:** Full-text search, Kibana dashboards, alerting.
    *   **Cons:** OpenSearch cluster cost, data duplication.

3.  **Fluent Bit Direct to OpenSearch (High Volume):**
    *   Fluent Bit sidecar forwards logs directly to OpenSearch (skips CloudWatch).
    *   **Pros:** Lower latency, lower cost (no CloudWatch ingestion cost).
    *   **Cons:** Lose CloudWatch integration (alarms), need to manage Fluent Bit config.

4.  **Grafana Loki (Cost-Optimized):**
    *   Fluent Bit sends logs to Loki (S3-backed).
    *   **Pros:** Low storage cost, Grafana integration.
    *   **Cons:** Slower than OpenSearch for full-text search.

### .NET Serilog Configuration
For CloudWatch Direct, configure Serilog to write to **Console** with a JSON formatter:

```csharp
builder.Host.UseSerilog((ctx, cfg) => cfg
    .ReadFrom.Configuration(ctx.Configuration)
    .Enrich.WithProperty("ServiceName", "OrderService")
    .Enrich.WithProperty("Environment", ctx.HostingEnvironment.EnvironmentName)
    .Enrich.FromLogContext()
    .Enrich.WithMachineName()
    .WriteTo.Console(new RenderedCompactJsonFormatter())
);
```

**Critical Enrichments:**
*   `ServiceName`: Identify which service generated the log.
*   `Environment`: dev/staging/prod.
*   `TraceId`, `SpanId`: Correlate with distributed traces (`Serilog.Enrichers.Span` package).
*   `CorrelationId`: Business-level correlation.

### Log Retention Strategy
*   **Hot tier** (CloudWatch/OpenSearch): 30-90 days for active querying.
*   **Warm tier** (S3 Instant Retrieval): 1 year for compliance.
*   **Archive** (S3 Deep Archive): 7 years for regulatory compliance.

> ⚠️ **Common Mistakes:**
> - Not setting log group retention policies (unbounded costs).
> - Using one log group for all services (makes querying difficult).
> - Logging at `Debug` level in production ($0.50/GB ingestion cost).

---

## Q9: CloudWatch Logs Insights Queries

**🔸 Intermediate**

### The Query Language
CloudWatch Logs Insights uses a purpose-built query language:
*   `fields`: Select/rename fields.
*   `filter`: Filter log events.
*   `stats`: Aggregate data (count, sum, avg, pct).
*   `sort`: Order results.
*   `parse`: Extract fields from unstructured logs.

### Practical Patterns for .NET Structured Logs

**1. All errors for a specific trace:**
```bash
filter Properties.TraceId = "abc123def456"
| sort @timestamp asc
```

**2. Error rate by service over time:**
```bash
filter Level = "Error"
| stats count() as errorCount by bin(5m), Properties.ServiceName
| sort errorCount desc
```

**3. P99 latency from application logs:**
```bash
filter MessageTemplate = "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs}ms"
| stats pct(Properties.ElapsedMs, 99) as p99, avg(Properties.ElapsedMs) as avg_ms 
  by Properties.Path
```

**4. Slow database queries:**
```bash
filter Properties.SourceContext like /EntityFramework/
| filter Properties.ElapsedMs > 1000
| fields @timestamp, Properties.CommandText, Properties.ElapsedMs
| sort Properties.ElapsedMs desc
```

**5. Exception type distribution:**
```bash
filter ispresent(Properties.ExceptionType)
| stats count() by Properties.ExceptionType
| sort count() desc
```

### Performance & Cost
*   **$0.005 per GB** of data scanned.
*   **Always use a time range filter**; shorter ranges are faster and cheaper.
*   **Filter early** in the query to reduce data scanned.
*   **Use specific log groups** rather than querying all groups.
*   **Avoid regex** (`like`) in high-volume queries; prefer exact matches.

> ⚠️ You can select **multiple log groups** in the console and query across them — essential for distributed tracing across services.

---

## Q10: Health Checks & Readiness Probes

**🔸 Intermediate**

### Deep Dive implementation
Health checks in .NET are implemented via the `Microsoft.Extensions.Diagnostics.HealthChecks` framework. They serve two purposes: **infrastructure health** (for load balancers) and **observability** (for dashboards).

**Implementation in `Program.cs`:**
```csharp
builder.Services.AddHealthChecks()
    .AddNpgSql(connectionString, name: "database", tags: new[] { "ready" })
    .AddRedis(redisConnection, name: "redis", tags: new[] { "ready" })
    .AddSqs(options => { options.QueueUrl = queueUrl; }, name: "sqs", tags: new[] { "ready" })
    .AddCheck<CustomBusinessHealthCheck>("business-logic", tags: new[] { "ready" });
```

**Endpoint Mapping:**
```csharp
// Liveness — "Am I running?"
app.MapHealthChecks("/health/live", new HealthCheckOptions {
    Predicate = _ => false // No checks, just confirms process is running
});

// Readiness — "Can I take traffic?"
app.MapHealthChecks("/health/ready", new HealthCheckOptions {
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = WriteHealthCheckResponse
});
```

### Liveness vs Readiness (Critical)
*   **Liveness (`/health/live`):** Is the process running? Returns 200 if app can handle requests. **No dependency checks.** If this fails, the orchestrator **restarts the container**.
*   **Readiness (`/health/ready`):** Can the service handle traffic? Checks all dependencies (DB, cache, queues). If this fails, the **load balancer stops sending traffic** but does **not** restart the container.

**The Danger:** If your readiness check calls the database and the database is temporarily unavailable, failing **liveness** would restart all containers, initiating a restart loop and "thundering herd" when the DB recovers.

### AWS Integration
*   **ECS:** Task definition `healthCheck` calls `/health/live`. ALB target group health check calls `/health/ready`.
*   **CloudWatch:** Publish health check results as custom CloudWatch metrics using `AspNetCore.HealthChecks.Publisher.CloudWatch`.

> ⚠️ **Common Mistakes:**
> - Using the same endpoint for liveness and readiness
> - Making health checks too aggressive (complex database queries) — use `SELECT 1`
> - Not setting timeouts on health checks
> - Including external service health checks in the liveness probe

---

## Q11: Custom CloudWatch Metrics

**🔸 Intermediate**

### Approaches Comparison

1.  **AWS SDK `PutMetricData` (Direct):**
    *   Using `AWSSDK.CloudWatch`.
    *   **Pros:** Simple, direct control.
    *   **Cons:** API call per publish (latency, cost). `PutMetricData` has a limit of 150 TPS. Requires batching.

2.  **Embedded Metric Format (EMF) - Recommended:**
    *   Embed metric definitions in structured log lines. CloudWatch async extracts them.
    *   **Pros:** No API calls (metrics piggyback on logs), high throughput, drill-down context via log properties.
    *   **Cons:** Requires CloudWatch Logs, metrics subject to log ingestion pricing.

3.  **CloudWatch Agent with StatsD:**
    *   App sends StatsD metrics to local agent sidecar (UDP). Agent batches and sends to CloudWatch.
    *   **Pros:** Low latency, fire-and-forget.
    *   **Cons:** Sidecar management, UDP can drop metrics.

4.  **OpenTelemetry Metrics with ADOT:**
    *   Use `System.Diagnostics.Metrics`. Export via OTLP to ADOT Collector.
    *   **Pros:** Vendor-neutral, .NET-native API.
    *   **Cons:** Requires ADOT Collector.

### Recommended Approach (OpenTelemetry + EMF)
Use **OpenTelemetry** for standard metrics. Use **EMF** for high-cardinality business metrics where you want log-metric correlation.

**EMF Example:**
```csharp
using var logger = new MetricsLogger();
logger.SetNamespace("MyApp/OrderService");
logger.PutDimensions(new DimensionSet("Environment", "Production"));
logger.PutMetric("OrderProcessingTime", elapsed.TotalMilliseconds, Unit.MILLISECONDS);
logger.SetProperty("OrderId", orderId); // drill-down context
await logger.FlushAsync();
```

> ⚠️ **Common Settings to Watch:**
> - **High-cardinality dimensions:** (e.g., `UserId`). Creating a unique metric per user leads to exponential costs.
> - **Standard vs High-Resolution:** Standard is 1-minute, High is 1-second (more expensive).

---

## Q12: Cross-Pillar Correlation

**🔸 Intermediate**

### The Correlation Chain
Correlation is the glue that connects logs, metrics, and traces.

1.  **TraceId:** Unique ID for the entire distributed operation. Generated by the first service, propagated downstream.
2.  **SpanId:** Identifies a specific operation (span) within a trace.
3.  **CorrelationId:** Business-level identifier (e.g., `OrderId`, `RequestId`) that may span multiple traces.

### Implementation in .NET

**Step 1: Trace Context in Logs**
Install `Serilog.Enrichers.Span`. This automatically adds `TraceId` and `SpanId` from the current `Activity` to every log entry.

```csharp
builder.Host.UseSerilog((ctx, cfg) => cfg
    .Enrich.WithSpan()  // Adds TraceId, SpanId
    .Enrich.FromLogContext()
    .WriteTo.Console(new RenderedCompactJsonFormatter())
);
```
Now every log line includes: `{"TraceId":"abc123...","SpanId":"def456...","Message":"Order processed"}`.

**Step 2: Business Correlation**
Add business context to all telemetry using Scopes:

```csharp
using (logger.BeginScope(new Dictionary<string, object> { ["OrderId"] = orderId }))
{
    activity?.SetTag("order.id", orderId);
    // All logs within this scope include OrderId
    // The current trace span includes order.id tag
}
```

**Step 3: Cross-Service Propagation**
*   **HTTP:** W3C Trace Context headers (automatic via OTel).
*   **SQS/SNS:** Propagate `TraceId` in message attributes.
*   **Lambda:** X-Ray header is automatically forwarded.

### Debugging Scenario
**Customer reports order 789 is stuck.**
1.  **Logs Insights:** `filter Properties.OrderId = "789"` → Find `TraceId` "abc123".
2.  **X-Ray:** Search trace "abc123" → See full service map.
3.  **Identify Bottleneck:** Find the span taking 5 seconds (e.g., InventoryService DB call).
4.  **Metrics:** Switch to CloudWatch Metrics for InventoryService to see if this is a systematic issue.

> ⚠️ **Common Mistakes:**
> - Not enriching logs with TraceId/SpanId
> - Using different correlation ID formats across services
> - `Activity.Current` is null if no listener is attached

---

## Q13: AWS X-Ray Architecture

**🔸 Intermediate**

### Internal Architecture
**AWS X-Ray** is a distributed tracing service.

1.  **SDK / OTel SDK:** Instruments .NET code. Creates **Segments** (top-level) and **Subsegments** (child operations).
2.  **Daemon / Collector:** Lightweight process (UDP port 2000). Buffers segments and sends them to API. Runs as a sidecar.
3.  **X-Ray API:** Receives and indexes traces.
4.  **Console:** Visual Service Map, Trace List, Waterfall view.

### Key Concepts
*   **Segment:** A service's processing of a request.
*   **Subsegment:** A downstream call (HTTP, DB, SDK).
*   **Annotation:** **Indexed** key-value pairs (Searchable). Use for `OrderId`, `CustomerId`. Limited to 50 per trace.
*   **Metadata:** Non-indexed key-value pairs. For debugging context.
*   **Sampling:** Controls what percentage of traces are recorded.

### Sampling Rules
X-Ray supports **dynamic sampling rules** configured centrally.
*   **Reservoir:** Guarantees a minimum number of traces per second (e.g., 1/sec).
*   **Rate:** Percentage of requests after reservoir is met (e.g., 5%).
This allows you to sample 100% of error traces or low-traffic endpoints while limiting high-traffic ones.

### Cost
*   **$5.00** per million traces recorded.
*   **$0.50** per million traces retrieved.
*   Traces retained for **30 days**.

> ⚠️ **Common Mistakes:**
> - Not adding **Annotations** for business context (traces become unsearchable).
> - Using **Metadata** instead of Annotations for fields you need to filter by.
> - Not configuring sampling → high costs.

---

*End of Section 1 — Core Concepts (Basic + Intermediate)*
