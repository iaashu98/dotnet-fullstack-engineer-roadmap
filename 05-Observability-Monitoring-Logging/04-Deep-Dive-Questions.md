INTERVIEW PREP - PART 4
TOPIC: OBSERVABILITY, MONITORING AND LOGGING IN .NET (AWS) DISTRIBUTED SYSTEMS
LEVEL: SENIOR .NET DEVELOPER (6 YEARS EXPERIENCE)

================================================================================
SECTION 6: DEEP DIVE QUESTIONS
================================================================================


Q36. Deep Dive: Explain the complete lifecycle of a distributed trace in a .NET microservices architecture on AWS, from the first HTTP request to visualization in X-Ray.

Answer:

Step 1 - Request Arrives at ALB:
The ALB receives an HTTP request. If X-Ray tracing is enabled on the ALB, it generates an X-Ray trace ID and adds the X-Amzn-Trace-Id header to the request forwarded to the target.

Step 2 - ASP.NET Core Receives the Request:
The Kestrel server receives the request. The ASP.NET Core hosting layer creates a System.Diagnostics.Activity. If a traceparent header (W3C) or X-Amzn-Trace-Id header (X-Ray) is present, the Activity is created as a child of that context. Otherwise, a new root Activity is created with a new TraceId.

OpenTelemetry's ASP.NET Core instrumentation hooks into the diagnostic listener for Microsoft.AspNetCore. It captures the Activity created by the framework and enriches it with HTTP-specific attributes: http.method, http.route, http.status_code, url.full.

Step 3 - Application Code Executes:
The request passes through middleware, filters, and reaches the controller/handler. If the application creates custom spans via ActivitySource.StartActivity(), these become child spans of the ASP.NET Core span. Each child Activity inherits the TraceId from the parent and gets its own SpanId.

Step 4 - Downstream HTTP Call:
When the application uses HttpClient to call another service, OpenTelemetry's HttpClient instrumentation creates a new child Activity. It injects the trace context into the outgoing HTTP request headers (traceparent and tracestate for W3C, or X-Amzn-Trace-Id for X-Ray propagator).

Step 5 - Downstream Service Receives:
The downstream service's ASP.NET Core hosting extracts the trace context from the incoming headers. It creates a new Activity as a child of the propagated context. Same TraceId, new SpanId, ParentSpanId links back to the calling service's span.

Step 6 - Database Call:
OpenTelemetry's SqlClient or Entity Framework instrumentation creates a child Activity for the database query. It captures db.system, db.name, db.statement (if configured), and duration.

Step 7 - Span Completion and Export:
As each Activity completes (disposal or explicit Stop), OpenTelemetry's Processor captures it. The BatchActivityExportProcessor batches completed Activities and sends them to the configured exporter.

If using OTLP exporter: Activities are serialized to OTLP protobuf format and sent to the ADOT Collector over gRPC or HTTP.
If using X-Ray SDK directly: Segments are sent over UDP to the X-Ray daemon.

Step 8 - ADOT Collector Processing:
The ADOT Collector receives OTLP spans. It runs them through configured processors (batch, tail sampling, attribute manipulation). Then it exports to X-Ray using the awsxray exporter.

The exporter converts OpenTelemetry spans to X-Ray segments and subsegments:
- Root span (ActivityKind.Server) becomes an X-Ray Segment
- Client spans (ActivityKind.Client) become Subsegments
- Activity tags map to X-Ray annotations and metadata
- The aws.xray.resource_arn is set for AWS resource correlation

Step 9 - X-Ray Assembly:
X-Ray receives segments from multiple services. It assembles them into a complete trace using the shared TraceId. It computes the service graph by analyzing parent-child relationships across segments.

Step 10 - Visualization:
In the X-Ray console, the trace appears as a waterfall view showing the timing of each span. The service map shows the topology. Annotations allow filtering. Analytics provides aggregate analysis.

Total Latency Added by Tracing:
- Activity creation: microseconds
- Context propagation (header injection/extraction): microseconds
- Span processing and batching: asynchronous, no request-path impact
- OTLP export to collector: asynchronous (fire in background)
- Estimated total per-request overhead: less than 1ms for typical traces

Key Insight:
The entire system works because of Activity Listeners. OpenTelemetry registers an ActivityListener that the DiagnosticSource infrastructure calls when Activities are created and completed. If no listener is registered, Activities are not created at all (StartActivity returns null), making instrumented code effectively zero-cost when tracing is off.


Q37. Deep Dive: How would you build a custom .NET middleware for request/response observability that integrates all three pillars?

Answer:

The goal is a single middleware that produces correlated logs, metrics, and trace enrichments for every HTTP request.

Design:

public class ObservabilityMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ObservabilityMiddleware> _logger;
    private readonly Meter _meter;
    private readonly Counter<long> _requestCounter;
    private readonly Histogram<double> _requestDuration;
    private readonly UpDownCounter<long> _activeRequests;

    public ObservabilityMiddleware(RequestDelegate next,
        ILogger<ObservabilityMiddleware> logger,
        IMeterFactory meterFactory)
    {
        _next = next;
        _logger = logger;
        _meter = meterFactory.Create("App.Http");
        _requestCounter = _meter.CreateCounter<long>("http.server.requests");
        _requestDuration = _meter.CreateHistogram<double>("http.server.duration", "ms");
        _activeRequests = _meter.CreateUpDownCounter<long>("http.server.active_requests");
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var activity = Activity.Current;
        var path = context.Request.Path.Value;
        var method = context.Request.Method;

        // Add business context to the current trace span
        activity?.SetTag("http.route.template", GetRouteTemplate(context));
        activity?.SetTag("tenant.id", context.User?.FindFirst("tenant_id")?.Value);

        // Create log scope with correlation context
        using var scope = _logger.BeginScope(new Dictionary<string, object>
        {
            ["RequestPath"] = path,
            ["HttpMethod"] = method,
            ["CorrelationId"] = context.Request.Headers["X-Correlation-Id"]
                .FirstOrDefault() ?? activity?.TraceId.ToString(),
            ["ClientIP"] = context.Connection.RemoteIpAddress?.ToString()
        });

        _activeRequests.Add(1);
        var sw = Stopwatch.StartNew();

        try
        {
            _logger.LogInformation("HTTP {Method} {Path} started", method, path);
            await _next(context);
            sw.Stop();

            var statusCode = context.Response.StatusCode;
            var tags = new TagList
            {
                { "http.method", method },
                { "http.route", GetRouteTemplate(context) },
                { "http.status_code", statusCode.ToString() },
                { "http.status_class", (statusCode / 100) + "xx" }
            };

            _requestCounter.Add(1, tags);
            _requestDuration.Record(sw.Elapsed.TotalMilliseconds, tags);

            activity?.SetTag("http.response.status_code", statusCode);

            _logger.LogInformation(
                "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs}ms",
                method, path, statusCode, sw.Elapsed.TotalMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            activity?.RecordException(ex);

            var tags = new TagList
            {
                { "http.method", method },
                { "http.route", GetRouteTemplate(context) },
                { "http.status_code", "500" },
                { "error.type", ex.GetType().Name }
            };

            _requestCounter.Add(1, tags);
            _requestDuration.Record(sw.Elapsed.TotalMilliseconds, tags);

            _logger.LogError(ex,
                "HTTP {Method} {Path} failed with {ExceptionType} in {ElapsedMs}ms",
                method, path, ex.GetType().Name, sw.Elapsed.TotalMilliseconds);

            throw; // Re-throw to let exception handling middleware deal with it
        }
        finally
        {
            _activeRequests.Add(-1);
        }
    }
}

This middleware produces:
1. Logs: Structured start and completion log with all context
2. Metrics: Request count, duration histogram, active request gauge
3. Traces: Enriched spans with status code, route template, tenant ID, and exceptions

All three are correlated via the TraceId in the log scope, the trace span, and the metric exemplars.

Performance Considerations:
- Stopwatch is high-resolution and negligible overhead
- Structured log templates avoid string allocation
- TagList is a stack-allocated struct for up to 8 tags
- The route template extraction should be cached
- Avoid logging request/response bodies for performance and security

Common Mistakes:
- Not using GetRouteTemplate (logging the actual path like /api/users/123 creates high-cardinality metrics, use the template /api/users/{id})
- Not re-throwing the exception after logging
- Logging too much detail (request headers, body) which adds latency and cost
- Not using a log scope, so downstream logs lack correlation context


Q38. Deep Dive: How do you implement and observe circuit breakers in .NET with Polly and integrate their state changes into your observability stack?

Answer:

A circuit breaker protects a service from wasting resources calling a dependency that is known to be failing. It has three states: Closed (normal flow), Open (calls rejected immediately), Half-Open (limited calls to test recovery).

Implementation with Polly v8 (in .NET 8+):

builder.Services.AddHttpClient("PaymentGateway")
    .AddResilienceHandler("payment-pipeline", builder =>
    {
        builder.AddCircuitBreaker(new CircuitBreakerStrategyOptions<HttpResponseMessage>
        {
            FailureRatio = 0.5,
            SamplingDuration = TimeSpan.FromSeconds(30),
            MinimumThroughput = 10,
            BreakDuration = TimeSpan.FromSeconds(30),
            ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                .HandleResult(r => r.StatusCode >= HttpStatusCode.InternalServerError)
                .Handle<HttpRequestException>()
                .Handle<TimeoutRejectedException>(),
            OnOpened = args =>
            {
                logger.LogWarning("Circuit breaker OPENED for PaymentGateway. "
                    + "Failure ratio: {FailureRatio}", args.BreakDuration);
                circuitBreakerStateGauge.Record(1, new("target", "PaymentGateway"));
                return ValueTask.CompletedTask;
            },
            OnClosed = args =>
            {
                logger.LogInformation("Circuit breaker CLOSED for PaymentGateway");
                circuitBreakerStateGauge.Record(0, new("target", "PaymentGateway"));
                return ValueTask.CompletedTask;
            },
            OnHalfOpened = args =>
            {
                logger.LogInformation("Circuit breaker HALF-OPEN for PaymentGateway");
                circuitBreakerStateGauge.Record(2, new("target", "PaymentGateway"));
                return ValueTask.CompletedTask;
            }
        });
    });

Observability Integration:

1. Logging: Log every state transition with the target dependency name. Include the failure ratio that caused the break.

2. Metrics:
   - circuit_breaker.state gauge (0=closed, 1=open, 2=half-open) per dependency
   - circuit_breaker.rejected counter: Number of calls rejected while open
   - circuit_breaker.success_in_half_open counter: Successful probe calls

3. Traces: When a call is rejected by the circuit breaker, record it as a span with a specific status:
   activity?.SetTag("circuit_breaker.state", "open");
   activity?.SetStatus(ActivityStatusCode.Error, "Circuit breaker is open");

4. Alerting:
   - Alert when any circuit breaker opens (immediate Slack notification)
   - Alert when a circuit breaker stays open for more than 5 minutes (page on-call)
   - Dashboard showing circuit breaker state timeline per dependency

5. CloudWatch Dashboard Widget:
   Graph the circuit_breaker.state metric over time. Overlay with the dependency's error rate and latency. This shows correlation between dependency health and circuit breaker state.

Debugging Scenario:
When a circuit breaker opens in production:
1. Alert fires (circuit breaker opened for PaymentGateway)
2. Check the timeline: When did failures start? What was the failure ratio?
3. Check the dependency: Is PaymentGateway actually down or is it a network issue?
4. Check traces: What errors triggered the break? Timeout? 500? Connection refused?
5. Decision: Wait for auto-recovery (half-open probe) or escalate

Common Mistakes:
- Not logging circuit breaker state transitions
- Not setting MinimumThroughput, allowing a single failure to open the circuit
- Setting BreakDuration too long (reduces availability) or too short (hammers failing service)
- Not monitoring the half-open probe success rate


Q39. Deep Dive: How do you implement centralized exception tracking and error classification in .NET distributed systems on AWS?

Answer:

Exception tracking goes beyond logging errors. It involves deduplication, classification, trending, and actionable alerting.

Architecture:

Layer 1 - Exception Capture in .NET:
Global exception handling via:
- ASP.NET Core ExceptionHandler middleware
- IExceptionFilter for MVC/API controllers
- AppDomain.CurrentDomain.UnhandledException for unhandled exceptions
- TaskScheduler.UnobservedTaskException for unobserved task exceptions

For each exception, capture:
- Exception type and message
- Full stack trace
- Inner exceptions (recursively)
- Request context (URL, method, headers, user)
- Service context (ServiceName, Environment, Version)
- TraceId and CorrelationId
- Custom properties (OrderId, TenantId)

Layer 2 - Exception Classification:

Classify exceptions into categories for different handling:
- Transient: TimeoutException, HttpRequestException (retry-worthy)
- Client Error: ValidationException, ArgumentException (do not alert)
- Infrastructure: SqlException, RedisConnectionException (alert if persistent)
- Business Logic: InsufficientFundsException, InventoryUnavailableException (may or may not alert)
- Unknown: Everything else (always alert on new types)

Implement classification in a custom Serilog enricher or middleware that adds an "ErrorCategory" property to log entries.

Layer 3 - Deduplication and Trending:

CloudWatch Logs Insights query for error trending:
filter Level = "Error"
| stats count() by Properties.ExceptionType, Properties.ServiceName, bin(1h)
| sort count() desc

For advanced deduplication, group errors by:
- Exception type + top 3 stack frames (identifies unique error locations)
- Hash this to create a "fingerprint"
- Track fingerprint frequency over time
- Alert on new fingerprints (a new type of error appeared)

Layer 4 - Alerting:

Metric filter on CloudWatch Logs:
- Pattern: { $.Level = "Error" }
- Creates CloudWatch Metric: ErrorCount with ServiceName dimension

CloudWatch Alarm: ErrorCount > 10 per 5 minutes per service

For new error types, use a Lambda function triggered by CloudWatch Logs subscription:
- Maintains a DynamoDB table of known error fingerprints
- When a new fingerprint appears, sends an SNS alert

Layer 5 - Integration with Third-Party Tools (Optional):

If CloudWatch is insufficient, consider:
- Sentry: Excellent exception grouping, stack trace analysis, release tracking. Has a .NET SDK.
- Datadog Error Tracking: Integrates with APM traces.
- Rollbar: Real-time error monitoring with deduplication.

These tools provide features that are difficult to build on CloudWatch alone: automatic error grouping by root cause, release regression detection, error assignment to team members.

Common Mistakes:
- Logging exceptions at Warning level instead of Error
- Not capturing inner exceptions
- Not including sufficient context (TraceId, CorrelationId) to investigate
- Alerting on every error equally (client 400 errors should not page on-call)
- Not tracking error trends over time (a gradual increase is a regression)

Follow-up Questions:
- How do you implement exception redaction for PII compliance?
- How do you track error budget impact from exceptions?
- How do you implement automatic rollback based on error rate increase post-deployment?


Q40. Deep Dive: Explain how you would implement a complete observability pipeline for a .NET application using OpenTelemetry Collector, covering collection, processing, and multi-destination export.

Answer:

The OpenTelemetry Collector (or ADOT Collector on AWS) is the central hub of the observability pipeline. It receives telemetry from applications, processes it, and exports it to multiple backends.

Collector Architecture:

Receivers -> Processors -> Exporters (organized in Pipelines)

Receiver Configuration:

receivers:
  otlp:
    protocols:
      grpc:
        endpoint: 0.0.0.0:4317
      http:
        endpoint: 0.0.0.0:4318

This receiver accepts OTLP data from .NET applications over both gRPC and HTTP.

Processor Configuration:

processors:
  batch:
    timeout: 5s
    send_batch_size: 256
    send_batch_max_size: 512

  memory_limiter:
    check_interval: 1s
    limit_mib: 512
    spike_limit_mib: 128

  resource:
    attributes:
      - key: deployment.environment
        value: production
        action: upsert

  filter:
    traces:
      span:
        - name == "health" # Drop health check spans

  tail_sampling:
    decision_wait: 10s
    policies:
      - name: error-traces
        type: status_code
        status_code: { status_codes: [ERROR] }
      - name: slow-traces
        type: latency
        latency: { threshold_ms: 2000 }
      - name: default-sampling
        type: probabilistic
        probabilistic: { sampling_percentage: 10 }

Key processors:
- batch: Reduces export calls by batching spans/metrics
- memory_limiter: Prevents the collector from using too much memory
- resource: Adds common attributes to all telemetry
- filter: Drops unwanted telemetry (health checks, internal traffic)
- tail_sampling: Smart sampling based on trace outcome

Exporter Configuration:

exporters:
  awsxray:
    region: us-east-1
    indexed_attributes:
      - order.id
      - tenant.id

  awsemf:
    region: us-east-1
    namespace: MyApp
    log_group_name: /metrics/myapp

  otlp/grafana:
    endpoint: tempo.grafana.net:443
    headers:
      Authorization: Basic <base64-encoded-credentials>

  logging:
    loglevel: debug  # For debugging the collector itself

Pipeline Configuration:

service:
  pipelines:
    traces:
      receivers: [otlp]
      processors: [memory_limiter, filter, tail_sampling, batch, resource]
      exporters: [awsxray, otlp/grafana]

    metrics:
      receivers: [otlp]
      processors: [memory_limiter, batch, resource]
      exporters: [awsemf]

    logs:
      receivers: [otlp]
      processors: [memory_limiter, batch]
      exporters: [awsemf]

  telemetry:
    metrics:
      address: 0.0.0.0:8888  # Collector's own metrics

Deployment on ECS:

The ADOT Collector runs as a sidecar container in each ECS task. The .NET application sends OTLP to localhost:4317. The sidecar exports to X-Ray, CloudWatch, and optionally Grafana Cloud.

ECS task definition includes:
- Application container: Your .NET app
- ADOT Collector container: amazon/aws-otel-collector:latest
  - Port 4317 (gRPC), 4318 (HTTP), 8888 (collector metrics)
  - Environment variable: AOT_CONFIG_CONTENT with the collector config

Monitoring the Collector Itself:

The collector exports its own metrics on port 8888:
- otelcol_receiver_accepted_spans: Spans received
- otelcol_exporter_sent_spans: Spans exported
- otelcol_processor_dropped_spans: Spans dropped by processors
- otelcol_exporter_queue_size: Export queue depth

Monitor these metrics to ensure the collector is healthy and not dropping data.

Scaling Considerations:
- Sidecar pattern: One collector per application instance. Simple, no shared state issues.
- Gateway pattern: A central pool of collectors. Applications send to the gateway. Better for tail-based sampling (all spans for a trace must go to the same collector). Use a load balancer that routes by trace ID.

Common Mistakes:
- Not configuring memory_limiter, causing collector OOM under load
- Setting batch timeout too high, causing delayed trace visibility
- Not monitoring the collector itself (it can silently drop data)
- Running tail_sampling without considering that all spans for a trace must reach the same collector instance
- Not using the filter processor to drop noisy telemetry (health checks, readiness probes)

Follow-up Questions:
- How do you deploy the collector as a gateway with trace-ID-based routing?
- How do you handle collector failover and data loss prevention?
- How do you hot-reload collector configuration without downtime?


================================================================================
END OF DOCUMENT
================================================================================

Summary of All Parts:

Part 1 (Sections 1-2): Basic (Q1-Q6) and Intermediate (Q7-Q13)
- Observability vs monitoring fundamentals
- Three pillars (logs, metrics, traces)
- OpenTelemetry integration with .NET and AWS
- Structured logging with Serilog and ILogger
- CloudWatch components
- ILogger internals
- Distributed tracing with X-Ray
- Centralized logging architectures
- CloudWatch Logs Insights queries
- Health checks and readiness probes
- Custom CloudWatch metrics
- Cross-pillar correlation
- AWS X-Ray architecture

Part 2 (Section 3): Advanced (Q14-Q18)
- Tail-based vs head-based sampling
- Alerting strategies and alert fatigue
- Async message-driven flow observability
- Lambda observability
- SLOs and SLIs implementation

Part 3 (Sections 4-5): Scenario-Based (Q19-Q22) and Rapid Fire (Q23-Q35)
- Debugging intermittent latency spikes
- Diagnosing stuck message queues
- Designing complete observability stack from scratch
- Root-causing partial failures post-deployment
- Quick-reference answers on key concepts

Part 4 (Section 6): Deep Dive (Q36-Q40)
- Complete distributed trace lifecycle
- Custom observability middleware design
- Circuit breaker observability with Polly
- Centralized exception tracking and classification
- OpenTelemetry Collector pipeline architecture
