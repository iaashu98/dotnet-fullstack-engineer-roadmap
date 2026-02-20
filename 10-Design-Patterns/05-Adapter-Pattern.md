# Adapter Pattern in .NET Backend Systems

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

**Business Problem: Integrating Legacy Systems with a Modern Logging Infrastructure**

Your company is migrating to a modern, centralized observability stack utilizing OpenTelemetry and Serilog (`ILogger<T>`). All new microservices are built natively against the `Microsoft.Extensions.Logging` abstractions.

However, you must integrate a massive, mission-critical legacy internal NuGet package (`Enterprise.Billing.CalculationEngine`) that was written in .NET Framework 4.5. 

This legacy engine internally depends on a proprietary, antiquated logging interface called `IEnterpriseLogWriter`. The legacy code expects methods like `WriteFatalEvent(int eventId, XmlDocument payload)` and `AuditTrailWrite(string userName, string action)`. 

You absolutely cannot modify the legacy `Enterprise.Billing.CalculationEngine` NuGet package. You also refuse to pollute your shiny new .NET 8 modern microservice with XML payloads and `IEnterpriseLogWriter` implementations just to satisfy this one component.

You need a way to make the modern `ILogger<T>` (which your app uses) act as the `IEnterpriseLogWriter` (which the legacy engine expects) so they can work together seamlessly.

⸻

### 2. THE CODE SMELL / PROBLEM SHAPE

⸻

The classic mistake is rewriting or polluting your core modern service to appease the legacy requirement, resulting in "Vendor Lock-In" or "Domain Bleed."

**The "Leaky Abstraction" Approach:**

```csharp
// The Legacy interface we are FORCED to use by the 3rd party package
public interface IEnterpriseLogWriter
{
    void WriteFatalEvent(int eventId, string xmlPayload);
    void AuditTrailWrite(string userName, string action);
}

// THE SMELL: The modern application layer is forced to implement 
// legacy concepts, dragging XML and weird method names into .NET 8.
public class MyModernAppCustomOldLogger : IEnterpriseLogWriter
{
    private readonly ILogger<MyModernAppCustomOldLogger> _modernLogger;

    public MyModernAppCustomOldLogger(ILogger<MyModernAppCustomOldLogger> modernLogger)
    {
        _modernLogger = modernLogger;
    }

    // Leaking XML serialization into the edge of our clean architecture
    public void WriteFatalEvent(int eventId, string xmlPayload)
    {
        _modernLogger.LogCritical("Legacy Fatal Event {EventId}: {Payload}", eventId, xmlPayload);
    }

    public void AuditTrailWrite(string userName, string action)
    {
        _modernLogger.LogInformation("Audit: {User} performed {Action}", userName, action);
    }
}

// In the Business Service
public class BillingProcessor 
{
    // The Smell: The modern service now has to instantiate legacy things 
    // or register legacy interfaces in the primary DI container.
    public BillingProcessor(ILogger<BillingProcessor> logger)
    {
        var legacyLogger = new MyModernAppCustomOldLogger(logger); // Tight coupling!
        var engine = new LegacyBillingEngine(legacyLogger); 
    }
}
```

**Why it works initially:** 
The legacy engine gets the interface it wants, and the modern logs appear in Datadog or Splunk.

**Why it becomes a maintenance nightmare:**
*   **Domain Bleed:** Creating `MyModernAppCustomOldLogger` means the application domain now knows about the specific quirks of the legacy system.
*   **DI Container Pollution:** If multiple services need this engine, the DI container becomes cluttered with registrations for `IEnterpriseLogWriter`, which confuses new developers who should only be using `ILogger`.
*   **Tight Coupling / Breaking Clean Architecture:** If the company finally replaces the legacy billing engine next year, you have to rip out `IEnterpriseLogWriter` and its implementations from your modern application logic.

⸻

### 3. PATTERN RECOGNITION TRIGGERS

⸻

**Mental signals that scream "Use the Adapter Pattern":**
*   "I have an existing, pristine interface (`Target`) in my application, but the 3rd party library/legacy code I just downloaded dictates a completely different interface (`Adaptee`)."
*   "I need a square peg to fit into a round hole without changing the peg or the hole."
*   "To make these two systems talk, I need to translate Method A into Method B, convert XML to JSON, and swallow an incompatible Exception type."
*   "I want to protect my Domain / Core layer from the specific data structures required by an external framework."

**Keywords in Requirements:**
*   "Shim"
*   "Wrapper"
*   "Translator"
*   "Bridging old to new"
*   "Anti-Corruption Layer (ACL)"

**When NOT to use it:**
*   **When creating a brand new interface from scratch:** If you control both sides of the code (the caller and the callee), just refactor the code so the interfaces match. Adapters are for when you *cannot* change one of the sides.
*   **When adding behavior:** If you want to add caching or logging to an existing interface, use the **Decorator Pattern**. The Adapter is purely for *translating* between two *incompatible* interfaces, not augmenting an existing one.

⸻

### 4. REFACTORED DESIGN (REALISTIC C#)

⸻

We will create an Adapter that acts as a translator. It implements the interface the client *expects* (Target), but inside, it maps the calls to the interface we *actually have* (Adaptee).

**1. The "Adaptee" (The Modern Tool We Want to Use):**
```csharp
// Microsoft's modern ILogger<T>
using Microsoft.Extensions.Logging;
```

**2. The "Target" (The Legacy Interface We Must Satisfy):**
```csharp
// From the 3rd party NuGet package (we cannot change this)
public interface IEnterpriseLogWriter
{
    void WriteFatalEvent(int eventId, string xmlPayload);
    void AuditTrailWrite(string userName, string action);
}
```

**3. The Adapter (The Translator mechanism):**
We implement the `Target` interface, and we inject the `Adaptee`. 

```csharp
public class ModernLoggerEnterpriseAdapter : IEnterpriseLogWriter
{
    private readonly ILogger _logger;

    // We take the Adaptee (ILogger) via Dependency Injection
    public ModernLoggerEnterpriseAdapter(ILoggerFactory loggerFactory)
    {
        // We create a specific category for the legacy engine logs
        _logger = loggerFactory.CreateLogger("LegacyBillingEngine");
    }

    // Translate the Target method into the Adaptee method
    public void WriteFatalEvent(int eventId, string xmlPayload)
    {
        // 1. We adapter the data format (XML -> Structured JSON/Properties)
        var parsedPayload = ParseXmlToDictionary(xmlPayload);
        
        // 2. We adapt the method call
        using (_logger.BeginScope(new Dictionary<string, object> { ["LegacyEventId"] = eventId }))
        {
            _logger.LogCritical("Legacy Billing Engine Fatal Error. Data: {@Payload}", parsedPayload);
        }
    }

    public void AuditTrailWrite(string userName, string action)
    {
        _logger.LogInformation("Legacy Audit -> User: {UserName}, Action: {Action}", userName, action);
    }

    private Dictionary<string, string> ParseXmlToDictionary(string xml)
    {
        // XML parsing logic hidden from the rest of the application
        return new Dictionary<string, string>(); 
    }
}
```

**4. The Dependency Injection Setup (The Factory/Composition Root):**
We configure DI so the legacy engine gets the Adapter, but the primary application doesn't even know `IEnterpriseLogWriter` exists.

```csharp
// In Program.cs
// 1. Register the adapter itself
builder.Services.AddTransient<IEnterpriseLogWriter, ModernLoggerEnterpriseAdapter>();

// 2. Register the legacy engine, utilizing the adapter
builder.Services.AddTransient<LegacyBillingEngine>(provider => 
{
    var adapter = provider.GetRequiredService<IEnterpriseLogWriter>();
    return new LegacyBillingEngine(adapter);
});
```

⸻

### 5. PERFORMANCE & TRADE-OFF ANALYSIS

⸻

*   **Runtime Overhead:** The primary overhead is the data translation (e.g., parsing the XML payload to pass structured data to the modern logger). The virtual method dispatch overhead of the Adapter class itself is irrelevant.
*   **Memory Allocation:** If the adapter performs heavy transformation (JSON serialization, mapping arrays, boxing/unboxing legacy types), it can create garbage collection pressure if called thousands of times per second. 
*   **Testability:** Phenomenal. You can unit test the Adapter independently to ensure `WriteFatalEvent` properly maps to `_logger.LogCritical` without having to run the actual legacy engine.
*   **Cognitive Complexity:** It adds an extra layer of indirection. A developer stepping through the legacy code will jump into the Adapter before arriving at the actual modern logger.
*   **When it hurts scalability:** If the `Target` interface is synchronous (`void Write()`) but the `Adaptee` requires asynchronous execution (`async Task LogAsync()`), the Adapter forces you into a "sync-over-async" anti-pattern (`.GetAwaiter().GetResult()`), which can destroy thread-pool availability and cripple scalability.

⸻

### 6. WHERE THIS EXISTS IN REAL .NET

⸻

The Adapter pattern is ubiquitous in .NET when bridging legacy abstractions with modern DI, or crossing boundaries between BCL primitives and 3rd party tools:

*   **`IHttpContextAccessor`:** In older ASP.NET, `HttpContext.Current` was a static property. Modern ASP.NET Core uses injected services. When migrating old libraries that demand the static context, you often create an Adapter that internally leverages `IHttpContextAccessor` to bridge the gap.
*   **Dapper / ADO.NET:** Dapper acts as an adapter. Your application works with strongly-typed C# objects (Target). The underlying SQL database operates on `IDataReader` and `DbCommand` raw bytes (Adaptee). Dapper is the adapter that maps between them.
*   **`ILoggerProvider` Implementations:** Libraries like Serilog provide `SerilogLoggerProvider` which implements Microsoft's `ILoggerProvider` interface. It adapts Microsoft's logging extension methods to Serilog's internal logging sinks.
*   **Anti-Corruption Layers (ACL in DDD):** The fundamental concept of an ACL in Domain-Driven Design is just the Adapter Pattern applied at the macro/architectural level. It translates the ubiquitous language of an external bounded context into the ubiquitous language of your internal bounded context.

⸻

### 7. INTERVIEW LENS (60-SECOND EXPLANATION)

⸻

**The 60-Second Explanation:**
"The Adapter pattern solves the problem of incompatible interfaces. It acts as a translator between two systems that need to communicate but cannot be modified to share the same contract. In a modern .NET backend, we frequently use Adapters as an Anti-Corruption Layer to integrate 3rd-party SaaS SDKs or legacy NuGet packages. By wrapping the external dependency in an Adapter that mirrors our pristine, internal domain interfaces, we ensure that external quirks—like returning XML instead of JSON, or using synchronous methods—are strictly contained within the Adapter layer. This protects our core application from domain bleed, honors the Dependency Inversion Principle, and makes replacing the external vendor in the future as simple as writing a new Adapter."

**Typical Follow-Up Questions:**
*   *"What is the difference between Adapter and Decorator?"*
    *   **Answer:** Intent. A Decorator takes an interface and *adds behavior* (logging, caching) while maintaining the *exact same interface*. An Adapter takes one interface and *changes it into a totally different interface* to enable compatibility.
*   *"What is the difference between Adapter and Facade?"*
    *   **Answer:** A Facade acts as a simplified, high-level gateway to a complex subsystem of dozens of interacting classes (e.g., providing a single `Purchase()` method over a subsystem of Inventory, Billing, and Shipping). An Adapter simply translates one incompatible interface into another expected interface.
*   *"What do you do if the Adapter requires async but the Target interface is sync?"*
    *   **Answer:** This is a classic architectural trap. "Sync-over-async" leads to thread-pool starvation. If you cannot change the Target interface to be `Task` returning, you must use a Fire-and-Forget background queue (e.g., `Channel<T>`) inside the Adapter, or fall back to blocking calls with extreme caution regarding deadlocks.
