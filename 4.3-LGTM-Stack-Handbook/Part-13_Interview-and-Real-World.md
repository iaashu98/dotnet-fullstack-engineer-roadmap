# Part 13 — Interview + Real World

> *"The difference between a developer who has 'used' observability tools and one who truly understands them becomes obvious in the first 5 minutes of an interview."*

---

## 1. Interview Questions

### Fundamentals (Warm-Up)

**Q1: What is the difference between monitoring and observability?**

Monitoring answers predefined questions via thresholds and alerts ("Is CPU > 80%?"). Observability is a system property that lets you ask **arbitrary questions** about internal state from external outputs without deploying new code. Monitoring catches known unknowns; observability helps you investigate unknown unknowns.

**Q2: Explain the three pillars of observability and when you would use each.**

**Logs** — timestamped event records. Use for debugging specific incidents, reading error messages and stack traces. Example: "Why did Order #78542 fail?"

**Metrics** — numerical measurements over time. Use for trends, alerting, and aggregate health. Example: "Is error rate increasing? What is P99 latency?"

**Traces** — request journey across services. Use for identifying which service/operation is slow or failing in a distributed call chain. Example: "Where did this request spend 12 of its 15 seconds?"

No single pillar is sufficient. Their power is in **correlation** — jumping from a metric spike to the trace that caused it, then to the log that explains the error.

**Q3: What is OpenTelemetry and why does it matter?**

OpenTelemetry is a vendor-neutral, open-source observability framework providing a single API/SDK for generating traces, metrics, and logs. It matters because:

1. **No vendor lock-in** — instrument once, export to any backend (Grafana, Datadog, New Relic)
2. **Standardized semantics** — `http.request.method`, `db.system` — consistent attribute names across all services and languages
3. **Auto-instrumentation** — ASP.NET Core, HttpClient, EF Core, gRPC are instrumented automatically
4. **The Collector** — centralized processing pipeline (batching, filtering, sampling, routing)

In .NET, OTel is especially powerful because `Activity`, `Meter`, and `ILogger` **are** the OTel-compatible APIs natively.

---

### Architecture (Mid-Level)

**Q4: Explain the LGTM stack. What does each component do?**

| Component | Signal | Role |
|---|---|---|
| **Loki** | Logs | Log aggregation. Indexes only labels (not content) — 10–100x cheaper than Elasticsearch. Query language: LogQL. |
| **Grafana** | Visualization | Universal dashboard and explore UI. Queries all backends, provides alerting, cross-signal correlation. Not a data store. |
| **Tempo** | Traces | Distributed trace storage on object storage (S3). No indexing required — uses search engine for TraceQL queries. Supports 100% trace capture. |
| **Prometheus** | Metrics | Time series database with pull-based scraping. Powerful PromQL. Designed for reliability — should be the last thing to fail. |

OpenTelemetry Collector sits between applications and backends, receiving OTLP, processing (batch, filter, sample), and routing each signal to the correct backend.

**Q5: How does distributed tracing work across service boundaries?**

1. Service A starts a trace (root span) with a unique Trace ID
2. When Service A calls Service B via HTTP, OTel's HttpClient instrumentation **injects** the `traceparent` header containing the Trace ID and current Span ID
3. Service B's ASP.NET Core instrumentation **extracts** the header and creates a child span with the same Trace ID
4. This propagation continues through all downstream services
5. All spans share the same Trace ID → Tempo assembles them into a complete trace tree
6. The `W3C Trace Context` standard defines the header format, ensuring interoperability across languages and frameworks

**Q6: Why does Loki index labels but not log content? What is the trade-off?**

Loki indexes only label combinations (like `{service="OrderService", level="error"}`). Log content is stored as compressed chunks and searched only at query time.

**Advantage**: Dramatically lower storage and compute costs. The index is tiny compared to full-text indexing (Elasticsearch).

**Trade-off**: Content searches are slower because Loki must decompress and scan chunks. For operational use cases (filter by service + time + keywords), this is fast enough. For complex full-text search with regex across TB of data, Elasticsearch is faster.

**Mitigation**: Use labels for high-frequency filters (service, level, namespace). Put high-cardinality values (order IDs, user IDs) in log content as structured fields, accessed via LogQL's `| json` parser.

---

### Deep Dive (Senior Level)

**Q7: Your system has 20 microservices generating 50,000 traces/second. How do you design your sampling strategy?**

**Approach**: Tail-based sampling in the OTel Collector gateway.

**Policy design**:
1. **Always keep** traces with error spans (status = ERROR) — these are the ones you debug
2. **Always keep** traces with latency > 2s — these indicate performance issues
3. **Drop** health check and readiness probe traces — zero debugging value
4. **Probabilistic sample** 5% of remaining traces — baseline for trend analysis

**Architecture**: OTel Collector DaemonSet agents on each node forward all spans to a Collector gateway deployment (3 replicas). The gateway holds spans in a buffer (`decision_wait: 10s`), evaluates tail sampling policies, and exports only kept traces to Tempo.

**Why tail sampling, not head sampling**: Head sampling (decide at the start) randomly drops traces. You might drop the one trace that had an error. Tail sampling sees the complete trace before deciding — errors and slow traces are always kept.

**Q8: How would you set up SLO-based alerting for an order service?**

**Define the SLO**: 99.9% of requests succeed within 500ms over a 30-day window.

**Error budget**: 0.1% = 43.2 minutes of cumulative failure per 30 days.

**Multi-window burn rate alerts**:
- **Fast burn**: If current error rate would exhaust the budget in <2 days (burn rate > 14x normal), fire P1 alert after 1 hour
- **Slow burn**: If current error rate would exhaust the budget in <5 days (burn rate > 6x), fire P2 alert after 6 hours

**PromQL**:
```promql
# 5-minute error rate
sum(rate(http_server_request_duration_seconds_count{service_name="OrderService",http_response_status_code=~"5.."}[5m]))
/
sum(rate(http_server_request_duration_seconds_count{service_name="OrderService"}[5m]))
```

**Why SLO-based > threshold-based**: Threshold alerts ("error rate > 5%") fire regardless of context. A brief 6% spike during a deployment might be acceptable if your daily error budget is healthy. SLO-based alerting fires only when the error rate threatens your Service Level Agreement.

**Q9: Explain the difference between the push and pull model for metrics. When would you use each?**

**Pull (Prometheus scraping)**: Prometheus periodically scrapes each service's `/metrics` endpoint.
- Advantages: Prometheus controls the rate; instant "service down" detection (scrape fails); natural in Kubernetes (service discovery)
- Disadvantages: Requires network path from Prometheus to service; cannot scrape short-lived jobs

**Push (OTLP via Collector)**: Application pushes metrics to the Collector, which forwards to Prometheus via remote write.
- Advantages: Firewall-friendly (outbound only); works for serverless/batch jobs; unified pipeline with traces and logs
- Disadvantages: "Service down" detection is indirect; backpressure handling needed

**Recommendation**: Hybrid. Pull for long-running Kubernetes services (Prometheus scrapes /metrics). Push for serverless functions, batch jobs, and when you want a single OTel Collector pipeline.

**Q10: A customer reports their order took 15 seconds. Walk through how you would debug this using the LGTM stack.**

1. **Metrics first**: Open the Order Service dashboard → check P99 latency trend. Is this a systemic issue or isolated?

2. **Find the trace**: Go to Tempo → search for traces from Order Service with duration > 10s in the relevant time window. Or if the customer provides an order ID, search Loki for the order ID to find the Trace ID, then open the trace.

3. **Read the waterfall**: The trace shows the complete timing breakdown. Identify which span consumed the most time. Common findings:
   - A downstream service call (Payment, Inventory) was slow
   - A database query took seconds (missing index, deadlock)
   - A retry loop added cumulative latency

4. **Drill into the slow span**: Click the slow span → check attributes (HTTP status, error message). Click "Logs for this span" → read the correlated Loki logs for error details or timeout messages.

5. **Check the downstream service**: If the bottleneck is a downstream service, open that service's dashboard → check its health metrics. Open its traces → see if the slowness originates even further downstream.

6. **Root cause**: Follow the cascade until you find the originating service/operation.

---

## 2. System Design Answers

### "Design an observability platform for a 50-service microservice architecture"

**Telemetry Generation Layer**:
- Every service uses OpenTelemetry .NET SDK
- Auto-instrumentation for HTTP, gRPC, EF Core, messaging
- Custom spans for business logic, custom metrics for KPIs
- Structured JSON logging with ILogger

**Collection Layer**:
- OTel Collector DaemonSet on every K8s node (agent mode) — receives local OTLP, adds K8s metadata
- OTel Collector Deployment (3 replicas, gateway mode) — tail sampling, heavy processing
- Agent → Gateway → Backends

**Storage Layer**:
- Prometheus (2 HA instances) for metrics — 30-day local retention, remote write to Mimir for 1-year retention
- Loki (microservices mode, 3+ ingesters) for logs — S3 backend, 30-day retention
- Tempo (distributed mode, 3+ ingesters) for traces — S3 backend, 14-day retention

**Visualization Layer**:
- Grafana HA (2+ replicas, PostgreSQL backend)
- Pre-configured data sources with cross-signal correlation
- Dashboard hierarchy: Platform → Service → Investigation (Explore)

**Alerting**:
- Prometheus alerting rules → Alertmanager → PagerDuty (P1), Slack (P2-P3)
- SLO-based burn rate alerts for critical services
- Business alerts (no orders, high decline rate)

**Cost Optimization**:
- Loki: labels only, S3 Intelligent-Tiering
- Tempo: tail sample to keep ~5% of traces + 100% of errors/slow
- Prometheus: recording rules to pre-compute expensive queries, downsample in Mimir

---

## 3. Troubleshooting Guide

### Problem: Traces are missing spans

**Symptoms**: Trace shows the API Gateway span but the downstream service spans are missing.

**Root causes and fixes**:
1. **Context propagation broken**: Check that `AddHttpClientInstrumentation()` is registered. This is what injects the `traceparent` header.
2. **ActivitySource not registered**: Your custom `ActivitySource` with name `"MyService.Processing"` must be registered with `.AddSource("MyService.*")`.
3. **Collector not receiving**: Check OTel Collector logs for errors. Verify the endpoint URL is correct.
4. **Sampling dropping spans**: If head sampling is configured, the downstream service may be dropping spans. Ensure consistent sampling decisions (use parent-based sampler).

### Problem: Metrics not appearing in Prometheus

1. **Meter not registered**: `.AddMeter("MyService")` must match the `new Meter("MyService")` name exactly.
2. **Prometheus scrape misconfigured**: Check `prometheus.yml` targets. Verify the service's `/metrics` endpoint returns data: `curl http://service:8080/metrics`.
3. **If using push**: Check OTel Collector → `prometheusremotewrite` exporter config. Verify `--web.enable-remote-write-receiver` is set on Prometheus.

### Problem: Logs not appearing in Loki

1. **OTel logging not configured**: Verify `builder.Logging.AddOpenTelemetry(...)` is called.
2. **Label cardinality too high**: Loki rejects streams with too many unique label combinations. Check Collector → Loki exporter labels.
3. **Loki rate limiting**: Check Loki logs for `rate limit exceeded`. Increase `ingestion_rate_mb` in Loki config.

### Problem: Grafana shows "No data"

1. **Time range**: Ensure the Grafana time picker covers when data was generated. Default is "Last 6 hours" — narrow it.
2. **Data source URL**: Verify data source URLs resolve inside the Grafana container (use container hostnames, not `localhost`).
3. **Query syntax**: Check for PromQL/LogQL/TraceQL errors. Use the Grafana query inspector to see the raw response.

### Problem: High Collector memory usage

1. **No memory limiter**: Always configure `memory_limiter` processor.
2. **Large batch size**: Reduce `send_batch_size` in the `batch` processor.
3. **Tail sampling buffer**: Reduce `num_traces` or `decision_wait` in `tail_sampling`.
4. **Too many exporters**: Each exporter maintains its own buffer. Consolidate or reduce.

---

## 4. Cheat Sheet

### Quick Commands

```bash
# Start LGTM stack
docker compose up -d

# Check all services
docker compose ps

# View component logs
docker logs grafana --tail 50 -f
docker logs otel-collector --tail 50 -f

# Test Loki
curl http://localhost:3100/ready

# Test Tempo
curl http://localhost:3200/ready

# Test Prometheus  
curl http://localhost:9090/-/ready

# Grafana UI
open http://localhost:3000
```

### Query Quick Reference

| Task | Language | Query |
|---|---|---|
| Request rate | PromQL | `rate(http_server_request_duration_seconds_count[5m])` |
| Error rate % | PromQL | `sum(rate(...{status=~"5.."}[5m])) / sum(rate(...[5m])) * 100` |
| P99 latency | PromQL | `histogram_quantile(0.99, rate(..._bucket[5m]))` |
| Error logs | LogQL | `{service_name="OrderService"} \|= "error"` |
| Logs by trace | LogQL | `{service_name=~".+"} \| json \| traceId = "abc123"` |
| Log count/min | LogQL | `count_over_time({level="error"}[1m])` |
| Failed traces | TraceQL | `{ status = error }` |
| Slow traces | TraceQL | `{ duration > 2s }` |
| Service traces | TraceQL | `{ resource.service.name = "OrderService" }` |
| DB slow queries | TraceQL | `{ span.db.system = "postgresql" && duration > 500ms }` |

### .NET OTel Package Cheat Sheet

| Purpose | Package |
|---|---|
| Core hosting | `OpenTelemetry.Extensions.Hosting` |
| ASP.NET Core traces | `OpenTelemetry.Instrumentation.AspNetCore` |
| HttpClient traces | `OpenTelemetry.Instrumentation.Http` |
| EF Core traces | `OpenTelemetry.Instrumentation.EntityFrameworkCore` |
| Runtime metrics | `OpenTelemetry.Instrumentation.Runtime` |
| OTLP exporter | `OpenTelemetry.Exporter.OpenTelemetryProtocol` |
| Prometheus endpoint | `OpenTelemetry.Exporter.Prometheus.AspNetCore` |

### Key Ports

| Port | Component | Protocol |
|---|---|---|
| 3000 | Grafana | HTTP UI |
| 3100 | Loki | HTTP API |
| 3200 | Tempo | HTTP API |
| 4317 | OTel Collector | OTLP gRPC |
| 4318 | OTel Collector | OTLP HTTP |
| 9090 | Prometheus | HTTP API |

---

## 5. Glossary

| Term | Definition |
|---|---|
| **Activity** | .NET's implementation of a trace span (`System.Diagnostics.Activity`) |
| **ActivitySource** | .NET's tracer factory — creates Activities (spans) |
| **Alertmanager** | Prometheus companion that handles deduplication, grouping, routing, and silencing of alerts |
| **Cardinality** | Number of unique label combinations. High cardinality degrades performance in Loki and Prometheus |
| **Context Propagation** | Automatic passing of Trace ID and Span ID across service boundaries via HTTP headers |
| **Exemplar** | A specific trace ID attached to a metric data point, enabling drill-down from metrics to traces |
| **Histogram** | Metric type that tracks value distribution in configurable buckets (used for percentiles) |
| **Head Sampling** | Sampling decision made when a trace starts — simple but may drop interesting traces |
| **Ingester** | Component in Loki/Tempo that buffers data in memory before flushing to storage |
| **LogQL** | Loki's query language — label selectors + pipeline stages for filtering and parsing |
| **LGTM** | Loki + Grafana + Tempo + Mimir/Prometheus — the open-source observability stack |
| **Meter** | .NET's metric factory — creates counters, histograms, gauges (`System.Diagnostics.Metrics.Meter`) |
| **OTLP** | OpenTelemetry Protocol — standard wire format for transmitting traces, metrics, and logs |
| **PromQL** | Prometheus Query Language — instant vectors, range vectors, aggregation functions |
| **Recording Rule** | Pre-computed PromQL expression stored as a new time series (for performance) |
| **RED** | Rate, Errors, Duration — the three key metrics for every service |
| **Remote Write** | Prometheus protocol for pushing metrics to remote storage (Mimir, Cortex, Thanos) |
| **Resource** | OTel concept — metadata about the entity producing telemetry (service name, version, environment) |
| **Scrape** | Prometheus pulling metrics from a target's `/metrics` endpoint |
| **Semantic Conventions** | OTel standardized attribute names (e.g., `http.request.method`, `db.system`) |
| **Span** | A single unit of work in a trace — has start time, duration, attributes, and parent reference |
| **Tail Sampling** | Sampling decision made after a trace completes — keeps errors and slow traces, drops boring ones |
| **Trace** | A directed acyclic graph of spans representing a request's complete journey through a system |
| **TraceQL** | Tempo's query language — find traces by span attributes, duration, status, and structural relationships |
| **TSDB** | Time Series Database — Prometheus's built-in storage engine optimized for time-ordered numerical data |
| **USE** | Utilization, Saturation, Errors — framework for infrastructure monitoring |
| **W3C Trace Context** | Standard format for the `traceparent` HTTP header used in context propagation |
| **WAL** | Write-Ahead Log — durability mechanism used by Prometheus, Loki, and Tempo ingesters |

---

## ✅ Part 13 Complete — Handbook Complete

You have completed the LGTM Stack Handbook. You now have:

1. **Mental models** for observability, three pillars, and when each signal type matters
2. **Deep understanding** of Grafana, Loki, Tempo, Prometheus, and OpenTelemetry
3. **Architectural knowledge** of data flows, push vs. pull, storage models
4. **Practical skills** — running LGTM locally with Docker Compose
5. **Integration expertise** — adding OTel to .NET 8 services with full telemetry
6. **Real-world experience** — multi-service tracing, correlated logs and metrics
7. **Production readiness** — Kubernetes deployment, scaling, alerting strategy
8. **Capstone project** — e-commerce platform with failure simulation and debugging
9. **Interview preparation** — questions, system design answers, and troubleshooting

**You are ready to build, operate, and debug observable .NET systems using the LGTM stack.**
