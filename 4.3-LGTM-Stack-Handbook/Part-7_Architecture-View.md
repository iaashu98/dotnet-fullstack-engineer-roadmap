# Part 7 — Architecture View

> *"Architecture is not about boxes and arrows on a whiteboard. It is about understanding how data flows, where failures happen, and what trade-offs you have made."*

---

## 1. The Complete Observability Architecture

### End-to-End View

```
┌──────────────────────────────────────────────────────────────────────────────┐
│                           YOUR .NET MICROSERVICES                            │
│                                                                              │
│  ┌─────────────┐  ┌─────────────┐  ┌─────────────┐  ┌─────────────┐       │
│  │OrderService │  │PaymentSvc   │  │InventorySvc │  │NotifySvc    │       │
│  │             │  │             │  │             │  │             │       │
│  │ OTel SDK    │  │ OTel SDK    │  │ OTel SDK    │  │ OTel SDK    │       │
│  │ ┌─────────┐ │  │ ┌─────────┐ │  │ ┌─────────┐ │  │ ┌─────────┐ │       │
│  │ │Traces   │ │  │ │Traces   │ │  │ │Traces   │ │  │ │Traces   │ │       │
│  │ │Metrics  │ │  │ │Metrics  │ │  │ │Metrics  │ │  │ │Metrics  │ │       │
│  │ │Logs     │ │  │ │Logs     │ │  │ │Logs     │ │  │ │Logs     │ │       │
│  │ └────┬────┘ │  │ └────┬────┘ │  │ └────┬────┘ │  │ └────┬────┘ │       │
│  └──────┼──────┘  └──────┼──────┘  └──────┼──────┘  └──────┼──────┘       │
│         │                │                │                │               │
│         └────────────────┼────────────────┼────────────────┘               │
│                          │  OTLP (gRPC)   │                                │
└──────────────────────────┼────────────────┼────────────────────────────────┘
                           │                │
                           ▼                ▼
                ┌─────────────────────────────────┐
                │     OPENTELEMETRY COLLECTOR       │
                │                                   │
                │  Receivers:  OTLP (gRPC + HTTP)  │
                │                                   │
                │  Processors: batch, filter,       │
                │              memory_limiter,      │
                │              attributes           │
                │                                   │
                │  Exporters:                       │
                │    Traces  → OTLP → Tempo         │
                │    Metrics → Remote Write → Prom  │
                │    Logs    → Push API → Loki      │
                └────────┬──────┬──────┬────────────┘
                         │      │      │
              ┌──────────┘      │      └──────────┐
              ▼                 ▼                  ▼
     ┌──────────────┐  ┌──────────────┐  ┌──────────────┐
     │     LOKI     │  │  PROMETHEUS  │  │    TEMPO     │
     │              │  │              │  │              │
     │  Log Storage │  │ Metrics TSDB │  │ Trace Storage│
     │              │  │              │  │              │
     │  Labels +    │  │ Time Series  │  │ Object Store │
     │  Compressed  │  │ + WAL +      │  │ (S3/MinIO)   │
     │  Chunks      │  │ Compaction   │  │ + Columnar   │
     │              │  │              │  │ Search       │
     │  Query:      │  │  Query:      │  │  Query:      │
     │  LogQL       │  │  PromQL      │  │  TraceQL     │
     └──────┬───────┘  └──────┬───────┘  └──────┬───────┘
            │                 │                  │
            └─────────────────┼──────────────────┘
                              │
                              ▼
                    ┌──────────────────┐
                    │     GRAFANA      │
                    │                  │
                    │  Data Sources:   │
                    │  • Loki (LogQL)  │
                    │  • Prom (PromQL) │
                    │  • Tempo(TraceQL)│
                    │                  │
                    │  Features:       │
                    │  • Dashboards    │
                    │  • Explore       │
                    │  • Alerting      │
                    │  • Correlation   │
                    └──────────────────┘
```

---

## 2. Request Flow Inside LGTM

### A Single Request — Step by Step

Let's trace exactly what happens when a user places an order:

**Step 1: HTTP Request Arrives at OrderService**

```
Client → POST /api/orders → OrderService

OTel ASP.NET Core instrumentation:
  → Creates root Activity (Span) with TraceId: abc123
  → Sets attributes: http.request.method=POST, url.path=/api/orders
  → Starts timing
```

**Step 2: OrderService Processes the Request**

```
OrderService business logic executes:
  → Custom ActivitySource creates child span: "ValidateOrder"
  → ILogger emits: "Processing order for customer C-456" (with TraceId abc123)
  → Counter increments: orders_created_total{service="OrderService"}
```

**Step 3: OrderService Calls PaymentService**

```
HttpClient makes POST /api/payments:
  → OTel HttpClient instrumentation creates child span: "HTTP POST payment-service"
  → Injects header: traceparent: 00-abc123-span456-01
  → Starts timing the outbound call
```

**Step 4: PaymentService Receives the Request**

```
PaymentService receives POST /api/payments:
  → OTel ASP.NET Core instrumentation extracts traceparent header
  → Creates new span with SAME TraceId: abc123, ParentSpanId: span456
  → All PaymentService work is now part of trace abc123
```

**Step 5: PaymentService Calls Stripe API**

```
PaymentService makes POST to Stripe:
  → Creates child span: "HTTP POST api.stripe.com/v1/charges"
  → Stripe doesn't propagate OTel context, but that's fine
  → The span captures the outbound call timing
```

**Step 6: Response Returns**

```
Stripe → PaymentService → OrderService → Client

Each span ends as the response flows back:
  → Duration is calculated
  → Status is set (Ok, Error)
  → Attributes are finalized
```

**Step 7: Telemetry Export**

```
Both OrderService and PaymentService:
  → OTel SDK batches all spans, metrics, and logs
  → Exports via OTLP to the Collector every 5 seconds (batch processor)

Collector:
  → Receives OTLP data from both services
  → Processes (batch, filter health checks)
  → Routes: traces → Tempo, metrics → Prometheus, logs → Loki
```

**Step 8: Data Arrives in Backends**

```
Tempo: Receives all spans with TraceId abc123
       Stores as a complete trace with the parent-child span tree

Prometheus: Receives metrics (request count, duration histogram)
            Stores in TSDB with labels and timestamp

Loki: Receives log entries enriched with TraceId abc123
      Indexes labels (service, level), stores log content
```

**Step 9: Grafana Query**

```
Operator opens Grafana:
  → Prometheus dashboard shows error rate spike at 14:32
  → Clicks exemplar → jumps to Tempo trace abc123
  → Sees PaymentService → Stripe span took 12 seconds
  → Clicks Stripe span → sees correlated Loki logs
  → Reads: "Stripe API timeout after 12000ms, retrying..."
  → Root cause identified: Stripe API timeout
```

---

## 3. How .NET Telemetry Travels

### The Complete Data Path

```
┌────────────────────────────────────────────────┐
│            .NET APPLICATION PROCESS             │
│                                                 │
│  Your Code                                      │
│  ┌──────────────────────────────────────────┐   │
│  │ using var activity =                      │   │
│  │   source.StartActivity("ProcessOrder");   │   │
│  │ _meter.CreateCounter("orders.total");     │   │
│  │ _logger.LogInformation("Order {Id}",id);  │   │
│  └──────────┬──────────┬──────────┬─────────┘   │
│             │          │          │              │
│       ┌─────┘    ┌─────┘    ┌─────┘              │
│       ▼          ▼          ▼                    │
│  ┌─────────┐┌─────────┐┌─────────┐              │
│  │Activity ││  Meter  ││ ILogger │              │
│  │Listener ││Listener ││Provider │              │
│  │         ││         ││  Bridge │              │
│  └────┬────┘└────┬────┘└────┬────┘              │
│       │          │          │                    │
│       └──────────┼──────────┘                    │
│                  │                               │
│         ┌────────┴────────┐                      │
│         │  OTel SDK       │                      │
│         │                 │                      │
│         │  - Resource     │                      │
│         │    enrichment   │                      │
│         │  - Sampling     │                      │
│         │  - Batching     │                      │
│         │                 │                      │
│         │  OTLP Exporter  │                      │
│         └────────┬────────┘                      │
│                  │                               │
└──────────────────┼───────────────────────────────┘
                   │
                   │ OTLP/gRPC (port 4317)
                   │ or OTLP/HTTP (port 4318)
                   │
                   ▼
          ┌────────────────┐
          │ OTel Collector │
          └────────────────┘
```

### Key Points About the Data Path

1. **Everything starts with .NET native APIs** — `Activity`, `Meter`, `ILogger`. No OTel-specific code in your business logic.

2. **The OTel SDK registers listeners** on these APIs. When an Activity is created, the SDK captures it. When a Meter records a value, the SDK aggregates it. When ILogger emits a log, the SDK enriches it with trace context.

3. **Resource enrichment** adds service-level metadata (service name, version, environment) to all telemetry — this is how Grafana knows which service emitted which data.

4. **Batching happens in-process** before export. The SDK accumulates telemetry and exports in batches (default: every 5 seconds or when the batch is full).

5. **OTLP is the wire protocol**. Whether you use gRPC (port 4317) or HTTP (port 4318), the data format is the same. gRPC is preferred for performance.

---

## 4. Push vs. Pull Model

### The Fundamental Trade-off

| Aspect | Push (OTel → Collector → Backend) | Pull (Prometheus scrapes /metrics) |
|---|---|---|
| **Direction** | App pushes to Collector | Prometheus pulls from App |
| **Applies to** | Traces, Logs, Metrics | Metrics only |
| **Firewall friendly** | App initiates connection outward | Prometheus must reach the app |
| **Service discovery** | Not needed — app knows the Collector | Required — Prometheus must find targets |
| **Backpressure** | App must handle export failures | Prometheus controls the rate |
| **Short-lived processes** | Works (push before exit) | Fails (Prometheus may not scrape in time) |
| **Kubernetes** | Works everywhere | Natural fit (built-in service discovery) |

### When to Use Each

**Use Push (OTLP via Collector) when:**
- You want a unified pipeline for all three signals
- Your services are behind firewalls or NAT
- You have serverless functions or short-lived batch jobs
- You want centralized telemetry processing (filtering, sampling)

**Use Pull (Prometheus scraping) when:**
- You are in Kubernetes with built-in service discovery
- You want Prometheus's native reliability model ("if I can't scrape you, I know you're down")
- You don't need the Collector's processing capabilities
- You want to keep the metrics path simple and independent

**Hybrid (most common in production):**
- Pull for metrics (Prometheus scrapes /metrics endpoints)
- Push for traces and logs (apps push via OTLP to Collector → Tempo/Loki)

---

## 5. Storage Model

### Where Each Signal Lives

| Signal | Backend | Storage | Retention | Query |
|---|---|---|---|---|
| **Logs** | Loki | Object storage (S3/GCS/MinIO) + BoltDB index | 30–90 days typically | LogQL |
| **Metrics** | Prometheus | Local TSDB (SSD) + optional remote write | 15–90 days typically | PromQL |
| **Traces** | Tempo | Object storage (S3/GCS/MinIO) | 7–30 days typically | TraceQL |

### Storage Cost Comparison

For a system with 15 microservices, each with 3 replicas, in production:

```
LOGS:
  ~50,000 log lines/second
  ~5 GB/day raw
  ~1.5 GB/day compressed (Loki)
  30-day retention: ~45 GB on S3
  Cost: ~$1/month (S3 storage) + compute

METRICS:
  ~10,000 time series
  ~200 MB/day (Prometheus TSDB is extremely space-efficient)
  90-day retention: ~18 GB on SSD
  Cost: SSD storage + compute

TRACES:
  ~5,000 traces/second (sampled to ~500/second)
  ~2 GB/day compressed
  14-day retention: ~28 GB on S3
  Cost: ~$0.65/month (S3 storage) + compute
```

**Compare to Elasticsearch for the same log volume**: ~15 GB/day indexed → 450 GB for 30 days → significantly higher storage and compute costs.

### The Object Storage Advantage

Both Loki and Tempo use object storage (S3, GCS, MinIO) by design. This provides:

1. **Virtually unlimited capacity** — S3 stores petabytes without breaking a sweat
2. **Durability** — 99.999999999% (eleven 9s) for S3
3. **Cost** — $0.023/GB/month for S3 Standard, even less for infrequent access
4. **No operational overhead** — no disks to manage, no RAID to configure, no capacity planning

Prometheus is the exception — it uses local SSD for its TSDB because metrics require very fast sequential write and read performance. For long-term metrics storage, Prometheus can remote-write to Mimir, Thanos, or Cortex, which use object storage.

---

## 6. Network and Port Summary

### Default Ports in the LGTM Stack

| Component | Port | Protocol | Purpose |
|---|---|---|---|
| **OTel Collector** | 4317 | gRPC | OTLP receiver (traces, metrics, logs) |
| **OTel Collector** | 4318 | HTTP | OTLP receiver (traces, metrics, logs) |
| **Prometheus** | 9090 | HTTP | Web UI, PromQL API, remote write |
| **Loki** | 3100 | HTTP | Push API, LogQL API |
| **Tempo** | 3200 | HTTP | Query API (TraceQL) |
| **Tempo** | 4317 | gRPC | OTLP receiver (traces) |
| **Grafana** | 3000 | HTTP | Web UI, API |
| **.NET App** | 8080 | HTTP | Application + /metrics endpoint |

### Network Flow Summary

```
.NET App (8080) ──OTLP/gRPC──► Collector (4317)
                                    │
                    ┌───────────────┼───────────────┐
                    │               │               │
              Push API (3100)  Remote Write (9090)  OTLP (4317)
                    │               │               │
                    ▼               ▼               ▼
                  Loki          Prometheus         Tempo
                    │               │               │
                    └───────┬───────┘───────┬───────┘
                            │               │
                      LogQL (3100)    PromQL (9090)
                      TraceQL (3200)
                            │
                            ▼
                       Grafana (3000)
```

---

## Reflection Questions

### Question 1
Draw the complete data flow for the following scenario: A user makes an API call to OrderService, which calls PaymentService, which calls a PostgreSQL database. Label every connection with the protocol used and the signal types flowing through it.

### Question 2
Your team is deploying the LGTM stack for the first time. The infrastructure lead asks: "Why do we need four separate systems? Can't we just use one database for everything?" Explain the architectural reasoning behind specialized backends.

### Question 3
A junior developer asks why Prometheus uses local SSDs while Loki and Tempo use S3. Explain the data access patterns that make SSD essential for metrics but not for logs and traces.

---

## ✅ Part 7 Complete

You now understand:
- **The complete architecture** — every component, connection, and data flow
- **Request flow** — step-by-step journey of telemetry from .NET code to Grafana
- **Data path** — how .NET APIs (Activity, Meter, ILogger) connect through OTel SDK to the Collector
- **Push vs. Pull** — trade-offs and when to use each model
- **Storage model** — where each signal lives, cost profiles, and the object storage advantage
- **Network topology** — all ports and protocols in the LGTM stack

Next: **Part 8 — Running LGTM Locally**
