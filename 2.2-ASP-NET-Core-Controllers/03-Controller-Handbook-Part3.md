# ASP.NET Core Web API Controller Handbook — Part 3

> **Scope:** Advanced Patterns → Performance → Common Mistakes → Production Example → Interview Questions  
> **Level:** Intermediate to Senior  
> **Runtime:** .NET 8 / ASP.NET Core 8

---

## 10. Advanced Controller Patterns

### 10.1 API Versioning (Full Setup)

```bash
dotnet add package Asp.Versioning.Mvc
dotnet add package Asp.Versioning.Mvc.ApiExplorer
```

**Registration:**

```csharp
builder.Services.AddApiVersioning(options =>
{
    options.DefaultApiVersion = new ApiVersion(1, 0);
    options.AssumeDefaultVersionWhenUnspecified = true;
    options.ReportApiVersions = true; // Adds api-supported-versions header
    options.ApiVersionReader = ApiVersionReader.Combine(
        new UrlSegmentApiVersionReader(),
        new HeaderApiVersionReader("X-Api-Version"),
        new QueryStringApiVersionReader("api-version")
    );
})
.AddApiExplorer(options =>
{
    options.GroupNameFormat = "'v'VVV"; // v1, v2
    options.SubstituteApiVersionInUrl = true;
});
```

**Versioned controllers:**

```csharp
// V1 — original API
[ApiController]
[Route("api/v{version:apiVersion}/products")]
[ApiVersion("1.0")]
public class ProductsV1Controller : ControllerBase
{
    [HttpGet("{id}")]
    public ActionResult<ProductV1Dto> GetById(int id)
    {
        return Ok(new ProductV1Dto { Id = id, Name = "Widget" });
    }
}

// V2 — enhanced response shape
[ApiController]
[Route("api/v{version:apiVersion}/products")]
[ApiVersion("2.0")]
public class ProductsV2Controller : ControllerBase
{
    [HttpGet("{id}")]
    public ActionResult<ApiResponse<ProductV2Dto>> GetById(int id)
    {
        return Ok(ApiResponse<ProductV2Dto>.Ok(
            new ProductV2Dto { Id = id, Name = "Widget", Slug = "widget" }
        ));
    }
}

// Deprecating a version
[ApiVersion("1.0", Deprecated = true)]
```

**Mapping versions to a single controller (action-level versioning):**

```csharp
[ApiController]
[Route("api/v{version:apiVersion}/products")]
[ApiVersion("1.0")]
[ApiVersion("2.0")]
public class ProductsController : ControllerBase
{
    [HttpGet("{id}")]
    [MapToApiVersion("1.0")]
    public ActionResult<ProductV1Dto> GetByIdV1(int id) => Ok(/*...*/);

    [HttpGet("{id}")]
    [MapToApiVersion("2.0")]
    public ActionResult<ProductV2Dto> GetByIdV2(int id) => Ok(/*...*/);
}
```

### 10.2 Base Controller Abstraction

Reduce boilerplate across controllers by extracting shared logic:

```csharp
[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    // Standardized success responses
    protected ActionResult<ApiResponse<T>> OkResponse<T>(T data, string? message = null)
        => Ok(ApiResponse<T>.Ok(data, message));

    protected ActionResult<ApiResponse<T>> CreatedResponse<T>(
        string actionName, object routeValues, T data)
        => CreatedAtAction(actionName, routeValues, ApiResponse<T>.Created(data));

    protected ActionResult<ApiResponse<T>> NotFoundResponse<T>(string message)
        => NotFound(ApiResponse<T>.Fail(message));

    protected ActionResult<ApiResponse<T>> BadRequestResponse<T>(string message)
        => BadRequest(ApiResponse<T>.Fail(message));

    // Extract current user info
    protected string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new UnauthorizedAccessException("User ID not found in claims");

    protected string? CurrentUserEmail =>
        User.FindFirstValue(ClaimTypes.Email);

    // Pagination helper
    protected void AddPaginationHeaders(int totalCount, int page, int pageSize)
    {
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        Response.Headers.Append("X-Total-Count", totalCount.ToString());
        Response.Headers.Append("X-Total-Pages", totalPages.ToString());
        Response.Headers.Append("X-Current-Page", page.ToString());
        Response.Headers.Append("X-Page-Size", pageSize.ToString());
    }
}

// Usage
[Route("api/[controller]")]
public class ProductsController : ApiControllerBase
{
    private readonly IProductService _service;

    public ProductsController(IProductService service) => _service = service;

    [HttpGet("{id}")]
    public async Task<ActionResult<ApiResponse<ProductDto>>> GetById(int id)
    {
        var product = await _service.FindAsync(id);
        return product is null
            ? NotFoundResponse<ProductDto>($"Product {id} not found")
            : OkResponse(product);
    }
}
```

### 10.3 Generic Controllers

For CRUD-heavy APIs where entities share the same shape:

```csharp
// Generic CRUD controller
[ApiController]
[Route("api/[controller]")]
public abstract class CrudController<TEntity, TCreateDto, TUpdateDto, TResponseDto>
    : ApiControllerBase
    where TEntity : class, IEntity
{
    private readonly ICrudService<TEntity, TCreateDto, TUpdateDto, TResponseDto> _service;
    private readonly ILogger _logger;

    protected CrudController(
        ICrudService<TEntity, TCreateDto, TUpdateDto, TResponseDto> service,
        ILogger logger)
    {
        _service = service;
        _logger = logger;
    }

    [HttpGet]
    public virtual async Task<ActionResult<ApiResponse<List<TResponseDto>>>> GetAll(
        CancellationToken cancellationToken)
    {
        var items = await _service.GetAllAsync(cancellationToken);
        return OkResponse(items);
    }

    [HttpGet("{id:int}")]
    public virtual async Task<ActionResult<ApiResponse<TResponseDto>>> GetById(
        int id, CancellationToken cancellationToken)
    {
        var item = await _service.GetByIdAsync(id, cancellationToken);
        return item is null
            ? NotFoundResponse<TResponseDto>($"Resource {id} not found")
            : OkResponse(item);
    }

    [HttpPost]
    public virtual async Task<ActionResult<ApiResponse<TResponseDto>>> Create(
        TCreateDto dto, CancellationToken cancellationToken)
    {
        var created = await _service.CreateAsync(dto, cancellationToken);
        return CreatedResponse(nameof(GetById), new { id = created.Id }, created.Response);
    }

    [HttpPut("{id:int}")]
    public virtual async Task<ActionResult<ApiResponse<TResponseDto>>> Update(
        int id, TUpdateDto dto, CancellationToken cancellationToken)
    {
        var result = await _service.UpdateAsync(id, dto, cancellationToken);
        return result is null
            ? NotFoundResponse<TResponseDto>($"Resource {id} not found")
            : OkResponse(result);
    }

    [HttpDelete("{id:int}")]
    public virtual async Task<IActionResult> Delete(
        int id, CancellationToken cancellationToken)
    {
        var deleted = await _service.DeleteAsync(id, cancellationToken);
        return deleted ? NoContent() : NotFound();
    }
}

// Concrete implementation
public class CategoriesController : CrudController<Category, CreateCategoryDto, UpdateCategoryDto, CategoryDto>
{
    public CategoriesController(
        ICrudService<Category, CreateCategoryDto, UpdateCategoryDto, CategoryDto> service,
        ILogger<CategoriesController> logger) : base(service, logger) { }

    // Override specific actions as needed
    [HttpGet("top")]
    public async Task<ActionResult<ApiResponse<List<CategoryDto>>>> GetTopCategories(
        CancellationToken cancellationToken)
    {
        // Custom action on top of CRUD
    }
}
```

**Trade-off:** Generic controllers reduce boilerplate but can mask complexity. If an entity's CRUD behavior diverges significantly, forcing it into a generic shape creates technical debt. Use generics for truly uniform CRUD domains (categories, tags, lookups), not for complex business entities.

### 10.4 Async Best Practices in Controllers

```csharp
// ✅ Correct: async all the way down
[HttpGet("{id}")]
public async Task<ActionResult<ProductDto>> GetById(int id, CancellationToken ct)
{
    var product = await _service.GetByIdAsync(id, ct);
    return product is null ? NotFound() : Ok(product);
}

// ❌ Wrong: Blocking on async (deadlock risk)
[HttpGet("{id}")]
public ActionResult<ProductDto> GetByIdBad(int id)
{
    var product = _service.GetByIdAsync(id).Result; // BLOCKS THE THREAD POOL!
    return product is null ? NotFound() : Ok(product);
}

// ❌ Wrong: async void (fire and forget — exceptions lost)
[HttpPost]
public async void CreateBad(CreateProductDto dto)
{
    await _service.CreateAsync(dto); // Exception goes nowhere
}

// ✅ If you truly need fire-and-forget, use a background service
[HttpPost("notify")]
public IActionResult SendNotification(
    NotificationDto dto,
    [FromServices] IBackgroundTaskQueue taskQueue)
{
    taskQueue.Enqueue(async ct =>
    {
        await _notificationService.SendAsync(dto, ct);
    });
    
    return Accepted(); // 202 — queued for processing
}
```

### 10.5 Cancellation Tokens

**Every** async action should accept a `CancellationToken`:

```csharp
[HttpGet]
public async Task<ActionResult<List<ProductDto>>> GetAll(
    CancellationToken cancellationToken)  // Injected automatically by framework
{
    var products = await _service.GetAllAsync(cancellationToken);
    return Ok(products);
}
```

**What happens when the client disconnects:**

1. Kestrel detects the TCP connection dropped
2. Sets `HttpContext.RequestAborted` to cancelled
3. ASP.NET Core passes this token to your action via the `CancellationToken` parameter
4. Your code (if properly propagating the token) stops work
5. Database queries abort, HTTP calls cancel, saving thread pool resources

**The entire chain must propagate the token:**

```csharp
// Controller
public async Task<ActionResult<List<ProductDto>>> GetAll(CancellationToken ct)
    => Ok(await _service.GetAllAsync(ct));

// Service
public async Task<List<ProductDto>> GetAllAsync(CancellationToken ct)
    => await _repository.GetAllAsync(ct);

// Repository
public async Task<List<ProductDto>> GetAllAsync(CancellationToken ct)
    => await _context.Products
        .AsNoTracking()
        .Select(p => new ProductDto { /* mapping */ })
        .ToListAsync(ct);       // EF Core respects the token
```

### 10.6 Streaming Responses

For large datasets, stream results instead of loading everything into memory:

```csharp
[HttpGet("export")]
public async IAsyncEnumerable<ProductDto> ExportAll(
    [EnumeratorCancellation] CancellationToken cancellationToken)
{
    await foreach (var product in _service.StreamAllAsync(cancellationToken))
    {
        yield return product;
    }
}

// In the service/repository layer:
public async IAsyncEnumerable<ProductDto> StreamAllAsync(
    [EnumeratorCancellation] CancellationToken ct)
{
    await foreach (var product in _context.Products
        .AsNoTracking()
        .AsAsyncEnumerable()
        .WithCancellation(ct))
    {
        yield return MapToDto(product);
    }
}
```

**How this works:** The framework serializes each yielded item as a JSON array element into the response stream. The response is sent incrementally — the client doesn't wait for the entire dataset. Response header: `Transfer-Encoding: chunked`.

### 10.7 File Responses

```csharp
// Return a file from disk
[HttpGet("reports/{id}/download")]
public IActionResult DownloadReport(int id)
{
    var filePath = _reportService.GetReportPath(id);
    if (!System.IO.File.Exists(filePath))
        return NotFound();
    
    return PhysicalFile(filePath, "application/pdf", $"report-{id}.pdf");
}

// Return a file from byte array
[HttpGet("invoices/{id}")]
public async Task<IActionResult> GetInvoice(int id, CancellationToken ct)
{
    var pdfBytes = await _invoiceService.GeneratePdfAsync(id, ct);
    return File(pdfBytes, "application/pdf", $"invoice-{id}.pdf");
}

// Return a file from stream (memory-efficient)
[HttpGet("exports/{id}")]
public async Task<IActionResult> ExportData(int id, CancellationToken ct)
{
    var stream = await _exportService.CreateExportStreamAsync(id, ct);
    return File(stream, "text/csv", $"export-{id}.csv");
}

// File upload with validation
[HttpPost("upload")]
[RequestSizeLimit(10 * 1024 * 1024)] // 10 MB
public async Task<ActionResult<FileUploadResult>> Upload(
    IFormFile file, CancellationToken ct)
{
    if (file.Length == 0)
        return BadRequest("File is empty");

    var allowedExtensions = new[] { ".jpg", ".png", ".pdf" };
    var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
    
    if (!allowedExtensions.Contains(extension))
        return BadRequest($"File type {extension} is not allowed");

    var result = await _fileService.SaveAsync(file, ct);
    return CreatedAtAction(nameof(DownloadFile), 
        new { id = result.Id }, result);
}
```

---

## 11. Performance Considerations

### 11.1 Serialization Cost

JSON serialization is often the **largest CPU cost** in a typical API:

```csharp
// ❌ Serializing entire EF entity (includes navigation properties, lazy loading traps)
[HttpGet]
public async Task<ActionResult<List<Product>>> GetAll()
{
    return Ok(await _context.Products.ToListAsync());
    // Serializes ALL columns, ALL navigation properties
    // Possible circular reference explosion
}

// ✅ Project to DTO — only serialize what the client needs
[HttpGet]
public async Task<ActionResult<List<ProductListDto>>> GetAll(CancellationToken ct)
{
    var products = await _context.Products
        .AsNoTracking()                                // No change tracking overhead
        .Select(p => new ProductListDto               // Database-level projection
        {
            Id = p.Id,
            Name = p.Name,
            Price = p.Price,
            Category = p.Category.Name                // Only fetch category name
        })
        .ToListAsync(ct);

    return Ok(products);
}
```

**Source generators for System.Text.Json (.NET 8):**

```csharp
// Use source generators for AOT-compatible, faster serialization
[JsonSerializable(typeof(List<ProductDto>))]
[JsonSerializable(typeof(ApiResponse<ProductDto>))]
[JsonSerializable(typeof(ProblemDetails))]
public partial class AppJsonSerializerContext : JsonSerializerContext { }

// Register
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.TypeInfoResolverChain
            .Insert(0, AppJsonSerializerContext.Default);
    });
```

### 11.2 Avoiding Blocking Calls

```csharp
// ❌ Blocking the thread pool — this is catastrophic under load
[HttpGet]
public IActionResult GetDataBad()
{
    var data = _httpClient.GetAsync("https://api.example.com/data").Result;
    var content = data.Content.ReadAsStringAsync().Result;
    return Ok(content);
}

// ✅ Fully async
[HttpGet]
public async Task<IActionResult> GetData(CancellationToken ct)
{
    var response = await _httpClient.GetAsync("https://api.example.com/data", ct);
    var content = await response.Content.ReadAsStringAsync(ct);
    return Ok(content);
}
```

**Why blocking is catastrophic:** The ASP.NET Core thread pool has a limited number of threads. Each `.Result` or `.Wait()` call **parks** a thread doing nothing. Under load, all threads get parked → no threads available to process new requests → cascading timeout failures. This is the #1 cause of production outages in .NET API services.

### 11.3 Proper Async Usage

```csharp
// ❌ Unnecessary async (no I/O, no await)
[HttpGet("status")]
public async Task<IActionResult> GetStatus()
{
    return Ok(new { Status = "healthy" }); // No await — compiler warning
}

// ✅ Synchronous when there's no I/O
[HttpGet("status")]
public IActionResult GetStatus()
{
    return Ok(new { Status = "healthy" });
}

// ❌ Task.Run in a controller — wastes thread pool threads
[HttpGet]
public async Task<IActionResult> GetBad()
{
    var result = await Task.Run(() => ComputeExpensiveResult());
    // You freed one thread pool thread... by using another thread pool thread
    // Net gain: zero. Net cost: context switch overhead
    return Ok(result);
}

// ✅ If CPU-bound work is needed, keep it synchronous or use a background queue
[HttpGet]
public IActionResult GetComputed()
{
    var result = ComputeExpensiveResult(); // Just do it synchronously
    return Ok(result);
}
```

### 11.4 Avoiding Large Object Allocations

```csharp
// ❌ Loading entire file into memory
[HttpGet("reports/{id}")]
public async Task<IActionResult> GetReport(int id)
{
    var bytes = await System.IO.File.ReadAllBytesAsync(filePath);
    // Allocates entire file size on the managed heap
    // Files > 85KB go to the Large Object Heap (LOH) → GC pressure
    return File(bytes, "application/pdf");
}

// ✅ Stream instead
[HttpGet("reports/{id}")]
public IActionResult GetReport(int id)
{
    var stream = new FileStream(filePath, FileMode.Open, 
        FileAccess.Read, FileShare.Read, 
        bufferSize: 4096, useAsync: true);
    
    return File(stream, "application/pdf", "report.pdf");
    // Framework handles disposal of the stream
}
```

### 11.5 Overfetching Prevention

```csharp
// ❌ Overfetching: loading all columns from database, sending all to client
[HttpGet]
public async Task<ActionResult<List<Product>>> GetAll(CancellationToken ct)
{
    return Ok(await _context.Products
        .Include(p => p.Category)
        .Include(p => p.Reviews)        // 1000 reviews per product?
        .Include(p => p.Supplier)
        .ToListAsync(ct));
}

// ✅ Only fetch what's needed for this specific use case
[HttpGet]
public async Task<ActionResult<List<ProductSummaryDto>>> GetAll(
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = 20,
    CancellationToken ct = default)
{
    var products = await _context.Products
        .AsNoTracking()
        .OrderBy(p => p.Name)
        .Skip((page - 1) * pageSize)
        .Take(pageSize)
        .Select(p => new ProductSummaryDto
        {
            Id = p.Id,
            Name = p.Name,
            Price = p.Price,
            CategoryName = p.Category.Name,
            ReviewCount = p.Reviews.Count  // Computed in SQL, not loaded
        })
        .ToListAsync(ct);

    return Ok(products);
}
```

### 11.6 Response Compression

```csharp
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true; // Be aware of BREACH attack implications
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(
        new[] { "application/json" });
});

builder.Services.Configure<BrotliCompressionProviderOptions>(options =>
{
    options.Level = CompressionLevel.Fastest; // Balance speed vs size
});

// In pipeline — before response-generating middleware
app.UseResponseCompression();
```

### 11.7 Output Caching (.NET 8)

```csharp
builder.Services.AddOutputCache(options =>
{
    options.AddBasePolicy(builder => builder.Expire(TimeSpan.FromMinutes(5)));
    options.AddPolicy("ProductList", builder => 
        builder.Expire(TimeSpan.FromMinutes(10))
               .Tag("products"));
});

app.UseOutputCache();

// In controller
[HttpGet]
[OutputCache(PolicyName = "ProductList")]
public async Task<ActionResult<List<ProductDto>>> GetAll(CancellationToken ct)
{
    return Ok(await _service.GetAllAsync(ct));
}

// Invalidate cache
[HttpPost]
public async Task<IActionResult> Create(
    CreateProductDto dto,
    IOutputCacheStore cacheStore,
    CancellationToken ct)
{
    var product = await _service.CreateAsync(dto, ct);
    await cacheStore.EvictByTagAsync("products", ct);
    return CreatedAtAction(nameof(GetById), new { id = product.Id }, product);
}
```

---

## 12. Common Intermediate Mistakes

### 12.1 Returning Domain Models Directly

```csharp
// ❌ Exposing internal domain model to API consumers
[HttpGet("{id}")]
public async Task<ActionResult<Product>> GetById(int id)
{
    return Ok(await _context.Products.FindAsync(id));
}
```

**Why this is dangerous:**
- Internal fields exposed (e.g., `PasswordHash`, `InternalNotes`)
- Circular references cause serialization failures
- API contract is coupled to database schema — any migration breaks clients
- Over-posting risk: clients can send fields you didn't intend them to set

```csharp
// ✅ Always use DTOs
public record ProductDto(int Id, string Name, decimal Price, string Category);

[HttpGet("{id}")]
public async Task<ActionResult<ProductDto>> GetById(int id, CancellationToken ct)
{
    var product = await _service.GetByIdAsync(id, ct);
    return product is null ? NotFound() : Ok(product);
}
```

### 12.2 Not Validating Input

```csharp
// ❌ Trusting the client
[HttpPost]
public async Task<IActionResult> Create(CreateProductDto dto)
{
    var product = new Product
    {
        Name = dto.Name,           // Could be null, empty, 10MB string
        Price = dto.Price,          // Could be negative
        Quantity = dto.Quantity     // Could be int.MaxValue
    };
    _context.Products.Add(product);
    await _context.SaveChangesAsync();
    return Ok(product);
}
```

**Consequences:** SQL injection (if using raw SQL), data corruption, denial-of-service (huge payloads), business logic violations.

### 12.3 Mixing Business Logic in Controller

```csharp
// ❌ Controller should not contain business logic
[HttpPost("orders")]
public async Task<IActionResult> CreateOrder(CreateOrderDto dto)
{
    // 50 lines of business logic
    var customer = await _context.Customers.FindAsync(dto.CustomerId);
    if (customer is null) return NotFound();
    
    var discount = customer.Tier switch
    {
        "Gold" => 0.15m,
        "Silver" => 0.10m,
        _ => 0.0m
    };
    
    var items = await _context.Products
        .Where(p => dto.ProductIds.Contains(p.Id))
        .ToListAsync();
    
    var total = items.Sum(i => i.Price) * (1 - discount);
    
    if (total > customer.CreditLimit)
        return BadRequest("Exceeds credit limit");
    
    var order = new Order { /* ... */ };
    _context.Orders.Add(order);
    await _context.SaveChangesAsync();
    
    // Send email
    await _emailService.SendOrderConfirmation(customer.Email, order);
    
    return Ok(order);
}
```

```csharp
// ✅ Controller is thin — delegates to service
[HttpPost("orders")]
public async Task<ActionResult<OrderDto>> CreateOrder(
    CreateOrderDto dto, CancellationToken ct)
{
    var result = await _orderService.CreateOrderAsync(dto, ct);
    
    return result.Match(
        success: order => CreatedAtAction(nameof(GetById), 
            new { id = order.Id }, order),
        failure: error => error switch
        {
            NotFoundError => NotFound(error.Message),
            ValidationError => UnprocessableEntity(error.Message),
            _ => StatusCode(500)
        }
    );
}
```

### 12.4 Not Handling Cancellation

```csharp
// ❌ Ignoring cancellation — wastes resources after client disconnects
[HttpGet("reports")]
public async Task<IActionResult> GenerateReport()
{
    var data = await _reportService.GenerateAsync(); // Takes 30 seconds
    return Ok(data);
    // Client disconnected after 5 seconds
    // Server still runs for remaining 25 seconds, result thrown away
}

// ✅ Propagate cancellation
[HttpGet("reports")]
public async Task<IActionResult> GenerateReport(CancellationToken ct)
{
    var data = await _reportService.GenerateAsync(ct);
    return Ok(data);
}
```

### 12.5 Misusing DI Lifetimes

```csharp
// ❌ Registering DbContext as Singleton
builder.Services.AddSingleton<AppDbContext>(); // NEVER DO THIS

// Problems:
// - DbContext is NOT thread-safe
// - Connection stays open forever
// - Change tracker accumulates — memory leak
// - Concurrency exceptions on parallel requests

// ✅ DbContext is always Scoped (AddDbContext does this automatically)
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString));
```

### 12.6 Swallowing Exceptions

```csharp
// ❌ Swallowing exceptions — you'll never know what went wrong
[HttpPost]
public async Task<IActionResult> Create(CreateProductDto dto)
{
    try
    {
        await _service.CreateAsync(dto);
        return Ok();
    }
    catch (Exception)
    {
        return StatusCode(500, "Something went wrong"); // No logging, no context
    }
}

// ✅ Let exceptions propagate to global handler, or log properly
[HttpPost]
public async Task<IActionResult> Create(CreateProductDto dto, CancellationToken ct)
{
    var product = await _service.CreateAsync(dto, ct);
    return CreatedAtAction(nameof(GetById), new { id = product.Id }, product);
    // Exceptions flow to GlobalExceptionHandler — logged, traced, ProblemDetails returned
}
```

### 12.7 N+1 Query Problem in Controllers

```csharp
// ❌ Loading data in a loop
[HttpGet]
public async Task<IActionResult> GetAll()
{
    var products = await _context.Products.ToListAsync();
    var result = new List<ProductWithReviewsDto>();
    
    foreach (var product in products) // N products
    {
        var reviews = await _context.Reviews
            .Where(r => r.ProductId == product.Id)
            .ToListAsync(); // +1 query per product = N+1 problem!
        
        result.Add(new ProductWithReviewsDto(product, reviews));
    }
    
    return Ok(result);
}

// ✅ Eager loading or projection
[HttpGet]
public async Task<ActionResult<List<ProductWithReviewsDto>>> GetAll(CancellationToken ct)
{
    var products = await _context.Products
        .AsNoTracking()
        .Select(p => new ProductWithReviewsDto
        {
            Id = p.Id,
            Name = p.Name,
            Reviews = p.Reviews.Select(r => new ReviewDto
            {
                Id = r.Id,
                Rating = r.Rating,
                Comment = r.Comment
            }).ToList()
        })
        .ToListAsync(ct);  // Single query with JOIN

    return Ok(products);
}
```

---

## 13. Real-World Production Example

### 13.1 Project Structure

```
src/
├── Products.Api/
│   ├── Controllers/
│   │   └── ProductsController.cs
│   ├── DTOs/
│   │   ├── CreateProductDto.cs
│   │   ├── UpdateProductDto.cs
│   │   ├── ProductDto.cs
│   │   └── ProductListDto.cs
│   ├── Validators/
│   │   ├── CreateProductDtoValidator.cs
│   │   └── UpdateProductDtoValidator.cs
│   ├── Filters/
│   │   └── FluentValidationFilter.cs
│   ├── Middleware/
│   │   └── GlobalExceptionHandler.cs
│   ├── Common/
│   │   ├── ApiResponse.cs
│   │   └── ApiControllerBase.cs
│   └── Program.cs
├── Products.Core/
│   ├── Interfaces/
│   │   ├── IProductService.cs
│   │   └── IProductRepository.cs
│   ├── Services/
│   │   └── ProductService.cs
│   ├── Entities/
│   │   └── Product.cs
│   └── Exceptions/
│       ├── NotFoundException.cs
│       └── DuplicateEntityException.cs
└── Products.Infrastructure/
    ├── Data/
    │   └── AppDbContext.cs
    └── Repositories/
        └── ProductRepository.cs
```

### 13.2 Domain Entity

```csharp
// Products.Core/Entities/Product.cs
namespace Products.Core.Entities;

public class Product
{
    public int Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public string Sku { get; private set; } = string.Empty;
    public decimal Price { get; private set; }
    public int StockQuantity { get; private set; }
    public string Category { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;
    public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; private set; }

    // Factory method instead of public constructor
    public static Product Create(string name, string? description, 
        string sku, decimal price, int stockQuantity, string category)
    {
        if (price <= 0)
            throw new ArgumentException("Price must be positive", nameof(price));
        if (stockQuantity < 0)
            throw new ArgumentException("Stock cannot be negative", nameof(stockQuantity));

        return new Product
        {
            Name = name,
            Description = description,
            Sku = sku.ToUpperInvariant(),
            Price = price,
            StockQuantity = stockQuantity,
            Category = category
        };
    }

    public void Update(string name, string? description, decimal price, 
        int stockQuantity, string category)
    {
        Name = name;
        Description = description;
        Price = price > 0 ? price : throw new ArgumentException("Price must be positive");
        StockQuantity = stockQuantity >= 0 ? stockQuantity : throw new ArgumentException("Stock cannot be negative");
        Category = category;
        UpdatedAt = DateTime.UtcNow;
    }

    public void Deactivate()
    {
        IsActive = false;
        UpdatedAt = DateTime.UtcNow;
    }
}
```

### 13.3 DTOs

```csharp
// Products.Api/DTOs/CreateProductDto.cs
namespace Products.Api.DTOs;

public record CreateProductDto
{
    public required string Name { get; init; }
    public string? Description { get; init; }
    public required string Sku { get; init; }
    public decimal Price { get; init; }
    public int StockQuantity { get; init; }
    public required string Category { get; init; }
}

// Products.Api/DTOs/UpdateProductDto.cs
public record UpdateProductDto
{
    public required string Name { get; init; }
    public string? Description { get; init; }
    public decimal Price { get; init; }
    public int StockQuantity { get; init; }
    public required string Category { get; init; }
}

// Products.Api/DTOs/ProductDto.cs
public record ProductDto
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string Sku { get; init; } = string.Empty;
    public decimal Price { get; init; }
    public int StockQuantity { get; init; }
    public string Category { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
}

// Products.Api/DTOs/ProductListDto.cs
public record ProductListDto
{
    public int Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public decimal Price { get; init; }
    public string Category { get; init; } = string.Empty;
    public bool IsActive { get; init; }
}
```

### 13.4 Validators

```csharp
// Products.Api/Validators/CreateProductDtoValidator.cs
using FluentValidation;

namespace Products.Api.Validators;

public class CreateProductDtoValidator : AbstractValidator<CreateProductDto>
{
    public CreateProductDtoValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Product name is required")
            .Length(2, 200).WithMessage("Name must be between 2 and 200 characters");

        RuleFor(x => x.Sku)
            .NotEmpty().WithMessage("SKU is required")
            .Matches(@"^[A-Za-z]{2,5}-\d{3,8}$")
            .WithMessage("SKU format: XX-000 (e.g., EL-1234)");

        RuleFor(x => x.Price)
            .GreaterThan(0).WithMessage("Price must be greater than zero")
            .LessThanOrEqualTo(999999.99m).WithMessage("Price exceeds maximum");

        RuleFor(x => x.StockQuantity)
            .GreaterThanOrEqualTo(0).WithMessage("Stock cannot be negative");

        RuleFor(x => x.Category)
            .NotEmpty().WithMessage("Category is required")
            .MaximumLength(100);
    }
}

// Products.Api/Validators/UpdateProductDtoValidator.cs
public class UpdateProductDtoValidator : AbstractValidator<UpdateProductDto>
{
    public UpdateProductDtoValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().Length(2, 200);

        RuleFor(x => x.Price)
            .GreaterThan(0).LessThanOrEqualTo(999999.99m);

        RuleFor(x => x.StockQuantity)
            .GreaterThanOrEqualTo(0);

        RuleFor(x => x.Category)
            .NotEmpty().MaximumLength(100);
    }
}
```

### 13.5 Service Layer

```csharp
// Products.Core/Interfaces/IProductService.cs
namespace Products.Core.Interfaces;

public interface IProductService
{
    Task<List<ProductListDto>> GetAllAsync(int page, int pageSize, CancellationToken ct);
    Task<int> GetTotalCountAsync(CancellationToken ct);
    Task<ProductDto?> GetByIdAsync(int id, CancellationToken ct);
    Task<ProductDto> CreateAsync(CreateProductDto dto, CancellationToken ct);
    Task<ProductDto?> UpdateAsync(int id, UpdateProductDto dto, CancellationToken ct);
    Task<bool> DeleteAsync(int id, CancellationToken ct);
}

// Products.Core/Services/ProductService.cs
namespace Products.Core.Services;

public class ProductService : IProductService
{
    private readonly IProductRepository _repository;
    private readonly ILogger<ProductService> _logger;

    public ProductService(IProductRepository repository, ILogger<ProductService> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    public async Task<List<ProductListDto>> GetAllAsync(
        int page, int pageSize, CancellationToken ct)
    {
        var products = await _repository.GetPagedAsync(page, pageSize, ct);
        return products.Select(p => new ProductListDto
        {
            Id = p.Id,
            Name = p.Name,
            Price = p.Price,
            Category = p.Category,
            IsActive = p.IsActive
        }).ToList();
    }

    public async Task<int> GetTotalCountAsync(CancellationToken ct)
        => await _repository.GetCountAsync(ct);

    public async Task<ProductDto?> GetByIdAsync(int id, CancellationToken ct)
    {
        var product = await _repository.GetByIdAsync(id, ct);
        return product is null ? null : MapToDto(product);
    }

    public async Task<ProductDto> CreateAsync(CreateProductDto dto, CancellationToken ct)
    {
        // Check for duplicate SKU
        var existing = await _repository.GetBySkuAsync(dto.Sku, ct);
        if (existing is not null)
            throw new DuplicateEntityException($"Product with SKU '{dto.Sku}' already exists");

        var product = Product.Create(
            dto.Name, dto.Description, dto.Sku, 
            dto.Price, dto.StockQuantity, dto.Category);

        await _repository.AddAsync(product, ct);
        
        _logger.LogInformation("Created product {ProductId} with SKU {Sku}", 
            product.Id, product.Sku);

        return MapToDto(product);
    }

    public async Task<ProductDto?> UpdateAsync(
        int id, UpdateProductDto dto, CancellationToken ct)
    {
        var product = await _repository.GetByIdAsync(id, ct);
        if (product is null) return null;

        product.Update(dto.Name, dto.Description, dto.Price, 
            dto.StockQuantity, dto.Category);
        
        await _repository.UpdateAsync(product, ct);
        
        _logger.LogInformation("Updated product {ProductId}", product.Id);

        return MapToDto(product);
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken ct)
    {
        var product = await _repository.GetByIdAsync(id, ct);
        if (product is null) return false;

        product.Deactivate(); // Soft delete
        await _repository.UpdateAsync(product, ct);
        
        _logger.LogInformation("Deactivated product {ProductId}", product.Id);
        return true;
    }

    private static ProductDto MapToDto(Product product) => new()
    {
        Id = product.Id,
        Name = product.Name,
        Description = product.Description,
        Sku = product.Sku,
        Price = product.Price,
        StockQuantity = product.StockQuantity,
        Category = product.Category,
        IsActive = product.IsActive,
        CreatedAt = product.CreatedAt,
        UpdatedAt = product.UpdatedAt
    };
}
```

### 13.6 The Controller

```csharp
// Products.Api/Controllers/ProductsController.cs
namespace Products.Api.Controllers;

[Route("api/v1/[controller]")]
public class ProductsController : ApiControllerBase
{
    private readonly IProductService _service;
    private readonly ILogger<ProductsController> _logger;

    public ProductsController(IProductService service, ILogger<ProductsController> logger)
    {
        _service = service;
        _logger = logger;
    }

    /// <summary>
    /// Get paginated list of products
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResponse<ProductListDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResponse<ProductListDto>>> GetAll(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page < 1) page = 1;
        if (pageSize is < 1 or > 100) pageSize = 20;

        var products = await _service.GetAllAsync(page, pageSize, cancellationToken);
        var totalCount = await _service.GetTotalCountAsync(cancellationToken);
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

        return Ok(new PagedResponse<ProductListDto>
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

    /// <summary>
    /// Get a single product by ID
    /// </summary>
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<ProductDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<ProductDto>>> GetById(
        int id, CancellationToken cancellationToken)
    {
        var product = await _service.GetByIdAsync(id, cancellationToken);
        return product is null
            ? NotFoundResponse<ProductDto>($"Product with ID {id} not found")
            : OkResponse(product);
    }

    /// <summary>
    /// Create a new product
    /// </summary>
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<ProductDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ApiResponse<ProductDto>>> Create(
        CreateProductDto dto, CancellationToken cancellationToken)
    {
        var product = await _service.CreateAsync(dto, cancellationToken);
        return CreatedResponse(nameof(GetById), new { id = product.Id }, product);
    }

    /// <summary>
    /// Update an existing product
    /// </summary>
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(ApiResponse<ProductDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiResponse<ProductDto>>> Update(
        int id, UpdateProductDto dto, CancellationToken cancellationToken)
    {
        var product = await _service.UpdateAsync(id, dto, cancellationToken);
        return product is null
            ? NotFoundResponse<ProductDto>($"Product with ID {id} not found")
            : OkResponse(product);
    }

    /// <summary>
    /// Soft-delete a product
    /// </summary>
    [HttpDelete("{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(
        int id, CancellationToken cancellationToken)
    {
        var deleted = await _service.DeleteAsync(id, cancellationToken);
        return deleted ? NoContent() : NotFound();
    }
}
```

### 13.7 Program.cs (Full Setup)

```csharp
using FluentValidation;
using Products.Api.Filters;
using Products.Api.Middleware;
using Products.Core.Interfaces;
using Products.Core.Services;
using Products.Infrastructure.Data;
using Products.Infrastructure.Repositories;

var builder = WebApplication.CreateBuilder(args);

// ── Services ──
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<IProductRepository, ProductRepository>();
builder.Services.AddScoped<IProductService, ProductService>();

builder.Services.AddValidatorsFromAssemblyContaining<Program>();

builder.Services.AddControllers(options =>
{
    options.Filters.Add<FluentValidationFilter>();
    options.ReturnHttpNotAcceptable = true;
})
.AddJsonOptions(options =>
{
    options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
    if (builder.Environment.IsDevelopment())
        options.JsonSerializerOptions.WriteIndented = true;
});

builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// ── Middleware Pipeline (ORDER MATTERS) ──
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseExceptionHandler();      // 1. Catch all unhandled exceptions
app.UseHttpsRedirection();      // 2. Redirect HTTP → HTTPS
app.UseAuthorization();          // 3. Authorization (after authentication)
app.MapControllers();            // 4. Map controller endpoints

app.Run();
```

---

## 14. Frequently Asked Interview Questions (Controller-Focused)

### Q1: What is the difference between `ControllerBase` and `Controller`?

**What interviewers are testing:** Do you understand the MVC vs API separation?

**Answer:**
`Controller` inherits from `ControllerBase` and adds **view support** — `View()`, `PartialView()`, `ViewBag`, `ViewData`, `TempData`, and `Json()` helper. For Web APIs, you never need views, so inheriting from `ControllerBase` keeps your controllers lean — no view engine dependencies in DI, no accidental view rendering. Using `Controller` in an API project is a code smell.

**Common mistake candidates make:** Saying "Controller is for MVC apps" without explaining *what* extra functionality it adds and *why* it's overhead for APIs.

---

### Q2: What does the `[ApiController]` attribute do?

**What interviewers are testing:** Do you understand the implicit behaviors that simplify API development?

**Answer:**
`[ApiController]` enables five behaviors:
1. **Automatic 400 responses** — `ModelStateInvalidFilter` short-circuits before your action when validation fails
2. **Binding source inference** — complex types → `[FromBody]`, route params → `[FromRoute]`, etc.
3. **Attribute routing required** — forces explicit routes
4. **ProblemDetails responses** — RFC 7807 error format
5. **Multipart form-data inference** — `IFormFile` parameters inferred as `[FromForm]`

**Production insight:** You can customize the automatic 400 behavior via `ConfigureApiBehaviorOptions` to return your own error format, which is critical for APIs that need consistent error envelopes.

---

### Q3: How does the ASP.NET Core request pipeline work?

**What interviewers are testing:** Can you explain the architecture beyond controllers?

**Answer:**
Kestrel parses HTTP into `HttpContext`. The middleware pipeline processes the request through an ordered chain of delegates. `UseRouting()` matches the URL to an endpoint but doesn't execute it. `MapControllers()` registers controller actions as endpoints. When a match is found, the endpoint middleware resolves the controller from DI, runs authorization filters, performs model binding, validates model state, runs action filters, executes the action, runs result filters, and writes the response. The response then flows back through middleware in reverse order.

**Key insight:** Controllers are not special — they are regular classes discovered by convention. The framework does the heavy lifting of instantiation, binding, and validation.

---

### Q4: Explain the difference between `IActionResult` and `ActionResult<T>`.

**What interviewers are testing:** Do you understand type safety and Swagger integration?

**Answer:**
`IActionResult` is an interface — your action can return `Ok()`, `NotFound()`, `BadRequest()`, etc. But the return type tells API consumers nothing about the response shape. `ActionResult<T>` is a generic wrapper with implicit operators that allow returning both `T` directly and any `IActionResult`. The benefit is type information for Swagger/OpenAPI generators and compile-time type checking. Use `ActionResult<T>` when your success response has a concrete type. Use `IActionResult` when the response shape varies significantly or when you only return status codes.

```csharp
// ActionResult<T> — Swagger knows the success response is ProductDto
public ActionResult<ProductDto> GetById(int id)
{
    return product is null ? NotFound() : product; // Both work via implicit conversion
}
```

---

### Q5: How does model binding work? What are the binding sources?

**What interviewers are testing:** Deep understanding of the deserialization pipeline.

**Answer:**
Model binding converts HTTP request data into .NET objects. The six binding sources are:
- `[FromRoute]` — URL path segments
- `[FromQuery]` — query string parameters
- `[FromBody]` — request body (JSON, XML, form)
- `[FromHeader]` — HTTP headers
- `[FromForm]` — multipart form data
- `[FromServices]` — DI container

With `[ApiController]`, binding sources are **inferred**: complex types → `[FromBody]`, route template matches → `[FromRoute]`, everything else → `[FromQuery]`. The body uses `System.Text.Json` by default, reading the request stream once. Only one `[FromBody]` parameter is allowed per action because the body stream is consumed.

**Common mistake:** Not setting `Content-Type: application/json` header, causing `[FromBody]` to fail.

---

### Q6: What are DI service lifetimes? What is the captive dependency problem?

**What interviewers are testing:** Can you design services without memory leaks?

**Answer:**
- **Transient** — new instance per resolution (lightweight, stateless)
- **Scoped** — one instance per HTTP request (DbContext, UnitOfWork)
- **Singleton** — one instance for app lifetime (caches, configuration)

The **captive dependency** problem occurs when a longer-lived service holds a reference to a shorter-lived one — e.g., a Singleton depending on a Scoped service. The Scoped service instance gets "captured" by the Singleton and lives forever, even though its underlying resources (like a database connection) are disposed. This causes `ObjectDisposedException` at runtime.

**Rule:** A service can only depend on services with equal or longer lifetimes. Enable `ValidateScopes = true` in development to catch this at startup.

---

### Q7: When should you use Filters vs Middleware?

**What interviewers are testing:** Architecture clarity — knowing which abstraction layer to use.

**Answer:**
**Middleware** operates at the HTTP level on `HttpContext`. It runs for **all** requests (static files, health checks, non-controller endpoints). Use for cross-cutting concerns like authentication, CORS, logging, response compression, and exception handling.

**Filters** operate at the MVC level with access to `ActionExecutingContext`, action arguments, `ModelState`, and `IActionResult`. They only run for **controller actions**. Use for validation, action-level logging, authorization, and exception mapping.

Mental model: If you need access to action parameters or the MVC pipeline — use a filter. If you need to intercept all HTTP traffic — use middleware.

---

### Q8: How do you handle validation in a production API?

**What interviewers are testing:** Real-world approach, not textbook answer.

**Answer:**
Three layers:
1. **Input validation** — FluentValidation or Data Annotations on DTOs (format, length, range). Runs automatically before the action via `[ApiController]` or a custom filter.
2. **Business validation** — in the service layer (uniqueness checks, business rules). Uses custom domain exceptions.
3. **Global error handling** — `IExceptionHandler` (.NET 8) converts exceptions to consistent `ProblemDetails` responses.

Never validate in the controller body. Never trust that validation happened "somewhere else." Never return raw exception messages to clients in production.

---

### Q9: What is the purpose of `CancellationToken` in controller actions?

**What interviewers are testing:** Do you build resilient APIs?

**Answer:**
When a client disconnects, Kestrel signals `HttpContext.RequestAborted`. ASP.NET Core automatically passes this to your action's `CancellationToken` parameter. If you propagate it through your service → repository → database call chain, the entire operation aborts gracefully — freeing thread pool resources and database connections.

Without cancellation, a disconnected client still consumes server resources for the full duration of the request. Under load, this wastes thread pool threads and can cause cascading failures.

**Production insight:** Always accept `CancellationToken` in async actions. Always propagate it to EF Core queries, HTTP client calls, and any `async` method. Neglecting cancellation is a production anti-pattern.

---

### Q10: How should you structure controller responses for consistency?

**What interviewers are testing:** API design maturity.

**Answer:**
Use a **response envelope** with a consistent shape:

```csharp
{
    "success": true|false,
    "data": { ... },           // Success payload
    "message": "...",          // Human-readable status
    "errors": [                // Validation/business errors
        { "field": "name", "message": "required" }
    ],
    "meta": {                  // Pagination, timing, etc.
        "page": 1, "totalCount": 100
    }
}
```

For errors, use `ProblemDetails` (RFC 7807) — it's standardized, machine-readable, and supported natively by ASP.NET Core. Avoid returning raw strings, bare objects, or inconsistent error shapes. Create a base controller with helper methods for standardized responses.

---

### Q11: What mistakes do intermediate developers make with controllers?

**What interviewers are testing:** Self-awareness, code review ability.

**Answer:**
1. **Returning domain entities directly** — exposes internals, breaks on schema changes
2. **Fat controllers** — 200+ lines of business logic that should be in services
3. **Ignoring cancellation tokens** — wastes resources under load
4. **Synchronous database calls** — `.Result` or `.Wait()` causes thread pool starvation
5. **No validation** — trusting client input
6. **Wrong status codes** — returning 200 for everything
7. **Captive dependencies** — Singleton referencing Scoped
8. **N+1 queries** — loading related data in loops
9. **Swallowing exceptions** — `catch (Exception) { }` with no logging
10. **Not using DTOs** — coupling API contract to database schema

---

### Q12: How does endpoint routing differ from the legacy routing?

**What interviewers are testing:** Understanding of .NET evolution.

**Answer:**
Pre-.NET Core 3.0 used **route middleware** — routing and dispatch happened in one step inside MVC middleware. This meant other middleware (like authorization) couldn't know which endpoint would handle the request.

**.NET Core 3.0+ introduced endpoint routing** — a two-step process:
1. `UseRouting()` — **resolves** the endpoint (stores it in `HttpContext`)
2. `UseEndpoints()` / `MapControllers()` — **executes** the endpoint

This separation allows middleware between routing and execution to inspect the matched endpoint. For example, `UseAuthorization()` can check endpoint metadata for `[Authorize]` attributes *before* the action runs. It also enables non-controller endpoints (minimal APIs, gRPC, SignalR) to share the same routing infrastructure.

---

### Q13: Can you explain `CreatedAtAction` and why it matters?

**What interviewers are testing:** REST API design knowledge.

**Answer:**
`CreatedAtAction` returns **201 Created** with a `Location` header pointing to the newly created resource. This follows the HTTP specification — after a POST that creates a resource, the client should know where to find it.

```csharp
return CreatedAtAction(
    actionName: nameof(GetById),         // Which action retrieves this resource
    routeValues: new { id = product.Id }, // Route parameters
    value: product                        // Response body
);
// Response: 201 Created
// Location: /api/v1/products/42
```

Many developers return `Ok()` from POST actions — this is semantically wrong. `200 OK` means "the request succeeded" but doesn't indicate a resource was created. `201 Created` with a `Location` header is the correct REST practice and enables HATEOAS-aware clients to follow the link.

---

### Q14: How do you prevent over-posting / mass assignment?

**What interviewers are testing:** Security awareness.

**Answer:**
Over-posting occurs when a client sends extra fields that your model accepts unintentionally — e.g., setting `IsAdmin = true` on a user update endpoint.

**Prevention:**
1. **Use dedicated DTOs** — never bind directly to domain entities
2. **Only include settable properties in DTOs** — if `IsAdmin` isn't in `UpdateUserDto`, it can't be set
3. **Use `[BindNever]`** — explicitly exclude properties from binding
4. **Validate with AllowList** — only map properties you expect

```csharp
// ❌ Dangerous: binding directly to entity
public IActionResult Update(User user) { ... }

// ✅ Safe: dedicated DTO with only allowed fields
public record UpdateUserDto(string Name, string Email);
public IActionResult Update(int id, UpdateUserDto dto) { ... }
```

---

*This concludes the ASP.NET Core Web API Controller Handbook. For related material, see the [REST API & GraphQL](../2.1-REST-API-and-GraphQL/) handbook.*
