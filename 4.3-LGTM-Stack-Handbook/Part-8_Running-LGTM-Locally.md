# Part 8 — Running LGTM Locally

> *"You cannot understand a system by reading about it. You understand it by running it, breaking it, and watching what happens."*

---

## 1. Prerequisites

Before you begin, ensure you have:

- **Docker Desktop** installed and running (Docker Engine 20.10+ with Docker Compose V2)
- **At least 4 GB of RAM** allocated to Docker (Settings → Resources → Memory)
- **Ports available**: 3000 (Grafana), 3100 (Loki), 3200 (Tempo), 4317/4318 (OTel Collector), 9090 (Prometheus)

Verify your setup:

```bash
docker --version        # Docker version 24.x or higher
docker compose version  # Docker Compose version v2.x
```

---

## 2. Project Structure

Create the following directory structure:

```
lgtm-local/
├── docker-compose.yml
├── otel-collector-config.yaml
├── prometheus.yml
├── loki-config.yaml
├── tempo-config.yaml
└── grafana/
    └── provisioning/
        ├── datasources/
        │   └── datasources.yaml
        └── dashboards/
            └── dashboards.yaml
```

---

## 3. Component Configurations

### Loki Configuration

```yaml
# loki-config.yaml
auth_enabled: false

server:
  http_listen_port: 3100

common:
  path_prefix: /loki
  storage:
    filesystem:
      chunks_directory: /loki/chunks
      rules_directory: /loki/rules
  replication_factor: 1
  ring:
    kvstore:
      store: inmemory

schema_config:
  configs:
    - from: 2020-10-24
      store: tsdb
      object_store: filesystem
      schema: v13
      index:
        prefix: index_
        period: 24h

limits_config:
  allow_structured_metadata: true
  volume_enabled: true

ruler:
  alertmanager_url: http://localhost:9093

analytics:
  reporting_enabled: false
```

### Tempo Configuration

```yaml
# tempo-config.yaml
server:
  http_listen_port: 3200

distributor:
  receivers:
    otlp:
      protocols:
        grpc:
          endpoint: "0.0.0.0:4317"
        http:
          endpoint: "0.0.0.0:4318"

storage:
  trace:
    backend: local
    wal:
      path: /var/tempo/wal
    local:
      path: /var/tempo/blocks

metrics_generator:
  registry:
    external_labels:
      source: tempo
      cluster: docker-compose
  storage:
    path: /var/tempo/generator/wal
    remote_write:
      - url: http://prometheus:9090/api/v1/write
        send_exemplars: true
  traces_storage:
    path: /var/tempo/generator/traces
  processor:
    service_graphs:
      dimensions:
        - service.namespace
    span_metrics:
      dimensions:
        - service.namespace

overrides:
  defaults:
    metrics_generator:
      processors: [service-graphs, span-metrics]

analytics:
  reporting_enabled: false
```

### Prometheus Configuration

```yaml
# prometheus.yml
global:
  scrape_interval: 15s
  evaluation_interval: 15s

# Enable remote write receiver (so OTel Collector and Tempo can push metrics)
# This is enabled via command-line flag in docker-compose.yml

scrape_configs:
  - job_name: 'prometheus'
    static_configs:
      - targets: ['localhost:9090']

  # Scrape your .NET services (add entries as you build them)
  # - job_name: 'dotnet-services'
  #   static_configs:
  #     - targets: ['order-service:8080']
```

### OpenTelemetry Collector Configuration

```yaml
# otel-collector-config.yaml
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
    send_batch_size: 1024

  memory_limiter:
    check_interval: 1s
    limit_mib: 256
    spike_limit_mib: 64

  resource:
    attributes:
      - key: deployment.environment
        value: local
        action: upsert

exporters:
  otlp/tempo:
    endpoint: tempo:4317
    tls:
      insecure: true

  prometheusremotewrite:
    endpoint: http://prometheus:9090/api/v1/write
    resource_to_telemetry_conversion:
      enabled: true

  loki:
    endpoint: http://loki:3100/loki/api/v1/push
    default_labels_enabled:
      exporter: false
      job: true

  debug:
    verbosity: basic

service:
  pipelines:
    traces:
      receivers: [otlp]
      processors: [memory_limiter, resource, batch]
      exporters: [otlp/tempo, debug]

    metrics:
      receivers: [otlp]
      processors: [memory_limiter, resource, batch]
      exporters: [prometheusremotewrite]

    logs:
      receivers: [otlp]
      processors: [memory_limiter, resource, batch]
      exporters: [loki]
```

### Grafana Data Source Provisioning

```yaml
# grafana/provisioning/datasources/datasources.yaml
apiVersion: 1

datasources:
  - name: Prometheus
    type: prometheus
    access: proxy
    url: http://prometheus:9090
    isDefault: true
    uid: prometheus
    jsonData:
      httpMethod: POST
      exemplarTraceIdDestinations:
        - name: traceID
          datasourceUid: tempo

  - name: Loki
    type: loki
    access: proxy
    url: http://loki:3100
    uid: loki
    jsonData:
      derivedFields:
        - name: TraceID
          datasourceUid: tempo
          matcherRegex: '"[Tt]race[Ii][Dd]"\s*:\s*"(\w+)"'
          url: "$${__value.raw}"

  - name: Tempo
    type: tempo
    access: proxy
    url: http://tempo:3200
    uid: tempo
    jsonData:
      tracesToLogsV2:
        datasourceUid: loki
        filterByTraceID: true
        filterBySpanID: true
      tracesToMetrics:
        datasourceUid: prometheus
      serviceMap:
        datasourceUid: prometheus
      nodeGraph:
        enabled: true
      lokiSearch:
        datasourceUid: loki
```

---

## 4. Docker Compose — The Complete Stack

```yaml
# docker-compose.yml
version: "3.9"

services:
  # ── Grafana ───────────────────────────────────────────────
  grafana:
    image: grafana/grafana:11.4.0
    container_name: grafana
    ports:
      - "3000:3000"
    environment:
      - GF_SECURITY_ADMIN_USER=admin
      - GF_SECURITY_ADMIN_PASSWORD=admin
      - GF_AUTH_ANONYMOUS_ENABLED=true
      - GF_AUTH_ANONYMOUS_ORG_ROLE=Admin
      - GF_AUTH_DISABLE_LOGIN_FORM=true
    volumes:
      - ./grafana/provisioning:/etc/grafana/provisioning
      - grafana-data:/var/lib/grafana
    depends_on:
      - prometheus
      - loki
      - tempo
    networks:
      - lgtm

  # ── Prometheus ────────────────────────────────────────────
  prometheus:
    image: prom/prometheus:v2.54.1
    container_name: prometheus
    command:
      - '--config.file=/etc/prometheus/prometheus.yml'
      - '--storage.tsdb.path=/prometheus'
      - '--web.enable-remote-write-receiver'
      - '--enable-feature=exemplar-storage'
      - '--enable-feature=native-histograms'
    ports:
      - "9090:9090"
    volumes:
      - ./prometheus.yml:/etc/prometheus/prometheus.yml:ro
      - prometheus-data:/prometheus
    networks:
      - lgtm

  # ── Loki ──────────────────────────────────────────────────
  loki:
    image: grafana/loki:3.3.2
    container_name: loki
    command: -config.file=/etc/loki/loki-config.yaml
    ports:
      - "3100:3100"
    volumes:
      - ./loki-config.yaml:/etc/loki/loki-config.yaml:ro
      - loki-data:/loki
    networks:
      - lgtm

  # ── Tempo ─────────────────────────────────────────────────
  tempo:
    image: grafana/tempo:2.6.1
    container_name: tempo
    command: ["-config.file=/etc/tempo/tempo-config.yaml"]
    ports:
      - "3200:3200"   # Tempo HTTP API
      - "9095:9095"   # Tempo gRPC (internal)
    volumes:
      - ./tempo-config.yaml:/etc/tempo/tempo-config.yaml:ro
      - tempo-data:/var/tempo
    networks:
      - lgtm

  # ── OpenTelemetry Collector ───────────────────────────────
  otel-collector:
    image: otel/opentelemetry-collector-contrib:0.114.0
    container_name: otel-collector
    command: ["--config=/etc/otel-collector-config.yaml"]
    ports:
      - "4317:4317"   # OTLP gRPC receiver
      - "4318:4318"   # OTLP HTTP receiver
    volumes:
      - ./otel-collector-config.yaml:/etc/otel-collector-config.yaml:ro
    depends_on:
      - loki
      - tempo
      - prometheus
    networks:
      - lgtm

volumes:
  grafana-data:
  prometheus-data:
  loki-data:
  tempo-data:

networks:
  lgtm:
    driver: bridge
```

---

## 5. Starting the Stack

```bash
# Start all services
docker compose up -d

# Verify all containers are running
docker compose ps

# Expected output:
# NAME              STATUS
# grafana           running (0.0.0.0:3000->3000/tcp)
# prometheus        running (0.0.0.0:9090->9090/tcp)
# loki              running (0.0.0.0:3100->3100/tcp)
# tempo             running (0.0.0.0:3200->3200/tcp)
# otel-collector    running (0.0.0.0:4317->4317/tcp, 0.0.0.0:4318->4318/tcp)
```

---

## 6. Verifying Each Component

### Verify Prometheus

Open http://localhost:9090 in your browser.

1. Go to **Status → Targets** — you should see `prometheus` as UP
2. In the query box, type `up` and click Execute — you should see `up{job="prometheus"} = 1`

### Verify Loki

```bash
# Check Loki is ready
curl -s http://localhost:3100/ready
# Expected: "ready"

# Check Loki config
curl -s http://localhost:3100/config | head -20
```

### Verify Tempo

```bash
# Check Tempo is ready
curl -s http://localhost:3200/ready
# Expected: "ready"

# Check Tempo status
curl -s http://localhost:3200/status | head -20
```

### Verify OTel Collector

```bash
# Check Collector is running (view logs)
docker logs otel-collector --tail 20

# You should see:
# "Everything is ready. Begin running and processing data."
```

### Verify Grafana

Open http://localhost:3000 in your browser.

1. You should be logged in automatically (anonymous auth enabled)
2. Go to **Connections → Data sources** — you should see Prometheus, Loki, and Tempo
3. Click each data source → click **Save & test** — all should show green "Data source is working"

### Verify Cross-Signal Correlation

1. Go to **Explore** (compass icon in the left sidebar)
2. Select **Tempo** as the data source
3. Change the query type to **Search**
4. You should see the Tempo query interface (no traces yet — we haven't sent any)

### Send a Test Trace

To verify the full pipeline, send a test trace using `curl`:

```bash
# Send a test trace via OTLP HTTP
curl -X POST http://localhost:4318/v1/traces \
  -H "Content-Type: application/json" \
  -d '{
    "resourceSpans": [{
      "resource": {
        "attributes": [{
          "key": "service.name",
          "value": { "stringValue": "test-service" }
        }]
      },
      "scopeSpans": [{
        "spans": [{
          "traceId": "5b8efff798038103d269b633813fc60c",
          "spanId": "eee19b7ec3c1b174",
          "name": "test-span",
          "kind": 1,
          "startTimeUnixNano": "'$(date +%s)000000000'",
          "endTimeUnixNano": "'$(( $(date +%s) + 1 ))000000000'",
          "attributes": [{
            "key": "test",
            "value": { "stringValue": "hello-lgtm" }
          }]
        }]
      }]
    }]
  }'
```

After sending, go to Grafana → Explore → Tempo → search for the trace by ID: `5b8efff798038103d269b633813fc60c`.

---

## 7. Useful Commands

```bash
# View logs for a specific service
docker logs grafana --tail 50 -f
docker logs prometheus --tail 50 -f
docker logs loki --tail 50 -f
docker logs tempo --tail 50 -f
docker logs otel-collector --tail 50 -f

# Restart a single service (after config change)
docker compose restart loki
docker compose restart otel-collector

# Stop the entire stack
docker compose down

# Stop and remove all data (clean restart)
docker compose down -v

# Check resource usage
docker stats
```

---

## 8. Troubleshooting

### Common Issues

| Symptom | Likely Cause | Fix |
|---|---|---|
| Container exits immediately | Config file syntax error | `docker logs <container>` to see the error |
| Grafana shows "Data source is working" but no data | No telemetry has been sent yet | Send a test trace (above) or continue to Part 9 |
| Port already in use | Another service using the port | Stop the conflicting service or change the port mapping |
| Loki "context deadline exceeded" | Loki starting up slowly | Wait 30 seconds and retry |
| OTel Collector shows export errors | Backend not ready | Check `docker compose ps` — all backends should be running |
| Tempo "error writing to WAL" | Volume permissions | Run `docker compose down -v` and restart |

### Config Change Workflow

When you modify a configuration file:

```bash
# 1. Edit the file
vim otel-collector-config.yaml

# 2. Restart only the affected service
docker compose restart otel-collector

# 3. Check logs for errors
docker logs otel-collector --tail 20
```

---

## ✅ Part 8 Complete

You now have:
- **A fully operational LGTM stack** running locally in Docker
- **All five components** — Grafana, Prometheus, Loki, Tempo, and OTel Collector
- **Pre-configured Grafana data sources** with cross-signal correlation links
- **Verified health** of every component
- **Sent a test trace** through the complete pipeline

This local stack is what you will use for all subsequent parts. When you add OpenTelemetry to your .NET services (Part 9), they will export telemetry to this stack.

Next: **Part 9 — Integrating with .NET**
