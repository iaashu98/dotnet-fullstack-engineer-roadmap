# Part 3 — Loki Deep Dive

> *"Loki is Prometheus, but for logs. It indexes labels, not log content. This single design decision makes it 10–100x cheaper than Elasticsearch — and changes how you think about log architecture."*

---

## 1. What Problem Loki Solves

### The Elasticsearch Tax

Before Loki, the dominant log aggregation stack was the **ELK stack** (Elasticsearch, Logstash, Kibana). Elasticsearch indexes the **full content** of every log line — every word, every field, every value. This makes full-text search incredibly fast, but the cost is enormous:

- **Storage**: Elasticsearch indexes can be 2–5x larger than the raw log data
- **Compute**: Indexing billions of log lines per day requires significant CPU and memory
- **Operations**: Running Elasticsearch in production requires dedicated expertise to manage shards, replicas, index lifecycle, and cluster health
- **Cost**: Teams routinely spend $10,000–$50,000/month on Elasticsearch infrastructure for log storage alone

Most teams use 10% of this indexing capability. They search logs by service name, time range, and maybe a few keywords. They rarely need full-text search across every field.

### Loki's Insight

Loki's design is built on a radical insight:

> **Index only the labels (metadata). Store the log content as compressed chunks. Search the content only when needed.**

This is the exact same trade-off Prometheus makes for metrics. Prometheus does not index metric values — it indexes label combinations and stores the time series values efficiently. Loki applies this philosophy to logs.

The result:
- **Storage costs drop by 10–100x** compared to Elasticsearch
- **Operational complexity drops significantly** — Loki is simpler to run
- **Log ingestion throughput increases** — less indexing overhead
- **The trade-off**: full-text search is slower because Loki must scan log content at query time. But for most operational use cases (searching by service, time range, and a few keywords), this is fast enough.

---

## 2. Loki Architecture

### Core Components

Loki is composed of several internal components that can run together (single binary/monolithic mode) or separately (microservices mode for scale):

```
                    ┌─────────────────────────────┐
                    │         LOKI                 │
                    │                              │
    Push logs ─────►│  ┌─────────────┐            │
    (via API)       │  │ Distributor  │            │
                    │  │             │            │
                    │  │ Validates    │            │
                    │  │ Rate limits  │            │
                    │  └──────┬──────┘            │
                    │         │                    │
                    │         ▼                    │
                    │  ┌─────────────┐            │
                    │  │  Ingester   │            │
                    │  │             │            │
                    │  │ Builds      │            │
                    │  │ chunks in   │            │
                    │  │ memory      │            │
                    │  │             │            │
                    │  │ Flushes to  │──────────► Object Storage
                    │  │ storage     │            (S3, GCS, MinIO)
                    │  └─────────────┘            │
                    │                              │
    Query logs ────►│  ┌─────────────┐            │
    (via LogQL)     │  │  Querier    │            │
                    │  │             │            │
                    │  │ Reads index │◄──────────  Object Storage
                    │  │ and chunks  │             │
                    │  │             │            │
                    │  │ Executes    │            │
                    │  │ LogQL       │            │
                    │  └─────────────┘            │
                    │                              │
                    │  ┌─────────────┐            │
                    │  │  Compactor  │            │
                    │  │             │            │
                    │  │ Merges and  │            │
                    │  │ deduplicates│            │
                    │  │ index files │            │
                    │  └─────────────┘            │
                    └─────────────────────────────┘
```

**Distributor**: Receives incoming log streams via HTTP/gRPC push API. Validates labels, enforces rate limits, and distributes log entries to ingesters using consistent hashing.

**Ingester**: Receives log entries from the distributor. Builds compressed chunks in memory. When chunks reach a size or time threshold, flushes them to long-term object storage (S3, GCS, or local filesystem).

**Querier**: Executes LogQL queries. First checks the ingesters for recent data still in memory, then reads chunks from object storage for older data. Decompresses chunks and scans log content.

**Compactor**: Background process that merges small index files into larger ones and handles retention (deleting data older than the configured retention period).

### The Label Model

Labels are the foundation of Loki's data model. Every log stream is uniquely identified by its label set:

```
{service="OrderService", environment="production", namespace="ecommerce"}
```

All log lines with the same label set form a **stream**. Loki indexes **only the label names and values**, not the log content.

**What this means practically:**
- Querying by labels is fast (indexed lookup)
- Querying by log content is slower (requires scanning chunk data)
- The number of unique label combinations (cardinality) must be kept manageable

### Cardinality: The Most Important Concept

**Cardinality** = the number of unique label combinations.

```
# LOW cardinality (good) — ~50 streams
{service="OrderService", environment="production"}    # 1 stream
{service="PaymentService", environment="production"}  # 1 stream
{service="OrderService", environment="staging"}       # 1 stream
# ~10 services × ~3 environments × ~2 namespaces = ~60 streams

# HIGH cardinality (bad) — millions of streams
{service="OrderService", user_id="user_12345"}        # 1 stream per user!
{service="OrderService", user_id="user_12346"}        # another stream
{service="OrderService", user_id="user_12347"}        # and another...
# 10 services × 1 million users = 10 million streams — DISASTER
```

**Rule**: Labels should identify the **source** of the log (which service, which environment, which pod), not the **content** of the log (which user, which order ID, which request ID).

High-cardinality values like user IDs, request IDs, and order IDs belong **inside the log message** as structured fields, not as labels.

```csharp
// GOOD: service is a label, orderId is in the log message
_logger.LogInformation("Order {OrderId} created for user {UserId}", orderId, userId);
// Loki label: {service="OrderService"}
// Log content: Order 78542 created for user user_123

// BAD: orderId as a label → creates a new stream for every order
// This would explode Loki's index
```

---

## 3. LogQL — The Query Language

### Stream Selection

Every LogQL query starts with selecting streams by labels:

```logql
# Exact match
{service="OrderService"}

# Regex match
{service=~"Order.*"}

# Not equal
{service!="HealthCheck"}

# Combine selectors
{service="OrderService", environment="production", level="error"}
```

### Pipeline Stages

After selecting streams, you pipe results through filter and transformation stages:

```logql
# Text filter — include lines containing "timeout"
{service="OrderService"} |= "timeout"

# Negative text filter — exclude health check logs
{service="OrderService"} != "healthcheck"

# Regex filter
{service="OrderService"} |~ "order_id=\\d+"

# JSON parser — extract fields from JSON log lines
{service="OrderService"} | json

# After parsing, filter by extracted fields
{service="OrderService"} | json | status_code >= 500

# Label filter after parsing
{service="OrderService"} | json | response_time > 1000

# Line format — restructure the output
{service="OrderService"} | json | line_format "{{.timestamp}} [{{.level}}] {{.message}}"
```

### Metric Queries

LogQL can also produce metrics from log data:

```logql
# Count of error logs per minute, grouped by service
count_over_time({level="error"}[1m])

# Rate of log lines per second
rate({service="OrderService"}[5m])

# Sum of a numeric field extracted from logs
sum by (service) (
  sum_over_time({service=~".+"} | json | unwrap response_bytes [5m])
)

# Quantile of response times from structured logs
quantile_over_time(0.99, {service="OrderService"} | json | unwrap response_time_ms [5m])
```

### Query Patterns for .NET Services

```logql
# All exceptions from any .NET service
{namespace="ecommerce"} |= "Exception"

# All EF Core slow queries (over 1 second)
{service=~".+"} |= "Executed DbCommand" | json | unwrap elapsed_ms | elapsed_ms > 1000

# Find all logs for a specific trace
{namespace="ecommerce"} | json | traceId = "abc123def456"

# Count HTTP 500 responses per service per minute
count_over_time(
  {namespace="ecommerce"} | json | status_code = 500 [1m]
) by (service)

# Find slow API responses and show the endpoint
{service="OrderService"} | json | response_time_ms > 2000
  | line_format "{{.method}} {{.path}} took {{.response_time_ms}}ms"
```

---

## 4. Loki and .NET — The Integration Path

### How Logs Get to Loki

There are three common patterns for sending .NET logs to Loki:

**Pattern 1: OpenTelemetry Collector (Recommended)**

```
.NET App → ILogger → OTel SDK → OTLP → OTel Collector → Loki Push API → Loki
```

This is the pattern we will implement in Part 9. The OTel Collector handles batching, retry, and protocol translation.

**Pattern 2: Serilog Sink**

```
.NET App → Serilog → Serilog.Sinks.Grafana.Loki → Loki Push API → Loki
```

Direct push from the app to Loki using Serilog. Simpler but less flexible — no central processing or routing.

**Pattern 3: Log file → Promtail/Alloy**

```
.NET App → ILogger → Console/File → Promtail/Grafana Alloy → Loki Push API → Loki
```

The app writes logs to stdout or a file. A sidecar agent (Promtail or Grafana Alloy) tails the files and pushes to Loki. Common in Kubernetes where stdout is the default log output.

### Structured Logging Is Non-Negotiable

For Loki to be useful, your logs **must** be structured (JSON):

```csharp
// GOOD: structured logging with semantic fields
_logger.LogInformation("Order {OrderId} created. Amount: {Amount}, PaymentMethod: {PaymentMethod}",
    order.Id, order.Amount, order.PaymentMethod);

// Output (JSON):
// {"timestamp":"2024-03-14T10:23:45Z","level":"Information",
//  "message":"Order 78542 created. Amount: 149.99, PaymentMethod: CreditCard",
//  "OrderId":78542,"Amount":149.99,"PaymentMethod":"CreditCard",
//  "traceId":"abc123","spanId":"def456","service":"OrderService"}
```

```csharp
// BAD: unstructured string concatenation
_logger.LogInformation($"Order {order.Id} created with amount {order.Amount}");

// Output: "Order 78542 created with amount 149.99"
// Cannot parse fields, cannot filter by OrderId, cannot aggregate by PaymentMethod
```

With structured JSON logs, LogQL's `| json` parser can extract any field and use it for filtering, aggregation, or metric computation.

---

## 5. Retention, Storage, and Multi-Tenancy

### Storage Backends

Loki supports multiple storage backends:

| Backend | Use Case | Cost |
|---------|----------|------|
| **Local filesystem** | Development, single-node | Free |
| **Amazon S3** | Production on AWS | ~$0.023/GB/month |
| **Google Cloud Storage** | Production on GCP | ~$0.020/GB/month |
| **Azure Blob Storage** | Production on Azure | ~$0.018/GB/month |
| **MinIO** | Self-hosted S3-compatible | Free (compute cost only) |

Using object storage for log data is why Loki is so cost-effective. Object storage costs are 10–100x less than running Elasticsearch clusters.

### Retention

Loki supports retention policies that automatically delete old data:

```yaml
# loki-config.yaml
limits_config:
  retention_period: 30d      # keep logs for 30 days

compactor:
  retention_enabled: true     # enable automatic deletion
  retention_delete_delay: 2h  # safety delay before deletion
```

### Multi-Tenancy

Loki supports multi-tenancy via the `X-Scope-OrgID` header:

```
# Team A's logs
POST /loki/api/v1/push
X-Scope-OrgID: team-a

# Team B's logs
POST /loki/api/v1/push
X-Scope-OrgID: team-b
```

Each tenant's data is isolated. This is useful in platform engineering scenarios where a shared observability stack serves multiple teams.

---

## Reflection Questions

### Question 1
Your team is currently using Elasticsearch for logs and spending $15,000/month. Your CTO asks you to evaluate Loki as a replacement. What is the single most important architectural difference that would reduce costs, and what capability would you lose compared to Elasticsearch?

### Question 2
A junior developer adds `user_id` as a Loki label because they want to quickly filter logs by user. Explain why this is a cardinality bomb, what symptoms the team would see, and what the correct approach is.

### Question 3
You need to find all logs related to a specific failed order across 8 microservices. The order ID is logged as a structured field (not a label). Write the LogQL query that would find these logs, and explain why this query is slower than a label-based filter.

---

## ✅ Part 3 Complete

You now understand:
- **Loki's design philosophy** — index labels, not content, for dramatically lower cost
- **Architecture** — distributor, ingester, querier, compactor, and object storage
- **Label model and cardinality** — low-cardinality labels for stream identity, high-cardinality values in log content
- **LogQL** — stream selection, pipeline stages, text/JSON parsing, metric queries
- **.NET integration paths** — OTel Collector (recommended), Serilog sink, or file-based agent
- **Storage and retention** — object storage backends, configurable retention periods

Next: **Part 4 — Tempo Deep Dive**
