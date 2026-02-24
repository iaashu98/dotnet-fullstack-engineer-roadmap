# ASP.NET Core Web API Controller Handbook — Part 2

> **Scope:** Validation Pipeline → Dependency Injection → Action Results & Response Design → Filters  
> **Level:** Intermediate to Senior  
> **Runtime:** .NET 8 / ASP.NET Core 8

---

## 6. Validation Pipeline

### 6.1 How Validation Flows — The Complete Picture

```
Request arrives
    │
    ▼
Model Binding (deserialize JSON → C# object)
    │
    ▼
Data Annotation Validation (runs automatically)
    │
    ▼
ModelState populated with errors
    │
    ▼
[ApiController] checks ModelState
    │
    ├── Invalid → 400 BadRequest + ValidationProblemDetails (action never runs)
    │
    └── Valid → Action method executes
```

**Key insight:** Validation happens *between* model binding and action execution. By the time your action code runs, `ModelState` is already populated. With `[ApiController]`, you never see invalid input — the framework short-circuits before you.

### 6.2 Data Annotations

Data annotations are attributes on your DTO properties. They are the **first line** of validation.

```csharp
public record CreateProductDto
{
    [Required(ErrorMessage = "Product name is required")]
    [StringLength(200, MinimumLength = 3, 
        ErrorMessage = "Name must be between 3 and 200 characters")]
    public required string Name { get; init; }

    [StringLength(2000)]
    public string? Description { get; init; }

    [Required]
    [Range(0.01, 999999.99, ErrorMessage = "Price must be between $0.01 and $999,999.99")]
    public decimal Price { get; init; }

    [Required]
    [RegularExpression(@"^[A-Z]{2,10}$", ErrorMessage = "SKU must be 2-10 uppercase letters")]
    public required string Sku { get; init; }

    [Url(ErrorMessage = "Must be a valid URL")]
    public string? ImageUrl { get; init; }

    [EmailAddress]
    public string? SupportEmail { get; init; }

    [Range(0, int.MaxValue)]
    public int StockQuantity { get; init; }
}
```

**Common annotations and what they actually check:**

| Annotation | What It Does |
|-----------|-------------|
| `[Required]` | Value must be non-null (and non-empty for strings) |
| `[StringLength(max, min)]` | String length within bounds |
| `[Range(min, max)]` | Numeric/date value within range |
| `[RegularExpression(pattern)]` | Matches regex pattern |
| `[EmailAddress]` | Basic email format validation |
| `[Url]` | Basic URL format validation |
| `[Compare("OtherProperty")]` | Must equal another property's value |
| `[CreditCard]` | Luhn algorithm check |
| `[Phone]` | Basic phone format |
| `[MinLength(n)]` / `[MaxLength(n)]` | Collection/array length |

**How they work internally:** Each attribute inherits from `ValidationAttribute`. At validation time, the framework calls `IsValid(object? value, ValidationContext context)` on each attribute. If it returns `false`, the returned `ValidationResult` is added to `ModelState`.

### 6.3 ModelState

`ModelState` is a dictionary of `ModelStateEntry` objects. Each entry tracks:

- The **key** (property path, e.g., `"Name"`, `"Address.City"`)
- The **raw value** (what came from the request)
- The **attempted value** (string representation)
- **Validation state**: `Valid`, `Invalid`, `Skipped`
- **Errors**: Collection of `ModelError` objects

```csharp
// Without [ApiController], you check manually:
[HttpPost]
public IActionResult Create(CreateProductDto dto)
{
    if (!ModelState.IsValid)
    {
        // ModelState contains all validation errors
        var errors = ModelState
            .Where(x => x.Value?.Errors.Count > 0)
            .ToDictionary(
                kvp => kvp.Key,
                kvp => kvp.Value!.Errors.Select(e => e.ErrorMessage).ToArray()
            );
        
        return BadRequest(new { Errors = errors });
    }
    
    // Proceed with valid data
}
```

**With `[ApiController]`, you never write this code.** The framework handles it automatically and returns a standardized `ValidationProblemDetails` response:

```json
{
    "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
    "title": "One or more validation errors occurred.",
    "status": 400,
    "errors": {
        "Name": ["Product name is required"],
        "Price": ["Price must be between $0.01 and $999,999.99"]
    }
}
```

### 6.4 Customizing Automatic Validation Behavior

You can override how `[ApiController]` handles invalid `ModelState`:

```csharp
builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState
                .Where(e => e.Value?.Errors.Count > 0)
                .Select(e => new
                {
                    Field = e.Key,
                    Messages = e.Value!.Errors.Select(err => err.ErrorMessage)
                });

            var response = new
            {
                Type = "validation_error",
                Title = "Validation Failed",
                Status = 400,
                Errors = errors,
                TraceId = context.HttpContext.TraceIdentifier
            };

            return new BadRequestObjectResult(response);
        };
    });
```

### 6.5 Custom Validation Attributes

When built-in annotations aren't enough:

```csharp
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public class FutureDateAttribute : ValidationAttribute
{
    protected override ValidationResult? IsValid(object? value, ValidationContext context)
    {
        if (value is not DateTime dateValue)
            return ValidationResult.Success; // Let [Required] handle nulls
        
        if (dateValue <= DateTime.UtcNow)
        {
            return new ValidationResult(
                ErrorMessage ?? $"{context.DisplayName} must be a future date.",
                new[] { context.MemberName! }
            );
        }

        return ValidationResult.Success;
    }
}

// Usage
public record CreatePromotionDto
{
    [Required]
    public required string Name { get; init; }
    
    [Required]
    [FutureDate(ErrorMessage = "Start date must be in the future")]
    public DateTime StartDate { get; init; }
}
```

**Cross-property validation:**

```csharp
[AttributeUsage(AttributeTargets.Class)]
public class DateRangeAttribute : ValidationAttribute
{
    private readonly string _startProperty;
    private readonly string _endProperty;

    public DateRangeAttribute(string startProperty, string endProperty)
    {
        _startProperty = startProperty;
        _endProperty = endProperty;
    }

    protected override ValidationResult? IsValid(object? value, ValidationContext context)
    {
        var startProp = context.ObjectType.GetProperty(_startProperty);
        var endProp = context.ObjectType.GetProperty(_endProperty);

        if (startProp?.GetValue(value) is DateTime start &&
            endProp?.GetValue(value) is DateTime end)
        {
            if (end <= start)
            {
                return new ValidationResult(
                    ErrorMessage ?? "End date must be after start date.",
                    new[] { _endProperty }
                );
            }
        }

        return ValidationResult.Success;
    }
}

// Usage
[DateRange(nameof(StartDate), nameof(EndDate))]
public record CreatePromotionDto
{
    [Required]
    public required string Name { get; init; }
    
    [Required]
    public DateTime StartDate { get; init; }
    
    [Required]
    public DateTime EndDate { get; init; }
}
```

### 6.6 IValidatableObject — Self-Validating DTOs

For complex validation logic that doesn't fit in attributes:

```csharp
public record CreateOrderDto : IValidatableObject
{
    [Required]
    public required string CustomerId { get; init; }
    
    [Required]
    [MinLength(1, ErrorMessage = "Order must have at least one item")]
    public required List<OrderItemDto> Items { get; init; }
    
    public string? DiscountCode { get; init; }
    public decimal? DiscountAmount { get; init; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        // Cross-field validation
        if (DiscountCode is not null && DiscountAmount is null)
        {
            yield return new ValidationResult(
                "Discount amount is required when a discount code is provided",
                new[] { nameof(DiscountAmount) }
            );
        }

        // Business rule validation
        if (Items.Sum(i => i.Quantity * i.UnitPrice) > 50000)
        {
            yield return new ValidationResult(
                "Orders exceeding $50,000 require manager approval",
                new[] { nameof(Items) }
            );
        }

        // Duplicate check
        var duplicateSkus = Items
            .GroupBy(i => i.Sku)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key);
        
        if (duplicateSkus.Any())
        {
            yield return new ValidationResult(
                $"Duplicate SKUs found: {string.Join(", ", duplicateSkus)}",
                new[] { nameof(Items) }
            );
        }
    }
}
```

**Execution order:** Data annotations run first. If they all pass, `IValidatableObject.Validate()` runs. If annotations fail, `Validate()` is **not** called.

### 6.7 FluentValidation Integration (Intermediate)

FluentValidation provides a **code-first**, composable validation approach:

```bash
dotnet add package FluentValidation.AspNetCore
```

**Step 1: Define a validator**

```csharp
public class CreateProductDtoValidator : AbstractValidator<CreateProductDto>
{
    public CreateProductDtoValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Product name is required")
            .Length(3, 200).WithMessage("Name must be between 3 and 200 characters")
            .Must(name => !name.Contains("<script>", StringComparison.OrdinalIgnoreCase))
            .WithMessage("Name contains forbidden content");

        RuleFor(x => x.Price)
            .GreaterThan(0).WithMessage("Price must be positive")
            .LessThanOrEqualTo(999999.99m)
            .PrecisionScale(8, 2, ignoreTrailingZeros: true)
            .WithMessage("Price must have at most 2 decimal places");

        RuleFor(x => x.Sku)
            .NotEmpty()
            .Matches(@"^[A-Z]{2,4}-\d{4,8}$")
            .WithMessage("SKU must follow format: XX-0000 (e.g., EL-1234)");

        RuleFor(x => x.Tags)
            .Must(tags => tags == null || tags.Count <= 10)
            .WithMessage("Maximum 10 tags allowed");

        RuleForEach(x => x.Tags)
            .NotEmpty()
            .MaximumLength(50);
    }
}
```

**Step 2: Register FluentValidation**

```csharp
// Modern approach (.NET 8) — manual integration
builder.Services.AddValidatorsFromAssemblyContaining<CreateProductDtoValidator>();

// Option A: Use with [ApiController] automatic validation via a filter
builder.Services.AddControllers(options =>
{
    options.Filters.Add<FluentValidationFilter>();
});

// Option B: Call manually in action methods
```

**Step 3: Create a validation filter (recommended)**

```csharp
public class FluentValidationFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(
        ActionExecutingContext context, 
        ActionExecutionDelegate next)
    {
        foreach (var (key, value) in context.ActionArguments)
        {
            if (value is null) continue;
            
            var validatorType = typeof(IValidator<>).MakeGenericType(value.GetType());
            var validator = context.HttpContext.RequestServices
                .GetService(validatorType) as IValidator;
            
            if (validator is null) continue;

            var validationContext = new ValidationContext<object>(value);
            var result = await validator.ValidateAsync(validationContext);

            if (!result.IsValid)
            {
                foreach (var error in result.Errors)
                {
                    context.ModelState.AddModelError(error.PropertyName, error.ErrorMessage);
                }
            }
        }

        if (!context.ModelState.IsValid)
        {
            context.Result = new BadRequestObjectResult(
                new ValidationProblemDetails(context.ModelState));
            return;
        }

        await next();
    }
}
```

**When to use FluentValidation vs Data Annotations:**

| Criteria | Data Annotations | FluentValidation |
|----------|-----------------|------------------|
| Simple property validation | ✅ Perfect | Overkill |
| Cross-property rules | ❌ Clunky | ✅ Clean |
| Conditional validation | ❌ Not supported | ✅ `.When()` / `.Unless()` |
| Async validation (DB checks) | ❌ Not supported | ✅ `.MustAsync()` |
| Unit testing validators | ❌ Hard to test | ✅ First-class support |
| Team familiarity | ✅ Universally known | Requires learning |

---

## 7. Dependency Injection in Controllers

### 7.1 How DI Container Resolves Controllers

Controllers are **not registered in DI by default**. They are created by `DefaultControllerActivator`, which uses `ActivatorUtilities.CreateInstance()`. This:

1. Reads the controller's constructor parameters
2. Resolves each parameter from the DI container
3. Creates the controller instance
4. The controller lives for the duration of the request

```csharp
[ApiController]
[Route("api/[controller]")]
public class ProductsController : ControllerBase
{
    private readonly IProductService _productService;
    private readonly ILogger<ProductsController> _logger;

    // Constructor injection — the standard pattern
    public ProductsController(
        IProductService productService,
        ILogger<ProductsController> logger)
    {
        _productService = productService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<ActionResult<List<ProductDto>>> GetAll()
    {
        var products = await _productService.GetAllAsync();
        return Ok(products);
    }
}
```

**Alternative: Register controllers in DI explicitly**

```csharp
builder.Services.AddControllers()
    .AddControllersAsServices(); // Now controllers ARE in the DI container
```

This allows you to mock controllers directly in integration tests and apply DI decorators. But for 99% of cases, the default behavior is fine.

### 7.2 Service Lifetimes — Mental Model

```
┌─────────────────────────────────────────────────────────┐
│                    APPLICATION LIFETIME                   │
│                                                          │
│  Singleton: One instance for the entire app lifetime     │
│  Created first time requested, never recreated           │
│  ┌──────────────────────────────────────────────────┐   │
│  │              REQUEST 1 SCOPE                      │   │
│  │                                                   │   │
│  │  Scoped: One instance per HTTP request            │   │
│  │  Created when first requested in this scope       │   │
│  │  Disposed when request ends                       │   │
│  │  ┌───────────────────────────────────────────┐   │   │
│  │  │  Transient: New instance every time        │   │   │
│  │  │  IServiceA → instance #1                   │   │   │
│  │  │  IServiceA → instance #2 (different!)      │   │   │
│  │  └───────────────────────────────────────────┘   │   │
│  └──────────────────────────────────────────────────┘   │
│  ┌──────────────────────────────────────────────────┐   │
│  │              REQUEST 2 SCOPE                      │   │
│  │  Scoped: NEW instance (different from Request 1)  │   │
│  │  Transient: NEW instances again                   │   │
│  └──────────────────────────────────────────────────┘   │
└─────────────────────────────────────────────────────────┘
```

| Lifetime | When to Use | Example |
|----------|-------------|---------|
| **Transient** | Lightweight, stateless services | Validators, mappers, utility classes |
| **Scoped** | Services that hold per-request state | DbContext, Unit of Work, current user context |
| **Singleton** | Shared, thread-safe, expensive-to-create services | Configuration, HttpClient factory, caches |

```csharp
// Registration in Program.cs
builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<IProductRepository, ProductRepository>();
builder.Services.AddSingleton<ICacheService, RedisCacheService>();
builder.Services.AddTransient<IEmailService, SmtpEmailService>();
```

### 7.3 The Captive Dependency Anti-Pattern

This is the **#1 DI mistake** in .NET applications:

```csharp
// ❌ DANGEROUS: Singleton depends on Scoped
builder.Services.AddSingleton<IMyCacheService, MyCacheService>();
builder.Services.AddScoped<IProductRepository, ProductRepository>();

public class MyCacheService : IMyCacheService
{
    private readonly IProductRepository _repo; // Scoped → captured by Singleton!

    public MyCacheService(IProductRepository repo)
    {
        _repo = repo; // This repository instance lives FOREVER now
        // Its DbContext is disposed but the reference is alive
        // Every subsequent call will use a disposed DbContext → CRASH
    }
}
```

**Rule:** A service can only depend on services with an **equal or longer** lifetime:

```
Transient → can depend on: Transient, Scoped, Singleton
Scoped    → can depend on: Scoped, Singleton
Singleton → can depend on: Singleton ONLY
```

**Detection:** In development, enable scope validation:

```csharp
var builder = WebApplication.CreateBuilder(args);

// .NET 8+ enables this by default in Development
// For explicit control:
builder.Host.UseDefaultServiceProvider(options =>
{
    options.ValidateScopes = true;  // Throws if scoped service is resolved from root
    options.ValidateOnBuild = true; // Validates at startup, not at first request
});
```

### 7.4 [FromServices] vs Constructor Injection

```csharp
// Constructor injection — use for dependencies needed in MOST actions
public class OrdersController : ControllerBase
{
    private readonly IOrderService _orderService;
    
    public OrdersController(IOrderService orderService)
    {
        _orderService = orderService;
    }
    
    [HttpPost("export")]
    public async Task<IActionResult> Export(
        [FromServices] IExportService exportService) // Only needed here
    {
        // exportService is resolved ONLY when this action is called
    }
}
```

**When to use `[FromServices]`:**
- A dependency is needed in only **one** action method
- The dependency is expensive to create
- You want to avoid bloating the constructor

**In .NET 8, `[FromServices]` is inferred** for interface/class parameters that are registered in DI (when using `[ApiController]`). But explicit annotation is clearer.

### 7.5 Primary Constructors (C# 12 / .NET 8)

```csharp
[ApiController]
[Route("api/[controller]")]
public class ProductsController(
    IProductService productService,
    ILogger<ProductsController> logger) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<ProductDto>>> GetAll()
    {
        logger.LogInformation("Fetching all products");
        var products = await productService.GetAllAsync();
        return Ok(products);
    }
}
```

**Warning:** With primary constructors, the parameters are **mutable** (they're just constructor parameters captured as fields). The tradition of `readonly` fields is lost. Be aware of this trade-off.

### 7.6 Common DI Mistakes in Controllers

**Mistake 1: Service Locator Pattern**

```csharp
// ❌ Anti-pattern: resolving from HttpContext manually
[HttpGet]
public IActionResult Get()
{
    var service = HttpContext.RequestServices.GetRequiredService<IProductService>();
    // This hides dependencies, makes testing harder, violates DI principles
}
```

**Mistake 2: Injecting IServiceProvider**

```csharp
// ❌ Unless you have a very specific reason (factory pattern), avoid this
public ProductsController(IServiceProvider serviceProvider)
{
    _productService = serviceProvider.GetRequiredService<IProductService>();
}
```

**Mistake 3: Heavy constructor work**

```csharp
// ❌ Don't do work in the constructor
public ProductsController(IProductService productService)
{
    _products = productService.GetAllAsync().Result; // Blocks thread, runs on EVERY request
}
```

**Mistake 4: Not disposing services properly**

The DI container manages disposal for services it creates. **Never manually dispose** a service resolved from DI:

```csharp
// ❌ Don't manually dispose
[HttpGet]
public IActionResult Get([FromServices] MyDbContext context)
{
    // ... logic ...
    context.Dispose(); // The DI container will handle this!
}
```

---

## 8. Action Results & Response Design

### 8.1 The IActionResult Pipeline

When your action returns, the returned `IActionResult` is **not** written to the response immediately. The pipeline:

1. Action returns `IActionResult` (e.g., `Ok(data)`)
2. Result filters run (`OnResultExecuting`)
3. `IActionResultExecutor<T>` is resolved from DI
4. `ExecuteAsync(ActionContext, IActionResult)` writes to `HttpResponse`
5. Result filters run (`OnResultExecuted`)

```
Action returns Ok(product)
    │
    ▼
┌──────────────────────────────────┐
│ OkObjectResult                   │
│   StatusCode: 200                │
│   Value: product (your object)   │
└────────────┬─────────────────────┘
             │
             ▼
┌──────────────────────────────────┐
│ ObjectResultExecutor             │
│   1. Set response status code    │
│   2. Content negotiation         │
│   3. Select output formatter     │
│   4. Serialize value to JSON     │
│   5. Write to response body      │
└──────────────────────────────────┘
```

### 8.2 Built-in Action Result Types

```csharp
// 200 OK with body
return Ok(data);           // OkObjectResult

// 200 OK empty
return Ok();               // OkResult

// 201 Created with Location header
return CreatedAtAction(nameof(GetById), new { id = 1 }, data);

// 204 No Content
return NoContent();        // NoContentResult

// 400 Bad Request
return BadRequest(errors); // BadRequestObjectResult

// 401 Unauthorized
return Unauthorized();

// 403 Forbidden
return Forbid();

// 404 Not Found
return NotFound();         // NotFoundResult
return NotFound(message);  // NotFoundObjectResult

// 409 Conflict
return Conflict(data);

// 422 Unprocessable Entity
return UnprocessableEntity(errors);

// Any status code
return StatusCode(429, "Too Many Requests");

// File response
return File(stream, "application/pdf", "report.pdf");

// Redirect
return RedirectToAction(nameof(GetById), new { id = 1 });
```

### 8.3 ProblemDetails — RFC 7807 Standard

ASP.NET Core natively supports RFC 7807 for machine-readable error responses.

```csharp
// Enable globally
builder.Services.AddProblemDetails();

// Or configure
builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        context.ProblemDetails.Extensions["traceId"] = 
            context.HttpContext.TraceIdentifier;
        context.ProblemDetails.Extensions["instance"] = 
            context.HttpContext.Request.Path;
    };
});
```

**Using ProblemDetails in controllers:**

```csharp
[HttpGet("{id}")]
public ActionResult<ProductDto> GetById(int id)
{
    var product = _service.Find(id);
    if (product is null)
    {
        return Problem(
            title: "Product Not Found",
            detail: $"No product with ID {id} exists.",
            statusCode: StatusCodes.Status404NotFound,
            type: "https://api.example.com/errors/product-not-found"
        );
    }
    
    return Ok(product);
}
```

Response body:
```json
{
    "type": "https://api.example.com/errors/product-not-found",
    "title": "Product Not Found",
    "status": 404,
    "detail": "No product with ID 42 exists.",
    "traceId": "00-abc123-def456-00"
}
```

### 8.4 Consistent API Response Pattern

In production, you want **every** response to follow a predictable structure:

```csharp
// Generic API response envelope
public record ApiResponse<T>
{
    public bool Success { get; init; }
    public T? Data { get; init; }
    public string? Message { get; init; }
    public List<ApiError>? Errors { get; init; }
    public Dictionary<string, object>? Meta { get; init; }

    public static ApiResponse<T> Ok(T data, string? message = null)
        => new() { Success = true, Data = data, Message = message };

    public static ApiResponse<T> Created(T data, string? message = null)
        => new() { Success = true, Data = data, Message = message ?? "Resource created" };

    public static ApiResponse<T> Fail(string message, List<ApiError>? errors = null)
        => new() { Success = false, Message = message, Errors = errors };
}

public record ApiError(string Field, string Message);

// Paged response
public record PagedResponse<T> : ApiResponse<List<T>>
{
    public PaginationMeta? Pagination { get; init; }
}

public record PaginationMeta(
    int CurrentPage, 
    int PageSize, 
    int TotalCount, 
    int TotalPages,
    bool HasNext,
    bool HasPrevious);
```

**Usage in controller:**

```csharp
[HttpGet]
public async Task<ActionResult<PagedResponse<ProductDto>>> GetAll(
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = 20)
{
    var (products, totalCount) = await _service.GetPagedAsync(page, pageSize);
    var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

    return Ok(new PagedResponse<ProductDto>
    {
        Success = true,
        Data = products,
        Pagination = new PaginationMeta(
            CurrentPage: page,
            PageSize: pageSize,
            TotalCount: totalCount,
            TotalPages: totalPages,
            HasNext: page < totalPages,
            HasPrevious: page > 1
        )
    });
}
```

### 8.5 Global Error Handling

**Approach 1: Exception Handler Middleware (Recommended)**

```csharp
// Program.cs
app.UseExceptionHandler(appBuilder =>
{
    appBuilder.Run(async context =>
    {
        var exceptionHandler = context.Features.Get<IExceptionHandlerFeature>();
        var exception = exceptionHandler?.Error;

        var problemDetails = exception switch
        {
            NotFoundException ex => new ProblemDetails
            {
                Status = 404,
                Title = "Resource Not Found",
                Detail = ex.Message,
                Type = "https://api.example.com/errors/not-found"
            },
            ValidationException ex => new ProblemDetails
            {
                Status = 422,
                Title = "Validation Failed",
                Detail = ex.Message,
                Type = "https://api.example.com/errors/validation"
            },
            UnauthorizedAccessException => new ProblemDetails
            {
                Status = 403,
                Title = "Forbidden",
                Detail = "You do not have permission to access this resource.",
                Type = "https://api.example.com/errors/forbidden"
            },
            _ => new ProblemDetails
            {
                Status = 500,
                Title = "Internal Server Error",
                Detail = context.RequestServices
                    .GetRequiredService<IWebHostEnvironment>().IsDevelopment()
                    ? exception?.Message
                    : "An unexpected error occurred.",
                Type = "https://api.example.com/errors/internal"
            }
        };

        problemDetails.Extensions["traceId"] = context.TraceIdentifier;

        context.Response.StatusCode = problemDetails.Status ?? 500;
        context.Response.ContentType = "application/problem+json";
        await context.Response.WriteAsJsonAsync(problemDetails);
    });
});
```

**Approach 2: IExceptionHandler (New in .NET 8)**

```csharp
public class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger)
    {
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        _logger.LogError(exception, "Unhandled exception occurred: {Message}", 
            exception.Message);

        var (statusCode, title) = exception switch
        {
            NotFoundException => (404, "Not Found"),
            ValidationException => (422, "Validation Failed"),
            _ => (500, "Server Error")
        };

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = exception.Message,
            Extensions = { ["traceId"] = httpContext.TraceIdentifier }
        }, cancellationToken);

        return true; // Exception was handled
    }
}

// Registration
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

// In pipeline
app.UseExceptionHandler();
```

---

## 9. Filters in Controllers

### 9.1 Filter Pipeline — Execution Order

Filters are the ASP.NET Core equivalent of AOP (Aspect-Oriented Programming). They wrap around your action methods.

```
┌─────────────────────────────────────────────────────────────┐
│ Authorization Filters                                        │
│ ┌─────────────────────────────────────────────────────────┐ │
│ │ Resource Filters (OnResourceExecuting)                   │ │
│ │ ┌─────────────────────────────────────────────────────┐ │ │
│ │ │ Model Binding                                       │ │ │
│ │ ├─────────────────────────────────────────────────────┤ │ │
│ │ │ Action Filters (OnActionExecuting)                  │ │ │
│ │ │ ┌─────────────────────────────────────────────────┐ │ │ │
│ │ │ │           ACTION METHOD                          │ │ │ │
│ │ │ └─────────────────────────────────────────────────┘ │ │ │
│ │ │ Action Filters (OnActionExecuted)                   │ │ │
│ │ ├─────────────────────────────────────────────────────┤ │ │
│ │ │ Exception Filters (only on exception)               │ │ │
│ │ └─────────────────────────────────────────────────────┘ │ │
│ │ Result Filters (OnResultExecuting)                      │ │
│ │ ┌─────────────────────────────────────────────────────┐ │ │
│ │ │         RESULT EXECUTION                            │ │ │
│ │ └─────────────────────────────────────────────────────┘ │ │
│ │ Result Filters (OnResultExecuted)                       │ │
│ └─────────────────────────────────────────────────────────┘ │
└─────────────────────────────────────────────────────────────┘
```

### 9.2 Authorization Filters

Run first. Short-circuit on failure.

```csharp
public class ApiKeyAuthorizationFilter : IAuthorizationFilter
{
    private const string ApiKeyHeader = "X-Api-Key";
    private readonly IConfiguration _config;

    public ApiKeyAuthorizationFilter(IConfiguration config)
    {
        _config = config;
    }

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (!context.HttpContext.Request.Headers
            .TryGetValue(ApiKeyHeader, out var extractedKey))
        {
            context.Result = new UnauthorizedObjectResult(
                new ProblemDetails
                {
                    Status = 401,
                    Title = "API Key Missing",
                    Detail = $"The {ApiKeyHeader} header is required."
                });
            return;
        }

        var validKey = _config.GetValue<string>("ApiKey");
        if (!string.Equals(extractedKey, validKey, StringComparison.Ordinal))
        {
            context.Result = new UnauthorizedObjectResult(
                new ProblemDetails
                {
                    Status = 401,
                    Title = "Invalid API Key",
                    Detail = "The provided API key is not valid."
                });
        }
    }
}

// Usage as attribute
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class ApiKeyRequiredAttribute : TypeFilterAttribute
{
    public ApiKeyRequiredAttribute() : base(typeof(ApiKeyAuthorizationFilter)) { }
}

// Apply to controller
[ApiKeyRequired]
[ApiController]
[Route("api/[controller]")]
public class AdminController : ControllerBase { }
```

### 9.3 Action Filters

Run before and after the action method. The most commonly used filter type.

```csharp
// Logging filter
public class ActionLoggingFilter : IAsyncActionFilter
{
    private readonly ILogger<ActionLoggingFilter> _logger;

    public ActionLoggingFilter(ILogger<ActionLoggingFilter> logger)
    {
        _logger = logger;
    }

    public async Task OnActionExecutionAsync(
        ActionExecutingContext context, 
        ActionExecutionDelegate next)
    {
        var controllerName = context.Controller.GetType().Name;
        var actionName = context.ActionDescriptor.DisplayName;
        var arguments = context.ActionArguments;

        _logger.LogInformation(
            "Executing {Controller}.{Action} with args: {@Args}",
            controllerName, actionName, arguments);

        var stopwatch = Stopwatch.StartNew();
        
        var result = await next(); // Execute the action
        
        stopwatch.Stop();

        if (result.Exception is not null)
        {
            _logger.LogError(result.Exception,
                "Action {Action} threw exception after {Duration}ms",
                actionName, stopwatch.ElapsedMilliseconds);
        }
        else
        {
            _logger.LogInformation(
                "Action {Action} completed in {Duration}ms with status {Status}",
                actionName, stopwatch.ElapsedMilliseconds,
                (result.Result as ObjectResult)?.StatusCode ?? 200);
        }
    }
}

// Register globally
builder.Services.AddControllers(options =>
{
    options.Filters.Add<ActionLoggingFilter>();
});
```

**Validation filter example:**

```csharp
// Idempotency filter — ensures duplicate requests are handled
public class IdempotencyFilter : IAsyncActionFilter
{
    private readonly IDistributedCache _cache;

    public IdempotencyFilter(IDistributedCache cache)
    {
        _cache = cache;
    }

    public async Task OnActionExecutionAsync(
        ActionExecutingContext context,
        ActionExecutionDelegate next)
    {
        if (context.HttpContext.Request.Method != HttpMethods.Post)
        {
            await next();
            return;
        }

        if (!context.HttpContext.Request.Headers
            .TryGetValue("Idempotency-Key", out var idempotencyKey))
        {
            await next();
            return;
        }

        var cacheKey = $"idempotency:{idempotencyKey}";
        var cached = await _cache.GetStringAsync(cacheKey);
        
        if (cached is not null)
        {
            var cachedResponse = JsonSerializer.Deserialize<CachedResponse>(cached);
            context.Result = new ObjectResult(cachedResponse!.Body)
            {
                StatusCode = cachedResponse.StatusCode
            };
            return; // Short-circuit — return cached response
        }

        var executedContext = await next();

        if (executedContext.Result is ObjectResult objectResult && 
            objectResult.StatusCode is >= 200 and < 300)
        {
            var response = new CachedResponse(
                objectResult.StatusCode ?? 200,
                objectResult.Value);
            
            await _cache.SetStringAsync(cacheKey,
                JsonSerializer.Serialize(response),
                new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(24)
                });
        }
    }

    private record CachedResponse(int StatusCode, object? Body);
}
```

### 9.4 Exception Filters

Catch unhandled exceptions from action methods.

```csharp
public class DomainExceptionFilter : IAsyncExceptionFilter
{
    private readonly ILogger<DomainExceptionFilter> _logger;

    public DomainExceptionFilter(ILogger<DomainExceptionFilter> logger)
    {
        _logger = logger;
    }

    public Task OnExceptionAsync(ExceptionContext context)
    {
        var (statusCode, title) = context.Exception switch
        {
            EntityNotFoundException => (404, "Not Found"),
            DuplicateEntityException => (409, "Conflict"),
            BusinessRuleViolationException => (422, "Business Rule Violation"),
            ConcurrencyConflictException => (409, "Concurrency Conflict"),
            _ => (0, "") // Unhandled — let it propagate
        };

        if (statusCode == 0)
            return Task.CompletedTask; // Not our concern

        _logger.LogWarning(context.Exception,
            "Domain exception handled: {ExceptionType}", 
            context.Exception.GetType().Name);

        context.Result = new ObjectResult(new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = context.Exception.Message,
            Extensions = { ["traceId"] = context.HttpContext.TraceIdentifier }
        })
        {
            StatusCode = statusCode
        };

        context.ExceptionHandled = true; // Mark as handled
        return Task.CompletedTask;
    }
}
```

### 9.5 Filter Registration — Three Levels

```csharp
// 1. Global — applies to ALL actions
builder.Services.AddControllers(options =>
{
    options.Filters.Add<ActionLoggingFilter>();          // Resolved from DI
    options.Filters.Add(new ResponseTimeFilter());       // Direct instance
    options.Filters.Add<DomainExceptionFilter>(order: 1); // With ordering
});

// 2. Controller-level — applies to all actions in controller
[ServiceFilter(typeof(RateLimitFilter))]
[ApiController]
[Route("api/[controller]")]
public class ProductsController : ControllerBase { }

// 3. Action-level — applies to one action
[HttpPost]
[ServiceFilter(typeof(IdempotencyFilter))]
public IActionResult Create(CreateProductDto dto) { }
```

**`TypeFilterAttribute` vs `ServiceFilterAttribute`:**

| Feature | `[TypeFilter]` | `[ServiceFilter]` |
|---------|---------------|-------------------|
| DI resolution | Uses `ActivatorUtilities` — creates new instance, resolves constructor params from DI | Resolves the **filter itself** from DI container |
| Registration needed | No | Yes — must register filter in `Services` |
| Lifetime control | Always transient | You control lifetime at registration |
| Extra arguments | Can pass `Arguments` | Cannot pass extra arguments |

### 9.6 When to Use Filters vs Middleware

| Concern | Filter | Middleware | Why |
|---------|--------|-----------|-----|
| Authentication/Authorization | ❌ | ✅ | Runs before routing — handles all endpoints |
| CORS | ❌ | ✅ | Must handle preflight requests before routing |
| Logging (all requests) | ❌ | ✅ | Catches static files, health checks, everything |
| Logging (controller actions only) | ✅ | ❌ | Has access to action context, arguments |
| Validation | ✅ | ❌ | Needs access to `ModelState`, action arguments |
| Exception handling (controllers) | ✅ | ❌ | Can return `IActionResult` |
| Exception handling (everything) | ❌ | ✅ | Catches middleware exceptions too |
| Response caching | ✅ or ❌ | ✅ | Depends on granularity needed |
| Rate limiting | Both | ✅ | Middleware for global, filter for per-action |
| Request transformation | ❌ | ✅ | Runs before model binding |
| Compression | ❌ | ✅ | Runs on all responses, not just controller |

**Mental model:** 
- **Middleware** = HTTP-level concern (operates on `HttpContext`) 
- **Filter** = MVC-level concern (operates on action context, model state, action results)

If you need access to `ActionExecutingContext`, `ActionArguments`, `ModelState`, or `IActionResult` — use a filter. If you need to intercept *all* requests including non-controller endpoints — use middleware.

---

*Continue to [Part 3](./Controller-Handbook-Part3.md) for Advanced Patterns, Performance, Common Mistakes, Production Example, and Interview Questions.*
