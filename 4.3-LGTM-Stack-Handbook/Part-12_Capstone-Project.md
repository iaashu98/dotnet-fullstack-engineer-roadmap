# Part 12 — Capstone Project: E-Commerce Observability Platform

> *"This is where everything comes together. You will not just read about observability — you will build a system, break it, and debug it using only the LGTM stack."*

---

## 1. Project Overview

### What You Will Build

A fully observable e-commerce platform with:
- **5 microservices** communicating via HTTP and messaging
- **Complete LGTM stack** with pre-configured dashboards and alerts
- **Failure simulation** endpoints that let you inject faults
- **End-to-end tracing** across all services
- **Business + technical metrics** visible in Grafana

### Architecture

```
                        ┌──────────┐
                        │  Client  │
                        └─────┬────┘
                              │
                              ▼
                     ┌────────────────┐
                     │  API Gateway   │
                     │  (port 5000)   │
                     └───┬────┬───┬───┘
                         │    │   │
              ┌──────────┘    │   └──────────┐
              ▼               ▼              ▼
     ┌────────────────┐ ┌──────────┐ ┌──────────────┐
     │  Catalog       │ │  Order   │ │  User        │
     │  Service       │ │  Service │ │  Service     │
     │  (port 5001)   │ │ (5002)   │ │  (port 5003) │
     └────────────────┘ └─────┬────┘ └──────────────┘
                              │
                              ▼
                     ┌────────────────┐
                     │   Payment      │
                     │   Service      │
                     │   (port 5004)  │
                     └────────────────┘

     All services → OTel Collector → Loki + Prometheus + Tempo → Grafana
```

### Service Responsibilities

| Service | Responsibility | Dependencies |
|---|---|---|
| **API Gateway** | Routing, authentication, rate limiting | All services |
| **Catalog Service** | Product listing, search, stock levels | PostgreSQL |
| **Order Service** | Order creation, processing, status tracking | Payment, Catalog, PostgreSQL |
| **User Service** | User profiles, authentication, preferences | PostgreSQL |
| **Payment Service** | Payment processing, refunds | External API simulation |

---

## 2. Telemetry Design

### Custom Metrics Per Service

```
API Gateway:
  gateway.requests.total          counter    — requests by endpoint and status
  gateway.request.duration        histogram  — response time by endpoint
  gateway.active_connections      gauge      — concurrent client connections

Catalog Service:
  catalog.products.viewed         counter    — product views by category
  catalog.search.duration         histogram  — search response time
  catalog.search.results_count    histogram  — results per search
  catalog.stock.level             gauge      — current stock by product (top 50)

Order Service:
  orders.created.total            counter    — orders by status and payment method
  orders.processing.duration      histogram  — end-to-end order processing time
  orders.value.total              counter    — total revenue (sum of order amounts)
  orders.in_progress              updown     — orders currently being processed
  orders.failed.total             counter    — failed orders by reason

Payment Service:
  payments.processed.total        counter    — payments by method and status
  payments.processing.duration    histogram  — payment processing time
  payments.amount.total           counter    — total amount processed
  payments.declined.total         counter    — declined payments by reason

User Service:
  users.authenticated.total       counter    — auth attempts by result
  users.auth.duration             histogram  — authentication time
  users.active_sessions           gauge      — current active sessions
```

### Custom Trace Spans

Each service should create business-level spans:

```
API Gateway:
  RouteRequest, ValidateApiKey, RateLimitCheck

Catalog Service:
  SearchProducts, GetProductDetails, CheckStock, UpdateStock

Order Service:
  CreateOrder, ValidateOrder, ReserveInventory, ProcessPayment, FinalizeOrder

Payment Service:
  ProcessPayment, ValidateCard, ChargePayment, HandleDecline

User Service:
  AuthenticateUser, ValidateToken, GetUserProfile
```

### Structured Log Events

```csharp
// Key business events that should be logged with context
_logger.LogInformation("Order {OrderId} created. Customer: {CustomerId}, Items: {ItemCount}, Total: {Total}",
    orderId, customerId, itemCount, total);

_logger.LogWarning("Payment declined for order {OrderId}. Reason: {DeclineReason}, Method: {PaymentMethod}",
    orderId, declineReason, paymentMethod);

_logger.LogError(ex, "Stock reservation failed. Product: {ProductId}, Requested: {Quantity}, Available: {Available}",
    productId, requested, available);

_logger.LogInformation("User {UserId} authenticated successfully. Method: {AuthMethod}, Duration: {AuthDurationMs}ms",
    userId, authMethod, authDurationMs);
```

---

## 3. Docker Compose — Complete Setup

Extend the LGTM `docker-compose.yml` from Part 8 with all five services:

```yaml
  # ── Catalog Service ──────────────────────────────────────
  catalog-service:
    build: ./src/CatalogService
    container_name: catalog-service
    environment:
      - ASPNETCORE_URLS=http://+:5001
      - Otel__Endpoint=http://otel-collector:4317
      - ConnectionStrings__CatalogDb=Host=postgres;Port=5432;Database=catalogdb;Username=catalog;Password=secret
    depends_on: [otel-collector, postgres]
    networks: [lgtm]

  # ── Order Service ────────────────────────────────────────
  order-service:
    build: ./src/OrderService
    container_name: order-service
    environment:
      - ASPNETCORE_URLS=http://+:5002
      - Otel__Endpoint=http://otel-collector:4317
      - Services__CatalogService=http://catalog-service:5001
      - Services__PaymentService=http://payment-service:5004
      - Services__UserService=http://user-service:5003
      - ConnectionStrings__OrderDb=Host=postgres;Port=5432;Database=orderdb;Username=orders;Password=secret
    depends_on: [otel-collector, postgres, catalog-service, payment-service]
    networks: [lgtm]

  # ── Payment Service ──────────────────────────────────────
  payment-service:
    build: ./src/PaymentService
    container_name: payment-service
    environment:
      - ASPNETCORE_URLS=http://+:5004
      - Otel__Endpoint=http://otel-collector:4317
    depends_on: [otel-collector]
    networks: [lgtm]

  # ── User Service ─────────────────────────────────────────
  user-service:
    build: ./src/UserService
    container_name: user-service
    environment:
      - ASPNETCORE_URLS=http://+:5003
      - Otel__Endpoint=http://otel-collector:4317
      - ConnectionStrings__UserDb=Host=postgres;Port=5432;Database=userdb;Username=users;Password=secret
    depends_on: [otel-collector, postgres]
    networks: [lgtm]

  # ── API Gateway ──────────────────────────────────────────
  api-gateway:
    build: ./src/ApiGateway
    container_name: api-gateway
    ports: ["5000:5000"]
    environment:
      - ASPNETCORE_URLS=http://+:5000
      - Otel__Endpoint=http://otel-collector:4317
      - Services__CatalogService=http://catalog-service:5001
      - Services__OrderService=http://order-service:5002
      - Services__UserService=http://user-service:5003
    depends_on: [otel-collector, catalog-service, order-service, user-service]
    networks: [lgtm]
```

---

## 4. Grafana Dashboards

### Dashboard 1: Platform Overview

| Panel | Type | Query | Position |
|---|---|---|---|
| Total Request Rate | Stat | `sum(rate(http_server_request_duration_seconds_count[5m]))` | Top row |
| Global Error Rate | Gauge | Error rate across all services | Top row |
| Service Health | Table | `up` metric for each service | Top row |
| Request Rate by Service | Time Series | `sum by (service_name) (rate(http_server_...))` | Middle |
| P99 Latency by Service | Time Series | `histogram_quantile(0.99, ...)` by service | Middle |
| Service Map | Node Graph | Tempo service graph | Bottom |

### Dashboard 2: Order Flow

| Panel | Type | Query | Purpose |
|---|---|---|---|
| Orders Created/min | Time Series | `rate(orders_created_total[1m])` | Volume |
| Order Success/Fail | Pie Chart | `sum by (status) (increase(orders_created_total[1h]))` | Health |
| Order Processing P99 | Time Series | `histogram_quantile(0.99, rate(orders_processing_duration_bucket[5m]))` | Performance |
| Revenue/hour | Stat | `increase(orders_value_total[1h])` | Business |
| Payment decline reasons | Bar Chart | `sum by (reason) (increase(payments_declined_total[1h]))` | Diagnostics |
| Recent order errors | Logs | `{service_name="OrderService"} \|= "error"` | Investigation |

### Dashboard 3: Infrastructure

| Panel | Type | Query |
|---|---|---|
| CPU Usage by Service | Time Series | `process_cpu_usage` by service |
| Memory (Heap Size) | Time Series | `process_runtime_dotnet_gc_heap_size_bytes` |
| GC Collections | Time Series | `rate(process_runtime_dotnet_gc_collections_count_total[5m])` by generation |
| Thread Pool Usage | Time Series | `process_runtime_dotnet_thread_pool_threads_count` |
| Thread Pool Queue | Time Series | `process_runtime_dotnet_thread_pool_queue_length` |
| DB Connection Pool | Time Series | Active DB connections per service |

---

## 5. Alert Rules

```yaml
groups:
  - name: ecommerce-critical
    rules:
      - alert: ServiceDown
        expr: up == 0
        for: 1m
        labels: { severity: critical }
        annotations:
          summary: "{{ $labels.service_name }} is DOWN"

      - alert: HighOrderFailureRate
        expr: |
          rate(orders_failed_total[5m])
          / (rate(orders_created_total[5m]) + rate(orders_failed_total[5m])) > 0.1
        for: 5m
        labels: { severity: critical }
        annotations:
          summary: "Order failure rate > 10%"

      - alert: PaymentServiceSlow
        expr: |
          histogram_quantile(0.99,
            rate(payments_processing_duration_bucket[5m])) > 5
        for: 5m
        labels: { severity: warning }
        annotations:
          summary: "Payment P99 latency > 5s"

  - name: ecommerce-business
    rules:
      - alert: NoOrdersInLastHour
        expr: increase(orders_created_total[1h]) == 0
        for: 15m
        labels: { severity: warning }
        annotations:
          summary: "No orders created in the last hour during business hours"

      - alert: HighPaymentDeclineRate
        expr: |
          rate(payments_declined_total[5m])
          / rate(payments_processed_total[5m]) > 0.3
        for: 10m
        labels: { severity: warning }
        annotations:
          summary: "Payment decline rate > 30%"
```

---

## 6. Failure Simulation

### Building Chaos Endpoints

Add fault injection endpoints to each service:

```csharp
// Shared/ChaosEndpoints.cs
public static class ChaosEndpoints
{
    private static int _latencyMs = 0;
    private static double _errorRate = 0.0;
    private static bool _enabled = false;

    public static void MapChaosEndpoints(this WebApplication app)
    {
        var chaos = app.MapGroup("/chaos");

        // Inject latency
        chaos.MapPost("/latency/{ms:int}", (int ms) =>
        {
            _latencyMs = ms;
            _enabled = true;
            return Results.Ok($"Latency set to {ms}ms");
        });

        // Inject error rate (0.0 - 1.0)
        chaos.MapPost("/errors/{rate:double}", (double rate) =>
        {
            _errorRate = Math.Clamp(rate, 0.0, 1.0);
            _enabled = true;
            return Results.Ok($"Error rate set to {rate:P0}");
        });

        // Reset all faults
        chaos.MapPost("/reset", () =>
        {
            _latencyMs = 0;
            _errorRate = 0.0;
            _enabled = false;
            return Results.Ok("All faults reset");
        });

        // Get current chaos state
        chaos.MapGet("/status", () => Results.Ok(new
        {
            Enabled = _enabled,
            LatencyMs = _latencyMs,
            ErrorRate = _errorRate
        }));
    }

    // Middleware to apply chaos
    public static async Task ApplyChaos(HttpContext context, RequestDelegate next)
    {
        if (_enabled)
        {
            if (_latencyMs > 0)
                await Task.Delay(_latencyMs);

            if (_errorRate > 0 && Random.Shared.NextDouble() < _errorRate)
            {
                context.Response.StatusCode = 500;
                await context.Response.WriteAsJsonAsync(new
                {
                    error = "Chaos injection: simulated failure",
                    chaosLatency = _latencyMs,
                    chaosErrorRate = _errorRate
                });
                return;
            }
        }

        await next(context);
    }
}
```

### Simulation Scenarios

**Scenario 1: Slow Payment Service**
```bash
# Inject 3-second latency into Payment Service
curl -X POST http://localhost:5004/chaos/latency/3000

# Generate traffic
for i in {1..20}; do
  curl -X POST http://localhost:5000/api/orders \
    -H "Content-Type: application/json" \
    -d '{"customerId":"C-'$i'","items":[{"productId":"P1","quantity":1,"price":29.99}]}'
done

# Observe in Grafana:
# - Prometheus: P99 latency spikes to ~3s for Order Service
# - Tempo: Traces show Payment Service spans taking 3+ seconds
# - Loki: No errors (just slow) — latency is invisible in logs

# Reset
curl -X POST http://localhost:5004/chaos/reset
```

**Scenario 2: Payment Service Errors**
```bash
# 50% of Payment Service requests fail
curl -X POST http://localhost:5004/chaos/errors/0.5

# Generate traffic and observe:
# - Prometheus: Error rate alert fires for Order Service
# - Tempo: Traces show error status on Payment Service spans
# - Loki: Error logs with "Payment failed" messages
# - Grafana: Payment decline rate alert triggers
```

**Scenario 3: Cascading Failure**
```bash
# Catalog Service is slow → Order Service times out → API Gateway returns errors
curl -X POST http://localhost:5001/chaos/latency/10000

# What you'll see:
# - Catalog Service traces show 10s spans
# - Order Service traces show timeout errors
# - API Gateway returns 500/504 to clients
# - Alerts fire for multiple services
# - The root cause (Catalog latency) is visible in the trace waterfall
```

---

## 7. Debugging with LGTM — The Workflow

### Step 1: Alert Fires
Grafana alert: "OrderService error rate > 10%"

### Step 2: Dashboard Investigation
Open Order Flow dashboard → see error rate spike starting at 14:32

### Step 3: Identify the Pattern
Error rate correlates with Payment Service P99 latency increase

### Step 4: Examine Traces
Grafana Explore → Tempo → `{ resource.service.name = "OrderService" && status = error }` → find a failing trace

### Step 5: Read the Trace
```
OrderService: POST /api/orders                    ERROR ████████████ 3200ms
├── OrderService: CreateOrder                             ███████████ 3180ms
│   ├── CatalogService: GET /api/stock/check              █ 45ms     OK
│   └── PaymentService: POST /api/payments        ERROR   ██████████ 3100ms
│       └── PaymentService: ProcessPayment        ERROR   █████████ 3080ms
```

Root cause: PaymentService is returning errors after 3 seconds

### Step 6: Check Payment Service Logs
Click on the PaymentService span → "Logs for this span" → see:
```
14:32:45 [ERROR] PaymentService | Chaos injection: simulated failure
```

### Step 7: Resolve
```bash
curl -X POST http://localhost:5004/chaos/reset
```

### Step 8: Verify Recovery
Dashboard shows error rate dropping back to 0%. Alert resolves.

---

## Capstone Completion Checklist

- [ ] All 5 services running in Docker with OTel instrumentation
- [ ] LGTM stack receiving logs, metrics, and traces from all services
- [ ] Traces span across all services (Catalog → Order → Payment)
- [ ] Logs correlated with Trace IDs (click through from Loki to Tempo)
- [ ] Platform Overview dashboard shows service map and health
- [ ] Order Flow dashboard shows business metrics
- [ ] Alerts fire for high error rate and slow response time
- [ ] Failure simulation: slow payment → visible in traces and metrics
- [ ] Failure simulation: payment errors → alerts fire, root cause in traces
- [ ] Cascading failure → trace waterfall reveals the root cause service

---

## ✅ Part 12 Complete

You have designed:
- **A 5-service e-commerce platform** with full observability
- **Custom metrics and traces** for business and technical monitoring
- **Three Grafana dashboards** — platform, order flow, infrastructure
- **Alert rules** for both technical (error rate, latency) and business (no orders, high decline rate) scenarios
- **Chaos engineering endpoints** for simulating failures
- **A debugging workflow** using the full metric → trace → log correlation

Next: **Part 13 — Interview + Real World**
