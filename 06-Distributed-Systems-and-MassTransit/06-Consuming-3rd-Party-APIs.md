# Section 6: Consuming 3rd-Party APIs Inside Event-Driven Architecture

> **Part 6 of 8** — Distributed Systems & MassTransit Interview Guide  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

1. [Why 3rd-Party APIs Are Problematic in EDA](#61-why-3rd-party-apis-are-problematic-in-eda)
2. [Gateway Pattern](#62-gateway-pattern)
3. [Circuit Breaker on External Calls](#63-circuit-breaker-on-external-calls)
4. [Retry Strategy for HTTP APIs](#64-retry-strategy-for-http-apis)
5. [Timeout Configuration](#65-timeout-configuration)
6. [Idempotency with External APIs](#66-idempotency-with-external-apis)
7. [Webhook Ingestion](#67-webhook-ingestion)
8. [Polling vs Push Integration](#68-polling-vs-push-integration)
9. [Claim Check Pattern](#69-claim-check-pattern)
10. [Anti-Corruption Layer](#610-anti-corruption-layer)
11. [Rate Limiting](#611-rate-limiting)
12. [Caching External Responses](#612-caching-external-responses)
13. [Handling Partial Failures](#613-handling-partial-failures)
14. [Contract Testing](#614-contract-testing)
15. [Real-World Integration Patterns](#615-real-world-integration-patterns)

---

## 6.1 Why 3rd-Party APIs Are Problematic in EDA

**🔹 Basic**

3rd-party APIs introduce unique challenges in event-driven architectures:

1.  **UNPREDICTABLE LATENCY:** Your consumer processing time now depends on an external network call. A 50ms consumer execution can become a 500ms+ wait, blocking threads and reducing throughput.
2.  **AVAILABILITY DEPENDENCY:** If the 3rd-party is down, your consumer fails. In a message system, this means messages accumulate, retries fire, and error queues fill up rapidly.
3.  **RATE LIMITS:** External APIs have strict rate limits. Consuming messages at high throughput (e.g., emptying a queue) can trigger rate limiting, causing cascading failures.
4.  **NON-IDEMPOTENT OPERATIONS:** Some 3rd-party operations (payment charges, SMS sends) cannot be safely retried without side effects (double charging, duplicate SMS).
5.  **CONTRACT CHANGES:** The 3rd-party can change their API without notice, breaking your consumers.
6.  **INCONSISTENT ERROR HANDLING:** Different APIs return errors differently (HTTP status codes, error bodies, timeouts, stiff connections).
7.  **NO TRANSACTIONAL GUARANTEE:** You cannot include an HTTP call in a database transaction. If you process a payment via API and then your database save fails, the payment is charged but your system does not know about it.

> **Real-World Scenario:** Consumer processes payment via Stripe API. Stripe charges the card (takes 2 seconds). Your consumer then tries to update the database. Database is temporarily unavailable. Message goes to retry. On retry, the consumer calls Stripe **AGAIN**, causing a double charge.  
> **Solution:** Idempotency key with Stripe + outbox pattern.

---

## 6.2 Gateway Pattern

**🔸 Intermediate**

A **gateway** wraps all interactions with a specific 3rd-party API into a dedicated service or class. This provides a single point for retry logic, circuit breaking, mapping, and logging.

```csharp
public interface IPaymentGateway
{
    Task<PaymentResult> ChargeAsync(ChargeRequest request, CancellationToken ct);
    Task<RefundResult> RefundAsync(RefundRequest request, CancellationToken ct);
}

public class StripePaymentGateway : IPaymentGateway
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<StripePaymentGateway> _logger;

    public async Task<PaymentResult> ChargeAsync(
        ChargeRequest request, CancellationToken ct)
    {
        _logger.LogInformation("Charging {Amount} via Stripe. IdempotencyKey={Key}",
            request.Amount, request.IdempotencyKey);

        var response = await _httpClient.PostAsJsonAsync(
            "/v1/charges", MapToStripeRequest(request), ct);

        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadFromJsonAsync<StripeError>(ct);
            _logger.LogWarning("Stripe charge failed: {Error}", error?.Message);
            return PaymentResult.Failed(error?.Message);
        }

        var result = await response.Content.ReadFromJsonAsync<StripeCharge>(ct);
        return PaymentResult.Success(result.Id);
    }
}
```

**Benefits:**
-   All Stripe-specific mapping contained in one place.
-   Easy to swap payment providers (implement new gateway, same interface).
-   Centralized logging and error handling for all Stripe calls.
-   Testable: easily mock `IPaymentGateway` in unit tests.

### Registration with HttpClientFactory and Polly

```csharp
builder.Services.AddHttpClient<IPaymentGateway, StripePaymentGateway>(client =>
{
    client.BaseAddress = new Uri("https://api.stripe.com");
    client.DefaultRequestHeaders.Add("Authorization", "Bearer sk_live_...");
    client.Timeout = TimeSpan.FromSeconds(30);
})
.AddPolicyHandler(GetRetryPolicy())
.AddPolicyHandler(GetCircuitBreakerPolicy());
```

---

## 6.3 Circuit Breaker on External Calls

**🔸 Intermediate**

Circuit breaker prevents calling a 3rd-party API that is known to be down, allowing it to recover and preventing your system from wasting resources waiting for timeouts.

**States:** Closed (normal), Open (API is down, fail fast), Half-Open (testing recovery).

### Using Polly with HttpClientFactory

```csharp
static IAsyncPolicy<HttpResponseMessage> GetCircuitBreakerPolicy()
{
    return HttpPolicyExtensions
        .HandleTransientHttpError()
        .CircuitBreakerAsync(
            handledEventsAllowedBeforeBreaking: 5,
            durationOfBreak: TimeSpan.FromSeconds(30),
            onBreak: (result, duration) =>
                Log.Warning("Circuit OPEN for {Duration}s", duration.TotalSeconds),
            onReset: () =>
                Log.Information("Circuit CLOSED"),
            onHalfOpen: () =>
                Log.Information("Circuit HALF-OPEN, testing..."));
}
```

### Using MassTransit's Circuit Breaker

```csharp
e.UseCircuitBreaker(cb =>
{
    cb.TrackingPeriod = TimeSpan.FromMinutes(1);
    cb.TripThreshold = 15;  // 15% failure rate
    cb.ActiveThreshold = 10;
    cb.ResetInterval = TimeSpan.FromMinutes(5);
});
```

> **Key Distinction:**
> -   **Polly** circuit breaker is on the **HTTP Client** (per external API).
> -   **MassTransit** circuit breaker is on the **Consumer Endpoint** (affects all messages on that queue).

**Real-World Scenario:** Payment gateway is down. Without circuit breaker, every message attempts the API call, waits for timeout (30s), then fails. With 100 messages, that is 50 minutes of wasted consumer processing time. With a Circuit Breaker, after 5 failures, it immediately rejects new attempts for 30 seconds. Messages go to retry/DLQ, freeing up consumer resources.

---

## 6.4 Retry Strategy for HTTP APIs

**🔸 Intermediate**

Different retry strategies apply for different error types:

-   **RETRYABLE:** 429 (Too Many Requests), 500 (Internal Server Error), 502 (Bad Gateway), 503 (Service Unavailable), 504 (Gateway Timeout), network timeouts, DNS failures.
-   **NOT RETRYABLE:** 400 (Bad Request), 401 (Unauthorized), 403 (Forbidden), 404 (Not Found), 422 (Validation Error). These indicate client errors that won't succeed on retry.

### Polly Retry with Exponential Backoff

```csharp
static IAsyncPolicy<HttpResponseMessage> GetRetryPolicy()
{
    return HttpPolicyExtensions
        .HandleTransientHttpError()
        .OrResult(r => r.StatusCode == HttpStatusCode.TooManyRequests)
        .WaitAndRetryAsync(
            retryCount: 3,
            sleepDurationProvider: (retryAttempt, response, context) =>
            {
                // Honor Retry-After header
                if (response?.Result?.Headers.RetryAfter?.Delta is TimeSpan delta)
                    return delta;
                // Exponential backoff with jitter
                return TimeSpan.FromSeconds(Math.Pow(2, retryAttempt))
                    + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 1000));
            },
            onRetryAsync: (response, timespan, retryCount, context) =>
            {
                Log.Warning("Retry {Count} after {Delay}s. Status={Status}",
                    retryCount, timespan.TotalSeconds,
                    response?.Result?.StatusCode);
                return Task.CompletedTask;
            });
}
```

### Layered Retry Strategy

1.  **Layer 1: Polly on HttpClient** (retries HTTP transient errors, 3 attempts, seconds apart).
2.  **Layer 2: MassTransit Consumer Retry** (retries consumer exceptions, 3 attempts with backoff).
3.  **Layer 3: MassTransit Redelivery** (delayed redelivery, 3 attempts over minutes/hours).
4.  **Layer 4: Error Queue** (manual intervention for persistent failures).

### ⚠️ Common Mistakes
1.  Retrying **non-idempotent** operations without idempotency keys.
2.  Retrying **400/401/404** errors that will never succeed.
3.  Not honoring **Retry-After** headers on 429 responses.
4.  **Multiplicative retry explosion:** 3 Polly * 3 MassTransit * 3 redelivery = 27 attempts total!

---

## 6.5 Timeout Configuration

**🔸 Intermediate**

Multiple timeout layers exist in a MassTransit consumer calling external APIs:

1.  `HttpClient.Timeout`: Overall HTTP request timeout (Default 100s, recommend 30s).
2.  MassTransit Consumer Timeout: Maximum consumer processing time.
3.  `CancellationToken`: Passed through to enable clean cancellation.

```csharp
builder.Services.AddHttpClient<IPaymentGateway>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
});

// In consumer
public async Task Consume(ConsumeContext<IProcessPayment> context)
{
    using var cts = CancellationTokenSource.CreateLinkedTokenSource(
        context.CancellationToken);
    cts.CancelAfter(TimeSpan.FromSeconds(25)); // Slightly less than HTTP timeout

    await _gateway.ChargeAsync(context.Message, cts.Token);
}
```

### ⚠️ Common Mistakes
1.  Leaving default `HttpClient` timeout of **100 seconds**. A consumer waiting 100s blocks a thread and prevents checking for shutdown signals.
2.  Not passing `CancellationToken` to external calls.
3.  Setting HTTP timeout **longer** than the RabbitMQ consumer acknowledgement timeout.

---

## 6.6 Idempotency with External APIs

**🔺 Advanced**

When a consumer calls a 3rd-party API and the consumer is retried, the API call may execute multiple times. For operations like payment charges, this is dangerous.

### Strategy 1: Idempotency Keys

Many APIs (Stripe, PayPal) support idempotency keys.

```csharp
public async Task<PaymentResult> ChargeAsync(ChargeRequest request, CancellationToken ct)
{
    var httpRequest = new HttpRequestMessage(HttpMethod.Post, "/v1/charges");
    httpRequest.Headers.Add("Idempotency-Key", request.IdempotencyKey);
    httpRequest.Content = JsonContent.Create(MapToStripeRequest(request));
    var response = await _httpClient.SendAsync(httpRequest, ct);
    // Same idempotency key = same response, no duplicate charge
}
```
The idempotency key should be deterministic:
`var idempotencyKey = $"order-{orderId}-payment-attempt";`

### Strategy 2: Check-Then-Act

Before calling the API, check your database for an existing result.

```csharp
public async Task Consume(ConsumeContext<IProcessPayment> context)
{
    var existing = await _db.Payments
        .FirstOrDefaultAsync(p => p.OrderId == context.Message.OrderId);

    if (existing != null)
    {
        // Already processed, publish result without calling API
        await context.Publish<IPaymentProcessed>(new
        {
            OrderId = existing.OrderId,
            TransactionId = existing.TransactionId
        });
        return;
    }

    var result = await _gateway.ChargeAsync(context.Message);
    await _db.Payments.AddAsync(new Payment
    {
        OrderId = context.Message.OrderId,
        TransactionId = result.TransactionId
    });
    await _db.SaveChangesAsync();
    await context.Publish<IPaymentProcessed>(new { ... });
}
```

### Strategy 3: Outbox Pattern

Use MassTransit transactional outbox to ensure the database save and message publish are atomic. Even if the consumer retries, the outbox deduplicates messages.

---

## 6.7 Webhook Ingestion

**🔸 Intermediate**

Webhooks are HTTP callbacks from 3rd-party services into your system. They are the reverse of API calls.

```csharp
[ApiController]
[Route("api/webhooks")]
public class WebhookController : ControllerBase
{
    [HttpPost("stripe")]
    public async Task<IActionResult> StripeWebhook()
    {
        var json = await new StreamReader(Request.Body).ReadToEndAsync();
        var signature = Request.Headers["Stripe-Signature"];

        // STEP 1: Verify signature (critical for security)
        var stripeEvent = EventUtility.ConstructEvent(
            json, signature, _webhookSecret);

        // STEP 2: Idempotency check (webhooks may be sent multiple times)
        if (await _db.ProcessedWebhooks.AnyAsync(
            w => w.EventId == stripeEvent.Id))
        {
            return Ok(); // Already processed, acknowledge
        }

        // STEP 3: Publish to internal messaging (bridge webhook to EDA)
        switch (stripeEvent.Type)
        {
            case "payment_intent.succeeded":
                await _publishEndpoint.Publish<IExternalPaymentConfirmed>(new
                {
                    ExternalId = stripeEvent.Data.Object.Id,
                    Amount = ((PaymentIntent)stripeEvent.Data.Object).Amount
                });
                break;

            case "charge.refunded":
                await _publishEndpoint.Publish<IExternalRefundConfirmed>(new { ... });
                break;
        }

        // STEP 4: Record as processed
        _db.ProcessedWebhooks.Add(new ProcessedWebhook
        {
            EventId = stripeEvent.Id,
            ReceivedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();

        // STEP 5: Acknowledge (return 200 quickly)
        return Ok();
    }
}
```

**Key Principles:**
1.  **Always verify webhook signatures** to prevent spoofing.
2.  **Always deduplicate** (webhooks have at-least-once delivery).
3.  **Return 200 quickly**. Do NOT process inside the webhook handler. Publish to messaging and let consumers handle it asynchronously.
4.  If your endpoint returns non-200, the 3rd-party will retry request.

---

## 6.8 Polling vs Push Integration

**🔹 Basic**

| Feature | Push (Webhooks) | Polling |
| :--- | :--- | :--- |
| **Mechanism** | 3rd-party calls your endpoint | System periodically queries API |
| **Real-time** | Near real-time | Latency up to polling interval |
| **Efficiency** | Efficient (only calls on events) | Wasted calls if no changes |
| **Network** | Requires public endpoint | Works behind firewall |

**In MassTransit, implement polling as a scheduled background service:**

```csharp
public class ShippingStatusPoller : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var pendingShipments = await _db.Shipments
                .Where(s => s.Status != "Delivered")
                .ToListAsync(stoppingToken);

            foreach (var shipment in pendingShipments)
            {
                var status = await _shippingApi.GetStatus(shipment.TrackingNumber);
                if (status != shipment.LastKnownStatus)
                {
                    await _publishEndpoint.Publish<IShippingStatusChanged>(new
                    {
                        OrderId = shipment.OrderId,
                        NewStatus = status
                    });
                    shipment.LastKnownStatus = status;
                }
            }
            await _db.SaveChangesAsync(stoppingToken);
            await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
        }
    }
}
```

---

## 6.9 Claim Check Pattern

**🔸 Intermediate**

When message payloads are too large for the message broker, use the claim check pattern: store the data externally and send only a reference in the message.

```csharp
// Producer: Store large data, send reference
public async Task Consume(ConsumeContext<IReportGenerated> context)
{
    var reportData = GenerateLargeReport(context.Message);
    var blobUrl = await _blobStorage.UploadAsync(
        $"reports/{context.Message.ReportId}.pdf", reportData);

    await context.Publish<IReportReady>(new
    {
        ReportId = context.Message.ReportId,
        DataUrl = blobUrl  // Reference, not data
    });
}

// Consumer: Retrieve data using reference
public async Task Consume(ConsumeContext<IReportReady> context)
{
    var reportData = await _blobStorage.DownloadAsync(context.Message.DataUrl);
    await _emailService.SendReport(context.Message.ReportId, reportData);
}
```

**Use when:** Message would exceed broker limits (RabbitMQ default: 128MB, recommended < 1MB), large file processing, binary data transfer between services.

---

## 6.10 Anti-Corruption Layer

**🔸 Intermediate**

An **Anti-Corruption Layer (ACL)** translates between your domain model and the 3rd-party API's model. It prevents external API concepts (and dirty naming conventions) from leaking into your domain.

```csharp
// BAD: External model leaks into your domain
public class PaymentConsumer : IConsumer<IProcessPayment>
{
    public async Task Consume(ConsumeContext<IProcessPayment> context)
    {
        var stripeCharge = await _stripeClient.CreateCharge(
            new StripeChargeCreateOptions  // Stripe-specific model
            {
                Amount = (long)(context.Message.Amount * 100),
                Currency = "usd",
                Source = context.Message.StripeToken  // Stripe-specific field
            });
    }
}

// GOOD: ACL translates between domains
public class PaymentConsumer : IConsumer<IProcessPayment>
{
    private readonly IPaymentGateway _gateway;

    public async Task Consume(ConsumeContext<IProcessPayment> context)
    {
        var result = await _gateway.ChargeAsync(new ChargeRequest
        {
            OrderId = context.Message.OrderId,
            Amount = context.Message.Amount,  // Your domain amount (decimal)
            Currency = context.Message.Currency
        });
    }
}
```

---

## 6.11 Rate Limiting

**🔸 Intermediate**

External APIs enforce rate limits. Your consumers must respect them.

**Strategy 1: Polly Rate Limiter**
```csharp
builder.Services.AddHttpClient<IPaymentGateway>(client => { ... })
    .AddPolicyHandler(Policy.RateLimitAsync<HttpResponseMessage>(
        numberOfExecutions: 100,
        perTimeSpan: TimeSpan.FromSeconds(1)));
```

**Strategy 2: Consumer Concurrency Limiting**
```csharp
cfg.ReceiveEndpoint("process-payment", e =>
{
    e.PrefetchCount = 5;
    e.ConcurrentMessageLimit = 5;  // Max 5 messages processed simultaneously
});
```

**Strategy 3: Honor 429 Responses**
```csharp
.OrResult(r => r.StatusCode == HttpStatusCode.TooManyRequests)
.WaitAndRetryAsync(3, (retryAttempt, response, ctx) =>
{
    if (response?.Result?.Headers.RetryAfter?.Delta is TimeSpan delta)
        return delta;
    return TimeSpan.FromSeconds(Math.Pow(2, retryAttempt));
});
```

---

## 6.12 Caching External Responses

**🔹 Basic**

Cache responses from external APIs that return relatively stable data to improve performance and reduce costs.

```csharp
public class CachedExchangeRateService : IExchangeRateService
{
    private readonly IMemoryCache _cache;
    private readonly IExchangeRateApi _api;

    public async Task<decimal> GetRateAsync(string from, string to)
    {
        var key = $"exchange-rate:{from}:{to}";
        return await _cache.GetOrCreateAsync(key, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(15);
            return await _api.GetRate(from, to);
        });
    }
}
```

**DO NOT cache:** Payment results, real-time inventory, user-specific data that changes.
**DO cache:** Exchange rates, shipping rates, product catalogs, configuration.

---

## 6.13 Handling Partial Failures

**🔺 Advanced**

When a consumer calls multiple external APIs and one fails:

```csharp
public async Task Consume(ConsumeContext<IFulfillOrder> context)
{
    // Step 1: Charge payment (succeeds)
    var payment = await _paymentGateway.ChargeAsync(context.Message);

    // Step 2: Reserve inventory (fails!)
    var inventory = await _inventoryApi.ReserveAsync(context.Message);
    // Exception thrown here

    // Step 3: Never reached
    await _shippingApi.CreateLabel(context.Message);
}
```

**Problem:** Payment was charged but inventory reservation failed. On retry, payment is charged **again** (double charge).

**Solutions:**
1.  **Saga Pattern:** Each step is its own consumer with compensation logic.
2.  **Idempotency Keys:** Payment charge uses idempotency key, so retry is safe.
3.  **Check-then-Act:** Before charging, check if payment already exists.

**BEST PRACTICE:** Do not call multiple external APIs sequentially in a single consumer. Break into separate steps coordinated by a saga.

---

## 6.14 Contract Testing

**🔸 Intermediate**

3rd-party APIs can change without notice. Contract tests verify your integration against the live (test) API or a high-fidelity mock.

```csharp
[Fact]
public async Task Stripe_Charge_Endpoint_Returns_Expected_Shape()
{
    // Use Stripe test mode API keys
    var client = new HttpClient();
    client.DefaultRequestHeaders.Add("Authorization", "Bearer sk_test_...");

    var response = await client.PostAsync("https://api.stripe.com/v1/charges",
        new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["amount"] = "1000",
            ["currency"] = "usd",
            ["source"] = "tok_visa"
        }));

    response.StatusCode.Should().Be(HttpStatusCode.OK);
    var charge = await response.Content.ReadFromJsonAsync<JsonElement>();
    charge.GetProperty("id").GetString().Should().StartWith("ch_");
    charge.GetProperty("status").GetString().Should().Be("succeeded");
}
```

Run these tests on a schedule (daily CI job) to detect 3rd-party changes early.

---

## 6.15 Real-World Integration Patterns

**🔺 Advanced**

### Pattern 1: Payment Processing
-   **Workflow:** OrderSaga sends `ProcessPayment` command.
-   **Consumer:** calls Stripe with `IdempotencyKey = OrderId`.
-   **Success:** Save result to DB, publish `PaymentProcessed`.
-   **Failure:** Classify error. Retryable -> retry. Non-retryable -> publish `PaymentFailed`.
-   **Resilience:** Circuit breaker on HTTP client. Rate limit respecting.

### Pattern 2: Shipping Label Creation
-   **Constraint:** API is slow (2-5 seconds) and sometimes down.
-   **Implementation:** Use long consumer timeout (30s).
-   **Optimization:** Cache carrier rates (15-minute TTL).
-   **Status Updates:** Don't poll every second. Poll for tracking updates every 30 minutes, or use Webhooks if available.

### Pattern 3: Email/SMS Notifications
-   **Principle:** Non-critical path. Failure should NOT block the business flow.
-   **Implementation:** Separate `notification-queue` with independent retry policy.
-   **Failure handling:** Log failures but do not compensate (user can be notified later or manually).
-   **Rate Limit:** SendGrid allows ~100 emails/second. Limit consumer concurrency to avoid 429s.

### Pattern 4: Credit/KYC Check
-   **Constraint:** High latency (5-15 seconds) and expensive per call.
-   **Implementation:** Result is cacheable per customer (24-hour TTL).
-   **Timeouts:** Saga waits for result with 60-second timeout.
-   **Fallback:** On timeout, flag for manual review, do not auto-reject.

---
