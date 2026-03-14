# Part 11 — Production Setup

> *"Running LGTM locally proves the concept. Running LGTM in production proves your engineering. The gap between the two is operational maturity."*

---

## 1. LGTM in Kubernetes

### Deployment Model

In production, each LGTM component runs as a Kubernetes workload:

| Component | K8s Workload | Replicas | Storage | Notes |
|---|---|---|---|---|
| **Grafana** | Deployment | 2+ (HA) | PostgreSQL (shared state) | Stateless frontends behind LB |
| **Prometheus** | StatefulSet | 2 (HA pair) | PersistentVolume (SSD, 100GB+) | Each instance scrapes independently |
| **Loki** | StatefulSet / Deployment | 3+ (microservices mode) | Object storage (S3/GCS) | Can run as single binary or split |
| **Tempo** | StatefulSet / Deployment | 3+ (microservices mode) | Object storage (S3/GCS) | Ingesters need local SSD for WAL |
| **OTel Collector** | DaemonSet (agent) + Deployment (gateway) | 1 per node + 3 gateways | None (stateless) | Agent on each node, gateway for processing |

### Helm Charts

The recommended deployment method for production:

```bash
# Add Grafana Helm repo
helm repo add grafana https://grafana.github.io/helm-charts
helm repo update

# Install Loki (microservices mode)
helm install loki grafana/loki \
  --namespace observability \
  --values loki-values.yaml

# Install Tempo (distributed mode)
helm install tempo grafana/tempo-distributed \
  --namespace observability \
  --values tempo-values.yaml

# Install Prometheus (via kube-prometheus-stack — includes Alertmanager + Grafana)
helm repo add prometheus-community https://prometheus-community.github.io/helm-charts
helm install prometheus prometheus-community/kube-prometheus-stack \
  --namespace observability \
  --values prometheus-values.yaml

# Install OTel Collector
helm repo add open-telemetry https://open-telemetry.github.io/opentelemetry-helm-charts
helm install otel-collector open-telemetry/opentelemetry-collector \
  --namespace observability \
  --values otel-collector-values.yaml
```

### OTel Collector on Kubernetes

The two-tier Collector pattern:

```
┌──────────────────────────────────────────────────────────────┐
│                   KUBERNETES CLUSTER                          │
│                                                               │
│  Node 1                    Node 2                  Node 3    │
│  ┌──────────────────┐     ┌──────────────────┐    ┌────────┐│
│  │ Pod: OrderSvc    │     │ Pod: PaymentSvc  │    │ ...    ││
│  │ Pod: OTel Agent  │     │ Pod: OTel Agent  │    │        ││
│  │  (DaemonSet)     │     │  (DaemonSet)     │    │        ││
│  └────────┬─────────┘     └────────┬─────────┘    └────────┘│
│           │                        │                         │
│           └────────────┬───────────┘                         │
│                        │                                     │
│                        ▼                                     │
│             ┌──────────────────────┐                         │
│             │ OTel Collector       │                         │
│             │ Gateway (Deployment) │                         │
│             │ 3 replicas           │                         │
│             │                      │                         │
│             │ Tail sampling        │                         │
│             │ Heavy processing     │                         │
│             └──────────┬───────────┘                         │
│                        │                                     │
│             ┌──────────┴───────────┐                         │
│             ▼          ▼           ▼                         │
│           Loki    Prometheus    Tempo                        │
└──────────────────────────────────────────────────────────────┘
```

**Agent (DaemonSet)** — lightweight, one per node:
- Receives OTLP from local pods
- Adds Kubernetes metadata (pod name, namespace, node)
- Batches and forwards to the gateway

**Gateway (Deployment)** — centralized, replicated:
- Receives from all agents
- Performs tail-based sampling (for traces)
- Applies filtering rules
- Exports to Loki, Prometheus, Tempo

---

## 2. Scaling Loki

### Microservices Mode

For production scale, Loki runs as separate components:

| Component | Role | Scaling Strategy |
|---|---|---|
| **Distributor** | Validates and distributes incoming log streams | Horizontal — add replicas for throughput |
| **Ingester** | Buffers and compresses log chunks | Horizontal — more ingesters = more streams |
| **Querier** | Executes LogQL queries | Horizontal — more queriers = faster queries |
| **Query Frontend** | Query caching, splitting, and parallelization | 2–3 replicas |
| **Compactor** | Index and chunk compaction | Single instance (leader election) |
| **Index Gateway** | Serves index data to queriers | Horizontal |

### Key Configuration for Scale

```yaml
# loki-values.yaml (Helm)
loki:
  storage:
    type: s3
    s3:
      endpoint: s3.amazonaws.com
      bucketnames: loki-chunks-prod
      region: us-east-1

  limits_config:
    ingestion_rate_mb: 10          # MB/s per tenant
    ingestion_burst_size_mb: 20
    max_streams_per_user: 10000
    max_entries_limit_per_query: 5000
    retention_period: 30d

  chunk_store_config:
    chunk_cache_config:
      embedded_cache:
        enabled: true
        max_size_mb: 500

ingester:
  replicas: 3
  persistence:
    enabled: true
    size: 10Gi                     # WAL storage

querier:
  replicas: 3
  max_concurrent: 10

distributor:
  replicas: 3
```

### Cost Optimization

1. **Use S3 Intelligent-Tiering** for chunks — older chunks automatically move to cheaper storage tiers
2. **Set short retention periods** for dev/staging (7 days), longer for production (30–90 days)
3. **Use label-based retention** — keep error logs for 90 days, info logs for 14 days
4. **Enable chunk compression** — gzip or snappy reduces storage by 3–5x

---

## 3. Scaling Tempo

### Key Production Settings

```yaml
# tempo-values.yaml (Helm)
tempo:
  storage:
    trace:
      backend: s3
      s3:
        bucket: tempo-traces-prod
        endpoint: s3.amazonaws.com
        region: us-east-1

  overrides:
    defaults:
      ingestion:
        rate_limit_bytes: 15000000   # 15 MB/s
        burst_size_bytes: 20000000
      global:
        max_bytes_per_trace: 5000000 # 5 MB max trace size

  metrics_generator:
    enabled: true
    registry:
      external_labels:
        cluster: production
    storage:
      remote_write:
        - url: http://prometheus:9090/api/v1/write

ingester:
  replicas: 3
  config:
    trace_idle_period: 30s
    max_block_bytes: 1073741824    # 1 GB block size
    max_block_duration: 5m

compactor:
  config:
    compaction:
      block_retention: 336h        # 14 days
```

### Sampling Strategy for Production

For most production systems, the recommended strategy is:

```yaml
# OTel Collector gateway — tail-based sampling
processors:
  tail_sampling:
    decision_wait: 10s
    num_traces: 100000
    expected_new_traces_per_sec: 1000
    policies:
      # Always keep errors
      - name: errors-policy
        type: status_code
        status_code: { status_codes: [ERROR] }

      # Always keep slow traces (> 2 seconds)
      - name: latency-policy
        type: latency
        latency: { threshold_ms: 2000 }

      # Drop health checks entirely
      - name: drop-health-checks
        type: string_attribute
        string_attribute:
          key: http.route
          values: ["/health", "/ready", "/metrics"]
          invert_match: true

      # Sample 5% of remaining traces
      - name: probabilistic-policy
        type: probabilistic
        probabilistic: { sampling_percentage: 5 }
```

---

## 4. Prometheus in Production

### High Availability

Run two identical Prometheus instances that scrape the same targets:

```yaml
# Both instances scrape independently
# Grafana queries both and deduplicates results
# If one goes down, the other still has all data

prometheus-a:
  replicas: 1
  retention: 30d
  storage: 200Gi SSD

prometheus-b:
  replicas: 1
  retention: 30d
  storage: 200Gi SSD
```

### Long-Term Storage with Remote Write

For metrics retention beyond 30 days, use remote write to a long-term store:

```yaml
# prometheus.yml
remote_write:
  - url: http://mimir:9009/api/v1/push
    queue_config:
      max_samples_per_send: 1000
      max_shards: 200
      capacity: 2500
```

**Mimir** (Grafana's scalable metrics backend) or **Thanos** provides:
- Unlimited retention on object storage
- Global query view across multiple Prometheus instances
- Downsampling for older data (reduce storage)

### Federation and Sharding

For very large clusters (>100,000 time series):

```
Global Prometheus ← federation ← Shard 1 (services A-M)
                                  Shard 2 (services N-Z)
                                  Shard 3 (infrastructure)
```

---

## 5. Grafana Dashboards — Best Practices

### The Four Golden Signals

Google's SRE book defines four signals every service should monitor:

| Signal | Metric | PromQL |
|---|---|---|
| **Latency** | How long requests take | `histogram_quantile(0.99, rate(http_server_request_duration_seconds_bucket[5m]))` |
| **Traffic** | How many requests we receive | `rate(http_server_request_duration_seconds_count[5m])` |
| **Errors** | How many requests fail | Error rate calculation from Part 5 |
| **Saturation** | How close to capacity we are | Thread pool, connection pool, CPU, memory |

Every service dashboard should show these four signals at the top.

### Dashboard Organization

```
Folder: Platform Overview
  ├── Cluster Health (CPU, memory, pod counts across all services)
  ├── Service Map (Tempo service graph)
  └── SLO Dashboard (error budgets, latency targets)

Folder: Service Dashboards
  ├── OrderService (RED metrics, DB metrics, business metrics)
  ├── PaymentService (RED metrics, external API latency)
  └── InventoryService (RED metrics, stock levels)

Folder: Infrastructure
  ├── Kubernetes (nodes, pods, resource usage)
  ├── PostgreSQL (connections, query performance, replication)
  └── RabbitMQ (queue depth, consumer rates, message age)
```

---

## 6. Alerting Strategy

### Alert Tiers

| Tier | Severity | Response | Example | Notification |
|---|---|---|---|---|
| **P1** | Critical | Immediate (page) | Service down, error rate > 10% | PagerDuty |
| **P2** | Warning | Within 1 hour | Latency P99 > 2s, memory > 80% | Slack #alerts |
| **P3** | Info | Next business day | Disk usage > 70%, cert expiry < 30d | Slack #monitoring |

### Example Alert Rules

```yaml
groups:
  - name: service-health
    rules:
      # P1: Service is down
      - alert: ServiceDown
        expr: up == 0
        for: 2m
        labels:
          severity: critical
        annotations:
          summary: "{{ $labels.service }} is down"

      # P1: High error rate
      - alert: HighErrorRate
        expr: |
          sum by (service_name) (rate(http_server_request_duration_seconds_count{http_response_status_code=~"5.."}[5m]))
          / sum by (service_name) (rate(http_server_request_duration_seconds_count[5m])) > 0.05
        for: 5m
        labels:
          severity: critical

      # P2: High latency
      - alert: HighLatency
        expr: |
          histogram_quantile(0.99,
            sum by (le, service_name) (rate(http_server_request_duration_seconds_bucket[5m]))) > 2
        for: 10m
        labels:
          severity: warning

      # P2: Memory pressure
      - alert: HighMemoryUsage
        expr: process_runtime_dotnet_gc_heap_size_bytes > 1073741824
        for: 15m
        labels:
          severity: warning
        annotations:
          summary: "{{ $labels.service_name }} heap size > 1 GB"

      # P3: Thread pool saturation
      - alert: ThreadPoolSaturation
        expr: process_runtime_dotnet_thread_pool_queue_length > 100
        for: 5m
        labels:
          severity: info
```

### SLO-Based Alerting

Instead of threshold-based alerts, define Service Level Objectives:

```
SLO: 99.9% of requests complete successfully within 500ms
Error budget: 0.1% = 43.2 minutes of downtime per 30 days

Alert when:
  - Error budget burn rate > 14x for 1 hour (P1 — you'll exhaust the budget in 2 days)
  - Error budget burn rate > 6x for 6 hours (P2 — you'll exhaust the budget in 5 days)
```

---

## Reflection Questions

### Question 1
Your team is moving from a local Docker setup to Kubernetes. The DevOps lead asks: "Should we run the OTel Collector as a DaemonSet, a sidecar, or a centralized deployment?" Explain the trade-offs of each approach and recommend an architecture for a 20-service system.

### Question 2
Prometheus's local TSDB has 200GB of storage and 30-day retention. The business requires 1 year of metrics retention for compliance. What are your options, and what are the trade-offs of each?

### Question 3
Your alerting system fires 50+ alerts per day, and the on-call engineer has alert fatigue. Describe three specific changes you would make to the alerting strategy to reduce noise while maintaining coverage.

---

## ✅ Part 11 Complete

You now understand:
- **Kubernetes deployment** — Helm charts, workload types, storage for each component
- **Collector architecture** — DaemonSet agent + Deployment gateway pattern
- **Scaling Loki and Tempo** — microservices mode, object storage, sampling
- **Prometheus in production** — HA pairs, remote write, federation
- **Dashboard best practices** — Four Golden Signals, hierarchy, organization
- **Production alerting** — tiers, SLO-based alerting, alert fatigue prevention

Next: **Part 12 — Capstone Project**
