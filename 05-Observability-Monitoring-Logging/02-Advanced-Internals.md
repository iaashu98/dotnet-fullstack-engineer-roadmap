# Section 2: Observability — Advanced Internals

> **Part 2 of 4** — Observability, Monitoring & Logging in .NET (AWS) Distributed Systems  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

### Advanced (Q14–Q18)
14. [Tail-Based vs Head-Based Sampling](#q14-tail-based-vs-head-based-sampling)
15. [Alerting Strategies & Alert Fatigue](#q15-alerting-strategies--alert-fatigue)
16. [Observability for Async Message-Driven Flows](#q16-observability-for-async-message-driven-flows)
17. [Lambda Observability](#q17-lambda-observability)
18. [SLOs and SLIs Implementation](#q18-slos-and-slis-implementation)

---

## Q14: Tail-Based vs Head-Based Sampling

**🔺 Advanced**

### Deep Dive
**Head-Based Sampling:**  
The sampling decision is made at the **entry point** of the trace (the head). If the first service decides to sample the trace, all downstream services honor that decision. If it decides not to sample, the entire trace is dropped.

*   **Pros:** Simple, low overhead, no additional infrastructure.
*   **Cons:** The decision is made **before** you know anything about the request. You might drop an error trace or a high-latency trace because you decided at the start to not sample it.

**Tail-Based Sampling:**  
The sampling decision is made **after** the trace is complete (the tail). All spans are collected temporarily, and then a decision is made based on the full trace data: was there an error? Was the latency above a threshold? Was a specific business operation involved?

*   **Pros:** Never miss important traces (errors, high latency). Much better signal-to-noise ratio.
*   **Cons:** Requires buffering all traces temporarily (memory/storage cost), adds latency to trace availability, more complex infrastructure. The collector must see all spans for a trace, which requires routing all spans from the same trace to the same collector instance (load balancing).

### AWS Specifics
*   **X-Ray:** Has its own sampling rules that act as head-based sampling with reservoirs.
*   **ADOT Collector:** Supports tail-based sampling but requires careful scaling. For multi-instance collector deployments, you need a load balancer that routes by trace ID.

### Comparison Summary
| Aspect | Head-Based | Tail-Based |
|--------|-----------|------------|
| **Decision point** | At trace entry (first service) | After trace completes |
| **Based on** | Random probability | Full trace data (errors, latency) |
| **Infra needed** | None extra | Collector with buffer |
| **Signal quality** | May miss errors | Never misses important traces |

### Implementation in .NET

**Head-Based (Standard OTel):**
```csharp
.WithTracing(t => t.SetSampler(new TraceIdRatioBasedSampler(0.1))) // 10% sampling
```
The sampler sets a flag in the trace context header (`traceparent`). Downstream services read this flag and respect it.

**Tail-Based (ADOT Collector Configuration):**
The app sends 100% of spans. The Collector filters them.

```yaml
processors:
  tail_sampling:
    decision_wait: 10s
    policies:
      - name: errors-policy
        type: status_code
        status_code: {status_codes: [ERROR]}    # Keep 100% of errors
      - name: slow-traces
        type: latency
        latency: {threshold_ms: 2000}           # Keep 100% of slow traces (>2s)
      - name: default
        type: probabilistic
        probabilistic: {sampling_percentage: 10} # Keep 10% of everything else
```

### Production Recommendation
Use a combination. **Head-based at 100%** (collect everything) → **tail-based at collector** to decide what to keep. For cost-sensitive environments, use head-based at 50% + tail-based filtering.

> ⚠️ **Common Mistakes:**
> - Using only head-based sampling and missing critical error traces
> - Not configuring enough memory for the tail-sampling buffer
> - Not setting `decision_wait` long enough for async traces that complete slowly
> - Running a single collector instance for tail-based sampling (single point of failure)

---

## Q15: Alerting Strategies & Alert Fatigue

**🔺 Advanced**

### Alerting Architecture

**Layer 1 - Infrastructure Alerts (CloudWatch):**
*   **ECS:** CPU > 80%, Memory > 85%, task count drop, unhealthy target count.
*   **RDS:** CPU > 70%, FreeableMemory < 500MB, ReadLatency > 50ms, connections > 80%.
*   **SQS:** `ApproximateNumberOfMessagesVisible` > threshold (queue backlog), `ApproximateAgeOfOldestMessage` > threshold (delay).
*   **ALB:** TargetResponseTime P99 > 2s, 5xx Count > 0.

**Layer 2 - Application Alerts (Custom Metrics + EMF):**
*   **Error rate:** errors/total requests > 5% over 5 minutes.
*   **Latency:** P99 response time > 2 seconds.
*   **Business metrics:** Order failure rate, payment decline rate above baseline.
*   **Health check failures:** Any service reporting Unhealthy.

**Layer 3 - Log-Based Alerts (Metric Filters):**
*   CloudWatch Metric Filter on error log patterns.
*   Exception type spikes (NullReferenceException count > 10 in 5 minutes).
*   Specific error messages (e.g., "Circuit breaker opened").

### Three-Layer Summary
| Layer | Source | Examples |
|-------|--------|----------|
| **Infrastructure** | CloudWatch built-in | ECS CPU > 80%, RDS connections > 80% |
| **Application** | Custom metrics + EMF | Error rate > 5%, P99 > 2s |
| **Log-Based** | Metric Filters | Exception type spikes, circuit breaker opened |

### Strategies to Kill Alert Fatigue

**1. Composite Alarms:**
Instead of alerting on every individual metric, use CloudWatch Composite Alarms.
*   `"Service Degraded" = High Latency AND High Error Rate`
*   `"Database Issue" = RDS CPU High OR RDS Connection Count High`
This dramatically reduces noise. A database CPU spike alone might not need a page. But CPU spike + application error rate spike = real incident.

**2. Anomaly Detection:**
CloudWatch Anomaly Detection uses machine learning to establish **baseline behavior**. Instead of static thresholds, you alarm on **deviations** from the expected pattern. This handles daily/weekly traffic patterns automatically.

### Alert Routing & Runbooks

```
CloudWatch Alarm → SNS Topic → 
  ├─ PagerDuty/OpsGenie (P1 Critical)
  ├─ Slack (P2/P3 Warning)
  ├─ Email (Informational)
  └─ Lambda (Auto-remediation)
```

**Runbook Integration:**
Every alert should link to a runbook. AWS Systems Manager provides runbook automation.
1.  Create an **SSM Automation document** with investigation/remediation steps.
2.  Link the automation to the CloudWatch Alarm.
3.  The runbook can **auto-execute** first-response actions (restart service, scale up, failover).

### .NET-Specific Alerts
*   **ThreadPool Starvation:** Monitor `.NET ThreadPool` queue length via EventCounters. If queue grows, it indicates starvation (often blocking calls).
*   **GC Pressure:** Monitor Gen2 collection frequency. If > 1/min, investigate memory leaks.
*   **Circuit Breakers:** Log state changes (Polly) and alert when a breaker opens.

> ⚠️ **Common Mistakes:**
> - Alerting on every metric independently (alert storms)
> - Using static thresholds for metrics with daily patterns (false positives at night)
> - Not having runbooks (wasting on-call time)
> - Alerting on symptoms only, not root causes

---

## Q16: Observability for Async Message-Driven Flows

**🔺 Advanced**

### The Challenge
Async message-driven flows (SQS, SNS, EventBridge) are the hardest to observe because the request-response relationship is broken. A message published in Service A might be processed minutes later by Service B, and the original HTTP request has long since returned.

### Solutions for Tracing

**Solution 1: Trace Context in Message Attributes (SQS/SNS)**
Standard HTTP trace propagation headers don't apply. You must manually inject context.

*Publisher:*
```csharp
var activity = Activity.Current;
var sendRequest = new SendMessageRequest {
    QueueUrl = queueUrl,
    MessageBody = JsonSerializer.Serialize(orderEvent),
    MessageAttributes = new Dictionary<string, MessageAttributeValue> {
        ["traceparent"] = new MessageAttributeValue {
            DataType = "String",
            StringValue = $"00-{activity?.TraceId}-{activity?.SpanId}-01"
        }
    }
};
```

*Consumer:*
```csharp
var traceparent = message.MessageAttributes["traceparent"].StringValue;
using var activity = activitySource.StartActivity("ProcessMessage",
    ActivityKind.Consumer,
    parentContext: ParseTraceParent(traceparent));
```

**Solution 2: MassTransit (Automatic)**
MassTransit handles this automatically for RabbitMQ and SQS. It stores OpenTelemetry context in message headers and restores it on the consumer side.
```csharp
.WithTracing(t => t.AddSource("MassTransit"))
```

**Solution 3: EventBridge**
EventBridge does not support custom attributes on events (except in the envelope). You typically embed the tracing context in the **event payload** itself (e.g., inside a `metadata` or `_trace` field) and extract it on the consumer.

### Key Metrics for Async Flows

| Metric | What It Tells You |
|--------|-------------------|
| **Queue depth** (`ApproximateNumberOfMessagesVisible`) | Backlog size. Is the consumer keeping up? |
| **Message age** (`ApproximateAgeOfOldestMessage`) | Processing delay. How long is data stale? |
| **Processing time per message** | Consumer performance. |
| **Dead letter queue depth** | Poison messages or unrecoverable errors. |
| **Consumer throughput** | Messages/second. |
| **End-to-end latency** | Time from publish to consumer acknowledgment. Requires embedding timestamp in payload. |

### Logging Checklist
Every message handler should log:
*   ✅ **Message received:** Include `MessageId`, `TraceId`, `CorrelationId`, `QueueName`.
*   ✅ **Processing started:** Include business context.
*   ✅ **Processing completed:** Include duration.
*   ✅ **Processing failed:** Include full exception, message body (redacted), retry count.
Use structured logging with `BeginScope` to attach IDs to these logs.

### DLQ Monitoring
DLQ messages represent unrecoverable failures.
1.  **CloudWatch Alarm** on DLQ depth > 0.
2.  **Lambda function** that processes DLQ messages: logs them, sends alerts to Slack/PagerDuty, optionally retries.
3.  **DLQ Redrive** (SQS feature) to retry messages after the underlying issue is fixed.

> ⚠️ **Common Mistakes:**
> - Not propagating trace context through messages (broken traces)
> - Not monitoring DLQ depth
> - Not logging the redacted message body on failure (impossible to debug)
> - Not setting visibility timeout correctly (duplicate processing)

---

## Q17: Lambda Observability

**🔺 Advanced**

### Unique Challenges
Lambda has distinct observability challenges: short-lived execution, **cold starts**, limited control over the runtime environment, and different pricing models.

### 1. Logging
Lambda automatically captures stdout/sterr to CloudWatch Logs.
*   **Structured Logging:** Use `Amazon.Lambda.Logging.AspNetCore` or Serilog.
*   **Powertools for AWS Lambda (.NET):** **Highly Recommended.** `Amazon.Lambda.Powertools.Logging` automatically adds `FunctionName`, `FunctionVersion`, `ColdStart`, `RequestId` to every log. It also supports sampling (log at Debug for X% of invocations).

### 2. Tracing
*   **X-Ray Native:** Enable "Active Tracing" in Lambda configuration. The runtime creates a segment. You use the SDK to add subsegments.
*   **ADOT Lambda Layer:** Add the ADOT layer and configure OpenTelemetry. The layer runs a reduced Collector extension.
*   **Powertools Tracing:** Attribute-based tracing. `[Tracing(SegmentName = "ProcessOrder")]`.

### 3. Metrics
*   **CloudWatch EMF (Recommended):** Use `Amazon.Lambda.Powertools.Metrics`. It writes JSON to stdout, and CloudWatch extracts it as a metric asynchronously. **Zero additional latency.**
*   **PutMetricData:** Avoid. Adds an API call to every invocation, increasing duration (cost) and latency.

### 4. Cold Start Observability
Cold starts are critical to track.
*   Powertools logs `ColdStart=true/false` automatically.
*   Create a metric filter: `filter @ColdStart = true | stats count() by bin(5m)`.
*   X-Ray traces show `InitDuration` separately from execution.

### Lambda-Specific Metrics Table

| Metric | Source |
|--------|--------|
| Invocations / Errors | Built-in CloudWatch |
| Duration (P50/P95/P99) | Built-in CloudWatch |
| Cold start frequency + duration | Custom (Powertools) |
| Concurrent executions | Built-in |
| Throttle count | Built-in |
| Iterator age (stream triggers) | Built-in |
| DLQ errors (async) | Built-in |

> ⚠️ **Common Mistakes:**
> - Not enabling Active Tracing (X-Ray is disabled by default)
> - Using `PutMetricData` instead of EMF (unnecessary latency)
> - Not tracking cold starts as a separate metric
> - Logging at `Debug` level (high CloudWatch Logs volume cost)

---

## Q18: SLOs and SLIs Implementation

**🔺 Advanced**

### Definitions
*   **SLI (Service Level Indicator):** A quantitative measure of a specific aspect of service levels. Examples: Request latency, error rate, availability.
*   **SLO (Service Level Objective):** A target value or range for an SLI. Example: "99.9% of requests complete successfully", "P99 latency < 500ms".
*   **SLA (Service Level Agreement):** A business contract with consequences for missing SLOs. Typically external-facing.

### Defining SLIs for .NET Services

| SLI | Formula | Notes |
|-----|---------|-------|
| **Availability** | `(2xx + 3xx) / total × 100` | Exclude 4xx (client errors) unless they indicate a bug. |
| **Latency** | P99 response time | Measured at the Load Balancer (ALB) for full server-side view. |
| **Error Rate** | `5xx / total × 100` | Platform errors (502, 503, 504) count against the service. |
| **Throughput** | Requests / second | Relevant for message processing. |

### Implementation Steps on AWS

**Step 1: Collect Metrics**
ALB automatically publishes `RequestCount`, `HTTPCode_Target_2XX_Count`, `HTTPCode_Target_5XX_Count`, `TargetResponseTime`. For more granularity, publish custom metrics via EMF.

**Step 2: Calculate Error Budget**
*   Error Budget = 1 - SLO target.
*   If SLO = 99.9% availability, Error Budget = 0.1% = **43.2 minutes/month**.
*   **Burn Rate:** How fast are you consuming the budget?

**Step 3: CloudWatch Math Expressions**
Create a metric math expression for the SLI:
`availability = (m1 / m2) * 100` (where m1 = success, m2 = total).

**Step 4: Alerting on Burn Rate**
Alert when error budget burn rate exceeds threshold.
*   **Fast Burn:** >2% of monthly budget consumed in 1 hour.
*   **Slow Burn:** >10% of monthly budget consumed in 6 hours.
Use CloudWatch Anomaly Detection on the burn rate metric.

**Step 5: SLO Dashboard**
Create a dashboard showing: Current SLI value, Error budget remaining (% and time), Burn rate, and SLI trend over 30 days.

### .NET Implementation
Create a custom **middleware** that records request outcome (success vs 5xx) and latency. Publish via OTel metrics or EMF. Tag with endpoint path and method.
*   **Exclude synthetic traffic:** Filter out health checks and internal monitoring traffic from SLI calculations.

> ⚠️ **Common Mistakes:**
> - Setting SLOs without understanding the baseline (measure first!)
> - Including non-user-facing endpoints (health checks) in availability SLI
> - Not distinguishing between client errors (4xx) and service errors (5xx)
> - Setting SLOs too aggressively (99.99% requires massive investment vs 99.9%)

---

*End of Section 2 — Advanced Internals*
