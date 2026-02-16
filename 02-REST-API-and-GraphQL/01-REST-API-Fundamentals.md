================================================================================
SECTION 1 - REST APIs IN ASP.NET CORE
PART A: FUNDAMENTALS
================================================================================


WHAT IS REST?
--------------------------------------------------------------------------------

REST (Representational State Transfer) is an architectural style defined by Roy Fielding in his 2000 doctoral dissertation. It is not a protocol or standard but a set of constraints for designing networked applications.

In .NET Context:
ASP.NET Core provides first-class support for building RESTful APIs through both Controller-based APIs and Minimal APIs. The framework's middleware pipeline, endpoint routing, and content negotiation features are designed around REST principles.

How It Works Internally:
When a request hits an ASP.NET Core application, the Kestrel web server receives it, passes it through the middleware pipeline, and the endpoint routing system matches it to a specific action method or endpoint delegate. The framework handles serialization/deserialization of resources (typically JSON via System.Text.Json or Newtonsoft.Json), maps HTTP verbs to operations, and returns appropriate status codes.

Real-World Usage:
Nearly all modern web and mobile backends expose REST APIs. In .NET, you would typically create a Web API project, define controllers or minimal API endpoints, and expose resources like /api/customers, /api/orders, etc.

Common Follow-Up Questions:
- Is REST the same as HTTP? No. REST is an architectural style; HTTP is a protocol commonly used to implement REST.
- Can REST work over protocols other than HTTP? Theoretically yes, but HTTP is the standard.

Common Mistakes:
- Confusing REST with CRUD. REST is an architectural style with constraints, not just database operations over HTTP.
- Calling any HTTP API "RESTful" even when it violates REST constraints.


REST CONSTRAINTS
--------------------------------------------------------------------------------

The six REST constraints are:

1. Client-Server Separation
The client and server are independent. The client does not need to know about data storage, and the server does not need to know about the UI.

2. Statelessness
Each request from the client must contain all information needed to process it. The server does not store session state between requests.

In .NET: ASP.NET Core APIs are stateless by default. Authentication is typically handled via JWT tokens sent with each request rather than server-side sessions.

3. Cacheability
Responses must define themselves as cacheable or non-cacheable. In ASP.NET Core, this is done through Cache-Control headers, ETag, and the Response Caching or Output Caching middleware.

4. Uniform Interface
This is the central constraint and is broken into four sub-constraints:
- Resource identification through URIs
- Resource manipulation through representations
- Self-descriptive messages
- HATEOAS (Hypermedia as the Engine of Application State)

5. Layered System
The client cannot tell whether it is connected directly to the end server or an intermediary (load balancer, API gateway, CDN).

6. Code on Demand (Optional)
The server can extend client functionality by transferring executable code (e.g., JavaScript).

Performance Implications:
Statelessness means every request carries authentication overhead (token validation). Cacheability, when properly implemented, significantly reduces server load. ASP.NET Core's Output Caching in .NET 7+ provides server-side response caching without requiring a distributed cache.

Common Mistakes:
- Storing session state on the server for API clients.
- Not implementing proper cache headers, leading to unnecessary load.
- Ignoring the Uniform Interface constraint by designing RPC-style endpoints.


REST vs RPC
--------------------------------------------------------------------------------

REST is resource-oriented: endpoints represent resources (nouns), and HTTP verbs represent actions.
  REST:   GET /api/orders/123
  REST:   POST /api/orders
  REST:   DELETE /api/orders/123

RPC is action-oriented: endpoints represent operations (verbs).
  RPC:    POST /api/getOrder        (body: { id: 123 })
  RPC:    POST /api/createOrder     (body: { ... })
  RPC:    POST /api/deleteOrder     (body: { id: 123 })

In .NET Context:
ASP.NET Core naturally supports REST through attribute routing ([HttpGet], [HttpPost], etc.). However, it is common to see developers creating RPC-style APIs in ASP.NET Core by using only POST methods with action-name URLs.

gRPC (Google RPC) is also supported in ASP.NET Core for inter-service communication and uses HTTP/2 with Protocol Buffers. It is a different paradigm from REST.

When to Use Which:
- REST: Public-facing APIs, mobile app backends, CRUD-heavy applications.
- RPC/gRPC: Internal service-to-service communication, performance-critical scenarios, streaming.

Common Mistakes:
- Creating endpoints like POST /api/GetAllUsers. This is RPC disguised as REST.
- Using verbs in REST URIs (POST /api/createUser instead of POST /api/users).


HTTP METHODS
--------------------------------------------------------------------------------

GET
- Retrieves a resource or collection.
- Must be safe (no side effects) and idempotent.
- In ASP.NET Core: [HttpGet] attribute. The response is typically 200 OK with the resource body, or 404 Not Found.
- Should never modify server state.

POST
- Creates a new resource.
- Not idempotent. Calling it twice creates two resources.
- In ASP.NET Core: [HttpPost] attribute. Returns 201 Created with a Location header pointing to the new resource. Use CreatedAtAction() or CreatedAtRoute().
- The request body contains the representation of the resource to create.

PUT
- Replaces an entire resource.
- Idempotent. Calling it multiple times with the same payload produces the same result.
- In ASP.NET Core: [HttpPut("{id}")] attribute. Returns 200 OK or 204 No Content.
- The client must send the complete resource representation.

PATCH
- Partially updates a resource.
- In ASP.NET Core: Uses JsonPatchDocument<T> from Microsoft.AspNetCore.JsonPatch or a simple DTO with nullable fields.
- Returns 200 OK or 204 No Content.
- The JSON Patch standard (RFC 6902) defines operations like add, remove, replace, move, copy, test.

DELETE
- Removes a resource.
- Idempotent. Deleting the same resource twice should not error (though returning 404 on the second call is acceptable).
- In ASP.NET Core: [HttpDelete("{id}")] attribute. Returns 204 No Content or 200 OK.

HEAD
- Identical to GET but returns no body. Used to check if a resource exists or to read headers.
- In ASP.NET Core: [HttpHead] attribute, or it can be handled automatically by the framework when a GET endpoint exists.

OPTIONS
- Returns allowed methods for a resource. Used in CORS preflight requests.
- ASP.NET Core handles this automatically when CORS middleware is configured.


IDEMPOTENCY
--------------------------------------------------------------------------------

An operation is idempotent if performing it multiple times produces the same result as performing it once.

Idempotent Methods: GET, PUT, DELETE, HEAD, OPTIONS
Non-Idempotent: POST, PATCH (depending on implementation)

Why It Matters:
In unreliable networks, clients may retry requests. If POST is retried, it could create duplicate resources. This is why idempotency keys are used in practice.

Implementation in .NET:
For POST endpoints that need idempotency, implement an idempotency key pattern:
- Client sends a unique key in a header (e.g., Idempotency-Key)
- Server checks if this key was already processed
- If yes, return the cached response
- If no, process the request and cache the result

Common Mistakes:
- Assuming PATCH is always idempotent. It depends on the operations defined.
- Not implementing idempotency for payment or critical POST operations.
- Confusing idempotent with safe. DELETE is idempotent but not safe (it changes state).


SAFE vs UNSAFE METHODS
--------------------------------------------------------------------------------

Safe methods do not modify server state: GET, HEAD, OPTIONS.
Unsafe methods may modify server state: POST, PUT, PATCH, DELETE.

This distinction matters for:
- Caching: Only safe methods should be cached by intermediaries.
- Crawlers/bots: They should only invoke safe methods.
- Retry logic: Safe methods can be freely retried.

In ASP.NET Core, the framework does not enforce safety. It is the developer's responsibility to ensure GET handlers do not modify data.

Common Mistakes:
- Using GET to trigger side effects (e.g., GET /api/orders/123/approve).
- Exposing DELETE operations without proper authorization.


STATUS CODES (DETAILED USE CASES)
--------------------------------------------------------------------------------

2xx Success:
  200 OK - Request succeeded. Used for GET, PUT, PATCH, DELETE when returning a body.
  201 Created - Resource created. Used for POST. Must include a Location header.
  202 Accepted - Request accepted for async processing. Return when an operation is queued.
  204 No Content - Success with no response body. Used for DELETE, PUT, PATCH.

3xx Redirection:
  301 Moved Permanently - Resource has a new permanent URI.
  304 Not Modified - Used with conditional requests (ETag, If-None-Match). Client should use cached version.

4xx Client Errors:
  400 Bad Request - Malformed request or validation failure. ASP.NET Core returns this automatically for model validation errors.
  401 Unauthorized - Authentication required or failed. Returned by the Authentication middleware.
  403 Forbidden - Authenticated but not authorized. Returned by Authorization middleware/policies.
  404 Not Found - Resource does not exist. Also used to hide the existence of resources from unauthorized users.
  405 Method Not Allowed - HTTP method not supported for this endpoint.
  409 Conflict - Request conflicts with current state (e.g., duplicate creation, concurrency conflict).
  415 Unsupported Media Type - Content-Type not supported.
  422 Unprocessable Entity - Semantically invalid request (valid syntax but invalid data).
  429 Too Many Requests - Rate limit exceeded. Include Retry-After header.

5xx Server Errors:
  500 Internal Server Error - Unhandled server error. Never expose stack traces in production.
  502 Bad Gateway - Upstream service returned invalid response.
  503 Service Unavailable - Server temporarily overloaded. Include Retry-After header.
  504 Gateway Timeout - Upstream service timed out.

In ASP.NET Core:
Controller actions return IActionResult or ActionResult<T>. Helper methods include Ok(), Created(), BadRequest(), NotFound(), NoContent(), StatusCode(), Conflict(), UnprocessableEntity().

Common Mistakes:
- Returning 200 for everything and embedding error codes in the body.
- Returning 500 for client errors.
- Not using 201 with Location header for POST creation.
- Using 404 when 403 is appropriate (or vice versa for security).


CONTENT NEGOTIATION
--------------------------------------------------------------------------------

Content negotiation is the process by which the server selects the best representation of a resource based on the client's preferences expressed in the Accept header.

How It Works in ASP.NET Core:
1. The client sends an Accept header (e.g., Accept: application/json, application/xml).
2. ASP.NET Core's ObjectResult checks the registered output formatters.
3. It selects the best formatter based on the Accept header and the formatters' supported media types.
4. If no match, it uses the default formatter (JSON by default).

Configuration:
In Program.cs:
  builder.Services.AddControllers(options =>
  {
      options.RespectBrowserAcceptHeader = true;
      options.ReturnHttpNotAcceptable = true;  // Returns 406 if no formatter matches
  })
  .AddXmlDataContractSerializerFormatters();

By default, ASP.NET Core includes only the JSON formatter (System.Text.Json). You must explicitly add XML or other formatters.

Custom Formatters:
You can create custom formatters by implementing InputFormatter (for request deserialization) or OutputFormatter (for response serialization). Example: a CSV output formatter.

Common Mistakes:
- Not setting ReturnHttpNotAcceptable to true, causing all responses to default to JSON regardless of the Accept header.
- Ignoring content negotiation entirely and hardcoding JSON responses.


MEDIA TYPES
--------------------------------------------------------------------------------

Standard media types:
  application/json - Most common for REST APIs.
  application/xml - Legacy support.
  application/problem+json - RFC 7807 problem details.
  application/json-patch+json - JSON Patch documents.
  multipart/form-data - File uploads.
  application/octet-stream - Binary data.

Custom media types are used for API versioning:
  application/vnd.mycompany.product.v1+json

In ASP.NET Core, the [Consumes] and [Produces] attributes control which media types an endpoint accepts and returns:
  [Consumes("application/json")]
  [Produces("application/json")]


VERSIONING STRATEGIES
--------------------------------------------------------------------------------

1. URL Path Versioning
   /api/v1/products
   /api/v2/products

   Pros: Simple, explicit, easy to route.
   Cons: Changes the URI, which violates REST's resource identification principle.

2. Query String Versioning
   /api/products?api-version=1.0

   Pros: Keeps the URI clean.
   Cons: Easy to forget, can be confused with a filter parameter.

3. Header Versioning
   Custom header: X-Api-Version: 1.0
   Or Accept header: Accept: application/vnd.mycompany.v1+json

   Pros: Clean URIs, proper use of HTTP headers.
   Cons: Not visible in URL, harder to test in browsers.

4. Media Type Versioning
   Versioning through the Accept/Content-Type headers using custom media types.

In ASP.NET Core:
The Asp.Versioning.Http (formerly Microsoft.AspNetCore.Mvc.Versioning) NuGet package provides:
  builder.Services.AddApiVersioning(options =>
  {
      options.DefaultApiVersion = new ApiVersion(1, 0);
      options.AssumeDefaultVersionWhenUnspecified = true;
      options.ReportApiVersions = true;
      options.ApiVersionReader = ApiVersionReader.Combine(
          new UrlSegmentApiVersionReader(),
          new HeaderApiVersionReader("X-Api-Version"),
          new QueryStringApiVersionReader("api-version")
      );
  });

Common Mistakes:
- Not versioning from day one. Adding versioning later is painful.
- Breaking changes without version increment.
- Mixing versioning strategies inconsistently.


HATEOAS (PRACTICAL RELEVANCE)
--------------------------------------------------------------------------------

HATEOAS (Hypermedia as the Engine of Application State) means that API responses include links to related actions and resources.

Example response:
  {
    "id": 123,
    "name": "Widget",
    "price": 9.99,
    "links": [
      { "rel": "self", "href": "/api/products/123", "method": "GET" },
      { "rel": "update", "href": "/api/products/123", "method": "PUT" },
      { "rel": "delete", "href": "/api/products/123", "method": "DELETE" },
      { "rel": "category", "href": "/api/categories/5", "method": "GET" }
    ]
  }

In ASP.NET Core:
There is no built-in HATEOAS support. You implement it manually by:
- Creating a link model class.
- Using IUrlHelper or LinkGenerator to generate URLs.
- Wrapping responses in a resource envelope that includes links.

Practical Relevance:
In practice, very few APIs implement full HATEOAS. It is theoretically elegant but adds complexity. It is most commonly asked about in interviews to test understanding of REST maturity levels (Richardson Maturity Model).

Richardson Maturity Model:
  Level 0: Single URI, single verb (RPC over HTTP)
  Level 1: Multiple URIs (resources) but single verb
  Level 2: Multiple URIs + proper HTTP verbs + status codes
  Level 3: Level 2 + HATEOAS (fully RESTful)

Most production APIs are at Level 2. Level 3 is rare.

Common Mistakes:
- Over-engineering HATEOAS for internal APIs where clients are tightly coupled.
- Claiming an API is "fully RESTful" when it only implements Level 2.
