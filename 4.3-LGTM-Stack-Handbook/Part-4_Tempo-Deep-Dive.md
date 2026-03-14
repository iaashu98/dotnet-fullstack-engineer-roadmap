# Part 4 — Tempo Deep Dive

> *"A trace is not a log with extra steps. It is a causal graph — a complete picture of what happened, in what order, and how long each step took, across every service a request touched."*

---

## 1. What Problem Distributed Tracing Solves

### The Microservice Debugging Problem

You have an e-commerce system with 12 microservices. A customer reports: "My order took 15 seconds to process." You check the OrderService logs — it shows the request took 15 seconds total. But the OrderService itself only spent 50ms on its own logic. The other 14,950ms were spent waiting on downstream services.

Which downstream service was slow? Was it the PaymentService? The InventoryService? The NotificationService? Was it a database query inside one of those services? Was it a retry loop? Was it a network timeout?

Without distributed tracing, answering these questions requires:
1. Manually correlating logs from all 12 services by timestamp and request ID
2. Hoping every service logged the same correlation ID
3. Mentally reconstructing the call chain and timeline

This is error-prone, time-consuming, and increasingly impossible as systems grow.

### What a Trace Gives You

A distributed trace provides a **complete, structured, timing-accurate view** of a single request's journey:

```
Trace ID: a1b2c3d4e5f6

OrderService: POST /orders                              ████████████████████████ 15,000ms
├── OrderService: Validate Request                       █ 12ms
├── OrderService → InventoryService: POST /reserve       ████████████████████ 13,500ms
│   ├── InventoryService: Check Stock                    █ 8ms
│   ├── InventoryService → WarehouseDB: SELECT           ██ 45ms
│   └── InventoryService → WarehouseAPI: Reserve         ███████████████████ 13,400ms  ← BOTTLENECK
│       └── WarehouseAPI: Process Reservation            ███████████████████ 13,380ms
│           └── WarehouseAPI → ExternalSupplier: HTTP    ██████████████████ 13,200ms  ← ROOT CAUSE
├── OrderService → PaymentService: POST /charge          ███ 800ms
│   ├── PaymentService → StripeAPI: Charge               ██ 650ms
│   └── PaymentService → PaymentDB: INSERT               █ 120ms
└── OrderService → NotificationService: POST /notify     █ 180ms
    └── NotificationService → SendGrid: Email            █ 150ms
```

In 5 seconds of looking at this trace, you know:
- The WarehouseAPI's call to an external supplier took 13.2 seconds
- This is the root cause of the 15-second order processing time
- The PaymentService and NotificationService are performing normally
- The database queries are all fast

No log searching. No guessing. No SSHing into containers.

---

## 2. Trace Anatomy

### Core Concepts

**Trace**: The complete journey of a request through your system. Identified by a unique **Trace ID** (128-bit hex string like `a1b2c3d4e5f67890a1b2c3d4e5f67890`).

**Span**: A single unit of work within a trace. Each span represents one operation (an HTTP call, a database query, a message publish). Every span has:
- **Trace ID** — which trace it belongs to
- **Span ID** — its own unique identifier
- **Parent Span ID** — the span that initiated this work (creating the tree structure)
- **Operation Name** — what the span represents (`HTTP POST /orders`, `SQL SELECT`, `RabbitMQ Publish`)
- **Start Time** — when the operation started (nanosecond precision)
- **Duration** — how long the operation took
- **Status** — OK, ERROR, or UNSET
- **Attributes/Tags** — key-value metadata (`http.method=POST`, `http.status_code=200`, `db.system=postgresql`)
- **Events** — timestamped annotations within the span (log-like messages attached to the span timeline)

**Root Span**: The first span in a trace — typically the entry point (e.g., the API gateway receiving the HTTP request). It has no parent.

**Child Span**: A span created by another span. When OrderService calls PaymentService, OrderService's HTTP client call creates a child span. PaymentService's request handler creates another child span linked to the same trace.

### How Context Propagates

The magic of distributed tracing is **context propagation** — automatically passing the Trace ID across service boundaries.

When your .NET OrderService makes an HTTP call to PaymentService:

1. OpenTelemetry's `HttpClient` instrumentation intercepts the outgoing request
2. It creates a new child span for the HTTP call
3. It injects the Trace ID and Span ID into HTTP headers:
   ```
   traceparent: 00-a1b2c3d4e5f67890a1b2c3d4e5f67890-b1c2d3e4f5a67890-01
   ```
4. PaymentService receives the request
5. OpenTelemetry's ASP.NET Core instrumentation extracts the `traceparent` header
6. It creates a new span with the extracted Trace ID and Parent Span ID
7. All PaymentService's work is now linked to the same trace

This propagation happens automatically via the **W3C Trace Context** standard (the `traceparent` header format). You do not write propagation code — OpenTelemetry handles it for all HTTP, gRPC, and messaging protocols.

```
OrderService                         PaymentService
┌──────────────────┐                 ┌──────────────────┐
│ Span: POST /order│                 │                  │
│ TraceID: abc123  │                 │                  │
│                  │ HTTP POST /pay  │                  │
│  ┌──────────┐   │ ─────────────►  │ Span: POST /pay  │
│  │ HTTP call│   │ traceparent:    │ TraceID: abc123  │
│  │ span     │   │ abc123-def456   │ ParentID: def456 │
│  └──────────┘   │                 │                  │
└──────────────────┘                 └──────────────────┘
```

---

## 3. Tempo Architecture

### Design Philosophy

Tempo follows a philosophy similar to Loki: **minimize indexing to minimize cost**.

Traditional tracing backends (Jaeger with Elasticsearch, Zipkin with Cassandra) index trace data — service names, operation names, tags, durations. This indexing makes search fast but makes storage expensive.

Tempo takes a different approach:

> **Store traces in object storage (S3/GCS). Index only the Trace ID. Search by attributes using a columnar search engine.**

This means:
- **Looking up a specific trace by ID** is extremely fast (indexed lookup)
- **Searching for traces by attributes** (find all traces with errors in OrderService) uses TraceQL's search engine, which scans columnar data efficiently
- **Storage is cheap** because traces go into object storage (S3/GCS), not an operational database

### Components

```
                    ┌─────────────────────────────┐
                    │          TEMPO               │
                    │                              │
    Push traces ───►│  ┌─────────────┐            │
    (OTLP gRPC)     │  │ Distributor  │            │
                    │  │              │            │
                    │  │ Consistent   │            │
                    │  │ hash ring    │            │
                    │  └──────┬───────┘            │
                    │         │                    │
                    │         ▼                    │
                    │  ┌─────────────┐            │
                    │  │  Ingester   │            │
                    │  │              │            │
                    │  │ Buffers      │            │
                    │  │ traces in    │            │
                    │  │ memory       │            │
                    │  │              │            │
                    │  │ Writes       │──────────► Object Storage
                    │  │ blocks       │            (S3, GCS, MinIO)
                    │  └─────────────┘            │
                    │                              │
    Search ────────►│  ┌─────────────┐            │
    (TraceQL)       │  │  Querier    │            │
                    │  │              │            │
                    │  │ Reads blocks │◄──────────  Object Storage
                    │  │ Evaluates   │             │
                    │  │ TraceQL     │             │
                    │  └─────────────┘            │
                    │                              │
                    │  ┌─────────────┐            │
                    │  │  Compactor  │            │
                    │  │              │            │
                    │  │ Merges small │            │
                    │  │ blocks into  │            │
                    │  │ large blocks │            │
                    │  └─────────────┘            │
                    │                              │
                    │  ┌─────────────┐            │
                    │  │ Metrics     │            │
                    │  │ Generator   │            │
                    │  │              │            │
                    │  │ Generates   │            │
                    │  │ RED metrics │            │
                    │  │ from spans  │────────────► Prometheus
                    │  │ (service    │             (remote write)
                    │  │  graphs)    │            │
                    │  └─────────────┘            │
                    └─────────────────────────────┘
```

### The Metrics Generator

Tempo has a unique feature: the **Metrics Generator**. It analyzes incoming spans and generates metrics:

- **Service Graph metrics** — relationships between services (OrderService → PaymentService), request rates, error rates, and latency for each edge
- **Span metrics** — RED metrics (Rate, Errors, Duration) derived from spans, without needing separate metric instrumentation

These metrics are pushed to Prometheus via remote write. In Grafana, this enables:
- A **Service Map** panel showing all services and their dependencies as a graph
- **Automatic RED dashboards** without any Prometheus instrumentation in your code

---

## 4. TraceQL — The Query Language

### Finding Traces by ID

The simplest query — look up a specific trace:

```traceql
{ traceID = "a1b2c3d4e5f67890" }
```

### Finding Traces by Attributes

```traceql
# Traces where any span has an error
{ status = error }

# Traces from a specific service
{ resource.service.name = "OrderService" }

# Traces with slow spans
{ duration > 2s }

# Traces with specific HTTP details
{ span.http.method = "POST" && span.http.status_code >= 500 }

# Traces involving database operations
{ span.db.system = "postgresql" }

# Traces where a specific operation was slow
{ name = "HTTP POST" && resource.service.name = "PaymentService" && duration > 1s }
```

### Structural Queries

TraceQL supports structural queries that match span relationships:

```traceql
# Find traces where OrderService called PaymentService AND it was slow
{ resource.service.name = "OrderService" } >> { resource.service.name = "PaymentService" && duration > 500ms }

# >> means "is an ancestor of" (parent, grandparent, etc.)

# Find traces where a database call happened inside a specific service
{ resource.service.name = "OrderService" } >> { span.db.system = "postgresql" && duration > 100ms }
```

### Aggregate Queries

```traceql
# Count traces by service that had errors
{ status = error } | count() by (resource.service.name)

# Average duration of spans by operation
{ resource.service.name = "OrderService" } | avg(duration) by (name)
```

---

## 5. Sampling Strategies

### Why Sampling Matters

A high-traffic service handling 10,000 requests/second generates 10,000+ traces per second. Storing every single trace is expensive, even with cheap object storage. Sampling reduces the volume while preserving debugging utility.

### Head-Based Sampling

The decision to sample is made **at the start** of the request (the "head" of the trace):

```
# Sample 10% of traces
Request arrives → Random number < 0.10? → Yes: trace all spans → No: drop all spans
```

**Pros**: Simple, consistent (all spans in a trace are either kept or dropped)
**Cons**: You might drop the interesting traces (errors, slow requests)

### Tail-Based Sampling

The decision is made **after** the trace is complete (the "tail"), based on the full trace data:

```
Trace complete → Contains error spans? → Yes: keep
                 Duration > 5s? → Yes: keep
                 Health check? → No: drop
                 Otherwise → Sample 5%
```

**Pros**: Keeps interesting traces (errors, slow requests), drops boring ones
**Cons**: More complex, requires buffering complete traces before deciding

Tail-based sampling is implemented in the **OpenTelemetry Collector**, not in your application. The Collector buffers traces, evaluates policies, and forwards only the kept traces to Tempo.

```yaml
# OTel Collector config for tail-based sampling
processors:
  tail_sampling:
    decision_wait: 10s
    policies:
      - name: errors
        type: status_code
        status_code: { status_codes: [ERROR] }
      - name: slow-traces
        type: latency
        latency: { threshold_ms: 2000 }
      - name: health-checks-drop
        type: string_attribute
        string_attribute:
          key: http.route
          values: ["/health", "/ready"]
          enabled_regex_matching: true
          invert_match: true
      - name: percentage-sample
        type: probabilistic
        probabilistic: { sampling_percentage: 5 }
```

### Tempo's Advantage: Store Everything, Search Later

Because Tempo uses cheap object storage, some teams choose to **store 100% of traces** and not sample at all. This is viable for moderate-traffic systems (up to ~10,000 traces/second). The cost of S3 storage is low enough that keeping everything is cheaper than building and maintaining complex sampling logic.

For high-traffic systems, tail-based sampling in the Collector remains the recommended approach.

---

## 6. Trace-to-Logs and Trace-to-Metrics

### The Correlation Pattern

Tempo's most powerful feature is its integration with Loki and Prometheus:

**Trace → Logs**: Click on a trace span in Grafana → see the Loki logs emitted during that span's execution, filtered by Trace ID and time range.

**Trace → Metrics**: Click on a trace span → see the Prometheus metrics for that service during that time window.

**Logs → Trace**: See a log line in Loki with a Trace ID → click the Trace ID → jump to the full trace in Tempo.

**Metrics → Trace**: See a metric spike in Prometheus → click an exemplar point → jump to the specific trace that caused the spike.

This cross-signal navigation is configured in Grafana's data source provisioning (covered in Part 2) and requires that your .NET application emits correlated telemetry — which OpenTelemetry handles automatically.

---

## Reflection Questions

### Question 1
A teammate says: "We already log request IDs across services. Why do we need distributed tracing?" Explain three specific capabilities that structured traces provide that log-based correlation cannot, even with perfect request ID logging.

### Question 2
Your system processes 5,000 requests/second. Your CTO asks whether you should use head-based or tail-based sampling, and what sampling rate to use. Walk through your reasoning, considering cost, debugging needs, and operational complexity.

### Question 3
Explain how Tempo's Metrics Generator eliminates the need for certain Prometheus instrumentation in your application code. What metrics does it generate, and what is the architectural trade-off?

---

## ✅ Part 4 Complete

You now understand:
- **Distributed tracing** — what problem it solves versus logs
- **Trace anatomy** — traces, spans, context propagation via W3C Trace Context
- **Tempo architecture** — distributor, ingester, querier, compactor, metrics generator
- **TraceQL** — finding traces by attributes, structural queries, aggregations
- **Sampling** — head-based vs. tail-based, trade-offs, and Tempo's "store everything" option
- **Cross-signal correlation** — trace-to-logs, trace-to-metrics, exemplars

Next: **Part 5 — Prometheus Deep Dive**
