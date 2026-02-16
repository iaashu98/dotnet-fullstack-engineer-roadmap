DISTRIBUTED SYSTEMS INTERVIEW PREPARATION GUIDE FOR SENIOR .NET DEVELOPERS
SECTION 6 - CONSUMING 3RD-PARTY APIs INSIDE EVENT-DRIVEN ARCHITECTURE
==============================================================================

TABLE OF CONTENTS
  6.1  Why 3rd-Party APIs Are Problematic in EDA
  6.2  Gateway Pattern
  6.3  Circuit Breaker on External Calls
  6.4  Retry Strategy for HTTP APIs
  6.5  Timeout Configuration
  6.6  Idempotency with External APIs
  6.7  Webhook Ingestion
  6.8  Polling vs Push Integration
  6.9  Claim Check Pattern
  6.10 Anti-Corruption Layer
  6.11 Rate Limiting
  6.12 Caching External Responses
  6.13 Handling Partial Failures
  6.14 Contract Testing
  6.15 Real-World Integration Patterns

==============================================================================

6.1 WHY 3RD-PARTY APIs ARE PROBLEMATIC IN EDA
==============================================================================

BASIC LEVEL

3rd-party APIs introduce unique challenges in event-driven architectures:

1. UNPREDICTABLE LATENCY: Your consumer processing time now depends on an external
   network call. A 50ms consumer becomes a 500ms+ consumer.

2. AVAILABILITY DEPENDENCY: If the 3rd-party is down, your consumer fails. In a message
   system, this means messages accumulate, retries fire, error queues fill.

3. RATE LIMITS: External APIs have rate limits. Consuming messages at high throughput
   can trigger rate limiting, causing cascading failures.

4. NON-IDEMPOTENT OPERATIONS: Some 3rd-party operations (payment charges, SMS sends)
   cannot be safely retried without side effects.

5. CONTRACT CHANGES: The 3rd-party can change their API without notice, breaking
   your consumers.

6. INCONSISTENT ERROR HANDLING: Different APIs return errors differently (HTTP status
   codes, error bodies, timeouts, connection resets).

7. NO TRANSACTIONAL GUARANTEE: You cannot include an HTTP call in a database transaction.
   If you process payment via API and then your database save fails, the payment is
   charged but your system does not know about it.

REAL-WORLD SCENARIO: Consumer processes payment via Stripe API. Stripe charges the card
(takes 2 seconds). Your consumer then tries to update the database. Database is temporarily
unavailable. Message goes to retry. On retry, the consumer calls Stripe AGAIN, causing a
double charge. Solution: Idempotency key with Stripe + outbox pattern.


==============================================================================

6.2 GATEWAY PATTERN
==============================================================================

INTERMEDIATE LEVEL

A gateway wraps all interactions with a specific 3rd-party API into a dedicated service
or class. This provides a single point for retry logic, circuit breaking, mapping, logging.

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

Benefits:
- All Stripe-specific mapping contained in one place.
- Easy to swap payment providers (implement new gateway, same interface).
- Centralized logging and error handling for all Stripe calls.
- Testable: mock IPaymentGateway in unit tests.

Registration with HttpClientFactory and Polly:

    builder.Services.AddHttpClient<IPaymentGateway, StripePaymentGateway>(client =>
    {
        client.BaseAddress = new Uri("https://api.stripe.com");
        client.DefaultRequestHeaders.Add("Authorization", "Bearer sk_live_...");
        client.Timeout = TimeSpan.FromSeconds(30);
    })
    .AddPolicyHandler(GetRetryPolicy())
    .AddPolicyHandler(GetCircuitBreakerPolicy());


==============================================================================

6.3 CIRCUIT BREAKER ON EXTERNAL CALLS
==============================================================================

INTERMEDIATE LEVEL

Circuit breaker prevents calling a 3rd-party API that is known to be down.

States: Closed (normal), Open (API is down, fail fast), Half-Open (testing recovery).

Using Polly with HttpClientFactory:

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

Using MassTransit's circuit breaker on the consumer level:

    e.UseCircuitBreaker(cb =>
    {
        cb.TrackingPeriod = TimeSpan.FromMinutes(1);
        cb.TripThreshold = 15;  // 15% failure rate
        cb.ActiveThreshold = 10;
        cb.ResetInterval = TimeSpan.FromMinutes(5);
    });

KEY DISTINCTION: Polly circuit breaker is on the HTTP client (per external API).
MassTransit circuit breaker is on the consumer endpoint (affects all messages).

Use Polly for external API resilience. Use MassTransit circuit breaker when consumer
failures should temporarily stop message processing.

REAL-WORLD SCENARIO: Payment gateway is down. Without circuit breaker, every message
attempts the API call, waits for timeout (30s), then fails. With 100 messages, that is
50 minutes of wasted processing time. Circuit breaker: After 5 failures, immediately
rejects new attempts for 30 seconds. Messages go to retry/DLQ. Consumer resources freed.


==============================================================================

6.4 RETRY STRATEGY FOR HTTP APIs
==============================================================================

INTERMEDIATE LEVEL

Different retry strategies for different error types:

RETRYABLE: 429 (Too Many Requests), 500 (Internal Server Error), 502 (Bad Gateway),
503 (Service Unavailable), 504 (Gateway Timeout), network timeouts, DNS failures.

NOT RETRYABLE: 400 (Bad Request), 401 (Unauthorized), 403 (Forbidden), 404 (Not Found),
422 (Validation Error). These indicate client errors that won't succeed on retry.

Polly retry with exponential backoff:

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

LAYERED RETRY STRATEGY:

Layer 1: Polly on HttpClient (retries HTTP transient errors, 3 attempts, seconds apart).
Layer 2: MassTransit consumer retry (retries consumer exceptions, 3 attempts with backoff).
Layer 3: MassTransit redelivery (delayed redelivery, 3 attempts over minutes/hours).
Layer 4: Error queue (manual intervention for persistent failures).

COMMON MISTAKES:
1. Retrying non-idempotent operations without idempotency keys.
2. Retrying 400/401/404 errors that will never succeed.
3. Not honoring Retry-After headers on 429 responses.
4. Multiplicative retry explosion: 3 Polly * 3 MassTransit * 3 redelivery = 27 attempts.


==============================================================================

6.5 TIMEOUT CONFIGURATION
==============================================================================

INTERMEDIATE LEVEL

Multiple timeout layers in a MassTransit consumer calling external APIs:

1. HttpClient.Timeout: Overall HTTP request timeout (default 100s, set to 30s).
2. MassTransit consumer timeout: Maximum consumer processing time.
3. CancellationToken: Passed through to enable clean cancellation.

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

COMMON MISTAKES:
1. Default HttpClient timeout of 100 seconds. A consumer waiting 100 seconds blocks
   a consumer thread and holds the message unacked.
2. Not passing CancellationToken to external calls.
3. Setting HTTP timeout longer than the RabbitMQ consumer acknowledgement timeout.


==============================================================================

6.6 IDEMPOTENCY WITH EXTERNAL APIS
==============================================================================

ADVANCED LEVEL

When a consumer calls a 3rd-party API and the consumer is retried, the API call
may execute multiple times. For operations like payment charges, this is dangerous.

STRATEGY 1: IDEMPOTENCY KEYS

Many APIs (Stripe, PayPal) support idempotency keys:

    public async Task<PaymentResult> ChargeAsync(ChargeRequest request, CancellationToken ct)
    {
        var httpRequest = new HttpRequestMessage(HttpMethod.Post, "/v1/charges");
        httpRequest.Headers.Add("Idempotency-Key", request.IdempotencyKey);
        httpRequest.Content = JsonContent.Create(MapToStripeRequest(request));
        var response = await _httpClient.SendAsync(httpRequest, ct);
        // Same idempotency key = same response, no duplicate charge
    }

The idempotency key should be deterministic:
    var idempotencyKey = $"order-{orderId}-payment-attempt";

STRATEGY 2: CHECK-THEN-ACT

Before calling the API, check your database for an existing result:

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

STRATEGY 3: OUTBOX PATTERN

Use MassTransit transactional outbox to ensure the database save and message publish
are atomic. Even if the consumer retries, the outbox deduplicates messages.

COMMON MISTAKES:
1. Using random GUIDs as idempotency keys (different on each retry, defeats the purpose).
2. Not persisting the API call result before publishing success events.
3. Race condition: two retries both check database (empty), both call API.
   Solution: Use unique constraint + try/catch for duplicate insert.


==============================================================================

6.7 WEBHOOK INGESTION
==============================================================================

INTERMEDIATE LEVEL

Webhooks are HTTP callbacks from 3rd-party services into your system. They are the
reverse of API calls: the external system calls YOU.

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

KEY PRINCIPLES:
1. Always verify webhook signatures to prevent spoofing.
2. Always deduplicate (webhooks have at-least-once delivery).
3. Return 200 quickly. Do NOT process inside the webhook handler. Publish to messaging
   and let consumers handle it asynchronously.
4. If your endpoint returns non-200, the 3rd-party will retry the webhook.

COMMON MISTAKES:
1. Not verifying signatures (security vulnerability).
2. Processing synchronously in the webhook handler (timeout risk).
3. Not handling duplicate webhook deliveries.
4. Not using the transactional outbox when publishing from webhook handlers.


==============================================================================

6.8 POLLING VS PUSH INTEGRATION
==============================================================================

BASIC LEVEL

PUSH (Webhooks): 3rd-party calls your endpoint when events happen.
Advantages: Near real-time, efficient (no unnecessary calls).
Disadvantages: Requires public endpoint, webhook reliability varies.

POLLING: Your system periodically queries the 3rd-party API for changes.
Advantages: Works behind firewalls, no public endpoint needed, you control timing.
Disadvantages: Latency (up to polling interval), wasted API calls, rate limit risk.

In MassTransit, implement polling as a scheduled consumer:

    // Background service that polls every 5 minutes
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


==============================================================================

6.9 CLAIM CHECK PATTERN
==============================================================================

INTERMEDIATE LEVEL

When message payloads are too large for the message broker, use the claim check pattern:
store the data externally and send only a reference in the message.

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

Use when: Message would exceed broker limits (RabbitMQ default: 128MB, recommended < 1MB),
large file processing, binary data transfer between services.

COMMON MISTAKES:
1. Storing large data directly in messages, causing broker memory pressure.
2. Not setting TTL on claim check storage (orphaned blobs accumulate).
3. Consumer assumes data is available instantly after message is received.


==============================================================================

6.10 ANTI-CORRUPTION LAYER
==============================================================================

INTERMEDIATE LEVEL

An anti-corruption layer (ACL) translates between your domain model and the 3rd-party
API's model. It prevents external API concepts from leaking into your domain.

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

    // Gateway handles translation
    public class StripePaymentGateway : IPaymentGateway
    {
        public async Task<PaymentResult> ChargeAsync(ChargeRequest request)
        {
            var stripeResponse = await _stripe.CreateCharge(new
            {
                amount = (long)(request.Amount * 100),  // Stripe uses cents
                currency = request.Currency.ToLower()
            });
            return new PaymentResult  // Translate back to your domain
            {
                TransactionId = stripeResponse.Id,
                Status = MapStatus(stripeResponse.Status)
            };
        }
    }


==============================================================================

6.11 RATE LIMITING
==============================================================================

INTERMEDIATE LEVEL

External APIs enforce rate limits. Your consumers must respect them.

STRATEGY 1: POLLY RATE LIMITER

    builder.Services.AddHttpClient<IPaymentGateway>(client => { ... })
        .AddPolicyHandler(Policy.RateLimitAsync<HttpResponseMessage>(
            numberOfExecutions: 100,
            perTimeSpan: TimeSpan.FromSeconds(1)));

STRATEGY 2: CONSUMER CONCURRENCY LIMITING

    cfg.ReceiveEndpoint("process-payment", e =>
    {
        e.PrefetchCount = 5;
        e.ConcurrentMessageLimit = 5;  // Max 5 messages processed simultaneously
    });

STRATEGY 3: HONOR 429 RESPONSES

    .OrResult(r => r.StatusCode == HttpStatusCode.TooManyRequests)
    .WaitAndRetryAsync(3, (retryAttempt, response, ctx) =>
    {
        if (response?.Result?.Headers.RetryAfter?.Delta is TimeSpan delta)
            return delta;
        return TimeSpan.FromSeconds(Math.Pow(2, retryAttempt));
    });

COMMON MISTAKES:
1. Not limiting consumer concurrency when calling rate-limited APIs.
2. Ignoring 429 Retry-After headers.
3. All service instances sharing the same rate limit but not coordinating.


==============================================================================

6.12 CACHING EXTERNAL RESPONSES
==============================================================================

BASIC LEVEL

Cache responses from external APIs that return relatively stable data.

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

Use IDistributedCache (Redis) when multiple instances need shared cache.

Do NOT cache: Payment results, real-time inventory, user-specific data that changes.
DO cache: Exchange rates, shipping rates, product catalogs, configuration.


==============================================================================

6.13 HANDLING PARTIAL FAILURES
==============================================================================

ADVANCED LEVEL

When a consumer calls multiple external APIs and one fails:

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

Problem: Payment was charged but inventory reservation failed. On retry, payment
is charged again (double charge).

Solutions:
1. Saga pattern: Each step is its own consumer with compensation.
2. Idempotency keys: Payment charge uses idempotency key, retry is safe.
3. Check-then-act: Before charging, check if payment already exists.
4. Outbox + saga tracking: Persist each step's result before proceeding.

BEST PRACTICE: Do not call multiple external APIs sequentially in a single consumer.
Break into separate steps coordinated by a saga.


==============================================================================

6.14 CONTRACT TESTING
==============================================================================

INTERMEDIATE LEVEL

3rd-party APIs can change without notice. Contract tests verify your integration.

    public class StripeGatewayContractTests
    {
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
            charge.GetProperty("amount").GetInt32().Should().Be(1000);
            charge.GetProperty("status").GetString().Should().Be("succeeded");
        }
    }

Run these tests on a schedule (daily CI job) to detect 3rd-party changes early.

For consumer testing with mocked external APIs, use WireMock:

    var server = WireMockServer.Start();
    server.Given(Request.Create().WithPath("/v1/charges").UsingPost())
        .RespondWith(Response.Create()
            .WithStatusCode(200)
            .WithBodyAsJson(new { id = "ch_test", status = "succeeded" }));


==============================================================================

6.15 REAL-WORLD INTEGRATION PATTERNS
==============================================================================

ADVANCED LEVEL

PATTERN 1: PAYMENT PROCESSING
    OrderSaga sends ProcessPayment command.
    PaymentConsumer receives command.
    PaymentConsumer calls Stripe with idempotency key = OrderId.
    On success: Save result to DB, publish PaymentProcessed.
    On failure: Classify error. Retryable -> retry. Non-retryable -> publish PaymentFailed.
    Circuit breaker on HTTP client. Rate limit respecting.

PATTERN 2: SHIPPING LABEL CREATION
    ShippingConsumer calls FedEx/UPS API.
    API is slow (2-5 seconds typical).
    Use longer consumer timeout (30s).
    Cache carrier rates (15-minute TTL).
    Poll for tracking updates every 30 minutes.
    Webhook for status changes (preferred if available).

PATTERN 3: EMAIL/SMS NOTIFICATIONS
    NotificationConsumer calls SendGrid/Twilio.
    Non-critical path: failure should not block business flow.
    Separate queue with independent retry policy.
    Log failures but do not compensate (user can be notified later).
    Rate limit: SendGrid allows 100 emails/second.

PATTERN 4: CREDIT/KYC CHECK
    Consumer calls credit bureau API.
    High latency (5-15 seconds).
    Result is cacheable per customer (24-hour TTL).
    Saga waits for result with 60-second timeout.
    On timeout: Flag for manual review, do not auto-reject.


==============================================================================
END OF SECTION 6
==============================================================================
