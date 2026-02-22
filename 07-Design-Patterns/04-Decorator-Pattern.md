# Decorator Pattern in .NET Backend Systems

> **Design Patterns Interview Guide**  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents
1. [Real-World Backend Scenario](#1-real-world-backend-scenario)
2. [The Code Smell / Problem Shape](#2-the-code-smell--problem-shape)
3. [Pattern Recognition Triggers](#3-pattern-recognition-triggers)
4. [Refactored Design (Realistic C#)](#4-refactored-design-realistic-c)
5. [Performance & Trade-Off Analysis](#5-performance--trade-off-analysis)
6. [Where This Exists in Real .NET](#6-where-this-exists-in-real-net)
7. [Interview Lens (60-Second Explanation)](#7-interview-lens-60-second-explanation)

---

⸻

### 1. REAL-WORLD BACKEND SCENARIO

⸻

**Business Problem: Extensible API Gateway Routing (Caching, Logging, Resilience)**

You are building an internal API Gateway for a cluster of microservices. The core requirement is simple: accept an HTTP request, forward it to a downstream service, and return the response (`IHttpForwarder`).

However, the non-functional requirements keep piling up from the operations team:
*   "We need to log every request and response payload to Application Insights."
*   "We need to cache idempotent GET requests for 60 seconds to reduce DB load."
*   "We need to add a Polly retry policy for transient 503 errors from the downstream services."
*   "Oh, and for the specific 'Payments' microservice, we *must not* cache or log the payloads due to PCI compliance, but we *do* need the retry policy."

You have a single core interface (`IHttpForwarder`) doing the actual work, but you need to dynamically layer cross-cutting concerns (concerns that wrap the operation) without modifying the core forwarding logic.

⸻

### 2. THE CODE SMELL / PROBLEM SHAPE

⸻

The classic mistake is cramming all cross-cutting concerns directly into the core class or creating a tangled web of inheritance.

**The "Inheritance Hell" Approach:**
```csharp
public class HttpForwarder : IHttpForwarder 
{
    public virtual async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        // Core routing logic...
    }
}

// Requirement 1: Add Logging
public class LoggingHttpForwarder : HttpForwarder
{
    public override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        _logger.LogInfo("Request...");
        var response = await base.SendAsync(request);
        _logger.LogInfo("Response...");
        return response;
    }
}

// Requirement 2: Add Caching AND Logging
public class CachedAndLoggedHttpForwarder : LoggingHttpForwarder
{
    public override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        if (_cache.TryGetValue(key, out var cached)) return cached;
        var response = await base.SendAsync(request);
        _cache.Set(key, response);
        return response;
    }
}
```

**Why it works initially:** 
When there is only one cross-cutting concern (e.g., just logging), inheriting from the base class and calling `base.SendAsync()` is quick.

**Why it becomes a maintenance nightmare:**
*   **Class Explosion:** To support all combinations of Logging, Caching, and Retries, you end up with classes like `LoggedCachedRetryingForwarder`, `LoggedRetryingForwarder`, `CachedRetryingForwarder`. It forces combinatorial explosion.
*   **Rigid Ordering:** Inheritance bakes the execution order at compile time. If you realize Caching should happen *before* Logging so you don't log cache hits, you have to rewrite the entire class hierarchy.
*   **Violation of the Single Responsibility Principle (SRP):** The core `HttpForwarder` (or its immediate derivations) starts accepting a massive constructor of `ILogger`, `IMemoryCache`, `IAsyncPolicy`, making it impossible to test the pure HTTP routing logic in isolation.

⸻

### 3. PATTERN RECOGNITION TRIGGERS

⸻

**Mental signals that scream "Use the Decorator Pattern":**
*   "I need to add behavior to an object *before* and *after* its main execution, but I don't want to touch the core class."
*   "I have cross-cutting concerns (logging, transactions, caching, retries, metrics) that need to be selectively applied to some implementations but not others."
*   "I am tempted to create a subclass just to override one method and wrap it in a `try/catch` or `Stopwatch`."
*   "The order of these wrappers needs to be configurable at startup."

**Keywords in Requirements:**
*   "Wrapper"
*   "Middleware pipeline"
*   "Interceptors"
*   "Cross-cutting concerns"

**When NOT to use it:**
*   **When behavior replaces, rather than wraps:** If the new requirement specifies "do this *instead* of that," you want the Strategy Pattern. Decorator is for "do this, *then* do that."
*   **When objects are deeply nested:** Creating chains 10 levels deep makes debugging a nightmare. If every request goes through 15 decorators, you likely need a dedicated Pipeline/Middleware architecture (like ASP.NET Core) rather than ad-hoc GoF decorators.

⸻

### 4. REFACTORED DESIGN (REALISTIC C#)

⸻

We will replace inheritance with composition. Every decorator implements the same interface as the component it decorates, and it *injects* the inner component via its constructor.

**1. The Core Interface and Implementation:**
```csharp
public interface IHttpForwarder
{
    Task<HttpResponseMessage> SendAsync(HttpRequestMessage request);
}

// The core business logic. Knows nothing about caching or logging.
public class HttpForwarder : IHttpForwarder
{
    private readonly HttpClient _client;
    public HttpForwarder(HttpClient client) => _client = client;

    public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        return await _client.SendAsync(request);
    }
}
```

**2. The Decorators:**
Each decorator takes `IHttpForwarder` in its constructor (the "inner" execution) and implements `IHttpForwarder` itself.

```csharp
public class LoggingForwarderDecorator : IHttpForwarder
{
    private readonly IHttpForwarder _inner;
    private readonly ILogger<LoggingForwarderDecorator> _logger;

    public LoggingForwarderDecorator(IHttpForwarder inner, ILogger<LoggingForwarderDecorator> logger)
    {
        _inner = inner;
        _logger = logger;
    }

    public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        _logger.LogInformation("Routing request to {Uri}", request.RequestUri);
        
        // Delegate to the inner component
        var response = await _inner.SendAsync(request);
        
        _logger.LogInformation("Received {StatusCode}", response.StatusCode);
        return response;
    }
}

public class CachingForwarderDecorator : IHttpForwarder
{
    private readonly IHttpForwarder _inner;
    private readonly IMemoryCache _cache;

    public CachingForwarderDecorator(IHttpForwarder inner, IMemoryCache cache)
    {
        _inner = inner;
        _cache = cache;
    }

    public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request)
    {
        if (request.Method != HttpMethod.Get) return await _inner.SendAsync(request);

        var cacheKey = request.RequestUri.ToString();
        return await _cache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(60);
            return await _inner.SendAsync(request);
        });
    }
}
```

**3. Dependency Injection Setup (Using Scrutor or generic DI extensions):**
Setting up decorators in native .NET DI historically required manual factory functions, but modern tools like Scrutor make it effortless. Alternatively, .NET 9 introduces native `Decorate` methods.

```csharp
// The base implementation
builder.Services.AddTransient<IHttpForwarder, HttpForwarder>();

// Wrapping it like an onion. 
// Outer layer: Logging
// Middle layer: Caching
// Core: HttpForwarder
builder.Services.Decorate<IHttpForwarder, CachingForwarderDecorator>();
builder.Services.Decorate<IHttpForwarder, LoggingForwarderDecorator>();
```
*Note: Because Logging is applied last here, it wraps Caching. A cache hit will log "Routing" and "Received" without the core HttpForwarder ever firing.*

⸻

### 5. PERFORMANCE & TRADE-OFF ANALYSIS

⸻

*   **Runtime Overhead & Allocation:** Each decorator adds a small allocation (the decorator class instance) when resolved by the DI container. Furthermore, `await`ing through multiple async decorators creates a deeper async state machine. In 99% of apps, this is completely unnoticeable, but in ultra-high throughput systems (100k+ RPS), deep decorator chains can cause noticeable garbage collection pressure.
*   **Virtual Dispatch Cost:** Calling interface methods triggers virtual dispatch. Again, practically irrelevant compared to the cost of actual HTTP I/O.
*   **Debugging Complexity (The "Onion" Problem):** This is the biggest trade-off. When an exception is thrown inside the core `HttpForwarder`, the stack trace will show `LoggingForwarderDecorator -> CachingForwarderDecorator -> HttpForwarder`. Developers unfamiliar with the pattern will spend time figuring out *which* concrete class is actually running.
*   **Testability:** Perfect. You can test `CachingForwarderDecorator` by passing it a mocked `IHttpForwarder` that simply returns a canned 200 OK. You verify exactly the caching behavior without spinning up an actual `HttpClient`.

⸻

### 6. WHERE THIS EXISTS IN REAL .NET

⸻

Decorator is the architectural backbone of cross-cutting concerns in .NET.

*   **ASP.NET Core Middleware Pipeline:** Technically an implementation of the Chain of Responsibility / Pipeline pattern, but conceptually functions exactly like decorators. `app.UseAuthentication()` wraps `app.UseAuthorization()`, which wraps the `Endpoints`.
*   **`DelegatingHandler` in `HttpClient`:** If you want to log HTTP requests, attach a bearer token, or implement Polly retries on an API client, you create a class inheriting from `DelegatingHandler` and attach it to the `HttpClient`. This is the exact GOF Decorator pattern applied to HTTP message processing.
*   **MediatR Behaviors (`IPipelineBehavior<TRequest, TResponse>`):** MediatR allows you to wrap standard Command/Query handlers with Pipeline Behaviors for validation, logging, and caching. This is the Decorator pattern applied to CQRS.
*   **System.IO Streams:** `GZipStream` takes a `FileStream` in its constructor. `CryptoStream` takes a `MemoryStream`. You decorate the base stream to add compression or encryption capabilities. This is the most famous textbook example.

⸻

### 7. INTERVIEW LENS (60-SECOND EXPLANATION)

⸻

**The 60-Second Explanation:**
"The Decorator pattern allows us to dynamically attach new responsibilities to an object at runtime without altering its underlying class. It solves the 'class explosion' problem associated with using inheritance for cross-cutting concerns like logging, caching, or transaction management. Instead of creating a `LoggedAndCachedService` subclass, we create separate `LoggingDecorator` and `CachingDecorator` classes that implement the same interface as the core component and inject the inner component via the constructor. This adheres perfectly to the Open/Closed Principle—we wrap the object like an onion to add behavior before and after execution, ensuring the core domain logic remains purely focused on business rules."

**Typical Follow-Up Questions:**
*   *"What is the difference between Decorator and Proxy?"*
    *   **Answer:** Intent. A Decorator *adds behavior* (like caching or logging) to an object. A Proxy *controls access* to an object (like a Lazy Proxy that delays instantiation until needed, or a Security Proxy that checks permissions before forwarding the call). Structurally, they look identical (both wrap an inner object matching an interface).
*   *"How is Decorator different from Strategy?"*
    *   **Answer:** Strategy changes *what* the component does (e.g., calculates tax via California rules vs New York rules). Decorator changes *how* the component executes from the outside (e.g., records a stopwatch timer before and after calculating the tax).
*   *"How does this relate to Clean Architecture?"*
    *   **Answer:** Decorators brilliantly keep Infrastructure out of the Application layer. You can write a pure `ProcessOrderUseCase` in the core of your app. Then, in the outermost API/Infrastructure layer, you can use the DI container to wrap it in an `EFCoreTransactionDecorator` and a `SerilogMetricsDecorator`. The core logic never takes a dependency on Entity Framework or Serilog.
