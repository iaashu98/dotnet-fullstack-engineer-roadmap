# ASP.NET Core Web API Controller Handbook — Part 1

> **Scope:** Mental Model → Creating Controllers → Controller Anatomy → Routing → Model Binding  
> **Level:** Intermediate to Senior  
> **Runtime:** .NET 8 / ASP.NET Core 8

---

## 1. ASP.NET Core Web API Mental Model

Before you write a single controller, you need an accurate mental model of what happens when an HTTP request arrives. Forget MVC views, Razor pages, and Blazor — this is raw API territory.

### 1.1 The Full Request Lifecycle

```
Client (HTTP request)
    │
    ▼
┌─────────────────────────┐
│   Kestrel (HTTP Server)  │   ← Parses raw TCP/HTTP into HttpContext
└────────────┬────────────┘
             │
             ▼
┌─────────────────────────┐
│   Middleware Pipeline    │   ← Authentication, CORS, Logging, Exception Handling
│   (ordered delegates)    │
└────────────┬────────────┘
             │
             ▼
┌─────────────────────────┐
│   Routing Middleware     │   ← Matches URL + HTTP method to an endpoint
└────────────┬────────────┘
             │
             ▼
┌─────────────────────────┐
│   Endpoint Middleware    │   ← Runs filters, model binding, validation
│   (MVC Infrastructure)   │
└────────────┬────────────┘
             │
             ▼
┌─────────────────────────┐
│   Controller Action      │   ← Your code executes here
└────────────┬────────────┘
             │
             ▼
┌─────────────────────────┐
│   Result Execution       │   ← IActionResult serializes response
└────────────┬────────────┘
             │
             ▼
┌─────────────────────────┐
│   Middleware (reverse)   │   ← Response flows back through middleware
└────────────┬────────────┘
             │
             ▼
         HTTP Response
```

### 1.2 What Each Layer Actually Does

#### Kestrel

Kestrel is a **cross-platform, event-driven HTTP server** built on top of `libuv` (pre-.NET 5) or `System.IO.Pipelines` (modern). It is *not* IIS. It does the following:

- Listens on configured ports (TCP sockets)
- Parses raw bytes into an `HttpContext` object
- Creates `HttpRequest` and `HttpResponse` objects on that context
- Hands the `HttpContext` to the first middleware

**Key mental model:** Kestrel doesn't know anything about MVC, controllers, or routing. It only speaks HTTP. Everything after Kestrel is an ASP.NET Core application concern.

#### Middleware Pipeline

Middleware is a **chain of delegates** — each gets `HttpContext` and a `RequestDelegate next`. Each middleware can:

1. Short-circuit (stop the pipeline and write a response directly)
2. Pass through to the next middleware via `await next(context)`
3. Do work before AND after calling `next` (observe the response)

```csharp
app.Use(async (context, next) =>
{
    // Before: runs on request path ↓
    Console.WriteLine($"Request: {context.Request.Path}");
    
    await next(context);
    
    // After: runs on response path ↑
    Console.WriteLine($"Response: {context.Response.StatusCode}");
});
```

**Order matters.** Exception handling middleware must be first to catch everything. Authentication must run before authorization. CORS must run before routing sends the response.

#### Routing Middleware

Added by `app.UseRouting()` (implicit in .NET 6+). This middleware:

1. Examines the incoming URL and HTTP method
2. Walks the **endpoint routing table** — a compiled, tree-based data structure
3. Selects the best-matching endpoint (your controller action)
4. Stores the match in `HttpContext.SetEndpoint()`

It does **not** execute the endpoint. It only resolves which one matches.

#### Endpoint Middleware

Added by `app.MapControllers()`. When the routing middleware has selected an endpoint, this middleware:

1. Resolves the controller from the DI container
2. Runs **authorization filters**
3. Runs **model binding** (deserializes request data into action parameters)
4. Runs **validation** (checks `ModelState`)
5. Runs **action filters** (before/after logic)
6. Invokes the action method
7. Runs **result filters**
8. Executes the `IActionResult` to write the response

### 1.3 HttpContext — The Thread Through Everything

`HttpContext` is the **single object** that travels through the entire pipeline. It holds:

| Property | What It Contains |
|----------|-----------------|
| `Request` | URL, headers, body stream, query string, cookies |
| `Response` | Status code, headers, body stream |
| `User` | Claims principal (after authentication middleware) |
| `Items` | Request-scoped dictionary for passing data between middleware |
| `RequestServices` | Scoped DI container for the current request |
| `Connection` | Client IP, remote port, SSL info |
| `Features` | Low-level server features (Kestrel-specific) |

**Production insight:** Never store large objects in `HttpContext.Items`. They live for the entire request lifetime and won't be garbage-collected until the request ends.

### 1.4 Why This Matters for Controllers

Understanding this pipeline tells you:

- **Controllers are not special.** They are regular C# classes discovered by convention and instantiated by DI.
- **Model binding happens before your code runs.** By the time your action method executes, parameters are already bound.
- **Validation has already run.** `ModelState` is populated before you see it.
- **Filters wrap your action.** Authorization, logging, exception handling can all happen without touching controller code.
- **Response writing is deferred.** Returning `Ok(data)` doesn't immediately write bytes. The `IActionResult` is executed *after* your action returns.

---

## 2. Creating a Controller from Scratch (No IDE Help)

### 2.1 Required Packages

For a minimal Web API project, you need exactly **one SDK**:

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
</Project>
```

That's it. `Microsoft.NET.Sdk.Web` implicitly brings in:

- `Microsoft.AspNetCore.App` (the entire ASP.NET Core framework)
- Kestrel
- MVC / Controller infrastructure
- JSON serialization (`System.Text.Json`)
- DI container (`Microsoft.Extensions.DependencyInjection`)

**No NuGet packages needed** for basic controllers. You only add packages for *additional* features:
- `FluentValidation.AspNetCore` for advanced validation
- `Swashbuckle.AspNetCore` for Swagger/OpenAPI
- `Microsoft.AspNetCore.Mvc.Versioning` for API versioning

### 2.2 Program.cs — Manual Setup

```csharp
var builder = WebApplication.CreateBuilder(args);

// 1. Register controller services into DI
builder.Services.AddControllers();

var app = builder.Build();

// 2. Map controller endpoints into the routing table
app.MapControllers();

app.Run();
```

**What `AddControllers()` does internally:**

1. Scans assemblies for classes that inherit from `ControllerBase` or are decorated with `[Controller]`
2. Registers the **Application Part Manager** — discovers controllers, their actions, and routing metadata
3. Registers core MVC services: model binders, validators, formatters, filter providers
4. Registers `IActionResultExecutor<T>` implementations for `JsonResult`, `ObjectResult`, etc.
5. Configures `System.Text.Json` as the default JSON serializer
6. Registers `IActionInvokerFactory` — the thing that actually calls your action methods

**What `MapControllers()` does internally:**

1. Reads the discovered controller actions
2. Builds an **endpoint routing table** — a compiled tree mapping URL patterns to action methods
3. Each entry contains: route template, HTTP method constraint, filters, metadata

**Variants of AddControllers:**

| Method | What It Adds |
|--------|-------------|
| `AddControllers()` | API controllers only — no views, no Razor |
| `AddControllersWithViews()` | Controllers + Razor view engine |
| `AddMvc()` | Full MVC — controllers + views + tag helpers + Razor pages |

For Web APIs, always use `AddControllers()`. Never `AddMvc()`.

### 2.3 Enabling Controllers Manually — What If You Skip These?

If you omit `AddControllers()`:
- The DI container won't have MVC services
- `MapControllers()` will throw at startup: *"Unable to find the required services..."*

If you omit `MapControllers()`:
- Services are registered but no endpoints are in the routing table
- Every request returns 404 — the routing middleware finds no match

### 2.4 Minimal Configuration — Beyond the Basics

```csharp
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers(options =>
{
    // Return 406 Not Acceptable when client requests unsupported format
    options.ReturnHttpNotAcceptable = true;
    
    // Add XML formatter (JSON is default)
    options.OutputFormatters.Add(new XmlDataContractSerializerOutputFormatter());
    
    // Suppress the implicit required attribute on non-nullable reference types
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
})
.AddJsonOptions(options =>
{
    // Use camelCase (default) or keep PascalCase
    options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    
    // Pretty-print in development
    options.JsonSerializerOptions.WriteIndented = 
        builder.Environment.IsDevelopment();
    
    // Handle enums as strings
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

var app = builder.Build();

// Exception handling should come first
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/error");
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();
app.Run();
```

### 2.5 How Attribute Routing Works Internally

When the application starts, ASP.NET Core:

1. **Discovery phase:** The `ApplicationPartManager` scans for types that:
   - Inherit from `ControllerBase` or `Controller`
   - Or have `[Controller]` suffix in their name
   - Or have `[ApiController]` attribute
   
2. **Route building phase:** For each action method in each controller:
   - Reads `[Route]`, `[HttpGet]`, `[HttpPost]`, etc. attributes
   - Combines the controller-level route template with the action-level template
   - Resolves `[controller]` and `[action]` tokens
   - Creates an `Endpoint` object with the full URL pattern
   
3. **Compilation phase:** All endpoints are compiled into a **route table** — an optimized tree structure (a Radix/Trie-like structure) for fast matching

```csharp
[Route("api/[controller]")]       // Controller-level: "api/products"
[ApiController]
public class ProductsController : ControllerBase
{
    [HttpGet]                      // GET api/products
    public IActionResult GetAll() => Ok();
    
    [HttpGet("{id:int}")]          // GET api/products/5
    public IActionResult GetById(int id) => Ok();
    
    [HttpPost]                     // POST api/products
    public IActionResult Create([FromBody] CreateProductDto dto) => Ok();
}
```

The `[controller]` token is replaced with the controller name **minus the "Controller" suffix**. So `ProductsController` → `products`. This is a convention, not magic.

---

## 3. Controller Anatomy

### 3.1 ControllerBase vs Controller

```
         Microsoft.AspNetCore.Mvc.ControllerBase
                        │
                        │ inherits
                        ▼
         Microsoft.AspNetCore.Mvc.Controller
```

| Feature | `ControllerBase` | `Controller` |
|---------|------------------|-------------|
| Action results (`Ok()`, `BadRequest()`, etc.) | ✅ | ✅ |
| `ModelState` | ✅ | ✅ |
| `HttpContext` property | ✅ | ✅ |
| `Request` / `Response` properties | ✅ | ✅ |
| `User` property | ✅ | ✅ |
| `Url` helper | ✅ | ✅ |
| View support (`View()`, `PartialView()`) | ❌ | ✅ |
| `TempData` | ❌ | ✅ |
| `ViewBag` / `ViewData` | ❌ | ✅ |
| JSON helper (`Json()`) | ❌ | ✅ |

**Rule:** For Web APIs, **always** use `ControllerBase`. The `Controller` class adds view-related overhead you don't need. Using `Controller` for APIs is a code smell that suggests the developer doesn't understand the distinction.

### 3.2 The [ApiController] Attribute

This is not decorative. It enables **five concrete behaviors**:

#### 1. Automatic HTTP 400 Responses
When `ModelState` is invalid, the framework returns `400 Bad Request` with a `ValidationProblemDetails` body **before your action method even executes**.

Without `[ApiController]`:
```csharp
[HttpPost]
public IActionResult Create(CreateProductDto dto)
{
    if (!ModelState.IsValid)                    // You must check manually
        return BadRequest(ModelState);          // You must return manually
    
    // business logic
}
```

With `[ApiController]`:
```csharp
[HttpPost]
public IActionResult Create(CreateProductDto dto)
{
    // ModelState is guaranteed valid here
    // Invalid requests never reach this point
}
```

**How it works:** The `[ApiController]` attribute registers a `ModelStateInvalidFilter` that runs before your action. It checks `ModelState.IsValid` and short-circuits with a `400` response. This is an **action filter**, not middleware.

#### 2. Binding Source Parameter Inference

Without `[ApiController]`, you must explicitly annotate every parameter:

```csharp
public IActionResult Get([FromQuery] string name, [FromRoute] int id) { }
```

With `[ApiController]`, the framework **infers** binding sources:

| Parameter Pattern | Inferred Binding |
|-------------------|-----------------|
| Matches a route parameter `{id}` | `[FromRoute]` |
| Complex type (class/record) | `[FromBody]` |
| `IFormFile` / `IFormFileCollection` | `[FromForm]` |
| Everything else | `[FromQuery]` |
| Controller has `[Consumes("multipart/form-data")]` | `[FromForm]` for complex types |

#### 3. Attribute Routing Required
Controllers with `[ApiController]` **must** use attribute routing. Conventional routing (`app.MapControllerRoute(...)`) is not supported. This is by design — REST APIs should have explicit, predictable routes.

#### 4. Problem Details for Error Responses
Client errors (4xx) automatically return `ProblemDetails` or `ValidationProblemDetails` objects conforming to RFC 7807.

#### 5. Multipart/Form-Data Inference
When `[ApiController]` detects `IFormFile` parameters, it infers `[FromForm]` instead of `[FromBody]`.

### 3.3 Action Methods — What Makes a Method an "Action"?

A method on a controller class becomes an action if:

1. It is `public`
2. It is **not** `static`
3. It is **not** decorated with `[NonAction]`
4. It does not come from `object` (like `ToString()`, `Equals()`)

```csharp
[ApiController]
[Route("api/[controller]")]
public class OrdersController : ControllerBase
{
    [HttpGet]
    public IActionResult GetAll() => Ok();           // ✅ Action
    
    [HttpGet("{id}")]
    public IActionResult GetById(int id) => Ok();    // ✅ Action
    
    [NonAction]
    public void HelperMethod() { }                    // ❌ Not an action
    
    private void InternalWork() { }                   // ❌ Not an action (private)
    
    public static void StaticMethod() { }             // ❌ Not an action (static)
}
```

### 3.4 IActionResult vs ActionResult\<T\>

This is one of the most misunderstood areas.

#### IActionResult

An **interface** representing a response. Your action returns an *object* that *knows how to write itself* to the HTTP response.

```csharp
[HttpGet("{id}")]
public IActionResult GetById(int id)
{
    var product = _service.Find(id);
    if (product is null)
        return NotFound();          // Returns StatusCodeResult (404)
    
    return Ok(product);             // Returns OkObjectResult (200 + JSON body)
}
```

**Problem:** The return type tells consumers (Swagger, tests) nothing about the *actual* shape of the response body.

#### ActionResult\<T\>

A **generic wrapper** that gives you both flexibility and type information:

```csharp
[HttpGet("{id}")]
public ActionResult<ProductDto> GetById(int id)
{
    var product = _service.Find(id);
    if (product is null)
        return NotFound();          // Still works — implicit conversion
    
    return product;                 // Implicit conversion from T to ActionResult<T>
}
```

**Why this matters:**
- Swagger/OpenAPI generators can read `ActionResult<ProductDto>` and generate accurate schemas automatically
- Unit tests can assert on the typed response
- It's still flexible — you can return any `IActionResult` (like `NotFound()`)

**How the implicit conversion works:**

`ActionResult<T>` has two implicit operators:

```csharp
// Allows: return product;
public static implicit operator ActionResult<TValue>(TValue value);

// Allows: return NotFound();
public static implicit operator ActionResult<TValue>(ActionResult result);
```

#### The [ProducesResponseType] Attribute

When you need to document **all possible response types** for Swagger:

```csharp
[HttpGet("{id}")]
[ProducesResponseType(typeof(ProductDto), StatusCodes.Status200OK)]
[ProducesResponseType(StatusCodes.Status404NotFound)]
[ProducesResponseType(StatusCodes.Status500InternalServerError)]
public ActionResult<ProductDto> GetById(int id)
{
    // ...
}
```

### 3.5 HTTP Status Codes — The Correct Ones

| Scenario | Status Code | Helper Method |
|----------|-------------|---------------|
| Successful GET | `200 OK` | `Ok(data)` |
| Successful POST (created) | `201 Created` | `CreatedAtAction(...)` |
| Successful PUT/PATCH | `200 OK` or `204 No Content` | `Ok(data)` or `NoContent()` |
| Successful DELETE | `204 No Content` | `NoContent()` |
| Accepted for processing (async) | `202 Accepted` | `Accepted()` |
| Invalid request body | `400 Bad Request` | `BadRequest(errors)` |
| Not authenticated | `401 Unauthorized` | `Unauthorized()` |
| Authenticated but not allowed | `403 Forbidden` | `Forbid()` |
| Resource not found | `404 Not Found` | `NotFound()` |
| Conflict (e.g., duplicate) | `409 Conflict` | `Conflict()` |
| Validation failed (semantic) | `422 Unprocessable Entity` | `UnprocessableEntity()` |
| Server error | `500 Internal Server Error` | `StatusCode(500)` |

**Common mistake:** Returning `200 OK` with a `null` body when a resource doesn't exist. This is semantically wrong. A missing resource is `404`, not `200` with empty data.

**Common mistake:** Returning `200 OK` for POST create operations. The correct response is `201 Created` with a `Location` header pointing to the new resource:

```csharp
[HttpPost]
public ActionResult<ProductDto> Create(CreateProductDto dto)
{
    var product = _service.Create(dto);
    
    return CreatedAtAction(
        actionName: nameof(GetById),     // Action that can retrieve this resource
        routeValues: new { id = product.Id },
        value: product                    // Response body
    );
    // Response headers include: Location: /api/products/42
}
```

---

## 4. Routing Deep Dive

### 4.1 Two Routing Systems

ASP.NET Core has two routing systems. Understanding the difference is critical.

#### Conventional Routing (MVC Pattern)

Defined globally in `Program.cs`:

```csharp
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");
```

- Route **patterns** are centralized
- Controller and action are determined by URL segments
- Designed for **MVC web apps** with views
- **Cannot be used with `[ApiController]`**

#### Attribute Routing (API Pattern)

Defined on controllers and actions:

```csharp
[Route("api/[controller]")]
public class ProductsController : ControllerBase
{
    [HttpGet("{id}")]
    public IActionResult GetById(int id) => Ok();
}
```

- Routes are **co-located with code** — you see the route right where the action is
- Explicit, predictable, RESTful
- **Required for `[ApiController]`**
- Industry standard for APIs

**Rule:** For Web APIs, always use attribute routing. Conventional routing is for MVC apps with views.

### 4.2 Route Templates — The Syntax

Route templates are strings with segments, tokens, and constraints.

```
api/v{version}/products/{id:int}/{slug:alpha:minlength(3)?}
│   │           │        │       │
│   │           │        │       └── Optional param with constraints
│   │           │        └── Required param with type constraint
│   │           └── Literal segment
│   └── Token parameter
└── Literal segment
```

**Literal segments:** `api`, `products` — matched exactly.

**Token parameters:** `{id}`, `{version}` — capture URL segments into parameters.

**Optional parameters:** `{id?}` — the segment can be omitted.

**Default values:** `{page=1}` — if omitted, defaults to `1`.

**Catch-all parameters:** `{**path}` — captures everything remaining in the URL.

```csharp
[HttpGet("files/{**path}")]
public IActionResult GetFile(string path)
{
    // GET /files/images/2024/photo.jpg
    // path = "images/2024/photo.jpg"
}
```

### 4.3 Route Constraints

Constraints restrict what values a route parameter will match. If the constraint fails, the route **doesn't match** — it's not a validation error, it's a routing miss (returns 404 or falls through to the next route).

| Constraint | Example | Matches |
|------------|---------|---------|
| `int` | `{id:int}` | `123`, `-1` |
| `long` | `{id:long}` | `9223372036854775807` |
| `guid` | `{id:guid}` | `CD2C1638-1638-72D5-1638-DEADBEEF1638` |
| `bool` | `{active:bool}` | `true`, `false` |
| `decimal` | `{price:decimal}` | `49.99` |
| `double` | `{lat:double}` | `47.678` |
| `float` | `{x:float}` | `1.234` |
| `alpha` | `{name:alpha}` | `Rick` (letters only) |
| `minlength(n)` | `{name:minlength(3)}` | `Bob` |
| `maxlength(n)` | `{name:maxlength(50)}` | Limited |
| `length(n)` | `{code:length(6)}` | `ABCDEF` |
| `length(n,m)` | `{code:length(2,6)}` | `AB` to `ABCDEF` |
| `min(n)` | `{age:min(18)}` | `18`, `19`, `100` |
| `max(n)` | `{age:max(120)}` | `1`, `18`, `120` |
| `range(n,m)` | `{age:range(1,120)}` | `1` to `120` |
| `regex(expr)` | `{ssn:regex(^\\d{{3}}-\\d{{2}}-\\d{{4}}$)}` | `123-45-6789` |
| `required` | `{name:required}` | Non-empty |

**Combining constraints:**

```csharp
[HttpGet("{id:int:min(1)}")]
public IActionResult GetById(int id)
{
    // Only matches positive integers
    // GET /api/products/0 → 404 (constraint fails)
    // GET /api/products/5 → matches
}
```

**Important distinction:** Route constraints are **routing-level checks**, not validation. A constraint failure means the route doesn't match at all — the framework tries other routes. A validation failure means the route matched, but the data was bad — you return 400.

### 4.4 Route Parameters and Token Replacement

ASP.NET Core supports **token replacement** in route templates:

| Token | Replaced With |
|-------|--------------|
| `[controller]` | Controller name without "Controller" suffix |
| `[action]` | Action method name |
| `[area]` | Area name (if applicable) |

```csharp
[Route("api/[controller]")]
public class ProductsController : ControllerBase  // → "api/products"
{
    [HttpGet("[action]")]
    public IActionResult Featured() => Ok();      // → "api/products/featured"
}
```

**Warning:** Using `[action]` in API routes is an anti-pattern. It couples your URL to method names. If you rename `Featured()` to `GetFeatured()`, your API contract breaks. Prefer explicit route strings for APIs.

### 4.5 Route Combining Rules

Controller-level and action-level routes **combine**:

```csharp
[Route("api/products")]                           // Controller prefix
public class ProductsController : ControllerBase
{
    [HttpGet("active")]                           // → GET api/products/active
    public IActionResult GetActive() => Ok();
    
    [HttpGet("/health")]                          // → GET /health (absolute path!)
    public IActionResult Health() => Ok();
}
```

**Key rule:** If an action route starts with `/`, it becomes an **absolute path** and does **not** combine with the controller prefix. This is intentional — use it for health checks or routes that shouldn't be under the controller's prefix.

### 4.6 API Versioning Basics

There are three common versioning strategies:

#### URL Segment Versioning (Most Common)

```csharp
[Route("api/v{version:apiVersion}/[controller]")]
[ApiVersion("1.0")]
[ApiController]
public class ProductsV1Controller : ControllerBase
{
    [HttpGet]
    public IActionResult GetAll() => Ok(new { version = "1.0" });
}

[Route("api/v{version:apiVersion}/[controller]")]
[ApiVersion("2.0")]
[ApiController]
public class ProductsV2Controller : ControllerBase
{
    [HttpGet]
    public IActionResult GetAll() => Ok(new { version = "2.0" });
}
```

#### Header Versioning

```csharp
// Client sends: X-Api-Version: 2.0
builder.Services.AddApiVersioning(options =>
{
    options.ApiVersionReader = new HeaderApiVersionReader("X-Api-Version");
    options.DefaultApiVersion = new ApiVersion(1, 0);
    options.AssumeDefaultVersionWhenUnspecified = true;
});
```

#### Query String Versioning

```csharp
// Client sends: GET /api/products?api-version=2.0
builder.Services.AddApiVersioning(options =>
{
    options.ApiVersionReader = new QueryStringApiVersionReader("api-version");
});
```

**Production recommendation:** URL segment versioning. It's the most explicit, cacheable, and visible in logs. Header and query string versioning add invisible complexity.

### 4.7 How Endpoint Routing Maps Controllers Internally

When `MapControllers()` runs at startup:

1. **Discovery:** `ControllerActionDescriptorProvider` enumerates all controllers and actions
2. **For each action:** Creates a `ControllerActionDescriptor` containing:
   - Route template (resolved, with tokens replaced)
   - HTTP method constraints
   - Filter metadata
   - Parameter binding info
3. **Building endpoints:** Each descriptor is converted to an `Endpoint` → `RouteEndpoint`
4. **Route table:** All endpoints are compiled into a **Directed Acyclic Graph (DAG)** — specifically a `DfaMatcherBuilder` output
5. **Runtime matching:** The DFA matcher walks the URL segments through the graph in O(n) time (where n is URL segment count), not O(m) where m is total endpoint count

**Performance implication:** The DFA-based matcher means having 1,000 endpoints is not meaningfully slower than having 10. The matching is proportional to URL depth, not endpoint count.

---

## 5. Model Binding Internals

### 5.1 What Model Binding Actually Does

Model binding is the process of converting raw HTTP request data into .NET objects — your action method parameters. It runs **automatically before your action executes**.

```
HTTP Request
    │
    ▼
┌──────────────────────┐
│     Model Binding     │
│                       │
│  Route values ───────→│
│  Query string ───────→│──→ C# objects (parameters)
│  Request body ───────→│
│  Headers ────────────→│
│  Form data ──────────→│
└──────────────────────┘
    │
    ▼
Action Method(bound parameters)
```

### 5.2 Binding Sources

#### [FromRoute]

Binds from URL path segments:

```csharp
// URL: GET /api/products/42
[HttpGet("{id}")]
public ActionResult<ProductDto> GetById([FromRoute] int id)
{
    // id = 42
}
```

With `[ApiController]`, `[FromRoute]` is **inferred** when the parameter name matches a route template variable. You can omit it.

#### [FromQuery]

Binds from URL query string:

```csharp
// URL: GET /api/products?category=electronics&page=2&pageSize=10
[HttpGet]
public ActionResult<PagedResult<ProductDto>> Search(
    [FromQuery] string category,
    [FromQuery] int page = 1,
    [FromQuery] int pageSize = 20)
{
    // category = "electronics", page = 2, pageSize = 10
}
```

**Binding complex objects from query string:**

```csharp
public record ProductFilter(string? Category, decimal? MinPrice, decimal? MaxPrice);

// URL: GET /api/products?category=electronics&minPrice=10&maxPrice=100
[HttpGet]
public ActionResult<List<ProductDto>> Search([FromQuery] ProductFilter filter)
{
    // filter.Category = "electronics"
    // filter.MinPrice = 10
    // filter.MaxPrice = 100
}
```

#### [FromBody]

Binds from the request body (typically JSON):

```csharp
// POST /api/products
// Body: { "name": "Widget", "price": 29.99 }
[HttpPost]
public ActionResult<ProductDto> Create([FromBody] CreateProductDto dto)
{
    // dto.Name = "Widget", dto.Price = 29.99
}
```

**Critical rules for [FromBody]:**

1. Only **one** parameter can be `[FromBody]` per action
2. The body is read as a **stream** — it can only be read once (by default)
3. If the body is empty and the type is non-nullable, binding fails → 400

With `[ApiController]`, `[FromBody]` is **inferred** for complex type parameters. You can omit it on the parameter but must understand it's being applied.

#### [FromHeader]

Binds from HTTP headers:

```csharp
[HttpGet]
public IActionResult GetData(
    [FromHeader(Name = "X-Correlation-Id")] string correlationId,
    [FromHeader(Name = "Accept-Language")] string? language)
{
    // Reads from request headers
}
```

#### [FromServices]

Binds from the DI container (rarely needed since constructor injection is preferred):

```csharp
[HttpGet]
public IActionResult GetData([FromServices] IProductService service)
{
    // service is resolved from DI for this single action
    // Prefer constructor injection instead
}
```

#### [FromForm]

Binds from form data (multipart/form-data):

```csharp
[HttpPost("upload")]
public async Task<IActionResult> Upload(
    [FromForm] string description,
    [FromForm] IFormFile file)
{
    using var stream = file.OpenReadStream();
    // Process the file
}
```

### 5.3 How JSON Deserialization Works

When `[FromBody]` is used (explicitly or inferred):

1. The framework checks the `Content-Type` header
2. If `application/json`, it selects `SystemTextJsonInputFormatter`
3. The formatter reads the request body stream
4. `System.Text.Json.JsonSerializer.DeserializeAsync<T>()` converts the JSON to your DTO
5. If deserialization fails (bad JSON, wrong types), it adds errors to `ModelState`

**Configuration that affects deserialization:**

```csharp
builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // Property matching is case-insensitive by default
        options.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
        
        // Naming policy for serialization (response)
        options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
        
        // How to handle unknown properties
        options.JsonSerializerOptions.UnmappedMemberHandling = 
            JsonUnmappedMemberHandling.Skip; // Default: skip unknown props
        
        // Number handling
        options.JsonSerializerOptions.NumberHandling = 
            JsonNumberHandling.AllowReadingFromString;
    });
```

**Common mistake:** Sending a request without `Content-Type: application/json` header. The framework won't attempt JSON deserialization, and your complex parameter will be `null` (or trigger 415 Unsupported Media Type with `[ApiController]`).

### 5.4 Binding Complex Objects — The Full Picture

```csharp
public record CreateProductDto
{
    public required string Name { get; init; }
    public string? Description { get; init; }
    public decimal Price { get; init; }
    public List<string> Tags { get; init; } = [];
    public ProductCategory Category { get; init; }
}

public enum ProductCategory { Electronics, Clothing, Food }
```

When this is bound from JSON body:

```json
{
    "name": "Wireless Mouse",
    "description": "Ergonomic design",
    "price": 29.99,
    "tags": ["electronics", "accessories"],
    "category": "Electronics"
}
```

The deserializer:
1. Creates an instance using the parameterless constructor (or constructor with matching params for records)
2. Maps JSON properties to C# properties using name matching (case-insensitive by default)
3. Converts types: `"29.99"` → `decimal`, `"Electronics"` → `ProductCategory` enum (if `JsonStringEnumConverter` is configured)
4. Populates collections: JSON array → `List<string>`
5. Sets defaults for missing properties

### 5.5 Custom Model Binders (Intermediate Level)

Sometimes the built-in binders don't cover your needs. For example, binding a comma-separated query string into a list:

```
GET /api/products?ids=1,2,3,4,5
```

**Step 1: Create the model binder**

```csharp
public class CommaDelimitedArrayModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        ArgumentNullException.ThrowIfNull(bindingContext);

        var modelName = bindingContext.ModelName;
        var valueProviderResult = bindingContext.ValueProvider.GetValue(modelName);

        if (valueProviderResult == ValueProviderResult.None)
            return Task.CompletedTask;

        var value = valueProviderResult.FirstValue;
        if (string.IsNullOrEmpty(value))
            return Task.CompletedTask;

        var elementType = bindingContext.ModelType.GetElementType() 
            ?? bindingContext.ModelType.GetGenericArguments().FirstOrDefault();

        if (elementType == null)
            return Task.CompletedTask;

        var converter = TypeDescriptor.GetConverter(elementType);
        
        try
        {
            var values = value.Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(v => converter.ConvertFromString(v.Trim()))
                .ToArray();

            var typedArray = Array.CreateInstance(elementType, values.Length);
            values.CopyTo(typedArray, 0);

            bindingContext.Result = ModelBindingResult.Success(typedArray);
        }
        catch (Exception ex)
        {
            bindingContext.ModelState.AddModelError(modelName, 
                $"Invalid comma-separated values: {ex.Message}");
        }

        return Task.CompletedTask;
    }
}
```

**Step 2: Create a binder provider**

```csharp
public class CommaDelimitedArrayModelBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Metadata.ModelType.IsArray ||
            (context.Metadata.ModelType.IsGenericType && 
             context.Metadata.ModelType.GetGenericTypeDefinition() == typeof(List<>)))
        {
            // Only activate when used with [FromQuery]
            if (context.BindingInfo.BindingSource == BindingSource.Query)
            {
                return new CommaDelimitedArrayModelBinder();
            }
        }

        return null;
    }
}
```

**Step 3: Register it**

```csharp
builder.Services.AddControllers(options =>
{
    // Insert at position 0 so it's checked before built-in binders
    options.ModelBinderProviders.Insert(0, new CommaDelimitedArrayModelBinderProvider());
});
```

**Step 4: Use it**

```csharp
[HttpGet]
public ActionResult<List<ProductDto>> GetByIds([FromQuery] int[] ids)
{
    // GET /api/products?ids=1,2,3
    // ids = [1, 2, 3]
}
```

### 5.6 Model Binding Order of Precedence

When no explicit binding attribute is specified (and `[ApiController]` is not used), the framework checks these sources in order:

1. **Form data** (for POST/PUT requests with form content type)
2. **Route values** (URL path segments)
3. **Query string** (URL query parameters)

With `[ApiController]`, the inference rules override this order (see Section 3.2).

### 5.7 Common Model Binding Mistakes

**Mistake 1: Two [FromBody] parameters**
```csharp
// ❌ This will fail — only one [FromBody] per action
[HttpPost]
public IActionResult Create([FromBody] ProductDto product, [FromBody] AuditInfo audit)
```

**Fix:** Combine into a single request DTO:
```csharp
public record CreateProductRequest(ProductDto Product, AuditInfo Audit);

[HttpPost]
public IActionResult Create([FromBody] CreateProductRequest request) // ✅
```

**Mistake 2: Expecting [FromBody] for GET requests**
```csharp
// ❌ GET requests should not have a body (it's ignored by many proxies/clients)
[HttpGet]
public IActionResult Search([FromBody] SearchCriteria criteria)
```

**Fix:** Use query parameters for GET:
```csharp
[HttpGet]
public IActionResult Search([FromQuery] SearchCriteria criteria) // ✅
```

**Mistake 3: Nullable reference types and binding**

```csharp
// With [ApiController] and NRTs enabled, non-nullable parameters are implicitly [Required]
public record CreateProductDto
{
    public string Name { get; init; }         // Implicitly required — binding fails if null
    public string? Description { get; init; } // Optional
}
```

If you want to suppress this:
```csharp
builder.Services.AddControllers(options =>
{
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
});
```

---

*Continue to [Part 2](./Controller-Handbook-Part2.md) for Validation, Dependency Injection, Action Results, Response Design, and Filters.*
