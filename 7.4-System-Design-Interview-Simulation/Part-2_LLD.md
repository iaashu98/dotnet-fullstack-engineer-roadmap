# Part 2 — Low-Level Design in C#

> **System Design Interview Simulation — Senior .NET Backend Engineer (6 YOE)**
> The interviewer says: *"Let's go deeper into implementation. Show me how you'd build this in C#."*

---

# STEP 3 — LLD (C# Focus)

## Interviewer Cross-Questions

### Entity Design

> **Q: "Show me your core entities. How do you model points at the domain level?"**

**Senior-Level Answer:**

I'd follow Clean Architecture: Domain entities are pure C# classes with no framework dependencies. Business rules live in the domain. Persistence is an infrastructure concern.

```csharp
// ===== DOMAIN LAYER =====

namespace LoyaltyEngine.Domain.Entities;

public class PointBalance
{
    public int Id { get; private set; }
    public int UserId { get; private set; }
    public int TenantId { get; private set; }
    public decimal Available { get; private set; }
    public decimal TotalEarned { get; private set; }
    public decimal TotalRedeemed { get; private set; }
    public decimal TotalExpired { get; private set; }
    public byte[] RowVersion { get; private set; } = null!; // Optimistic concurrency

    // Business methods — not anemic
    public void Earn(decimal points)
    {
        if (points <= 0) throw new DomainException("Earn amount must be positive");
        Available += points;
        TotalEarned += points;
    }

    public void Redeem(decimal points)
    {
        if (points <= 0) throw new DomainException("Redeem amount must be positive");
        if (Available < points) throw new InsufficientPointsException(Available, points);
        Available -= points;
        TotalRedeemed += points;
    }

    public void Expire(decimal points)
    {
        if (points > Available) points = Available; // Can't expire more than available
        Available -= points;
        TotalExpired += points;
    }

    public void TransferOut(decimal points)
    {
        if (Available < points) throw new InsufficientPointsException(Available, points);
        Available -= points;
    }

    public void TransferIn(decimal points)
    {
        if (points <= 0) throw new DomainException("Transfer amount must be positive");
        Available += points;
    }
}
```

```csharp
public class PointTransaction
{
    public long Id { get; private set; }
    public int BalanceId { get; private set; }
    public int UserId { get; private set; }
    public int TenantId { get; private set; }
    public TransactionType Type { get; private set; }
    public decimal Points { get; private set; }
    public string? OrderId { get; private set; }            // For earn/redeem linking
    public string? IdempotencyKey { get; private set; }     // Prevent duplicate processing
    public string? ReferenceId { get; private set; }        // External reference
    public DateTime CreatedAt { get; private set; }
    public DateTime? ExpiresAt { get; private set; }        // For earned points

    // Factory methods — controlled creation
    public static PointTransaction CreateEarn(int userId, int tenantId, int balanceId,
        decimal points, string orderId, string idempotencyKey, DateTime expiresAt)
    {
        return new PointTransaction
        {
            UserId = userId, TenantId = tenantId, BalanceId = balanceId,
            Type = TransactionType.Earn, Points = points,
            OrderId = orderId, IdempotencyKey = idempotencyKey,
            ExpiresAt = expiresAt, CreatedAt = DateTime.UtcNow
        };
    }

    public static PointTransaction CreateRedeem(int userId, int tenantId, int balanceId,
        decimal points, string orderId, string idempotencyKey)
    {
        return new PointTransaction
        {
            UserId = userId, TenantId = tenantId, BalanceId = balanceId,
            Type = TransactionType.Redeem, Points = -points,
            OrderId = orderId, IdempotencyKey = idempotencyKey,
            CreatedAt = DateTime.UtcNow
        };
    }
}

public enum TransactionType
{
    Earn,
    Redeem,
    Expire,
    TransferIn,
    TransferOut,
    Adjustment // Admin correction
}
```

```csharp
public class EarnRule
{
    public int Id { get; private set; }
    public int TenantId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public decimal Multiplier { get; private set; }       // Points per currency unit
    public decimal? MinOrderAmount { get; private set; }  // Minimum order to qualify
    public decimal? MaxPointsPerOrder { get; private set; }
    public DateTime ValidFrom { get; private set; }
    public DateTime? ValidTo { get; private set; }
    public bool IsActive { get; private set; }

    public decimal CalculatePoints(decimal orderAmount)
    {
        if (orderAmount < (MinOrderAmount ?? 0)) return 0;
        var points = orderAmount * Multiplier;
        return MaxPointsPerOrder.HasValue ? Math.Min(points, MaxPointsPerOrder.Value) : points;
    }
}
```

---

### Service Interfaces & Contracts

> **Q: "Show me the service layer interfaces. How do you separate concerns?"**

```csharp
// ===== APPLICATION LAYER — Interfaces =====

namespace LoyaltyEngine.Application.Interfaces;

public interface IPointBalanceService
{
    Task<PointBalanceDto> GetBalanceAsync(int userId, CancellationToken ct);
    Task<PaginatedResult<PointTransactionDto>> GetHistoryAsync(
        int userId, int page, int pageSize, CancellationToken ct);
}

public interface IEarnService
{
    /// <summary>
    /// Publishes earn event to queue. Returns immediately.
    /// Idempotent: duplicate calls with same idempotencyKey are no-ops.
    /// </summary>
    Task<EarnResult> EarnAsync(EarnCommand command, CancellationToken ct);
}

public interface IRedemptionService
{
    /// <summary>
    /// Synchronous, atomic point deduction.
    /// Uses optimistic concurrency (RowVersion).
    /// Idempotent: duplicate calls with same idempotencyKey return original result.
    /// </summary>
    Task<RedemptionResult> RedeemAsync(RedeemCommand command, CancellationToken ct);
}

public interface ITransferService
{
    Task<TransferResult> TransferAsync(TransferCommand command, CancellationToken ct);
}

public interface IExpiryService
{
    /// <summary>
    /// Background batch: expires points older than 12 months.
    /// Processes in chunks of 500 to avoid long transactions.
    /// </summary>
    Task<ExpiryResult> ProcessExpiryBatchAsync(int tenantId, CancellationToken ct);
}
```

```csharp
// ===== Repository Contracts (Domain defines, Infrastructure implements) =====

namespace LoyaltyEngine.Domain.Interfaces;

public interface IPointBalanceRepository
{
    Task<PointBalance?> GetByUserIdAsync(int userId, int tenantId, CancellationToken ct);
    Task<PointBalance> GetByUserIdForUpdateAsync(int userId, int tenantId, CancellationToken ct);
    Task AddAsync(PointBalance balance, CancellationToken ct);
    Task<bool> ExistsAsync(int userId, int tenantId, CancellationToken ct);
}

public interface IPointTransactionRepository
{
    Task AddAsync(PointTransaction transaction, CancellationToken ct);
    Task<bool> ExistsByIdempotencyKeyAsync(string idempotencyKey, CancellationToken ct);
    Task<PaginatedResult<PointTransaction>> GetByUserIdAsync(
        int userId, int tenantId, int page, int pageSize, CancellationToken ct);
    Task<List<PointTransaction>> GetExpiredUnprocessedAsync(
        int tenantId, DateTime cutoff, int batchSize, CancellationToken ct);
}
```

---

### DTOs & Commands

> **Q: "How do you separate DTOs from domain entities? Why?"**

```csharp
// ===== Commands (input) =====

namespace LoyaltyEngine.Application.Commands;

public record EarnCommand(
    int UserId,
    int TenantId,
    decimal OrderAmount,
    string OrderId,
    string IdempotencyKey);

public record RedeemCommand(
    int UserId,
    int TenantId,
    decimal Points,
    string OrderId,
    string IdempotencyKey);

public record TransferCommand(
    int FromUserId,
    int ToUserId,
    int TenantId,
    decimal Points,
    string IdempotencyKey);

// ===== DTOs (output) =====

namespace LoyaltyEngine.Application.DTOs;

public record PointBalanceDto(
    int UserId,
    decimal Available,
    decimal TotalEarned,
    decimal TotalRedeemed,
    decimal TotalExpired);

public record PointTransactionDto(
    long Id,
    TransactionType Type,
    decimal Points,
    string? OrderId,
    DateTime CreatedAt,
    DateTime? ExpiresAt);

// ===== Results (operation outcomes) =====

public abstract record RedemptionResult
{
    public record Success(decimal RemainingBalance) : RedemptionResult;
    public record InsufficientPoints(decimal Available, decimal Requested) : RedemptionResult;
    public record AlreadyProcessed(string IdempotencyKey) : RedemptionResult;
    public record ConcurrencyConflict : RedemptionResult;
}
```

**Why separate DTOs?**
- Domain entities have business methods and internal state — never expose directly to API consumers.
- DTOs are flat, serialization-safe, and versioned for API compatibility.
- Commands are validated at the API boundary (FluentValidation). Domain entities enforce business rules.

---

### Service Implementation — Redeem (Most Critical Path)

> **Q: "Show me the full Redeem implementation with all production concerns."**

```csharp
namespace LoyaltyEngine.Application.Services;

public class RedemptionService : IRedemptionService
{
    private readonly IPointBalanceRepository _balanceRepo;
    private readonly IPointTransactionRepository _transactionRepo;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICacheService _cache;
    private readonly ILogger<RedemptionService> _logger;

    public RedemptionService(
        IPointBalanceRepository balanceRepo,
        IPointTransactionRepository transactionRepo,
        IUnitOfWork unitOfWork,
        ICacheService cache,
        ILogger<RedemptionService> logger)
    {
        _balanceRepo = balanceRepo;
        _transactionRepo = transactionRepo;
        _unitOfWork = unitOfWork;
        _cache = cache;
        _logger = logger;
    }

    public async Task<RedemptionResult> RedeemAsync(RedeemCommand command, CancellationToken ct)
    {
        // 1. Idempotency check — already processed?
        if (await _transactionRepo.ExistsByIdempotencyKeyAsync(command.IdempotencyKey, ct))
        {
            _logger.LogInformation("Duplicate redemption detected. IdempotencyKey: {Key}",
                command.IdempotencyKey);
            return new RedemptionResult.AlreadyProcessed(command.IdempotencyKey);
        }

        // 2. Begin transaction
        await using var transaction = await _unitOfWork.BeginTransactionAsync(ct);

        try
        {
            // 3. Load balance with row-level lock (SELECT ... FOR UPDATE)
            var balance = await _balanceRepo.GetByUserIdForUpdateAsync(
                command.UserId, command.TenantId, ct);

            // 4. Domain logic — throws InsufficientPointsException if not enough
            try
            {
                balance.Redeem(command.Points);
            }
            catch (InsufficientPointsException)
            {
                return new RedemptionResult.InsufficientPoints(balance.Available, command.Points);
            }

            // 5. Record transaction
            var pointTransaction = PointTransaction.CreateRedeem(
                command.UserId, command.TenantId, balance.Id,
                command.Points, command.OrderId, command.IdempotencyKey);

            await _transactionRepo.AddAsync(pointTransaction, ct);

            // 6. Commit
            await _unitOfWork.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            _logger.LogInformation(
                "Redeemed {Points} points for User {UserId} Tenant {TenantId}. Remaining: {Remaining}",
                command.Points, command.UserId, command.TenantId, balance.Available);

            // 7. Invalidate cache AFTER commit
            await _cache.RemoveAsync($"balance:{command.TenantId}:{command.UserId}", ct);

            return new RedemptionResult.Success(balance.Available);
        }
        catch (DbUpdateConcurrencyException)
        {
            _logger.LogWarning("Concurrency conflict during redemption for User {UserId}",
                command.UserId);
            return new RedemptionResult.ConcurrencyConflict();
        }
    }
}
```

---

### Earn Service — Async Processing

> **Q: "Earn is async — show me the publish side and the consumer side."**

```csharp
// ===== PUBLISH SIDE (API) =====

public class EarnService : IEarnService
{
    private readonly IPointTransactionRepository _transactionRepo;
    private readonly IPublishEndpoint _publisher;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<EarnService> _logger;

    public async Task<EarnResult> EarnAsync(EarnCommand command, CancellationToken ct)
    {
        // Idempotency check
        if (await _transactionRepo.ExistsByIdempotencyKeyAsync(command.IdempotencyKey, ct))
            return EarnResult.AlreadyProcessed;

        // Publish to queue (MassTransit outbox pattern)
        await _publisher.Publish(new PointsEarnRequestedEvent
        {
            UserId = command.UserId,
            TenantId = command.TenantId,
            OrderAmount = command.OrderAmount,
            OrderId = command.OrderId,
            IdempotencyKey = command.IdempotencyKey,
            RequestedAt = DateTime.UtcNow
        }, ct);

        _logger.LogInformation("Earn request published for User {UserId}, Order {OrderId}",
            command.UserId, command.OrderId);

        return EarnResult.Accepted;
    }
}
```

```csharp
// ===== CONSUMER SIDE (Background Worker) =====

public class PointsEarnConsumer : IConsumer<PointsEarnRequestedEvent>
{
    private readonly IPointBalanceRepository _balanceRepo;
    private readonly IPointTransactionRepository _transactionRepo;
    private readonly IEarnRuleRepository _earnRuleRepo;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ICacheService _cache;
    private readonly ILogger<PointsEarnConsumer> _logger;

    public async Task Consume(ConsumeContext<PointsEarnRequestedEvent> context)
    {
        var msg = context.Message;
        var ct = context.CancellationToken;

        // Idempotency — already processed?
        if (await _transactionRepo.ExistsByIdempotencyKeyAsync(msg.IdempotencyKey, ct))
        {
            _logger.LogInformation("Duplicate earn event skipped. Key: {Key}", msg.IdempotencyKey);
            return;
        }

        // Get applicable earn rule
        var rule = await _earnRuleRepo.GetActiveRuleAsync(msg.TenantId, ct)
            ?? throw new InvalidOperationException($"No active earn rule for tenant {msg.TenantId}");

        var pointsToEarn = rule.CalculatePoints(msg.OrderAmount);
        if (pointsToEarn <= 0) return; // Order doesn't qualify

        // Get or create balance
        var balance = await _balanceRepo.GetByUserIdAsync(msg.UserId, msg.TenantId, ct);
        if (balance == null)
        {
            balance = new PointBalance(msg.UserId, msg.TenantId);
            await _balanceRepo.AddAsync(balance, ct);
        }

        // Domain logic
        balance.Earn(pointsToEarn);

        // Record transaction
        var expiresAt = DateTime.UtcNow.AddMonths(12);
        var transaction = PointTransaction.CreateEarn(
            msg.UserId, msg.TenantId, balance.Id,
            pointsToEarn, msg.OrderId, msg.IdempotencyKey, expiresAt);

        await _transactionRepo.AddAsync(transaction, ct);
        await _unitOfWork.SaveChangesAsync(ct);

        // Invalidate cache
        await _cache.RemoveAsync($"balance:{msg.TenantId}:{msg.UserId}", ct);

        _logger.LogInformation(
            "Earned {Points} points for User {UserId}, Order {OrderId}",
            pointsToEarn, msg.UserId, msg.OrderId);
    }
}
```

---

### Point Expiry — Background Worker

> **Q: "How do you handle point expiry without blocking live traffic?"**

```csharp
public class PointExpiryWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PointExpiryWorker> _logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var expiryService = scope.ServiceProvider.GetRequiredService<IExpiryService>();
                var tenantRepo = scope.ServiceProvider.GetRequiredService<ITenantRepository>();

                var tenants = await tenantRepo.GetAllActiveAsync(stoppingToken);

                foreach (var tenant in tenants)
                {
                    var result = await expiryService.ProcessExpiryBatchAsync(tenant.Id, stoppingToken);
                    if (result.ExpiredCount > 0)
                    {
                        _logger.LogInformation(
                            "Expired {Count} transactions ({Points} points) for Tenant {TenantId}",
                            result.ExpiredCount, result.TotalPointsExpired, tenant.Id);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in PointExpiryWorker");
            }

            await Task.Delay(TimeSpan.FromHours(1), stoppingToken); // Run hourly
        }
    }
}

// ExpiryService processes in batches of 500 to avoid long-running transactions
public class ExpiryService : IExpiryService
{
    public async Task<ExpiryResult> ProcessExpiryBatchAsync(int tenantId, CancellationToken ct)
    {
        var cutoff = DateTime.UtcNow;
        int totalExpired = 0;
        decimal totalPoints = 0;

        while (true)
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var batch = await db.PointTransactions
                .Where(t => t.TenantId == tenantId
                    && t.Type == TransactionType.Earn
                    && t.ExpiresAt <= cutoff
                    && !t.IsExpired)
                .OrderBy(t => t.ExpiresAt)
                .Take(500)
                .ToListAsync(ct);

            if (batch.Count == 0) break;

            foreach (var txn in batch)
            {
                var balance = await db.PointBalances.FindAsync(txn.BalanceId, ct);
                balance!.Expire(txn.Points);
                txn.MarkExpired();

                db.PointTransactions.Add(PointTransaction.CreateExpiry(
                    txn.UserId, txn.TenantId, txn.BalanceId, txn.Points));
            }

            await db.SaveChangesAsync(ct);
            totalExpired += batch.Count;
            totalPoints += batch.Sum(t => t.Points);

            // Small delay between batches to avoid DB pressure
            await Task.Delay(100, ct);
        }

        return new ExpiryResult(totalExpired, totalPoints);
    }
}
```

---

### Validation Layer

> **Q: "Where do you validate? How?"**

```csharp
// FluentValidation at the API boundary
public class RedeemCommandValidator : AbstractValidator<RedeemCommand>
{
    public RedeemCommandValidator()
    {
        RuleFor(x => x.UserId).GreaterThan(0);
        RuleFor(x => x.TenantId).GreaterThan(0);
        RuleFor(x => x.Points).GreaterThan(0)
            .WithMessage("Redemption amount must be positive");
        RuleFor(x => x.Points).LessThanOrEqualTo(100_000)
            .WithMessage("Single redemption cannot exceed 100,000 points");
        RuleFor(x => x.OrderId).NotEmpty();
        RuleFor(x => x.IdempotencyKey).NotEmpty().MaximumLength(64);
    }
}

// MediatR pipeline behavior validates before handler executes
public class ValidationBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    private readonly IEnumerable<IValidator<TRequest>> _validators;

    public async Task<TResponse> Handle(TRequest request,
        RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        var failures = _validators
            .Select(v => v.Validate(request))
            .SelectMany(r => r.Errors)
            .Where(f => f != null)
            .ToList();

        if (failures.Any())
            throw new ValidationException(failures);

        return await next();
    }
}
```

---

### Controller (Thin — Delegates Everything)

```csharp
[ApiController]
[Route("api/v1/points")]
[Authorize]
public class PointsController : ControllerBase
{
    private readonly IMediator _mediator;

    [HttpGet("balance")]
    [ProducesResponseType(typeof(PointBalanceDto), 200)]
    public async Task<IActionResult> GetBalance(CancellationToken ct)
    {
        var userId = User.GetUserId();
        var tenantId = User.GetTenantId();
        var balance = await _mediator.Send(new GetBalanceQuery(userId, tenantId), ct);
        return Ok(balance);
    }

    [HttpPost("redeem")]
    [ProducesResponseType(typeof(RedemptionResult.Success), 200)]
    [ProducesResponseType(typeof(RedemptionResult.InsufficientPoints), 400)]
    [ProducesResponseType(409)]
    public async Task<IActionResult> Redeem(RedeemRequest request, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var tenantId = User.GetTenantId();

        var result = await _mediator.Send(new RedeemCommand(
            userId, tenantId, request.Points, request.OrderId, request.IdempotencyKey), ct);

        return result switch
        {
            RedemptionResult.Success s => Ok(s),
            RedemptionResult.InsufficientPoints ip => BadRequest(ip),
            RedemptionResult.AlreadyProcessed => Ok(new { message = "Already processed" }),
            RedemptionResult.ConcurrencyConflict => Conflict(new { message = "Please retry" }),
            _ => StatusCode(500)
        };
    }

    [HttpPost("earn")]
    [ProducesResponseType(202)]
    public async Task<IActionResult> Earn(EarnRequest request, CancellationToken ct)
    {
        var tenantId = User.GetTenantId();
        await _mediator.Send(new EarnCommand(
            request.UserId, tenantId, request.OrderAmount,
            request.OrderId, request.IdempotencyKey), ct);
        return Accepted();
    }
}
```

---

### Project Structure

```
LoyaltyEngine/
├── src/
│   ├── LoyaltyEngine.Domain/                    # No dependencies
│   │   ├── Entities/
│   │   │   ├── PointBalance.cs
│   │   │   ├── PointTransaction.cs
│   │   │   └── EarnRule.cs
│   │   ├── Interfaces/
│   │   │   ├── IPointBalanceRepository.cs
│   │   │   └── IPointTransactionRepository.cs
│   │   ├── Exceptions/
│   │   │   ├── DomainException.cs
│   │   │   └── InsufficientPointsException.cs
│   │   └── Enums/
│   │       └── TransactionType.cs
│   ├── LoyaltyEngine.Application/                # Depends on Domain
│   │   ├── Commands/
│   │   ├── Queries/
│   │   ├── DTOs/
│   │   ├── Interfaces/
│   │   ├── Services/
│   │   ├── Validators/
│   │   └── Behaviors/
│   ├── LoyaltyEngine.Infrastructure/             # Depends on Domain, Application
│   │   ├── Data/
│   │   │   ├── AppDbContext.cs
│   │   │   ├── Configurations/
│   │   │   └── Repositories/
│   │   ├── Caching/
│   │   │   └── RedisCacheService.cs
│   │   └── Messaging/
│   │       └── MassTransitConfiguration.cs
│   └── LoyaltyEngine.Api/                        # Depends on Application, Infrastructure
│       ├── Controllers/
│       ├── Middleware/
│       └── Program.cs
└── tests/
    ├── LoyaltyEngine.UnitTests/
    └── LoyaltyEngine.IntegrationTests/
```
