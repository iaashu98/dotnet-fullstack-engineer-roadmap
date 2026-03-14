# Part 5 — Prometheus Deep Dive

> *"Prometheus does one thing and does it extraordinarily well: it stores time series data and lets you query it with a language designed for operational questions. It is the industry standard for a reason."*

---

## 1. What Prometheus Is

### The Core Concept

Prometheus is a **time series database** designed for metrics. A time series is a sequence of numerical values indexed by time:

```
http_requests_total{service="OrderService", status="200"} @1710400000 → 45023
http_requests_total{service="OrderService", status="200"} @1710400015 → 45087
http_requests_total{service="OrderService", status="200"} @1710400030 → 45156
```

Each data point is: **metric name + labels + timestamp + value**

Prometheus stores millions of these time series efficiently and provides PromQL — a powerful query language — to aggregate, filter, transform, and alert on this data.

### The Pull Model

Prometheus's most distinctive feature is its **pull-based** data collection:

```
Traditional monitoring (push):
  Application → pushes metrics → Monitoring Server

Prometheus (pull):
  Prometheus → scrapes metrics from → Application's /metrics endpoint
```

Every 15–30 seconds (configurable), Prometheus sends an HTTP GET request to each registered target's `/metrics` endpoint and reads the current metric values. This is called **scraping**.

**Why pull is better for reliability:**

1. **Prometheus controls the collection rate** — if a target goes down, Prometheus knows immediately (scrape failed) rather than wondering "did the app stop sending, or is the network down?"

2. **No buffering complexity in the application** — your app just exposes its current state. It does not need to buffer, batch, or retry metric submissions.

3. **Service discovery** — Prometheus can discover targets automatically via Kubernetes, DNS, Consul, or file-based discovery. New pods appear → Prometheus finds them → starts scraping.

4. **Predictable resource usage** — Prometheus pulls at a fixed interval, so ingestion rate is predictable. With push, a misbehaving app could flood your metrics system.

### The `/metrics` Endpoint

Every application Prometheus scrapes must expose an HTTP endpoint (by convention `/metrics`) that returns metrics in the Prometheus exposition format:

```
# HELP http_requests_total Total number of HTTP requests
# TYPE http_requests_total counter
http_requests_total{service="OrderService",method="GET",path="/orders",status="200"} 45023
http_requests_total{service="OrderService",method="POST",path="/orders",status="201"} 12547
http_requests_total{service="OrderService",method="POST",path="/orders",status="500"} 47

# HELP http_request_duration_seconds HTTP request duration in seconds
# TYPE http_request_duration_seconds histogram
http_request_duration_seconds_bucket{service="OrderService",le="0.05"} 33021
http_request_duration_seconds_bucket{service="OrderService",le="0.1"} 41234
http_request_duration_seconds_bucket{service="OrderService",le="0.25"} 44123
http_request_duration_seconds_bucket{service="OrderService",le="0.5"} 44890
http_request_duration_seconds_bucket{service="OrderService",le="1"} 45000
http_request_duration_seconds_bucket{service="OrderService",le="+Inf"} 45023
http_request_duration_seconds_sum{service="OrderService"} 3456.78
http_request_duration_seconds_count{service="OrderService"} 45023
```

In .NET, calling `app.MapPrometheusScrapingEndpoint()` from the `OpenTelemetry.Exporter.Prometheus.AspNetCore` package automatically exposes this endpoint.

---

## 2. Metric Types

Prometheus defines four fundamental metric types. Understanding when to use each is critical for correct instrumentation.

### Counter

A **counter** is a cumulative value that only goes up (or resets to zero on restart).

**Use for**: total number of events, total bytes processed, total errors

```csharp
// .NET example
private static readonly Counter<long> _ordersCreated =
    Meter.CreateCounter<long>("orders_created_total", description: "Total orders created");

// Increment
_ordersCreated.Add(1, new("payment_method", "credit_card"), new("region", "us-east"));
```

**PromQL with counters** — always use `rate()` or `increase()`:

```promql
# WRONG: raw counter value (meaningless — just a number that goes up)
orders_created_total

# RIGHT: rate of change per second over the last 5 minutes
rate(orders_created_total[5m])

# RIGHT: total increase over the last 1 hour
increase(orders_created_total[1h])
```

### Gauge

A **gauge** is a value that can go up or down — it represents a current state.

**Use for**: current temperature, current queue depth, current active connections, memory usage

```csharp
// .NET example
private static readonly ObservableGauge<int> _activeConnections =
    Meter.CreateObservableGauge<int>(
        "db_active_connections",
        () => _connectionPool.ActiveCount,
        description: "Current active database connections");
```

**PromQL with gauges** — query directly or aggregate:

```promql
# Current active connections
db_active_connections{service="OrderService"}

# Average across all instances
avg(db_active_connections{service="OrderService"})

# Max across all instances
max(db_active_connections{service="OrderService"})
```

### Histogram

A **histogram** samples observations (like request durations) and counts them in configurable buckets. It also provides a sum and count of observations.

**Use for**: request latency, response size, batch processing time — anything where you need percentiles

```csharp
// .NET example
private static readonly Histogram<double> _requestDuration =
    Meter.CreateHistogram<double>(
        "http_request_duration_seconds",
        unit: "s",
        description: "HTTP request duration");

// Record an observation
_requestDuration.Record(elapsed.TotalSeconds,
    new("method", "POST"),
    new("path", "/orders"),
    new("status_code", 201));
```

**PromQL with histograms** — compute percentiles:

```promql
# 99th percentile request duration
histogram_quantile(0.99,
  rate(http_request_duration_seconds_bucket{service="OrderService"}[5m])
)

# 50th percentile (median)
histogram_quantile(0.50,
  rate(http_request_duration_seconds_bucket{service="OrderService"}[5m])
)

# Average duration
rate(http_request_duration_seconds_sum{service="OrderService"}[5m])
/
rate(http_request_duration_seconds_count{service="OrderService"}[5m])
```

### Summary

A **summary** is similar to a histogram but calculates quantiles on the client side. **Generally, prefer histograms** because:
- Histograms can be aggregated across instances; summaries cannot
- Histograms allow re-bucketing and post-hoc percentile calculation; summaries are fixed

---

## 3. PromQL — The Query Language

### Instant Vectors vs. Range Vectors

**Instant vector**: a set of time series, each with a single sample at a single point in time.

```promql
http_requests_total{service="OrderService"}
# Returns: the current value for each matching time series
```

**Range vector**: a set of time series, each containing a range of samples over time.

```promql
http_requests_total{service="OrderService"}[5m]
# Returns: all samples for each matching time series in the last 5 minutes
```

Range vectors are used with functions like `rate()`, `increase()`, and `avg_over_time()`.

### Essential PromQL Functions

```promql
# rate() — per-second rate of change of a counter over a time window
rate(http_requests_total[5m])
# "How many requests per second, averaged over the last 5 minutes?"

# increase() — total increase of a counter over a time window
increase(http_requests_total[1h])
# "How many requests in the last hour?"

# sum() — aggregate across labels
sum by (service) (rate(http_requests_total[5m]))
# "Total request rate per service"

# avg() — average across instances
avg(process_cpu_usage{service="OrderService"})
# "Average CPU across all OrderService pods"

# max(), min() — extremes
max(process_memory_bytes{service="OrderService"})

# histogram_quantile() — compute percentiles from histogram buckets
histogram_quantile(0.99, rate(http_request_duration_seconds_bucket[5m]))

# topk() — top N time series by value
topk(5, rate(http_requests_total[5m]))
# "Top 5 time series by request rate"

# absent() — check if a metric exists
absent(up{service="OrderService"})
# Returns 1 if the metric is absent (service is down)
```

### Common PromQL Patterns for .NET Services

```promql
# Error rate percentage
sum(rate(http_requests_total{service="OrderService",status=~"5.."}[5m]))
/
sum(rate(http_requests_total{service="OrderService"}[5m]))
* 100
# "What percentage of requests are failing?"

# Apdex score (requests under threshold / total)
(
  sum(rate(http_request_duration_seconds_bucket{le="0.5",service="OrderService"}[5m]))
  +
  sum(rate(http_request_duration_seconds_bucket{le="2.0",service="OrderService"}[5m]))
) / 2
/
sum(rate(http_request_duration_seconds_count{service="OrderService"}[5m]))
# "User satisfaction score"

# Saturation — thread pool queue depth
process_runtime_dotnet_thread_pool_queue_length{service="OrderService"}
# If this is consistently > 0, the thread pool is saturated

# GC pressure — collections per second by generation
rate(process_runtime_dotnet_gc_collections_count_total{service="OrderService"}[5m])
# High Gen2 collection rate indicates memory pressure
```

---

## 4. Prometheus Architecture

### Components

```
┌────────────────────────────────────────────────────┐
│                  PROMETHEUS                         │
│                                                     │
│  ┌──────────────┐   ┌──────────────┐               │
│  │  Service     │   │   Scraper    │               │
│  │  Discovery   │──►│              │               │
│  │              │   │  HTTP GET    │               │
│  │  K8s, DNS,  │   │  /metrics    │──────► Targets │
│  │  file, ...  │   │  every 15s   │               │
│  └──────────────┘   └──────┬───────┘               │
│                            │                        │
│                            ▼                        │
│                     ┌──────────────┐               │
│                     │    TSDB      │               │
│                     │              │               │
│                     │  WAL (Write  │               │
│                     │  Ahead Log)  │               │
│                     │       ↓      │               │
│                     │  In-memory   │               │
│                     │  head block  │               │
│                     │       ↓      │               │
│                     │  Compacted   │               │
│                     │  on-disk     │◄──── Local    │
│                     │  blocks      │      Disk     │
│                     └──────┬───────┘               │
│                            │                        │
│                     ┌──────┴───────┐               │
│                     │  Query       │               │
│                     │  Engine      │               │
│                     │              │               │
│                     │  Evaluates   │               │
│                     │  PromQL      │               │
│                     └──────────────┘               │
│                                                     │
│  ┌──────────────┐   ┌──────────────┐               │
│  │  Rule        │   │  Alert       │               │
│  │  Engine      │   │  Manager     │               │
│  │              │   │              │               │
│  │  Recording   │   │  Evaluates   │               │
│  │  rules       │   │  alert rules │               │
│  │  (pre-compute│   │  Sends to    │──► Alertmanager
│  │   queries)   │   │  Alertmanager│               │
│  └──────────────┘   └──────────────┘               │
└────────────────────────────────────────────────────┘
```

### TSDB — The Time Series Database

Prometheus's built-in TSDB is designed for time series workloads:

- **WAL** (Write-Ahead Log) — incoming samples are written to a WAL on disk first, ensuring durability
- **Head block** — recent data (last 2 hours, configurable) is kept in memory for fast queries
- **Persistent blocks** — older data is compacted into immutable blocks on disk, each covering a 2-hour window
- **Compaction** — background process merges small blocks into larger ones for query efficiency

### Recording Rules

Recording rules pre-compute expensive PromQL expressions and save the result as a new time series:

```yaml
# prometheus-rules.yaml
groups:
  - name: order-service
    interval: 30s
    rules:
      # Pre-compute error rate — avoids repeating this calculation in every dashboard panel
      - record: order_service:error_rate:5m
        expr: |
          sum(rate(http_requests_total{service="OrderService",status=~"5.."}[5m]))
          /
          sum(rate(http_requests_total{service="OrderService"}[5m]))

      # Pre-compute P99 latency
      - record: order_service:latency_p99:5m
        expr: |
          histogram_quantile(0.99,
            rate(http_request_duration_seconds_bucket{service="OrderService"}[5m])
          )
```

Recording rules are essential for:
- **Dashboard performance** — dashboards query the pre-computed `order_service:error_rate:5m` instead of recalculating every time
- **Alert performance** — alerting rules should reference recording rules, not complex raw expressions
- **Data retention** — you can keep aggregated metrics longer than raw metrics

### Alerting Rules

```yaml
groups:
  - name: order-service-alerts
    rules:
      - alert: HighErrorRate
        expr: order_service:error_rate:5m > 0.05
        for: 5m
        labels:
          severity: critical
          team: order-platform
        annotations:
          summary: "OrderService error rate is {{ $value | humanizePercentage }}"
          runbook: "https://wiki/runbooks/order-errors"

      - alert: HighLatency
        expr: order_service:latency_p99:5m > 2
        for: 10m
        labels:
          severity: warning
        annotations:
          summary: "OrderService P99 latency is {{ $value }}s"
```

### Alertmanager

Prometheus does not send notifications directly. It fires alerts to **Alertmanager**, which handles:

- **Deduplication** — same alert from multiple Prometheus instances is deduplicated
- **Grouping** — related alerts (same service, same cluster) are grouped into one notification
- **Silencing** — suppress alerts during maintenance
- **Routing** — send critical alerts to PagerDuty, warnings to Slack
- **Inhibition** — suppress related lower-priority alerts when a higher-priority alert fires

---

## 5. Prometheus and .NET

### Exposing Metrics from .NET

ASP.NET Core + OpenTelemetry makes metrics exposure straightforward:

```csharp
// Program.cs
builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics =>
    {
        metrics
            .AddAspNetCoreInstrumentation()    // HTTP server metrics
            .AddHttpClientInstrumentation()     // HTTP client metrics
            .AddRuntimeInstrumentation()        // GC, thread pool, etc.
            .AddPrometheusExporter();           // /metrics endpoint
    });

// Map the scrape endpoint
app.MapPrometheusScrapingEndpoint();
```

This single configuration exposes:
- HTTP request rate, duration, and status codes
- Outgoing HTTP client metrics
- .NET runtime metrics (GC, memory, thread pool)
- Any custom metrics you define

### Prometheus Scrape Configuration

```yaml
# prometheus.yml
global:
  scrape_interval: 15s
  evaluation_interval: 15s

scrape_configs:
  - job_name: 'dotnet-services'
    metrics_path: '/metrics'
    static_configs:
      - targets:
          - 'order-service:8080'
          - 'payment-service:8080'
          - 'inventory-service:8080'

  # Kubernetes service discovery (production)
  - job_name: 'kubernetes-pods'
    kubernetes_sd_configs:
      - role: pod
    relabel_configs:
      - source_labels: [__meta_kubernetes_pod_annotation_prometheus_io_scrape]
        action: keep
        regex: true
      - source_labels: [__meta_kubernetes_pod_annotation_prometheus_io_path]
        action: replace
        target_label: __metrics_path__
        regex: (.+)
      - source_labels: [__meta_kubernetes_pod_annotation_prometheus_io_port, __address__]
        action: replace
        target_label: __address__
        regex: (.+);([^:]+)(?::\d+)?
        replacement: $2:$1
```

### Push via OTel Collector (Alternative)

Instead of Prometheus scraping your app, you can push metrics via the OTel Collector:

```
.NET App → OTel SDK → OTLP → OTel Collector → Prometheus Remote Write → Prometheus
```

This is useful when:
- Your services are behind firewalls that Prometheus cannot reach
- You want a unified telemetry pipeline (logs + metrics + traces through one Collector)
- You are running in a serverless or ephemeral environment

---

## 6. Exemplars — Bridging Metrics and Traces

### What Exemplars Are

An **exemplar** is a specific trace ID attached to a metric data point. It says: "this particular request contributed to this metric value."

```
# Histogram bucket with exemplar
http_request_duration_seconds_bucket{le="1.0"} 45000 # {traceID="abc123"} 0.987
```

### Why Exemplars Matter

When you see a latency spike on a Grafana dashboard (a Prometheus metric), you want to investigate a specific slow request. Exemplars provide the bridge:

1. Dashboard shows P99 latency spiked to 5 seconds
2. Hover over the spike → Grafana shows exemplar dots
3. Click an exemplar → Grafana opens the trace `abc123` in Tempo
4. View the trace waterfall → identify the slow span

Without exemplars, you would need to manually search Tempo for traces in the right time window — slow and imprecise.

### Enabling Exemplars in .NET

```csharp
builder.Services.AddOpenTelemetry()
    .WithMetrics(metrics =>
    {
        metrics.AddPrometheusExporter(options =>
        {
            options.OpenMetricsEnabled = true; // Required for exemplar support
        });
    });
```

OpenTelemetry automatically attaches the current `TraceId` as an exemplar when recording histogram observations, if a trace is active.

---

## Reflection Questions

### Question 1
Explain the difference between a counter and a gauge. Give two real-world .NET examples of each. For the counter examples, explain why you must use `rate()` rather than querying the raw value.

### Question 2
Your team is debating whether to use Prometheus's pull model (scraping `/metrics`) or push via OpenTelemetry Collector's remote write. List the trade-offs for each approach in a Kubernetes environment.

### Question 3
A dashboard panel shows P99 latency as 200ms, but customers are complaining about slow responses. The panel uses `histogram_quantile(0.99, rate(http_request_duration_seconds_bucket[5m]))`. What could explain the discrepancy? Think about histogram bucket boundaries and sampling.

---

## ✅ Part 5 Complete

You now understand:
- **Prometheus's pull model** — scraping vs. push, and why pull is preferred
- **Metric types** — counter, gauge, histogram, summary, and when to use each
- **PromQL** — instant vectors, range vectors, essential functions, common patterns
- **Architecture** — TSDB, recording rules, alerting rules, Alertmanager
- **.NET integration** — exposing `/metrics` with OpenTelemetry, Prometheus scrape config
- **Exemplars** — bridging metrics to traces for drill-down investigation

Next: **Part 6 — OpenTelemetry Deep Dive**
