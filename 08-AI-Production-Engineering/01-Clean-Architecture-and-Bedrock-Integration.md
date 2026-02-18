# Sections 1 & 2: Clean Architecture & Bedrock Integration

> **Part 1 of 5** — Phase 2: AI RAG Implementation  
> Production-capable builder mode for .NET 8 / Semantic Kernel / AWS Bedrock

**Prerequisites:** You must have completed Phase 1. This guide assumes you understand LLMs, embeddings, RAG architecture, cosine similarity, context windows, and the roles of Semantic Kernel and AWS Bedrock.

This phase teaches implementation. Every code sample is explained line by line. Every design decision answers: **Why does this exist? What problem does it solve? What breaks if we skip it?**

---

## Table of Contents

### Section 1 — Clean Architecture for AI Integration
- [1.1 Where AI Sits in Layered Architecture](#11-where-ai-sits-in-layered-architecture)
- [1.2 Why AI Must Be Abstracted Behind Interfaces](#12-why-ai-must-be-abstracted-behind-interfaces)
- [1.3 Designing the Core Interfaces](#13-designing-the-core-interfaces)
- [1.4 Dependency Injection Strategy](#14-dependency-injection-strategy)
- [1.5 Why We Avoid SDK Leakage Into Controllers](#15-why-we-avoid-sdk-leakage-into-controllers)
- [1.6 Project Structure](#16-project-structure)

### Section 2 — Semantic Kernel and Bedrock Integration
- [2.1 NuGet Packages and Why Each Exists](#21-nuget-packages-and-why-each-exists)
- [2.2 Configuring the Kernel](#22-configuring-the-kernel)
- [2.3 Provider Abstraction in Practice](#23-provider-abstraction-in-practice)
- [2.4 Credential Strategy: Local vs IAM Role](#24-credential-strategy-local-vs-iam-role)
- [2.5 Model Selection Strategy](#25-model-selection-strategy)
- [2.6 Token Usage and Cost Awareness](#26-token-usage-and-cost-awareness)

---

## 1.1 Where AI Sits in Layered Architecture

In a standard .NET layered architecture, you have:

```
Presentation Layer    → Controllers, Minimal API endpoints
Application Layer     → Services, use cases, orchestration
Domain Layer          → Entities, value objects, business rules
Infrastructure Layer  → Database, HTTP clients, external APIs
```

> ⚠️ AI services (Bedrock, LLM calls, embedding calls) belong in the **INFRASTRUCTURE LAYER**. They are external service integrations — architecturally identical to calling Stripe, Twilio, or any third-party API.

### Why This Placement Matters

If you put Bedrock SDK calls directly in controllers, you create the same problem as putting `SqlConnection` in a controller: tight coupling to infrastructure, untestable code, and impossible provider swaps.

If you put AI logic in the domain layer, you violate the principle that domain logic should be pure and infrastructure-agnostic.

If you put AI logic in the application layer, you couple your orchestration to a specific AI provider.

| ❌ Wrong Placement | Problem |
|---|---|
| Bedrock SDK calls in **controllers** | Same as `SqlConnection` in a controller: tight coupling, untestable, impossible provider swaps |
| AI logic in **domain layer** | Violates principle that domain logic should be pure and infrastructure-agnostic |
| AI logic in **application layer** | Couples orchestration to a specific AI provider |

### ✅ Correct Architecture

```
Controller
  ──► calls IApplicationService (Application Layer)
    ──► calls IAIService interface (defined in Application Layer)
      ──► implemented by BedrockAIService (Infrastructure Layer)
        ──► uses AWS SDK + Semantic Kernel internally
```

The controller **never knows** that AI is involved. The application service works with **abstractions**. The infrastructure layer handles the messy details of SDK calls, serialization, and error handling.

---

## 1.2 Why AI Must Be Abstracted Behind Interfaces

Three concrete problems that interfaces solve:

**Problem 1: Testing.** You cannot unit test a controller that directly calls Bedrock. Each test would hit a real API, cost money, take seconds, and require AWS credentials. With an interface, you inject a mock that returns predefined responses.

**Problem 2: Provider Swap.** Today you use Claude via Bedrock. Next month, your team decides to try GPT-4 via Azure OpenAI. Without an abstraction, you rewrite every class that touches the LLM. With an interface, you write a new implementation and change one DI registration.

**Problem 3: Local Development.** Not every developer has AWS credentials or wants to burn tokens during development. An abstraction lets you create a `LocalAIService` that returns canned responses or calls a local model, switchable via configuration.

| Problem | Without Interface | With Interface |
|---------|-----------------|----------------|
| **Testing** | Each test hits a real API, costs money, takes seconds, requires AWS credentials | Inject a mock returning predefined responses |
| **Provider Swap** | Rewrite every class that touches the LLM | Write new implementation, change one DI registration |
| **Local Development** | Every developer needs AWS credentials and burns tokens | `LocalAIService` returns canned responses, switchable via configuration |

> ⚠️ **What breaks without abstraction:** Every class that calls the SDK becomes untestable, unswappable, and unmockable. Your AI integration becomes a **monolith welded to a single provider**.

---

## 1.3 Designing the Core Interfaces

There are three distinct AI capabilities in a RAG system. Each gets its own interface because each has different responsibilities, different scaling characteristics, and might use different models.

### Interface 1: `IEmbeddingService`

**Responsibility:** Convert text to a vector.

```csharp
public interface IEmbeddingService
{
    Task<float[]> GenerateEmbeddingAsync(
        string text,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<float[]>> GenerateEmbeddingsAsync(
        IReadOnlyList<string> texts,
        CancellationToken cancellationToken = default);
}
```

**Why two methods:** The single-text version is for query-time embedding (one user question). The batch version is for ingestion-time embedding (hundreds of document chunks). Batch calls are more efficient because they reduce network round-trips.

**Why `float[]` and not a custom type:** The vector is consumed by the vector database, which expects a raw numeric array. Wrapping it in a custom type adds indirection without semantic value. The `float` array IS the domain concept here.

| Design Decision | Rationale |
|----------------|-----------|
| **Two methods** | Single-text for query-time (one question). Batch for ingestion-time (hundreds of chunks). Batch reduces network round-trips |
| **`float[]` return** | The vector is consumed by the vector database, which expects a raw numeric array. Wrapping adds indirection without semantic value |

### Interface 2: `IRetrievalService`

**Responsibility:** Find relevant document chunks for a query.

```csharp
public interface IRetrievalService
{
    Task<IReadOnlyList<RetrievedDocument>> RetrieveAsync(
        string query,
        RetrievalOptions options,
        CancellationToken cancellationToken = default);
}

public sealed class RetrievedDocument
{
    public required string Content { get; init; }
    public required string SourceId { get; init; }
    public required double SimilarityScore { get; init; }
    public required Dictionary<string, string> Metadata { get; init; }
}

public sealed class RetrievalOptions
{
    public int TopK { get; init; } = 5;
    public double MinimumSimilarity { get; init; } = 0.75;
    public Dictionary<string, string>? MetadataFilters { get; init; }
}
```

**Why `RetrievalOptions` as a separate class:** It makes the API extensible without breaking changes. When you later add hybrid search, re-ranking, or namespace filtering, you add properties to this class instead of adding new method parameters.

**Why `SimilarityScore` is included:** The calling code needs to make decisions based on relevance quality. If all scores are below 0.5, you might want to return "I don't have enough information" instead of sending low-quality context to the LLM.

| Design Decision | Rationale |
|----------------|-----------|
| **`RetrievalOptions` as separate class** | Extensible without breaking changes — add hybrid search, re-ranking, namespace filtering as new properties |
| **`SimilarityScore` included** | Calling code needs relevance quality for decisions — if all scores < 0.5, return "I don't have enough information" |

### Interface 3: `ICompletionService`

**Responsibility:** Send a prompt to the LLM and get a response.

```csharp
public interface ICompletionService
{
    Task<CompletionResult> CompleteAsync(
        CompletionRequest request,
        CancellationToken cancellationToken = default);

    IAsyncEnumerable<string> StreamCompleteAsync(
        CompletionRequest request,
        CancellationToken cancellationToken = default);
}

public sealed class CompletionRequest
{
    public required string SystemPrompt { get; init; }
    public required string UserMessage { get; init; }
    public string? Context { get; init; }
    public double Temperature { get; init; } = 0.1;
    public int MaxTokens { get; init; } = 1024;
}

public sealed class CompletionResult
{
    public required string Text { get; init; }
    public required int InputTokens { get; init; }
    public required int OutputTokens { get; init; }
    public required TimeSpan Latency { get; init; }
}
```

**Why two methods (sync and streaming):** Synchronous completion is simpler for backend processing (batch jobs, internal services). Streaming is essential for user-facing endpoints where perceived latency matters. The `IAsyncEnumerable` return type integrates natively with ASP.NET Core's streaming response capabilities.

**Why `CompletionResult` includes token counts and latency:** These are operational metrics you need for cost tracking, rate limit management, and performance monitoring. Embedding them in the return type ensures they are always available without additional instrumentation.

**Why Temperature defaults to 0.1:** Phase 1 taught us that RAG systems need low temperature for grounded, faithful answers. The default encodes this architectural decision so developers do not accidentally use high temperature.

| Design Decision | Rationale |
|----------------|-----------|
| **Sync + streaming methods** | Sync for batch jobs/internal services. Streaming for user-facing endpoints (perceived latency). `IAsyncEnumerable` integrates natively with ASP.NET Core |
| **Token counts + latency in result** | Operational metrics for cost tracking, rate limit management, and performance monitoring — always available without extra instrumentation |
| **Temperature defaults to 0.1** | RAG systems need low temperature for grounded, faithful answers — encodes this architectural decision in the default |

---

## 1.4 Dependency Injection Strategy

All three interfaces are registered in the DI container at startup.

```csharp
builder.Services.AddSingleton<IEmbeddingService, BedrockEmbeddingService>();
builder.Services.AddSingleton<ICompletionService, BedrockCompletionService>();
builder.Services.AddScoped<IRetrievalService, PgVectorRetrievalService>();
```

### Why These Lifetimes

**`IEmbeddingService` as Singleton:** The embedding service is stateless. It wraps an HTTP client to Bedrock. The underlying `HttpClient` should be reused (to avoid socket exhaustion), so a singleton lifetime is appropriate.

**`ICompletionService` as Singleton:** Same reasoning. Stateless wrapper around an HTTP client.

**`IRetrievalService` as Scoped:** The retrieval service opens a database connection to PostgreSQL. Database connections should be scoped to the request to avoid connection leaks and ensure proper transaction management.

| Service | Lifetime | Why |
|---------|----------|-----|
| `IEmbeddingService` | **Singleton** | Stateless HTTP client wrapper. Reuse avoids socket exhaustion |
| `ICompletionService` | **Singleton** | Same reasoning — stateless wrapper around HTTP client |
| `IRetrievalService` | **Scoped** | Opens database connection to PostgreSQL. Scoped = proper transaction management, no connection leaks |

### Extension Method Pattern

```csharp
public static class AIServiceRegistration
{
    public static IServiceCollection AddAIServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.Configure<BedrockOptions>(
            configuration.GetSection("Bedrock"));
        services.Configure<PgVectorOptions>(
            configuration.GetSection("PgVector"));

        services.AddSingleton<IEmbeddingService, BedrockEmbeddingService>();
        services.AddSingleton<ICompletionService, BedrockCompletionService>();
        services.AddScoped<IRetrievalService, PgVectorRetrievalService>();

        return services;
    }
}

// In Program.cs:
builder.Services.AddAIServices(builder.Configuration);
```

> 💡 **Why an extension method:** It encapsulates all AI-related registrations in one place. When you add caching, retry policies, or health checks for AI services, they go into this method. `Program.cs` stays clean and readable.

---

## 1.5 Why We Avoid SDK Leakage Into Controllers

**SDK leakage** means a controller directly references types from the AWS SDK, Semantic Kernel, or any infrastructure library.

### ❌ Bad — SDK types in controller

```csharp
[ApiController]
public class ChatController : ControllerBase
{
    private readonly Kernel _kernel;  // Semantic Kernel type leaked!

    [HttpPost("ask")]
    public async Task<IActionResult> Ask(QuestionRequest request)
    {
        var result = await _kernel.InvokePromptAsync(request.Question);
        return Ok(result.ToString());
    }
}
```

**Problems with this:**

1. The controller now depends on `Microsoft.SemanticKernel` NuGet package. Any SDK update can break the controller.
2. You cannot test this without a configured Kernel, which requires a real LLM provider.
3. If you want to add caching, logging, or validation before the LLM call, you add it to the controller, violating single responsibility.
4. The controller knows implementation details (prompt format, model parameters) that belong in the service layer.

| Problem | Impact |
|---------|--------|
| Depends on `Microsoft.SemanticKernel` NuGet | Any SDK update can break the controller |
| Cannot test without configured Kernel | Requires a real LLM provider |
| Adding caching/logging/validation goes in controller | Violates single responsibility |
| Controller knows prompt format and model params | Implementation details leak up |

### ✅ Correct — Clean abstraction

```csharp
[ApiController]
public class ChatController : ControllerBase
{
    private readonly IChatService _chatService;

    public ChatController(IChatService chatService)
    {
        _chatService = chatService;
    }

    [HttpPost("ask")]
    public async Task<IActionResult> Ask(QuestionRequest request)
    {
        var response = await _chatService.AskAsync(
            request.Question,
            HttpContext.RequestAborted);

        return Ok(new { answer = response.Answer,
                        sources = response.Sources });
    }
}
```

The controller knows nothing about Semantic Kernel, Bedrock, or embeddings. It calls `IChatService`, which is an **APPLICATION LAYER** service that orchestrates the RAG pipeline. The controller only deals with HTTP concerns: request deserialization, response formatting, and cancellation token propagation.

---

## 1.6 Project Structure

Recommended solution structure for a RAG service:

```
RagService/
│
├── RagService.Api/                    (Presentation Layer)
│   ├── Controllers/
│   │   ├── ChatController.cs
│   │   └── IngestionController.cs
│   ├── Program.cs
│   ├── appsettings.json
│   ├── appsettings.Development.json
│   └── Dockerfile
│
├── RagService.Application/            (Application Layer)
│   ├── Interfaces/
│   │   ├── IChatService.cs
│   │   ├── IIngestionService.cs
│   │   ├── IEmbeddingService.cs
│   │   ├── IRetrievalService.cs
│   │   └── ICompletionService.cs
│   ├── Services/
│   │   ├── ChatService.cs             (orchestrates RAG pipeline)
│   │   └── IngestionService.cs        (orchestrates ingestion)
│   └── Models/
│       ├── CompletionRequest.cs
│       ├── CompletionResult.cs
│       ├── RetrievedDocument.cs
│       ├── RetrievalOptions.cs
│       └── ChatResponse.cs
│
├── RagService.Infrastructure/         (Infrastructure Layer)
│   ├── AI/
│   │   ├── BedrockEmbeddingService.cs
│   │   └── BedrockCompletionService.cs
│   ├── Storage/
│   │   ├── PgVectorRetrievalService.cs
│   │   └── DocumentRepository.cs
│   └── Configuration/
│       ├── BedrockOptions.cs
│       ├── PgVectorOptions.cs
│       └── AIServiceRegistration.cs
│
└── RagService.Tests/                  (Test Project)
    ├── Unit/
    └── Integration/
```

### Why This Structure

**Separation of concerns:** Each layer has clear responsibilities. The Api project references Application. Application defines interfaces. Infrastructure implements them. The dependency arrow points inward (Infrastructure → Application), never outward.

**Testability:** Unit tests for `ChatService` inject mock `IEmbeddingService`, mock `IRetrievalService`, and mock `ICompletionService`. No AWS credentials needed. No real API calls.

**Deployability:** The Api project produces the deployable artifact. Infrastructure is a class library that gets bundled into the Api's output.

| Principle | How It's Applied |
|-----------|-----------------|
| **Separation of concerns** | Each layer has clear responsibilities. Dependency arrow points inward (Infrastructure → Application), never outward |
| **Testability** | Unit tests inject mock `IEmbeddingService`, mock `IRetrievalService`, mock `ICompletionService`. No AWS credentials needed |
| **Deployability** | The API project produces the deployable artifact. Infrastructure is a class library bundled into API's output |

---

### Section 1 Deliverable

At this point you understand:
- Where AI fits in a layered .NET architecture
- The three core interfaces and why they are separate
- DI lifetime strategy for each service
- Why SDK types never leak into controllers
- The complete project structure

You can now create the solution skeleton. No AI calls work yet — the next section wires up Semantic Kernel and Bedrock.

---

## 2.1 NuGet Packages and Why Each Exists

Your solution needs these packages:

### In `RagService.Infrastructure` Project

**`Microsoft.SemanticKernel` (v1.x+)** — Core Semantic Kernel framework. Provides the Kernel class, plugin system, and orchestration. This is the main abstraction layer over LLM providers.

**`Microsoft.SemanticKernel.Connectors.Amazon` (v1.x+)** — Bedrock-specific connector. Implements the Semantic Kernel interfaces for AWS Bedrock models. Without this, the Kernel does not know how to talk to Bedrock.

**`AWSSDK.BedrockRuntime` (v3.x+)** — The low-level AWS SDK for calling Bedrock's `InvokeModel` and `InvokeModelWithResponseStream` APIs. The Semantic Kernel connector uses this internally. You also need it for direct embedding calls if the SK connector does not support your embedding model.

**`Npgsql` (v8.x+)** — PostgreSQL .NET driver. Required for connecting to PostgreSQL where pgvector stores your embeddings.

**`Pgvector` (v0.2.x+)** — .NET library for pgvector types. Provides the `Vector` type that maps to PostgreSQL's `vector` column type.

| Package | Purpose |
|---------|---------|
| `Microsoft.SemanticKernel` (v1.x+) | Core SK framework: Kernel class, plugin system, orchestration. Main abstraction layer over LLM providers |
| `Microsoft.SemanticKernel.Connectors.Amazon` (v1.x+) | Bedrock-specific connector implementing SK interfaces. Without it, the Kernel can't talk to Bedrock |
| `AWSSDK.BedrockRuntime` (v3.x+) | Low-level AWS SDK for `InvokeModel` / `InvokeModelWithResponseStream`. Also needed for direct embedding calls |
| `Npgsql` (v8.x+) | PostgreSQL .NET driver for pgvector connectivity |
| `Pgvector` (v0.2.x+) | .NET library providing `Vector` type mapping to PostgreSQL's `vector` column type |

### In `RagService.Api` Project

> ⚠️ **No AI packages.** The API project references `Application` (which has no AI packages either) and `Infrastructure` (which has all AI packages). The Api project only needs standard ASP.NET Core packages.

**What breaks if you install AI packages in the Api project:** You create a direct dependency from your presentation layer to AI infrastructure. This makes the controller layer aware of AI SDKs, which violates the architecture from Section 1.

---

## 2.2 Configuring the Kernel

The Semantic Kernel is configured in the Infrastructure layer and registered in DI.

### `BedrockOptions.cs`

```csharp
public sealed class BedrockOptions
{
    public string Region { get; set; } = "us-east-1";
    public string CompletionModelId { get; set; }
        = "anthropic.claude-3-sonnet-20240229-v1:0";
    public string EmbeddingModelId { get; set; }
        = "amazon.titan-embed-text-v2:0";
    public double DefaultTemperature { get; set; } = 0.1;
    public int DefaultMaxTokens { get; set; } = 1024;
}
```

**Line-by-line explanation:**

**Region:** AWS region where Bedrock is available. `us-east-1` has the broadest model availability. This MUST match the region where you have model access enabled in the AWS console.

**CompletionModelId:** The exact model identifier as defined by AWS Bedrock. This string is NOT a friendly name. It is the precise identifier used in the `InvokeModel` API call. You find these in the Bedrock console under "Model access."

**EmbeddingModelId:** Titan Embeddings V2 produces 1024-dimensional vectors. This is the model that converts text to vectors for your RAG retrieval pipeline.

**DefaultTemperature:** 0.1 because this is a RAG system. Low temperature ensures the model faithfully synthesizes retrieved context rather than creatively embellishing.

**DefaultMaxTokens:** 1024 is a reasonable default for most Q&A responses. You can override per-request through `CompletionRequest`.

| Property | Detail |
|----------|--------|
| **Region** | Must match where you have model access enabled in the AWS console. `us-east-1` has broadest availability |
| **CompletionModelId** | Exact identifier used in `InvokeModel` API call — found in Bedrock console under "Model access" |
| **EmbeddingModelId** | Titan Embeddings V2 produces 1024-dimensional vectors for the RAG retrieval pipeline |
| **DefaultTemperature** | 0.1 — low temperature ensures faithful synthesis over creative embellishment |
| **DefaultMaxTokens** | 1024 — reasonable for Q&A responses, overridable per-request via `CompletionRequest` |

### Kernel Registration

```csharp
// In AIServiceRegistration.cs
public static IServiceCollection AddAIServices(
    this IServiceCollection services,
    IConfiguration configuration)
{
    var bedrockOptions = configuration
        .GetSection("Bedrock")
        .Get<BedrockOptions>()
        ?? throw new InvalidOperationException(
            "Bedrock configuration section is missing");

    // Register the Semantic Kernel
    var kernelBuilder = services.AddKernel();

    // Add Bedrock chat completion
    kernelBuilder.AddBedrockChatCompletionService(
        modelId: bedrockOptions.CompletionModelId,
        bedrockRuntime: new AmazonBedrockRuntimeClient(
            new AmazonBedrockRuntimeConfig
            {
                RegionEndpoint = RegionEndpoint
                    .GetBySystemName(bedrockOptions.Region)
            }));

    // Register our own services
    services.Configure<BedrockOptions>(
        configuration.GetSection("Bedrock"));
    services.Configure<PgVectorOptions>(
        configuration.GetSection("PgVector"));

    services.AddSingleton<IEmbeddingService,
        BedrockEmbeddingService>();
    services.AddSingleton<ICompletionService,
        BedrockCompletionService>();
    services.AddScoped<IRetrievalService,
        PgVectorRetrievalService>();

    return services;
}
```

**Why we register both the Kernel AND our own interfaces:** The Kernel is used internally by `BedrockCompletionService`. Our `ICompletionService` interface wraps the Kernel, adding our own concerns: token counting, latency measurement, cost tracking, and error standardization. Our interfaces are what the Application layer calls. The Kernel is an **implementation detail** inside the Infrastructure layer.

---

## 2.3 Provider Abstraction in Practice

The `BedrockCompletionService` implements `ICompletionService` by delegating to the Semantic Kernel:

```csharp
public sealed class BedrockCompletionService : ICompletionService
{
    private readonly Kernel _kernel;
    private readonly BedrockOptions _options;
    private readonly ILogger<BedrockCompletionService> _logger;

    public BedrockCompletionService(
        Kernel kernel,
        IOptions<BedrockOptions> options,
        ILogger<BedrockCompletionService> logger)
    {
        _kernel = kernel;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<CompletionResult> CompleteAsync(
        CompletionRequest request,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();

        var chatHistory = new ChatHistory();
        chatHistory.AddSystemMessage(request.SystemPrompt);

        if (!string.IsNullOrEmpty(request.Context))
        {
            chatHistory.AddSystemMessage(
                $"Use the following context to answer:\n\n"
                + $"{request.Context}");
        }

        chatHistory.AddUserMessage(request.UserMessage);

        var settings = new PromptExecutionSettings
        {
            ExtensionData = new Dictionary<string, object>
            {
                ["temperature"] = request.Temperature,
                ["max_tokens"] = request.MaxTokens,
            }
        };

        var result = await _kernel
            .GetRequiredService<IChatCompletionService>()
            .GetChatMessageContentAsync(
                chatHistory,
                settings,
                _kernel,
                cancellationToken);

        stopwatch.Stop();

        var inputTokens = result.Metadata
            ?.GetValueOrDefault("InputTokenCount") as int? ?? 0;
        var outputTokens = result.Metadata
            ?.GetValueOrDefault("OutputTokenCount") as int? ?? 0;

        _logger.LogInformation(
            "Completion: model={Model} input={Input}tok "
            + "output={Output}tok latency={Latency}ms",
            _options.CompletionModelId,
            inputTokens,
            outputTokens,
            stopwatch.ElapsedMilliseconds);

        return new CompletionResult
        {
            Text = result.Content ?? string.Empty,
            InputTokens = inputTokens,
            OutputTokens = outputTokens,
            Latency = stopwatch.Elapsed
        };
    }

    public async IAsyncEnumerable<string> StreamCompleteAsync(
        CompletionRequest request,
        [EnumeratorCancellation]
        CancellationToken cancellationToken = default)
    {
        var chatHistory = new ChatHistory();
        chatHistory.AddSystemMessage(request.SystemPrompt);

        if (!string.IsNullOrEmpty(request.Context))
        {
            chatHistory.AddSystemMessage(
                $"Use the following context to answer:\n\n"
                + $"{request.Context}");
        }

        chatHistory.AddUserMessage(request.UserMessage);

        var settings = new PromptExecutionSettings
        {
            ExtensionData = new Dictionary<string, object>
            {
                ["temperature"] = request.Temperature,
                ["max_tokens"] = request.MaxTokens,
            }
        };

        var stream = _kernel
            .GetRequiredService<IChatCompletionService>()
            .GetStreamingChatMessageContentsAsync(
                chatHistory,
                settings,
                _kernel,
                cancellationToken);

        await foreach (var chunk in stream
            .WithCancellation(cancellationToken))
        {
            if (!string.IsNullOrEmpty(chunk.Content))
            {
                yield return chunk.Content;
            }
        }
    }
}
```

**Why this wrapper matters:** The Application layer calls `ICompletionService.CompleteAsync()`. It never sees `ChatHistory`, `PromptExecutionSettings`, `Kernel`, or any Semantic Kernel type. If you switch from Bedrock to Azure OpenAI, you write `AzureCompletionService` implementing the same interface. Zero changes to Application or Api layers.

The wrapper adds operational concerns (logging with structured fields, latency tracking, token extraction) that the raw Semantic Kernel call does not provide in a standardized way.

---

## 2.4 Credential Strategy: Local vs IAM Role

AWS credentials are resolved by the AWS SDK in this priority order:

| Priority | Source | Usage |
|----------|--------|-------|
| 1 | Environment variables (`AWS_ACCESS_KEY_ID`, `AWS_SECRET_ACCESS_KEY`, `AWS_SESSION_TOKEN`) | Quick local setup |
| 2 | AWS credentials file (`~/.aws/credentials`) | Shared profiles |
| 3 | AWS CLI profile | Developer workstations |
| 4 | **ECS container credentials (task role)** | ✅ Production |
| 5 | EC2 instance metadata (instance role) | EC2-based production |

### For Local Development

**Option A (Recommended): Use AWS CLI profiles.** Run `aws configure --profile rag-dev` and set your credentials. Then set the environment variable `AWS_PROFILE=rag-dev`. The SDK automatically picks up the profile.

**Option B: Set environment variables directly.** Set `AWS_ACCESS_KEY_ID` and `AWS_SECRET_ACCESS_KEY` in your `launchSettings.json` or `.env` file. **NEVER** commit these to source control.

**Option C: Use AWS SSO.** Run `aws sso login --profile your-sso-profile`. Best for organizations using AWS Identity Center.

| Option | How |
|--------|-----|
| ✅ **Recommended:** AWS CLI profiles | `aws configure --profile rag-dev` → set `AWS_PROFILE=rag-dev` |
| Environment variables | Set in `launchSettings.json` or `.env`. **NEVER** commit to source control |
| AWS SSO | `aws sso login --profile your-sso-profile` — best for orgs using Identity Center |

### For Production (ECS)

Use an **IAM Task Role** attached to your ECS task definition. The SDK automatically retrieves temporary credentials from the container metadata endpoint. **No API keys. No environment variables. No credential files.**

The task role needs these permissions:
- `bedrock:InvokeModel`
- `bedrock:InvokeModelWithResponseStream`

Scoped to the specific model ARNs you use.

### What Breaks With Wrong Credential Strategy

**Hardcoded credentials:** Security risk. Credential rotation nightmare. AWS will flag and potentially disable keys found in public repositories.

**Using production credentials locally:** Risk of accidental data access or cost overruns during development.

**Not scoping IAM permissions:** A compromised service could invoke any model, including expensive ones, running up costs.

---

## 2.5 Model Selection Strategy

You need **TWO** models: one for embeddings and one for text generation. They serve fundamentally different purposes and are selected independently.

### Embedding Model

| Model | Dimensions | Max Input | Cost | Latency |
|-------|-----------|-----------|------|---------|
| **Amazon Titan Embeddings V2** ✅ | 1,024 | 8,192 tokens | ~$0.02/M tokens | 50–200 ms |

**Why Titan for embeddings:** It is the cheapest option on Bedrock, natively integrated, produces high-quality vectors, and supports batch processing. For most RAG systems, Titan Embeddings is the right default choice.

> ⚠️ **Critical Rule:** Whatever embedding model you use for ingestion **MUST** be the same model you use for query embedding. You cannot embed documents with Titan and query with OpenAI. The vector spaces are incompatible. This is like trying to compare SHA-256 hashes with MD5 hashes — they are fundamentally different representations.

### Generation Model

| Model | Cost (Input/M tokens) | Latency | Quality | Best For |
|-------|----------------------|---------|---------|----------|
| **Claude 3 Haiku** | ~$0.25 | < 1 second | Good | Simple Q&A, extraction, classification |
| **Claude 3 Sonnet** | ~$3.00 | 1–5 seconds | Strong | Complex reasoning, instruction following |
| **Claude 3 Opus** | ~$15.00 | 5–30 seconds | Best | Nuanced analysis, complex tasks |

### Production Pattern: Model Tiering

Use Haiku for 80% of requests (simple Q&A). Use Sonnet for 15% of requests (complex reasoning). Reserve Opus for 5% of requests (nuanced analysis).

You implement this with a **model router** in your Application layer that classifies the query complexity and selects the appropriate model. This is covered in Section 7 under cost budgeting.

| Tier | Usage | Model |
|------|-------|-------|
| 80% of requests | Simple Q&A | Haiku |
| 15% of requests | Complex reasoning | Sonnet |
| 5% of requests | Nuanced analysis | Opus |

---

## 2.6 Token Usage and Cost Awareness

Understanding tokens at the implementation level:

### Cost Breakdown: Typical RAG Request (Claude 3 Sonnet)

| Component | Tokens |
|-----------|--------|
| System prompt | ~200 |
| Retrieved context (3 chunks × 500) | ~1,500 |
| User question | ~30 |
| **Total input** | **~1,730** |
| Generated response | ~300 |

| Metric | Cost |
|--------|------|
| Input | (1,730 / 1,000,000) × $3.00 = **$0.00519** |
| Output | (300 / 1,000,000) × $15.00 = **$0.00450** |
| **Total per request** | **~$0.00969** |
| At 10,000 requests/day | **$96.90/day** |
| At 100,000 requests/day | **$969/day** |

### Why This Matters Right Now

You must design your system to **TRACK token usage from day one**. That is why `CompletionResult` includes `InputTokens` and `OutputTokens`. These values flow up through the application layer to response headers and monitoring dashboards.

**Cost control is an architectural concern, not an afterthought.**

### Configuration for Cost Control

```json
{
    "Bedrock": {
        "Region": "us-east-1",
        "CompletionModelId": "anthropic.claude-3-sonnet-20240229-v1:0",
        "EmbeddingModelId": "amazon.titan-embed-text-v2:0",
        "DefaultTemperature": 0.1,
        "DefaultMaxTokens": 1024,
        "MaxInputTokens": 4096,
        "DailyTokenBudget": 1000000,
        "RequestTimeoutSeconds": 30
    },
    "PgVector": {
        "ConnectionString": "",
        "VectorDimensions": 1024,
        "SchemaName": "rag",
        "TableName": "document_chunks"
    }
}
```

**MaxInputTokens:** Hard limit on prompt size. If the assembled prompt exceeds this, you reduce the number of context documents rather than sending an oversized request.

**DailyTokenBudget:** When cumulative daily token usage exceeds this threshold, the system degrades gracefully (returns cached responses or rejects new requests) instead of running up an unlimited bill.

**RequestTimeoutSeconds:** Bedrock calls can hang for 30+ seconds on large responses. This timeout prevents indefinite waits.

| Setting | Purpose |
|---------|---------|
| **MaxInputTokens** | Hard limit on prompt size. Reduce context documents instead of sending oversized requests |
| **DailyTokenBudget** | Degrade gracefully when exceeded — cached responses or rejections instead of unlimited bills |
| **RequestTimeoutSeconds** | Prevents indefinite waits on large Bedrock responses |

---

### Section 2 Deliverable

At this point you have:
- NuGet packages installed in the correct projects
- `BedrockOptions` configured via `appsettings.json`
- Semantic Kernel registered in DI with Bedrock connector
- `BedrockCompletionService` implemented with logging, latency tracking, and token counting
- Credential strategy defined for local and production
- Model selection strategy documented
- Cost tracking designed into the foundation

You can now build the Api project, create a minimal endpoint that calls `IChatService` (which calls `ICompletionService`), and test it locally with Docker using your AWS credentials. The next part builds the document ingestion pipeline and retrieval pipeline.

---

*End of Part 1 — Clean Architecture & Bedrock Integration*  
*Continues in Part 2: Ingestion Pipeline & Retrieval*
