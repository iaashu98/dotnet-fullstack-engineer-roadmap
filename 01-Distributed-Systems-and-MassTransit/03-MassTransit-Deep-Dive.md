DISTRIBUTED SYSTEMS INTERVIEW PREPARATION GUIDE FOR SENIOR .NET DEVELOPERS
SECTION 3 - MASSTRANSIT IN .NET (DEEP DIVE)
==============================================================================

TABLE OF CONTENTS
  3.1  Producer vs Consumer
  3.2  Publish vs Send
  3.3  IRequestClient
  3.4  Consumer Pipeline
  3.5  Middleware Pipeline in MassTransit
  3.6  Filters
  3.7  Retry Policies (MassTransit-specific)
  3.8  Circuit Breaker
  3.9  Outbox Pattern
  3.10 In-Memory Outbox vs Transactional Outbox
  3.11 Consumer Definitions
  3.12 Endpoint Configuration
  3.13 Competing Consumers
  3.14 Fault Messages
  3.15 Scheduling Messages
  3.16 Delayed Redelivery
  3.17 Message Versioning
  3.18 Correlation IDs
  3.19 ASP.NET Core DI Integration
  3.20 Lifecycle of a Message
  3.21 Message Serialization
  3.22 MassTransit-RabbitMQ Interaction

==============================================================================

3.1 PRODUCER VS CONSUMER
==============================================================================

BASIC LEVEL

DETAILED EXPLANATION

In MassTransit terminology:

PRODUCER (Publisher/Sender)
The component that creates and sends messages. In ASP.NET Core, producers are typically:
- Controllers or Minimal API endpoints that publish events after handling HTTP requests.
- Background services (IHostedService) that periodically produce messages.
- Sagas that publish events as part of workflow orchestration.
- Other consumers that publish downstream events after processing.

Producers use two interfaces:
    IPublishEndpoint - for publishing events (fan-out to all interested consumers)
    ISendEndpointProvider - for sending commands (point-to-point to a specific queue)

CONSUMER
The component that receives and processes messages. Consumers implement:
    IConsumer<T> - standard consumer for a specific message type
    IJobConsumer<T> - for long-running jobs with progress tracking
    IActivity<TArgument, TLog> - for routing slip activities (distributed transactions)

A consumer is instantiated from DI for each message. Each message gets its own consumer instance (scoped lifetime).

HOW MASSTRANSIT IMPLEMENTS IT

Producer registration:
    // IPublishEndpoint and ISendEndpointProvider are automatically registered
    // when you call AddMassTransit
    services.AddMassTransit(x =>
    {
        x.UsingRabbitMq((context, cfg) => { cfg.Host("localhost"); });
    });

    // In a controller:
    public class OrdersController : ControllerBase
    {
        private readonly IPublishEndpoint _publishEndpoint;

        public OrdersController(IPublishEndpoint publishEndpoint)
        {
            _publishEndpoint = publishEndpoint;
        }

        [HttpPost]
        public async Task<IActionResult> CreateOrder(CreateOrderRequest request)
        {
            var order = await _orderService.Create(request);
            await _publishEndpoint.Publish<IOrderPlaced>(new
            {
                OrderId = order.Id,
                Timestamp = InVar.Timestamp
            });
            return Ok(order);
        }
    }

Consumer registration:
    services.AddMassTransit(x =>
    {
        x.AddConsumer<OrderPlacedConsumer>();
        x.UsingRabbitMq((context, cfg) =>
        {
            cfg.Host("localhost");
            cfg.ConfigureEndpoints(context);
        });
    });

    public class OrderPlacedConsumer : IConsumer<IOrderPlaced>
    {
        private readonly IOrderRepository _repo;
        private readonly ILogger<OrderPlacedConsumer> _logger;

        public OrderPlacedConsumer(IOrderRepository repo, ILogger<OrderPlacedConsumer> logger)
        {
            _repo = repo;
            _logger = logger;
        }

        public async Task Consume(ConsumeContext<IOrderPlaced> context)
        {
            _logger.LogInformation("Processing order {OrderId}", context.Message.OrderId);
            await _repo.ProcessOrder(context.Message.OrderId);
        }
    }

REAL-WORLD SCENARIOS

Scenario: An ASP.NET Core API acts as both producer (publishes events from HTTP endpoints) and consumer (has background consumers listening for events from other services). This is common in smaller deployments where a single service handles both web requests and message processing.

Scenario: Dedicated worker service (no HTTP endpoints) that only processes messages. Built as a .NET Worker Service using Host.CreateDefaultBuilder() with MassTransit and no ASP.NET Core web host.

COMMON MISTAKES

1. Injecting IBus instead of IPublishEndpoint or ISendEndpointProvider in controllers. IBus includes the bus control methods (Start/Stop) and should not be used for publishing in application code. Use IPublishEndpoint for publish and ISendEndpointProvider for send.
2. Making consumers stateful (storing state in instance fields between messages). Each message gets a fresh instance.
3. Using Task.Run inside consumers thinking it improves parallelism. MassTransit already handles concurrency.
4. Blocking the consumer thread with .Result or .Wait() on async calls.


==============================================================================

3.2 PUBLISH VS SEND
==============================================================================

BASIC LEVEL

DETAILED EXPLANATION

This is one of the most critical distinctions in MassTransit and a frequent interview question.

PUBLISH (Events)
- Uses IPublishEndpoint.Publish<T>()
- Fan-out semantics: message goes to ALL consumers that subscribe to type T.
- No destination specified. MassTransit uses the message type to route.
- If no consumers are subscribed, the message is silently discarded (no error).
- Semantics: "Something happened." (past tense, notification)

    await _publishEndpoint.Publish<IOrderPlaced>(new { OrderId = orderId });

SEND (Commands)
- Uses ISendEndpointProvider.GetSendEndpoint(uri).Send<T>()
- Point-to-point semantics: message goes to exactly ONE queue.
- Destination queue URI must be specified.
- If the queue does not exist, the message may be lost or cause an error.
- Semantics: "Do this thing." (imperative, instruction)

    var endpoint = await _sendEndpointProvider.GetSendEndpoint(
        new Uri("queue:process-payment"));
    await endpoint.Send<IProcessPayment>(new
    {
        OrderId = orderId,
        Amount = 99.99m
    });

INTERNAL WORKING

Publish:
1. MassTransit looks up the exchange for the message type.
2. The message is sent to that exchange (fanout by default).
3. RabbitMQ routes to all bound queues.
4. Each consumer type's queue gets a copy.

Send:
1. MassTransit resolves the endpoint URI to a specific exchange/queue.
2. The message is sent directly to that exchange.
3. Only the specified queue receives the message.

KEY DIFFERENCE IN RABBITMQ TOPOLOGY

For Publish<IOrderPlaced>:
    Message -> Exchange "Contracts:IOrderPlaced" (fanout)
       -> Queue "inventory-service-order-placed"
       -> Queue "notification-service-order-placed"
       -> Queue "analytics-service-order-placed"

For Send to "queue:process-payment":
    Message -> Exchange "process-payment" (fanout, single binding)
       -> Queue "process-payment"

HOW MASSTRANSIT IMPLEMENTS IT

Within a consumer, you can use both:

    public class OrderPlacedConsumer : IConsumer<IOrderPlaced>
    {
        public async Task Consume(ConsumeContext<IOrderPlaced> context)
        {
            // Process the order...

            // Publish an event (downstream subscribers get notified)
            await context.Publish<IOrderProcessed>(new
            {
                OrderId = context.Message.OrderId
            });

            // Send a command (specific service should execute this)
            var paymentEndpoint = await context.GetSendEndpoint(
                new Uri("queue:process-payment"));
            await paymentEndpoint.Send<IProcessPayment>(new
            {
                OrderId = context.Message.OrderId,
                Amount = 100m
            });
        }
    }

WHEN TO USE WHICH

Use Publish when:
- Multiple services might be interested in the event.
- The publisher does not care who (if anyone) handles the event.
- You are notifying that something happened (OrderPlaced, PaymentCompleted).
- You want loose coupling.

Use Send when:
- Exactly one service should handle the message.
- The message is a command (ProcessPayment, SendEmail).
- You know the specific destination.
- You want guaranteed delivery to a specific handler.

COMMON FOLLOW-UP QUESTIONS

Q: What happens if you Publish but no one is subscribed?
A: The message reaches the exchange but has no bound queues. It is silently discarded. No error, no DLQ. This is by design for events. Previously MassTransit offered a "mandatory" flag but it is not commonly used.

Q: Can you Publish a command?
A: Technically yes, but it is semantically wrong. If you publish a command, ALL subscribers receive it, and the command executes multiple times. This is a common bug.

Q: Can you Send an event?
A: Technically yes, but you lose the fan-out capability. Only one queue receives it. You must know the exact destination.

COMMON MISTAKES

1. Publishing commands, causing multiple consumers to execute the same command.
2. Sending events, limiting the event to a single consumer and losing the decoupling benefit.
3. Hard-coding queue URIs throughout the codebase instead of using configuration or EndpointConvention:

    // Better approach: register the endpoint convention centrally
    EndpointConvention.Map<IProcessPayment>(new Uri("queue:process-payment"));

    // Then Send without specifying the URI
    await context.Send<IProcessPayment>(new { OrderId = orderId });


==============================================================================

3.3 IREQUESTCLIENT
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

IRequestClient<T> provides synchronous request-response semantics over the messaging infrastructure. It sends a request message and waits for a response message, with a configurable timeout.

This is useful when:
- An API endpoint needs data from another service.
- You need confirmation before proceeding.
- The operation requires a synchronous workflow.

HOW MASSTRANSIT IMPLEMENTS IT

Registration:
    services.AddMassTransit(x =>
    {
        x.AddRequestClient<ValidateOrder>(
            timeout: TimeSpan.FromSeconds(30));
    });

Usage in a controller:
    public class OrdersController : ControllerBase
    {
        private readonly IRequestClient<ValidateOrder> _validateClient;

        [HttpPost("validate")]
        public async Task<IActionResult> Validate(Guid orderId)
        {
            try
            {
                var response = await _validateClient.GetResponse<OrderValidationResult>(
                    new ValidateOrder { OrderId = orderId });
                return Ok(response.Message);
            }
            catch (RequestTimeoutException)
            {
                return StatusCode(504, "Validation service unavailable");
            }
        }
    }

The responder (consumer that handles the request and sends a response):
    public class ValidateOrderConsumer : IConsumer<ValidateOrder>
    {
        public async Task Consume(ConsumeContext<ValidateOrder> context)
        {
            var result = await _validationService.Validate(context.Message.OrderId);

            if (result.IsValid)
                await context.RespondAsync<OrderValidationResult>(new
                {
                    OrderId = context.Message.OrderId,
                    IsValid = true
                });
            else
                await context.RespondAsync<OrderValidationFailed>(new
                {
                    OrderId = context.Message.OrderId,
                    Reason = result.FailureReason
                });
        }
    }

Multiple response types:
    var response = await _client.GetResponse<OrderValidationResult, OrderValidationFailed>(
        new ValidateOrder { OrderId = orderId });

    if (response.Is(out Response<OrderValidationResult> successResponse))
        return Ok(successResponse.Message);

    if (response.Is(out Response<OrderValidationFailed> failedResponse))
        return BadRequest(failedResponse.Message);

INTERNAL WORKING

1. Caller creates a temporary response queue (auto-delete, exclusive).
2. Request message is sent with ResponseAddress header pointing to the temp queue.
3. Responder consumer processes the request at processes it.
4. Responder uses context.RespondAsync() which sends the response to the ResponseAddress.
5. Caller receives the response on the temp queue.
6. If no response arrives within the timeout, a RequestTimeoutException is thrown.

The response queue is shared across all pending requests from the same bus instance. Each request has a unique RequestId header to correlate responses.

COMMON MISTAKES

1. Using IRequestClient for fire-and-forget operations. Use Publish or Send instead.
2. Not handling RequestTimeoutException, causing unhandled exceptions in controllers.
3. Setting timeouts too long, tying up HTTP request threads.
4. Calling IRequestClient from within a consumer. This creates coupling between consumers and can cause deadlocks if the response consumer is on the same endpoint.
5. Using IRequestClient when eventual consistency would suffice. It adds latency and coupling.

PERFORMANCE IMPLICATIONS

- Each request-response cycle requires two messages and two network round-trips.
- The temporary response queue is maintained per bus instance. Many concurrent requests share one queue.
- Timeout threads do not block ThreadPool threads (uses async timer).
- Under high load, the request-response pattern creates back-pressure on the caller.


==============================================================================

3.4 CONSUMER PIPELINE
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

Every message processed by MassTransit flows through a pipeline of middleware filters before reaching the consumer. Understanding this pipeline is essential for debugging and customization.

The pipeline order (outermost to innermost):
1. Receive Transport Filter (RabbitMQ-specific connection/channel management)
2. Deserialization Filter (converts the wire format to a CLR object)
3. Dead-letter Filter (handles messages with no matching consumer)
4. Rescue Filter (catches unhandled exceptions at the pipeline level)
5. Delayed Redelivery Filter (if configured)
6. Retry Filter (if configured)
7. In-Memory Outbox Filter (if configured)
8. Concurrency Filter (enforces ConcurrentMessageLimit)
9. Transaction/Scope Filter (creates DI scope)
10. Consumer Factory (resolves consumer from DI)
11. Consumer Method (your Consume() method)

Each filter can:
- Inspect or modify the context.
- Short-circuit the pipeline (skip downstream filters).
- Handle exceptions from downstream filters.
- Execute logic before and after downstream processing.

INTERNAL WORKING

MassTransit uses IPipe<T> and IFilter<T> patterns:

    public interface IFilter<T> where T : class, PipeContext
    {
        Task Send(T context, IPipe<T> next);
        void Probe(ProbeContext context);
    }

Each filter receives the context and the next pipe segment. It can:
    await next.Send(context); // Continue pipeline
    // or return without calling next to short-circuit

The Probe method is used for diagnostics. MassTransit's diagnostic endpoint uses probing to display the pipeline configuration.

HOW MASSTRANSIT IMPLEMENTS IT

The pipeline is built during bus configuration:

    cfg.ReceiveEndpoint("my-queue", e =>
    {
        // Outer to inner order
        e.UseDelayedRedelivery(r => r.Intervals(5m, 15m, 60m));
        e.UseMessageRetry(r => r.Immediate(3));
        e.UseInMemoryOutbox();
        e.ConfigureConsumer<MyConsumer>(context);
    });

    // The resulting pipeline:
    // Transport -> Deserialize -> Rescue -> DelayedRedelivery
    //   -> Retry -> InMemoryOutbox -> Scope -> Consumer

REAL-WORLD SCENARIOS

Scenario: You need to log every message entering and leaving the consumer with timing. Add a custom filter at the appropriate position in the pipeline:

    public class TimingFilter<T> : IFilter<ConsumeContext<T>> where T : class
    {
        public async Task Send(ConsumeContext<T> context, IPipe<ConsumeContext<T>> next)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                await next.Send(context);
            }
            finally
            {
                sw.Stop();
                LogProcessingTime(typeof(T).Name, sw.ElapsedMilliseconds);
            }
        }

        public void Probe(ProbeContext context) => context.CreateFilterScope("timing");
    }

COMMON FOLLOW-UP QUESTIONS

Q: In what order should retry and redelivery be configured?
A: Delayed redelivery first (outer), then retry (inner). This means retry is tried first. If all retries fail, redelivery kicks in. If you reverse them, each redelivery attempt would not have retry, which defeats the purpose.

Q: Where does the Outbox sit in the pipeline?
A: Inside retry but outside the consumer. This ensures that messages published during consumption are held until the consumer completes, and if the consumer fails and retries, the previously held messages are discarded.


==============================================================================

3.5 MIDDLEWARE PIPELINE IN MASSTRANSIT
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

MassTransit's middleware is built on the concept of "pipes" and "filters," similar to ASP.NET Core's middleware pipeline but specific to message consumption.

There are several levels where middleware can be applied:

BUS-LEVEL MIDDLEWARE
Applied to all messages across all endpoints:
    cfg.UseFilter(new GlobalLoggingFilter());

ENDPOINT-LEVEL MIDDLEWARE
Applied to all messages on a specific receive endpoint:
    cfg.ReceiveEndpoint("my-queue", e =>
    {
        e.UseFilter(new EndpointSpecificFilter());
    });

CONSUMER-LEVEL MIDDLEWARE
Applied only when a specific consumer processes a message:
    e.ConfigureConsumer<MyConsumer>(context, c =>
    {
        c.UseFilter(new ConsumerSpecificFilter());
    });

MESSAGE-LEVEL MIDDLEWARE
Applied to a specific message type:
    cfg.UseFilter(new MessageSpecificFilter<IOrderPlaced>());

BUILT-IN MIDDLEWARE

MassTransit provides extensive built-in middleware:
- UseMessageRetry: Retry failed messages.
- UseDelayedRedelivery: Redeliver messages with delay.
- UseInMemoryOutbox: Buffer outgoing messages.
- UseEntityFrameworkOutbox: Transactional outbox with EF Core.
- UseCircuitBreaker: Prevent flooding a failing dependency.
- UseRateLimit: Throttle message processing.
- UseTimeout: Cancel consumer if it exceeds a duration.
- UseConcurrencyLimit: Limit parallel processing.
- UseScheduledRedelivery: Redeliver using a scheduler.
- UseKillSwitch: Stop all consumers when error rate exceeds threshold.

REAL-WORLD SCENARIOS

Scenario: Multi-tenant application where each message must set the tenant context before processing:

    public class TenantContextFilter<T> : IFilter<ConsumeContext<T>> where T : class
    {
        private readonly ITenantContextAccessor _tenantAccessor;

        public TenantContextFilter(ITenantContextAccessor tenantAccessor)
        {
            _tenantAccessor = tenantAccessor;
        }

        public async Task Send(ConsumeContext<T> context, IPipe<ConsumeContext<T>> next)
        {
            var tenantId = context.Headers.Get<string>("X-Tenant-Id");
            if (string.IsNullOrEmpty(tenantId))
                throw new InvalidOperationException("Tenant ID missing from message");

            _tenantAccessor.SetCurrentTenant(tenantId);
            await next.Send(context);
        }

        public void Probe(ProbeContext context) => context.CreateFilterScope("tenant");
    }


==============================================================================

3.6 FILTERS
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

Filters are the building blocks of MassTransit's pipeline. They intercept message processing at various points.

SCOPED FILTERS

Scoped filters are resolved from the DI container per message, meaning they can use scoped services:

    services.AddScoped<LoggingFilter<IOrderPlaced>>();

    // Registration
    cfg.UseConsumeFilter(typeof(LoggingFilter<>), context);

This registers the filter for ALL message types using the open generic pattern.

OBSERVER PATTERN

An alternative to filters for cross-cutting concerns. Observers do not participate in the pipeline (cannot short-circuit) but can observe events:

    public class ConsumeObserver : IConsumeObserver
    {
        public Task PreConsume<T>(ConsumeContext<T> context) where T : class
        {
            // Before consumer executes
            return Task.CompletedTask;
        }

        public Task PostConsume<T>(ConsumeContext<T> context) where T : class
        {
            // After consumer succeeds
            return Task.CompletedTask;
        }

        public Task ConsumeFault<T>(ConsumeContext<T> context, Exception exception) where T : class
        {
            // After consumer throws
            return Task.CompletedTask;
        }
    }

    cfg.ConnectConsumeObserver(new ConsumeObserver());

COMMON MISTAKES

1. Throwing exceptions in filter Probe methods (used for diagnostics, should never throw).
2. Not calling next.Send(context) in a filter, silently swallowing messages.
3. Creating filters that depend on scoped services but registering them as singletons.
4. Heavy logic in bus-level filters that impacts ALL messages, even those that do not need the logic.


==============================================================================

3.7 RETRY POLICIES (MASSTRANSIT-SPECIFIC)
==============================================================================

INTERMEDIATE LEVEL

(Covered extensively in Section 1.8. Here we focus on MassTransit-specific configuration details.)

DETAILED EXPLANATION

MassTransit retry operates WITHIN the consumer pipeline. The message is NOT returned to RabbitMQ during retries. The consumer thread (from the ThreadPool) is occupied during the retry delay.

ADVANCED RETRY CONFIGURATION

Exception filtering:
    e.UseMessageRetry(r =>
    {
        r.Exponential(5, TimeSpan.FromMilliseconds(100),
            TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(200));

        // Only retry these specific exceptions
        r.Handle<DbUpdateException>();
        r.Handle<HttpRequestException>();
        r.Handle<TimeoutException>();

        // Never retry these
        r.Ignore<ArgumentException>();
        r.Ignore<ValidationException>();
        r.Ignore<UnauthorizedAccessException>();
    });

Retry with context inspection:
    e.UseMessageRetry(r =>
    {
        r.Interval(3, TimeSpan.FromSeconds(1));
        r.OnRetry((context, retryCount, exception) =>
        {
            // Called before each retry attempt
            _logger.LogWarning(exception,
                "Retry {RetryCount} for {MessageType}",
                retryCount, context.Message.GetType().Name);
        });
    });

IMPORTANT NUANCE: Retry vs Redelivery Scope

Retry: Same consume context. DI scope is the same. In-memory state is preserved. Message stays in process.

Redelivery: New consume context. New DI scope. In-memory state is lost. Message goes back to broker.

This matters for:
- Database transactions: retry shares the transaction; redelivery gets a new one.
- InMemoryOutbox: retry preserves held messages; redelivery discards them and starts fresh.
- Scoped services: retry uses the same service instances; redelivery creates new ones.


==============================================================================

3.8 CIRCUIT BREAKER
==============================================================================

ADVANCED LEVEL

DETAILED EXPLANATION

A circuit breaker prevents a system from repeatedly trying an operation that is likely to fail. In MassTransit, the circuit breaker monitors consumer success/failure rates and stops processing messages when the failure rate exceeds a threshold.

States:
- CLOSED (normal): Messages flow through. Failures are counted.
- OPEN (tripped): Messages are NOT processed. They accumulate in the queue. After a timeout period, the breaker moves to Half-Open.
- HALF-OPEN (testing): A limited number of messages are processed. If they succeed, the breaker closes. If they fail, it reopens.

HOW MASSTRANSIT IMPLEMENTS IT

    cfg.ReceiveEndpoint("order-processing", e =>
    {
        e.UseCircuitBreaker(cb =>
        {
            cb.TrackingPeriod = TimeSpan.FromMinutes(1);
            cb.TripThreshold = 15;     // Trip after 15% failure rate
            cb.ActiveThreshold = 10;   // Minimum messages before evaluating
            cb.ResetInterval = TimeSpan.FromMinutes(5); // Stay open for 5 minutes
        });
    });

Parameters explained:
- TrackingPeriod: The time window over which success/failure rates are calculated.
- TripThreshold: Failure percentage that triggers the breaker to open (0-100).
- ActiveThreshold: Minimum number of messages that must be processed before the failure rate is evaluated. Prevents tripping on a single failure.
- ResetInterval: How long the breaker stays open before transitioning to half-open.

KILL SWITCH

MassTransit also offers a KillSwitch, which is a more aggressive circuit breaker that stops the entire endpoint:

    cfg.ReceiveEndpoint("critical-processing", e =>
    {
        e.UseKillSwitch(k =>
        {
            k.SetActivationThreshold(5);     // At least 5 messages before evaluating
            k.SetTripThreshold(0.1);         // 10% failure rate
            k.SetRestartTimeout(TimeSpan.FromMinutes(1)); // Restart after 1 minute
            k.SetTrackingPeriod(TimeSpan.FromMinutes(5));
        });
    });

The KillSwitch actually stops the receive endpoint, returning prefetched messages to the queue. The circuit breaker holds messages in memory.

REAL-WORLD SCENARIOS

Scenario: Consumer calls a payment gateway. The gateway goes down. Without a circuit breaker, every message in the queue is processed, fails, retried, and eventually errors. With a circuit breaker, after 10 messages fail (15% threshold with 10 active threshold), the breaker opens. Messages queue up in RabbitMQ (not lost). After 5 minutes, the breaker tests a few messages. If the gateway is back, processing resumes.

COMMON MISTAKES

1. Setting TripThreshold too low, causing the breaker to trip on normal error rates.
2. Setting ResetInterval too short, not giving the dependency enough time to recover.
3. Not distinguishing between circuit breaker (MassTransit) and Polly circuit breaker. MassTransit's operates at the endpoint level; Polly's operates at the individual call level within the consumer. Use both together for defense in depth.
4. Not monitoring circuit breaker state. When a breaker is open, queue depth grows. You need alerts.


==============================================================================

3.9 OUTBOX PATTERN
==============================================================================

ADVANCED LEVEL

DETAILED EXPLANATION

The Outbox pattern solves the dual-write problem: ensuring that database changes and message publishing are atomic. Without the outbox, you can have:

Scenario 1 (Database first):
    1. Write to database  -> SUCCESS
    2. Publish message     -> FAILURE (app crashes)
    Result: Database updated but event never published. Downstream services out of sync.

Scenario 2 (Publish first):
    1. Publish message     -> SUCCESS
    2. Write to database   -> FAILURE (constraint violation)
    Result: Event published but database not updated. Downstream services act on stale data.

The Outbox solves this by writing the outgoing messages to the same database in the same transaction as the business data. A separate process then reads the outbox table and publishes the messages.

HOW MASSTRANSIT IMPLEMENTS IT

MassTransit offers two outbox implementations:

TRANSACTIONAL OUTBOX (Entity Framework):
    services.AddMassTransit(x =>
    {
        x.AddEntityFrameworkOutbox<AppDbContext>(o =>
        {
            o.UsePostgres();            // or UseSqlServer()
            o.UseBusOutbox();           // Enable the bus outbox delivery service
            o.QueryDelay = TimeSpan.FromSeconds(1);  // Polling interval
            o.QueryMessageLimit = 100;  // Messages per batch
            o.QueryTimeout = TimeSpan.FromSeconds(30);
            o.DuplicateDetectionWindow = TimeSpan.FromMinutes(30);
        });

        x.AddConsumer<OrderPlacedConsumer>();
    });

How it works:
1. Consumer starts processing a message.
2. Within the consumer, business logic writes to the database.
3. Any messages published (context.Publish) within the consumer are intercepted.
4. Instead of being sent to RabbitMQ immediately, they are written to the OutboxMessage table.
5. The database transaction commits both business data and outbox messages atomically.
6. A background BusOutboxDeliveryService polls the OutboxMessage table.
7. It reads uncommitted outbox messages and publishes them to RabbitMQ.
8. After successful publishing, it marks the outbox messages as delivered.

Database tables created by MassTransit:
- OutboxMessage: Stores serialized messages waiting to be published.
- OutboxState: Tracks the state of outbox delivery per consumer endpoint.
- InboxState: Tracks processed incoming messages for deduplication.

IN-MEMORY OUTBOX:
    e.UseInMemoryOutbox(context);

Explained in section 3.10.

REAL-WORLD SCENARIOS

Scenario: OrderService creates an order in its database and publishes OrderPlaced. With the Transactional Outbox, the order row and the OrderPlaced message row are committed in the same database transaction. If the transaction fails, neither is persisted. The delivery service picks up the outbox entry and publishes to RabbitMQ.

Scenario: Consumer processes PaymentCompleted, updates the order status to "Paid," and publishes OrderPaid. Without the outbox, a crash between the database commit and the publish means OrderPaid is never sent. With the outbox, OrderPaid is atomically committed with the status update.

COMMON MISTAKES

1. Not running database migrations to create the OutboxMessage and related tables.
2. Not enabling UseBusOutbox(), which activates the background delivery service.
3. Setting QueryDelay too high, causing delayed message delivery.
4. Not configuring DuplicateDetectionWindow, allowing potential duplicates during recovery.
5. Using the transactional outbox without Entity Framework. MassTransit's outbox requires EF Core.


==============================================================================

3.10 IN-MEMORY OUTBOX VS TRANSACTIONAL OUTBOX
==============================================================================

ADVANCED LEVEL

DETAILED COMPARISON

IN-MEMORY OUTBOX (UseInMemoryOutbox):
- Messages published during consumption are held in memory.
- They are only sent to the broker AFTER the consumer completes successfully.
- If the consumer fails, held messages are discarded.
- Does NOT survive process crashes. If the process crashes after consumer completes but before messages are sent, they are lost.
- No database dependency.
- Lower latency (no database writes for outbox entries).

TRANSACTIONAL OUTBOX (AddEntityFrameworkOutbox):
- Messages are stored in the database in the same transaction as business data.
- A background service delivers them to the broker.
- Survives process crashes. Messages are in the database and will be delivered when the service restarts.
- Requires Entity Framework Core and database tables.
- Higher latency (database writes and polling interval).
- Provides deduplication via InboxState.

WHEN TO USE WHICH

Use In-Memory Outbox when:
- You want to prevent downstream events from being published if the consumer fails.
- You do not have strict atomicity requirements between database writes and message publishing.
- You want simplicity and low overhead.
- Your consumer does not persist data (e.g., sends an email, calls an API).

Use Transactional Outbox when:
- You need atomicity between database changes and message publishing.
- You cannot afford to lose messages on process crashes.
- You are implementing event sourcing or CQRS patterns.
- You need deduplication of incoming messages (InboxState).

COMMON MISTAKES

1. Thinking the In-Memory Outbox provides atomicity with the database. It does not; it only buffers outgoing messages.
2. Using neither outbox. By default, messages published in a consumer are sent immediately, before the consumer finishes. If the consumer then fails and retries, the downstream messages have already been sent.
3. Not understanding the timing: Without any outbox, messages are sent DURING consumer processing. With In-Memory Outbox, they are sent AFTER. With Transactional Outbox, they are sent by a BACKGROUND SERVICE after the transaction commits.


==============================================================================

3.11 CONSUMER DEFINITIONS
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

Consumer Definitions provide a way to encapsulate consumer configuration in a reusable class instead of configuring inline in Program.cs.

    public class OrderPlacedConsumerDefinition : ConsumerDefinition<OrderPlacedConsumer>
    {
        public OrderPlacedConsumerDefinition()
        {
            EndpointName = "order-placed-processing";
            ConcurrentMessageLimit = 8;
        }

        protected override void ConfigureConsumer(
            IReceiveEndpointConfigurator endpointConfigurator,
            IConsumerConfigurator<OrderPlacedConsumer> consumerConfigurator,
            IRegistrationContext context)
        {
            endpointConfigurator.UseDelayedRedelivery(r =>
                r.Intervals(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15)));

            endpointConfigurator.UseMessageRetry(r =>
            {
                r.Immediate(3);
                r.Handle<TransientException>();
            });

            endpointConfigurator.UseInMemoryOutbox(context);
        }
    }

Registration:
    services.AddMassTransit(x =>
    {
        // Auto-discovers and applies the definition
        x.AddConsumer<OrderPlacedConsumer, OrderPlacedConsumerDefinition>();

        // Or scan assembly for all consumers and definitions
        x.AddConsumers(typeof(Program).Assembly);
    });

Benefits:
- Configuration lives with the consumer (cohesion).
- Easy to test and reuse.
- Cleaner Program.cs.


==============================================================================

3.12 ENDPOINT CONFIGURATION
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

Endpoints define where consumers listen for messages. MassTransit provides several configuration approaches:

AUTO ENDPOINT CONFIGURATION (recommended for most cases):
    cfg.ConfigureEndpoints(context);
    // Creates one endpoint per consumer with conventional naming

CUSTOM ENDPOINT:
    cfg.ReceiveEndpoint("custom-queue-name", e =>
    {
        e.ConcurrentMessageLimit = 16;
        e.PrefetchCount = 32;
        e.UseMessageRetry(r => r.Immediate(3));
        e.ConfigureConsumer<MyConsumer>(context);
    });

ENDPOINT NAME FORMATTER:
    cfg.ConfigureEndpoints(context, new KebabCaseEndpointNameFormatter("app", false));
    // Consumer "OrderPlacedConsumer" -> queue "app-order-placed"

TEMPORARY ENDPOINT (for request-response replies):
    cfg.ReceiveEndpoint(e =>
    {
        // Auto-generated unique name, non-durable, auto-delete
        e.ConfigureConsumer<TemporaryConsumer>(context);
    });

MULTI-CONSUMER ENDPOINT:
    cfg.ReceiveEndpoint("shared-queue", e =>
    {
        e.ConfigureConsumer<ConsumerA>(context);
        e.ConfigureConsumer<ConsumerB>(context);
        // Both consumers share the same queue
        // Each message is routed to the appropriate consumer by type
    });

REAL-WORLD SCENARIOS

Scenario: Different processing priorities. Create separate endpoints with different concurrency limits:
    cfg.ReceiveEndpoint("high-priority-orders", e =>
    {
        e.ConcurrentMessageLimit = 32;
        e.ConfigureConsumer<HighPriorityOrderConsumer>(context);
    });
    cfg.ReceiveEndpoint("low-priority-orders", e =>
    {
        e.ConcurrentMessageLimit = 4;
        e.ConfigureConsumer<LowPriorityOrderConsumer>(context);
    });

COMMON MISTAKES

1. Multiple consumer types on the same endpoint with incompatible configurations (one needs retry, another does not).
2. Endpoint naming conflicts between services. Use a prefix or namespace in the name.
3. Not using ConfigureEndpoints() automatic naming, leading to inconsistent queue names.


==============================================================================

3.13 COMPETING CONSUMERS
==============================================================================

BASIC LEVEL

DETAILED EXPLANATION

Competing consumers is the pattern where multiple consumer instances share the same queue. RabbitMQ distributes messages across them, and each message is processed by exactly one consumer instance.

HOW MASSTRANSIT IMPLEMENTS IT

Automatic. Every instance of a service that configures the same receive endpoint automatically becomes a competing consumer. No special configuration needed.

    // Service Instance 1: connects to queue "order-processing"
    // Service Instance 2: connects to queue "order-processing"
    // Service Instance 3: connects to queue "order-processing"
    // RabbitMQ distributes messages among all three

Distribution is based on:
- Round-robin across consumers that have available prefetch slots.
- Consumers that have filled their prefetch buffer do not receive more messages.
- If one consumer is slow, it fills its prefetch and RabbitMQ sends more to faster consumers.

COMMON MISTAKES

1. Assuming message ordering with competing consumers. Messages are processed out of order.
2. Using in-memory state that is not shared across instances (caches, static variables).
3. Not considering idempotency when scaling up. More consumers = more potential for duplicate processing during failures.


==============================================================================

3.14 FAULT MESSAGES
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

When a consumer fails (throws an unhandled exception after all retries), MassTransit publishes a Fault<T> message. This is a structured notification that a specific message failed processing.

Fault<T> contains:
- The original message
- Exception details (type, message, stack trace)
- Host information (machine name, process name)
- Timestamp
- FaultedMessageId

HOW MASSTRANSIT IMPLEMENTS IT

Consuming faults:
    public class OrderPlacedFaultConsumer : IConsumer<Fault<IOrderPlaced>>
    {
        public async Task Consume(ConsumeContext<Fault<IOrderPlaced>> context)
        {
            var orderId = context.Message.Message.OrderId;
            var exception = context.Message.Exceptions.First();

            _logger.LogError("Order {OrderId} processing failed: {ExceptionType}: {Message}",
                orderId, exception.ExceptionType, exception.Message);

            // Compensating action
            await _orderService.MarkAsFailed(orderId, exception.Message);

            // Alert operations
            await _alertService.SendAlert($"Order processing failure: {orderId}");
        }
    }

Faults are published (not sent), meaning any interested consumer can subscribe. This enables:
- Centralized error handling service.
- Compensating actions in the originating service.
- Error analytics and monitoring.

Fault<T> is also sent directly to the ResponseAddress if the original message was a request-response. This allows the caller to receive a structured error instead of just a timeout.

REAL-WORLD SCENARIOS

Scenario: OrderService publishes OrderPlaced. PaymentService fails processing. PaymentService publishes Fault<IOrderPlaced>. OrderService has a Fault<IOrderPlaced> consumer that marks the order as "Payment Failed" and notifies the customer.

Scenario: Saga receives Fault<T> and transitions to a compensating state. The saga handles the fault event and triggers rollback logic.

COMMON MISTAKES

1. Not consuming faults, missing the opportunity for automated recovery.
2. Fault consumers themselves throwing exceptions, creating infinite fault chains. Always wrap fault consumer logic in try-catch.
3. Publishing faults manually. MassTransit handles this automatically. Do not publish your own Fault<T>.


==============================================================================

3.15 SCHEDULING MESSAGES
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

Message scheduling allows you to send a message at a future time. Use cases:
- Timeout handling in sagas ("If payment not received in 30 minutes, cancel order").
- Delayed notifications ("Send follow-up email in 24 hours").
- Periodic tasks ("Check order status every hour").

HOW MASSTRANSIT IMPLEMENTS IT

Option 1: RabbitMQ Delayed Message Exchange Plugin (recommended for RabbitMQ):
    services.AddMassTransit(x =>
    {
        x.UsingRabbitMq((context, cfg) =>
        {
            cfg.UseDelayedMessageScheduler();
            cfg.Host("localhost");
        });
    });

    // Scheduling a message
    await context.SchedulePublish(
        TimeSpan.FromMinutes(30),
        new OrderPaymentTimeout { OrderId = orderId });

    // Or at a specific time
    await context.SchedulePublish(
        DateTime.UtcNow.AddHours(24),
        new SendFollowUpEmail { CustomerId = customerId });

Option 2: Quartz.NET Scheduler (for complex scheduling):
    services.AddMassTransit(x =>
    {
        x.AddQuartzConsumers();
        x.UsingRabbitMq((context, cfg) =>
        {
            cfg.UsePublishMessageScheduler();
        });
    });

Option 3: Hangfire Scheduler:
    x.UseHangfireScheduler();

CANCELLING SCHEDULED MESSAGES

    // Store the token when scheduling
    var scheduledMessage = await context.SchedulePublish(
        TimeSpan.FromMinutes(30),
        new OrderPaymentTimeout { OrderId = orderId });

    // Cancel if payment received before timeout
    await context.CancelScheduledPublish<OrderPaymentTimeout>(
        scheduledMessage.TokenId);

In a saga:
    Schedule(() => PaymentTimeout, x => x.PaymentTimeoutTokenId,
        s =>
        {
            s.Delay = TimeSpan.FromMinutes(30);
            s.Received = e => e.CorrelateById(ctx => ctx.Message.OrderId);
        });

COMMON MISTAKES

1. Not installing the RabbitMQ delayed message exchange plugin when using UseDelayedMessageScheduler.
2. Scheduling a message but not having a consumer for it.
3. Not cancelling scheduled messages when they are no longer needed, causing stale timeouts.
4. Using Thread.Sleep or Task.Delay inside consumers instead of message scheduling.


==============================================================================

3.16 DELAYED REDELIVERY
==============================================================================

INTERMEDIATE LEVEL

(Detailed in Section 1.9. Here we add MassTransit-specific implementation details.)

DETAILED EXPLANATION

Delayed Redelivery returns a failed message to the broker for redelivery at a future time. Unlike in-process retry, it frees the consumer thread and creates a new consume context on redelivery.

HOW MASSTRANSIT IMPLEMENTS IT

    e.UseDelayedRedelivery(r => r.Intervals(
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15),
        TimeSpan.FromHours(1)));

    // Combined with retry for comprehensive failure handling
    e.UseMessageRetry(r => r.Immediate(3));

Execution flow:
    Message arrives -> Consumer throws
    -> Retry 1 (immediate) -> throws
    -> Retry 2 (immediate) -> throws
    -> Retry 3 (immediate) -> throws
    -> All retries exhausted
    -> Redeliver after 1 minute
    -> Message arrives as "new" delivery
    -> Consumer throws -> Retry x3 -> All fail
    -> Redeliver after 5 minutes
    -> ... and so on until all redelivery intervals are exhausted
    -> Move to _error queue

IMPORTANT: You MUST configure UseDelayedRedelivery BEFORE UseMessageRetry in the pipeline. The order of configuration determines the pipeline nesting.


==============================================================================

3.17 MESSAGE VERSIONING
==============================================================================

ADVANCED LEVEL

DETAILED EXPLANATION

In a distributed system, services are deployed independently. When you change a message contract, you must handle both old and new versions simultaneously.

STRATEGIES

Strategy 1: Additive-Only Changes (preferred):
Only add new optional properties. Never remove or rename properties. Old consumers ignore new properties. New consumers use default values for missing properties.

    // Version 1
    public interface IOrderPlaced
    {
        Guid OrderId { get; }
        decimal Amount { get; }
    }

    // Version 2 (backward compatible)
    public interface IOrderPlaced
    {
        Guid OrderId { get; }
        decimal Amount { get; }
        string Currency { get; }        // New, nullable/optional
        string CustomerTier { get; }    // New, nullable/optional
    }

Old consumers deserialize V2 messages fine (extra properties are ignored).
New consumers handle V1 messages fine (new properties are null/default).

Strategy 2: Multiple Interface Versions:
    public interface IOrderPlacedV1
    {
        Guid OrderId { get; }
        decimal Amount { get; }
    }

    public interface IOrderPlacedV2 : IOrderPlacedV1
    {
        string Currency { get; }
    }

    // Consumer handles both versions
    public class OrderConsumer :
        IConsumer<IOrderPlacedV1>,
        IConsumer<IOrderPlacedV2>
    {
        public Task Consume(ConsumeContext<IOrderPlacedV1> context) { ... }
        public Task Consume(ConsumeContext<IOrderPlacedV2> context) { ... }
    }

Strategy 3: Message Type URN:
MassTransit uses the message type URN for deserialization, not the CLR type. This allows different services to use different CLR types for the same logical message as long as the URN matches.

HOW MASSTRANSIT IMPLEMENTS IT

MassTransit supports message versioning through:
1. Interface-based contracts (additive properties are naturally handled).
2. System.Text.Json or Newtonsoft.Json deserialization that ignores unknown properties.
3. Type hierarchy exchanges that route base-type subscriptions to derived-type publications.
4. Message type URN stored in message headers for type resolution.

COMMON MISTAKES

1. Removing properties from message contracts, breaking existing consumers.
2. Renaming properties without maintaining backward compatibility.
3. Changing property types (int to string) without a new message version.
4. Not sharing contracts via NuGet packages, leading to drift between producer and consumer definitions.
5. Using concrete classes instead of interfaces for contracts, reducing flexibility.


==============================================================================

3.18 CORRELATION IDS
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

MassTransit uses several identifiers to trace and correlate messages across a distributed system:

MessageId: Unique identifier for each message. Auto-generated by MassTransit.

ConversationId: Shared across all messages in a conversation chain. Set on the first message and propagated to all downstream messages. Used for tracing the full lifecycle of a business operation.

CorrelationId: Business-level identifier that ties messages to a specific entity (e.g., OrderId). Set by the application.

InitiatorId: The MessageId of the message that initiated the current message. Used to trace parent-child message relationships.

RequestId: Used in request-response to match responses to requests.

HOW MASSTRANSIT IMPLEMENTS IT

Setting CorrelationId:
    // Option 1: Message property named CorrelationId
    public interface IOrderPlaced
    {
        Guid CorrelationId { get; } // MassTransit auto-maps this
    }

    // Option 2: Explicit correlation configuration
    cfg.Send<IOrderPlaced>(x =>
    {
        x.UseCorrelationId(m => m.OrderId);
    });

    // Option 3: Global correlation convention
    MessageCorrelation.UseCorrelationId<IOrderPlaced>(x => x.OrderId);

ConversationId propagation:
    // Automatically propagated by MassTransit.
    // First Publish/Send in a chain generates a ConversationId.
    // All subsequent Publish/Send from consumers in that chain inherit it.

Accessing in a consumer:
    public async Task Consume(ConsumeContext<IOrderPlaced> context)
    {
        var messageId = context.MessageId;
        var conversationId = context.ConversationId;
        var correlationId = context.CorrelationId;
        var initiatorId = context.InitiatorId;

        _logger.LogInformation(
            "Processing {MessageType} MessageId={MessageId} " +
            "ConversationId={ConversationId} CorrelationId={CorrelationId}",
            nameof(IOrderPlaced), messageId, conversationId, correlationId);
    }

REAL-WORLD SCENARIOS

Scenario: Customer places order. OrderService generates ConversationId. This ID flows through OrderPlaced -> PaymentProcessed -> InventoryReserved -> ShipmentCreated. In your log aggregation tool (Seq, ELK, Application Insights), filtering by ConversationId shows the entire business flow.

COMMON MISTAKES

1. Not setting CorrelationId, making it impossible to trace which business entity a message relates to.
2. Generating new ConversationIds inside consumers, breaking the trace chain.
3. Confusing CorrelationId (business entity) with ConversationId (message chain).


==============================================================================

3.19 ASP.NET CORE DI INTEGRATION
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

MassTransit integrates deeply with ASP.NET Core's built-in dependency injection.

REGISTRATION

    services.AddMassTransit(x =>
    {
        // Add consumers from assembly
        x.AddConsumers(typeof(Program).Assembly);

        // Add specific consumers with definitions
        x.AddConsumer<OrderPlacedConsumer, OrderPlacedConsumerDefinition>();

        // Add sagas
        x.AddSagaStateMachine<OrderSaga, OrderSagaState>()
            .EntityFrameworkRepository(r =>
            {
                r.ConcurrencyMode = ConcurrencyMode.Optimistic;
                r.AddDbContext<SagaDbContext, SagaDbContextFactory>();
            });

        // Add request clients
        x.AddRequestClient<ValidateOrder>();

        // Configure transport
        x.UsingRabbitMq((context, cfg) =>
        {
            cfg.Host(Configuration.GetConnectionString("RabbitMq"));
            cfg.ConfigureEndpoints(context);
        });
    });

    // IHostedService is automatically registered to start/stop the bus

SCOPED SERVICES IN CONSUMERS

Consumers are created within a scoped DI container per message. This means:
- Scoped services (DbContext, IUnitOfWork) are created fresh per message.
- Transient services are created fresh per resolution.
- Singleton services are shared across all messages.

INJECTING MASSTRANSIT IN APPLICATION CODE

Available interfaces for injection:
    IPublishEndpoint         - Publish events
    ISendEndpointProvider    - Send commands
    IRequestClient<T>       - Request-response
    IBus                    - Bus control (rarely used in app code)
    ConsumeContext           - Available inside consumers only

HEALTH CHECKS

MassTransit registers ASP.NET Core health checks automatically:

    // In Program.cs
    app.MapHealthChecks("/health");

    // MassTransit reports:
    // - Bus state (started/stopped)
    // - Endpoint state (ready/faulted)
    // - RabbitMQ connection state


==============================================================================

3.20 LIFECYCLE OF A MESSAGE
==============================================================================

ADVANCED LEVEL

DETAILED EXPLANATION

Complete lifecycle of a published message in MassTransit + RabbitMQ:

1. CREATION
   Producer creates the message object and calls Publish<T> or Send<T>.

2. SERIALIZATION
   MassTransit's serializer converts the message to JSON (default: System.Text.Json).
   Headers are added: MessageId, ConversationId, CorrelationId, SourceAddress,
   DestinationAddress, MessageType (array of URNs), Content-Type, timestamps.

3. EXCHANGE ROUTING
   For Publish: Message sent to the message type exchange (fanout).
   For Send: Message sent directly to the destination queue exchange.

4. QUEUE STORAGE
   RabbitMQ stores the message in the target queue(s).
   If persistent, written to disk. Otherwise, held in memory.

5. DELIVERY TO CONSUMER
   Consumer's RabbitMQ channel pulls the message (basic.deliver).
   Message enters the "unacked" state in RabbitMQ.

6. DESERIALIZATION
   MassTransit reads the Content-Type and MessageType headers.
   Message body is deserialized to the target CLR type.

7. PIPELINE EXECUTION
   Message flows through the middleware pipeline:
   Rescue -> Redelivery -> Retry -> Outbox -> Scope -> Consumer Factory -> Consume()

8. CONSUMER EXECUTION
   Your Consume() method runs. Business logic executes.

9. COMPLETION
   SUCCESS: ACK sent to RabbitMQ. Message removed from queue. If using outbox, held messages are released.
   FAILURE: Exception caught by retry filter. If retries exhausted, caught by redelivery or rescue filter. Eventually, message goes to _error queue and original is ACKed.

10. DOWNSTREAM EFFECTS
    Messages published during consumption (with or without outbox) are delivered to the broker and the cycle repeats for each downstream message.


==============================================================================

3.21 MESSAGE SERIALIZATION
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

MassTransit serializes messages to a JSON envelope format that includes both headers and the message body.

DEFAULT SERIALIZER: System.Text.Json (MassTransit v8+). Previous versions used Newtonsoft.Json.

Envelope structure:
    {
        "messageId": "a8000000-...",
        "conversationId": "a8000000-...",
        "correlationId": "...",
        "sourceAddress": "rabbitmq://localhost/source-queue",
        "destinationAddress": "rabbitmq://localhost/dest-queue",
        "messageType": [
            "urn:message:Contracts:IOrderPlaced",
            "urn:message:Contracts:IOrderEvent"
        ],
        "message": {
            "orderId": "...",
            "amount": 99.99,
            "timestamp": "2024-01-15T10:30:00Z"
        },
        "headers": {
            "custom-header": "value"
        },
        "host": {
            "machineName": "SERVER-01",
            "processName": "OrderService",
            "processId": 12345
        }
    }

HOW MASSTRANSIT IMPLEMENTS IT

Configuring serialization:
    cfg.UseRawJsonSerializer();    // Raw JSON without envelope (for interop)
    cfg.UseSystemTextJsonSerializer(); // Default in v8+
    cfg.UseNewtonsoftJsonSerializer(); // Legacy, if needed

Custom serialization settings:
    cfg.ConfigureJsonSerializerOptions(options =>
    {
        options.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        options.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
        return options;
    });

For interoperability with non-MassTransit producers:
    cfg.UseRawJsonSerializer(RawSerializerOptions.All);
    // Accepts messages without the MassTransit envelope

COMMON MISTAKES

1. Assuming concrete class names matter for deserialization. MassTransit uses the messageType URN, not the CLR class name.
2. Using non-serializable types in messages (e.g., Stream, DbContext).
3. Breaking serialization by changing property names without JsonPropertyName attributes.
4. Not testing deserialization with real messages when changing serializer settings.


==============================================================================

3.22 MASSTRANSIT-RABBITMQ INTERACTION
==============================================================================

ADVANCED LEVEL

DETAILED EXPLANATION

Understanding how MassTransit manages its RabbitMQ connection is crucial for production systems.

CONNECTION MANAGEMENT:
- MassTransit creates a SINGLE RabbitMQ connection per bus instance.
- Each receive endpoint gets its own CHANNEL on the shared connection.
- Publishing uses a separate channel from consuming.
- Channels are multiplexed over the single TCP connection.
- MassTransit handles automatic reconnection with exponential backoff.

TOPOLOGY CREATION:
When the bus starts:
1. MassTransit connects to RabbitMQ.
2. For each registered consumer, it declares:
   a. A fanout exchange named after the queue.
   b. The queue itself (durable by default).
   c. Binding from the queue exchange to the queue.
   d. For each message type the consumer handles:
      - A fanout exchange named after the message type.
      - Binding from the message type exchange to the queue exchange.
      - If the message type has base types, exchanges for each base type with inter-exchange bindings.
3. Error and skipped queues are declared for each endpoint.

MONITORING RABBITMQ STATE:
    // MassTransit exposes bus observers
    public class BusObserver : IBusObserver
    {
        public Task PostCreate(IBus bus) => Task.CompletedTask;
        public Task CreateFaulted(Exception exception) => Task.CompletedTask;
        public Task PreStart(IBus bus) => Task.CompletedTask;
        public Task PostStart(IBus bus, BusReady busReady) => Task.CompletedTask;
        public Task StartFaulted(IBus bus, Exception exception) => Task.CompletedTask;
        public Task PreStop(IBus bus) => Task.CompletedTask;
        public Task PostStop(IBus bus) => Task.CompletedTask;
        public Task StopFaulted(IBus bus, Exception exception) => Task.CompletedTask;
    }

    cfg.ConnectBusObserver(new BusObserver());

PRODUCTION CONFIGURATION:
    x.UsingRabbitMq((context, cfg) =>
    {
        cfg.Host("rabbitmq-cluster", h =>
        {
            h.Username("app-user");
            h.Password("app-password");
            h.Heartbeat(TimeSpan.FromSeconds(30));   // Connection keepalive
            h.RequestedChannelMax(100);               // Max channels per connection
            h.UseCluster(c =>
            {
                c.Node("rabbit-1");
                c.Node("rabbit-2");
                c.Node("rabbit-3");
            });
        });

        cfg.UseDelayedMessageScheduler();

        cfg.ConfigureEndpoints(context, e =>
        {
            e.SetQuorumQueue(3);
        });
    });


==============================================================================
END OF SECTION 3
==============================================================================
