INTERVIEW PREP - PART 2
TOPIC: OBSERVABILITY, MONITORING AND LOGGING IN .NET (AWS) DISTRIBUTED SYSTEMS
LEVEL: SENIOR .NET DEVELOPER (6 YEARS EXPERIENCE)

================================================================================
SECTION 3: ADVANCED
================================================================================


Q14. Explain tail-based sampling vs head-based sampling in distributed tracing. How do you implement each in .NET on AWS?

Answer:

Head-Based Sampling:
The sampling decision is made at the entry point of the trace (the head). If the first service decides to sample the trace, all downstream services honor that decision. If it decides not to sample, the entire trace is dropped.

Implementation: In OpenTelemetry for .NET, you configure a sampler:
.WithTracing(t => t.SetSampler(new TraceIdRatioBasedSampler(0.1))) // 10% sampling

The sampler sets a flag in the trace context header (traceparent). Downstream services read this flag and respect it.

Pros: Simple, low overhead, no additional infrastructure.
Cons: The decision is made before you know anything about the request. You might drop an error trace or a high-latency trace because you decided at the start to not sample it.

Tail-Based Sampling:
The sampling decision is made after the trace is complete (the tail). All spans are collected temporarily, and then a decision is made based on the full trace data: was there an error? Was the latency above a threshold? Was a specific business operation involved?

Implementation: Tail-based sampling requires a collector that buffers all traces temporarily. The ADOT Collector (or vanilla OTel Collector) supports tail-based sampling via the tail_sampling processor:

processors:
  tail_sampling:
    decision_wait: 10s
    policies:
      - name: errors-policy
        type: status_code
        status_code: {status_codes: [ERROR]}
      - name: slow-traces
        type: latency
        latency: {threshold_ms: 2000}
      - name: default
        type: probabilistic
        probabilistic: {sampling_percentage: 10}

This configuration keeps 100% of error traces, 100% of traces over 2 seconds, and 10% of everything else.

Pros: Never miss important traces (errors, high latency). Much better signal-to-noise ratio.
Cons: Requires buffering all traces temporarily (memory/storage), adds latency to trace availability, more complex infrastructure. The collector must see all spans for a trace, which requires routing all spans from the same trace to the same collector instance.

AWS-Specific Considerations:
- X-Ray has its own sampling rules that act as head-based sampling with reservoirs
- ADOT Collector supports tail-based sampling but requires careful scaling
- For multi-instance collector deployments, you need a load balancer that routes by trace ID (the OTel Collector has a load-balancing exporter for this)

Production Recommendation:
Use a combination. Head-based sampling at 100% (collect everything), then tail-based sampling at the collector to decide what to keep. For cost-sensitive environments, use head-based at 50% + tail-based filtering.

Common Mistakes:
- Using only head-based sampling and missing critical error traces
- Not configuring enough memory for the tail-sampling buffer
- Not setting decision_wait long enough for async traces that complete slowly
- Running a single collector instance for tail-based sampling (single point of failure)

Follow-up Questions:
- How do you scale the ADOT Collector for tail-based sampling?
- How does X-Ray reservoir-based sampling work?
- How do you handle sampling decisions in Lambda-based architectures?


Q15. How do you implement alerting strategies for .NET distributed systems on AWS? Discuss alert fatigue and runbook integration.

Answer:

Alerting Architecture:

Layer 1 - Infrastructure Alerts (CloudWatch):
- ECS: CPU > 80%, Memory > 85%, task count drop, unhealthy target count
- RDS: CPU > 70%, FreeableMemory < 500MB, ReadLatency > 50ms, connections > 80%
- SQS: ApproximateNumberOfMessagesVisible > threshold (queue backlog), ApproximateAgeOfOldestMessage > threshold (processing delay)
- ALB: TargetResponseTime P99 > 2s, HTTPCode_ELB_5XX_Count > 0

Layer 2 - Application Alerts (Custom Metrics + EMF):
- Error rate: errors/total requests > 5% over 5 minutes
- Latency: P99 response time > 2 seconds
- Business metrics: order failure rate, payment decline rate above baseline
- Health check failures: any service reporting Unhealthy

Layer 3 - Log-Based Alerts (Metric Filters):
- CloudWatch Metric Filter on error log patterns
- Exception type spikes (NullReferenceException count > 10 in 5 minutes)
- Specific error messages (e.g., "Circuit breaker opened")

Composite Alarms:
Instead of alerting on every individual metric, use CloudWatch Composite Alarms:
- "Service Degraded" = High Latency AND High Error Rate (both must be true)
- "Database Issue" = RDS CPU High OR RDS Connection Count High OR Application DB Query Latency High

This dramatically reduces alert fatigue. A database CPU spike alone might not need a page. But database CPU spike combined with application error rate spike means a real incident.

Anomaly Detection:
CloudWatch Anomaly Detection uses machine learning to establish baseline behavior. Instead of static thresholds, you alarm on deviations from the expected pattern. This handles daily/weekly traffic patterns automatically.

Alert Routing:
CloudWatch Alarm -> SNS Topic -> Multiple Subscribers:
- PagerDuty/OpsGenie for critical (P1) alerts
- Slack channel for warning (P2/P3) alerts
- Email for informational alerts
- Lambda function for auto-remediation

Runbook Integration:
Every alert should link to a runbook. AWS Systems Manager provides runbook automation:
1. Create an SSM Automation document with investigation and remediation steps
2. Link the automation to the CloudWatch Alarm via SNS + Lambda
3. The runbook can auto-execute first-response actions (restart service, scale up, failover)

.NET-Specific Alerting Patterns:

ThreadPool Starvation Alert:
Monitor the .NET ThreadPool queue length via EventCounters. If the queue grows consistently, it indicates thread starvation (often from sync-over-async patterns).

GC Pressure Alert:
Monitor Gen2 collection frequency. If Gen2 collections are happening more than once per minute, there is a memory issue. Export via OpenTelemetry runtime instrumentation.

Circuit Breaker State Changes:
If using Polly, log circuit breaker state transitions and create metric filters. Alert when a circuit breaker opens.

Common Mistakes:
- Alerting on every metric independently, causing alert storms during cascading failures
- Using static thresholds for metrics with daily patterns (leads to false positives at night)
- Not having runbooks, so on-call engineers waste time investigating known issues
- Alerting on symptoms only, not root causes
- Setting alert thresholds too aggressively during initial deployment

Performance Considerations:
- CloudWatch Alarms evaluate every period (minimum 10 seconds for high-res, 1 minute for standard)
- Composite alarms add a small delay for evaluation
- Cost: $0.10 per alarm per month for standard, $0.30 for high-resolution

Follow-up Questions:
- How do you implement auto-remediation for common failure scenarios?
- How do you prevent alert storms during a cascading failure?
- How do you measure and improve Mean Time to Recovery (MTTR)?


Q16. How do you implement observability for async message-driven flows (SQS, SNS, EventBridge) in .NET?

Answer:

Async message-driven flows are the hardest to observe because the request-response relationship is broken. A message published in Service A might be processed minutes later by Service B, and the original HTTP request has long since returned.

Tracing Async Flows:

Challenge: The publisher and consumer are separate processes, possibly running at different times. The standard HTTP-based trace context propagation does not work.

Solution 1 - Trace Context in Message Attributes:

When publishing to SQS:
var activity = Activity.Current;
var sendRequest = new SendMessageRequest
{
    QueueUrl = queueUrl,
    MessageBody = JsonSerializer.Serialize(orderEvent),
    MessageAttributes = new Dictionary<string, MessageAttributeValue>
    {
        ["traceparent"] = new MessageAttributeValue
        {
            DataType = "String",
            StringValue = $"00-{activity?.TraceId}-{activity?.SpanId}-01"
        }
    }
};

When consuming from SQS:
var traceparent = message.MessageAttributes["traceparent"].StringValue;
// Parse traceparent and create a linked or child span
using var activity = activitySource.StartActivity("ProcessMessage",
    ActivityKind.Consumer,
    parentContext: ParseTraceParent(traceparent));

Solution 2 - MassTransit Automatic Propagation:

MassTransit handles this automatically for RabbitMQ and SQS. It stores OpenTelemetry context in message headers and restores it on the consumer side. Just ensure you register MassTransit's ActivitySource:
.WithTracing(t => t.AddSource("MassTransit"))

Solution 3 - EventBridge:

EventBridge does not support custom attributes on events. You embed tracing context in the event payload:
{
    "Source": "order-service",
    "DetailType": "OrderPlaced",
    "Detail": {
        "orderId": "123",
        "_trace": { "traceparent": "00-abc123-def456-01" },
        ...
    }
}

The consumer extracts _trace from the detail and creates a linked span.

Metrics for Async Flows:

Key metrics to track:
1. Queue depth (ApproximateNumberOfMessagesVisible) - indicates backlog
2. Message age (ApproximateAgeOfOldestMessage) - indicates processing delay
3. Processing time per message (custom histogram)
4. Dead letter queue depth - indicates poison messages
5. Consumer throughput (messages/second)
6. End-to-end latency (time from publish to consumer acknowledgment)

For end-to-end latency, embed a timestamp in the message payload when publishing. On the consumer side, compute the difference and record it as a metric.

Logging for Async Flows:

Every message handler should log:
- Message received: Include MessageId, TraceId, CorrelationId, QueueName
- Processing started: Include business context
- Processing completed: Include duration
- Processing failed: Include full exception, message body (redacted), retry count

Use structured logging with BeginScope to attach MessageId and CorrelationId to all logs during processing.

Dead Letter Queue Monitoring:

DLQ messages represent unrecoverable failures. Set up:
1. CloudWatch Alarm on DLQ depth > 0
2. A Lambda function that processes DLQ messages: logs them, sends alerts, optionally retries
3. DLQ Redrive in SQS to retry messages after the underlying issue is fixed

Common Mistakes:
- Not propagating trace context through messages (broken traces)
- Not monitoring DLQ depth
- Not tracking end-to-end latency for async flows
- Not logging the message body (redacted) on failure, making debugging impossible
- Not setting visibility timeout correctly, causing duplicate processing without observability

Follow-up Questions:
- How do you trace a Saga pattern that spans multiple message exchanges?
- How do you handle observability for competing consumers?
- How do you debug a message that was published but never consumed?


Q17. How do you observe and debug .NET applications running on AWS Lambda?

Answer:

Lambda has unique observability challenges: short-lived execution, cold starts, limited control over the runtime environment, and different pricing/constraint models.

Logging in Lambda:

Lambda automatically captures Console.WriteLine and ILogger output to CloudWatch Logs. Each Lambda function gets a log group (/aws/lambda/function-name), and each invocation gets a portion of a log stream.

For structured logging in .NET Lambda:
- Use Amazon.Lambda.Logging.AspNetCore or configure Serilog
- Use Powertools for AWS Lambda (.NET): Amazon.Lambda.Powertools.Logging
  - Automatically adds FunctionName, FunctionVersion, ColdStart, RequestId to every log
  - Supports log correlation with X-Ray TraceId
  - Supports sampling (log at Debug for X% of invocations)

Tracing in Lambda:

Option 1 - X-Ray (Native):
Enable Active Tracing in Lambda configuration. The Lambda runtime automatically creates an X-Ray segment for each invocation. Use the X-Ray SDK to add subsegments:
AWSXRayRecorder.Instance.BeginSubsegment("ProcessOrder");
// do work
AWSXRayRecorder.Instance.EndSubsegment();

Option 2 - ADOT Lambda Layer:
Add the ADOT Lambda layer. Configure OpenTelemetry in your function. The layer includes the ADOT Collector which exports to X-Ray/CloudWatch.

Option 3 - Powertools for AWS Lambda Tracing:
Amazon.Lambda.Powertools.Tracing provides attributes:
[Tracing(SegmentName = "ProcessOrder")]
public async Task<APIGatewayProxyResponse> Handler(APIGatewayProxyRequest request)

Metrics in Lambda:

Option 1 - CloudWatch EMF (Recommended):
Amazon.Lambda.Powertools.Metrics uses EMF to publish custom metrics without any API calls:
Metrics.AddMetric("OrderProcessed", 1, MetricUnit.Count);
Metrics.AddDimension("OrderType", "Standard");

The metric is embedded in the log line and CloudWatch extracts it automatically. Zero additional latency.

Option 2 - Custom metric via PutMetricData:
Use AWS SDK to call PutMetricData. This adds an API call to every invocation, adding latency and cost.

Cold Start Observability:

Cold starts are a critical Lambda concern. Track them:
1. Powertools automatically logs ColdStart=true/false
2. Create a metric filter: filter @ColdStart = true | stats count() by bin(5m)
3. X-Ray traces show InitDuration for cold starts
4. Track cold start duration separately from warm execution duration

Lambda-Specific Metrics to Track:
- Invocation count and error count (built-in CloudWatch metrics)
- Duration (built-in, track P50/P95/P99)
- Cold start frequency and duration (custom)
- Concurrent executions (built-in)
- Throttle count (built-in)
- Iterator age (for stream-based triggers like Kinesis/DynamoDB Streams)
- Dead letter errors (for async invocations)

Lambda Insights:
CloudWatch Lambda Insights is an extension that collects system-level metrics: CPU, memory, network, init duration. Enable it as a Lambda layer. It provides per-function and per-invocation performance data.

Common Mistakes:
- Not enabling Active Tracing (X-Ray disabled by default for Lambda)
- Using PutMetricData instead of EMF, adding unnecessary latency
- Not tracking cold starts as a separate metric
- Not setting up DLQ/Destinations for async Lambda invocations
- Logging at Debug level and paying for high CloudWatch Logs volume

Follow-up Questions:
- How do you optimize Lambda cold starts for .NET applications?
- How do you trace a request that goes API Gateway -> Lambda -> SQS -> Lambda?
- How do you implement canary deployments with observability for Lambda?


Q18. How do you implement SLOs (Service Level Objectives) and SLIs (Service Level Indicators) for .NET microservices on AWS?

Answer:

SLI (Service Level Indicator): A quantitative measure of a specific aspect of the level of service provided. Examples: request latency, error rate, availability.

SLO (Service Level Objective): A target value or range for an SLI. Examples: 99.9% of requests complete successfully, P99 latency below 500ms.

SLA (Service Level Agreement): A business contract with consequences for missing SLOs. Typically external-facing.

Defining SLIs for .NET Services:

Availability SLI:
(successful requests / total requests) * 100
Successful = HTTP 2xx + 3xx responses. Exclude 4xx (client errors) unless they indicate a service bug.

Latency SLI:
P99 response time measured at the load balancer (ALB). This captures the full server-side latency.

Error Rate SLI:
(5xx responses / total responses) * 100
Platform errors (502, 503, 504 from ALB) count against the service.

Throughput SLI:
Requests per second processed. Relevant for message processing services.

Implementation on AWS:

Step 1 - Collect SLI Metrics:
ALB automatically publishes to CloudWatch: RequestCount, HTTPCode_Target_2XX_Count, HTTPCode_Target_5XX_Count, TargetResponseTime.

For more granular SLIs, publish custom metrics from the application using OpenTelemetry or EMF.

Step 2 - Calculate Error Budget:
Error Budget = 1 - SLO target
If SLO = 99.9% availability, error budget = 0.1% = 43.2 minutes/month

Track error budget consumption:
Monthly error budget consumed = (total_errors / total_requests) / (1 - SLO)

Step 3 - CloudWatch Math Expressions:
Create a metric math expression for the SLI:
availability = (m1 / m2) * 100
Where m1 = successful requests, m2 = total requests

Step 4 - Alerting on Error Budget:
Alert when error budget burn rate exceeds threshold:
- Fast burn: >2% of monthly budget consumed in 1 hour (multi-window alert)
- Slow burn: >10% of monthly budget consumed in 6 hours

Use CloudWatch Anomaly Detection on the burn rate metric.

Step 5 - SLO Dashboard:
Create a CloudWatch Dashboard with:
- Current SLI value (availability, latency percentiles)
- Error budget remaining (percentage and absolute time)
- Error budget burn rate (current vs historical)
- SLI trend over 30 days

.NET Implementation Details:

Middleware for SLI collection:
Create an ASP.NET Core middleware that records request outcome (success/failure) and latency. Publish via OpenTelemetry metrics or EMF. Tag with endpoint path, HTTP method, and status code category.

Exclude synthetic traffic (health checks, internal monitoring) from SLI calculations. Either filter them out in the metric definition or use a separate metric.

Common Mistakes:
- Setting SLOs without understanding the baseline (measure first, then set targets)
- Including non-user-facing endpoints in availability SLI
- Not distinguishing between client errors (4xx) and service errors (5xx) in SLI calculation
- Not tracking error budget consumption over time
- Setting SLOs too aggressively (99.99% requires significant engineering investment)

Follow-up Questions:
- How do you handle SLOs for async/event-driven services that do not have request/response?
- How do you implement multi-window burn rate alerts?
- How do you report SLO compliance to stakeholders?
