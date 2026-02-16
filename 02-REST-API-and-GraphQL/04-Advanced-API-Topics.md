================================================================================
SECTION 1 - REST APIs IN ASP.NET CORE
PART D: ADVANCED API TOPICS
================================================================================


API VERSIONING STRATEGIES (DEEP DIVE)
--------------------------------------------------------------------------------

Level: Advanced

Beyond the basic strategies covered in fundamentals, advanced versioning involves:

Deprecation Workflow:
1. Mark the old version as deprecated using [ApiVersion("1.0", Deprecated = true)].
2. The api-deprecated-versions response header informs clients.
3. Maintain deprecated versions for a migration period.
4. Remove after sufficient notice.

Sunset Headers:
Use the Sunset header (RFC 8594) to communicate when a version will be decommissioned.
  Response.Headers.Add("Sunset", "Sat, 01 Jan 2026 00:00:00 GMT");

Version Negotiation:
When a client does not specify a version, use AssumeDefaultVersionWhenUnspecified = true with DefaultApiVersion set. Report available versions via ReportApiVersions = true, which adds api-supported-versions and api-deprecated-versions headers.

Controller Organization:
Versioned controllers can be organized as:
  Controllers/V1/ProductsController.cs
  Controllers/V2/ProductsController.cs
With namespaces mapped to version folders.

Common Follow-Up Questions:
- How do you handle breaking changes? Create new version, maintain old.
- How do you communicate deprecation? Sunset header, documentation, api-deprecated-versions header.


GLOBAL EXCEPTION HANDLING
--------------------------------------------------------------------------------

Level: Intermediate to Advanced

Approach 1: Exception Handler Middleware (Recommended)
  app.UseExceptionHandler(appBuilder =>
  {
      appBuilder.Run(async context =>
      {
          context.Response.StatusCode = 500;
          context.Response.ContentType = "application/problem+json";
          var exceptionFeature = context.Features.Get<IExceptionHandlerFeature>();
          var problemDetails = new ProblemDetails
          {
              Status = 500,
              Title = "Internal Server Error",
              Detail = isDevelopment ? exceptionFeature?.Error?.Message : "An unexpected error occurred."
          };
          await context.Response.WriteAsJsonAsync(problemDetails);
      });
  });

Approach 2: IExceptionHandler (.NET 8+)
  public class GlobalExceptionHandler : IExceptionHandler
  {
      public async ValueTask<bool> TryHandleAsync(
          HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
      {
          // Map exception to ProblemDetails
          var problemDetails = exception switch
          {
              NotFoundException => new ProblemDetails { Status = 404, Title = "Not Found" },
              ValidationException => new ProblemDetails { Status = 400, Title = "Validation Error" },
              _ => new ProblemDetails { Status = 500, Title = "Server Error" }
          };
          httpContext.Response.StatusCode = problemDetails.Status ?? 500;
          await httpContext.Response.WriteAsJsonAsync(problemDetails, cancellationToken);
          return true;
      }
  }

  builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
  app.UseExceptionHandler();

Approach 3: Exception Filters (MVC Only)
  public class ApiExceptionFilter : IExceptionFilter
  {
      public void OnException(ExceptionContext context)
      {
          context.Result = new ObjectResult(new ProblemDetails { ... }) { StatusCode = 500 };
          context.ExceptionHandled = true;
      }
  }

Best Practice:
Use IExceptionHandler (.NET 8+) or UseExceptionHandler middleware for global handling. Use exception filters only for MVC-specific concerns. Map domain exceptions to appropriate HTTP status codes and ProblemDetails responses.

Common Mistakes:
- Catching and swallowing exceptions without logging.
- Exposing stack traces or internal details in production.
- Using try-catch in every controller action instead of global handling.


CUSTOM MIDDLEWARE FOR APIs
--------------------------------------------------------------------------------

Level: Intermediate

Writing Custom Middleware:
  public class RequestTimingMiddleware
  {
      private readonly RequestDelegate _next;
      private readonly ILogger _logger;

      public RequestTimingMiddleware(RequestDelegate next, ILogger<RequestTimingMiddleware> logger)
      {
          _next = next;
          _logger = logger;
      }

      public async Task InvokeAsync(HttpContext context)
      {
          var stopwatch = Stopwatch.StartNew();
          context.Response.OnStarting(() =>
          {
              context.Response.Headers["X-Response-Time"] = $"{stopwatch.ElapsedMilliseconds}ms";
              return Task.CompletedTask;
          });
          await _next(context);
          stopwatch.Stop();
          _logger.LogInformation("Request {Method} {Path} completed in {Elapsed}ms",
              context.Request.Method, context.Request.Path, stopwatch.ElapsedMilliseconds);
      }
  }

  app.UseMiddleware<RequestTimingMiddleware>();

Common API Middleware Use Cases:
- Request/response logging
- Correlation ID propagation
- API key validation
- Request throttling
- Response compression
- Feature flagging
- Tenant identification for multi-tenant APIs


API DOCUMENTATION (SWAGGER/OPENAPI INTERNALS)
--------------------------------------------------------------------------------

Level: Intermediate

OpenAPI Specification:
OpenAPI (formerly Swagger) is a standard for describing RESTful APIs. The specification is a JSON or YAML document that describes endpoints, parameters, request/response bodies, authentication, and more.

ASP.NET Core Integration:
In .NET 9+, OpenAPI support is built-in via Microsoft.AspNetCore.OpenApi.
In earlier versions, use Swashbuckle or NSwag.

Swashbuckle Components:
1. Swashbuckle.AspNetCore.SwaggerGen: Generates OpenAPI spec from your code at runtime.
2. Swashbuckle.AspNetCore.SwaggerUI: Serves the Swagger UI for interactive testing.
3. Swashbuckle.AspNetCore.Swagger: Exposes the generated spec as a JSON endpoint.

How Spec Generation Works Internally:
Swashbuckle uses reflection and the ApiExplorer metadata to discover endpoints. It reads:
- Route templates
- HTTP method attributes
- Parameter bindings (FromBody, FromQuery, etc.)
- [ProducesResponseType] attributes
- XML documentation comments
- Data annotations on models

Customization:
- Schema filters to modify generated schemas
- Operation filters to add custom headers, security info
- Document filters for global modifications
- XML comments integration for descriptions

Common Mistakes:
- Not adding XML documentation comments for API endpoints.
- Not specifying [ProducesResponseType] for all possible status codes.
- Leaving Swagger enabled in production (security risk).


RESPONSE CACHING AND OUTPUT CACHING
--------------------------------------------------------------------------------

Level: Advanced

Response Caching Middleware:
Adds Cache-Control headers and can cache responses in memory based on HTTP caching rules.
  app.UseResponseCaching();

  [ResponseCache(Duration = 60, VaryByQueryKeys = new[] { "category" })]
  [HttpGet]
  public IActionResult GetProducts(string category) { ... }

This sets Cache-Control: public, max-age=60. The middleware can serve cached responses for GET/HEAD requests with matching Vary headers.

Limitations: Does not work with Authorization header, does not cache POST responses, and the client can bypass with Cache-Control: no-cache.

Output Caching (.NET 7+):
Server-side caching that does not rely on HTTP cache semantics. The server decides what to cache and for how long.

  builder.Services.AddOutputCache(options =>
  {
      options.AddBasePolicy(builder => builder.Expire(TimeSpan.FromSeconds(30)));
      options.AddPolicy("CacheProducts", builder =>
          builder.Expire(TimeSpan.FromMinutes(5))
                 .SetVaryByQuery("category", "page"));
  });

  app.UseOutputCache();

  [OutputCache(PolicyName = "CacheProducts")]
  [HttpGet]
  public IActionResult GetProducts() { ... }

Key Differences:
- Response Caching: Client/proxy/server caching based on HTTP headers. Limited control.
- Output Caching: Server-only caching. Full control. Can cache even authenticated responses. Supports cache invalidation.

Cache Invalidation:
  [HttpPost]
  public async Task<IActionResult> CreateProduct(Product product)
  {
      await _cacheStore.EvictByTagAsync("products", default);
      return Created(...);
  }


API PERFORMANCE OPTIMIZATION
--------------------------------------------------------------------------------

Level: Advanced

Key Optimization Areas:

1. Async/Await Throughout:
   All I/O operations should be async to free up threads. Never use .Result or .Wait() in ASP.NET Core.

2. Response Compression:
   app.UseResponseCompression(); with Gzip or Brotli compression.
   Reduces payload size by 60-80% for JSON responses.

3. Pagination:
   Never return unbounded collections. Always paginate.
   Offset-based: GET /api/products?page=2&pageSize=20
   Cursor-based: GET /api/products?cursor=abc123&limit=20 (more efficient for large datasets)

4. Projection:
   Select only needed fields from the database. Use .Select() with EF Core instead of loading entire entities.

5. Minimal Serialization:
   Configure System.Text.Json to ignore null values:
   builder.Services.AddControllers().AddJsonOptions(o =>
       o.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull);

6. Connection Pooling:
   Reuse HttpClient instances via IHttpClientFactory. Reuse DbContext connection pooling with AddDbContextPool.

7. Avoid Blocking Calls:
   Never use Thread.Sleep, Task.Wait, or .Result in async contexts. These cause thread pool starvation.

8. Reduce Allocations:
   Use ArrayPool, Span<T>, Memory<T> for buffer-heavy operations.
   Use ValueTask<T> when the result is often synchronous (e.g., cache hits).

Common Mistakes:
- Loading entire database tables into memory.
- Not using pagination for list endpoints.
- Using Task.Run to wrap synchronous code (does not help scalability, wastes a thread).


PAGINATION, FILTERING, SORTING PATTERNS
--------------------------------------------------------------------------------

Level: Intermediate

Pagination:
  GET /api/products?page=1&pageSize=20

Response should include:
  {
    "data": [...],
    "page": 1,
    "pageSize": 20,
    "totalCount": 150,
    "totalPages": 8,
    "hasNextPage": true,
    "hasPreviousPage": false
  }

Cursor-Based Pagination:
More efficient for large datasets. Uses a cursor (encoded last-item key) instead of offset.
  GET /api/products?after=eyJpZCI6MTAwfQ&limit=20

Filtering:
  GET /api/products?category=electronics&minPrice=100&maxPrice=500

Sorting:
  GET /api/products?sortBy=price&sortOrder=desc

Implementation Pattern:
Create a query parameters class:
  public class ProductQueryParameters
  {
      public int Page { get; set; } = 1;
      public int PageSize { get; set; } = 20;
      public string? SortBy { get; set; }
      public string? SortOrder { get; set; }
      public string? Category { get; set; }
      public decimal? MinPrice { get; set; }
  }

Apply pagination in the repository layer:
  query.Skip((page - 1) * pageSize).Take(pageSize)

Dynamic Sorting with EF Core:
Use System.Linq.Dynamic.Core NuGet package or build expression trees for dynamic OrderBy.

Common Mistakes:
- Not validating PageSize (allowing clients to request 1 million records).
- Not setting maximum PageSize limits.
- Using offset-based pagination for very large tables (performance degrades).


CONCURRENCY HANDLING (ETAG, IF-MATCH)
--------------------------------------------------------------------------------

Level: Advanced

Optimistic Concurrency:
Instead of locking, the server checks if the resource was modified since the client last read it.

ETag Flow:
1. Client GETs resource. Response includes ETag header (hash or version of the resource).
   ETag: "abc123"
2. Client PUTs updated resource with If-Match header containing the ETag.
   If-Match: "abc123"
3. Server checks if the current ETag still matches.
4. If match: Update succeeds, returns new ETag.
5. If no match: Return 412 Precondition Failed (someone else modified it).

Implementation in ASP.NET Core:
  [HttpGet("{id}")]
  public IActionResult Get(int id)
  {
      var product = _service.GetById(id);
      var etag = GenerateETag(product);
      if (Request.Headers.IfNoneMatch == etag)
          return StatusCode(304); // Not Modified
      Response.Headers.ETag = etag;
      return Ok(product);
  }

  [HttpPut("{id}")]
  public IActionResult Update(int id, Product product)
  {
      var currentEtag = GenerateETag(_service.GetById(id));
      if (Request.Headers.IfMatch != currentEtag)
          return StatusCode(412); // Precondition Failed
      _service.Update(product);
      return Ok(product);
  }

With EF Core:
Use [ConcurrencyCheck] or [Timestamp] attribute on a property. EF Core includes this column in WHERE clauses for updates. If modified by another user, DbUpdateConcurrencyException is thrown.

Common Mistakes:
- Not implementing any concurrency strategy for resources with concurrent writes.
- Using timestamps for ETags without sufficient precision.


ASYNC STREAMING APIs (IAsyncEnumerable)
--------------------------------------------------------------------------------

Level: Advanced

IAsyncEnumerable enables streaming items one at a time without buffering the entire collection in memory.

  [HttpGet("stream")]
  public async IAsyncEnumerable<WeatherForecast> StreamForecasts(
      [EnumeratorCancellation] CancellationToken cancellationToken)
  {
      for (int i = 0; i < 1000; i++)
      {
          cancellationToken.ThrowIfCancellationRequested();
          yield return new WeatherForecast { Date = DateTime.Now.AddDays(i) };
          await Task.Delay(100, cancellationToken);
      }
  }

How It Works Internally:
- System.Text.Json writes the opening bracket of the JSON array.
- As each item is yielded, it is serialized and written to the response stream.
- The closing bracket is written when the enumeration completes.
- The client receives a chunked transfer-encoded response.

When to Use:
- Large datasets that would consume too much memory if buffered.
- Real-time data feeds.
- Database queries returning thousands of rows.

With EF Core:
  _context.Products.AsAsyncEnumerable() integrates with IAsyncEnumerable, streaming rows from the database cursor directly to the HTTP response.

Performance Implications:
- Drastically reduces memory usage for large responses.
- Time-to-first-byte is much lower.
- The database connection remains open for the duration of streaming with EF Core.

Common Mistakes:
- Using ToListAsync() followed by streaming (defeats the purpose, as it loads all into memory first).
- Not passing CancellationToken to honor client disconnection.
- Keeping database connections open too long during slow streaming.


LARGE PAYLOAD HANDLING AND REQUEST SIZE LIMITS
--------------------------------------------------------------------------------

Level: Advanced

Kestrel Default Limits:
  Max request body size: 30 MB (configurable).
  Max request header size: 32 KB.

Configuring Limits:
  Globally:
    builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 100_000_000);

  Per endpoint:
    [RequestSizeLimit(100_000_000)]  // 100 MB
    [DisableRequestSizeLimit]        // No limit

  For Minimal APIs:
    app.MapPost("/upload", handler).WithRequestTimeout(TimeSpan.FromMinutes(5));

Handling Large Uploads:
1. Stream the request body directly without buffering.
2. Use MultipartReader for multipart uploads.
3. Consider chunked uploads for very large files.
4. Implement upload progress tracking using chunked transfer encoding.

Handling Large Downloads:
1. Stream responses using FileStreamResult or IAsyncEnumerable.
2. Support Range requests for resumable downloads.
3. Use Response compression.

Common Mistakes:
- Not configuring appropriate size limits (either too large, enabling DoS, or too small, blocking legitimate uploads).
- Buffering entire large files in memory with IFormFile.
