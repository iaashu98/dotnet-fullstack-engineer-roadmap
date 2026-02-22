# Section 2: ASP.NET Core REST Internals

> **Part B** — REST APIs in ASP.NET Core Interview Guide  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

1. [Controller vs Minimal APIs](#1-controller-vs-minimal-apis)
2. [Model Binding Internals](#2-model-binding-internals)
3. [Validation Pipeline](#3-validation-pipeline)
4. [Filters (Action, Exception, Authorization)](#4-filters-action-exception-authorization)
5. [Middleware vs Filters](#5-middleware-vs-filters-api-context)
6. [Endpoint Routing Internals](#6-endpoint-routing-internals)
7. [API Conventions and ProblemDetails](#7-api-conventions-and-problemdetails)
8. [IActionResult vs ActionResult\<T\>](#8-iactionresult-vs-actionresultt)
9. [Attribute Routing vs Conventional Routing](#9-attribute-routing-vs-conventional-routing)
10. [File Uploads](#10-file-uploads)
11. [Streaming Responses](#11-streaming-responses)

---

## 1. Controller vs Minimal APIs

### Controller-Based APIs
- Traditional approach using classes that inherit from `ControllerBase`.
- Decorated with `[ApiController]` attribute for automatic model validation, binding source inference, and `ProblemDetails` responses.
- Organized by resource (`ProductsController`, `OrdersController`).
- Support filters, model binding, and full MVC pipeline.
- **Best for:** Large APIs, teams familiar with MVC, complex APIs needing filters and conventions.

### Minimal APIs (Introduced in .NET 6)
- Lightweight approach using lambda expressions directly in `Program.cs` or extension methods.
- No controllers, no attributes (mostly).
- Uses `app.MapGet()`, `app.MapPost()`, etc.
- Supports dependency injection, route parameters, and binding.
- In .NET 7+, supports filters, route groups, and typed results.
- **Best for:** Small APIs, microservices, quick prototypes, performance-critical endpoints.

### Internal Differences
- **Controllers** go through the MVC middleware pipeline including action invoker, filter pipeline, and model binding pipeline.
- **Minimal APIs** use the endpoint routing system directly with `RequestDelegate`, bypassing the MVC infrastructure.
- Minimal APIs have slightly less overhead due to fewer pipeline stages.
- Both use the same Kestrel server and middleware pipeline.

### Performance Implications
Minimal APIs are marginally faster due to reduced pipeline overhead, but the difference is negligible for most applications. The choice should be based on project complexity and team preference.

### Common Mistakes
- Putting all Minimal API endpoints in `Program.cs`. Use **extension methods** and **route groups** to organize.
- Assuming Minimal APIs cannot do everything controllers can. As of .NET 7+, they support most features.

---

## 2. Model Binding Internals

Model binding is the process of converting HTTP request data into .NET objects that action method parameters can use.

### How It Works Internally
1.  The framework examines each parameter of the action method.
2.  For each parameter, it determines the **binding source** (body, query, route, header, form, services).
3.  It uses the appropriate `IValueProvider` or `IModelBinder` to extract and convert the data.
4.  Complex types are bound from the body (JSON deserialization) by default in `[ApiController]`.
5.  Simple types (int, string, Guid) are bound from route/query by default.

### Binding Source Attributes
*   `[FromBody]`: Request body (JSON/XML). **Only one parameter can use this per action.**
*   `[FromQuery]`: Query string parameters.
*   `[FromRoute]`: Route template parameters.
*   `[FromHeader]`: HTTP headers.
*   `[FromForm]`: Form data (multipart/form-data).
*   `[FromServices]`: Dependency injection container (resolved at request time).

### The `[ApiController]` Attribute Changes Default Behavior
- Complex types default to `[FromBody]`.
- Simple types default to `[FromQuery]` or `[FromRoute]` if a matching route parameter exists.
- `IFormFile` and `IFormFileCollection` default to `[FromForm]`.
- `CancellationToken` is automatically bound to `HttpContext.RequestAborted`.

### Binding Complex Types
When binding complex types from the body, ASP.NET Core uses `System.Text.Json` (default) or `Newtonsoft.Json` to deserialize the request body.

For query string binding of complex types:
```csharp
// GET /api/products?name=widget&minPrice=10
public IActionResult Get([FromQuery] ProductFilter filter) { ... }
```

### Common Mistakes
- Using `[FromBody]` on multiple parameters (only one is allowed).
- Not understanding that without `[ApiController]`, complex types are NOT automatically bound from the body.
- Forgetting that `record` types need a parameterless constructor or matching constructor parameters for model binding.

---

## 3. Validation Pipeline

### How Validation Works
1.  **Data Annotations:** Attributes like `[Required]`, `[StringLength]`, `[Range]`, `[EmailAddress]` on model properties.
2.  **ModelState:** After model binding, `ModelState.IsValid` indicates success. With `[ApiController]`, invalid state automatically returns **400 Bad Request**.
3.  **Custom Validation:** `IValidatableObject` (self-validating models) or Custom `ValidationAttribute`.
4.  **FluentValidation:** Third-party library for separating validation logic from models.

### Internal Flow
Request -> Model Binding -> Data Annotations -> `IValidatableObject.Validate()` -> `ModelState` populated -> `[ApiController]` checks ModelState -> If invalid, returns 400 automatically.

### Without `[ApiController]`
You must manually check `ModelState.IsValid` in your action method and return `BadRequest(ModelState)`.

### Performance Implications
Validation happens synchronously during model binding. For expensive validation (database lookups), consider validating in the service layer.

### Common Mistakes
- Relying solely on client-side validation.
- Putting business logic in validation attributes (they should only validate data format/constraints).

---

## 4. Filters (Action, Exception, Authorization)

Filters run code before or after specific stages in the MVC pipeline. They are specific to MVC/Controllers (not middleware).

### Filter Types and Execution Order
1.  **Authorization Filters:** Run first. Determine if the user is authorized.
2.  **Resource Filters:** Run before model binding. Used for caching.
3.  **Action Filters:** Run before and after the action method. Used for logging, auditing.
4.  **Exception Filters:** Handle unhandled exceptions thrown by the action.
5.  **Result Filters:** Run before and after the action result execution.

### Scope
- **Global:** `MvcOptions.Filters`.
- **Controller:** Attribute on the controller class.
- **Action:** Attribute on the action method.

### Short-Circuiting
Authorization and Resource filters can short-circuit the pipeline by setting `context.Result`, preventing the action from executing.

### Common Mistakes
- Using exception filters for all error handling. They only catch exceptions in the MVC pipeline, not in middleware.
- Applying too many global filters, causing performance overhead.

---

## 5. Middleware vs Filters (API Context)

| Feature | Middleware | Filters |
| :--- | :--- | :--- |
| **Scope** | Every request (or path-conditional). | MVC requests (Controller actions) only. |
| **Pipeline** | ASP.NET Core pipeline (wraps everything). | MVC pipeline (inside endpoint middleware). |
| **Access To** | `HttpContext`. | `ActionExecutingContext` (Args, ModelState). |
| **Examples** | Auth, CORS, Logging, Global Exception Handling. | Validation, Auditing, Logic requiring Action Args. |

### When to Use Which
- **Middleware:** Cross-cutting concerns for ALL requests (static files, health checks). Authentication, Global Error Handling.
- **Filters:** Logic specific to action execution (needs access to method parameters or model state). Validation, nuanced Authorization.

### Key Insight
Middleware wraps the **entire** request pipeline. Filters wrap **specific action methods**.

---

## 6. Endpoint Routing Internals

ASP.NET Core uses a two-phase routing system:

### Phase 1: Routing (`UseRouting`)
- The `EndpointRoutingMiddleware` examines the URL and HTTP method.
- Matches against registered endpoint patterns (DAG algorithm).
- The matched endpoint is stored in `HttpContext` but **NOT** executed yet.

### Phase 2: Endpoint Execution (`UseEndpoints`)
- The `EndpointMiddleware` executes the matched endpoint's `RequestDelegate`.
- Any middleware between `UseRouting` and `UseEndpoints` can inspect the matched endpoint (e.g., Authorization).

### Route Matching Priority (High to Low)
1.  Literal segments: `/api/products`
2.  Route parameters with constraints: `/api/products/{id:int}`
3.  Route parameters without constraints: `/api/products/{id}`
4.  Catch-all parameters: `/api/{**slug}`

### Common Mistakes
- Not understanding that middleware order relative to `UseRouting` and `UseEndpoints` matters. Authorization must be between them.
- Creating ambiguous routes that match multiple endpoints.

---

## 7. API Conventions and ProblemDetails

### API Conventions
Allow you to specify default response types for actions, reducing the need for `[ProducesResponseType]` on every action.
*   **Built-in:** `[ApiConventionType(typeof(DefaultApiConventions))]` covers standard CRUD.

### ProblemDetails (RFC 7807)
Standard format for machine-readable error responses.
```json
{
  "type": "https://tools.ietf.org/html/rfc7231#section-6.5.1",
  "title": "Bad Request",
  "status": 400,
  "detail": "The Name field is required.",
  "instance": "/api/products",
  "traceId": "00-abc123-def456-01"
}
```

### In .NET 7+
```csharp
builder.Services.AddProblemDetails();
app.UseExceptionHandler();
app.UseStatusCodePages();
```
The framework automatically returns `ProblemDetails` for Validation errors (400), Exceptions (500), and Status codes (404, 403).

---

## 8. IActionResult vs ActionResult\<T\>

### IActionResult
- Interface representing any action result.
- Not strongly typed. Swagger cannot infer response type.
- Requires `[ProducesResponseType]`.

### ActionResult\<T\>
- Generic type combining typed response + `IActionResult`.
- Allows implicit conversion from `T` (200 OK) or `ActionResult` (e.g., `NotFound`).
- Swagger infers 200 response type automatically.

### Recommendation
Use `ActionResult<T>` for most API endpoints for better documentation and type safety. Use `IActionResult` when return types vary significantly.

---

## 9. Attribute Routing vs Conventional Routing

### Attribute Routing
- Defined on controllers/actions: `[Route("api/[controller]")], [HttpGet("{id}")]`.
- **Mandatory** for APIs (`[ApiController]`).
- Explicit and self-documenting.

### Conventional Routing
- Defined in `Program.cs`: `{controller}/{action}/{id?}`.
- **Not recommended** for APIs (action names leaking into URLs is RPC-style, not REST).

---

## 10. File Uploads

### Single File
```csharp
[HttpPost("upload")]
public async Task<IActionResult> Upload(IFormFile file)
{
    using var stream = new FileStream(path, FileMode.Create);
    await file.CopyToAsync(stream);
    return Ok();
}
```

### Large File Uploads
- Disable form model binding: `[DisableFormValueModelBinding]`.
- Stream directly from request body using `MultipartReader`.
- Configure `[RequestSizeLimit]`.

### Common Mistakes
- Buffering large files in memory (default `IFormFile` behavior).
- Not validating file type/size.

---

## 11. Streaming Responses

### IAsyncEnumerable\<T\> Streaming
```csharp
[HttpGet("stream")]
public async IAsyncEnumerable<Product> GetStreamed()
{
    await foreach (var product in _repository.GetAllAsync())
    {
        yield return product;
    }
}
```
Streams JSON array items as they become available. Reduces memory usage and time-to-first-byte.

### Other Options
- **File Streaming:** `File(stream, "application/octet-stream")`.
- **Server-Sent Events (SSE):** `Content-Type: text/event-stream`.

### Common Mistakes
- Buffering entire datasets in memory before responding (Out Of Memory).
- Not disposing streams properly.

---

*End of Section 2 — ASP.NET Core REST Internals*
