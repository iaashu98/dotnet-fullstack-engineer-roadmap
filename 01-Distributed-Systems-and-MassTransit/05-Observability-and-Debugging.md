DISTRIBUTED SYSTEMS INTERVIEW PREPARATION GUIDE FOR SENIOR .NET DEVELOPERS
SECTION 5 - OBSERVABILITY AND DEBUGGING IN DISTRIBUTED SYSTEMS
==============================================================================

TABLE OF CONTENTS
  5.1  Structured Logging
  5.2  Correlation ID Propagation
  5.3  Distributed Tracing
  5.4  OpenTelemetry in .NET
  5.5  Logging Integration with MassTransit
  5.6  Message-Level Logging Best Practices
  5.7  Detecting Stuck Messages
  5.8  Debugging Message Replay
  5.9  Monitoring Queue Depth
  5.10 Identifying Bottlenecks
  5.11 Metrics Collection
  5.12 Handling Consumer Crashes
  5.13 Health Checks
  5.14 Tracing a Request Across Services
  5.15 Debugging Saga Failures
  5.16 Handling Message Duplication
  5.17 Identifying Performance Hotspots

==============================================================================

5.1 STRUCTURED LOGGING
==============================================================================

BASIC LEVEL

Structured logging captures log data as key-value pairs rather than flat strings.

In .NET, use ILogger<T> with message templates:

    _logger.LogInformation(
        "Processing order {OrderId} for customer {CustomerId} amount {Amount}",
        orderId, customerId, amount);

This creates searchable properties in log aggregation tools (Seq, ELK, Application Insights).

MassTransit automatically adds MessageId, ConversationId, CorrelationId, SourceAddress,
DestinationAddress, MessageType, and ConsumerType to the log scope.

PRODUCTION SETUP WITH SERILOG:

    builder.Host.UseSerilog((context, config) =>
    {
        config
            .Enrich.FromLogContext()
            .Enrich.WithProperty("ServiceName", "OrderService")
            .WriteTo.Console(new CompactJsonFormatter())
            .WriteTo.Seq("http://seq-server:5341");
    });

COMMON MISTAKES:
1. Using string interpolation ($"Processing {orderId}") instead of templates.
2. Logging sensitive data (PII, passwords) without redaction.
3. Over-logging at Information level in consumers, creating massive volumes.


==============================================================================

5.2 CORRELATION ID PROPAGATION
==============================================================================

INTERMEDIATE LEVEL

MassTransit uses three key identifiers:
- ConversationId: Auto-generated on first message, propagated to all downstream messages.
- CorrelationId: Business entity ID (OrderId) set by the application.
- InitiatorId: MessageId of the message that triggered the current message.

HTTP to Messaging propagation:
    // ASP.NET Core's Activity carries trace context automatically
    // MassTransit picks up Activity.Current when publishing
    await _publishEndpoint.Publish<IOrderPlaced>(new { OrderId = orderId });

Messaging to HTTP (manual):
    _httpClient.DefaultRequestHeaders.Add("X-Correlation-Id",
        context.CorrelationId?.ToString());

Messaging to Messaging (automatic):
    // ConversationId automatically propagated within consumers
    await context.Publish<IPaymentRequested>(new { OrderId = context.Message.OrderId });

REAL-WORLD SCENARIO: Customer reports missing order. Search logs by OrderId (CorrelationId).
All entries across OrderService, PaymentService, InventoryService appear in chronological order.

COMMON MISTAKES:
1. Not propagating IDs across HTTP boundaries.
2. Generating new ConversationIds inside consumers, breaking the chain.
3. Not including correlation IDs in error logs.


==============================================================================

5.3 DISTRIBUTED TRACING
==============================================================================

INTERMEDIATE LEVEL

Distributed tracing provides a visual timeline across services. Key concepts:
- Trace: Complete request lifecycle. Identified by TraceId.
- Span: Unit of work within a trace (consume OrderPlaced, call PaymentAPI).
- Parent Span: The span that initiated the current span.

.NET uses System.Diagnostics.Activity as the tracing primitive. ASP.NET Core creates Activities
for HTTP requests. MassTransit creates Activities for message consumption and publishing.

MassTransit activities include: Send/Publish spans, Consume spans, Saga transitions.
All linked through W3C Trace Context propagation via message headers.


==============================================================================

5.4 OPENTELEMETRY IN .NET
==============================================================================

INTERMEDIATE LEVEL

    builder.Services.AddOpenTelemetry()
        .ConfigureResource(r => r.AddService("OrderService"))
        .WithTracing(tracing =>
        {
            tracing
                .AddAspNetCoreInstrumentation()
                .AddHttpClientInstrumentation()
                .AddSource("MassTransit")
                .AddOtlpExporter(opts =>
                    opts.Endpoint = new Uri("http://jaeger:4317"));
        })
        .WithMetrics(metrics =>
        {
            metrics
                .AddAspNetCoreInstrumentation()
                .AddMeter("MassTransit")
                .AddOtlpExporter();
        });

MassTransit v8+ has built-in OpenTelemetry (no separate package needed).

Traces reported: Send/Publish spans, Consume spans with duration and outcome, exceptions.
Metrics reported: masstransit.receive.total, masstransit.receive.duration,
masstransit.receive.errors, masstransit.send.total.

COMMON MISTAKES:
1. Not adding "MassTransit" ActivitySource, making MassTransit spans invisible.
2. Not configuring sampling for high-throughput (trace 100% of messages = massive data).
3. Not connecting logs to traces via TraceId.


==============================================================================

5.5 LOGGING INTEGRATION WITH MASSTRANSIT
==============================================================================

INTERMEDIATE LEVEL

Configure log levels in appsettings.json:
    {
        "Logging": {
            "LogLevel": {
                "MassTransit": "Information",
                "MassTransit.Messages": "Debug"  // NEVER in production
            }
        }
    }

MassTransit: Information shows consumer start/complete, connection events.
MassTransit: Debug shows pipeline and routing details.
MassTransit.Messages: Debug logs complete message bodies (security risk in production).


==============================================================================

5.6 MESSAGE-LEVEL LOGGING BEST PRACTICES
==============================================================================

INTERMEDIATE LEVEL

DO LOG: MessageId/CorrelationId on entry, business decisions, external API calls with
duration/status, saga state transitions, errors with full context, performance timings.

DO NOT LOG: Complete message bodies in production, routine retry attempts at Info level,
passwords/tokens/credit cards.

Consumer logging template:
    public async Task Consume(ConsumeContext<IOrderPlaced> context)
    {
        var sw = Stopwatch.StartNew();
        _logger.LogInformation("OrderPlaced received. OrderId={OrderId}, MessageId={MessageId}",
            context.Message.OrderId, context.MessageId);
        try
        {
            await _handler.Process(context.Message);
            _logger.LogInformation("OrderPlaced processed. Duration={DurationMs}ms",
                sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "OrderPlaced failed. Duration={DurationMs}ms",
                sw.ElapsedMilliseconds);
            throw;
        }
    }


==============================================================================

5.7 DETECTING STUCK MESSAGES
==============================================================================

ADVANCED LEVEL

Causes: Consumer blocked (deadlock, infinite loop), extended unacked messages, delayed
redelivery cycle, scheduler issues, unmonitored dead-letter queues.

Detection strategies:
1. Monitor unacked count via RabbitMQ Management API.
2. Monitor oldest message age in queue.
3. Custom background service checking for old "Processing" records:

    var stuckOrders = await _db.Orders
        .Where(o => o.Status == "Processing"
            && o.UpdatedAt < DateTime.UtcNow.AddMinutes(-30))
        .ToListAsync();

4. Set consumer processing timeout via MassTransit:
    e.UseTimeout(t => t.Timeout = TimeSpan.FromMinutes(5));


==============================================================================

5.8 DEBUGGING MESSAGE REPLAY
==============================================================================

ADVANCED LEVEL

Replay workflow:
1. Alert: Error queue depth > 0.
2. Inspect: Read error messages, check exception details.
3. Diagnose: Transient (resolved) or persistent bug?
4. Fix: Deploy fix first if it is a bug.
5. Replay: Move messages from error queue to original queue.
6. Monitor: Verify successful processing.

Options: RabbitMQ Shovel plugin, MassTransit Bus Tool, custom replay service.

COMMON MISTAKES:
1. Replaying without fixing root cause.
2. Replaying too many messages at once, overwhelming consumers.
3. Not preserving original message metadata during replay.


==============================================================================

5.9 MONITORING QUEUE DEPTH
==============================================================================

INTERMEDIATE LEVEL

Queue depth is the most important metric in message-driven systems.

Increasing depth = consumers cannot keep up. Stable depth = balanced. Zero = ideal.
Error queue depth > 0 = investigate immediately.

Monitoring tools: RabbitMQ Management API, RabbitMQ Prometheus Plugin, MassTransit OpenTelemetry.

Alerting thresholds:
- Warning: depth > 1000 for 5 minutes.
- Critical: depth > 10000 for 2 minutes.
- Emergency: error queue depth > 0 for 1 minute.
- Consumer down: consumer count = 0 for non-empty queue.


==============================================================================

5.10 IDENTIFYING BOTTLENECKS
==============================================================================

ADVANCED LEVEL

Common bottlenecks:
1. SLOW CONSUMERS: Growing queue depth, high processing time. Optimize operation or scale.
2. DATABASE CONTENTION: Deadlocks, timeouts. Optimize queries, add indexes.
3. RABBITMQ EXHAUSTION: Flow control activated. Add nodes, reduce message sizes.
4. NETWORK BANDWIDTH: Large messages. Use claim check pattern.
5. THREAD POOL EXHAUSTION: Caused by .Result/.Wait() sync-over-async. Use async/await.


==============================================================================

5.11 METRICS COLLECTION
==============================================================================

INTERMEDIATE LEVEL

Key metrics categories:
Consumer: throughput, duration, error rate, retry rate, active count.
RabbitMQ: queue depth, publish/deliver rate, consumer count, memory, disk.
Saga: active instances by state, completion time, compensation rate, timeout rate.
Business: orders/minute, payment success ratio, end-to-end processing time.

Custom business metrics with OpenTelemetry:
    private static readonly Meter _meter = new("MyApp.Business");
    private static readonly Counter<long> _ordersProcessed =
        _meter.CreateCounter<long>("orders.processed");


==============================================================================

5.12 HANDLING CONSUMER CRASHES
==============================================================================

INTERMEDIATE LEVEL

When consumer crashes: process terminates, RabbitMQ connection lost, unacked messages
redelivered, container restarts, MassTransit reconnects.

Concerns: Uncommitted DB transactions roll back. Committed transactions persist (potential
inconsistency on reprocessing). Messages published without outbox may be duplicated.

Graceful shutdown:
    services.Configure<MassTransitHostOptions>(options =>
    {
        options.WaitUntilStarted = true;
        options.StopTimeout = TimeSpan.FromMinutes(1);
    });


==============================================================================

5.13 HEALTH CHECKS
==============================================================================

BASIC LEVEL

MassTransit auto-registers ASP.NET Core health checks reporting bus state, endpoint state,
and RabbitMQ connection health.

    app.MapHealthChecks("/health/ready");
    app.MapHealthChecks("/health/live", new HealthCheckOptions
    {
        Predicate = _ => false  // Just confirms process is alive
    });


==============================================================================

5.14 TRACING A REQUEST ACROSS SERVICES
==============================================================================

ADVANCED LEVEL

Step-by-step debugging guide:
1. Get CorrelationId from user report (e.g., OrderId).
2. Search logs by CorrelationId across all services.
3. Extract ConversationId from first log entry, search all services.
4. Build timeline sorted by timestamp.
5. Check distributed traces in Jaeger/Zipkin.
6. Query saga state database if applicable.
7. Check error queues for related messages.
8. Check RabbitMQ management for queue state and consumers.
9. Check scheduler for pending timeout messages.


==============================================================================

5.15 DEBUGGING SAGA FAILURES
==============================================================================

ADVANCED LEVEL

Debugging checklist:
1. Query saga state: SELECT * FROM SagaStates WHERE CorrelationId = @id.
2. Compare expected vs actual state.
3. Check error queues for unprocessed saga events.
4. Verify event correlation (OrderId matches CorrelationId).
5. Check for OptimisticConcurrencyExceptions in logs.
6. Verify timeout scheduling.
7. Check OnMissingInstance configuration.
8. Verify state machine handles the current state + event combination.

Common scenario: Saga stuck in "PaymentPending" for 2 hours.
Causes: PaymentService never received command, response lost, no timeout configured,
delayed message plugin not installed. Debug: Check command in PaymentService queue/error
queue, check PaymentService logs, check scheduler.


==============================================================================

5.16 HANDLING MESSAGE DUPLICATION
==============================================================================

ADVANCED LEVEL

Causes: Consumer crash after processing but before ACK, network partition redelivery,
producer retries, error queue replay without dedup checking, saga concurrency retries.

Detection: Same MessageId in logs multiple times, duplicate business operations.

Handling: Track MessageIds with unique constraint, use transactional outbox with
DuplicateDetectionWindow, design naturally idempotent operations, use version checks.


==============================================================================

5.17 IDENTIFYING PERFORMANCE HOTSPOTS
==============================================================================

ADVANCED LEVEL

Systematic approach:
1. Review consumer processing time histograms for P99 outliers.
2. Check queue depth trends for growing queues.
3. Analyze distributed traces for slowest spans.
4. Database query analysis with EF Core logging.
5. Add timing around key operations in consumers.
6. Tune prefetch and concurrency based on throughput formula:
   Throughput = Concurrency * (1000 / ProcessingTimeMs) msgs/sec/instance.

Common hotspots: N+1 queries, sync-over-async blocking, large message deserialization,
lock contention, DNS resolution per call (use HttpClientFactory), excessive GC.


==============================================================================
END OF SECTION 5
==============================================================================
