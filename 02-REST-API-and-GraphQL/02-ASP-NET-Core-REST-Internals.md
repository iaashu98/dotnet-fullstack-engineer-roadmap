================================================================================
SECTION 1 - REST APIs IN ASP.NET CORE
PART B: ASP.NET CORE REST INTERNALS
================================================================================


CONTROLLER vs MINIMAL APIs
--------------------------------------------------------------------------------

Controller-Based APIs:
- Traditional approach using classes that inherit from ControllerBase.
- Decorated with [ApiController] attribute for automatic model validation, binding source inference, and ProblemDetails responses.
- Organized by resource (ProductsController, OrdersController).
- Support filters, model binding, and full MVC pipeline.
- Best for: Large APIs, teams familiar with MVC, complex APIs needing filters and conventions.

Minimal APIs (Introduced in .NET 6):
- Lightweight approach using lambda expressions directly in Program.cs or extension methods.
- No controllers, no attributes.
- Uses app.MapGet(), app.MapPost(), etc.
- Supports dependency injection, route parameters, and binding.
- In .NET 7+, supports filters, route groups, and typed results.
- Best for: Small APIs, microservices, quick prototypes, performance-critical endpoints.

Internal Differences:
- Controllers go through the MVC middleware pipeline including action invoker, filter pipeline, and model binding pipeline.
- Minimal APIs use the endpoint routing system directly with RequestDelegate, bypassing the MVC infrastructure.
- Minimal APIs have slightly less overhead due to fewer pipeline stages.
- Both use the same Kestrel server and middleware pipeline.

Performance Implications:
Minimal APIs are marginally faster due to reduced pipeline overhead, but the difference is negligible for most applications. The choice should be based on project complexity and team preference.

Common Mistakes:
- Putting all Minimal API endpoints in Program.cs. Use extension methods and route groups to organize.
- Assuming Minimal APIs cannot do everything controllers can. As of .NET 7+, they support most features.


MODEL BINDING INTERNALS
--------------------------------------------------------------------------------

Model binding is the process of converting HTTP request data into .NET objects that action method parameters can use.

How It Works Internally:
1. The framework examines each parameter of the action method.
2. For each parameter, it determines the binding source (body, query, route, header, form, services).
3. It uses the appropriate IValueProvider or IModelBinder to extract and convert the data.
4. Complex types are bound from the body (JSON deserialization) by default.
5. Simple types (int, string, Guid) are bound from route/query by default.

Binding Source Attributes:
  [FromBody] - Request body (JSON/XML). Only one parameter can use this per action.
  [FromQuery] - Query string parameters.
  [FromRoute] - Route template parameters.
  [FromHeader] - HTTP headers.
  [FromForm] - Form data (multipart/form-data).
  [FromServices] - Dependency injection container (resolved at request time).

The [ApiController] Attribute Changes Default Behavior:
- Complex types default to [FromBody].
- Simple types default to [FromQuery] or [FromRoute] if a matching route parameter exists.
- IFormFile and IFormFileCollection default to [FromForm].
- CancellationToken is automatically bound to HttpContext.RequestAborted.

Binding Complex Types:
When binding complex types from the body, ASP.NET Core uses System.Text.Json (default) or Newtonsoft.Json to deserialize the request body. The deserializer creates an instance of the target type and populates its properties.

For query string binding of complex types:
  GET /api/products?name=widget&minPrice=10
  public IActionResult Get([FromQuery] ProductFilter filter) // Properties: Name, MinPrice

Custom Model Binders:
Implement IModelBinder and IModelBinderProvider to create custom binding logic for complex scenarios (e.g., binding comma-separated values, custom date formats).

Common Mistakes:
- Using [FromBody] on multiple parameters (only one is allowed).
- Not understanding that without [ApiController], complex types are NOT automatically bound from the body.
- Forgetting that record types need a parameterless constructor or matching constructor parameters for model binding.


VALIDATION PIPELINE
--------------------------------------------------------------------------------

How Validation Works in ASP.NET Core:

1. Data Annotations Validation:
   Apply attributes like [Required], [StringLength], [Range], [EmailAddress], [RegularExpression] to model properties. The framework validates automatically before the action executes.

2. ModelState:
   After model binding, ModelState.IsValid indicates whether validation passed. With [ApiController], invalid ModelState automatically returns 400 Bad Request with a ProblemDetails response.

3. Custom Validation:
   - IValidatableObject: Implement on the model class for cross-property validation.
   - Custom ValidationAttribute: Create reusable validation attributes.

4. FluentValidation (Third-Party):
   Popular library that separates validation logic from models. Validators are classes that define rules using a fluent API. Integrates with ASP.NET Core's validation pipeline via a NuGet package.

Internal Flow:
  Request -> Model Binding -> Data Annotations Validation -> IValidatableObject.Validate() -> ModelState populated -> [ApiController] checks ModelState -> If invalid, returns 400 automatically

Without [ApiController]:
You must manually check ModelState.IsValid in your action method and return BadRequest(ModelState).

Performance Implications:
Validation happens synchronously during model binding. For expensive validation (database lookups), consider validating in the service layer rather than through model validation attributes.

Common Mistakes:
- Relying solely on client-side validation without server-side validation.
- Not using [ApiController] and forgetting to check ModelState manually.
- Putting business logic in validation attributes (they should only validate data format/constraints).


FILTERS (ACTION, EXCEPTION, AUTHORIZATION)
--------------------------------------------------------------------------------

Filters run code before or after specific stages in the MVC pipeline. They are specific to MVC/Controllers (not middleware).

Filter Types and Execution Order:
1. Authorization Filters - Run first. Determine if the user is authorized.
2. Resource Filters - Run before model binding. Used for caching.
3. Action Filters - Run before and after the action method. Used for logging, auditing, input manipulation.
4. Exception Filters - Handle unhandled exceptions thrown by the action.
5. Result Filters - Run before and after the action result execution.

Implementing Custom Filters:
  Action Filter: Implement IActionFilter or IAsyncActionFilter, or inherit from ActionFilterAttribute.
  Exception Filter: Implement IExceptionFilter or IAsyncExceptionFilter.
  Authorization Filter: Implement IAuthorizationFilter (though using policies is preferred).

Scope:
- Global: Applied to all controllers/actions via MvcOptions.Filters.
- Controller: Applied via attribute on the controller class.
- Action: Applied via attribute on the action method.

Short-Circuiting:
Authorization and Resource filters can short-circuit the pipeline by setting context.Result, preventing the action from executing.

Common Mistakes:
- Using exception filters for all error handling. They only catch exceptions in the MVC pipeline, not in middleware.
- Not understanding the execution order of filters.
- Applying too many global filters, causing performance overhead on every request.


MIDDLEWARE vs FILTERS (API CONTEXT)
--------------------------------------------------------------------------------

Middleware:
- Runs for every request (or conditionally based on path/branching).
- Part of the ASP.NET Core pipeline, before and after the MVC/endpoint pipeline.
- Has access to HttpContext.
- Order matters and is defined in Program.cs.
- Can short-circuit the entire pipeline.
- Applied globally or conditionally to paths.
- Examples: Authentication, CORS, Logging, Exception Handling, Rate Limiting.

Filters:
- Run only for MVC requests (controller actions).
- Part of the MVC pipeline, inside the endpoint middleware.
- Have access to MVC-specific context (ActionExecutingContext, etc.).
- Applied at global, controller, or action level.
- Can access action arguments, model state, action descriptors.
- Examples: Validation, Auditing, Custom Authorization logic, Response shaping.

When to Use Which:
- Cross-cutting concerns for ALL requests (including static files, health checks): Middleware.
- Logic specific to action execution (needs access to action arguments or model state): Filters.
- Authentication/Authorization: Middleware for authentication, but Authorization can use either (policies via middleware, custom logic via filters).
- Exception handling: Global exception handling middleware (UseExceptionHandler) for all exceptions, exception filters for MVC-specific exception handling.

Key Insight for Interviews:
Middleware wraps around the entire request pipeline while filters wrap around specific action methods within the MVC pipeline. Middleware executes earlier and later in the pipeline than filters.


ENDPOINT ROUTING INTERNALS
--------------------------------------------------------------------------------

ASP.NET Core uses a two-phase routing system:

Phase 1: Routing (UseRouting):
- The EndpointRoutingMiddleware examines the incoming request URL and HTTP method.
- It matches against the registered endpoint route patterns using a route table built at startup.
- Uses a URL matching algorithm based on a Directed Acyclic Graph (DAG) for efficient matching.
- The matched endpoint is stored in HttpContext but NOT executed yet.

Phase 2: Endpoint Execution (UseEndpoints / MapControllers / MapGet):
- The EndpointMiddleware executes the matched endpoint's RequestDelegate.
- Any middleware between UseRouting() and UseEndpoints() can inspect the matched endpoint (e.g., Authorization, CORS).

Route Matching Priority (highest to lowest):
1. Literal segments: /api/products
2. Route parameters with constraints: /api/products/{id:int}
3. Route parameters without constraints: /api/products/{id}
4. Catch-all parameters: /api/{**slug}

Route Constraints:
  {id:int} - Integer constraint
  {name:alpha} - Alphabetic characters only
  {id:min(1)} - Minimum value
  {slug:regex(^[a-z]+$)} - Regex constraint
  {id:guid} - GUID format

Common Mistakes:
- Not understanding that middleware order relative to UseRouting() and UseEndpoints() matters. Authorization middleware must be between them.
- Creating ambiguous routes that match multiple endpoints.


API CONVENTIONS AND PROBLEMDETAILS
--------------------------------------------------------------------------------

API Conventions:
The [ApiConventionType] and [ApiConventionMethod] attributes allow you to specify default response types for actions, reducing the need for [ProducesResponseType] on every action.

Built-in convention: DefaultApiConventions covers standard CRUD operations.

  [ApiConventionType(typeof(DefaultApiConventions))]
  public class ProductsController : ControllerBase { ... }

ProblemDetails (RFC 7807):
A standard format for machine-readable error responses.

Structure:
  {
    "type": "https://tools.ietf.org/html/rfc7231#section-6.5.1",
    "title": "Bad Request",
    "status": 400,
    "detail": "The Name field is required.",
    "instance": "/api/products",
    "traceId": "00-abc123-def456-01"
  }

In .NET 7+:
  builder.Services.AddProblemDetails(options =>
  {
      options.CustomizeProblemDetails = context =>
      {
          context.ProblemDetails.Extensions["environment"] = builder.Environment.EnvironmentName;
      };
  });

  app.UseExceptionHandler();
  app.UseStatusCodePages();

The framework automatically returns ProblemDetails for:
- Validation errors (400 with ValidationProblemDetails)
- Exceptions (500 with ProblemDetails)
- Status code results (404, 403, etc.)


IActionResult vs ActionResult<T>
--------------------------------------------------------------------------------

IActionResult:
- Interface that represents any action result.
- Not strongly typed. Swagger/OpenAPI cannot infer the response type.
- Must use [ProducesResponseType] attributes for API documentation.
- Example: public IActionResult Get(int id) => Ok(product);

ActionResult<T>:
- Generic type that combines a typed response with IActionResult.
- Allows implicit conversion from both T and ActionResult.
- Swagger can infer the 200 response type automatically.
- Example: public ActionResult<Product> Get(int id)
  - Can return product (implicit 200) or NotFound() (404).

When to Use Which:
- ActionResult<T> for most API endpoints. Provides better documentation support.
- IActionResult when the return type varies significantly or for non-typed responses.

Performance Implications:
No meaningful performance difference. ActionResult<T> is primarily a development-time convenience.


ATTRIBUTE ROUTING vs CONVENTIONAL ROUTING
--------------------------------------------------------------------------------

Attribute Routing:
- Routes defined directly on controllers and actions using [Route], [HttpGet], etc.
- Preferred for APIs. The [ApiController] attribute requires attribute routing.
- More explicit and self-documenting.
- Example:
  [Route("api/[controller]")]
  [HttpGet("{id}")]
  public ActionResult<Product> GetById(int id)

Conventional Routing:
- Routes defined centrally in Program.cs using MapControllerRoute.
- Traditional MVC pattern: {controller}/{action}/{id?}
- Not recommended for APIs because action names leak into URLs.

For APIs, always use attribute routing.


FILE UPLOADS
--------------------------------------------------------------------------------

Single File Upload:
  [HttpPost("upload")]
  public async Task<IActionResult> Upload(IFormFile file)
  {
      using var stream = new FileStream(path, FileMode.Create);
      await file.CopyToAsync(stream);
      return Ok();
  }

Multiple Files: Use IFormFileCollection or List<IFormFile>.

Large File Uploads:
- Disable form value model binding with [DisableFormValueModelBinding].
- Stream the file directly from the request body without buffering.
- Use MultipartReader to read multipart sections.
- Configure request size limits:
  [RequestSizeLimit(100_000_000)] // 100 MB
  Or globally: builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = 100_000_000);

Common Mistakes:
- Buffering large files in memory (default behavior for IFormFile).
- Not setting appropriate size limits.
- Not validating file type and size before processing.


STREAMING RESPONSES
--------------------------------------------------------------------------------

IAsyncEnumerable<T> Streaming:
  [HttpGet("stream")]
  public async IAsyncEnumerable<Product> GetStreamed()
  {
      await foreach (var product in _repository.GetAllAsync())
      {
          yield return product;
      }
  }

This streams JSON array items as they become available, reducing memory usage and time-to-first-byte.

File Streaming:
  return File(stream, "application/octet-stream", "download.zip");
  Or: return new FileStreamResult(stream, "application/octet-stream");

Server-Sent Events (SSE):
  Response.ContentType = "text/event-stream";
  await Response.WriteAsync($"data: {json}\n\n");
  await Response.Body.FlushAsync();

Performance Implications:
Streaming is critical for large datasets. Without streaming, the entire response must be buffered in memory before sending, which can cause OutOfMemoryException for large collections.

Common Mistakes:
- Not disposing streams properly.
- Buffering entire large datasets in memory before responding.
- Not understanding that IAsyncEnumerable responses are serialized as JSON arrays, not as SSE.
