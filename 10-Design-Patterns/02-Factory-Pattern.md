# Factory Pattern in .NET Backend Systems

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

**Business Problem: Tenant-Specific ERP Integration Clients in a SaaS Platform**

Imagine a multi-tenant B2B SaaS platform for procurement. When a purchase order is approved in your system, it must be pushed to the tenant's own external ERP system. 

Each tenant uses a different ERP (SAP, Microsoft Dynamics 365, or NetSuite), and each requires vastly different initialization:
*   **SAP:** Requires building a SOAP client using a tenant-specific X.509 certificate and private key stored in Azure Key Vault.
*   **Dynamics 365:** Requires an `HttpClient` configured with a base URL and an MSAL OAuth token that must be negotiated right before sending.
*   **NetSuite:** Requires a specialized REST client using HMAC-SHA256 signature authentication based on tenant-specific consumer keys and secrets.

**The Crux of the Problem:**
You need an `IErpClient` to push the order. However, you **cannot** simply inject `IErpClient` into your `OrderService` constructor because the DI container at application startup has no idea *which* ERP the tenant uses, nor does it have the tenant's API keys or certificates. The object requires heavy, data-driven initialization at runtime.

⸻

### 2. THE CODE SMELL / PROBLEM SHAPE

⸻

Developers often solve this by mixing business logic (order processing) with complex creation logic (building HTTP clients, fetching certificates). 

```csharp
public class OrderService
{
    private readonly ITenantRepository _tenantRepo;
    private readonly IKeyVaultService _keyVault;
    private readonly IHttpClientFactory _httpClientFactory;
    
    // The class is bloated with dependencies it only needs for object creation!
    public OrderService(ITenantRepository tenantRepo, IKeyVaultService keyVault, IHttpClientFactory httpClientFactory)
    {
        // ...
    }

    public async Task ProcessOrderAsync(Guid tenantId, Order order)
    {
        // Business logic...
        order.Status = OrderStatus.Approved;

        // --- CREATION LOGIC LEAKING INTO BUSINESS LOGIC ---
        var tenantConfig = await _tenantRepo.GetErpConfigAsync(tenantId);
        IErpClient erpClient = null;

        if (tenantConfig.Provider == "SAP")
        {
            var cert = await _keyVault.GetCertificateAsync(tenantConfig.CertName);
            var binding = new BasicHttpBinding(BasicHttpSecurityMode.TransportWithMessageCredential);
            binding.Security.Message.ClientCredentialType = BasicHttpMessageCredentialType.Certificate;
            erpClient = new SapSoapClient(binding, new EndpointAddress(tenantConfig.Url), cert);
        }
        else if (tenantConfig.Provider == "Dynamics")
        {
            var client = _httpClientFactory.CreateClient();
            client.BaseAddress = new Uri(tenantConfig.Url);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tenantConfig.OAuthToken);
            erpClient = new DynamicsRestClient(client);
        }
        // else if (NetSuite)...

        // Finally back to business logic
        await erpClient.PushOrderAsync(order);
    }
}
```

**Why it works initially:** 
When you only had one integration, instantiating the client inline was quick and dirty.

**Why it becomes a maintenance nightmare:**
*   **Violation of the Single Responsibility Principle (SRP):** `OrderService` is managing the business lifecycle of an order *and* the nitty-gritty cryptographic and HTTP initialization of an external client.
*   **Constructor Bloat:** The `OrderService` now depends on `IKeyVaultService` and `IHttpClientFactory` just to bootstrap the client. The core domain layer is bleeding infrastructure dependencies.
*   **DRY Violation:** If the `InvoiceService` also needs to push data to the ERP, it has to duplicate this massive 30-line creation block.
*   **Impossible to Unit Test:** You cannot easily test `OrderService.ProcessOrderAsync` without mocking Azure Key Vault and bypassing complex HTTP binding logic.

⸻

### 3. PATTERN RECOGNITION TRIGGERS

⸻

**Mental signals that scream "Use the Factory Pattern":**
*   "I need a dependency to do my job, but I can't inject it via the constructor because its configuration is only known deep inside the method at runtime."
*   "My class is full of `new` keywords instantiating highly complex objects that require multiple external configuration lookups."
*   "Creating this object is as complicated as using it."
*   "Multiple services need the same complex object, and they are all copy-pasting the instantiation logic."

**Keywords in Requirements:**
*   "Tenant-specific connections"
*   "Dynamic provider resolution"
*   "Late-bound configuration"
*   "Client bootstrapping"

**When NOT to use it:**
*   **Over-engineering trap:** If you are just creating a simple DTO (`var response = new OrderResponse { Id = ... }`), do *not* build an `OrderResponseFactory`. Factories are for encapsulating complex *behavioral* object creation, not simple data structures.
*   If the DI container can naturally handle it (e.g., standard interface resolution with no runtime parameters), let the DI container be your factory.

⸻

### 4. REFACTORED DESIGN (REALISTIC C#)

⸻

We will extract the creation complexity into a dedicated `IErpClientFactory`.

**1. The Abstract Product:**
```csharp
public interface IErpClient
{
    Task PushOrderAsync(Order order);
}
```

**2. The Factory Interface and Implementation:**
```csharp
public interface IErpClientFactory
{
    // The Factory Method signature
    Task<IErpClient> CreateClientAsync(Guid tenantId);
}

public class ErpClientFactory : IErpClientFactory
{
    // The Factory now owns the infrastructure dependencies needed ONLY for creation
    private readonly ITenantRepository _tenantRepo;
    private readonly IKeyVaultService _keyVault;
    private readonly IHttpClientFactory _httpClientFactory;

    public ErpClientFactory(ITenantRepository tenantRepo, IKeyVaultService keyVault, IHttpClientFactory httpClientFactory)
    {
        _tenantRepo = tenantRepo;
        _keyVault = keyVault;
        _httpClientFactory = httpClientFactory;
    }

    public async Task<IErpClient> CreateClientAsync(Guid tenantId)
    {
        var config = await _tenantRepo.GetErpConfigAsync(tenantId);

        return config.Provider switch
        {
            "SAP" => await CreateSapClientAsync(config),
            "Dynamics" => CreateDynamicsClient(config),
            _ => throw new NotSupportedException($"ERP {config.Provider} not supported.")
        };
    }

    private async Task<IErpClient> CreateSapClientAsync(TenantConfig config)
    {
        var cert = await _keyVault.GetCertificateAsync(config.CertName);
        var binding = new BasicHttpBinding(BasicHttpSecurityMode.TransportWithMessageCredential);
        // ... binding setup ...
        return new SapSoapClient(binding, new EndpointAddress(config.Url), cert);
    }

    private IErpClient CreateDynamicsClient(TenantConfig config)
    {
        var client = _httpClientFactory.CreateClient("DynamicsOData");
        client.BaseAddress = new Uri(config.Url);
        return new DynamicsRestClient(client);
    }
}
```

**3. The Cleaned-Up Application Service:**
The `OrderService` is now completely ignorant of certificates, HTTP clients, and connection strings. It just asks for a client and uses it.

```csharp
public class OrderService
{
    private readonly IErpClientFactory _erpFactory;

    // Infrastructure dependencies are gone! Core business logic is isolated.
    public OrderService(IErpClientFactory erpFactory)
    {
        _erpFactory = erpFactory;
    }

    public async Task ProcessOrderAsync(Guid tenantId, Order order)
    {
        order.Status = OrderStatus.Approved;

        // 1. Delegate creation to the factory
        var erpClient = await _erpFactory.CreateClientAsync(tenantId);

        // 2. Execute business behavior
        await erpClient.PushOrderAsync(order);
    }
}
```

⸻

### 5. PERFORMANCE & TRADE-OFF ANALYSIS

⸻

*   **Runtime Overhead & Allocation Impact:** 
    *   *The Trap:* If `CreateClientAsync` does heavy work (fetching from DB, hitting Key Vault to download a certificate) every single time an order is processed, performance will tank.
    *   *The Fix:* Factories are often paired with caching. The `ErpClientFactory` should cache the constructed `IErpClient` (or at least the downloaded certificates and tokens) in a `ConcurrentDictionary<Guid, IErpClient>` to ensure that subsequent requests for the same tenant reuse the heavy TCP/HTTP connections.
*   **Virtual Dispatch Cost:** Negligible.
*   **Testability Improvement:** Massive. To test `OrderService`, you mock `IErpClientFactory` to return a dummy `IErpClient`. You no longer need to mock `HttpClient`, `IKeyVaultService`, or database configurations in your domain tests.
*   **DI Container Impact:** The Factory bridges the gap between static compile-time DI and dynamic runtime requirements. The DI container injects the Factory, and the Factory produces the runtime products.
*   **Cognitive Complexity:** It hides "glue code" away from the domain. Reading `OrderService` becomes trivial. However, debugging a connection issue requires diving into the Factory layer to see *how* the object was pieced together.

⸻

### 6. WHERE THIS EXISTS IN REAL .NET

⸻

.NET relies heavily on the Factory pattern to delay the creation of complex objects until runtime configuration is available:

*   **`IHttpClientFactory`:** The ultimate Microsoft example. You don't inject `HttpClient` directly because managing its socket lifecycle and DNS rotation is complex. You inject the factory, and say `CreateClient("GitHubApi")`. The factory handles the creation and handler pooling under the hood.
*   **`ILoggerFactory`:** Resolves the correct `ILogger<T>` category type dynamically.
*   **`IDbContextFactory<TContext>` (EF Core):** Extremely common in Blazor Server or Background Services when you need to spin up short-lived database contexts spanning multiple threads, rather than relying on the request-scoped context.
*   **`IServiceScopeFactory`:** Used in background workers (`IHostedService`) to manually create a DI scope so you can resolve scoped services outside of an HTTP request lifecycle.

⸻

### 7. INTERVIEW LENS (60-SECOND EXPLANATION)

⸻

**The 60-Second Explanation:**
"The Factory Pattern solves the problem of complex object creation bleeding into business logic. When an object—like a tenant-specific ERP client—requires heavy bootstrapping, database configuration lookups, or runtime parameters that aren't available to the DI container at startup, we delegate its creation to a Factory. Instead of our `OrderService` taking on the responsibility of fetching X.509 certificates and configuring HTTP bindings, it simply injects an `IErpClientFactory`. This strictly enforces the Single Responsibility Principle, removes infrastructure dependencies from our core domain, and makes our unit testing trivial by allowing us to mock the factory output."

**Typical Follow-Up Questions:**
*   *"What is the difference between Strategy and Factory?"*
    *   **Answer:** Factory is *creational* (how do I build this complex object?). Strategy is *behavioral* (which algorithm am I executing?). They often work together: A Factory might look at tenant configuration to build and return the correct Strategy.
*   *"If DI containers are already factories, why build your own?"*
    *   **Answer:** DI containers are fantastic for static graphs known at compile-time. But if the object creation depends on runtime state (e.g., retrieving a `TenantId` from an HTTP header, querying their API keys from a database, and then building the client), the classic DI container cannot handle it. That requires a custom Factory.
*   *"How does this relate to Clean Architecture?"*
    *   **Answer:** Factories are the gatekeepers that keep Infrastructure pollution out of the Application layer. The `OrderService` (Application layer) only knows about the `IErpClientFactory` and `IErpClient` interfaces. The concrete factory implementation naturally lives in the Infrastructure layer, referencing Azure Key Vault and specific HTTP clients securely out of sight.
