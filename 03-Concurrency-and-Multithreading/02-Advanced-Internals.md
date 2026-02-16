INTERVIEW PREP - PART 2
TOPIC: CONCURRENCY AND MULTITHREADING IN .NET
LEVEL: SENIOR .NET DEVELOPER (6 YEARS EXPERIENCE)

================================================================================
SECTION 3: ADVANCED
================================================================================


Q12: Explain System.Threading.Channels in .NET. How do they differ from BlockingCollection and when should you choose Channels?

Answer:

System.Threading.Channels is a high-performance, async-first producer-consumer library introduced in .NET Core 3.0. It provides a way for one or more producers to write data that is consumed by one or more readers, with built-in backpressure support.

Two channel types:

Channel.CreateUnbounded<T>():
No capacity limit. WriteAsync never blocks (unless the channel is completed). Writers are always accepted. Risk: if consumers are slower than producers, memory grows unbounded. Use when you trust the producer rate will not exceed consumer capacity over time, or when you need maximum throughput and can tolerate memory spikes.

Channel.CreateBounded<T>(capacity):
Fixed capacity. When full, WriteAsync waits (applies backpressure). Supports configurable full mode behavior:
- BoundedChannelFullMode.Wait (default) - writer waits until space is available.
- BoundedChannelFullMode.DropNewest - drops the newest item in the channel.
- BoundedChannelFullMode.DropOldest - drops the oldest item.
- BoundedChannelFullMode.DropWrite - drops the item being written.

The drop modes are useful for telemetry/logging where losing some data is acceptable but blocking producers is not.

Key API:

    var channel = Channel.CreateBounded<WorkItem>(new BoundedChannelOptions(100)
    {
        SingleWriter = false,
        SingleReader = true,
        FullMode = BoundedChannelFullMode.Wait
    });

    // Producer
    await channel.Writer.WriteAsync(item, cancellationToken);
    // Or try-write for non-blocking
    bool written = channel.Writer.TryWrite(item);

    // Consumer
    await foreach (var item in channel.Reader.ReadAllAsync(cancellationToken))
    {
        await ProcessAsync(item);
    }

    // Signal completion
    channel.Writer.Complete();

How Channels differ from BlockingCollection:

1. BlockingCollection uses synchronous blocking (Thread.Sleep-style waits). Channels use async await with ValueTask, so waiting does not consume a thread pool thread.

2. BlockingCollection is built on top of ConcurrentQueue by default and uses ManualResetEventSlim for signaling. Channels use a custom internal queue optimized for single-reader or single-writer scenarios with lock-free paths.

3. Channels have SingleWriter and SingleReader optimization hints. When set to true, the channel skips certain synchronization steps, providing significant performance gains.

4. Channels support IAsyncEnumerable via ReadAllAsync, integrating cleanly with await foreach.

5. Channels provide TryWrite/TryRead for non-blocking patterns without exceptions.

Performance comparison:
Channels are significantly faster than BlockingCollection in high-throughput scenarios. Benchmarks show 3-10x throughput improvement for bounded channels with SingleReader=true. The async nature also means you do not waste thread pool threads waiting for items.

When to choose Channels:
- New code should always prefer Channels over BlockingCollection.
- Background task processing in ASP.NET Core.
- In-process message passing between pipeline stages.
- Implementing backpressure in data processing pipelines.
- Any producer-consumer pattern in async code.

When BlockingCollection might still be used:
- Legacy code that predates Channels.
- Pure synchronous code where you explicitly want to block a dedicated thread.

Internal workings:
Bounded channels maintain a Deque internally. When SingleReader is true, the reader path avoids locking by using an async operation that is completed via a continuation. When both SingleWriter and SingleReader are true, the channel approaches lock-free performance for the common case. The internal implementation uses pooled async operations to minimize garbage collection pressure.

Common mistakes:
1. Not calling Writer.Complete() when the producer is done. The consumer's ReadAllAsync will wait forever.
2. Using unbounded channels without considering memory pressure.
3. Not passing CancellationToken to WriteAsync/ReadAllAsync. Without cancellation, shutdown is difficult.
4. Creating a new channel for every request instead of reusing a long-lived channel.
5. Not setting SingleReader/SingleWriter hints when the scenario allows them.

Follow-up questions:
- How would you implement a background task queue in ASP.NET Core using Channels?
- How do Channels compare to message brokers like RabbitMQ?
- Can you have multiple consumers on a bounded channel?

Performance considerations:
For maximum throughput, set SingleReader and SingleWriter to true when applicable. A bounded channel with capacity matching your processing pipeline's natural batch size performs best. Monitor the channel's Reader.Count (available via reflection or custom metrics) to detect backpressure buildup.


Q13: Explain async locking patterns. How do you synchronize access to a shared resource in async code?

Answer:

You cannot use the lock keyword with async code because the C# compiler disallows await inside a lock block. This is by design: lock is tied to thread identity (the same thread must enter and exit), but async continuations may run on different threads.

Solution 1: SemaphoreSlim(1, 1)
This is the standard approach for async mutual exclusion:

    private readonly SemaphoreSlim _lock = new SemaphoreSlim(1, 1);

    public async Task UpdateAsync()
    {
        await _lock.WaitAsync();
        try
        {
            await _database.SaveChangesAsync();
        }
        finally
        {
            _lock.Release();
        }
    }

Key behaviors:
- WaitAsync does not consume a thread while waiting. It returns an incomplete Task that completes when the semaphore is available.
- The acquiring and releasing thread can be different (unlike Monitor/lock).
- Non-reentrant. If the same async flow calls WaitAsync twice, it deadlocks because SemaphoreSlim does not track async flow identity.

Solution 2: Nito.AsyncEx library by Stephen Cleary
Provides AsyncLock, AsyncAutoResetEvent, AsyncManualResetEvent, AsyncCountdownEvent, AsyncSemaphore, and AsyncReaderWriterLock.

    private readonly AsyncLock _lock = new AsyncLock();

    public async Task UpdateAsync()
    {
        using (await _lock.LockAsync())
        {
            await _database.SaveChangesAsync();
        }
    }

AsyncLock is cleaner syntax and is reentrant-aware (it uses the async call context to detect reentrancy).

Solution 3: Keyed locking (per-entity locking)
When you need to lock per entity (e.g., per user, per order) rather than globally:

    private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new();

    public async Task ProcessOrderAsync(string orderId)
    {
        var semaphore = _locks.GetOrAdd(orderId, _ => new SemaphoreSlim(1, 1));
        await semaphore.WaitAsync();
        try
        {
            await DoWorkAsync(orderId);
        }
        finally
        {
            semaphore.Release();
        }
    }

Problem: SemaphoreSlim instances accumulate forever. You need a cleanup strategy: use a wrapper with reference counting, or use Nito.AsyncEx's AsyncKeyedLock, or use the Microsoft.Extensions.Caching.Memory IMemoryCache with sliding expiration.

In .NET 7+, there is a built-in approach: use the new Lock class (System.Threading.Lock in .NET 9) but it still does not support async. The community library Keyed.Semaphores or AsyncKeyedLock solves this cleanly.

Non-reentrant nature of SemaphoreSlim:
This is a critical difference from lock. Consider:

    async Task OuterAsync()
    {
        await _semaphore.WaitAsync(); // Acquired
        await InnerAsync();           // Deadlocks here
        _semaphore.Release();
    }

    async Task InnerAsync()
    {
        await _semaphore.WaitAsync(); // Waits forever - same logical flow, different thread
        _semaphore.Release();
    }

The solution: restructure to avoid reentrancy, or use AsyncLock from Nito.AsyncEx which supports reentrancy by tracking the async flow.

Common mistakes:
1. Using lock in async code by wrapping synchronous waits inside it. This leads to thread pool starvation.
2. Not handling reentrancy. SemaphoreSlim deadlocks on reentrant calls.
3. Creating per-request SemaphoreSlim instances. This provides no synchronization because each request gets its own semaphore.
4. Not disposing SemaphoreSlim instances that are removed from a keyed dictionary.
5. Using global async locks where per-entity locks would suffice, creating a bottleneck.

Follow-up questions:
- How would you implement a distributed async lock?
- What is AsyncLocal and how does it help with context in async code?
- How does the new .NET 9 Lock type work?


Q14: Explain immutability as a concurrency strategy. How do you implement immutable patterns in .NET for thread safety?

Answer:

Immutability eliminates the root cause of most concurrency bugs: shared mutable state. If an object cannot change after construction, any number of threads can read it safely without synchronization. There is no need for locks, volatile, or Interlocked on immutable objects.

Approaches to immutability in .NET:

1. Readonly records and record structs:
    public record UserState(string Name, int Age, ImmutableList<string> Roles);

Records are not automatically deeply immutable. If a property is a mutable List<string>, the record is not truly immutable. Use ImmutableList, ImmutableArray, ImmutableDictionary from System.Collections.Immutable.

2. Init-only properties (C# 9+):
    public class Config
    {
        public string ConnectionString { get; init; }
        public int Timeout { get; init; }
    }

This prevents mutation after construction at the compiler level but does not prevent reflection-based mutation.

3. Readonly structs:
    public readonly struct Point(double X, double Y);

The readonly modifier on a struct ensures that no instance method can modify any field (the compiler enforces defensive copies if necessary).

4. System.Collections.Immutable:
ImmutableList<T>, ImmutableDictionary<TKey, TValue>, ImmutableArray<T>, ImmutableStack<T>, ImmutableQueue<T>, ImmutableHashSet<T>, ImmutableSortedSet<T>.

These collections use structural sharing (persistent data structures). When you "add" to an ImmutableList, a new list is created that shares most of its internal tree structure with the original. This makes "modifications" O(log n) rather than O(n).

Thread-safe state updates with immutability:
The pattern is: create a new immutable state, then atomically swap the reference.

    private ImmutableList<Order> _orders = ImmutableList<Order>.Empty;

    public void AddOrder(Order order)
    {
        ImmutableList<Order> original, updated;
        do
        {
            original = _orders;
            updated = original.Add(order);
        } while (Interlocked.CompareExchange(ref _orders, updated, original) != original);
    }

This is a lock-free update using compare-and-swap. Readers always see a consistent snapshot. No reader ever encounters a partially modified state.

For simpler cases (rare writes, frequent reads):

    private volatile ImmutableDictionary<string, Config> _configs =
        ImmutableDictionary<string, Config>.Empty;

    // Writer (only one writer at a time, guaranteed by design)
    _configs = _configs.SetItem(key, newConfig);

    // Reader (no lock needed)
    if (_configs.TryGetValue(key, out var config)) { ... }

If there can be multiple writers, you need the CAS loop or a lock around the write.

Trade-offs:
1. Memory allocation: every "mutation" creates new objects. For high-frequency updates with large objects, this creates GC pressure.
2. Performance: ImmutableDictionary is slower than ConcurrentDictionary for frequent mutations. ImmutableDictionary has O(log n) operations while ConcurrentDictionary has O(1) amortized.
3. Simplicity: immutable patterns are dramatically simpler to reason about. No lock ordering, no deadlocks, no race conditions on reads.

When to use immutability:
- Configuration that is loaded once and read many times.
- State that changes infrequently but is read on every request.
- Event sourcing and CQRS where state is rebuilt from events.
- Functional pipeline processing where each stage transforms data without side effects.

When NOT to use immutability:
- High-frequency counter updates (use Interlocked).
- Large mutable state with frequent small changes (the copy overhead is too high).
- Collections that grow unboundedly (GC pressure from structural sharing overhead).

Common mistakes:
1. Declaring a record with mutable collection properties and assuming it is immutable.
2. Using ImmutableList.Add in a loop without understanding that each Add creates a new list. Use ImmutableList.CreateBuilder for batch operations.
3. Not using Interlocked.Exchange or CompareExchange when swapping references. A simple assignment is not atomic for the read-modify-swap pattern (it is atomic for the write itself on reference types, but the read-modify-write sequence is not).

Follow-up questions:
- What is structural sharing in immutable collections?
- How does Frozen collections (FrozenDictionary, FrozenSet in .NET 8) differ from immutable collections?
- What is the Builder pattern in immutable collections?


Q15: Explain background processing patterns in ASP.NET Core. What are the approaches and their trade-offs?

Answer:

Background processing in ASP.NET Core handles work outside the request-response lifecycle. This includes periodic tasks, queue processing, event handling, and long-running computations.

Pattern 1: IHostedService / BackgroundService

BackgroundService is the base class for long-running background tasks. It implements IHostedService with a single abstract method ExecuteAsync.

    public class OrderProcessingService : BackgroundService
    {
        private readonly Channel<Order> _channel;

        public OrderProcessingService(Channel<Order> channel)
        {
            _channel = channel;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await foreach (var order in _channel.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await ProcessOrderAsync(order);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to process order {OrderId}", order.Id);
                    // Do NOT rethrow - it would stop the entire service
                }
            }
        }
    }

Registration: services.AddHostedService<OrderProcessingService>();

Critical behaviors:
- ExecuteAsync runs for the lifetime of the application. If it throws an unhandled exception, the host shuts down (in .NET 6+, this behavior is configurable via HostOptions.BackgroundServiceExceptionBehavior).
- The CancellationToken is triggered during graceful shutdown. You have HostOptions.ShutdownTimeout (default 5 seconds) to complete. After that, the process is killed.
- Hosted services start in registration order. In .NET 8+, you can use services.AddHostedService with keyed services for ordering.
- DI scoping: BackgroundService is a Singleton. To use Scoped services, inject IServiceScopeFactory and create a scope:

    using var scope = _scopeFactory.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

Pattern 2: Periodic timer-based background service

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await DoPeriodicWorkAsync();
        }
    }

PeriodicTimer (introduced in .NET 6) is superior to Task.Delay in a loop because it accounts for the execution time of the work. If the work takes 2 minutes and the interval is 5 minutes, the next tick fires 3 minutes after the work completes. Task.Delay would always add 5 minutes regardless.

Pattern 3: Queue-based with Channel<T>

As shown above: controllers or services enqueue work via Channel.Writer, and a BackgroundService dequeues via Channel.Reader. This decouples request handling from processing and allows the API to respond quickly.

Request handler side:
    [HttpPost]
    public async Task<IActionResult> SubmitOrder(OrderRequest request)
    {
        var order = CreateOrder(request);
        await _channel.Writer.WriteAsync(order);
        return Accepted(new { order.Id });
    }

Pattern 4: QueueBackgroundWorkItem (for fire-and-forget work items)

Implement a background task queue:

    public interface IBackgroundTaskQueue
    {
        ValueTask QueueBackgroundWorkItemAsync(Func<CancellationToken, ValueTask> workItem);
        ValueTask<Func<CancellationToken, ValueTask>> DequeueAsync(CancellationToken ct);
    }

    public class BackgroundTaskQueue : IBackgroundTaskQueue
    {
        private readonly Channel<Func<CancellationToken, ValueTask>> _queue;

        public BackgroundTaskQueue(int capacity)
        {
            _queue = Channel.CreateBounded<Func<CancellationToken, ValueTask>>(capacity);
        }

        public async ValueTask QueueBackgroundWorkItemAsync(
            Func<CancellationToken, ValueTask> workItem)
        {
            await _queue.Writer.WriteAsync(workItem);
        }

        public async ValueTask<Func<CancellationToken, ValueTask>> DequeueAsync(
            CancellationToken ct)
        {
            return await _queue.Reader.ReadAsync(ct);
        }
    }

Pattern 5: External job systems for reliable processing

For work that must survive process restarts, use an external system:
- Hangfire - persists jobs to a database (SQL Server, Redis, etc.). Provides delayed execution, recurring jobs, and a monitoring dashboard.
- Quartz.NET - cron-based scheduling with clustering support.
- Message brokers (RabbitMQ with MassTransit, Azure Service Bus) - for distributed, reliable processing with retry and dead-letter queues.

Trade-offs comparison:

BackgroundService with Channel:
- Pros: simple, no external dependencies, low latency.
- Cons: work is lost if the process crashes, no persistence.

Hangfire:
- Pros: persistent, retries, dashboard, delayed execution.
- Cons: database dependency, overhead, not real-time.

Message broker (RabbitMQ/MassTransit):
- Pros: distributed, persistent, retry with backoff, dead-letter, multiple consumers.
- Cons: infrastructure complexity, serialization overhead, eventual consistency.

Common mistakes:
1. Not handling exceptions inside ExecuteAsync. An unhandled exception kills the hosted service (and potentially the host).
2. Using Task.Run or ThreadPool.QueueUserWorkItem for background work. These are not tracked by the host and may be terminated abruptly during shutdown.
3. Injecting Scoped services directly into BackgroundService constructor (Singleton lifetime). This causes a captive dependency that uses a disposed scope.
4. Not implementing graceful shutdown. Long-running tasks should check the CancellationToken frequently.
5. Processing work inline in the request handler when it should be offloaded. Sending an email or generating a PDF should not block the API response.

Follow-up questions:
- How do you handle poison messages in a background queue?
- How would you scale background processing to multiple instances?
- What is the difference between IHostedService and BackgroundService?
- How do you monitor the health of a background service?


Q16: Explain the SpinLock and SpinWait types. When are they appropriate?

Answer:

SpinLock is a low-level mutual exclusion primitive that busy-waits (spins) instead of blocking the thread. SpinWait is a helper struct that implements an efficient spinning strategy.

SpinLock:
Instead of putting the thread to sleep when the lock is contended (like Monitor does), SpinLock keeps the thread running in a tight loop, repeatedly checking if the lock is available. This avoids the overhead of context switching (which can cost 5,000-15,000 CPU cycles on modern hardware).

    private SpinLock _spinLock = new SpinLock();

    public void UpdateCounter()
    {
        bool lockTaken = false;
        try
        {
            _spinLock.Enter(ref lockTaken);
            _counter++;
        }
        finally
        {
            if (lockTaken)
                _spinLock.Exit();
        }
    }

IMPORTANT: SpinLock is a struct. Do NOT copy it (passing by value creates a new independent lock). Always use it via ref or as a field. Never make it readonly (the readonly modifier causes the compiler to create defensive copies).

SpinWait:
A smarter spinning strategy. It starts with busy-spinning (Thread.SpinWait), then yields the thread (Thread.Yield), and finally sleeps briefly (Thread.Sleep(1)). This adaptive strategy prevents wasting CPU when the expected short wait turns into a long wait.

    SpinWait spinner = default;
    while (!_condition)
    {
        spinner.SpinOnce();
    }

SpinWait.SpinUntil is a convenience method:
    SpinWait.SpinUntil(() => _condition, timeout);

When SpinLock is appropriate:
- Critical sections that execute in nanoseconds to low microseconds.
- Lock hold times shorter than a context switch (~5000 cycles).
- High-frequency operations on data structures accessed from multiple cores.
- Kernel/driver-level code (less common in application code).

When SpinLock is NOT appropriate:
- Any I/O operation inside the lock (waiting for I/O while spinning wastes the entire CPU core).
- Lock held for more than a few microseconds.
- Single-core machines (spinning on a single core is always counterproductive because the thread holding the lock cannot make progress while the spinner consumes the CPU).
- Code that may call back into unknown user code (which might take an unpredictable amount of time).

The .NET runtime internally uses SpinLock and SpinWait extensively in the ThreadPool, ConcurrentQueue, and other concurrent primitives.

Common mistakes:
1. Making SpinLock a readonly field. Defensive copies break the synchronization.
2. Using SpinLock for any non-trivial critical section. If the work is more than a few dozen instructions, use Monitor.
3. Not implementing the try/finally pattern with the lockTaken ref parameter.
4. Spinning in user-mode code without understanding the CPU cost. A single spinning thread consumes an entire core at 100%.

Follow-up questions:
- How does the .NET ThreadPool use SpinWait internally?
- What is the Two-Phase Wait protocol that Monitor uses?
- When would you use SpinLock over Interlocked?


Q17: What is AsyncLocal and how does it differ from ThreadLocal? When do you use each?

Answer:

ThreadLocal<T> provides thread-specific storage. Each thread that accesses a ThreadLocal variable gets its own independent copy. The value follows the thread, not the logical operation. This is problematic with async/await because a single logical operation may execute across multiple threads.

AsyncLocal<T> provides storage that flows with the asynchronous execution context (ExecutionContext). The value follows the logical async flow, not the physical thread. When a Task is awaited and resumes on a different thread, AsyncLocal values are still available.

Key difference:
    private static ThreadLocal<string> _threadLocal = new(() => "thread-default");
    private static AsyncLocal<string> _asyncLocal = new();

    async Task DemoAsync()
    {
        _threadLocal.Value = "hello";
        _asyncLocal.Value = "hello";

        await Task.Delay(100); // May resume on a different thread

        // _threadLocal.Value may now be "thread-default" (different thread)
        // _asyncLocal.Value is still "hello" (flows with async context)
    }

How AsyncLocal works internally:
AsyncLocal stores its value in the ExecutionContext, which is captured and restored across await points. The ExecutionContext uses copy-on-write semantics. When you set a new value on AsyncLocal, a new ExecutionContext is created for the current flow. This means changes in a child async flow do not propagate back to the parent.

    _asyncLocal.Value = "parent";
    await Task.Run(() =>
    {
        // _asyncLocal.Value is "parent" (inherited)
        _asyncLocal.Value = "child";
        // _asyncLocal.Value is "child" in this context
    });
    // _asyncLocal.Value is still "parent" (copy-on-write)

Real-world usage of AsyncLocal:
1. HttpContext access in ASP.NET Core: IHttpContextAccessor stores HttpContext in an AsyncLocal.
2. Distributed tracing: Activity (System.Diagnostics.Activity) flows trace context via AsyncLocal.
3. Ambient transaction scopes.
4. Correlation IDs for logging that need to flow through async call chains.
5. Custom "scoped" ambient state in libraries that need to flow context without passing parameters.

When to use ThreadLocal:
- Performance-critical object pools where each thread maintains its own pool. Example: StringBuilder pooling, buffer pooling.
- Performance counters per thread that are aggregated periodically.
- Random number generators (pre-.NET 6, before Random.Shared existed).
- Any scenario where you explicitly want per-thread storage and async flow does not apply.

When to use AsyncLocal:
- Any scenario where you need ambient context in async code.
- Logging correlation IDs.
- User identity or tenant context flowing through service layers.
- Custom diagnostic contexts.

Common mistakes:
1. Using ThreadLocal for logging context in async ASP.NET Core applications. The context is lost after the first await.
2. Assuming AsyncLocal changes in child tasks propagate to the parent. They do not (copy-on-write).
3. Storing disposable resources in AsyncLocal without cleanup. There is no automatic disposal mechanism.
4. Not understanding that AsyncLocal has overhead. Each set creates a new ExecutionContext. In extremely hot paths (millions of operations per second), this can cause GC pressure.

Follow-up questions:
- How does IHttpContextAccessor use AsyncLocal?
- What is ExecutionContext and how does it flow?
- What is the performance impact of AsyncLocal on highly concurrent workloads?
- How does Activity (distributed tracing) use AsyncLocal?

Performance considerations:
AsyncLocal has higher overhead than ThreadLocal due to ExecutionContext copying. For simple reference reads, ThreadLocal is essentially free (just an array indexed by thread ID). AsyncLocal requires traversing the ExecutionContext chain. For most application code, this overhead is negligible. For library code in hot paths, measure before committing to AsyncLocal.


Q18: Explain the producer-consumer pattern in .NET. What are the implementation options and trade-offs?

Answer:

The producer-consumer pattern decouples data production from consumption using a shared buffer. Producers add data to the buffer. Consumers process data from the buffer. This decoupling enables:
- Different production and consumption rates.
- Multiple producers and/or multiple consumers.
- Backpressure when the buffer is full.
- Independent scaling of producers and consumers.

Implementation 1: Channel<T> (recommended for new code)

    var channel = Channel.CreateBounded<WorkItem>(new BoundedChannelOptions(1000)
    {
        SingleWriter = false,
        SingleReader = false,
        FullMode = BoundedChannelFullMode.Wait
    });

    // Multiple producers
    async Task ProduceAsync(ChannelWriter<WorkItem> writer)
    {
        await writer.WriteAsync(new WorkItem(...));
    }

    // Multiple consumers
    async Task ConsumeAsync(ChannelReader<WorkItem> reader, CancellationToken ct)
    {
        await foreach (var item in reader.ReadAllAsync(ct))
        {
            await ProcessAsync(item);
        }
    }

Best for: async code, ASP.NET Core background services, high-throughput in-process pipelines.

Implementation 2: BlockingCollection<T>

    var collection = new BlockingCollection<WorkItem>(boundedCapacity: 1000);

    // Producer (blocking)
    collection.Add(item);

    // Consumer (blocking enumeration)
    foreach (var item in collection.GetConsumingEnumerable(ct))
    {
        Process(item);
    }

    // Signal completion
    collection.CompleteAdding();

Best for: dedicated threads doing synchronous work, legacy code.

Implementation 3: TPL Dataflow ActionBlock

    var block = new ActionBlock<WorkItem>(
        async item => await ProcessAsync(item),
        new ExecutionDataflowBlockOptions
        {
            MaxDegreeOfParallelism = 4,
            BoundedCapacity = 100,
            CancellationToken = ct
        });

    await block.SendAsync(item);
    block.Complete();
    await block.Completion;

Best for: parallel processing of items with built-in concurrency control. Also supports linking blocks into pipelines (TransformBlock -> ActionBlock).

Implementation 4: Reactive Extensions (Rx)

    var subject = new Subject<WorkItem>();
    subject
        .Buffer(TimeSpan.FromSeconds(1), 100)
        .Subscribe(batch => ProcessBatch(batch));

Best for: time-based or count-based batching, complex event processing, windowing.

Trade-offs:

Channel<T>:
- Throughput: very high (millions of items/sec for unbounded, hundreds of thousands for bounded).
- Complexity: low.
- Features: backpressure, cancellation, async enumeration.
- Limitation: in-process only, no persistence.

BlockingCollection<T>:
- Throughput: moderate.
- Complexity: low.
- Features: bounded capacity, multiple underlying collections.
- Limitation: synchronous blocking, no async support.

TPL Dataflow:
- Throughput: high.
- Complexity: medium.
- Features: parallel processing, pipeline linking, batching, broadcasting.
- Limitation: more complex API, less intuitive for simple scenarios.

Common production patterns:

Fan-out: one producer, multiple consumers. Each consumer gets a different item (load distribution). Use a single Channel with multiple reader tasks.

Fan-in: multiple producers, one consumer. Multiple data sources feed into a single processing pipeline. Use a single Channel with multiple writer tasks.

Pipeline: output of one stage feeds into the next. Chain multiple Channels or use TPL Dataflow's TransformBlock.Linked to.

Common mistakes:
1. Using unbounded buffers without monitoring. Memory can grow until the process is OOM-killed.
2. Not implementing proper shutdown. Producers must signal completion, and consumers must drain remaining items.
3. Processing items one-at-a-time when batch processing is more efficient (database bulk inserts, batch API calls).
4. Not handling item processing failures. Failed items should be retried, sent to a dead-letter queue, or logged.

Follow-up questions:
- How would you implement a producer-consumer with guaranteed at-least-once processing?
- How does backpressure propagate through a multi-stage pipeline?
- What is the difference between fan-out and competing consumers?
