INTERVIEW PREP - PART 1
TOPIC: CONCURRENCY AND MULTITHREADING IN .NET
LEVEL: SENIOR .NET DEVELOPER (6 YEARS EXPERIENCE)

================================================================================
SECTION 1: BASIC
================================================================================


Q1: What is the difference between Lock and Monitor in .NET?

Answer:

The lock keyword in C# is syntactic sugar over Monitor.Enter and Monitor.Exit. When you write lock(obj) { ... }, the compiler transforms it into a try/finally block that calls Monitor.Enter with a ref bool lockTaken parameter and Monitor.Exit in the finally block.

However, Monitor provides additional capabilities that lock does not expose directly:

Monitor.Wait(obj) - releases the lock and blocks the current thread until it reacquires the lock. This is used for signaling between threads.

Monitor.Pulse(obj) - wakes up one thread that is waiting in Monitor.Wait on the same object.

Monitor.PulseAll(obj) - wakes up all threads waiting on the object.

Monitor.TryEnter(obj, timeout) - attempts to acquire the lock with a timeout, which is critical for avoiding deadlocks in production systems. lock has no timeout mechanism; if a deadlock occurs, the thread blocks forever.

Internal workings:
Every object in .NET has a sync block index in its object header. When Monitor.Enter is called, the CLR checks the sync block table. If the lock is uncontested, the CLR uses a thin lock optimization where it stores the thread ID directly in the object header. If contested, it escalates to a full sync block with a kernel event for waiting threads. The escalation path is: spin-wait (brief spinning for short-lived locks) then transition to a kernel-mode wait using an auto-reset event.

Real-world usage:
Use lock for simple mutual exclusion where you do not need timeouts or signaling. Use Monitor directly when you need producer-consumer patterns with Wait/Pulse, or when you need TryEnter with a timeout to implement deadlock-avoidance strategies.

Common mistakes:
1. Locking on public objects or on "this" - external code can also lock on the same reference, causing unexpected deadlocks.
2. Locking on strings - string interning means different string variables can point to the same object.
3. Locking on value types - this causes boxing, and each lock statement boxes to a different object, so no synchronization actually occurs.
4. Not understanding that lock is reentrant. The same thread can enter the same lock multiple times without deadlocking itself, but each Enter must have a corresponding Exit.

Follow-up questions interviewers might ask:
- What happens if an exception is thrown inside a lock block?
- How does lock interact with async/await?
- Can you use lock with async code? (No, you cannot await inside a lock block.)

Performance considerations:
For very short critical sections (a few nanosecond operations), SpinLock can outperform Monitor because it avoids kernel transitions. For longer critical sections, Monitor is appropriate because spinning wastes CPU cycles. In high-contention scenarios, consider lock-free approaches using Interlocked operations or concurrent collections.


Q2: What is thread safety and why does it matter in production systems?

Answer:

Thread safety means that a piece of code functions correctly when accessed from multiple threads concurrently without causing data corruption, race conditions, or unexpected behavior. A type or method is thread-safe if it can be called from multiple threads simultaneously without requiring external synchronization by the caller.

Thread safety matters in production because:

ASP.NET Core processes requests concurrently using the thread pool. A single static field or shared service registered as Singleton in the DI container will be accessed by multiple threads simultaneously. If that service maintains mutable state without synchronization, data corruption will occur silently. You will not get an exception; you will get wrong data. This is far worse because it is intermittent and nearly impossible to reproduce deterministically.

Categories of thread safety:
1. Immutable objects - inherently thread-safe because their state cannot change after construction. String, DateTime, and readonly record structs are examples.
2. Thread-local state - each thread has its own copy. ThreadLocal<T> and AsyncLocal<T> provide this.
3. Synchronized access - using locks, semaphores, or other synchronization primitives to ensure only one thread accesses shared state at a time.
4. Lock-free programming - using atomic operations (Interlocked class) and memory barriers to coordinate without blocking.

Real-world example:
A Singleton service that caches exchange rates in a Dictionary<string, decimal>. If multiple requests try to read and write this dictionary concurrently, you can get corrupted internal state of the dictionary (broken hash chains), which can cause infinite loops in dictionary lookups, eventually hanging the thread pool and bringing down the entire application.

The fix: use ConcurrentDictionary<string, decimal>, or protect access with a ReaderWriterLockSlim (many readers, exclusive writer), or use an immutable dictionary pattern with Interlocked.Exchange for updates.

Common mistakes:
1. Assuming that read operations are safe without synchronization. Reads of reference types are not torn on 64-bit systems, but reads of a 64-bit value type (long, double) on a 32-bit system can be torn.
2. Confusing thread safety with atomicity. A single read or write of a reference is atomic, but a check-then-act sequence is not.
3. Not understanding that async code runs on different threads across await points.

Follow-up questions:
- How do you make a class thread-safe without using locks?
- What is the difference between ThreadLocal and AsyncLocal?
- How does volatile keyword relate to thread safety?


Q3: What is SemaphoreSlim and when would you use it over lock?

Answer:

SemaphoreSlim is a lightweight semaphore that limits the number of threads that can access a resource or pool of resources concurrently. Unlike lock, which allows only one thread at a time (mutual exclusion), SemaphoreSlim allows N threads simultaneously where N is configurable.

Key characteristics:
- It does not have thread affinity: any thread can release the semaphore, not just the one that acquired it. This is different from lock/Monitor where only the owning thread can release.
- It supports async waiting via WaitAsync(), which is critical for async code where you cannot use lock.
- It supports cancellation via CancellationToken.
- It supports timeout.
- It is purely user-mode when there is no contention (no kernel transition), making it lightweight.

Constructor: new SemaphoreSlim(initialCount, maxCount)
- initialCount is how many threads can enter immediately.
- maxCount is the maximum concurrent entries allowed.

When to use over lock:
1. When you need to limit concurrency to N rather than 1. Example: limiting outbound HTTP calls to 10 concurrent requests to avoid overwhelming a downstream service.
2. When you need async-compatible synchronization. You cannot await inside a lock block. SemaphoreSlim.WaitAsync() is the standard pattern for async mutual exclusion.
3. When you need to release from a different thread than the one that acquired it. Background processing scenarios sometimes require this.

Internal workings:
SemaphoreSlim maintains a count internally. WaitAsync decrements the count; if it reaches zero, subsequent callers are queued in an internal linked list of TaskCompletionSource objects. When Release is called, the count is incremented and the next waiter (if any) is completed, scheduling the continuation on the thread pool.

Real-world usage:
Rate limiting API calls:
    private static readonly SemaphoreSlim _throttle = new SemaphoreSlim(10, 10);

    public async Task<Result> CallExternalApiAsync()
    {
        await _throttle.WaitAsync();
        try
        {
            return await _httpClient.GetAsync(url);
        }
        finally
        {
            _throttle.Release();
        }
    }

Common mistakes:
1. Forgetting to call Release in a finally block. If an exception occurs and Release is not called, the semaphore count is permanently reduced. Over time, this leads to the application freezing as all slots are consumed.
2. Calling Release more times than Wait was called, which increases the count beyond maxCount and throws a SemaphoreFullException.
3. Using SemaphoreSlim(1,1) as a lock replacement but forgetting to dispose it. SemaphoreSlim implements IDisposable.
4. Not passing CancellationToken to WaitAsync in request-scoped operations. If the request is cancelled, the thread continues waiting, wasting resources.

Follow-up questions:
- What is the difference between Semaphore and SemaphoreSlim?
- How would you implement a distributed semaphore?
- Can SemaphoreSlim cause deadlocks?

Performance considerations:
SemaphoreSlim is faster than the kernel-mode Semaphore class because it avoids kernel transitions when there is no contention. For single-entry scenarios (count=1), its performance is comparable to lock for synchronous code but it is the only option for async code.


Q4: What are the main concurrent collections in .NET and when do you use each?

Answer:

The System.Collections.Concurrent namespace provides thread-safe collections designed for concurrent access without external locking.

ConcurrentDictionary<TKey, TValue>:
Thread-safe dictionary. Uses fine-grained locking internally with multiple lock stripes (by default, the number of stripes equals the number of processors). Different keys that hash to different stripes can be accessed concurrently. Provides atomic compound operations: GetOrAdd, AddOrUpdate, TryUpdate. Do NOT assume the value factory in GetOrAdd is called only once; under contention, multiple threads may invoke it, though only one result is stored.

ConcurrentQueue<T>:
Thread-safe FIFO queue. Lock-free implementation using a linked list of segments. Segment size starts small and grows. Enqueue is effectively wait-free. TryDequeue uses Interlocked.CompareExchange for the head pointer. Use for producer-consumer patterns where you want simple queuing without backpressure.

ConcurrentStack<T>:
Thread-safe LIFO stack. Lock-free implementation using a singly linked list with Interlocked.CompareExchange for the head pointer. Less commonly used but useful for work-stealing algorithms (the .NET ThreadPool uses work-stealing internally).

ConcurrentBag<T>:
Thread-safe unordered collection. Uses thread-local storage internally, so each thread has its own list. When a thread tries to Take and its local list is empty, it steals from another thread's list. Optimized for scenarios where the same thread that adds items also removes them (like object pools). Not ideal for pure producer-consumer patterns.

BlockingCollection<T>:
A wrapper around any IProducerConsumerCollection<T> (defaults to ConcurrentQueue<T>) that provides blocking semantics. Add blocks when the collection reaches a bounded capacity. Take blocks when the collection is empty. Supports GetConsumingEnumerable for easy consumption loops. Supports cancellation. This was the primary producer-consumer abstraction before Channels were introduced.

Real-world usage:
- ConcurrentDictionary: in-memory caches, lookup tables updated by background threads.
- ConcurrentQueue: buffering work items between pipeline stages.
- BlockingCollection: classic producer-consumer with bounded buffers to apply backpressure.
- ConcurrentBag: temporary object pooling, collecting results from parallel operations.

Common mistakes:
1. Using ConcurrentDictionary but wrapping it in external locks anyway, negating the performance benefits.
2. Using Count or IsEmpty on ConcurrentQueue for control flow. These are snapshots and may be stale by the time you act on them.
3. Not understanding that the value factory in ConcurrentDictionary.GetOrAdd can be called multiple times. If the factory has side effects (like creating a database connection), this is a bug.
4. Using ConcurrentBag when order matters.

Follow-up questions:
- How does ConcurrentDictionary achieve concurrent reads without locking?
- What is the difference between BlockingCollection and Channel<T>?
- How would you implement bounded capacity with ConcurrentQueue?


Q5: Explain the volatile keyword and when it is necessary.

Answer:

The volatile keyword in C# tells the compiler and the JIT that reads and writes to a field must not be reordered with respect to other volatile reads and writes. A volatile read has acquire semantics (no subsequent reads/writes can be moved before it), and a volatile write has release semantics (no preceding reads/writes can be moved after it).

Why this matters:
Both the compiler and the CPU can reorder instructions for performance. On x86/x64, the CPU has a strong memory model, so most reorderings are prevented by hardware. But the JIT compiler can still reorder or cache field values in registers. On ARM processors (which .NET now targets), the memory model is weaker, and hardware reorderings are more likely.

Classic example:
    private bool _running = true;

    // Thread 1:
    while (_running) { DoWork(); }

    // Thread 2:
    _running = false;

Without volatile, the JIT might cache _running in a register in Thread 1's loop, so it never sees the change made by Thread 2. The loop runs forever.

With volatile on _running, every read goes to memory and every write is flushed to memory, ensuring visibility across threads.

When volatile is NOT sufficient:
Volatile does not provide atomicity for compound operations. For example, _counter++ on a volatile int is still not atomic. You need Interlocked.Increment for that. Volatile is about visibility and ordering, not atomicity.

Real-world usage:
Volatile is used in low-level lock-free patterns, double-checked locking (though in .NET the strong memory model of x86 often masks bugs here), and cancellation flags. However, in most production code, you should prefer higher-level abstractions like CancellationToken, Interlocked operations, or proper locks.

Common mistakes:
1. Thinking volatile makes operations atomic.
2. Using volatile on 64-bit types (long, double) on 32-bit platforms. Volatile does not prevent tearing of 64-bit values in a 32-bit environment.
3. Over-relying on the x86 strong memory model. Code that works on x86 without volatile might break on ARM.

Follow-up questions:
- What is the difference between volatile and Interlocked?
- What is Thread.MemoryBarrier and when would you use it?
- How does volatile interact with the .NET memory model?


================================================================================
SECTION 2: INTERMEDIATE
================================================================================


Q6: What is a deadlock? How do you detect and prevent deadlocks in production .NET applications?

Answer:

A deadlock occurs when two or more threads are blocked forever, each waiting on a resource held by the other. There are four necessary conditions for deadlock (Coffman conditions):
1. Mutual exclusion - resources are not shareable.
2. Hold and wait - a thread holding one resource waits for another.
3. No preemption - resources cannot be forcibly taken from a thread.
4. Circular wait - a circular chain of threads, each waiting on a resource held by the next.

Classic .NET deadlock scenario:
    Thread 1: lock(A) { lock(B) { ... } }
    Thread 2: lock(B) { lock(A) { ... } }

If Thread 1 holds A and waits for B while Thread 2 holds B and waits for A, both are stuck forever.

Async/await deadlock (common in ASP.NET Framework, not Core):
In ASP.NET Framework (not Core), calling .Result or .Wait() on an async method can deadlock because the continuation needs the synchronization context, which is blocked by the .Result call. ASP.NET Core does not have a synchronization context, so this specific pattern does not deadlock there, but it still wastes a thread pool thread (sync-over-async anti-pattern).

Detection in production:
1. Thread dumps - capture a dump using dotnet-dump or procdump. Analyze with dotnet-dump analyze or WinDbg. Look at thread stacks to see which threads are waiting on locks and what locks they hold.
2. Monitor-based detection - use Monitor.TryEnter with a timeout. If the timeout expires, log the failed lock acquisition with stack traces of both the requesting thread and (if possible) the owning thread.
3. Health checks - implement a liveness probe that tries to acquire critical locks with a short timeout. If it fails, the service is likely deadlocked.
4. Metrics - track lock wait times. Spikes in lock wait times can indicate approaching deadlock or severe contention.

Prevention strategies:
1. Lock ordering - always acquire locks in the same global order. This breaks the circular wait condition.
2. Lock timeout - use Monitor.TryEnter or SemaphoreSlim.WaitAsync with a timeout. Fail gracefully rather than waiting forever.
3. Minimize lock scope - hold locks for the shortest possible time. Never perform I/O or await inside a lock.
4. Avoid nested locks when possible - flatten the synchronization design.
5. Use higher-level abstractions - Channels, concurrent collections, and actor models (like TPL Dataflow or proto.actor) reduce the need for explicit locking.
6. Avoid sync-over-async - never call .Result or .Wait() on a Task in request-handling code.

Real-world scenario:
A payment processing service has two locks: one protecting account balance updates and one protecting transaction log writes. Developer A writes code that locks balance then log. Developer B writes code that locks log then balance. Under concurrent payment requests, deadlock occurs. The fix: establish a locking hierarchy (always lock balance before log) and document it. Better fix: redesign so one method handles both operations under a single lock, or use a database transaction instead of in-memory locks.

Common mistakes:
1. Adding locks to fix race conditions without considering the global lock order.
2. Using .Result or .GetAwaiter().GetResult() in ASP.NET Framework code.
3. Assuming that because individual methods are thread-safe, compositions of those methods are also thread-safe.

Follow-up questions:
- How would you debug a deadlock in a production Kubernetes pod?
- What tools do you use for deadlock analysis?
- How does SQL Server detect deadlocks and how is it different from application-level deadlock detection?


Q7: Explain race conditions with a real-world example. How do you prevent them?

Answer:

A race condition occurs when the behavior of a program depends on the relative timing or interleaving of multiple threads, leading to incorrect results. The most common pattern is check-then-act: a thread checks a condition, then acts on it, but between the check and the act, another thread modifies the state.

Real-world example in .NET:
An e-commerce application with inventory management:

    public bool TryPurchase(string productId)
    {
        var stock = _stockRepository.GetStock(productId); // Read
        if (stock > 0)                                     // Check
        {
            _stockRepository.DecrementStock(productId);    // Act
            return true;
        }
        return false;
    }

If two requests arrive simultaneously for the last item in stock:
- Thread 1 reads stock = 1
- Thread 2 reads stock = 1
- Thread 1 checks stock > 0, true
- Thread 2 checks stock > 0, true
- Thread 1 decrements stock to 0
- Thread 2 decrements stock to -1 (oversold)

This is a TOCTOU (time-of-check-to-time-of-use) race condition.

Prevention approaches:

1. Atomic operations: Use Interlocked.CompareExchange or Interlocked.Decrement for simple counter scenarios.

2. Locking: Wrap the check-then-act in a lock. But this only works within a single process.

3. Database-level: Use optimistic concurrency (row versioning/etag) or pessimistic concurrency (SELECT FOR UPDATE). For the inventory example, use an atomic SQL update:
    UPDATE Products SET Stock = Stock - 1 WHERE ProductId = @id AND Stock > 0
    Check affected rows. If 0, the purchase failed.

4. Compare-and-swap patterns: ConcurrentDictionary.TryUpdate takes the expected current value and only updates if it matches.

5. Single-writer principle: Route all mutations for a given entity through a single writer (actor model, channel reader, or queue consumer). This eliminates races by serializing writes.

Another common race condition in .NET:

Lazy initialization without synchronization:
    if (_instance == null)
    {
        _instance = new ExpensiveObject();
    }
    return _instance;

Two threads can both see null and create two instances, one of which is discarded (memory waste) or worse, both are used (inconsistent state).

Fix: Use Lazy<T> which handles thread safety:
    private static readonly Lazy<ExpensiveObject> _instance =
        new Lazy<ExpensiveObject>(() => new ExpensiveObject());

Common mistakes:
1. Thinking that race conditions only occur with explicit threads. In ASP.NET Core, every request is potentially on a different thread.
2. Using a static Dictionary<> in a Singleton service without synchronization.
3. Writing unit tests that pass because they are single-threaded, but the code fails in production under concurrent load.
4. Misunderstanding that ConcurrentDictionary.GetOrAdd is NOT fully atomic. The value factory can be called multiple times.

Follow-up questions:
- How would you write a test to detect a race condition?
- What is the difference between a race condition and a data race?
- How does optimistic concurrency in Entity Framework Core help prevent race conditions?

Performance considerations:
Preventing race conditions always has a cost. Locks introduce contention. Optimistic concurrency causes retries. The right approach depends on the contention level: low contention favors optimistic approaches, high contention favors pessimistic locking or single-writer patterns.


Q8: How does async/await interact with threading in .NET? What are common pitfalls?

Answer:

async/await does not create new threads. When you await a Task, if the Task is not yet complete, the method returns to the caller and registers a continuation. When the awaited operation completes (typically an I/O completion port callback on a thread pool thread), the continuation is scheduled.

In ASP.NET Core, there is no SynchronizationContext. Continuations after await run on any available thread pool thread. This means:
- The thread that starts handling a request may differ from the thread that finishes it.
- ThreadStatic and thread-local storage do not work across await points. Use AsyncLocal<T> instead.
- HttpContext is safe to access after await because it is captured via IHttpContextAccessor using AsyncLocal internally.

In ASP.NET Framework (full framework), there IS a SynchronizationContext that marshals continuations back to the request thread. This is why .Result and .Wait() cause deadlocks there: the continuation needs the request thread, but .Result is blocking it.

Key rules for async in production:
1. Async all the way - once you go async, every caller up the chain must be async. Mixing sync and async causes thread pool starvation or deadlocks.
2. ConfigureAwait(false) - in library code, use .ConfigureAwait(false) on every await to avoid capturing the synchronization context. In ASP.NET Core application code, it is not necessary but not harmful.
3. Avoid async void - async void methods are fire-and-forget. Exceptions in async void crash the process. Only use async void for event handlers.
4. Prefer ValueTask for hot paths - ValueTask avoids heap allocation when the result is available synchronously. Used extensively in Kestrel and System.IO.Pipelines.

Thread pool starvation:
If async code blocks synchronously (Thread.Sleep inside async method, .Result, or synchronous I/O), thread pool threads are consumed without returning. Under load, the thread pool cannot grow fast enough (it adds one thread per second after the minimum), and request processing stalls. This manifests as steadily increasing response times and eventually timeouts.

Diagnosing thread pool starvation:
- dotnet-counters: watch "System.Runtime" | "ThreadPool Completed Work Items" and "ThreadPool Queue Length". If queue length grows, starvation is occurring.
- EventPipe tracing: capture ThreadPoolWorkerThreadWait events.
- Application Insights: monitor request queue time.

Common mistakes:
1. Using Task.Run unnecessarily in ASP.NET Core. Task.Run offloads to the thread pool, but in ASP.NET Core you are already on a thread pool thread. You are just adding overhead.
2. Not understanding that parallel async I/O is perfectly fine using Task.WhenAll, but parallel CPU-bound work in a request handler should be avoided as it consumes multiple thread pool threads per request.
3. Using CancellationToken inconsistently. Pass it through every async call to enable proper cancellation.

Follow-up questions:
- When would you use Task.Run in ASP.NET Core?
- What is the difference between Task and ValueTask?
- How does the thread pool decide to add new threads?
- What is sync-over-async and why is it dangerous?


Q9: What is ReaderWriterLockSlim and when should you use it?

Answer:

ReaderWriterLockSlim allows multiple concurrent readers or a single exclusive writer. This is optimal for data structures that are read frequently but written infrequently.

Three modes:
1. Read mode - multiple threads can enter simultaneously. Other readers are not blocked.
2. Write mode - exclusive. All readers and other writers are blocked.
3. Upgradeable read mode - a single thread holds this, can read, and can upgrade to write mode without releasing the lock. Only one thread can hold upgradeable mode at a time.

Why upgradeable mode exists:
Without it, a common pattern is: take read lock, check condition, release read lock, take write lock, write. But between releasing the read lock and acquiring the write lock, another thread might change the state. Upgradeable mode solves this by allowing atomic check-then-write without releasing the lock.

Internal workings:
ReaderWriterLockSlim uses a combination of spin-waiting and kernel events. It maintains counts of readers, writers, and upgraders using atomic operations. When a writer needs to enter and readers are present, it sets a flag and the next reader to exit signals the writer's event. It supports reentrancy via the LockRecursionPolicy parameter (default is NoRecursion, which is more performant).

When to use:
- In-memory caches with frequent reads and infrequent updates.
- Configuration objects that are read on every request but updated rarely.
- Read-heavy lookup tables.

When NOT to use:
- If writes are frequent (say more than 10-20 percent of operations), the overhead of ReaderWriterLockSlim exceeds a simple lock. Measurements have shown that under high write contention, a plain lock can be faster.
- If the critical section is very short (nanosecond operations), the overhead of the reader-writer protocol itself dominates.
- If you can use immutable patterns (copy-on-write with Interlocked.Exchange), which eliminate locks entirely.

Common mistakes:
1. Not disposing ReaderWriterLockSlim. It implements IDisposable and holds kernel resources when waiters are present.
2. Entering read mode and then trying to enter write mode without using upgradeable mode. This causes an exception (or a deadlock if recursion is allowed and the same thread tries to upgrade from reader to writer directly).
3. Not wrapping ExitReadLock and ExitWriteLock in finally blocks. A missed exit corrupts the lock's internal state.
4. Enabling LockRecursionPolicy.SupportsRecursion. This adds significant overhead (thread tracking) and usually indicates a design problem.

Follow-up questions:
- How does ReaderWriterLockSlim compare to ImmutableDictionary with Interlocked.Exchange for read-heavy caches?
- Can you make ReaderWriterLockSlim async?
- What is the performance difference between lock and ReaderWriterLockSlim for various read/write ratios?

Performance considerations:
Benchmark before choosing ReaderWriterLockSlim. For read-heavy workloads (99 percent reads), it can be 5-10x faster than lock. For mixed workloads (50/50), lock is often faster. For pure write workloads, lock is definitely faster. An immutable pattern with Interlocked.Exchange often beats both for read-heavy scenarios because readers never block.


Q10: What is the difference between Task.WhenAll and Parallel.ForEachAsync? When do you use each?

Answer:

Task.WhenAll takes a collection of Tasks and returns a Task that completes when all input tasks complete. It does not control how many tasks run concurrently. If you create 10,000 tasks and pass them to Task.WhenAll, all 10,000 start immediately.

Parallel.ForEachAsync (introduced in .NET 6) processes a collection with a degree of parallelism. It controls how many items are processed concurrently via MaxDegreeOfParallelism in ParallelOptions. It is designed for I/O-bound parallel work with backpressure.

When to use Task.WhenAll:
- You have a small, known number of independent async operations.
- Example: fetching user profile, order history, and recommendations in parallel on a page load (3 concurrent calls).

When to use Parallel.ForEachAsync:
- You have a large collection of items to process with controlled concurrency.
- Example: processing 50,000 records from a database, making an API call for each, but limiting to 20 concurrent calls.

Parallel.ForEachAsync signature:
    await Parallel.ForEachAsync(
        items,
        new ParallelOptions { MaxDegreeOfParallelism = 20, CancellationToken = ct },
        async (item, token) =>
        {
            await ProcessAsync(item, token);
        });

Before .NET 6, you would implement controlled concurrency manually using SemaphoreSlim with Task.WhenAll or using TPL Dataflow's ActionBlock with BoundedCapacity.

Important distinction from Parallel.ForEach (without Async):
Parallel.ForEach is for CPU-bound work. It uses thread pool threads. It blocks the calling thread. Never use Parallel.ForEach for I/O-bound work because it ties up thread pool threads while waiting for I/O. Use Parallel.ForEachAsync instead.

Common mistakes:
1. Creating thousands of tasks and passing them to Task.WhenAll without concurrency control. This can overwhelm downstream services or exhaust socket connections.
2. Using Parallel.ForEach for async I/O work.
3. Not handling exceptions. Task.WhenAll returns an AggregateException if any task fails. By default, only the first inner exception is thrown. Inspect the Exception property of the returned Task for all failures.
4. Not passing CancellationToken to Parallel.ForEachAsync.

Follow-up questions:
- How does Parallel.ForEachAsync manage its internal scheduling?
- What happens if one item throws an exception in Parallel.ForEachAsync?
- How would you implement ordered results with parallel processing?


Q11: What is Interlocked and when is it preferable to using locks?

Answer:

The System.Threading.Interlocked class provides atomic operations on shared variables. These operations are implemented using hardware CPU instructions (like LOCK CMPXCHG on x86) and are guaranteed to be atomic with full memory barriers.

Key methods:
- Interlocked.Increment(ref int location) - atomically increments by 1.
- Interlocked.Decrement(ref int location) - atomically decrements by 1.
- Interlocked.Add(ref int location, int value) - atomically adds.
- Interlocked.Exchange(ref int location, int newValue) - atomically sets to new value, returns old value.
- Interlocked.CompareExchange(ref int location, int newValue, int comparand) - atomically sets to newValue only if current value equals comparand. Returns the original value. This is the foundation of lock-free algorithms.
- Interlocked.Read(ref long location) - atomically reads a 64-bit value (necessary on 32-bit platforms where a 64-bit read could be torn).

When to prefer over locks:
- Simple counter updates (request counters, metrics).
- Flag toggling.
- Implementing lock-free data structures (advanced).
- Publishing new immutable state: create a new object, then use Interlocked.Exchange to swap the reference.

Compare-and-swap pattern:
    int oldValue, newValue;
    do
    {
        oldValue = _currentValue;
        newValue = ComputeNewValue(oldValue);
    } while (Interlocked.CompareExchange(ref _currentValue, newValue, oldValue) != oldValue);

This is a spin loop that retries if another thread modified _currentValue between the read and the CAS. Under low to moderate contention, this is faster than locking because there is no kernel transition and no context switch.

Real-world usage:
Implementing a simple metrics counter in a high-throughput ASP.NET Core application. Using a lock for a counter that is incremented millions of times per second would cause severe contention. Interlocked.Increment is orders of magnitude faster.

Common mistakes:
1. Using Interlocked on one code path but direct reads on another. All access must use Interlocked or volatile.
2. Writing complex logic with multiple Interlocked calls thinking they are collectively atomic. Each call is individually atomic, but composing them is not.
3. Using Interlocked.CompareExchange without a retry loop.

Follow-up questions:
- What is the ABA problem and how does it relate to CompareExchange?
- How does Interlocked.Exchange help with immutable state patterns?
- What is the performance difference between Interlocked and lock for a simple counter?

Performance considerations:
Interlocked operations are 10-100x faster than lock/unlock for simple operations because they avoid the overhead of Monitor.Enter/Exit. However, under extreme contention, the CAS loop in CompareExchange can degrade because many threads are spinning and retrying. In such cases, consider partitioning the counter (like LongAdder in Java) or using Concurrent collections that already implement this internally.
