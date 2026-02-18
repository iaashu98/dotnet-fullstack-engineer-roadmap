# Section 3: Observability — Scenarios & Rapid Fire

> **Part 3 of 4** — Observability, Monitoring & Logging in .NET (AWS) Distributed Systems  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

### Scenario-Based (Q19–Q22)
19. [Debugging Intermittent Checkout Latency](#q19-debugging-intermittent-checkout-latency)
20. [Diagnosing Stuck SQS Pipeline](#q20-diagnosing-stuck-sqs-pipeline)
21. [Designing Complete Observability Stack from Scratch](#q21-designing-complete-observability-stack-from-scratch)
22. [Root-Causing Partial Failures Post-Deployment](#q22-root-causing-partial-failures-post-deployment)

### Rapid Fire (Q23–Q35)
23. [CloudWatch Metrics vs Logs Insights Metrics](#q23-cloudwatch-metrics-vs-logs-insights-metrics)
24. [Activity vs ActivitySource in .NET](#q24-activity-vs-activitysource-in-net)
25. [W3C Trace Context](#q25-w3c-trace-context)
26. [Embedded Metric Format (EMF)](#q26-embedded-metric-format-emf)
27. [X-Ray Annotations vs Metadata](#q27-x-ray-annotations-vs-metadata)
28. [Metric Filters in CloudWatch](#q28-metric-filters-in-cloudwatch)
29. [Detecting Memory Leaks in .NET on ECS](#q29-detecting-memory-leaks-in-net-on-ecs)
30. [Container Insights vs Application Insights](#q30-container-insights-vs-application-insights)
31. [Log Levels in Production .NET](#q31-log-levels-in-production-net)
32. [Span Links vs Parent-Child in Tracing](#q32-span-links-vs-parent-child-in-tracing)
33. [CloudWatch Agent vs ADOT Collector](#q33-cloudwatch-agent-vs-adot-collector)
34. [EventCounters vs System.Diagnostics.Metrics](#q34-eventcounters-vs-systemdiagnosticsmetrics)
35. [Grafana + AWS Integration](#q35-grafana--aws-integration)

---

## Q19: Debugging Intermittent Checkout Latency

**🎯 Scenario:** Your e-commerce platform has 12 .NET microservices on ECS Fargate. Users report intermittent slow checkout. Latency spikes happen randomly, 5-10 times per day, lasting 2-3 minutes. How do you investigate?

### Deep Dive Investigation

**Phase 1 - Establish the Scope:**
Open CloudWatch ServiceLens service map. Identify which services are involved in the checkout flow: API Gateway -> CheckoutService -> InventoryService -> PaymentService -> OrderService -> NotificationService.

Check ALB `TargetResponseTime` P99 for each service. Identify which service shows latency spikes correlated with the reported times.

**Phase 2 - Trace Analysis:**
Open X-Ray. Filter traces by: URL path contains "/checkout", response time > 3 seconds, time range matching the incident window.

Examine the trace waterfall. Identify the slow span. Common patterns:
*   **One downstream service consistently slow:** Database or external dependency issue.
*   **All spans slightly slower:** Network or infrastructure issue.
*   **One span intermittently slow:** Connection pool exhaustion, thread starvation, GC pressure.

**Phase 3 - Deep Dive on the Slow Service:**
Say X-Ray shows **PaymentService** has a 4-second span calling the external payment gateway.

Check PaymentService logs in CloudWatch Logs Insights:
```
filter Properties.ServiceName = "PaymentService"
| filter Properties.ElapsedMs > 3000
| fields @timestamp, Properties.TraceId, Properties.Endpoint, Properties.ElapsedMs
| sort @timestamp desc
```
Check if the slow calls are to a specific endpoint or all endpoints. Check HttpClient connection metrics.

**Phase 4 - Root Cause Hypothesis Testing:**

*   **Hypothesis 1 - External Payment Gateway Slow:** Check the latency metric for outgoing HTTP calls to the payment gateway. If the gateway itself is slow, you need retries with exponential backoff and a circuit breaker.
*   **Hypothesis 2 - Connection Pool Exhaustion:** .NET HttpClient connection pooling issue. If HttpClient is not reused (new HttpClient() per request), connection pool exhaustion causes delays. Check application logs for `SocketException` or `HttpRequestException`. Solution: Use `IHttpClientFactory`.
*   **Hypothesis 3 - Thread Pool Starvation:** If the service uses sync-over-async patterns (`.Result`, `.Wait()`), the ThreadPool gets starved. Check .NET EventCounters: ThreadPool Queue Length. If queue length spikes during incidents, this is the cause.
*   **Hypothesis 4 - GC Pauses:** Check Gen2 GC collection count and duration. If Gen2 GC correlates with latency spikes, the service has a memory allocation issue.

**Phase 5 - Fix and Validate:**
Implement the fix. Add targeted metrics and traces around the fixed area. Monitor the next 48 hours for recurrence.

### Summary Table
| Pattern | Likely Cause | Fix |
|---------|-------------|-----|
| One downstream consistently slow | Database or external dependency | Circuit breaker, optimize query |
| All spans slightly slower | Network or infrastructure | Scale out, check VPC limits |
| One span intermittently slow | Connection pool, Thread starvation, GC | `IHttpClientFactory`, async/await, memory profiling |

> **Key Takeaway:** Without distributed tracing, you would spend hours checking each service independently. With X-Ray and correlated logs, you can pinpoint the slow service and the specific operation within minutes.

---

## Q20: Diagnosing Stuck SQS Pipeline

**🎯 Scenario:** Your SQS-based order processing pipeline stops processing messages. The queue depth is growing. How do you diagnose and what observability should you have had in place?

### Immediate Diagnosis

**Step 1 - Check SQS Metrics in CloudWatch:**
*   `ApproximateNumberOfMessagesVisible`: Is it growing? (Yes, confirmed).
*   `NumberOfMessagesSent`: Are new messages still arriving? (Tells you if publishers are active).
*   `NumberOfMessagesReceived`: Is the consumer reading messages? If this metric drops to zero, the consumer has stopped.
*   `NumberOfMessagesDeleted`: Are messages being acknowledged? If messages are received but not deleted, they return to the queue after visibility timeout.
*   `ApproximateAgeOfOldestMessage`: How old is the backlog?

**Step 2 - Check Consumer Service Health:**
*   **ECS:** Is the task running? Check task status in ECS console or CloudWatch.
*   **Container logs:** Check CloudWatch Logs for the consumer service. Look for exceptions, crashes, OOM kills.
*   **Health check:** Is the readiness probe passing?

**Step 3 - Check Consumer Application Logs:**
```
filter Properties.ServiceName = "OrderConsumer"
| filter @timestamp > ago(1h)
| filter Level = "Error" or Level = "Warning"
| sort @timestamp desc
```

### Common Root Causes

**Cause 1 - Consumer Crashed:**
The ECS task exited. Check ECS events for `StoppedReason`. Common: OutOfMemory, application exception, failed health check.

**Cause 2 - Consumer Alive but Not Processing:**
The consumer is running but stuck. Thread deadlock, infinite loop, or awaiting a response from a downstream service that is down. Check thread dump, check downstream service health.

**Cause 3 - Poison Message:**
A malformed message causes the consumer to crash or throw an exception on every attempt. The message returns to the queue after visibility timeout and is reprocessed, causing a loop.
*   Check DLQ: If you have a DLQ configured with `maxReceiveCount`, the poison message should end up there.
*   Check SQS `ApproximateNumberOfMessagesNotVisible`: High count means messages are in-flight but not being completed.

**Cause 4 - Database Lock or Connection Issue:**
The consumer processes messages by writing to a database. If the database connection pool is exhausted or a long-running transaction holds locks, the consumer appears stuck.

### Observability You Should Have in Place
1.  **SQS Dashboard:** Queue depth, message age, receive/delete rates, DLQ depth.
2.  **Consumer Metrics:** Messages processed per minute (counter), processing time per message (histogram), error count per message type (counter).
3.  **Alerts:** Queue depth > threshold for > 5 minutes, DLQ depth > 0, consumer task count drops.
4.  **Consumer Logging:** Log every message received (`MessageId`, approximate receive count), processing outcome (success/failure), and processing duration.
5.  **Distributed Tracing:** Trace from publisher through SQS to consumer using message attributes.
6.  **Dead Letter Queue Alert:** Immediate notification when any message lands in DLQ.

> ⚠️ **Common Mistakes:**
> - Not having a DLQ configured, so poison messages loop forever
> - Not monitoring `AgeOfOldestMessage` (the queue depth might look fine, but messages are ancient)
> - Not logging the receive count on each message (helps identify poison messages)

---

## Q21: Designing Complete Observability Stack from Scratch

**🎯 Scenario:** You are tasked with setting up observability for a new .NET microservices platform from scratch on AWS ECS. You have 8 services, a PostgreSQL RDS database, Redis ElastiCache, SQS queues, and an ALB. Design the complete observability stack.

### Layer 1 - Instrumentation (Application Level)
Each .NET service:
*   **OpenTelemetry SDK** for traces and metrics (`AddAspNetCoreInstrumentation`, `AddHttpClientInstrumentation`, `AddSqlClientInstrumentation`, `AddRedisInstrumentation`).
*   **Serilog** for structured logging with `CompactJsonFormatter` to stdout.
*   **Enrichers:** `ServiceName`, `Environment`, `MachineName`, `TraceId`, `SpanId`.
*   **Custom ActivitySource** for business operations.
*   **Custom Meter** for business metrics (`orders.processed`, `payments.completed`).
*   **Health checks:** `/health/live` (liveness), `/health/ready` (readiness with DB, Redis, SQS checks).

### Layer 2 - Collection
*   **ADOT Collector** as ECS sidecar: Receives OTLP from application (traces + metrics), exports to X-Ray and CloudWatch via EMF exporter.
*   **Logs:** ECS `awslogs` log driver sends stdout to CloudWatch Log Groups. One log group per service (`/ecs/{service-name}`). Retention: 30 days for all environments, 90 days for production.

### Layer 3 - Storage and Analysis
*   **Traces:** AWS X-Ray (30-day retention).
*   **Metrics:** CloudWatch Metrics (custom namespace per service).
*   **Logs:** CloudWatch Logs (queryable via Logs Insights).
*   **Optional:** Stream production logs to OpenSearch via subscription filter for advanced analytics.

### Layer 4 - Dashboards

| Dashboard | Contents |
|-----------|---------|
| **Platform Overview** | Total request rate, overall error rate, ALB response time P50/P95/P99, ECS cluster CPU/Memory, active service count. |
| **Per-Service** | Request rate, error rate, latency percentiles, dependency call latency, ThreadPool queue length, GC collections. |
| **Infrastructure** | RDS (CPU, connections, latency), ElastiCache (hits/misses, evictions), SQS (depth, age, DLQ), ECS (CPU, memory). |
| **SLO** | Availability SLI (4-week rolling), Latency SLI (P99 vs target), Error budget remaining. |

### Layer 5 - Alerting

**Critical (Page - PagerDuty):**
*   Any service health check failing > 2 minutes.
*   Error rate > 10% for > 3 minutes.
*   DLQ depth > 0 (new messages in any DLQ).
*   RDS CPU > 90% for > 5 minutes.
*   SQS message age > 15 minutes.

**Warning (Slack):**
*   Error rate > 2% for > 5 minutes.
*   P99 latency > 2x baseline for > 5 minutes.
*   Queue depth growing consistently for > 10 minutes.
*   Redis cache hit rate < 80%.
*   ECS task restarts > 3 in 10 minutes.

**Informational (Email):**
*   Weekly SLO report.
*   Daily error summary.
*   Capacity planning metrics.

### Layer 6 - Runbooks
Create SSM Automation documents for: Service restart procedure, Database failover procedure, Queue drain procedure, Scaling procedures.

### Cost Estimate (Rough)
*   **CloudWatch Logs:** ~$0.50/GB ingestion. 8 services at ~1GB/day = ~$120/month.
*   **CloudWatch Metrics:** ~$0.30 per custom metric/month. ~200 metrics = ~$60/month.
*   **CloudWatch Alarms:** ~$0.10 per alarm. ~50 alarms = ~$5/month.
*   **X-Ray:** ~$5 per million traces. At 10% sampling and 1M requests/day = ~$150/month.
*   **Total estimate:** ~$350-500/month for full observability.

---

## Q22: Root-Causing Partial Failures Post-Deployment

**🎯 Scenario:** After a deployment, your .NET service starts throwing `NullReferenceException` at a rate of 50 per minute, but only for 10% of requests. How do you use observability to identify the root cause?

### Step-by-Step Investigation

**Step 1 - Confirm the Scope:**
Query CloudWatch Logs Insights:
```
filter Properties.ExceptionType = "System.NullReferenceException"
| stats count() by bin(5m)
| sort @timestamp desc
```
Confirm the spike started exactly at the deployment time.

**Step 2 - Identify Affected Requests:**
```
filter Properties.ExceptionType = "System.NullReferenceException"
| stats count() by Properties.RequestPath, Properties.HttpMethod
| sort count() desc
```
This tells you which endpoint is affected. Say it is `POST /api/orders`.

**Step 3 - Check if it correlates to specific inputs:**
```
filter Properties.ExceptionType = "System.NullReferenceException"
| filter Properties.RequestPath = "/api/orders"
| fields @timestamp, Properties.TraceId, Properties.UserId, Properties.StackTrace
| limit 20
```
Examine the stack trace. It points to `OrderService.ProcessOrder` line 47 where `order.ShippingAddress.City` is null.

**Step 4 - Identify Why Only 10%:**
The issue is that 10% of orders have no shipping address (digital products). The new code assumes `ShippingAddress` is always non-null.

**Step 5 - Validate with Traces:**
Pick a few `TraceId`s from the error logs. Open in X-Ray. Confirm the trace shows the error span with the exception. Check if there is a pattern in the request payload.

**Step 6 - Deploy Fix:**
Fix the null check, deploy. Monitor the `NullReferenceException` count. It should drop to zero.

### Observability Benefits
1.  **Immediate detection** via error rate alarm.
2.  **Rapid scoping** via log query on exception type.
3.  **Root cause** via stack trace in structured logs.
4.  **Impact assessment** via count and affected endpoint.
5.  **Validation** via trace inspection and post-fix monitoring.
6.  **Time to resolution:** 15-30 minutes (vs hours without observability).

---

## Rapid Fire — Q23–Q35

### Q23: CloudWatch Metrics vs Logs Insights Metrics
**CloudWatch Metrics** are time-series data points stored in the metrics store. They have dimensions, namespaces, and support math expressions, alarms, and anomaly detection. Resolution is 1-second to 5-minute granularity. They persist for 15 months.

**CloudWatch Logs Insights metrics** are computed on the fly by querying log data. They exist only as query results. You cannot set alarms directly on them. However, you can use **Metric Filters** to create persistent CloudWatch Metrics from log patterns, which then support alarms.

---

### Q24: Activity vs ActivitySource in .NET
**`ActivitySource`** is a factory that creates `Activity` instances. You create one `ActivitySource` per logical component (e.g., "OrderService.Processing").
**`Activity`** represents a single span in a distributed trace.
`ActivitySource.StartActivity()` creates and starts a new Activity. If no listener (like OpenTelemetry) is registered for that ActivitySource, `StartActivity` returns `null`, making it **zero-cost** when tracing is disabled.

---

### Q25: W3C Trace Context
**W3C Trace Context** is a standard for propagating trace context across service boundaries via HTTP headers. It defines two headers: `traceparent` (contains trace-id, parent-span-id, trace-flags) and `tracestate` (vendor-specific data). .NET uses W3C Trace Context by default since .NET 5. This replaced the older `Request-Id` / `Correlation-Context` format.

---

### Q26: Embedded Metric Format (EMF)
**EMF** is a JSON format that lets you embed metric definitions within log entries. When CloudWatch Logs receives an EMF-formatted log, it **automatically extracts the metric data** and publishes it to CloudWatch Metrics. This avoids the need for separate `PutMetricData` API calls. You get both a log entry and a metric from a single write.

---

### Q27: X-Ray Annotations vs Metadata

| | Annotations | Metadata |
|-|------------|----------|
| **Indexed** | ✅ Yes | ❌ No |
| **Searchable** | ✅ Filter traces by them | ❌ Cannot search |
| **Limit** | 50 per segment | Unlimited |
| **Types** | String, number, boolean | Any JSON |
| **Use for** | `OrderId`, `CustomerId`, `Environment` | Request payload, config values |

**Annotations** are indexed key-value pairs (string, number, boolean). You can filter and search traces by annotations.
**Metadata** is non-indexed key-value pairs that can store any JSON object. Cannot be used to filter traces. Use for supplementary data useful during debugging (request payload, configuration values).

---

### Q28: Metric Filters in CloudWatch
A **metric filter** defines a pattern to search for in CloudWatch Logs and a CloudWatch Metric to publish when the pattern is matched. For example, a filter that matches log entries containing `"ERROR"` and increments a custom metric `ErrorCount`. You can then create alarms on this metric.

---

### Q29: Detecting Memory Leaks in .NET on ECS
*   Monitor **Gen2 GC collection count** (should be low and stable).
*   Monitor **process working set** size over time (should not continuously grow).
*   Use **OpenTelemetry runtime instrumentation** to export .NET GC metrics.
*   Set up **CloudWatch Container Insights** for container-level memory. Alert if memory usage exceeds 80% of container limit.
*   For diagnosis, capture a memory dump using `dotnet-dump` and analyze with `dotnet-gcdump` or Visual Studio.

---

### Q30: Container Insights vs Application Insights
**Container Insights** collects infrastructure metrics from ECS and EKS (CPU, memory, network, disk at cluster, service, task, pod level).
**Application Insights** monitors application components, detects anomalies, and sets up dashboards automatically for supported technologies.
Container Insights is for **infrastructure visibility**; Application Insights is for **application-level anomaly detection** with less manual configuration.

---

### Q31: Log Levels in Production .NET
Default production level: **`Information`**. Never use `Debug` or `Trace` in production unless temporarily for incident investigation.
Use **dynamic log level switching**: store the minimum level in AWS Parameter Store or AppConfig. Use `Serilog.Settings.Configuration` to reload levels without redeployment.
Use `LoggerFilterOptions` to set per-category overrides (e.g., `Microsoft.AspNetCore` at Warning to reduce noise, `YourApp.Services` at Information).

---

### Q32: Span Links vs Parent-Child in Tracing

| | Parent-Child | Span Link |
|-|--------------|-----------|
| **Relationship** | Direct causal | Non-causal |
| **Example** | Service A calls Service B → child span | Batch consumer processes 10 SQS messages → links to 10 producer spans |
| **Timing** | Child within parent's timing | Independent |

**Parent-child** represents a direct causal relationship. A span that calls a downstream service creates a child span.
**Span link** represents a non-causal relationship. For example, a batch consumer processing 10 SQS messages generates one processing span linked to the 10 producer spans.

---

### Q33: CloudWatch Agent vs ADOT Collector

| | CloudWatch Agent | ADOT Collector |
|-|-----------------|----------------|
| **Collects** | System metrics (CPU/memory/disk), StatsD, log files | OpenTelemetry data (OTLP) |
| **Exports to** | CloudWatch only | Multiple backends (X-Ray, CloudWatch, Prometheus) |
| **Use Case** | System/Infra metrics | Application telemetry |

**CloudWatch Agent** collects system metrics and log files. Publishes to CloudWatch only.
**ADOT Collector** receives OpenTelemetry data (OTLP), processes it, and exports to multiple backends. It is vendor-neutral.

---

### Q34: EventCounters vs System.Diagnostics.Metrics

| | EventCounters (.NET Core 3.0+) | System.Diagnostics.Metrics (.NET 6+) |
|-|-------------------------------|--------------------------------------|
| **API** | EventSource events | Counter, Histogram, UpDownCounter |
| **Consumer** | `dotnet-counters`, EventListener | **OpenTelemetry exporters** (native integration) |
| **Recommendation** | Legacy | ✅ **Use for new code** |

**System.Diagnostics.Metrics** is the new API, aligned with OpenTelemetry. It integrates natively with OpenTelemetry exporters. Microsoft recommends using it for new code.

---

### Q35: Grafana + AWS Integration
**Grafana** is an open-source visualization platform. **Amazon Managed Grafana** is the managed AWS service.
It supports CloudWatch as a native data source. You can create dashboards that query CloudWatch Metrics, CloudWatch Logs, X-Ray traces, and Prometheus metrics from a **single pane**. It supports alerting, annotations, and variables for templated dashboards. For .NET teams, it provides a unified view that CloudWatch dashboards alone cannot match in flexibility.

---

*End of Section 3 — Scenarios & Rapid Fire*
