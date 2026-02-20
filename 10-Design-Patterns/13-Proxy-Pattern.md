# Proxy Pattern in .NET Backend Systems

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

**Business Problem: High-Cost 3rd-Party API Calls (Credit Scoring)**

Your fintech SaaS application has a workflow to evaluate automated loan applications. A critical step is fetching the user’s credit score from Experian or Equifax via an `ICreditScoreService`. 

There are two major problems with this downstream service:
1.  **Financial Cost:** Every single HTTP call to Experian costs $1.50.
2.  **Latency:** The Experian API frequently takes 3 to 5 seconds to respond.

The business rule states that a credit score is valid for 30 days. The core domain logic (`LoanApprovalService`) simply needs a credit score to run its approval algorithm. It shouldn't have to concern itself with Redis caching, cache invalidation, or guarding against duplicate $1.50 charges if the user clicks "Submit Loan" three times in a row. You need to *intercept* the call to the real service, control access to it, and potentially return a cached result without the `LoanApprovalService` ever knowing.

⸻

### 2. THE CODE SMELL / PROBLEM SHAPE

⸻

The classic mistake is polluting the core application logic with caching and access control, or creating a "God Service" that handles both the domain rules and the infrastructure optimization.

**The "Polluted Domain Service" Approach:**

```csharp
public class LoanApprovalService
{
    // SMELL: The core domain service is explicitly injected with infrastructure concerns (Redis)
    private readonly IExperianClient _experianApi;
    private readonly IDistributedCache _redis;

    public LoanApprovalService(IExperianClient experianApi, IDistributedCache redis)
    {
        _experianApi = experianApi;
        _redis = redis;
    }

    public async Task<bool> ApproveLoanAsync(Guid userId, decimal amount)
    {
        // SMELL: The domain logic is buried under 15 lines of caching boilerplate.
        string cacheKey = $"credit_score:{userId}";
        string cachedScore = await _redis.GetStringAsync(cacheKey);
        
        int creditScore;

        if (!string.IsNullOrEmpty(cachedScore))
        {
            creditScore = int.Parse(cachedScore);
        }
        else
        {
            // The expensive $1.50 call happens here
            creditScore = await _experianApi.FetchCreditScoreAsync(userId);
            
            await _redis.SetStringAsync(cacheKey, creditScore.ToString(), new DistributedCacheEntryOptions 
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(30)
            });
        }

        // --- PURE DOMAIN LOGIC ---
        if (creditScore > 750 && amount < 50000) return true;
        return false;
    }
}
```

**Why it works initially:** 
Writing the caching logic right before the HTTP call is the most direct way to solve the performance/cost problem.

**Why it becomes a maintenance nightmare:**
*   **Single Responsibility Principle (SRP) Violation:** The `LoanApprovalService` is now responsible for determining loan risk *and* managing Redis cache TTLs.
*   **Code Duplication:** When the business builds a new `MortgagePreApprovalService`, a developer has to copy-paste the exact same 15 lines of Redis caching boilerplate to avoid the $1.50 charge. If they forget, the company bleeds money.
*   **Testability:** Unit testing the loan approval logic now requires you to mock an `IDistributedCache` and navigate the `if/else` branching paths just to verify that "750 credit score approves $50,000".

⸻

### 3. PATTERN RECOGNITION TRIGGERS

⸻

**Mental signals that scream "Use the Proxy Pattern":**
*   "I need to control access to a heavy, expensive, or slow object without changing the interface that clients use to talk to it."
*   "I shouldn't instantiate this object or make this external call until the absolute last millisecond required (Lazy Initialization)."
*   "I want to intercept method calls to add caching, security access checks, or logging, but the client code shouldn't know the interception is happening."

**Keywords in Requirements:**
*   "Cache wrapper"
*   "Lazy loading"
*   "Access control / Authorization gateway"
*   "Remote stub"

**When NOT to use it:**
*   **When you are translating interfaces:** If you are trying to make `IXmlService` look like `IJsonService`, that is an **Adapter**, not a Proxy. A proxy explicitly implements the *exact same interface* as the real object.
*   **When chaining 10 different behaviors:** If you have caching, logging, metrics, and retries all happening in proxies, you are creating an "Onion" stack that is impossible to debug. For deep pipelines, rely on the **Decorator** pattern or ASP.NET Core Middleware. (Note: Structurally, Proxy and Decorator are virtually identical in C#, but their *intent* is different, as discussed below).

⸻

### 4. REFACTORED DESIGN (REALISTIC C#)

⸻

We will create a Caching Proxy. The client (`LoanApprovalService`) will inject `ICreditScoreService`. At runtime, the DI container will provide the Proxy. The Proxy will check the cache; only if there is a cache miss will the Proxy forward the call to the **Real Subject**.

**1. The Shared Interface (The Subject):**
```csharp
public interface ICreditScoreService
{
    Task<int> GetCreditScoreAsync(Guid userId);
}
```

**2. The Real Subject (The Expensive Implementation):**
```csharp
public class ExperianCreditScoreService : ICreditScoreService
{
    private readonly HttpClient _httpClient;
    
    public ExperianCreditScoreService(HttpClient httpClient) => _httpClient = httpClient;

    public async Task<int> GetCreditScoreAsync(Guid userId)
    {
        // This is the expensive $1.50 call taking 3 seconds.
        // It knows absolutely NOTHING about Redis or caching.
        var response = await _httpClient.GetFromJsonAsync<CreditResponse>($"/api/scores/{userId}");
        return response.Score;
    }
}
```

**3. The Proxy (The Interceptor):**
```csharp
public class CachedCreditScoreProxy : ICreditScoreService
{
    private readonly ICreditScoreService _realService;
    private readonly IDistributedCache _cache;

    // The Proxy takes the REAL service as a dependency, alongside the infrastructure
    public CachedCreditScoreProxy(ICreditScoreService realService, IDistributedCache cache)
    {
        _realService = realService;
        _cache = cache;
    }

    public async Task<int> GetCreditScoreAsync(Guid userId)
    {
        var cacheKey = $"credit_score:{userId}";
        var cachedData = await _cache.GetStringAsync(cacheKey);

        if (!string.IsNullOrEmpty(cachedData))
        {
            // The Interception: We short-circuit and never call the Real Subject
            return int.Parse(cachedData);
        }

        // Cache Miss: Delegate to the Real Subject
        int realScore = await _realService.GetCreditScoreAsync(userId);

        // Store it for 30 days to save money on the next call
        await _cache.SetStringAsync(cacheKey, realScore.ToString(), new DistributedCacheEntryOptions 
        {
            AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(30)
        });

        return realScore;
    }
}
```

**4. The Cleaned Application Service & DI Registration:**
```csharp
public class LoanApprovalService
{
    private readonly ICreditScoreService _creditService;

    // BEAUTIFUL: Purity restored. The service just asks for a score.
    public LoanApprovalService(ICreditScoreService creditService)
    {
        _creditService = creditService;
    }

    public async Task<bool> ApproveLoanAsync(Guid userId, decimal amount)
    {
        // To the service, this is just a method call. 
        // It doesn't know (or care) if it hit Redis in 5ms or Experian in 5 seconds.
        int creditScore = await _creditService.GetCreditScoreAsync(userId);

        if (creditScore > 750 && amount < 50000) return true;
        return false;
    }
}

// In Program.cs using Scrutor, or native manual registration
builder.Services.AddHttpClient<ICreditScoreService, ExperianCreditScoreService>();
builder.Services.Decorate<ICreditScoreService, CachedCreditScoreProxy>();
```

⸻

### 5. PERFORMANCE & TRADE-OFF ANALYSIS

⸻

*   **Virtual Dispatch Cost:** Minimal overhead. You pay the price of one extra method call through an interface, which is entirely negligible compared to hitting Redis or an external HTTP API.
*   **Memory Footprint:** The Proxy itself is lightweight, but if it holds onto a reference of a very heavy `_realService` that is never actually called (in a lazy loading proxy scenario), keeping the heavy object in memory defeats the purpose. *Solution:* Inject a `Lazy<ICreditScoreService>` or an `IServiceProvider` rather than the instance itself, so the real subject is only instantiated upon a cache miss.
*   **The Debugging Veil:** Because the Proxy perfectly impersonates the Real object, junior developers stepping through code often get "lost" when they press F11 and suddenly find themselves in a Redis cache check instead of the expected Domain logic.
*   **Testability:** Supremely enhanced. `LoanApprovalService` can now be tested with a simple mock `ICreditScoreService` that instantly returns `800`. The caching logic inside the Proxy can be tested entirely in isolation.

⸻

### 6. WHERE THIS EXISTS IN REAL .NET

⸻

The Proxy pattern is fundamental to almost all magic features in the .NET framework, heavily relying on the `System.Reflection.DispatchProxy` class or dynamic code generation (Castle.Core/DynamicProxy).

*   **Entity Framework Core (Lazy Loading):** When you enable lazy loading, EF Core doesn't return your actual `Customer` entity. It dynamically generates a Proxy class (`CustomerProxy`) at runtime that inherits from `Customer`. When you access the `virtual ICollection<Order> Orders` property, the proxy intercepts the getter and fires off a SQL query to load the related data just-in-time.
*   **WCF & gRPC Clients:** When you generate a gRPC client, you don't write the raw TCP socket logic. Generating the client creates a "Remote Proxy"—a local stub object that looks like a normal C# interface but secretly marshals the parameters over HTTP/2.
*   **Aspect-Oriented Programming (AOP):** Libraries like PostSharp or Castle.Core generate proxies at compile-time or runtime to automatically intercept method calls and apply overarching logic like transactions (`[Transaction]`) or logging.
*   **Refit:** The popular REST library Refit uses the Proxy pattern to dynamically generate an implementation of your custom `IGitHubApi` interface at runtime.

⸻

### 7. INTERVIEW LENS (60-SECOND EXPLANATION)

⸻

**The 60-Second Explanation:**
"The Proxy pattern provides a surrogate or placeholder object to control access to another underlying 'Real' object. It perfectly implements the exact same interface as the real object, making it completely transparent to the client. structurally, it's implemented by injecting the real subject into the Proxy's constructor. We use Proxies in backend systems to implement Lazy Loading, Caching, or Authorization without polluting the core domain logic with infrastructure concerns. For example, instead of a `LoanService` directly handling Redis cache misses and HTTP calls to Experian, we wrap the `ExperianClient` in a `CachingProxy`. The Domain layer is none the wiser, adhering perfectly to the Single Responsibility Principle and Clean Architecture boundaries."

**Typical Follow-Up Questions:**
*   *"What is the exact difference between Proxy and Decorator? Structurally they look identical."*
    *   **Answer:** The structure is virtually identical, but the **Intent** differs entirely. A **Decorator** is intended to *add behavior* to an object dynamically (e.g., adding logging before and after a method). A **Proxy** is intended to *control access* to an object (e.g., deciding whether to call the real object at all, supplying a cached value, or delaying initialization until the last possible second).
*   *"What is the difference between an Adapter and a Proxy?"*
    *   **Answer:** An Adapter translates an incompatible interface into a completely different interface (taking a square peg and making it fit a round hole). A Proxy strictly implements the *exact same interface* as the real object.
*   *"How does EF Core implement Proxies?"*
    *   **Answer:** EF Core generates proxies dynamically at runtime for Lazy Loading. It creates a derived class that overrides your `virtual` navigation properties. When you access the getter, the proxy intercepts the call and executes a SQL query to fetch the missing data before handing it over to the caller. This is why lazy-loaded properties in EF must always be `public virtual`.
