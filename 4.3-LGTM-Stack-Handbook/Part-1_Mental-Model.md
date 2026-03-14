# Part 1 — Mental Model

> *"You cannot fix what you cannot see. You cannot understand what you cannot correlate. Observability is not about collecting data — it is about asking questions you haven't thought of yet."*

---

## Who This Part Is For

You are a .NET backend engineer. You have built APIs, you have deployed services, you have written `Console.WriteLine` or `_logger.LogInformation` when things went wrong. Maybe you have used Application Insights or CloudWatch. You know what logging is.

But you have never built a system where you can trace a single HTTP request as it travels through 5 microservices, correlate that trace with the logs each service emitted, and overlay the CPU/memory metrics of every container that was involved — all from a single dashboard, in real time.

This part builds the mental foundation for everything that follows. There is no code here. That is intentional. You cannot configure an observability stack if you do not understand what problem it solves, why traditional logging fails at scale, and how the pieces fit together.

By the end of this part, you should be able to stand at a whiteboard and explain the LGTM stack to a team that has never heard of it — clearly, confidently, and with architectural precision.

---

## 1. What Is Observability?

### The Word Everyone Misuses

"Observability" has become one of the most overloaded words in software engineering. Teams say "we need observability" when they mean "we need better logging." Vendors sell "observability platforms" that are just log aggregators with a dashboard. Conference talks use "observability" and "monitoring" interchangeably as if they were synonyms.

They are not.

Let's be precise.

### Monitoring vs. Observability

**Monitoring** answers predefined questions:
- Is the CPU above 80%?
- Is the API returning 500 errors?
- Is the database connection pool exhausted?

You set up monitoring by defining thresholds and alerts in advance. When a known condition occurs, an alert fires. Monitoring works well for **known failure modes** — the ones you have seen before and have written rules for.

**Observability** answers questions you have not asked yet:
- Why did this specific user's request take 12 seconds when the P99 is 200ms?
- Which of my 15 microservices introduced the latency?
- Why did Order #78542 succeed in staging but fail in production?

Observability is the property of a system that allows you to understand its internal state by examining its external outputs. It comes from control theory — a system is "observable" if you can determine its internal state from its outputs without needing to modify the system itself.

### The Definition That Matters

> **Observability = the ability to ask arbitrary questions about your system's behavior without deploying new code.**

Read that again. This is the key distinction:

| | Monitoring | Observability |
|---|---|---|
| **Question type** | Predefined ("Is X above threshold?") | Ad-hoc ("Why did X happen for this user?") |
| **Setup** | Configure alerts and dashboards in advance | Instrument once, query in any dimension later |
| **Failure mode** | Known unknowns ("I know the DB can go down") | Unknown unknowns ("I didn't know Service C retries could cause a cascade") |
| **Data model** | Aggregated metrics, sampled logs | High-cardinality, correlated signals |
| **Investigation** | Look at dashboard, check alerts | Explore, drill down, correlate across signals |

### Why This Matters for .NET Engineers

You have built .NET microservices. You know that in a distributed system:
- A single user request may touch 5–10 services
- Each service may call databases, caches, message brokers, and external APIs
- Failures can cascade in ways you never anticipated
- Performance issues may originate in a service three hops away from the one showing symptoms

In this world, monitoring gives you **"something is wrong."** Observability gives you **"here is exactly what went wrong, where, and why."**

---

## 2. Logs vs. Metrics vs. Traces — The Three Pillars

Every observability system is built on three fundamental signal types. Understanding what each signal captures — and what it does not — is essential before you configure any tool.

### Logs: The Story of What Happened

A **log** is a timestamped, immutable record of a discrete event.

```
2024-03-14T10:23:45.123Z [INFO] OrderService | OrderCreated | OrderId=78542 | UserId=user_123 | Amount=149.99
2024-03-14T10:23:45.456Z [ERROR] PaymentService | PaymentFailed | OrderId=78542 | Reason=InsufficientFunds
```

**What logs are good at:**
- Recording what happened at a specific moment
- Capturing error messages and stack traces
- Providing context-rich, human-readable event descriptions
- Debugging specific incidents after the fact

**What logs are bad at:**
- Answering aggregate questions ("What is the average order processing time?")
- Showing trends over time ("Is latency increasing?")
- Correlating events across services ("What happened to this request in all 5 services?")
- Performing efficiently at high volume (storing and querying billions of log lines is expensive)

**Log in .NET:**

```csharp
_logger.LogInformation("Order {OrderId} created for user {UserId} with amount {Amount}",
    order.Id, order.UserId, order.Amount);
```

The key insight: **a log tells you what one service did at one moment.** It does not tell you what happened before or after in other services.

### Metrics: The Pulse of System Health

A **metric** is a numerical measurement of system behavior over time.

```
http_request_duration_seconds{service="OrderService", method="POST", path="/orders", status="200"} = 0.145
http_requests_total{service="OrderService", method="POST", path="/orders", status="500"} = 47
system_cpu_usage_percent{instance="order-service-pod-3"} = 73.2
```

**What metrics are good at:**
- Showing trends and patterns over time (latency increasing over the last 2 hours)
- Enabling alerting on thresholds (CPU > 80%, error rate > 5%)
- Aggregating across many instances (average response time across 10 pods)
- Being extremely storage-efficient (a number + labels + timestamp is tiny)

**What metrics are bad at:**
- Telling you WHY something happened (you know latency spiked, but not for which request)
- Providing request-level detail (metrics are aggregated, not per-request)
- Capturing rich context (you can't attach a stack trace to a metric)

**Metric in .NET:**

```csharp
private static readonly Counter<int> _ordersCreated =
    Meter.CreateCounter<int>("orders.created", "orders", "Number of orders created");

_ordersCreated.Add(1, new KeyValuePair<string, object?>("payment_method", "credit_card"));
```

The key insight: **a metric tells you the aggregate health of your system, but not the story of any individual request.**

### Traces: The Journey of a Request

A **trace** is a record of the complete journey of a single request as it travels through your distributed system.

```
Trace ID: abc123def456
├── [Span] API Gateway → OrderService (POST /orders) ........... 145ms
│   ├── [Span] OrderService → Database (INSERT orders) ........ 23ms
│   ├── [Span] OrderService → PaymentService (POST /pay) ...... 89ms
│   │   ├── [Span] PaymentService → Stripe API (charge) ....... 67ms
│   │   └── [Span] PaymentService → Database (INSERT payments)   12ms
│   └── [Span] OrderService → NotificationService (POST /notify) 8ms
│       └── [Span] NotificationService → SendGrid (email) ..... 5ms
```

**What traces are good at:**
- Showing the complete path of a request across all services
- Identifying exactly which service or operation is slow
- Revealing dependency relationships between services
- Enabling root cause analysis for distributed failures

**What traces are bad at:**
- Showing aggregate system health (a trace is one request, not a trend)
- Being cost-effective at 100% sampling (capturing every single trace in a high-traffic system is expensive)
- Answering questions that are not tied to a specific request flow

**Trace in .NET:**

```csharp
using var activity = ActivitySource.StartActivity("ProcessOrder");
activity?.SetTag("order.id", orderId);
activity?.SetTag("order.amount", amount);

// All downstream HTTP calls automatically get child spans
// when OpenTelemetry is configured
var result = await _paymentClient.ChargeAsync(orderId, amount);

activity?.SetTag("payment.status", result.Status);
```

The key insight: **a trace tells you the complete story of one request across all services, but says nothing about overall system health.**

### Why You Need All Three

No single signal type is sufficient. They are complementary:

| Question | Signal |
|----------|--------|
| "Is the system healthy right now?" | **Metrics** — check dashboards and alerts |
| "What happened when Order #78542 failed?" | **Logs** — search for the order ID, read the error messages |
| "Where did Order #78542 spend most of its time?" | **Traces** — view the trace waterfall, identify the slow span |
| "Is latency increasing for the /orders endpoint?" | **Metrics** — look at the P99 histogram over time |
| "Why is latency increasing?" | **Traces** — sample recent slow traces, find common slow spans |
| "What error did the PaymentService throw?" | **Logs** — find the structured log entry with the stack trace |

The power of modern observability is **correlation** — jumping from a metric spike to the traces that caused it, then from a trace span to the logs that explain the error. This is what the LGTM stack enables.

---

## 3. Why Logging Is Not Enough

### The Logger's Comfort Zone

Every .NET developer starts with logging. It is comfortable, familiar, and immediately useful:

```csharp
try
{
    var order = await _orderRepository.CreateAsync(request);
    _logger.LogInformation("Order {OrderId} created successfully", order.Id);
}
catch (Exception ex)
{
    _logger.LogError(ex, "Failed to create order for user {UserId}", request.UserId);
    throw;
}
```

This works beautifully for a monolith. Open your log file, search for the order ID, read the output. Debug complete.

But the moment your system becomes distributed, logging alone starts failing in predictable and painful ways.

### Failure Mode 1: The Needle in the Haystack

Your e-commerce platform has 12 microservices. Each service logs to its own output. A customer reports that their order failed. To investigate, you need to:

1. SSH into the OrderService container → search logs for the order ID
2. Find a log entry saying "Forwarded to PaymentService" → SSH into PaymentService → search for the order ID (hopefully it was logged)
3. Find that PaymentService called InventoryService → SSH into InventoryService → search again
4. Discover that InventoryService timed out calling the Warehouse API → SSH into the Warehouse Service → find a log entry about a database deadlock

You have spent 45 minutes SSH-ing into 4 different containers, searching through 4 different log streams, manually correlating events by order ID — which may not even be consistently logged across all services.

### Failure Mode 2: The Aggregate Blindness

Your CEO asks: "How many orders failed in the last 24 hours, and what were the top 3 failure reasons?"

With logs alone, answering this requires:
1. Aggregating all log entries from all instances of all services
2. Parsing the semi-structured text to extract "failed" events
3. Categorizing failure reasons (which are inconsistently formatted across services)
4. Counting occurrences

This is possible but slow, expensive, and brittle. A metrics counter like `orders_failed_total{reason="payment_declined"}` answers this instantly.

### Failure Mode 3: The Time Correlation Problem

You notice that response times spiked at 2:47 PM. Your logs show that OrderService took 3 seconds instead of 200ms at that time. But your logs do not tell you:

- Was it OrderService that was slow, or was it waiting on a downstream service?
- Did the downstream service call a slow database query?
- Was the database slow because the same pod was doing a scheduled backup?
- Were there other requests affected, or just this one?

Without traces, you cannot see the cascading dependency chain. Without metrics, you cannot see whether the spike was isolated or systemic. Without traces linked to metrics linked to logs, you are guessing.

### Failure Mode 4: The Scale Problem

A monolith emitting 1,000 log lines per second is manageable. Twelve microservices, each with 5 replicas, each emitting 1,000 log lines per second is **60,000 log lines per second** — 5.2 billion log lines per day. Storing, indexing, and searching this volume of unstructured text is extraordinarily expensive.

Metrics, by contrast, are compact. The counter `http_requests_total{service="OrderService",status="200"}` takes barely any space regardless of request volume — it is just a number that increments. Traces are typically sampled (1% or 10% of requests), further reducing storage needs while still providing enough detail for debugging.

### The Shift: From "What Did I Log?" to "What Can I Ask?"

Logging is a **push** model: you decide in advance what information to capture by writing `_logger.Log*()` calls. If you did not log the right field, you deploy new code to add it, wait for the issue to recur, and try again.

Observability is an **exploration** model: you instrument your system with rich, structured telemetry (logs + metrics + traces), and then query it in whatever dimension you need, whenever you need it. You do not need to predict every question in advance.

This mental model shift — from "log what I think I'll need" to "instrument everything so I can ask anything" — is what separates reactive firefighting from proactive operational excellence.

---

## 4. How Modern Systems Monitor Microservices

### The Old World: APM Tools

Before the current generation of open-source observability tools, most teams used proprietary Application Performance Monitoring (APM) products:

- **New Relic** — agent-based monitoring with transaction traces
- **Datadog** — metrics, logs, and traces in a unified SaaS platform
- **Application Insights** — Microsoft's Azure-native APM solution
- **Dynatrace** — AI-powered infrastructure monitoring

These tools work. They solve real problems. But they share common limitations:

**Vendor lock-in.** Your instrumentation code is tightly coupled to the vendor's SDK. Switching from Application Insights to Datadog requires re-instrumenting every service.

**Cost at scale.** Proprietary tools charge per host, per event, or per GB ingested. At microservice scale, costs grow rapidly. A team running 50 services on Kubernetes can easily spend $50,000–$200,000/year on observability tooling alone.

**Data silos.** Even when a tool offers logs, metrics, and traces, the correlation between them is often shallow. The tools were designed independently and bolted together, not built as an integrated system from the ground up.

**Limited customization.** Dashboards, alerting rules, and retention policies are constrained by what the vendor supports. You frequently hit limits on custom metrics, custom dimensions, or query complexity.

### The New World: Open Standards + Composable Stack

The modern approach separates concerns:

1. **Instrumentation standard** — OpenTelemetry provides a vendor-neutral way to generate telemetry data (logs, metrics, traces) from your application
2. **Collection layer** — The OpenTelemetry Collector receives, processes, and exports telemetry data
3. **Storage backends** — Specialized databases optimized for each signal type (Loki for logs, Prometheus for metrics, Tempo for traces)
4. **Visualization** — Grafana provides a unified interface to query all backends

This is the **LGTM stack** — and understanding why it is structured this way is the subject of the next section.

### Why Composability Wins

The composable approach has several advantages:

**No vendor lock-in.** Because you instrument with OpenTelemetry (an open standard), you can switch any backend or visualization tool without changing application code. Replace Tempo with Jaeger? No code changes. Replace Prometheus with Datadog? Just reconfigure the Collector.

**Cost control.** All LGTM components are open-source. You run them on your own infrastructure. Your cost is compute and storage — which you control.

**Signal correlation.** The LGTM stack was designed for cross-signal correlation. Grafana can jump from a Prometheus metric alert to the Tempo traces that occurred during the spike, and from a trace span to the Loki logs that service emitted during that span. This is not an afterthought — it is a core design principle.

**Customization.** You own the stack. You control retention, sampling, indexing, dashboard design, alerting, and data routing.

---

## 5. What Is the LGTM Stack?

### The Name

**LGTM** stands for:
- **L**oki — log aggregation
- **G**rafana — visualization and dashboards
- **T**empo — distributed trace storage
- **M**imir (or Prometheus) — metrics storage

> Note: The "M" originally referred to **Prometheus**, which is the most widely used metrics backend. **Mimir** is Grafana Labs' horizontally scalable, long-term metrics storage built on top of the Prometheus data model. For this handbook, we use Prometheus because it is the industry standard and what you will encounter in most production systems. Everything you learn about Prometheus applies directly to Mimir.

### The Philosophy

The LGTM stack follows a philosophy of **specialized backends with unified querying**:

- Each signal type (logs, metrics, traces) has a backend **purpose-built for that data model**
- Grafana sits on top as a **single pane of glass** that can query all backends
- OpenTelemetry provides a **single instrumentation standard** for generating all signals

This is fundamentally different from all-in-one tools. Instead of one database trying to handle logs, metrics, and traces (and being mediocre at all three), each backend is excellent at its specific job:

### Each Tool's Superpower

| Tool | Signal | Superpower |
|------|--------|------------|
| **Loki** | Logs | Like Prometheus, but for logs. Indexes only labels, not log content — making it 10–100x cheaper than Elasticsearch for log storage. Query language (LogQL) is designed for real-time log exploration. |
| **Grafana** | Visualization | Universal dashboard that can query any backend. Supports 50+ data sources. Built-in alerting, annotations, and cross-signal correlation. |
| **Tempo** | Traces | Designed to store traces at massive scale with minimal cost. No sampling required at ingestion (trace every request). Uses object storage (S3/GCS) for cheap, durable storage. Query language (TraceQL) enables searching traces by any attribute. |
| **Prometheus** | Metrics | The industry standard for metrics. Pull-based scraping model. Powerful query language (PromQL). Designed for reliability — if your monitoring system goes down, it should be the last thing to fail. |

### How They Compare to What You Know

If you have used other tools, here is how LGTM maps:

| LGTM Component | Equivalent In | Key Difference |
|----------------|---------------|----------------|
| Loki | Elasticsearch/ELK, CloudWatch Logs | Loki does not index log content — only labels. Dramatically cheaper storage. |
| Grafana | Kibana, CloudWatch Dashboards, Datadog UI | Grafana is backend-agnostic — connects to 50+ data sources, not just one. |
| Tempo | Jaeger, Zipkin, X-Ray | Tempo uses object storage (S3) for traces, not an operational database. Scales to billions of traces cheaply. |
| Prometheus | CloudWatch Metrics, Datadog Metrics, InfluxDB | Prometheus uses a pull model (it scrapes your services) rather than push. Extremely reliable and battle-tested. |

---

## 6. How LGTM Components Talk to Each Other

### The Data Flow

Understanding how data flows through the stack is critical for configuration and debugging. Here is the complete flow:

```
┌─────────────────────────────────────────────────────────────────────┐
│                        YOUR .NET APPLICATION                         │
│                                                                      │
│  ┌──────────┐   ┌──────────┐   ┌──────────┐                        │
│  │  Logs    │   │ Metrics  │   │ Traces   │                        │
│  │ (ILogger)│   │ (Meter)  │   │(Activity)│                        │
│  └────┬─────┘   └────┬─────┘   └────┬─────┘                        │
│       │              │              │                                │
│       └──────────────┼──────────────┘                                │
│                      │                                               │
│             OpenTelemetry SDK                                        │
│             (instruments + exports)                                  │
└──────────────────────┬───────────────────────────────────────────────┘
                       │
                       ▼
            ┌─────────────────────┐
            │  OTel Collector     │
            │                     │
            │  Receives all       │
            │  telemetry signals  │
            │                     │
            │  Processes:         │
            │  - Batching         │
            │  - Filtering        │
            │  - Enrichment       │
            │                     │
            │  Exports to:        │
            └──┬──────┬──────┬────┘
               │      │      │
        ┌──────┘      │      └──────┐
        ▼             ▼             ▼
  ┌──────────┐  ┌──────────┐  ┌──────────┐
  │   Loki   │  │Prometheus│  │  Tempo   │
  │          │  │          │  │          │
  │  Stores  │  │  Stores  │  │  Stores  │
  │  Logs    │  │  Metrics │  │  Traces  │
  └────┬─────┘  └────┬─────┘  └────┬─────┘
       │              │              │
       └──────────────┼──────────────┘
                      │
                      ▼
              ┌──────────────┐
              │   Grafana    │
              │              │
              │  Queries all │
              │  3 backends  │
              │              │
              │  Dashboards  │
              │  Alerts      │
              │  Correlation │
              └──────────────┘
```

### The Communication Protocols

Each connection uses a specific protocol:

| From | To | Protocol | Direction |
|------|----|----------|-----------|
| .NET App | OTel Collector | OTLP (gRPC or HTTP) | Push |
| OTel Collector | Loki | Loki HTTP API (push) | Push |
| OTel Collector | Tempo | OTLP gRPC (push) | Push |
| OTel Collector | Prometheus | Prometheus Remote Write (push) | Push |
| Prometheus | .NET App | HTTP scrape `/metrics` | Pull |
| Grafana | Loki | LogQL over HTTP | Pull (query) |
| Grafana | Prometheus | PromQL over HTTP | Pull (query) |
| Grafana | Tempo | TraceQL / HTTP API | Pull (query) |

### A Critical Nuance: Push vs. Pull for Metrics

Notice that metrics have **two paths**:

1. **Push path**: .NET app → OTel Collector → Prometheus (via remote write)
2. **Pull path**: Prometheus scrapes the .NET app's `/metrics` endpoint directly

Both are valid. The pull model is Prometheus's native design and is preferred in Kubernetes environments where service discovery is built in. The push model (via OTel Collector) is simpler when your applications are behind firewalls or when you want a unified export pipeline.

We will cover this trade-off in depth in Parts 5 and 7.

### Cross-Signal Correlation: The Magic Link

The true power of LGTM emerges when signals are **correlated**. This is achieved through shared identifiers:

**Trace ID and Span ID** are the universal correlation keys:
- When your .NET app writes a log, OpenTelemetry automatically attaches the current `TraceId` and `SpanId` to the log entry
- When your app emits a trace, it carries the same `TraceId`
- When your app exports metrics, exemplars can include the `TraceId` of a specific request

This means in Grafana you can:
1. See a **metric spike** (Prometheus) → "HTTP 500 errors increased at 2:47 PM"
2. Click to see **exemplar traces** (Tempo) → view the actual requests that returned 500
3. Click a trace span to see **correlated logs** (Loki) → read the exception message and stack trace

This three-signal correlation is the defining capability of the LGTM stack. No signal type alone can give you this workflow.

---

## 7. Where OpenTelemetry Fits

### The Instrumentation Problem

Before OpenTelemetry, every observability backend required its own instrumentation:

- Want to send traces to Jaeger? Use the Jaeger client SDK
- Want to send metrics to Datadog? Use the Datadog client SDK
- Want to send logs to Elasticsearch? Use a Serilog sink for Elasticsearch
- Switching from Jaeger to Tempo? Re-instrument your entire codebase

This was the vendor lock-in problem. Your application code was coupled to your infrastructure choices.

### What OpenTelemetry Is

**OpenTelemetry (OTel)** is an open-source, vendor-neutral observability framework that provides:

1. **A specification** — defines what traces, metrics, and logs look like, what attributes they carry, and how they propagate context across service boundaries
2. **SDKs** — language-specific libraries (C#, Java, Python, Go, etc.) that implement the specification
3. **APIs** — the interfaces your code uses to create spans, record metrics, and emit logs
4. **Auto-instrumentation** — libraries that automatically instrument common frameworks (ASP.NET Core, HttpClient, Entity Framework, gRPC) without changing your code
5. **The Collector** — a standalone binary that receives, processes, and exports telemetry to any backend
6. **OTLP** — the OpenTelemetry Protocol, a standard wire format for transmitting telemetry data

### The Key Insight

> **OpenTelemetry decouples instrumentation from the backend.**

You instrument your .NET application **once** using the OpenTelemetry SDK. Your code interacts only with the OTel API. It does not know or care whether the telemetry goes to Grafana Cloud, Datadog, AWS X-Ray, or a self-hosted LGTM stack.

The **export destination** is a configuration choice, not a code choice.

```
┌──────────────────────────────────────┐
│        Your .NET Application          │
│                                       │
│   Code uses OpenTelemetry API only   │
│   (no vendor-specific SDK)           │
│                                       │
│   Activity.StartActivity(...)        │ ← Traces
│   Meter.CreateCounter(...)           │ ← Metrics
│   ILogger.LogInformation(...)        │ ← Logs
└──────────────────┬───────────────────┘
                   │
                   │ OTLP (vendor-neutral protocol)
                   │
                   ▼
         ┌─────────────────┐
         │  OTel Collector  │
         │                  │
         │  Routes to ANY   │
         │  backend:        │
         │                  │
         │  → Loki          │
         │  → Prometheus    │
         │  → Tempo         │
         │  → Datadog       │ ← Just a config change
         │  → Jaeger        │ ← No code changes
         │  → New Relic     │ ← Swap backends freely
         └─────────────────┘
```

### OpenTelemetry in .NET — The Landscape

.NET has first-class OpenTelemetry support because Microsoft contributed heavily to the specification. In fact, .NET's `System.Diagnostics` API (`Activity`, `ActivitySource`, `Meter`) **is the OTel API** — the OpenTelemetry .NET SDK wraps these native types rather than introducing its own.

This means:
- **Traces** use `System.Diagnostics.Activity` (which maps to OTel's `Span`)
- **Metrics** use `System.Diagnostics.Metrics.Meter` (which maps to OTel's `Meter`)
- **Logs** use `Microsoft.Extensions.Logging.ILogger` (which OTel bridges to its log pipeline)

You are already using the OTel-compatible APIs if you are using modern .NET. Adding OpenTelemetry is largely about configuring the SDK to **export** the telemetry your app already generates.

### The Collector: Why It Exists

You might wonder: why not export directly from the .NET app to Loki/Prometheus/Tempo?

You can. But the Collector provides critical operational benefits:

1. **Decoupling** — Your app sends telemetry to one place (the Collector). If you add or change a backend, you reconfigure the Collector, not every service.

2. **Processing** — The Collector can batch, filter, sample, enrich, and transform telemetry before sending it to backends. For example, you can drop debug-level logs in production, add Kubernetes metadata to every span, or tail-sample traces (keep traces that contain errors, discard most successful ones).

3. **Reliability** — The Collector can buffer telemetry if a backend is temporarily unavailable, preventing data loss.

4. **Multi-tenancy** — In a shared cluster, the Collector can route telemetry from different teams to different backends or different tenants within the same backend.

5. **Protocol translation** — Your app speaks OTLP. Loki speaks its own push API. Prometheus speaks remote write. The Collector translates between them.

### The Complete Picture

Here is how OpenTelemetry fits into the LGTM architecture:

| Layer | Component | Role |
|-------|-----------|------|
| **Application** | OpenTelemetry .NET SDK | Generates structured logs, metrics, and traces using native .NET APIs |
| **Collection** | OpenTelemetry Collector | Receives OTLP data, processes (batch, filter, enrich), and exports to backends |
| **Storage** | Loki, Prometheus, Tempo | Each backend stores one signal type, optimized for its specific query patterns |
| **Visualization** | Grafana | Queries all backends, provides dashboards, alerts, and cross-signal exploration |

This four-layer architecture is what you will build throughout this handbook. Every subsequent part adds depth to one or more of these layers.

---

## Reflection Questions

Answer these honestly. If you cannot answer confidently, re-read the relevant section before moving to Part 2.

### Question 1
Your team currently uses Application Insights for all telemetry. A senior architect proposes migrating to the LGTM stack. Your team lead asks: "Why would we move from a managed service to self-hosted open source? Give me three concrete technical advantages, not political ones."

What do you say?

### Question 2
A junior developer says: "I don't understand why we need traces. Our logs already include the request ID. Can't we just search logs by request ID across services?"

Explain why this approach works for small systems but breaks down at scale. What specific problems does structured distributed tracing solve that log-based correlation cannot?

### Question 3
Your team is running 15 microservices, each generating about 2,000 log lines per second. The CTO says the Elasticsearch bill is $18,000/month and asks you to propose a cheaper alternative.

Explain why Loki would be dramatically cheaper, referencing its architectural design decision about indexing. What trade-off does Loki make to achieve this cost reduction?

### Question 4
Draw (on paper or whiteboard) the complete data flow from a .NET HTTP request through all LGTM components. For each arrow, label the protocol used. Explain where the Trace ID is attached, where it propagates, and how Grafana uses it to correlate signals.

### Question 5
A colleague asks: "If OpenTelemetry is vendor-neutral, why does it matter? We're already committed to Grafana Cloud." Explain three scenarios where the vendor-neutral property of OTel would benefit your team, even if you never plan to leave Grafana Cloud.

---

## Mental Model Summary

Before moving to Part 2, you should have these concepts internalized:

1. **Observability ≠ Monitoring.** Monitoring answers predefined questions. Observability lets you ask arbitrary questions without deploying new code.

2. **Three Pillars.** Logs capture events, metrics capture trends, traces capture request journeys. You need all three because each answers different questions.

3. **Logging alone fails at scale.** The needle-in-a-haystack problem, aggregate blindness, time correlation, and storage costs all become unbearable in distributed systems.

4. **LGTM = specialized backends + unified visualization.** Loki for logs, Prometheus for metrics, Tempo for traces, Grafana as the single pane of glass.

5. **OpenTelemetry decouples instrumentation from backends.** Instrument once with OTel, export to any backend. Your code does not know or care where the data goes.

6. **Cross-signal correlation is the superpower.** The ability to jump from a metric spike → trace → logs in a single workflow is what makes LGTM greater than the sum of its parts.

7. **The Collector is the routing brain.** It receives all telemetry via OTLP, processes it, and routes it to the right backend. Changing backends is a config change, not a code change.

**Do not proceed to Part 2 until you can explain each of these seven points in your own words to a non-technical colleague.**

Next: **Part 2 — Grafana Deep Dive**
