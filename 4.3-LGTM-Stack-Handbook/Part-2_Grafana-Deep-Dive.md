# Part 2 — Grafana Deep Dive

> *"The best observability stack in the world is useless if nobody can see the data. Grafana is not a dashboard tool — it is the lens through which your entire system becomes visible."*

---

## Why Grafana First?

We are covering Grafana before Loki, Tempo, and Prometheus because Grafana is where you **consume** all observability data. Understanding what Grafana can do tells you what to expect from the backends. When we configure Loki, you will know that the data will appear in Grafana's Explore view. When we set up Prometheus, you will know that the metrics will power Grafana dashboards. Starting with the visualization layer grounds everything that follows.

---

## 1. What Grafana Actually Is

### Not a Database, Not a Collector

Grafana stores almost nothing. It does not store your logs, metrics, or traces. It does not collect telemetry from your applications. It does not process data.

Grafana is a **query and visualization engine**. It connects to external data sources (Prometheus, Loki, Tempo, Elasticsearch, PostgreSQL, InfluxDB, CloudWatch — over 50 supported backends) and provides:

1. A **query editor** that speaks each backend's query language
2. A **visualization engine** that renders query results as graphs, tables, heatmaps, trace waterfalls, and more
3. A **dashboard system** for organizing visualizations into operational views
4. An **alerting engine** that evaluates queries on a schedule and fires notifications
5. An **exploration interface** for ad-hoc investigation across all data sources

### The Architectural Role

In the LGTM stack, Grafana's position is:

```
                    ┌────────────────────┐
                    │      GRAFANA       │
                    │                    │
                    │  ┌──────────────┐  │
                    │  │  Dashboard   │  │
                    │  │  Engine      │  │
                    │  └──────┬───────┘  │
                    │         │          │
                    │  ┌──────┴───────┐  │
                    │  │  Query       │  │
                    │  │  Dispatcher  │  │
                    │  └──┬────┬────┬─┘  │
                    │     │    │    │     │
                    └─────┼────┼────┼─────┘
                          │    │    │
              ┌───────────┘    │    └───────────┐
              ▼                ▼                ▼
        ┌──────────┐    ┌──────────┐    ┌──────────┐
        │   Loki   │    │Prometheus│    │  Tempo   │
        │  (Logs)  │    │(Metrics) │    │ (Traces) │
        └──────────┘    └──────────┘    └──────────┘
```

Grafana does not care what backends you use. It speaks LogQL to Loki, PromQL to Prometheus, and TraceQL to Tempo. If tomorrow you replace Loki with Elasticsearch, you change the data source configuration in Grafana and rewrite your queries — but the dashboards, alerting, and exploration workflow remain the same.

---

## 2. Grafana's Core Concepts

### Data Sources

A **data source** is a connection to an external backend that Grafana can query. Each data source has:

- A **type** (Prometheus, Loki, Tempo, PostgreSQL, etc.)
- A **URL** (where the backend is running)
- **Authentication** (API keys, basic auth, OAuth)
- **Default settings** (timeout, query interval, etc.)

You configure data sources in Grafana's settings, and they become available to all dashboards and the Explore view.

**For the LGTM stack, you need exactly three data sources:**
1. Prometheus (type: `prometheus`, URL: `http://prometheus:9090`)
2. Loki (type: `loki`, URL: `http://loki:3100`)
3. Tempo (type: `tempo`, URL: `http://tempo:3200`)

### Dashboards

A **dashboard** is a collection of panels arranged on a grid. Each panel shows data from one or more queries. Dashboards are:

- **JSON-defined** — every dashboard is a JSON document, making them version-controllable
- **Templated** — variables allow you to filter dashboard data dynamically (e.g., select a specific service, environment, or time range)
- **Shareable** — export as JSON, import into another Grafana instance, or publish to the community

### Panels

A **panel** is a single visualization within a dashboard. Each panel has:

- **Query(ies)** — one or more queries to a data source
- **Visualization type** — time series graph, stat, gauge, table, bar chart, heatmap, logs, traces, etc.
- **Transformations** — optional data manipulations (join, filter, calculate, rename)
- **Thresholds** — color-coded ranges to indicate health (green = healthy, red = critical)
- **Overrides** — per-series styling overrides

### Explore

The **Explore** view is Grafana's ad-hoc query interface. Unlike dashboards (which show preconfigured views), Explore lets you:

- Write and run arbitrary queries against any data source
- Split the view to compare two data sources side by side (e.g., metrics on the left, traces on the right)
- Navigate from metric → trace → log seamlessly
- Investigate incidents without modifying any dashboard

Explore is where you spend your time during incident investigation. Dashboards are for ongoing monitoring. This distinction matters.

---

## 3. The Query Languages

Grafana does not have its own query language. It delegates queries to each backend's native language:

### PromQL — Prometheus Query Language

Used to query metrics stored in Prometheus.

```promql
# Request rate per second for OrderService
rate(http_requests_total{service="OrderService"}[5m])

# 99th percentile latency
histogram_quantile(0.99, rate(http_request_duration_seconds_bucket{service="OrderService"}[5m]))

# Error rate percentage
sum(rate(http_requests_total{service="OrderService", status=~"5.."}[5m]))
/
sum(rate(http_requests_total{service="OrderService"}[5m]))
* 100
```

### LogQL — Loki Query Language

Used to query logs stored in Loki.

```logql
# All error logs from OrderService
{service="OrderService"} |= "error"

# Parse JSON logs and filter by status code
{service="OrderService"} | json | status_code >= 500

# Count errors per minute by service
count_over_time({level="error"}[1m]) by (service)

# Extract latency from log lines and compute P95
{service="OrderService"} | json | unwrap response_time_ms | quantile_over_time(0.95, [5m])
```

### TraceQL — Tempo Query Language

Used to query traces stored in Tempo.

```traceql
# Find traces where any span took longer than 2 seconds
{ duration > 2s }

# Find traces where OrderService had an error
{ resource.service.name = "OrderService" && status = error }

# Find traces that touched both OrderService and PaymentService
{ resource.service.name = "OrderService" } && { resource.service.name = "PaymentService" }

# Find slow database operations
{ span.db.system = "postgresql" && duration > 500ms }
```

### The Correlation Superpower

In Grafana's Explore view, you can:

1. Run a PromQL query → see a graph of error rates
2. Click on a spike → Grafana shows the timestamp range
3. Switch to Tempo → search for traces in that time range with errors
4. Click on a trace → see the full waterfall view
5. Click on a span → see the correlated Loki logs for that span's `TraceId`

This seamless navigation across three query languages and three backends is what makes Grafana the heart of the LGTM stack.

---

## 4. Dashboard Design — What Separates Good from Great

### The Dashboard Hierarchy

Production teams typically have three levels of dashboards:

**Level 1: Service Overview (RED/USE)**

The top-level dashboard for each service, showing the RED metrics (Rate, Errors, Duration) or USE metrics (Utilization, Saturation, Errors):

| Panel | Metric | Purpose |
|-------|--------|---------|
| Request Rate | `rate(http_requests_total[5m])` | Are we receiving traffic? |
| Error Rate | `rate(http_requests_total{status=~"5.."}[5m]) / rate(http_requests_total[5m])` | Are requests failing? |
| Latency P50/P95/P99 | `histogram_quantile(0.99, rate(http_request_duration_seconds_bucket[5m]))` | How fast are we responding? |
| CPU Usage | `process_cpu_usage` | Is the service overloaded? |
| Memory Usage | `process_memory_bytes` | Is memory growing (leak)? |
| Active Connections | `db_connection_pool_active` | Are we saturating the DB pool? |

**Level 2: Detailed Service Dashboard**

Once you identify a problem in Level 1, you drill into per-endpoint, per-dependency, and per-instance views:

| Panel | Metric | Purpose |
|-------|--------|---------|
| Latency by Endpoint | `histogram_quantile(0.99, rate(...{path="/orders"}[5m]))` | Which endpoint is slow? |
| Error Rate by Status Code | `rate(http_requests_total{status=~"5.."}[5m]) by (status)` | 502 vs 503 vs 500? |
| DB Query Duration | `db_query_duration_seconds` | Are queries slow? |
| External API Latency | `http_client_request_duration_seconds{peer="payment-api"}` | Is a dependency slow? |
| Message Queue Depth | `messaging_queue_depth` | Are consumers falling behind? |

**Level 3: Investigation (Explore)**

When you need to debug a specific incident, switch to Explore and query Loki/Tempo directly. This is ad-hoc, not pre-built.

### Variables and Templating

Grafana variables make dashboards reusable:

```
Variable: $service
Query: label_values(http_requests_total, service)
Values: [OrderService, PaymentService, InventoryService, ...]
```

Every panel in the dashboard uses `{service="$service"}` in its queries. Users select a service from a dropdown, and the entire dashboard updates. This means you build **one dashboard** that works for all services, not one per service.

Common variables:
- `$service` — service name
- `$environment` — prod, staging, dev
- `$instance` — pod/container name (for per-instance debugging)
- `$namespace` — Kubernetes namespace
- `$interval` — auto-adjusted graph resolution

### Annotations

Annotations add vertical markers to dashboards at specific timestamps. Common uses:

- **Deployment markers** — "v2.3.1 deployed at 14:32" — correlate performance changes with deployments
- **Incident markers** — "PagerDuty incident opened at 03:15"
- **Config changes** — "Database connection pool increased from 20 to 50"

Annotations can be added manually, via the Grafana API, or automatically from data sources.

---

## 5. Alerting in Grafana

### How Grafana Alerting Works

Grafana's alerting system operates on a simple loop:

1. **Evaluate** — run a query on a schedule (every 1 minute, every 30 seconds, etc.)
2. **Compare** — compare the result against configured thresholds
3. **Decide** — transition the alert state (OK → Pending → Firing → Resolved)
4. **Notify** — send notifications through configured contact points

### Alert Rule Structure

```yaml
name: High Error Rate - OrderService
condition: error_rate > 5%         # threshold
for: 5m                            # must be true for 5 minutes before firing
query: |
  sum(rate(http_requests_total{service="OrderService", status=~"5.."}[5m]))
  /
  sum(rate(http_requests_total{service="OrderService"}[5m]))
  * 100
labels:
  severity: critical
  team: order-platform
annotations:
  summary: "OrderService error rate is {{ $value }}%"
  runbook_url: "https://wiki.internal/runbooks/order-service-errors"
```

### Contact Points and Notification Policies

**Contact points** define where alerts are sent:
- Slack channels
- PagerDuty
- Email
- Microsoft Teams
- Webhooks
- OpsGenie

**Notification policies** define routing rules:
- Severity `critical` → PagerDuty (immediate page)
- Severity `warning` → Slack channel (informational)
- Grouped by `service` label → one notification per service, not per alert rule
- Repeat interval: 4 hours (don't keep paging every minute)

### Silences and Mute Timings

**Silences** temporarily suppress alerts — useful during known maintenance windows:
- "Silence all alerts for OrderService from 02:00–04:00 for database migration"

**Mute timings** define recurring windows where alerts are suppressed:
- "Don't fire non-critical alerts on weekends"

---

## 6. Provisioning — Grafana as Code

In production, you should never configure Grafana manually through the UI. Everything should be provisioned as code:

### Data Source Provisioning

```yaml
# provisioning/datasources/datasources.yaml
apiVersion: 1
datasources:
  - name: Prometheus
    type: prometheus
    access: proxy
    url: http://prometheus:9090
    isDefault: true
    jsonData:
      httpMethod: POST
      exemplarTraceIdDestinations:
        - name: traceID
          datasourceUid: tempo

  - name: Loki
    type: loki
    access: proxy
    url: http://loki:3100
    jsonData:
      derivedFields:
        - name: TraceID
          datasourceUid: tempo
          matcherRegex: '"traceId":"(\w+)"'
          url: "$${__value.raw}"

  - name: Tempo
    type: tempo
    access: proxy
    url: http://tempo:3200
    uid: tempo
    jsonData:
      tracesToLogs:
        datasourceUid: loki
        filterByTraceID: true
        filterBySpanID: true
      tracesToMetrics:
        datasourceUid: prometheus
      serviceMap:
        datasourceUid: prometheus
```

Notice the cross-referencing:
- Prometheus → Tempo (metric exemplars link to traces)
- Loki → Tempo (log trace IDs link to traces)
- Tempo → Loki (trace spans link to logs)
- Tempo → Prometheus (trace spans link to metrics)

This is how Grafana enables seamless cross-signal correlation.

### Dashboard Provisioning

```yaml
# provisioning/dashboards/dashboards.yaml
apiVersion: 1
providers:
  - name: default
    folder: ''
    type: file
    options:
      path: /var/lib/grafana/dashboards
      foldersFromFilesStructure: true
```

Dashboards are exported as JSON files and stored in your Git repository. When Grafana starts, it loads them automatically.

### Why Provisioning Matters

1. **Reproducibility** — spin up a new Grafana instance and get the same dashboards, data sources, and alerts
2. **Version control** — track changes to dashboards in Git, review in PRs
3. **Disaster recovery** — if Grafana's database is lost, reprovision from Git
4. **Environment parity** — same dashboards in dev, staging, and production (with different data source URLs)

---

## 7. Grafana Architecture Internals

### What Grafana Stores

Grafana has its own database (SQLite by default, PostgreSQL or MySQL in production) that stores:

- User accounts and permissions
- Dashboard definitions (JSON)
- Alert rules and notification history
- Data source configurations
- Annotations
- Team and folder structures
- Preferences and snapshots

**It does NOT store any telemetry data.** All metrics, logs, and traces live in their respective backends.

### High Availability

For production deployments, Grafana can run in HA mode:

- Multiple Grafana instances behind a load balancer
- Shared PostgreSQL database for state
- Alert evaluation is distributed across instances (each alert is evaluated by exactly one instance to prevent duplicate notifications)

### API-First Design

Grafana has a comprehensive HTTP API for:
- CRUD operations on dashboards, data sources, alerts
- Creating annotations programmatically
- Querying data sources
- Managing users, teams, and permissions
- Real-time streaming via WebSocket (Grafana Live)

This API-first design enables:
- CI/CD pipelines that deploy dashboards alongside application code
- Automation scripts that create dashboards from service metadata
- Integration with incident management tools

---

## 8. Grafana for .NET Engineers — What to Know

### Key Panels for .NET Services

When building dashboards for .NET microservices, these are the panels you will use most:

| Panel Type | Use Case | Example |
|---|---|---|
| **Time Series** | Latency, request rate, CPU/memory over time | P99 response time for the last 6 hours |
| **Stat** | Current value with sparkline | Current request rate: 1,247 req/s |
| **Gauge** | Values with min/max ranges | Thread pool utilization: 73% |
| **Table** | Tabular data, top-N lists | Top 10 slowest endpoints |
| **Logs** | Live log stream, search, filtering | Loki log panel with LogQL query |
| **Traces** | Distributed trace waterfall | Tempo trace detail view |
| **Heatmap** | Request duration distribution | Latency heatmap showing P50 shifting |
| **Bar Gauge** | Comparing multiple values | Error count by service |
| **Node Graph** | Service dependency map | Tempo service graph showing call relationships |

### .NET-Specific Metrics to Dashboard

When you add OpenTelemetry to a .NET app (Part 9), these metrics are emitted automatically:

```
# ASP.NET Core HTTP Server
http.server.request.duration          # histogram — response time
http.server.active_requests           # gauge — concurrent requests

# HttpClient (outgoing calls)
http.client.request.duration          # histogram — outbound call latency
http.client.active_requests           # gauge — outbound concurrent requests

# .NET Runtime
process.runtime.dotnet.gc.collections.count       # GC collections by generation
process.runtime.dotnet.gc.heap.size               # managed heap size
process.runtime.dotnet.thread_pool.threads.count  # thread pool size
process.runtime.dotnet.thread_pool.queue.length   # thread pool queue depth
```

In Part 9, we will build dashboards that visualize all of these.

---

## Reflection Questions

### Question 1
Your team is debating whether to use Grafana Cloud (managed) or self-hosted Grafana. List three factors that would push you toward self-hosting and three that would push you toward Grafana Cloud. Consider cost, operational burden, compliance, and team size.

### Question 2
A teammate creates 15 separate dashboards — one for each microservice. Each dashboard has the exact same layout, just pointing to a different service name. What is the problem with this approach, and how would you fix it using Grafana features?

### Question 3
You set up an alert for high error rates, but the on-call engineer is getting paged every 2 minutes for the same ongoing issue. What Grafana alerting features would you configure to prevent alert fatigue while still ensuring the team is aware of the problem?

### Question 4
Your Grafana dashboards work perfectly in dev, but in production, panels show "No data." All data sources are configured and backends are running. Walk through your debugging process — what would you check first, second, and third?

### Question 5
Explain why Grafana's data source provisioning YAML includes cross-references between Prometheus, Loki, and Tempo. What specific user workflow does each cross-reference enable?

---

## ✅ Part 2 Complete

You now understand:
- **Grafana's role** — query engine and visualization layer, not a data store
- **Data sources** — connections to Prometheus, Loki, and Tempo
- **Dashboards and panels** — organized views of system health using RED/USE methodology
- **Query languages** — PromQL, LogQL, TraceQL delegated to respective backends
- **Alerting** — scheduled query evaluation with notification routing
- **Provisioning** — everything as code for reproducibility and version control
- **Cross-signal correlation** — how data source cross-references enable metric → trace → log navigation

Next: **Part 3 — Loki Deep Dive**
