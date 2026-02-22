# Section 10: Design Patterns - Strategy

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

**Business Problem: Multi-Provider Payment Processing Pipeline**

In a global e-commerce platform, the checkout backend receives a `PaymentRequest`. Depending on the user's region, currency, and risk score, the payment must be routed to completely different payment providers:

*   **Credit Cards:** Handled via Stripe (requires tokenization, 3D Secure validation, complex JSON payloads).
*   **PayPal:** Handled via their REST API (requires OAuth token negotiation, redirection URLs).
*   **Buy-Now-Pay-Later (Klarna):** Requires a background credit check, line-item breakdown of the cart, and shipping address verification before authorization.
*   **Bank Transfer (SEPA):** Asynchronous flow, requires generating an IBAN reference and pushing a message to a Kafka topic to wait for a webhook settlement days later.

While the *goal* is the same (authorize the payment and return a success/failure result to the order engine), the *internal mechanism, dependencies, and validation rules* for each payment method are entirely different. 

⸻

### 2. THE CODE SMELL / PROBLEM SHAPE

⸻

Developers initially solve this by shoving everything into a single `PaymentService`. This is a classic violation of multiple SOLID principles.

```csharp
public class PaymentService
{
    // The "Fat Constructor" Code Smell
    private readonly IStripeClient _stripe;
    private readonly IPayPalTokenClient _paypalToken;
    private readonly IKlarnaApi _klarna;
    private readonly IKafkaProducer _kafka;
    private readonly ILogger<PaymentService> _logger;

    public PaymentService(IStripeClient stripe, IPayPalTokenClient paypalToken, /* ... 5 more ... */)
    {
        // ...
    }

    public async Task<PaymentResult> ProcessPaymentAsync(PaymentRequest request)
    {
        if (request.Method == PaymentMethod.CreditCard)
        {
            // 200 lines of Stripe mapping, HTTP calls, exception handling
            var token = await _stripe.CreateTokenAuthAsync(request.CardDetails);
            return await _stripe.ChargeAsync(token, request.Amount);
        }
        else if (request.Method == PaymentMethod.PayPal)
        {
            // 150 lines of PayPal logic
            var authToken = await _paypalToken.GetTokenAsync();
            return await _paypal.ExecutePaymentAsync(authToken, request.Amount);
        }
        else if (request.Method == PaymentMethod.Klarna)
        {
            // 300 lines of Klarna validation for basket items
        }
        else if (request.Method == PaymentMethod.Sepa)
        {
            // Kafka message generation
        }
        
        throw new NotSupportedException("Payment method not supported");
    }
}
```

**Why it works initially:** 
When it was just Stripe and PayPal, a single `if/else` was easy to read top-to-bottom.

**Why it becomes a maintenance nightmare:**
*   **Violation of Single Responsibility Principle (SRP):** `PaymentService` now knows about Stripe's HTTP nuances, Klarna's basket validation, and Kafka serialization.
*   **Violation of Open/Closed Principle (OCP):** To add "Apple Pay", you have to open this core class, modify the `switch`, add a new injected dependency into the constructor, and risk breaking Stripe.
*   **Fat Constructor / Memory Bloat:** Every time this class is resolved, the DI container resolves the dependencies for *all* providers (Kafka, Stripe, PayPal), even though a single request only uses one.
*   **Merge Conflict Hell:** Multiple teams working on different payment integrations are constantly colliding in `PaymentService.cs`.
*   **The Mocking Nightmare (Testability):** To write a unit test for the `CreditCard` branch, you are forced to supply mock objects for `IPayPalTokenClient`, `IKlarnaApi`, and `IKafkaProducer`. Adding a new payment method tomorrow breaks the constructor signature across all your existing unit tests.

⸻

### 3. PATTERN RECOGNITION TRIGGERS

⸻

**Mental signals that scream "Use the Strategy Pattern":**
*   "To support this new requirement, I have to add another branch to an already massive `switch` statement that dictates *how* an operation is performed."
*   "My class constructor takes 10+ interfaces, but any single method execution only utilizes 2 of them."
*   "There are multiple ways to do X, and the decision of which way to do it is determined at runtime based on the input request."
*   Code analysis tools warn about high **Cyclomatic Complexity** or **Divergent Change** (one class changing for many different, unrelated reasons).

**Keywords in Requirements:**
*   "Pluggable algorithms"
*   "Rule engine"
*   "Different providers for X depending on the tenant/customer"
*   "Calculates differently if..."

**When NOT to use it:**
*   **Over-engineering trap:** If the differences are purely *data* (e.g., Tax is 5% in NY and 7% in CA), do not create `NewYorkTaxStrategy` and `CaliforniaTaxStrategy`. Use configuration and data-driven design. The Strategy Pattern is for when the **code path / algorithm / dependencies** actually differ.
*   If the exact same dependencies and exact same HTTP call are used, but merely the payload ID changes, skip the Strategy pattern.

⸻

### 4. REFACTORED DESIGN (REALISTIC C#)

⸻

Using .NET 8 idioms (specifically **Keyed Dependency Injection**), we can eliminate the switch statement entirely and make the architecture fully modular.

**1. The Strategy Interface:**
```csharp
public interface IPaymentProcessorStrategy
{
    // The shared contract
    Task<PaymentResult> ProcessAsync(PaymentRequest request, CancellationToken ct);
}
```

**2. The Concrete Strategies:**
```csharp
public class StripePaymentStrategy : IPaymentProcessorStrategy
{
    private readonly IStripeClient _stripe;
    // Only injects what Stripe needs
    public StripePaymentStrategy(IStripeClient stripe) => _stripe = stripe;

    public async Task<PaymentResult> ProcessAsync(PaymentRequest request, CancellationToken ct)
    {
        // Stripe-specific logic
        return PaymentResult.Success();
    }
}

public class KlarnaPaymentStrategy : IPaymentProcessorStrategy
{
    private readonly IKlarnaApi _klarna;
    // Only injects what Klarna needs
    public KlarnaPaymentStrategy(IKlarnaApi klarna) => _klarna = klarna;

    public async Task<PaymentResult> ProcessAsync(PaymentRequest request, CancellationToken ct)
    {
        // Klarna-specific logic
        return PaymentResult.Success();
    }
}
```

**3. Dependency Injection Setup (.NET 8 Keyed Services):**
```csharp
// Program.cs or DependencyInjection.cs
builder.Services.AddKeyedScoped<IPaymentProcessorStrategy, StripePaymentStrategy>(PaymentMethod.CreditCard);
builder.Services.AddKeyedScoped<IPaymentProcessorStrategy, KlarnaPaymentStrategy>(PaymentMethod.Klarna);
builder.Services.AddKeyedScoped<IPaymentProcessorStrategy, PayPalPaymentStrategy>(PaymentMethod.PayPal);

builder.Services.AddScoped<PaymentContext>();
```

**4. The Context / Orchestrator Class:**
Instead of a massive switch, the context just resolves the right strategy.

```csharp
public class PaymentContext
{
    private readonly IServiceProvider _serviceProvider;

    public PaymentContext(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
    }

    public async Task<PaymentResult> ExecutePaymentAsync(PaymentRequest request, CancellationToken ct)
    {
        // .NET 8 Keyed DI allows instant O(1) retrieval of the exact strategy
        var strategy = _serviceProvider.GetKeyedService<IPaymentProcessorStrategy>(request.Method);
        
        if (strategy == null)
        {
            throw new NotSupportedException($"Payment method {request.Method} is not configured.");
        }

        // Delegate to the strategy
        return await strategy.ProcessAsync(request, ct);
    }
}
```
*(Note for older codebases: If not using .NET 8, the standard approach is injecting `IEnumerable<IPaymentProcessorStrategy>` and adding a `bool CanProcess(PaymentMethod type)` method to the interface, finding the correct one via `.First(s => s.CanProcess(request.Method))`.)*

⸻

### 5. PERFORMANCE & TRADE-OFF ANALYSIS

⸻

*   **Virtual Dispatch Cost:** Moving from a procedural `switch` statement to an interface call introduces virtual method dispatch. In 99.9% of backend web systems (especially those crossing network boundaries to APIs or databases), this microscopic CPU cost is entirely negligible.
*   **DI Container & Allocation Impact:** 
    *   *Without Keyed DI (.NET 7 and older):* Resolving `IEnumerable<IPaymentProcessorStrategy>` creates an array allocation on every request and instantiates *all* strategies (if registered as Transient/Scoped). This can hurt memory and latency if dependencies are heavy.
    *   *With Keyed DI (.NET 8+):* Very high performance. It explicitly instantiates *only* the single strategy requested, saving massive DI resolution trees and preventing garbage collection pressure.
*   **Testability:** Incredible improvement. You can unit test `StripePaymentStrategy` completely independently. No more mocking 15 irrelevant interfaces just to test the Credit Card branch.
*   **Cognitive Complexity:** It decreases the complexity of the god-class, but increases the *surface area* of the codebase. A developer tracing a bug must now know how to navigate abstract interfaces and understand DI registration, rather than reading a single file top-to-bottom.
*   **The Captive Dependency Trap (DI Risk):** When registering strategies, you must align lifetimes perfectly. A common mistake is registering an `IPaymentStrategy` as a `Singleton` (because it has no internal class fields), while it injects an EF Core `DbContext` (`Scoped`) to log transactions. This creates a captive dependency exception at runtime or silent thread-safety bugs under load.

⸻

### 6. WHERE THIS EXISTS IN REAL .NET

⸻

The Strategy pattern is foundational to how modern .NET is built. You write strategies every day without realizing it:

*   **Authentication (ASP.NET Core):** The framework has an `IAuthenticationHandler`. Depending on the scheme ("Bearer", "Cookies", "OpenIdConnect"), the `AuthenticationMiddleware` delegates the request to `JwtBearerHandler` or `CookieAuthenticationHandler`.
*   **Exception Handling (.NET 8+):** The new `IExceptionHandler` interface allows you to register multiple custom exception handlers (strategies). The middleware iterates through them until one returns `true`, indicating it handled the fault.
*   **Logging:** `ILoggerProvider` is a strategy. `ConsoleLoggerProvider` and `EventLogLoggerProvider` are concrete strategies. The logging factory iterates through them and applies the logging algorithm for each destination.
*   **Output Caching / Response Compression:** Pluggable algorithms for *how* to compress a response (GZip vs Brotli) are implemented as strategies (`ICompressionProvider`).
*   **Options Pattern Validation:** `IValidateOptions<T>` lets developers plug in multiple different validation strategies (Data Annotations, IValidatableObject, custom logic) that process options before they are injected.

⸻

### 7. INTERVIEW LENS (60-SECOND EXPLANATION)

⸻

**The 60-Second Explanation:**
"The Strategy pattern solves the problem of massive, brittle conditional logic by extracting varying algorithms into separate classes that share a common interface. Instead of a single 'God Class' with a 500-line switch statement determining *how* a payment is processed based on the provider, the Context class looks up the right `IPaymentStrategy` implementation at runtime and delegates the work. In modern .NET, we achieve this beautifully using Keyed Dependency Injection, which prevents 'fat constructors' and perfectly aligns with the Open/Closed Principle. Adding a new provider simply means writing a new class and adding one line to the DI container, touching absolutely zero existing code."

**Typical Follow-Up Questions:**
*   *"What is the difference between Strategy and Factory?"*
    *   **Answer:** Factory is a creational pattern (its job is to *build* the actual objects to be used). Strategy is a behavioral pattern (its job is to *execute* the algorithm). They are often combined—a Factory is usually what looks at the input data to decide *which* Strategy object to return.
*   *"Is Strategy just an Interface?"*
    *   **Answer:** No. An interface defines a contract (e.g., `IRepository` represents data access). The Strategy Pattern uses interfaces to represent *interchangeable algorithms* (e.g., `ICalculateDiscount`, `IPaymentStrategy`). It’s about behavioral substitution at runtime, not just decoupling.
*   *"How does this fit into Clean Architecture?"*
    *   **Answer:** The `IPaymentStrategy` interface sits in the core Application layer, representing the domain's capability. The precise implementations (`StripeStrategy`, `KlarnaStrategy`) sit in the Infrastructure layer. The DI container wires them up at the outermost API layer, ensuring the core business logic remains blissfully unaware of Stripe's HTTP nuances.
