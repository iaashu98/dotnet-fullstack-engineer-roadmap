# Part 6 — Exceptions & Error Handling

> **Rapid Fire C# Interview Handbook — Senior Backend Engineer (6 YOE)**

---

## Question 53: `throw` vs `throw ex`

### 🔹 What
- **`throw;`** — Re-throws the current exception, **preserving** the original stack trace. The stack trace shows where the exception originated.
- **`throw ex;`** — Throws the exception ex as if it originated at this line. The original stack trace is **lost/reset**.

### 🔹 Why
Stack traces are your lifeline in production debugging. If you use `throw ex;`, you lose the information about where the error actually occurred — you only see where it was re-thrown. This can add hours to debugging.

### 🔹 When
**Always use `throw;`** when re-throwing inside a `catch` block. The ONLY time to use `throw ex;` is if you're intentionally hiding internal details (e.g., wrapping in a new custom exception).

### 🔹 How

```csharp
// ❌ BAD — loses original stack trace
catch (Exception ex)
{
    _logger.LogError(ex, "Something failed");
    throw ex; // Stack trace now points HERE, not the original error location
}

// ✅ GOOD — preserves original stack trace
catch (Exception ex)
{
    _logger.LogError(ex, "Something failed");
    throw; // Stack trace shows the original error location
}

// ✅ ALSO GOOD — wrap in custom exception (InnerException preserves original)
catch (DbException ex)
{
    throw new DataAccessException("Failed to query orders", ex);
    // ex becomes InnerException — full stack trace preserved
}
```

### 🔹 Common Interview Traps

1. **"What about ExceptionDispatchInfo?"** — `ExceptionDispatchInfo.Capture(ex).Throw()` re-throws with the original stack trace even outside a catch block. Used in async state machines internally.
2. **"Does `throw;` work outside catch?"** — No. `throw;` without an expression is only valid inside a catch block.
3. **C# 6+ exception filters**: `catch (Exception ex) when (ex is not OperationCanceledException)` — the filter runs before the stack unwinds, preserving the stack for debugging.

---

## Question 54: Exception Filters

### 🔹 What
Exception filters (`when` clause on `catch`) let you conditionally catch exceptions without unwinding the stack:

```csharp
catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.TooManyRequests)
{
    await Task.Delay(retryDelay);
    return await RetryAsync();
}
```

### 🔹 Why
Without filters, you'd catch the exception, check the condition, and re-throw if it doesn't match — which unwinds the stack and loses debugging context. Filters evaluate before the stack unwinds.

### 🔹 When
**Use exception filters for:**
- Catching specific HTTP status codes from `HttpRequestException`.
- Filtering by exception message or custom properties.
- Conditional retry logic.
- Logging without catching: `catch (Exception ex) when (LogAndReturnFalse(ex)) { }` — logs but doesn't catch.

### 🔹 Example

```csharp
// Retry on transient failures only
public async Task<T> ExecuteWithRetryAsync<T>(Func<Task<T>> operation)
{
    int attempts = 0;
    while (true)
    {
        try
        {
            return await operation();
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.ServiceUnavailable && attempts < 3)
        {
            attempts++;
            await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempts)));
        }
        catch (DbException ex) when (IsTransient(ex) && attempts < 3)
        {
            attempts++;
            await Task.Delay(TimeSpan.FromMilliseconds(100 * attempts));
        }
    }
}

// Side-effect filter (logging without catching)
catch (Exception ex) when (Log(ex))
{
    // Never reaches here if Log returns false
}

private static bool Log(Exception ex)
{
    _logger.LogError(ex, "Exception observed");
    return false; // Don't actually catch it
}
```

### 🔹 Common Interview Traps

1. **"Exception filters are the same as if inside catch"** — No. Filters run BEFORE stack unwinding. `catch` + `if` + `throw` unwinds the stack first.
2. **"Can filters have side effects?"** — Yes. The filter expression can call methods, log, etc. But it must return `bool`.
3. **"Performance?"** — Filters are very efficient. The CLR evaluates them as part of exception dispatch, not as separate operations.

---

## Question 55: Custom Exceptions & Global Exception Handling

### 🔹 What
**Custom exceptions** encode domain-specific error information:
```csharp
public class InsufficientFundsException : DomainException
{
    public decimal RequestedAmount { get; }
    public decimal AvailableBalance { get; }

    public InsufficientFundsException(decimal requested, decimal available)
        : base($"Cannot withdraw {requested:C}. Balance: {available:C}")
    {
        RequestedAmount = requested;
        AvailableBalance = available;
    }
}
```

**Global exception handling** in ASP.NET Core centralizes error handling:
- `app.UseExceptionHandler()` — catches all unhandled exceptions.
- `IExceptionHandler` (.NET 8+) — strongly-typed handler registration.
- Middleware-based exception handling for custom responses.

### 🔹 Why
Custom exceptions let you carry structured error data through the call stack. Global handling ensures no unhandled exception leaks internal details to API consumers.

### 🔹 When
**Create custom exceptions for:** Domain-specific errors (business rule violations, not-found, conflict). NOT for validation (use FluentValidation results) or HTTP errors (use `Results.Problem()`).

**Global handling for:** Mapping exceptions to HTTP responses, logging, correlation IDs.

### 🔹 Example

```csharp
// .NET 8+ IExceptionHandler
public class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) => _logger = logger;

    public async ValueTask<bool> TryHandleAsync(
        HttpContext context, Exception exception, CancellationToken ct)
    {
        _logger.LogError(exception, "Unhandled exception");

        var (statusCode, title) = exception switch
        {
            NotFoundException => (404, "Resource not found"),
            ConflictException => (409, "Conflict"),
            ValidationException => (400, "Validation failed"),
            UnauthorizedException => (401, "Unauthorized"),
            _ => (500, "Internal server error")
        };

        context.Response.StatusCode = statusCode;
        await context.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = exception.Message,
            Instance = context.Request.Path
        }, ct);

        return true; // Exception handled
    }
}

// Registration
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
app.UseExceptionHandler();
```

### 🔹 Common Interview Traps

1. **"Throw exceptions for flow control"** — Anti-pattern. Exceptions are for exceptional cases, not expected outcomes. Use result types or return values for expected failures.
2. **"Should custom exceptions be serializable?"** — In .NET Core, `[Serializable]` is not needed. It was required in .NET Framework for remoting.
3. **"Catch `Exception` at every layer"** — No. Let exceptions bubble up. Only catch when you can handle, transform, or log meaningfully.
4. **"Use HTTP status codes as exceptions"** — Better to use middleware/filters to map domain exceptions to status codes. Keep domain layer HTTP-agnostic.

---

## Question 56: Retry Patterns and Polly

### 🔹 What
**Retry patterns** handle transient failures by automatically re-attempting failed operations. **Polly** (now integrated as `Microsoft.Extensions.Http.Resilience` in .NET 8) provides resilience patterns:
- **Retry** — Re-execute on failure with optional delays (linear, exponential, jitter).
- **Circuit Breaker** — Stop calling a failing service temporarily to let it recover.
- **Timeout** — Cancel operations that take too long.
- **Bulkhead** — Limit concurrent calls to prevent resource exhaustion.
- **Fallback** — Return a default value when all else fails.

### 🔹 Why
In distributed systems, transient failures are normal — network blips, temporary DB overload, service restarts. Without retries, every transient failure becomes a user-facing error.

### 🔹 When
**Retry for:** HTTP calls to external services, database connections, message queue operations.
**Don't retry:** Non-idempotent operations (unless you have exactly-once guarantees), 400-level HTTP errors (client errors won't fix themselves), authentication failures.

### 🔹 Example

```csharp
// .NET 8 — Microsoft.Extensions.Http.Resilience
builder.Services.AddHttpClient("payments")
    .AddStandardResilienceHandler(options =>
    {
        options.Retry.MaxRetryAttempts = 3;
        options.Retry.Delay = TimeSpan.FromMilliseconds(500);
        options.Retry.BackoffType = DelayBackoffType.Exponential;
        options.Retry.UseJitter = true;
        options.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(30);
        options.CircuitBreaker.FailureRatio = 0.5;
        options.AttemptTimeout.Timeout = TimeSpan.FromSeconds(5);
    });

// Manual retry with exponential backoff + jitter
public async Task<T> RetryAsync<T>(Func<Task<T>> operation, int maxRetries = 3)
{
    for (int i = 0; i <= maxRetries; i++)
    {
        try { return await operation(); }
        catch (Exception ex) when (i < maxRetries && IsTransient(ex))
        {
            var delay = TimeSpan.FromMilliseconds(Math.Pow(2, i) * 100);
            var jitter = TimeSpan.FromMilliseconds(Random.Shared.Next(0, 100));
            await Task.Delay(delay + jitter);
        }
    }
    throw new UnreachableException(); // Compiler satisfaction
}
```

### 🔹 Common Interview Traps

1. **"Always retry on failure"** — Only retry on TRANSIENT failures. Retrying a 400 Bad Request or a validation error is pointless and potentially dangerous.
2. **"Fixed delay retries"** — Bad practice. Use exponential backoff with jitter to avoid thundering herd (all clients retrying simultaneously).
3. **"Circuit breaker vs retry"** — They're complementary. Retry handles individual failures. Circuit breaker detects systematic failure and stops trying, preventing cascade failures.
4. **Idempotency**: Retries only work safely for idempotent operations. A payment charge that's retried could result in double charges without idempotency keys.
