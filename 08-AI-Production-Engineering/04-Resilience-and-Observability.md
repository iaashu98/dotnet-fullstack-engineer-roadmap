AI_RAG_PHASE2_IMPLEMENTATION_GUIDE.txt
FILE PART 4 OF 5


=========================================
SECTION 7 -- RESILIENCE ENGINEERING
=========================================

AI services are remote APIs with high latency, strict rate limits,
and non-trivial cost. Every resilience pattern you apply to
microservice-to-microservice communication applies here, with
AI-specific adjustments.


7.1 Retry Policies
-------------------

Bedrock can return transient errors: throttling (HTTP 429),
internal errors (HTTP 500), and timeouts.

    // Using Microsoft.Extensions.Http.Resilience (Polly v8)
    public static IServiceCollection AddResilientBedrockClient(
        this IServiceCollection services)
    {
        services.AddSingleton<AmazonBedrockRuntimeClient>(sp =>
        {
            var config = new AmazonBedrockRuntimeConfig
            {
                RegionEndpoint = RegionEndpoint.USEast1,
                Timeout = TimeSpan.FromSeconds(30),
                MaxErrorRetry = 0  // We handle retries ourselves
            };
            return new AmazonBedrockRuntimeClient(config);
        });

        return services;
    }

    // Retry wrapper in BedrockCompletionService
    private static readonly ResiliencePipeline RetryPipeline =
        new ResiliencePipelineBuilder()
            .AddRetry(new RetryStrategyOptions
            {
                MaxRetryAttempts = 3,
                Delay = TimeSpan.FromSeconds(1),
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                ShouldHandle = new PredicateBuilder()
                    .Handle<AmazonServiceException>(ex =>
                        ex.StatusCode == HttpStatusCode.TooManyRequests
                        || ex.StatusCode ==
                            HttpStatusCode.InternalServerError
                        || ex.StatusCode ==
                            HttpStatusCode.ServiceUnavailable)
                    .Handle<TaskCanceledException>()
                    .Handle<HttpRequestException>(),
                OnRetry = static args =>
                {
                    // Log retry attempt
                    return ValueTask.CompletedTask;
                }
            })
            .Build();

    // Usage in CompleteAsync:
    var result = await RetryPipeline.ExecuteAsync(async ct =>
    {
        return await InvokeBedrockAsync(request, ct);
    }, cancellationToken);

Why these specific settings:

    MaxRetryAttempts = 3: Three retries with exponential backoff
    means waits of approximately 1s, 2s, 4s. Total maximum wait
    is about 7 seconds before giving up. This is acceptable for
    a call that already takes 2-15 seconds.

    BackoffType.Exponential: Throttling (429) means you are
    sending too many requests. Linear backoff does not create
    enough spacing. Exponential backoff doubles the wait each
    time, giving the service time to recover.

    UseJitter = true: Without jitter, multiple concurrent requests
    that start retrying will all retry at the exact same intervals,
    causing thundering herd. Jitter adds randomness to break
    synchronization.

    Handle TooManyRequests + InternalServerError + ServiceUnavailable:
    These are transient errors that typically resolve on retry.
    We do NOT retry on 400 (Bad Request) or 403 (Forbidden) --
    those are permanent errors.

    MaxErrorRetry = 0 on the AWS config: Disables the SDK's
    built-in retry to avoid double-retrying. Our Polly pipeline
    gives us more control over retry behavior, logging, and
    circuit breaking.


7.2 Circuit Breaker
---------------------

If Bedrock is experiencing an outage, retrying every request wastes
time and accumulates cost for timeout waits. A circuit breaker
stops calling the failing service after a threshold of failures.

    private static readonly ResiliencePipeline FullPipeline =
        new ResiliencePipelineBuilder()
            .AddCircuitBreaker(new CircuitBreakerStrategyOptions
            {
                FailureRatio = 0.5,
                SamplingDuration = TimeSpan.FromSeconds(30),
                MinimumThroughput = 10,
                BreakDuration = TimeSpan.FromSeconds(60),
                ShouldHandle = new PredicateBuilder()
                    .Handle<AmazonServiceException>()
                    .Handle<TaskCanceledException>()
            })
            .AddRetry(new RetryStrategyOptions
            {
                // Same retry config as above
            })
            .Build();

How the circuit breaker works:

    CLOSED (normal operation):
    All requests pass through. Failures are tracked.

    OPEN (after FailureRatio exceeded):
    If 50% of the last 10+ requests in a 30-second window fail,
    the circuit opens. ALL subsequent requests immediately fail
    with BrokenCircuitException for 60 seconds. No actual API
    calls are made.

    HALF-OPEN (after BreakDuration):
    One request is allowed through as a probe. If it succeeds,
    the circuit closes. If it fails, the circuit reopens for
    another 60 seconds.

Why the circuit breaker is placed BEFORE the retry:

    Pipeline order: CircuitBreaker -> Retry -> Actual Call

    If the circuit is open, the request fails immediately without
    wasting time on retries. If the circuit is closed, the request
    goes through the retry pipeline normally.

Handling circuit breaker failures in the application:

    public async Task<ChatResponse> AskAsync(
        string question, string tenantId,
        CancellationToken cancellationToken)
    {
        try
        {
            // Normal RAG flow
            var result = await _completionService.CompleteAsync(
                completionRequest, cancellationToken);
            return BuildResponse(result);
        }
        catch (BrokenCircuitException)
        {
            _logger.LogWarning(
                "AI service circuit breaker is open. "
                + "Returning degraded response.");

            return new ChatResponse
            {
                Answer = "The AI service is temporarily unavailable. "
                    + "Please try again in a few minutes.",
                Sources = Array.Empty<SourceReference>(),
                IsDegraded = true
            };
        }
    }

Why an explicit degraded response instead of a 503:

    For user-facing applications, returning a polite message is
    better UX than an HTTP error. The IsDegraded flag lets the
    frontend display an appropriate UI state (like a warning
    banner) instead of a full error page.


7.3 Timeout Configuration
---------------------------

LLM inference has variable latency. Short prompts return in 1-2
seconds. Long prompts with long responses can take 30+ seconds.

    TIMEOUT STRATEGY:

    Level 1 - HTTP Client Timeout (outermost):
    Set on the AWS SDK config. This is the absolute maximum wait.
    If the Bedrock API has not responded at all within this window,
    the connection is terminated.
        Timeout = TimeSpan.FromSeconds(45)

    Level 2 - Polly Timeout (per-attempt):
    A per-attempt timeout ensures individual retries do not wait
    too long.

        .AddTimeout(new TimeoutStrategyOptions
        {
            Timeout = TimeSpan.FromSeconds(30),
            OnTimeout = args =>
            {
                _logger.LogWarning(
                    "Bedrock call timed out after 30s");
                return default;
            }
        })

    Level 3 - CancellationToken (request-scoped):
    Propagated from HttpContext.RequestAborted. If the user
    navigates away or the client disconnects, everything
    cancels cleanly.

Why three levels:

    Each level catches a different failure mode:
    - Client timeout catches network-level hangs.
    - Polly timeout catches slow LLM responses.
    - CancellationToken catches user abandonment.

    Without per-attempt timeout, a single slow retry could
    consume the entire client timeout budget, leaving no time
    for subsequent retries.


7.4 Rate Limit Handling
------------------------

Bedrock enforces per-model rate limits:
    - Requests per minute (RPM)
    - Tokens per minute (TPM)

When exceeded, Bedrock returns HTTP 429 (ThrottlingException).

Beyond retry-based handling, proactive rate limiting prevents
hitting the limits in the first place:

    public sealed class TokenBucketRateLimiter
    {
        private readonly SemaphoreSlim _semaphore;
        private readonly int _maxConcurrent;

        public TokenBucketRateLimiter(int maxConcurrentRequests)
        {
            _maxConcurrent = maxConcurrentRequests;
            _semaphore = new SemaphoreSlim(maxConcurrentRequests);
        }

        public async Task<T> ExecuteAsync<T>(
            Func<CancellationToken, Task<T>> operation,
            CancellationToken cancellationToken)
        {
            await _semaphore.WaitAsync(cancellationToken);
            try
            {
                return await operation(cancellationToken);
            }
            finally
            {
                _semaphore.Release();
            }
        }
    }

    // Registration
    services.AddSingleton(
        new TokenBucketRateLimiter(maxConcurrentRequests: 10));

    // Usage in service
    return await _rateLimiter.ExecuteAsync(async ct =>
    {
        return await FullPipeline.ExecuteAsync(async innerCt =>
        {
            return await InvokeBedrockAsync(request, innerCt);
        }, ct);
    }, cancellationToken);

Request flow with all resilience layers:

    Incoming Request
    -> Rate Limiter (wait for slot)
    -> Circuit Breaker (fail fast if open)
    -> Retry Policy (retry transient failures)
    -> Timeout (per attempt)
    -> Actual Bedrock API Call


7.5 Streaming Responses via SSE
---------------------------------

Server-Sent Events (SSE) enable streaming LLM tokens to the client
as they are generated, reducing perceived latency from 10+ seconds
to under 2 seconds (time to first token).

    [HttpPost("ask/stream")]
    public async Task StreamAsk(
        [FromBody] QuestionRequest request)
    {
        Response.ContentType = "text/event-stream";
        Response.Headers.Append("Cache-Control", "no-cache");
        Response.Headers.Append("Connection", "keep-alive");

        var streamWriter = new StreamWriter(Response.Body);

        try
        {
            await foreach (var chunk in _chatService.AskStreamAsync(
                request.Question,
                request.TenantId,
                HttpContext.RequestAborted))
            {
                await streamWriter.WriteAsync(
                    $"data: {JsonSerializer.Serialize(
                        new { content = chunk })}\n\n");
                await streamWriter.FlushAsync();
            }

            await streamWriter.WriteAsync("data: [DONE]\n\n");
            await streamWriter.FlushAsync();
        }
        catch (OperationCanceledException)
        {
            // Client disconnected, normal behavior
        }
    }

    // In ChatService
    public async IAsyncEnumerable<string> AskStreamAsync(
        string question,
        string tenantId,
        [EnumeratorCancellation]
        CancellationToken cancellationToken)
    {
        // Steps 1-3 same as AskAsync (retrieve, filter, build context)
        var documents = await _retrievalService.RetrieveAsync(
            question, retrievalOptions, cancellationToken);

        if (documents.Count == 0)
        {
            yield return "I do not have enough information to "
                + "answer this question.";
            yield break;
        }

        var context = FormatContext(documents);
        var request = new CompletionRequest
        {
            SystemPrompt = SystemPrompt,
            UserMessage = question,
            Context = context,
            Temperature = 0.1
        };

        // Step 4: Stream from LLM
        await foreach (var token in _completionService
            .StreamCompleteAsync(request, cancellationToken))
        {
            yield return token;
        }
    }

Why SSE over WebSockets:

    SSE is simpler: HTTP-based, one-directional (server to client),
    automatic reconnection built into browser EventSource API.
    WebSockets are bidirectional, which is unnecessary for
    streaming a response. SSE is the standard pattern used by
    OpenAI, Anthropic, and all major LLM providers.


7.6 Cost Budget Enforcement
------------------------------

    public sealed class TokenBudgetService
    {
        private long _dailyTokensUsed;
        private DateOnly _currentDay;
        private readonly long _dailyLimit;
        private readonly object _lock = new();

        public TokenBudgetService(IOptions<BedrockOptions> options)
        {
            _dailyLimit = options.Value.DailyTokenBudget;
            _currentDay = DateOnly.FromDateTime(DateTime.UtcNow);
        }

        public bool TryConsume(int tokens)
        {
            lock (_lock)
            {
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                if (today != _currentDay)
                {
                    _dailyTokensUsed = 0;
                    _currentDay = today;
                }

                if (_dailyTokensUsed + tokens > _dailyLimit)
                    return false;

                _dailyTokensUsed += tokens;
                return true;
            }
        }

        public long RemainingBudget
        {
            get
            {
                lock (_lock)
                {
                    return _dailyLimit - _dailyTokensUsed;
                }
            }
        }
    }

    // Usage in ChatService (after getting response)
    var totalTokens = result.InputTokens + result.OutputTokens;
    if (!_budgetService.TryConsume(totalTokens))
    {
        _logger.LogWarning(
            "Daily token budget exceeded. "
            + "Remaining: {Remaining}", _budgetService.RemainingBudget);

        return new ChatResponse
        {
            Answer = "The AI service has reached its daily usage "
                + "limit. Please try again tomorrow or contact "
                + "your administrator.",
            IsBudgetExceeded = true
        };
    }

Why budget enforcement is critical:

    Without it, a traffic spike or automated attack could run up
    thousands of dollars in Bedrock costs before anyone notices.
    A daily budget acts as a blast radius limiter -- the same
    concept as setting spending limits on AWS accounts.

    For production, this in-memory counter should be replaced with
    a distributed counter (Redis or DynamoDB) so it works across
    multiple instances.


=========================================
SECTION 8 -- OBSERVABILITY AND MULTI-TENANCY
=========================================


8.1 Structured Logging for AI Operations
-------------------------------------------

AI operations require specific logging fields beyond standard
request logging:

    public static class AILogFields
    {
        public const string ModelId = "ai.model_id";
        public const string InputTokens = "ai.input_tokens";
        public const string OutputTokens = "ai.output_tokens";
        public const string TotalTokens = "ai.total_tokens";
        public const string LatencyMs = "ai.latency_ms";
        public const string RetrievedDocs = "ai.retrieved_docs";
        public const string TopSimilarity = "ai.top_similarity";
        public const string TenantId = "ai.tenant_id";
        public const string EstimatedCost = "ai.estimated_cost_usd";
    }

    // Log at the end of each RAG request
    _logger.LogInformation(
        "RAG request completed for tenant {TenantId}",
        tenantId);

    // With Serilog or structured logging
    using (_logger.BeginScope(new Dictionary<string, object>
    {
        [AILogFields.ModelId] = modelId,
        [AILogFields.InputTokens] = result.InputTokens,
        [AILogFields.OutputTokens] = result.OutputTokens,
        [AILogFields.TotalTokens] = result.InputTokens + result.OutputTokens,
        [AILogFields.LatencyMs] = stopwatch.ElapsedMilliseconds,
        [AILogFields.RetrievedDocs] = documents.Count,
        [AILogFields.TopSimilarity] = documents.FirstOrDefault()
            ?.SimilarityScore ?? 0,
        [AILogFields.TenantId] = tenantId,
        [AILogFields.EstimatedCost] = CalculateCost(
            result.InputTokens, result.OutputTokens)
    }))
    {
        _logger.LogInformation("RAG request completed");
    }

These structured fields enable:

    CloudWatch Insights queries:
    "Show me average latency and cost per tenant over the last 24h"
    "Show me all requests where top similarity was below 0.5"
    "Show me total token spend per model per day"

    Alerting:
    "Alert if average latency exceeds 10 seconds"
    "Alert if daily token spend exceeds 80% of budget"
    "Alert if retrieval quality (top similarity) drops below 0.6"


8.2 Correlation IDs
---------------------

Each RAG request involves multiple service calls (embedding, vector
DB, LLM). A correlation ID ties them all together for debugging:

    public sealed class CorrelationIdMiddleware
    {
        private readonly RequestDelegate _next;

        public CorrelationIdMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        public async Task InvokeAsync(HttpContext context)
        {
            var correlationId = context.Request.Headers
                .TryGetValue("X-Correlation-Id", out var existing)
                ? existing.ToString()
                : Guid.NewGuid().ToString("N");

            context.Items["CorrelationId"] = correlationId;
            context.Response.Headers["X-Correlation-Id"] = correlationId;

            using (_logger.BeginScope(
                new Dictionary<string, object>
                {
                    ["CorrelationId"] = correlationId
                }))
            {
                await _next(context);
            }
        }
    }

Every log line within the request scope automatically includes
the correlation ID. When debugging a bad response, you search
logs by correlation ID and see the complete chain:
    1. Query received
    2. Embedding generated (latency)
    3. Vector search executed (results, scores)
    4. Context assembled (token count)
    5. LLM called (model, request tokens)
    6. LLM responded (response tokens, latency)
    7. Response returned


8.3 Token Usage Tracking and Cost Dashboards
----------------------------------------------

Track token usage per tenant, per model, per day:

    public sealed class TokenUsageTracker
    {
        private readonly IDocumentRepository _repository;

        public async Task RecordUsageAsync(
            string tenantId,
            string modelId,
            int inputTokens,
            int outputTokens,
            double estimatedCostUsd,
            CancellationToken cancellationToken)
        {
            var record = new TokenUsageRecord
            {
                TenantId = tenantId,
                ModelId = modelId,
                InputTokens = inputTokens,
                OutputTokens = outputTokens,
                EstimatedCostUsd = estimatedCostUsd,
                RecordedAt = DateTime.UtcNow
            };

            await _repository.InsertUsageAsync(
                record, cancellationToken);
        }
    }

    // SQL table for usage tracking
    CREATE TABLE rag.token_usage (
        id              BIGSERIAL PRIMARY KEY,
        tenant_id       TEXT NOT NULL,
        model_id        TEXT NOT NULL,
        input_tokens    INTEGER NOT NULL,
        output_tokens   INTEGER NOT NULL,
        estimated_cost  DECIMAL(10, 6) NOT NULL,
        recorded_at     TIMESTAMPTZ NOT NULL DEFAULT now()
    );

    CREATE INDEX idx_usage_tenant_date
        ON rag.token_usage (tenant_id, recorded_at);

This enables:
    - Per-tenant billing if you charge for AI usage
    - Cost allocation across teams or departments
    - Trend analysis for capacity planning
    - Alerting on unusual usage spikes


8.4 Multi-Tenant Isolation
----------------------------

Multi-tenancy in a RAG system requires isolation at three levels:

    LEVEL 1: VECTOR DATA ISOLATION
    Every vector search query MUST include a tenant filter.
    This was covered in Section 4.3. To enforce this systemically:

        public sealed class TenantAwareRetrievalService
            : IRetrievalService
        {
            private readonly PgVectorRetrievalService _inner;
            private readonly ITenantContext _tenantContext;

            public async Task<IReadOnlyList<RetrievedDocument>>
                RetrieveAsync(
                    string query,
                    RetrievalOptions options,
                    CancellationToken cancellationToken)
            {
                // ALWAYS inject tenant filter, even if caller forgot
                options.MetadataFilters ??= new Dictionary<string, string>();
                options.MetadataFilters["tenant_id"] =
                    _tenantContext.CurrentTenantId;

                return await _inner.RetrieveAsync(
                    query, options, cancellationToken);
            }
        }

    Why a wrapper instead of trusting callers: Defense in depth.
    If a developer forgets to set the tenant filter in one code
    path, this wrapper catches it. The system NEVER performs an
    unfiltered vector search.

    LEVEL 2: INGESTION ISOLATION
    When ingesting documents, the tenant_id is automatically added
    to metadata:

        public async Task IngestDocumentAsync(
            string documentId,
            string content,
            Dictionary<string, string> metadata,
            CancellationToken cancellationToken)
        {
            // Always stamp tenant_id
            metadata["tenant_id"] = _tenantContext.CurrentTenantId;

            await _innerService.IngestDocumentAsync(
                documentId, content, metadata, cancellationToken);
        }

    LEVEL 3: COST ISOLATION
    Token usage is tracked per tenant. This enables per-tenant
    budgets and billing:

        if (!_budgetService.TryConsume(
            _tenantContext.CurrentTenantId, totalTokens))
        {
            return DegradedResponse("Tenant token budget exceeded");
        }


8.5 Health Checks for AI Dependencies
----------------------------------------

    public sealed class BedrockHealthCheck : IHealthCheck
    {
        private readonly ICompletionService _completionService;

        public async Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken)
        {
            try
            {
                var result = await _completionService.CompleteAsync(
                    new CompletionRequest
                    {
                        SystemPrompt = "You are a health check.",
                        UserMessage = "Reply with OK.",
                        Temperature = 0,
                        MaxTokens = 5
                    },
                    cancellationToken);

                return HealthCheckResult.Healthy(
                    $"Bedrock responding. Latency: "
                    + $"{result.Latency.TotalMilliseconds}ms");
            }
            catch (Exception ex)
            {
                return HealthCheckResult.Unhealthy(
                    "Bedrock unavailable", ex);
            }
        }
    }

    // Registration
    builder.Services.AddHealthChecks()
        .AddCheck<BedrockHealthCheck>("bedrock",
            timeout: TimeSpan.FromSeconds(15))
        .AddNpgSql(connectionString, name: "postgresql");

    MaxTokens = 5: The health check prompt is minimal to minimize
    cost. Each health check invocation costs a fraction of a cent,
    but at one check per 30 seconds, it adds up. Keep it tiny.

    Why health checks matter for AI: Unlike a database that
    responds in milliseconds, a Bedrock health check takes 1-5
    seconds. ECS health check intervals and timeouts must account
    for this. Set the health check interval to 60 seconds and the
    timeout to 15 seconds to avoid false-positive unhealthy states.


=========================================
SECTION 8 DELIVERABLE
=========================================

At this point you have:
    - Full resilience pipeline (retry, circuit breaker, timeout,
      rate limiting)
    - SSE streaming endpoint for real-time responses
    - Token budget enforcement to prevent cost overruns
    - Structured logging with AI-specific fields
    - Correlation IDs for request tracing
    - Token usage tracking for billing and monitoring
    - Multi-tenant isolation at vector, ingestion, and cost levels
    - Health checks for AI and database dependencies


=========================================
END OF FILE PART 4 OF 5
=========================================
Next part covers:
SECTION 9 -- Containerization
SECTION 10 -- AWS Deployment
=========================================
