INTERVIEW PREP - PART 3
TOPIC: CONCURRENCY AND MULTITHREADING IN .NET
LEVEL: SENIOR .NET DEVELOPER (6 YEARS EXPERIENCE)

================================================================================
SECTION 4: SCENARIO-BASED QUESTIONS
================================================================================


Q19: You have a REST API endpoint that receives orders. Each order triggers: email notification, inventory update, and audit log entry. Currently all three happen synchronously in the request pipeline, and response times are 2-3 seconds. How would you redesign this?

Answer:

The core problem is synchronous, sequential execution of I/O-bound work that does not need to block the API response. The user only needs confirmation that the order was received, not that all downstream effects completed.

Step 1: Return immediately after persisting the order.
Save the order to the database within the request. Return HTTP 202 Accepted immediately. This brings response time down to the database round-trip only (typically 5-50ms).

Step 2: Offload side effects to a background processor using Channel<T>.

In the request handler:
    await _orderChannel.Writer.WriteAsync(new OrderEvent(orderId, orderData));
    return Accepted(new { orderId });

In a BackgroundService:
    await foreach (var evt in _orderChannel.Reader.ReadAllAsync(ct))
    {
        var tasks = new[]
        {
            SendEmailAsync(evt),
            UpdateInventoryAsync(evt),
            WriteAuditLogAsync(evt)
        };
        var results = await Task.WhenAll(tasks);
        // Handle individual failures
    }

Step 3: Handle failures for each side effect independently.
Email failure should not block inventory. Inventory failure should not block audit. Use individual try-catch blocks or a resilience library like Polly for retries.

Step 4: If reliability requirements are stricter (email must eventually be sent even if the process crashes), use a message broker (RabbitMQ/MassTransit) with persistent messages instead of an in-process Channel.

Step 5: Consider separate consumers for each side effect. This allows independent scaling and independent failure handling (e.g., email service is slow but inventory updates are fast).

Architecture evolution:
- v1: In-process Channel with BackgroundService (simple, no infra dependency).
- v2: Outbox pattern with database polling (survives process crashes).
- v3: Full message broker with individual consumers per side effect (distributed, scalable).

What the interviewer is evaluating:
- Understanding of decoupling request handling from processing.
- Knowledge of backpressure and bounded channels.
- Failure handling strategy for each independent side effect.
- Ability to articulate trade-offs between simplicity and reliability.

Follow-up questions:
- What happens if the process crashes between saving the order and writing to the channel?
- How do you handle duplicate processing (at-least-once delivery)?
- How would you add monitoring to detect if the background queue is backing up?


Q20: Your application has a Singleton service that caches user sessions in a Dictionary<string, UserSession>. Users report intermittent crashes in production. What is happening and how do you fix it?

Answer:

Dictionary<string, UserSession> is not thread-safe. In ASP.NET Core, a Singleton service is shared across all requests, which execute concurrently on different thread pool threads.

What is happening internally:
Dictionary uses a hash table with arrays of buckets and entries. When two threads simultaneously trigger a resize operation (when the load factor exceeds the threshold), the internal arrays can be corrupted. Specifically:
- A thread may follow a corrupted hash chain and enter an infinite loop, causing 100% CPU on one core and a hung request.
- A thread may read a partially written entry, getting a null reference where it expected a value, causing NullReferenceException.
- A thread may read an entry that was moved during resize but not yet updated, getting stale data.

The crashes are intermittent because they depend on exact timing of concurrent operations. This makes them nearly impossible to reproduce in development or testing.

How to diagnose:
1. CPU profiling or thread dumps showing threads stuck inside Dictionary methods (FindEntry, Insert, Resize).
2. NullReferenceExceptions with stack traces pointing inside Dictionary internals.
3. High CPU usage on a single core while other cores are idle (infinite loop in hash chain).

Fix options in order of preference:

Option 1: Use ConcurrentDictionary<string, UserSession>.
Drop-in replacement for most read/write patterns. Fine-grained locking with lock stripes. Concurrent reads are lock-free.

Option 2: Use IMemoryCache with expiration.
Better abstraction for caching. Supports size limits, expiration policies, and eviction callbacks. Thread-safe internally.

Option 3: ImmutableDictionary with Interlocked.Exchange.
Works well if updates are infrequent. Readers are completely lock-free.

Option 4: Protect the Dictionary with ReaderWriterLockSlim.
Use if you need exact control and the read-to-write ratio is very high (99% reads).

What NOT to do:
- Do NOT wrap every Dictionary access in lock(_dictionary). While this fixes the crashes, it serializes all request processing through this lock, creating a massive bottleneck.
- Do NOT make the Dictionary field volatile thinking that fixes thread safety. Volatile only affects the reference read/write, not the internal state mutations.

What the interviewer is evaluating:
- Ability to diagnose symptoms of thread safety violations.
- Understanding of why Dictionary is not thread-safe internally.
- Knowledge of appropriate replacement data structures.
- Understanding of the trade-offs between different solutions.


Q21: You are building a rate limiter that allows 100 requests per second per API key. How would you implement this in a thread-safe manner for a single-instance ASP.NET Core application?

Answer:

Approach: Sliding window fixed counter using ConcurrentDictionary and Interlocked.

Data structure:
    public class RateLimitEntry
    {
        public long WindowStart;  // Ticks
        public int Count;
    }

    private readonly ConcurrentDictionary<string, RateLimitEntry> _limits = new();

For each request:
    public bool IsAllowed(string apiKey)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var entry = _limits.GetOrAdd(apiKey, _ => new RateLimitEntry());

        // Check if we are in the current window
        var windowStart = Interlocked.Read(ref entry.WindowStart);
        if (windowStart != now)
        {
            // New window - try to reset
            if (Interlocked.CompareExchange(ref entry.WindowStart, now, windowStart) == windowStart)
            {
                Interlocked.Exchange(ref entry.Count, 1);
                return true;
            }
        }

        // Same window - increment and check
        var count = Interlocked.Increment(ref entry.Count);
        return count <= 100;
    }

This approach has a subtle race condition at window boundaries: two threads might both see a window change, one resets the counter while the other has already incremented based on the old window. For production, a more robust approach is the token bucket or sliding window log algorithm.

Better production approach: Token bucket with SemaphoreSlim.

    public class TokenBucketRateLimiter
    {
        private readonly SemaphoreSlim _semaphore;
        private readonly Timer _refillTimer;

        public TokenBucketRateLimiter(int maxTokens, TimeSpan refillInterval)
        {
            _semaphore = new SemaphoreSlim(maxTokens, maxTokens);
            _refillTimer = new Timer(_ =>
            {
                // Refill tokens
                int tokensToAdd = maxTokens - _semaphore.CurrentCount;
                if (tokensToAdd > 0) _semaphore.Release(tokensToAdd);
            }, null, refillInterval, refillInterval);
        }

        public async Task<bool> TryAcquireAsync(CancellationToken ct)
        {
            return await _semaphore.WaitAsync(0, ct);
        }
    }

Best production approach: Use the built-in rate limiting middleware in .NET 7+ (Microsoft.AspNetCore.RateLimiting):

    builder.Services.AddRateLimiter(options =>
    {
        options.AddFixedWindowLimiter("api", opt =>
        {
            opt.PermitLimit = 100;
            opt.Window = TimeSpan.FromSeconds(1);
            opt.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
            opt.QueueLimit = 10;
        });
    });

The built-in middleware handles concurrency, partitioning by API key, queuing, and response formatting (429 Too Many Requests).

What the interviewer is evaluating:
- Understanding of atomic operations and their limitations.
- Ability to identify race conditions in your own code.
- Knowledge of production-ready alternatives.
- Awareness of the built-in rate limiting in modern .NET.


Q22: Your team has a data processing pipeline that reads from a database, transforms records, calls an external API for enrichment, and writes results to another database. The pipeline processes 1 million records. Currently it is sequential and takes 8 hours. How do you make it concurrent?

Answer:

Analysis of bottlenecks:
- Database read: likely I/O bound, can be batched.
- Transformation: CPU bound, can be parallelized.
- External API call: I/O bound, major bottleneck if sequential (1M serial HTTP calls).
- Database write: I/O bound, can be batched.

Step 1: Pipeline architecture using Channels.

Create three channels forming a pipeline:
    Channel<RawRecord[]> readChannel (reader -> transformer)
    Channel<TransformedRecord[]> transformChannel (transformer -> enricher)
    Channel<EnrichedRecord[]> writeChannel (enricher -> writer)

Step 2: Batch reading.
Read records in batches of 1,000-5,000 from the database using cursor-based pagination. Each batch is written to readChannel.

Step 3: Parallel transformation.
Multiple consumer tasks read batches from readChannel, transform them, and write to transformChannel. Use Environment.ProcessorCount workers.

Step 4: Controlled concurrent API calls.
This is the critical bottleneck. Use Parallel.ForEachAsync with MaxDegreeOfParallelism set based on what the external API can handle (e.g., 20-50 concurrent requests). Use Polly for retry with exponential backoff and circuit breaker.

    await Parallel.ForEachAsync(
        transformedBatch,
        new ParallelOptions { MaxDegreeOfParallelism = 30 },
        async (record, ct) =>
        {
            record.Enrichment = await _retryPolicy.ExecuteAsync(
                () => _apiClient.EnrichAsync(record, ct));
        });

Step 5: Batch writing.
Consumer reads from writeChannel and performs bulk insert/update using SqlBulkCopy or EF Core's ExecuteUpdate with batching.

Step 6: Backpressure.
Use bounded channels at each stage:
- readChannel: bounded to 10 batches (limits memory usage).
- transformChannel: bounded to 10 batches.
- writeChannel: bounded to 5 batches.

If the writer is slow, backpressure propagates backward, slowing down readers. This prevents memory overflow.

Expected performance:
- With 30 concurrent API calls and batch I/O: total time drops from 8 hours to approximately 30-60 minutes depending on API latency.
- With 100 concurrent API calls (if the API allows): potentially under 15 minutes.

Alternative: Use TPL Dataflow for a cleaner pipeline abstraction:

    var readBlock = new TransformBlock<int, RawRecord[]>(pageNum => ReadBatch(pageNum));
    var transformBlock = new TransformBlock<RawRecord[], TransformedRecord[]>(
        batch => Transform(batch),
        new ExecutionDataflowBlockOptions { MaxDegreeOfParallelism = 4 });
    var enrichBlock = new TransformBlock<TransformedRecord[], EnrichedRecord[]>(
        batch => EnrichBatch(batch),
        new ExecutionDataflowBlockOptions { MaxDegreeOfParallelism = 30, BoundedCapacity = 10 });
    var writeBlock = new ActionBlock<EnrichedRecord[]>(
        batch => WriteBatch(batch));

    readBlock.LinkTo(transformBlock);
    transformBlock.LinkTo(enrichBlock);
    enrichBlock.LinkTo(writeBlock);

What the interviewer is evaluating:
- Ability to decompose a pipeline into concurrent stages.
- Understanding of bounded buffers and backpressure.
- Knowledge of controlling concurrency for external service calls.
- Awareness of resilience patterns (retry, circuit breaker).
- Understanding of batch processing for database I/O efficiency.


Q23: You observe that your ASP.NET Core application's response times degrade under load and eventually requests start timing out. Thread pool starvation is suspected. How do you diagnose and fix this?

Answer:

Diagnosis step 1: Confirm thread pool starvation.
Use dotnet-counters:
    dotnet-counters monitor --counters System.Runtime -p <pid>

Watch these metrics:
- ThreadPool Thread Count: if it keeps growing slowly (one per second), starvation is occurring.
- ThreadPool Queue Length: if this keeps growing, work items are queuing faster than threads can process them.
- ThreadPool Completed Work Items / sec: if this drops while queue length grows, threads are blocked.

Diagnosis step 2: Thread dump analysis.
Capture a dump:
    dotnet-dump collect -p <pid>
    dotnet-dump analyze <dump-file>
    > clrthreads
    > dumpasync

Look for:
- Many threads showing stack traces in synchronous blocking calls (.Result, .Wait(), Thread.Sleep, synchronous I/O).
- Threads waiting on locks.
- Threads in WaitHandle.WaitOne or ManualResetEventSlim.Wait.

Diagnosis step 3: Enable EventSource tracing.
Microsoft-Diagnostics-DiagnosticSource events show thread pool starvation events.

Common Causes and Fixes:

Cause 1: Sync-over-async (.Result, .Wait(), .GetAwaiter().GetResult())
Fix: Convert to async all the way. If a legacy library requires sync, use Task.Run to offload to a separate thread (not ideal but better than blocking the request thread).

Cause 2: Synchronous I/O (synchronous database calls, synchronous HTTP calls, File.ReadAllText)
Fix: Switch to async APIs (ReadAllTextAsync, async database methods, HttpClient.GetAsync).

Cause 3: Thread.Sleep for delays.
Fix: Use await Task.Delay instead.

Cause 4: Blocking on a lock that is held for a long time (perhaps because the lock holder is doing I/O).
Fix: Minimize lock scope. Move I/O outside the lock. Use SemaphoreSlim with WaitAsync for async code.

Cause 5: Excessive use of Task.Run for CPU-bound work in request handlers.
Fix: Each Task.Run consumes a thread pool thread. If every request spawns 4 Task.Run calls, the thread pool is consumed 4x faster. Restructure to use sequential processing or limit parallelism.

Mitigation (temporary):
Increase the minimum number of thread pool threads:
    ThreadPool.SetMinThreads(200, 200);

This is a band-aid, not a fix. It reduces the time the thread pool takes to spin up new threads but does not address the underlying blocking.

Prevention:
- Code review rule: no .Result or .Wait() in request-handling code.
- Analyzer: use Microsoft.VisualStudio.Threading.Analyzers. It detects sync-over-async patterns as warnings.
- Load testing: run realistic load tests in staging to detect starvation before production.

What the interviewer is evaluating:
- Systematic diagnosis approach using specific tools.
- Understanding of why thread pool starvation occurs.
- Knowledge of root causes beyond the obvious.
- Ability to distinguish between mitigation and fix.
- Awareness of preventive measures.


Q24: You are designing a multi-tenant SaaS application where tenants can trigger computationally expensive report generation. How do you prevent one tenant's reports from starving other tenants?

Answer:

This is a resource isolation and fair scheduling problem. Without controls, one tenant submitting 1,000 reports could consume all background processing capacity, leaving other tenants waiting.

Layer 1: Per-tenant queuing with Channels.

Create a dedicated Channel<ReportRequest> per tenant:
    ConcurrentDictionary<string, Channel<ReportRequest>> _tenantChannels;

Alternatively, use a single prioritized queue with fairness semantics.

Layer 2: Fair scheduling.
Implement a round-robin consumer that pulls one item from each tenant's queue in rotation:

    var tenantReaders = _tenantChannels.Values
        .Select(c => c.Reader)
        .ToList();

    while (!ct.IsCancellationRequested)
    {
        foreach (var reader in tenantReaders)
        {
            if (reader.TryRead(out var request))
            {
                await ProcessReportAsync(request);
            }
        }
    }

This ensures that even if Tenant A has 1,000 pending reports and Tenant B has 1, Tenant B's report is processed within one round.

Layer 3: Per-tenant concurrency limits.
Use a SemaphoreSlim per tenant to limit how many reports a single tenant can have in-flight:

    ConcurrentDictionary<string, SemaphoreSlim> _tenantThrottles;

    // Max 3 concurrent reports per tenant
    var throttle = _tenantThrottles.GetOrAdd(tenantId, _ => new SemaphoreSlim(3, 3));
    await throttle.WaitAsync(ct);
    try { await GenerateReportAsync(request); }
    finally { throttle.Release(); }

Layer 4: Global concurrency limit.
Use a global SemaphoreSlim to limit total CPU-intensive work across all tenants:

    private readonly SemaphoreSlim _globalThrottle = new(10, 10);

The effective concurrency for any tenant is min(tenant limit, available global capacity).

Layer 5: Priority and preemption.
Assign priority based on tenant tier (premium tenants get higher priority). Implement priority by reading from premium tenant channels first or using a priority queue.

Layer 6: Timeout and cancellation.
Set a maximum execution time per report. Use CancellationTokenSource with a timeout. If a report exceeds the limit, cancel it and return an error.

Production-grade architecture:
- Use Hangfire with queues per tenant tier (premium queue, standard queue) and limited worker counts per queue.
- Or use a message broker (RabbitMQ) with per-tenant queues and consumer prefetch limits.
- Store report generation status in the database so users can poll for completion.
- Implement circuit breaker per tenant: if a tenant's reports keep failing, temporarily stop processing their queue.

What the interviewer is evaluating:
- Multi-layered thinking about resource isolation.
- Understanding of fairness algorithms.
- Knowledge of per-entity concurrency limiting.
- Ability to propose both simple and production-grade solutions.
- Consideration of timeout and failure handling.


================================================================================
SECTION 5: RAPID FIRE
================================================================================


Q25: What is the difference between Task.Run and Task.Factory.StartNew?

Task.Run is a simplified wrapper over Task.Factory.StartNew with safe defaults. It uses TaskScheduler.Default (thread pool), DenyChildAttach, and unwraps nested tasks. Task.Factory.StartNew allows specifying TaskCreationOptions (LongRunning, AttachedToParent), a custom TaskScheduler, and does NOT unwrap nested tasks by default. In practice, always prefer Task.Run unless you need LongRunning (which creates a dedicated thread, NOT a thread pool thread) or a custom scheduler. A common bug is using Task.Factory.StartNew with an async delegate without calling .Unwrap(), which returns a Task<Task> where the outer Task completes immediately.


Q26: What is ConfigureAwait(false) and when should you use it?

ConfigureAwait(false) tells the awaiter not to capture and marshal back to the current SynchronizationContext or TaskScheduler. In library code, use ConfigureAwait(false) on every await to avoid taking a dependency on the caller's context. In ASP.NET Core (which has no SynchronizationContext), it has no functional effect but is still a good practice for library portability. In ASP.NET Framework, WPF, and WinForms, omitting ConfigureAwait(false) in library code can cause deadlocks when the caller uses .Result or .Wait(). Performance impact is minimal but measurable in very high-throughput scenarios because it avoids the overhead of capturing and posting to the context.


Q27: What happens when you await a completed Task?

The method continues synchronously without yielding. No context switch, no task scheduling. The state machine checks IsCompleted before scheduling a continuation. This is why ValueTask exists: for hot paths where the result is often available synchronously (like reading from a buffer), ValueTask avoids allocating a Task object entirely.


Q28: Can you use CancellationToken with lock?

Not directly. lock does not accept a CancellationToken. Monitor.TryEnter has a timeout but no CancellationToken overload. To support cancellation, use SemaphoreSlim(1,1) with WaitAsync(cancellationToken). This is the idiomatic pattern for cancellable mutual exclusion.


Q29: What is a data race versus a race condition?

A data race is a specific, low-level condition where two threads access the same memory location, at least one writes, and there is no synchronization. Data races lead to undefined behavior in some languages (C/C++) and torn reads in .NET. A race condition is a higher-level logic error where the outcome depends on timing. You can have a race condition even without data races (e.g., two threads atomically incrementing a counter where the business logic expected serial execution). You can fix data races (using volatile, Interlocked) and still have race conditions (because the operations are individually safe but their composition is not).


Q30: What is the difference between Parallel.For and PLINQ?

Parallel.For parallelizes a loop body across multiple threads. PLINQ (AsParallel) parallelizes LINQ query operators. Parallel.For gives you direct control over the loop body and is better for side-effect-heavy operations. PLINQ is better for data transformation pipelines where you want to parallelize filtering, mapping, and aggregation. PLINQ supports AsOrdered to preserve element order. Parallel.For does not guarantee any execution order. Both use the thread pool. PLINQ uses a partitioning strategy (chunk, range, hash, or striped) depending on the data source. For database-bound operations, neither is appropriate because they block thread pool threads; use async approaches instead.


Q31: How does the .NET thread pool decide when to create new threads?

The thread pool has a minimum number of threads (default: number of processors). Requests for threads up to this minimum are served immediately. Beyond the minimum, the thread pool uses a hill-climbing algorithm that adds one thread approximately every 500ms-1000ms while measuring throughput. If throughput improves, it adds more; if not, it removes threads. This slow ramp-up is intentional to prevent thread explosion but is the root cause of thread pool starvation when blocking calls consume all available threads faster than new ones are created. You can increase the minimum via ThreadPool.SetMinThreads, but this is a band-aid.


Q32: What is the difference between ManualResetEvent and AutoResetEvent?

ManualResetEvent stays signaled (open) after Set() until someone calls Reset(). All waiting threads are released. AutoResetEvent automatically resets to unsignaled after releasing exactly one waiting thread. Think of ManualResetEvent as a gate (opens for everyone until closed) and AutoResetEvent as a turnstile (lets one person through then closes). Use ManualResetEvent for one-time initialization signals (e.g., signaling that a resource is ready). Use AutoResetEvent for handoff signals (wake one consumer to process one item). In modern .NET, prefer TaskCompletionSource or SemaphoreSlim for most scenarios.


Q33: What is TaskCompletionSource and when do you use it?

TaskCompletionSource<T> creates a Task that you manually control. You can set its result (SetResult), fault it (SetException), or cancel it (SetCanceled). It bridges callback-based APIs to Task-based APIs. Use it when wrapping event-based or callback-based legacy code into async/await. Also used internally by Channels and other async primitives. Common mistake: using SetResult instead of TrySetResult in scenarios where multiple threads might try to complete the same TCS, causing an InvalidOperationException.


Q34: How do Frozen collections in .NET 8 help with concurrency?

FrozenDictionary<TKey, TValue> and FrozenSet<T> are optimized for read-only access after creation. They spend more time during construction to build a more efficient data structure for lookups. They are inherently thread-safe because they are immutable. Compared to ConcurrentDictionary (which has locking overhead even for reads due to memory barriers) and ImmutableDictionary (which has O(log n) lookups), FrozenDictionary provides O(1) lookups with minimal overhead. Ideal for configuration, routing tables, feature flags, or any data that is loaded once at startup and read thousands of times per second.


Q35: What is the difference between Thread.Sleep, Task.Delay, and SpinWait?

Thread.Sleep blocks the current thread for the specified duration. The thread is unavailable for any work. Never use in async code or request handlers. Task.Delay returns a Task that completes after the specified duration without blocking any thread. It uses a timer callback. Use in async code for delays. SpinWait keeps the thread running in a busy loop, consuming CPU. Use only for very short waits (microseconds) when you expect the condition to become true almost immediately. Each has a completely different performance profile and appropriate use case.


Q36: How do you safely stop a BackgroundService during application shutdown?

The CancellationToken passed to ExecuteAsync is triggered when the host begins shutting down. You have HostOptions.ShutdownTimeout seconds (default 5) to complete. Best practices: check the token frequently in loops. Use it in all async call chains. For long processing items, check the token between processing steps, not just at the loop boundary. For channel-based consumers, ReadAllAsync accepts the token and terminates the enumeration. For work items that cannot be interrupted, set a longer ShutdownTimeout. Log when shutdown is initiated so you can trace how long cleanup takes. If cleanup exceeds the timeout, the process is forcibly killed, potentially losing in-flight work.


Q37: What is the purpose of ChannelWriter.Complete and what happens if you forget it?

ChannelWriter.Complete signals that no more items will be written. ReadAllAsync and WaitToReadAsync will return false/complete once all existing items are consumed. If you forget to call Complete, any consumer using ReadAllAsync will wait forever after consuming the last item because it expects more items might arrive. This causes the BackgroundService to never terminate during shutdown and the application hangs until the shutdown timeout kills it. Always call Complete in a finally block or when the producer is done.


Q38: What is lock convoys and how do they differ from lock contention?

Lock contention is when multiple threads compete for a lock. Lock convoy is a specific pathological behavior: when a thread holding a lock is preempted by the OS scheduler, all other threads queue up waiting for the lock. When the lock holder resumes and releases the lock, the next thread takes the lock and may itself be preempted, creating a cascading convoy where threads spend most of their time waiting rather than doing work. Lock convoys cause throughput collapse even though the critical section itself is fast. Mitigation: keep critical sections extremely short, use SpinLock for nanosecond-scale critical sections, or redesign to avoid shared mutable state.


Q39: When would you use TaskCreationOptions.LongRunning?

LongRunning tells the task scheduler to create a dedicated thread instead of using the thread pool. Use it for tasks that block for extended periods (reading from a blocking stream, polling with Thread.Sleep, running a message pump). If you used a thread pool thread for these, it would be permanently consumed, contributing to thread pool starvation. Do NOT use LongRunning for async code because the dedicated thread is released at the first await, making the option pointless. Do NOT use it for short-lived CPU-bound work because creating a new thread has overhead (about 1MB stack allocation and kernel object creation).


Q40: How do you implement the Dispose pattern correctly with async resources in concurrent code?

The challenge is ensuring that no thread is using the resource while Dispose runs, and that new uses are rejected after Dispose is initiated. Pattern:

1. Use a volatile int or Interlocked flag to indicate disposal:
    private volatile int _disposed = 0;

2. In every public method, check the flag:
    if (_disposed == 1) throw new ObjectDisposedException(nameof(MyClass));

3. In DisposeAsync:
    if (Interlocked.Exchange(ref _disposed, 1) == 1) return; // Already disposed
    // Wait for in-flight operations to complete (e.g., await a SemaphoreSlim that tracks active operations)
    // Release resources

The tricky part is the gap between checking _disposed and starting work. Use a combination of the disposed flag and a reference counter (Interlocked.Increment on enter, Decrement on exit, Dispose waits for counter to reach zero). This is the pattern used by ASP.NET Core's internal services like KestrelServer.


Q41: You notice that ConcurrentDictionary.GetOrAdd occasionally creates duplicate expensive objects. How do you fix this?

The value factory in GetOrAdd is NOT guaranteed to run only once. Under contention, multiple threads may invoke the factory for the same key, though only one result is stored (others are discarded). If the factory is expensive (creating a database connection, initializing a complex object), this wastes resources.

Fix: Use Lazy<T> as the value:
    ConcurrentDictionary<string, Lazy<ExpensiveObject>> _cache = new();

    var value = _cache.GetOrAdd(key,
        k => new Lazy<ExpensiveObject>(() => CreateExpensive(k)));
    return value.Value;

Only one Lazy<T> instance is stored per key, and Lazy<T> guarantees the factory runs exactly once. The other Lazy instances created by competing threads are discarded (cheap), and their factories never execute.

Alternative: Use the GetOrAdd overload that takes a factoryArgument to avoid closure allocation:
    _cache.GetOrAdd(key, static (k, arg) =>
        new Lazy<ExpensiveObject>(() => arg.Create(k)), factory);


Q42: Explain what happens if you read and write to a List<T> from multiple threads without synchronization.

List<T> maintains an internal array and a size counter. Without synchronization:

1. Two concurrent Add calls might read the same Count value, both check against Capacity, and both write to the same array index. One item overwrites the other. Count is incremented twice but only one item was stored, leaving a null/default gap.

2. If Add triggers a resize (array doubling), one thread might be writing to the old array while another thread has already replaced it with a new array. The item written to the old array is lost.

3. If one thread is iterating (foreach) while another is modifying, the version check in the enumerator throws InvalidOperationException. But without the version check (using index-based for loop), you can read past the end of the array, get IndexOutOfRangeException, or read default values from uninitialized slots.

4. On ARM processors, without memory barriers, a reading thread might see a stale Count value and miss recently added items.

None of these failures are deterministic. They depend on exact thread scheduling and may only manifest under production load. The fix: use ConcurrentBag<T>, ConcurrentQueue<T>, ImmutableList<T>, or protect with a lock.
