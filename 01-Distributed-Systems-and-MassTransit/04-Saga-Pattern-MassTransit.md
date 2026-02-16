DISTRIBUTED SYSTEMS INTERVIEW PREPARATION GUIDE FOR SENIOR .NET DEVELOPERS
SECTION 4 - SAGA PATTERN IN MASSTRANSIT (DEEP DIVE)
==============================================================================

TABLE OF CONTENTS
  4.1  What Is a Saga?
  4.2  Orchestration vs Choreography
  4.3  State Machine Implementation
  4.4  Correlation Strategies
  4.5  Handling Timeouts
  4.6  Compensation Logic
  4.7  Failure Recovery
  4.8  Persistence of Saga State
  4.9  Concurrency Issues in Saga
  4.10 Idempotency Inside Saga
  4.11 Distributed Transaction Avoidance
  4.12 Long-Running Workflows
  4.13 Real-World Example: Order-Payment-Inventory-Shipping
  4.14 Failure Case Breakdown
  4.15 Compensation Flow
  4.16 Observability Challenges

==============================================================================

4.1 WHAT IS A SAGA?
==============================================================================

BASIC LEVEL

DETAILED EXPLANATION

A saga is a pattern for managing distributed transactions by breaking them into a sequence of local transactions coordinated through messaging. Instead of a single ACID transaction spanning multiple services (which is impractical in distributed systems), each service performs its own local transaction and publishes events to trigger the next step.

If any step fails, compensating transactions (rollbacks) are executed to undo the previous steps.

In MassTransit, a saga is implemented as a state machine that tracks the progress of a multi-step business process. The saga persists its state in a database, receives events, transitions between states, and publishes commands or events to coordinate the workflow.

INTERNAL WORKING

A MassTransit saga consists of:
1. STATE: An enum defining the possible states of the workflow (e.g., Submitted, PaymentPending, PaymentCompleted, Shipped, Completed, Failed).
2. EVENTS: Messages that trigger state transitions (e.g., OrderSubmitted, PaymentProcessed, PaymentFailed).
3. TRANSITIONS: Rules defining which events cause transitions between which states.
4. ACTIONS: Logic executed during transitions (e.g., send a command, publish an event, update saga data).
5. SAGA STATE: A data class that persists the current state and any accumulated data (order details, payment confirmation, etc.).

HOW MASSTRANSIT IMPLEMENTS IT

MassTransit uses the Automatonymous library (now integrated into MassTransit) for state machine sagas:

    public class OrderSaga : MassTransitStateMachine<OrderSagaState>
    {
        public State Submitted { get; private set; }
        public State PaymentPending { get; private set; }
        public State PaymentCompleted { get; private set; }
        public State Shipped { get; private set; }
        public State Completed { get; private set; }
        public State Failed { get; private set; }

        public Event<IOrderSubmitted> OrderSubmitted { get; private set; }
        public Event<IPaymentProcessed> PaymentProcessed { get; private set; }
        public Event<IPaymentFailed> PaymentFailed { get; private set; }
        public Event<IInventoryReserved> InventoryReserved { get; private set; }
        public Event<IShipmentCreated> ShipmentCreated { get; private set; }

        public OrderSaga()
        {
            InstanceState(x => x.CurrentState);

            Event(() => OrderSubmitted, x =>
                x.CorrelateById(ctx => ctx.Message.OrderId));

            Event(() => PaymentProcessed, x =>
                x.CorrelateById(ctx => ctx.Message.OrderId));

            Initially(
                When(OrderSubmitted)
                    .Then(context =>
                    {
                        context.Saga.OrderId = context.Message.OrderId;
                        context.Saga.CustomerId = context.Message.CustomerId;
                        context.Saga.TotalAmount = context.Message.TotalAmount;
                        context.Saga.SubmittedAt = DateTime.UtcNow;
                    })
                    .Send(new Uri("queue:process-payment"),
                        context => new ProcessPayment
                        {
                            OrderId = context.Saga.OrderId,
                            Amount = context.Saga.TotalAmount
                        })
                    .TransitionTo(PaymentPending)
            );

            During(PaymentPending,
                When(PaymentProcessed)
                    .Then(context =>
                    {
                        context.Saga.PaymentTransactionId = context.Message.TransactionId;
                    })
                    .TransitionTo(PaymentCompleted),

                When(PaymentFailed)
                    .Then(context =>
                    {
                        context.Saga.FailureReason = context.Message.Reason;
                    })
                    .TransitionTo(Failed)
            );
        }
    }

    public class OrderSagaState : SagaStateMachineInstance
    {
        public Guid CorrelationId { get; set; }
        public string CurrentState { get; set; }
        public Guid OrderId { get; set; }
        public Guid CustomerId { get; set; }
        public decimal TotalAmount { get; set; }
        public string PaymentTransactionId { get; set; }
        public string FailureReason { get; set; }
        public DateTime SubmittedAt { get; set; }
    }

COMMON FOLLOW-UP QUESTIONS

Q: What is the difference between a saga and a process manager?
A: They are often used interchangeably. Technically, the "saga" pattern originally referred to a sequence of local transactions with compensating transactions. A "process manager" is a broader pattern that coordinates complex workflows. MassTransit uses the term "saga" for its state machine implementation, which is functionally a process manager.

Q: When should you NOT use a saga?
A: When the workflow is simple (two services, no compensation needed), a saga adds unnecessary complexity. Use simple publish-consume patterns. Sagas are for multi-step workflows with failure recovery requirements.

COMMON MISTAKES

1. Putting business logic in the saga instead of in the services. The saga should coordinate, not compute.
2. Making the saga state too large. Store only what is needed for coordination decisions.
3. Not handling all possible events in all states (missing edge cases).
4. Forgetting the Final() state transition, leaving saga instances in the database indefinitely.


==============================================================================

4.2 ORCHESTRATION VS CHOREOGRAPHY
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

CHOREOGRAPHY
Each service independently reacts to events and publishes its own events. There is no central coordinator. The workflow emerges from the collective behavior of independent services.

    OrderService publishes OrderPlaced
    PaymentService consumes OrderPlaced, processes payment, publishes PaymentCompleted
    InventoryService consumes PaymentCompleted, reserves stock, publishes StockReserved
    ShippingService consumes StockReserved, creates shipment, publishes ShipmentCreated

Advantages:
- Simple to implement for straightforward workflows.
- No single point of failure for coordination.
- Services are truly independent.

Disadvantages:
- Hard to visualize the full workflow.
- Difficult to implement compensating transactions (who triggers them?).
- Adding a new step requires modifying event consumers.
- Debugging is challenging because the workflow is scattered across services.

ORCHESTRATION
A central coordinator (saga/process manager) directs the workflow. It sends commands to services and handles their responses.

    OrderSaga receives OrderSubmitted
    OrderSaga sends ProcessPayment to PaymentService
    PaymentService publishes PaymentProcessed
    OrderSaga receives PaymentProcessed, sends ReserveInventory to InventoryService
    InventoryService publishes InventoryReserved
    OrderSaga receives InventoryReserved, sends CreateShipment to ShippingService

Advantages:
- Centralized workflow logic, easy to understand and modify.
- Clear compensation paths (saga knows the full history).
- Easy to add monitoring and observability.
- New steps can be added by modifying only the saga.

Disadvantages:
- The saga is a potential single point of failure.
- Introduces coupling between the saga and all participating services.
- The saga service must handle its own scaling and durability.

HOW MASSTRANSIT IMPLEMENTS IT

MassTransit supports BOTH patterns:

Choreography: Use Publish/Subscribe with no saga. Each service consumes events and publishes new ones.

Orchestration: Use a MassTransit state machine saga that sends commands and handles responses.

Hybrid (most common in production):
    Some workflows use a saga for the critical path (order processing).
    Side effects use choreography (analytics, notifications).

    // Saga orchestrates the critical path
    During(PaymentCompleted,
        When(PaymentProcessed)
            .Send(new Uri("queue:reserve-inventory"), context =>
                new ReserveInventory { OrderId = context.Saga.OrderId })
            .TransitionTo(InventoryPending)
    );

    // Side effects via choreography (outside the saga)
    // NotificationService consumes PaymentProcessed independently
    // AnalyticsService consumes PaymentProcessed independently

REAL-WORLD SCENARIOS

Scenario: E-commerce order processing uses orchestration (saga) for the critical path: Order -> Payment -> Inventory -> Shipping. Simultaneously, NotificationService and AnalyticsService use choreography to react to the same events without being part of the saga.

COMMON MISTAKES

1. Using pure choreography for complex workflows with compensation requirements. When payment succeeds but inventory fails, who triggers the payment refund? With choreography, this is hard to manage. With orchestration, the saga handles it.
2. Using orchestration for simple fire-and-forget workflows, adding unnecessary complexity.
3. Mixing orchestration and choreography without clear boundaries.


==============================================================================

4.3 STATE MACHINE IMPLEMENTATION
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

MassTransit's state machine saga is built on the concept of finite state machines. Every saga instance is in exactly one state at any time. Events trigger transitions between states, and actions execute during transitions.

KEY CONCEPTS

States: Named positions in the workflow. MassTransit has two built-in pseudo-states:
- Initial: The starting state (before any event is received).
- Final: The terminal state (saga is complete and can be removed).

Events: Typed messages that trigger state transitions.

Activities: Actions performed during a transition:
- Then(): Execute inline logic.
- Publish(): Publish an event.
- Send(): Send a command.
- Respond(): Send a response (for request-response).
- Schedule(): Schedule a future message.
- Unschedule(): Cancel a scheduled message.
- Catch(): Handle exceptions during the transition.
- If() / IfElse(): Conditional logic within transitions.
- TransitionTo(): Move to a new state.
- Finalize(): Move to the Final state.

ADVANCED STATE MACHINE FEATURES

Composite Events (waiting for multiple events before transitioning):

    public Event OrderReadyForShipment { get; private set; }

    CompositeEvent(() => OrderReadyForShipment,
        x => x.ReadyFlags,
        CompositeEventOptions.IncludeInitial,
        e => e.PaymentProcessed,
        e => e.InventoryReserved);

    During(AwaitingReadiness,
        When(OrderReadyForShipment)
            .Send(new Uri("queue:create-shipment"),
                context => new CreateShipment { OrderId = context.Saga.OrderId })
            .TransitionTo(ShipmentPending)
    );

This waits for BOTH PaymentProcessed AND InventoryReserved (in any order) before transitioning.

Missing Instance Handling (when a message arrives but no saga instance exists):

    Event(() => PaymentProcessed, x =>
    {
        x.CorrelateById(ctx => ctx.Message.OrderId);
        x.OnMissingInstance(m => m.Discard());
        // Options: Discard(), Fault(), ExecuteAsync(), Redeliver()
    });

State Entry/Exit Actions:

    WhenEnter(Failed, binder => binder
        .Then(context =>
        {
            context.Saga.FailedAt = DateTime.UtcNow;
        })
        .Publish(context => new OrderFailed
        {
            OrderId = context.Saga.OrderId,
            Reason = context.Saga.FailureReason
        }));

REAL-WORLD SCENARIOS

Scenario: An order saga that handles parallel payment and fraud check, waits for both to complete, then proceeds to inventory reservation. Uses CompositeEvent for the parallel wait.

COMMON MISTAKES

1. Not defining handlers for all events in all states. An event arriving in an unexpected state is ignored by default, which might hide bugs.
2. Not using WhenEnterAny or WhenLeaveAny for cross-cutting concerns like logging state transitions.
3. Forgetting to define a path to Finalize(), leaving saga instances in the database indefinitely.
4. Making state transitions that skip compensation requirements (going from PaymentCompleted to Failed without refunding).


==============================================================================

4.4 CORRELATION STRATEGIES
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

Correlation determines which saga instance an incoming event belongs to. When a message arrives, MassTransit needs to find the correct saga instance in the database.

CORRELATION BY ID (most common):
    Event(() => PaymentProcessed, x =>
        x.CorrelateById(ctx => ctx.Message.OrderId));

The OrderId in the message maps to the CorrelationId of the saga instance.

CORRELATION BY PROPERTY:
    Event(() => PaymentProcessed, x =>
        x.CorrelateBy(
            (saga, context) => saga.ExternalPaymentId == context.Message.TransactionId));

Uses a custom property match. Requires an index on the saga state table for performance.

SELECTIVE CORRELATION (using CorrelateById with a derived value):
    Event(() => TrackingUpdated, x =>
        x.CorrelateById(ctx => GuidFromString(ctx.Message.TrackingNumber)));

Creates a deterministic GUID from a non-GUID business identifier.

INITIALIZING CORRELATION:
    Event(() => OrderSubmitted, x =>
    {
        x.CorrelateById(ctx => ctx.Message.OrderId);
        x.InsertOnInitial = true;  // Create saga instance if not found
        x.SetSagaFactory(ctx => new OrderSagaState
        {
            CorrelationId = ctx.Message.OrderId,
            OrderId = ctx.Message.OrderId,
            SubmittedAt = DateTime.UtcNow
        });
    });

HOW MASSTRANSIT IMPLEMENTS IT

1. Event arrives with a correlation value (e.g., OrderId = "abc-123").
2. MassTransit queries the saga repository: SELECT * FROM SagaState WHERE CorrelationId = 'abc-123'.
3. If found: saga instance is loaded, event is applied, state is saved.
4. If not found: depends on configuration:
   - InsertOnInitial = true: New saga instance created (for Initial state events).
   - OnMissingInstance: Configured behavior (Discard, Fault, Redeliver, ExecuteAsync).

COMMON MISTAKES

1. Different events using different properties for correlation without ensuring they map to the same saga instance.
2. Not adding database indexes on correlation properties, causing full table scans.
3. Race conditions: two events for the same saga arriving simultaneously. See section 4.9.
4. Not handling OnMissingInstance, causing messages to be silently lost or throw exceptions.


==============================================================================

4.5 HANDLING TIMEOUTS
==============================================================================

ADVANCED LEVEL

DETAILED EXPLANATION

Timeouts are essential in sagas. If a service never responds, the saga must not wait indefinitely.

HOW MASSTRANSIT IMPLEMENTS IT

MassTransit uses the Schedule feature for timeouts:

    public Schedule<OrderSagaState, IPaymentTimeout> PaymentTimeoutSchedule { get; private set; }

    // In constructor:
    Schedule(() => PaymentTimeoutSchedule, x => x.PaymentTimeoutTokenId,
        s =>
        {
            s.Delay = TimeSpan.FromMinutes(30);
            s.Received = e => e.CorrelateById(ctx => ctx.Message.OrderId);
        });

    // In state machine:
    Initially(
        When(OrderSubmitted)
            .Then(context => { /* set saga data */ })
            .Send(new Uri("queue:process-payment"),
                context => new ProcessPayment { OrderId = context.Saga.OrderId })
            .Schedule(PaymentTimeoutSchedule,
                context => new PaymentTimeout { OrderId = context.Saga.OrderId })
            .TransitionTo(PaymentPending)
    );

    During(PaymentPending,
        When(PaymentProcessed)
            .Unschedule(PaymentTimeoutSchedule)  // Cancel timeout
            .Then(context => { /* handle payment success */ })
            .TransitionTo(PaymentCompleted),

        When(PaymentTimeoutSchedule.Received)  // Timeout event
            .Then(context =>
            {
                context.Saga.FailureReason = "Payment timed out after 30 minutes";
            })
            .Publish(context => new OrderCancelled
            {
                OrderId = context.Saga.OrderId,
                Reason = "Payment timeout"
            })
            .TransitionTo(Failed)
            .Finalize()
    );

INTERNAL WORKING

1. When Schedule() is called, MassTransit creates a scheduled message (using the configured scheduler: RabbitMQ delayed exchange, Quartz, or Hangfire).
2. The token ID is stored in the saga state (PaymentTimeoutTokenId) for cancellation.
3. After the delay, the scheduled message is published.
4. MassTransit correlates it to the saga instance.
5. If the saga is still in PaymentPending, the timeout handler executes.
6. If the saga has already transitioned (payment received), the timeout event has no handler in the new state and is ignored.

Important: If payment is received before the timeout, Unschedule() cancels the scheduled message. Without Unschedule(), the timeout message would still arrive but be ignored (no handler in PaymentCompleted state). However, it is best practice to unschedule to avoid unnecessary message processing.

REAL-WORLD SCENARIOS

Scenario: Payment provider has a 99.9% SLA of responding within 5 minutes. Set timeout to 10 minutes (2x SLA). On timeout, cancel the order and notify the customer. Also trigger an alert for operations because a payment timeout might indicate a payment provider outage.

Scenario: Multi-step saga with different timeouts per step. Payment: 10 minutes. Inventory: 5 minutes. Shipping label: 30 minutes. Each step has its own Schedule.

COMMON MISTAKES

1. Not scheduling timeouts, allowing sagas to get stuck in intermediate states indefinitely.
2. Not calling Unschedule() when the expected response arrives, causing unnecessary timeout processing.
3. Setting timeouts too aggressively (too short), triggering false timeouts during normal processing spikes.
4. Not installing the required scheduler plugin (RabbitMQ delayed message exchange plugin).


==============================================================================

4.6 COMPENSATION LOGIC
==============================================================================

ADVANCED LEVEL

DETAILED EXPLANATION

Compensation is the saga's mechanism for "undoing" completed steps when a later step fails. Unlike database rollbacks, compensations are eventual and imperfect. You cannot truly undo an email or a payment; you can only perform a corrective action (refund, cancellation notification).

HOW MASSTRANSIT IMPLEMENTS IT

    During(InventoryPending,
        When(InventoryReservationFailed)
            .Then(context =>
            {
                context.Saga.FailureReason = context.Message.Reason;
            })
            // Compensate payment (refund)
            .Send(new Uri("queue:refund-payment"),
                context => new RefundPayment
                {
                    OrderId = context.Saga.OrderId,
                    TransactionId = context.Saga.PaymentTransactionId,
                    Amount = context.Saga.TotalAmount
                })
            .TransitionTo(Compensating)
    );

    During(Compensating,
        When(RefundCompleted)
            .Publish(context => new OrderCancelled
            {
                OrderId = context.Saga.OrderId,
                Reason = context.Saga.FailureReason
            })
            .TransitionTo(Failed)
            .Finalize(),

        When(RefundFailed)
            .Then(context =>
            {
                // Manual intervention needed
                context.Saga.RequiresManualIntervention = true;
            })
            .Publish(context => new OrderRequiresManualReview
            {
                OrderId = context.Saga.OrderId,
                Reason = "Refund failed: " + context.Message.Reason
            })
            .TransitionTo(ManualReview)
    );

COMPENSATION PRINCIPLES

1. Compensations are NOT rollbacks. They are forward-moving corrective actions.
2. Compensations can fail too. You need to handle compensation failures (often escalating to manual intervention).
3. Compensations should be idempotent. The compensation command might be sent multiple times.
4. Compensations happen in reverse order of the original steps. If the flow was Payment -> Inventory -> Shipping, the compensation is Shipping Cancellation -> Inventory Release -> Payment Refund.

REAL-WORLD SCENARIOS

Scenario: Order flow: Payment -> Inventory -> Shipping API. Shipping API fails (3P outage). Saga enters Compensating state. Sends ReleaseInventory command. Sends RefundPayment command. Both must succeed for full compensation. If either fails, saga enters ManualReview state.

COMMON MISTAKES

1. Not handling compensation failures. If the refund API fails, the saga must not silently finalize.
2. Not making compensations idempotent. A refund command might be sent twice if the saga retries.
3. Not tracking which steps were completed. The saga should only compensate steps that actually succeeded.
4. Compensating steps that never happened (e.g., inventory was never reserved, so do not try to release it).


==============================================================================

4.7 FAILURE RECOVERY
==============================================================================

ADVANCED LEVEL

DETAILED EXPLANATION

Failure recovery in sagas addresses what happens when the saga itself fails or when the infrastructure fails during saga processing.

SAGA PROCESSING FAILURES

If the saga state machine throws an exception during event processing:
1. MassTransit retries according to the endpoint's retry policy.
2. If all retries fail, the event goes to the _error queue.
3. The saga state is NOT corrupted because the failed transaction was rolled back.
4. The saga remains in its current state, waiting for the event to be replayed from the error queue.

INFRASTRUCTURE FAILURES

Database unavailable during saga processing:
- Saga state cannot be loaded or saved.
- Message goes to error queue.
- When database recovers, replay from error queue.

RabbitMQ unavailable:
- Saga cannot send/publish downstream messages.
- Transaction rolls back.
- Event retried when broker recovers.

STUCK SAGAS

A saga can get "stuck" if:
- A message is lost (rare with durable queues and persistent messages).
- A downstream service never responds and no timeout is configured.
- A bug causes a state where no events are handled.

Detection:
    // Query for sagas stuck in a state for too long
    var stuckSagas = await dbContext.OrderSagaStates
        .Where(s => s.CurrentState == "PaymentPending"
            && s.SubmittedAt < DateTime.UtcNow.AddHours(-1))
        .ToListAsync();

Recovery:
    // Option 1: Replay the missing event
    await publishEndpoint.Publish<IPaymentProcessed>(new
    {
        OrderId = stuckSaga.OrderId,
        TransactionId = "manual-recovery"
    });

    // Option 2: Force state transition (use with extreme caution)
    stuckSaga.CurrentState = "Failed";
    stuckSaga.FailureReason = "Manual recovery: stuck in PaymentPending";
    await dbContext.SaveChangesAsync();


==============================================================================

4.8 PERSISTENCE OF SAGA STATE
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

Saga state must be persisted to survive process restarts. MassTransit supports several persistence mechanisms:

ENTITY FRAMEWORK CORE (most common in .NET):
    x.AddSagaStateMachine<OrderSaga, OrderSagaState>()
        .EntityFrameworkRepository(r =>
        {
            r.ConcurrencyMode = ConcurrencyMode.Optimistic;
            r.AddDbContext<SagaDbContext, SagaDbContextFactory>();
        });

    // SagaDbContext mapping
    public class SagaDbContext : SagaDbContext
    {
        public SagaDbContext(DbContextOptions options) : base(options) { }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<OrderSagaState>(entity =>
            {
                entity.HasKey(s => s.CorrelationId);
                entity.Property(s => s.CurrentState).HasMaxLength(64);
                entity.HasIndex(s => s.CurrentState); // For querying stuck sagas
            });
        }
    }

REDIS:
    x.AddSagaStateMachine<OrderSaga, OrderSagaState>()
        .RedisRepository(r =>
        {
            r.ConnectionFactory(ConnectionMultiplexer.Connect("redis:6379"));
        });

In practice, Redis gives faster reads/writes but less query capability for stuck saga detection.

MONGODB:
    x.AddSagaStateMachine<OrderSaga, OrderSagaState>()
        .MongoDbRepository(r =>
        {
            r.Connection = "mongodb://localhost";
            r.DatabaseName = "sagas";
        });

IN-MEMORY (for testing only):
    x.AddSagaStateMachine<OrderSaga, OrderSagaState>()
        .InMemoryRepository();

COMMON MISTAKES

1. Using InMemoryRepository in production. All saga state is lost on restart.
2. Not creating database indexes on frequently queried saga properties.
3. Not handling concurrency exceptions properly (see section 4.9).
4. Storing too much data in the saga state. Keep it minimal: only IDs and flags needed for coordination.


==============================================================================

4.9 CONCURRENCY ISSUES IN SAGA
==============================================================================

ADVANCED LEVEL

DETAILED EXPLANATION

Concurrency problems arise when multiple events for the same saga instance arrive simultaneously. Two consumer threads try to load, modify, and save the same saga instance.

SCENARIO:
1. PaymentProcessed and InventoryReserved arrive simultaneously for Order123.
2. Thread A loads saga state (state = "Processing").
3. Thread B loads saga state (state = "Processing").
4. Thread A processes PaymentProcessed, sets state = "PaymentDone", saves.
5. Thread B processes InventoryReserved, sets state = "InventoryDone", saves.
6. Thread B's save OVERWRITES Thread A's change. PaymentProcessed is lost.

HOW MASSTRANSIT HANDLES IT

OPTIMISTIC CONCURRENCY (recommended):
    r.ConcurrencyMode = ConcurrencyMode.Optimistic;

Uses a RowVersion/ConcurrencyToken column. When saving, EF Core checks that the row has not been modified since it was loaded. If it has been modified (concurrency conflict), DbUpdateConcurrencyException is thrown. MassTransit catches this and retries the message (re-loads the saga and re-applies the event).

    // EF Core mapping for optimistic concurrency
    modelBuilder.Entity<OrderSagaState>(entity =>
    {
        entity.Property(s => s.RowVersion)
            .IsRowVersion(); // SQL Server
        // or
        entity.Property(s => s.Version)
            .IsConcurrencyToken(); // PostgreSQL
    });

PESSIMISTIC CONCURRENCY:
    r.ConcurrencyMode = ConcurrencyMode.Pessimistic;

Uses database-level row locks (SELECT ... FOR UPDATE). Only one thread can load a saga instance at a time. Others wait until the lock is released.

Tradeoffs:
- Optimistic: Higher throughput, occasional retries. Works best when conflicts are rare.
- Pessimistic: Lower throughput, no retries needed. Works best when conflicts are frequent.

COMMON MISTAKES

1. Using ConcurrencyMode.None in production. This allows concurrent writes that silently overwrite each other, causing lost events.
2. Not adding a concurrency token to the saga state entity.
3. Not understanding that retry happens at the message level when optimistic concurrency fails. The entire consume pipeline re-executes, including loading the saga from the database (which now has the latest state).


==============================================================================

4.10 IDEMPOTENCY INSIDE SAGA
==============================================================================

ADVANCED LEVEL

DETAILED EXPLANATION

Saga idempotency is crucial because:
1. Messages can be delivered more than once (at-least-once delivery).
2. Optimistic concurrency retries re-process the event.
3. Error queue replay re-delivers events.

The saga state machine provides natural idempotency through STATE. If an event has a handler only in a specific state, processing it again when the saga has already transitioned to a different state has no effect (the event is ignored or handled differently).

    During(PaymentPending,
        When(PaymentProcessed)
            .TransitionTo(PaymentCompleted)
    );

    // If PaymentProcessed arrives again when saga is in PaymentCompleted,
    // there is no handler for PaymentProcessed in PaymentCompleted state.
    // MassTransit ignores it (default behavior).

For events that trigger SIDE EFFECTS (sending commands, calling APIs):

    During(PaymentPending,
        When(PaymentProcessed)
            .IfElse(context => !context.Saga.PaymentCommandSent,
                thenBinder => thenBinder
                    .Then(ctx => ctx.Saga.PaymentCommandSent = true)
                    .Send(...),
                elseBinder => elseBinder
                    .Then(ctx => _logger.LogWarning("Duplicate PaymentProcessed")))
            .TransitionTo(PaymentCompleted)
    );

Better approach: Use the In-Memory Outbox with the saga to ensure messages are sent only on successful state transition:

    e.UseInMemoryOutbox(context);

COMMON MISTAKES

1. Sending commands in saga transitions without considering re-delivery. If the event is redelivered, the command is sent again.
2. Not using the outbox, causing duplicate downstream commands on saga retries.
3. Using DuringAny() handlers that execute for the same event multiple times across retries.


==============================================================================

4.11 DISTRIBUTED TRANSACTION AVOIDANCE
==============================================================================

INTERMEDIATE LEVEL

DETAILED EXPLANATION

The entire purpose of the saga pattern is to AVOID distributed transactions (two-phase commit, XA transactions). Instead of:

    BEGIN DISTRIBUTED TRANSACTION
        OrderDB.Insert(order)
        PaymentDB.ProcessPayment(order)
        InventoryDB.ReserveStock(order)
    COMMIT

We use:
    OrderService: Insert order locally. Publish OrderPlaced.
    PaymentService: Process payment locally. Publish PaymentProcessed.
    InventoryService: Reserve stock locally. Publish InventoryReserved.

Each service commits independently. The saga coordinates the overall workflow and handles failures through compensation.

WHY DISTRIBUTED TRANSACTIONS ARE BAD IN .NET

1. DTC (Distributed Transaction Coordinator) is Windows-only, not cross-platform.
2. Two-phase commit holds locks across databases during coordinator communication, killing throughput.
3. If the coordinator fails, all participants are blocked.
4. Does not work with most cloud databases or NoSQL stores.
5. Adds extreme latency due to the prepare-commit protocol across networks.

HOW SAGAS REPLACE THEM

Instead of atomicity across services, sagas provide:
- Isolation: Each service works independently.
- Eventual consistency: All services converge to the correct state.
- Compensation: Failed workflows are corrected, not rolled back.


==============================================================================

4.12 LONG-RUNNING WORKFLOWS
==============================================================================

ADVANCED LEVEL

DETAILED EXPLANATION

Some business processes span hours, days, or weeks. Examples:
- Insurance claim processing (days/weeks).
- Subscription renewal (monthly cycles).
- Order fulfillment with 3rd-party shipping (days).

MassTransit sagas handle long-running workflows naturally because:
- Saga state is persisted in a database (survives restarts and deployments).
- Scheduled messages handle timeouts and reminders.
- The saga can wait indefinitely for external events.

IMPLEMENTATION PATTERNS

Periodic reminders:
    Schedule(() => DailyReminder, x => x.ReminderTokenId,
        s =>
        {
            s.Delay = TimeSpan.FromHours(24);
            s.Received = e => e.CorrelateById(ctx => ctx.Message.CorrelationId);
        });

    During(AwaitingDocuments,
        When(DailyReminder.Received)
            .IfElse(context => context.Saga.DaysWaiting < 7,
                thenBinder => thenBinder
                    .Then(ctx => ctx.Saga.DaysWaiting++)
                    .Publish(ctx => new SendReminder { ... })
                    .Schedule(DailyReminder, ctx => new { ctx.Saga.CorrelationId }),
                elseBinder => elseBinder
                    .Publish(ctx => new ClaimExpired { ... })
                    .Finalize())
    );

COMMON MISTAKES

1. Not indexing the saga state table for long-running workflows. Thousands of saga instances can accumulate.
2. Not implementing expiration for abandoned sagas.
3. Not monitoring long-running saga instance counts.


==============================================================================

4.13 REAL-WORLD EXAMPLE: ORDER-PAYMENT-INVENTORY-SHIPPING
==============================================================================

ADVANCED LEVEL

COMPLETE SAGA IMPLEMENTATION

    public class OrderFulfillmentSaga : MassTransitStateMachine<OrderFulfillmentState>
    {
        // States
        public State PaymentPending { get; private set; }
        public State InventoryPending { get; private set; }
        public State ShippingPending { get; private set; }
        public State Completed { get; private set; }
        public State Compensating { get; private set; }
        public State Failed { get; private set; }

        // Events
        public Event<IOrderSubmitted> OrderSubmitted { get; private set; }
        public Event<IPaymentProcessed> PaymentProcessed { get; private set; }
        public Event<IPaymentFailed> PaymentFailed { get; private set; }
        public Event<IInventoryReserved> InventoryReserved { get; private set; }
        public Event<IInventoryReservationFailed> InventoryFailed { get; private set; }
        public Event<IShipmentCreated> ShipmentCreated { get; private set; }
        public Event<IShipmentFailed> ShipmentFailed { get; private set; }
        public Event<IRefundCompleted> RefundCompleted { get; private set; }
        public Event<IInventoryReleased> InventoryReleased { get; private set; }

        // Timeouts
        public Schedule<OrderFulfillmentState, IPaymentTimeout> PaymentTimeout { get; private set; }
        public Schedule<OrderFulfillmentState, IInventoryTimeout> InventoryTimeout { get; private set; }
        public Schedule<OrderFulfillmentState, IShippingTimeout> ShippingTimeout { get; private set; }

        public OrderFulfillmentSaga()
        {
            InstanceState(x => x.CurrentState);

            // Event correlation
            Event(() => OrderSubmitted, x =>
            {
                x.CorrelateById(ctx => ctx.Message.OrderId);
                x.InsertOnInitial = true;
            });
            Event(() => PaymentProcessed, x =>
                x.CorrelateById(ctx => ctx.Message.OrderId));
            Event(() => PaymentFailed, x =>
                x.CorrelateById(ctx => ctx.Message.OrderId));
            Event(() => InventoryReserved, x =>
                x.CorrelateById(ctx => ctx.Message.OrderId));
            Event(() => InventoryFailed, x =>
                x.CorrelateById(ctx => ctx.Message.OrderId));
            Event(() => ShipmentCreated, x =>
                x.CorrelateById(ctx => ctx.Message.OrderId));
            Event(() => ShipmentFailed, x =>
                x.CorrelateById(ctx => ctx.Message.OrderId));
            Event(() => RefundCompleted, x =>
                x.CorrelateById(ctx => ctx.Message.OrderId));
            Event(() => InventoryReleased, x =>
                x.CorrelateById(ctx => ctx.Message.OrderId));

            // Timeouts
            Schedule(() => PaymentTimeout, x => x.PaymentTimeoutTokenId,
                s => { s.Delay = TimeSpan.FromMinutes(30); });
            Schedule(() => InventoryTimeout, x => x.InventoryTimeoutTokenId,
                s => { s.Delay = TimeSpan.FromMinutes(10); });
            Schedule(() => ShippingTimeout, x => x.ShippingTimeoutTokenId,
                s => { s.Delay = TimeSpan.FromHours(2); });

            // === WORKFLOW ===

            Initially(
                When(OrderSubmitted)
                    .Then(ctx =>
                    {
                        ctx.Saga.OrderId = ctx.Message.OrderId;
                        ctx.Saga.CustomerId = ctx.Message.CustomerId;
                        ctx.Saga.TotalAmount = ctx.Message.TotalAmount;
                        ctx.Saga.Items = ctx.Message.Items;
                        ctx.Saga.SubmittedAt = DateTime.UtcNow;
                    })
                    .Send(new Uri("queue:process-payment"), ctx =>
                        new ProcessPayment
                        {
                            OrderId = ctx.Saga.OrderId,
                            Amount = ctx.Saga.TotalAmount,
                            CustomerId = ctx.Saga.CustomerId
                        })
                    .Schedule(PaymentTimeout, ctx =>
                        new PaymentTimeoutExpired { OrderId = ctx.Saga.OrderId })
                    .TransitionTo(PaymentPending)
            );

            // === PAYMENT PHASE ===

            During(PaymentPending,
                When(PaymentProcessed)
                    .Unschedule(PaymentTimeout)
                    .Then(ctx =>
                    {
                        ctx.Saga.PaymentTransactionId = ctx.Message.TransactionId;
                        ctx.Saga.PaymentCompletedAt = DateTime.UtcNow;
                    })
                    .Send(new Uri("queue:reserve-inventory"), ctx =>
                        new ReserveInventory
                        {
                            OrderId = ctx.Saga.OrderId,
                            Items = ctx.Saga.Items
                        })
                    .Schedule(InventoryTimeout, ctx =>
                        new InventoryTimeoutExpired { OrderId = ctx.Saga.OrderId })
                    .TransitionTo(InventoryPending),

                When(PaymentFailed)
                    .Unschedule(PaymentTimeout)
                    .Then(ctx => ctx.Saga.FailureReason = "Payment failed: " + ctx.Message.Reason)
                    .Publish(ctx => new OrderFailed
                    {
                        OrderId = ctx.Saga.OrderId,
                        Reason = ctx.Saga.FailureReason
                    })
                    .TransitionTo(Failed)
                    .Finalize(),

                When(PaymentTimeout.Received)
                    .Then(ctx => ctx.Saga.FailureReason = "Payment timed out")
                    .Publish(ctx => new OrderFailed
                    {
                        OrderId = ctx.Saga.OrderId,
                        Reason = "Payment timed out after 30 minutes"
                    })
                    .TransitionTo(Failed)
                    .Finalize()
            );

            // === INVENTORY PHASE ===

            During(InventoryPending,
                When(InventoryReserved)
                    .Unschedule(InventoryTimeout)
                    .Then(ctx => ctx.Saga.InventoryReservedAt = DateTime.UtcNow)
                    .Send(new Uri("queue:create-shipment"), ctx =>
                        new CreateShipment
                        {
                            OrderId = ctx.Saga.OrderId,
                            Items = ctx.Saga.Items,
                            ShippingAddress = ctx.Saga.ShippingAddress
                        })
                    .Schedule(ShippingTimeout, ctx =>
                        new ShippingTimeoutExpired { OrderId = ctx.Saga.OrderId })
                    .TransitionTo(ShippingPending),

                When(InventoryFailed)
                    .Unschedule(InventoryTimeout)
                    .Then(ctx => ctx.Saga.FailureReason = "Inventory reservation failed")
                    // Compensate: refund payment
                    .Send(new Uri("queue:refund-payment"), ctx =>
                        new RefundPayment
                        {
                            OrderId = ctx.Saga.OrderId,
                            TransactionId = ctx.Saga.PaymentTransactionId,
                            Amount = ctx.Saga.TotalAmount
                        })
                    .TransitionTo(Compensating),

                When(InventoryTimeout.Received)
                    .Then(ctx => ctx.Saga.FailureReason = "Inventory reservation timed out")
                    .Send(new Uri("queue:refund-payment"), ctx =>
                        new RefundPayment
                        {
                            OrderId = ctx.Saga.OrderId,
                            TransactionId = ctx.Saga.PaymentTransactionId,
                            Amount = ctx.Saga.TotalAmount
                        })
                    .TransitionTo(Compensating)
            );

            // === SHIPPING PHASE ===

            During(ShippingPending,
                When(ShipmentCreated)
                    .Unschedule(ShippingTimeout)
                    .Then(ctx =>
                    {
                        ctx.Saga.TrackingNumber = ctx.Message.TrackingNumber;
                        ctx.Saga.CompletedAt = DateTime.UtcNow;
                    })
                    .Publish(ctx => new OrderCompleted
                    {
                        OrderId = ctx.Saga.OrderId,
                        TrackingNumber = ctx.Saga.TrackingNumber
                    })
                    .TransitionTo(Completed)
                    .Finalize(),

                When(ShipmentFailed)
                    .Unschedule(ShippingTimeout)
                    .Then(ctx => ctx.Saga.FailureReason = "Shipment creation failed")
                    // Compensate: release inventory and refund
                    .Send(new Uri("queue:release-inventory"), ctx =>
                        new ReleaseInventory
                        {
                            OrderId = ctx.Saga.OrderId,
                            Items = ctx.Saga.Items
                        })
                    .TransitionTo(Compensating),

                When(ShippingTimeout.Received)
                    .Then(ctx => ctx.Saga.FailureReason = "Shipping timed out")
                    .Send(new Uri("queue:release-inventory"), ctx =>
                        new ReleaseInventory
                        {
                            OrderId = ctx.Saga.OrderId,
                            Items = ctx.Saga.Items
                        })
                    .TransitionTo(Compensating)
            );

            // === COMPENSATION PHASE ===

            During(Compensating,
                When(InventoryReleased)
                    .Send(new Uri("queue:refund-payment"), ctx =>
                        new RefundPayment
                        {
                            OrderId = ctx.Saga.OrderId,
                            TransactionId = ctx.Saga.PaymentTransactionId,
                            Amount = ctx.Saga.TotalAmount
                        }),

                When(RefundCompleted)
                    .Publish(ctx => new OrderCancelled
                    {
                        OrderId = ctx.Saga.OrderId,
                        Reason = ctx.Saga.FailureReason
                    })
                    .TransitionTo(Failed)
                    .Finalize()
            );

            // Set final state behavior
            SetCompletedWhenFinalized();
        }
    }


==============================================================================

4.14 FAILURE CASE BREAKDOWN
==============================================================================

CASE 1: Payment fails immediately
    OrderSubmitted -> PaymentPending
    PaymentFailed received -> Failed (finalized)
    No compensation needed because no steps succeeded.

CASE 2: Payment succeeds but inventory fails
    OrderSubmitted -> PaymentPending
    PaymentProcessed -> InventoryPending
    InventoryFailed -> Compensating
    RefundPayment sent -> RefundCompleted received -> Failed (finalized)
    Compensation: Payment refunded.

CASE 3: Payment and inventory succeed but shipping fails
    OrderSubmitted -> PaymentPending
    PaymentProcessed -> InventoryPending
    InventoryReserved -> ShippingPending
    ShipmentFailed -> Compensating
    ReleaseInventory sent -> InventoryReleased
    RefundPayment sent -> RefundCompleted -> Failed (finalized)
    Compensation: Inventory released AND payment refunded.

CASE 4: Payment times out
    OrderSubmitted -> PaymentPending
    30 minutes pass -> PaymentTimeout received -> Failed (finalized)
    No compensation needed.

CASE 5: Compensation itself fails (refund fails)
    Compensating state, RefundPayment sent
    RefundFailed received -> ManualReview state
    Alert operations team for manual intervention.


==============================================================================

4.15 COMPENSATION FLOW
==============================================================================

The compensation flow follows reverse order of the original workflow:

Original: Payment -> Inventory -> Shipping
Compensation: Shipping Cancel -> Inventory Release -> Payment Refund

Each compensation step is itself a message, handled by the respective service. The saga tracks which compensations are needed based on which steps completed.

KEY PRINCIPLE: Only compensate what was actually done. If the saga failed at inventory (payment succeeded but inventory did not), only compensation needed is payment refund. Inventory was never reserved, so no release is needed.

The saga state tracks which steps completed:
    ctx.Saga.PaymentCompleted = true;
    ctx.Saga.InventoryReserved = true;

Compensation logic checks these flags:
    If (InventoryReserved) -> ReleaseInventory
    If (PaymentCompleted) -> RefundPayment


==============================================================================

4.16 OBSERVABILITY CHALLENGES
==============================================================================

CHALLENGES

1. Saga flow spans multiple services and time. Correlating logs across services requires consistent ConversationId and CorrelationId propagation.

2. State transitions happen asynchronously. You cannot watch the saga progress in real-time without dedicated monitoring.

3. Timeout events may arrive after the saga has already transitioned. These "stale" timeouts must be handled gracefully.

4. Debugging a stuck saga requires querying the saga state database, checking error queues for related messages, verifying the scheduler for pending timeouts, and checking downstream service logs.

MONITORING STRATEGIES

1. Log every state transition with structured data:
    WhenEnterAny(binder => binder
        .Then(ctx => _logger.LogInformation(
            "Saga {SagaId} transitioned to {State}",
            ctx.Saga.CorrelationId, ctx.Saga.CurrentState)));

2. Dashboard showing saga instance counts by state.

3. Alerts for sagas stuck in non-terminal states beyond expected durations.

4. Metrics on saga completion time, compensation rates, and timeout rates.

5. Distributed tracing with OpenTelemetry showing the saga as a parent span with child spans for each step.


==============================================================================
END OF SECTION 4
==============================================================================
