================================================================================
SECTION 4 - RAPID REVISION
================================================================================


TOP 40 RAPID-FIRE API QUESTIONS WITH ANSWERS
================================================================================


Q1: What are the six REST constraints?
A: Client-server, statelessness, cacheability, uniform interface, layered system, code on demand (optional).

Q2: What is idempotency? Which HTTP methods are idempotent?
A: Performing an operation multiple times produces the same result as performing it once. GET, PUT, DELETE, HEAD, OPTIONS are idempotent. POST is not.

Q3: What is the difference between PUT and PATCH?
A: PUT replaces the entire resource (full update). PATCH modifies partial fields. PUT is idempotent, PATCH may or may not be depending on implementation.

Q4: What status code should you return for a successful POST that creates a resource?
A: 201 Created, with a Location header pointing to the new resource URI.

Q5: What is the [ApiController] attribute in ASP.NET Core?
A: It enables automatic model validation (returns 400 on invalid ModelState), binding source inference ([FromBody] for complex types), and ProblemDetails responses for client errors.

Q6: What is the difference between middleware and action filters?
A: Middleware runs for every request in the ASP.NET Core pipeline. Filters run only for MVC controller actions and have access to MVC-specific context like action arguments and ModelState.

Q7: What is content negotiation?
A: The process where the server selects the best response format based on the client's Accept header. ASP.NET Core resolves it using registered output formatters.

Q8: What is ProblemDetails?
A: A standard format (RFC 7807) for machine-readable error responses containing type, title, status, detail, and instance fields.

Q9: How does JWT authentication work?
A: Client sends credentials, server returns a signed token. Client includes the token in the Authorization header (Bearer token). Server validates the signature, expiry, and claims on each request.

Q10: What is the difference between authentication and authorization?
A: Authentication verifies identity (who are you?). Authorization verifies permissions (what can you do?).

Q11: What is CORS? Why is it needed?
A: Cross-Origin Resource Sharing allows APIs to accept requests from different origins. Browsers block cross-origin requests by default for security. The server explicitly allows specific origins via response headers.

Q12: How does CORS preflight work?
A: For non-simple requests, the browser sends an OPTIONS request with Origin, Access-Control-Request-Method, and Access-Control-Request-Headers. The server responds with allowed origins, methods, and headers.

Q13: What is the difference between IActionResult and ActionResult<T>?
A: ActionResult<T> is a generic type that enables Swagger to infer the success response type automatically. IActionResult is untyped and requires explicit [ProducesResponseType] attributes.

Q14: Explain the filter execution order in ASP.NET Core.
A: Authorization -> Resource -> Action -> Exception -> Result. Each has OnExecuting and OnExecuted phases.

Q15: What is model binding in ASP.NET Core?
A: The process of converting HTTP request data (body, query, route, headers, form) into .NET objects used as action method parameters.

Q16: What are the binding source attributes?
A: [FromBody], [FromQuery], [FromRoute], [FromHeader], [FromForm], [FromServices].

Q17: What is the difference between attribute routing and conventional routing?
A: Attribute routing defines routes on controllers/actions using attributes ([Route], [HttpGet]). Conventional routing defines routes centrally in Program.cs. Attribute routing is required for APIs with [ApiController].

Q18: How do you handle API versioning in ASP.NET Core?
A: Using the Asp.Versioning.Http NuGet package. Configure ApiVersionReader for URL segment, query string, or header versioning. Decorate controllers with [ApiVersion].

Q19: What is HATEOAS?
A: Hypermedia as the Engine of Application State. API responses include links to related resources and available actions. Represents the highest level of REST maturity (Level 3).

Q20: What is the Richardson Maturity Model?
A: Level 0 (single URI, single verb), Level 1 (multiple URIs/resources), Level 2 (proper HTTP verbs and status codes), Level 3 (HATEOAS).

Q21: How does response caching differ from output caching?
A: Response caching relies on HTTP cache headers and can be used by clients, proxies, and server. Output caching (.NET 7+) is server-only, gives full control, and supports programmatic invalidation.

Q22: What is GraphQL?
A: A query language for APIs that lets clients specify exactly what data they need. Uses a single endpoint and a strongly typed schema.

Q23: What is the N+1 problem in GraphQL?
A: When fetching a list of N items and each item requires a separate database query for a related entity, resulting in N+1 total queries. Solved by the DataLoader pattern.

Q24: What is a DataLoader?
A: A batching and caching mechanism that collects multiple individual data requests and executes them as a single batch operation.

Q25: What is the difference between schema-first and code-first in GraphQL?
A: Schema-first writes SDL files first, then implements resolvers. Code-first writes C# classes and generates the schema from code. HotChocolate recommends code-first.

Q26: What is an idempotency key?
A: A unique client-generated key sent with POST requests to ensure the operation is only performed once, even if the request is retried.

Q27: How does rate limiting work in ASP.NET Core?
A: .NET 7+ includes built-in middleware with fixed window, sliding window, token bucket, and concurrency limiter algorithms. Applied globally or per-endpoint using [EnableRateLimiting].

Q28: What is the difference between role-based and claims-based authorization?
A: Role-based uses broad categories (Admin, User). Claims-based uses key-value pairs (Permission:EditProducts) for fine-grained control. Claims are more flexible.

Q29: Why do JWT APIs not need CSRF protection?
A: CSRF exploits automatic cookie inclusion by browsers. Bearer tokens are manually added to the Authorization header and are not automatically sent, making APIs immune to CSRF.

Q30: What is a GraphQL subscription?
A: A long-lived operation that pushes real-time data from server to client over WebSocket when an event occurs.

Q31: What is IAsyncEnumerable and why is it useful for APIs?
A: An async enumerable that yields items one at a time. Useful for streaming large datasets without buffering the entire collection in memory. Reduces memory usage and time-to-first-byte.

Q32: What is the difference between GraphQL queries and mutations?
A: Queries are read operations (analogous to GET). Mutations are write operations (analogous to POST/PUT/DELETE). Mutations execute sequentially; queries can execute in parallel.

Q33: How do you handle file uploads in ASP.NET Core?
A: Use IFormFile for small files (buffered in memory). For large files, use streaming with MultipartReader to avoid memory pressure. Configure request size limits.

Q34: What is endpoint routing in ASP.NET Core?
A: A two-phase system. UseRouting() matches the request to an endpoint. UseEndpoints() (or MapControllers/MapGet) executes it. Middleware between them can inspect the matched endpoint.

Q35: What is the purpose of the Produces and Consumes attributes?
A: [Produces] declares the response media types. [Consumes] declares the accepted request media types. They help with content negotiation and API documentation.

Q36: How do you implement global exception handling?
A: Use IExceptionHandler (.NET 8+) or UseExceptionHandler middleware. Map exceptions to ProblemDetails responses. Never expose stack traces in production.

Q37: What is query complexity analysis in GraphQL?
A: Assigning a cost to each field and limiting total query complexity to prevent expensive or malicious queries from overloading the server.

Q38: What are persisted queries in GraphQL?
A: Pre-registered queries stored on the server. Clients send only the query hash. Reduces payload size and prevents arbitrary queries (security benefit).

Q39: What is schema stitching vs federation?
A: Schema stitching merges multiple schemas at the gateway level. Federation lets each service own its part of the schema and extend types from other services. Federation is more scalable.

Q40: How does optimistic concurrency work with ETags?
A: Client sends If-Match header with the ETag from the last read. Server checks if the resource's current ETag matches. If yes, update proceeds. If no, returns 412 Precondition Failed.


20 TRICKY SCENARIO-BASED API QUESTIONS
================================================================================


S1: A client sends GET /api/products/123 but the product exists and the user is not authorized to view it. Should you return 403 or 404?
A: It depends on security requirements. Returning 404 hides the existence of the resource (information hiding). Returning 403 reveals it exists but denies access. For public APIs, 404 is often preferred to prevent enumeration attacks. For internal APIs, 403 is more transparent.

S2: You have a REST endpoint that needs to trigger a complex business operation (e.g., "approve order"). How do you design this RESTfully?
A: Use a sub-resource or state change pattern. PATCH /api/orders/123 with body { "status": "approved" }. Or create an "approval" sub-resource: POST /api/orders/123/approvals. Avoid RPC-style POST /api/approveOrder.

S3: Your GraphQL API fetches data from 3 different databases and 2 external APIs. A client query touches all 5. How do you handle errors?
A: GraphQL supports partial results. Return data for fields that succeeded and errors for fields that failed. Each resolver handles its own errors independently. Use the errors array to report field-level failures while returning available data.

S4: A mobile client sends a GraphQL query requesting 15 levels of nesting. How do you protect the server?
A: Implement depth limiting (reject queries beyond a max depth, e.g., 10). Add complexity analysis to assign costs to fields and limit total complexity. Use persisted queries to whitelist allowed queries. Disable introspection in production.

S5: Your POST /api/orders endpoint is called twice due to a network retry. Two orders are created. How do you prevent this?
A: Implement idempotency keys. The client generates a unique key and sends it in a header (Idempotency-Key). The server checks if this key was already processed. If yes, return the cached response. Store idempotency keys with responses in a database or cache.

S6: You need to return a list of 100,000 products from an API. How do you handle this?
A: Never return all at once. Implement pagination (cursor-based for best performance). Use IAsyncEnumerable for streaming. Apply response compression. Allow clients to specify field selection. Consider using GraphQL with pagination arguments.

S7: A client calls PUT /api/products/123 with a partial body (missing some fields). What happens?
A: PUT semantics require a complete resource representation. Missing fields should be set to null/default since PUT is a full replacement. If the client wants partial updates, they should use PATCH instead. This is a common API design mistake.

S8: Your API returns 200 for all responses and includes a success field in the body. Is this correct?
A: No. This violates REST principles. HTTP status codes should indicate the outcome. Intermediaries (proxies, CDNs, monitoring tools) rely on status codes. A 200 with { "success": false } confuses clients and breaks HTTP semantics.

S9: Two users simultaneously update the same product. User B's update overwrites User A's changes. How do you solve this?
A: Implement optimistic concurrency with ETags. Each GET returns an ETag. PUT/PATCH requires If-Match with the ETag. If the resource changed between read and write, return 412 Precondition Failed. The client can refresh and retry. In EF Core, use [ConcurrencyCheck] or RowVersion.

S10: A GraphQL mutation creates an order and needs to return the created order with all its related data. How do you handle this efficiently?
A: The mutation resolver creates the order and returns the order entity. Subsequent field resolvers fetch related data as needed. Use DataLoaders to batch any related data fetches. The client's query after the mutation determines what data is resolved.

S11: Your API serves both web and mobile clients. The web needs 20 fields, the mobile needs 5. How do you handle this with REST?
A: Options: (1) Sparse fieldsets using $select query parameter. 
(2) Different endpoints for different clients. 
(3) Consider GraphQL for this exact use case. 
(4) Create a BFF (Backend for Frontend) layer. Option 3 or 4 is the cleanest solution.

S12: You deploy a new API version that changes the response format. Existing clients break. How could this have been prevented?
A: Implement API versioning from day one. Use URL or header versioning. Deploy the new version as /v2/ while maintaining /v1/. Communicate deprecation via Sunset headers and documentation. Provide a migration guide and timeline.

S13: A client sends Accept: application/xml but your API only supports JSON. What should happen?
A: If RespectBrowserAcceptHeader is true and ReturnHttpNotAcceptable is true, the API should return 406 Not Acceptable. Otherwise, it falls back to JSON. The correct behavior is 406 to be honest about capabilities.

S14: Your GraphQL endpoint is receiving queries that take 30 seconds to resolve. How do you investigate and fix this?
A: (1) Enable query logging to identify slow queries. 
(2) Check for N+1 problems (add DataLoaders). 
(3) Analyze complexity scores. 
(4) Check database query plans for slow resolvers. 
(5) Add field-level timing instrumentation. 
(6) Implement query timeout. 
(7) Consider persisted queries to control allowed queries.

S15: You need to design an API that handles both synchronous and asynchronous operations (e.g., instant order vs. order requiring manual approval). How?
A: For synchronous: POST /api/orders returns 201 with the created order. For asynchronous: POST /api/orders returns 202 Accepted with a Location header pointing to a status endpoint (GET /api/orders/123/status). The client polls the status endpoint until the operation completes.

S16: Your API needs to support both JSON and CSV responses for the same data. How?
A: Implement a custom OutputFormatter for CSV. Register it in the pipeline. Clients use Accept: text/csv for CSV or Accept: application/json for JSON. Content negotiation handles the rest. Use the [Produces] attribute to document supported formats.

S17: A GraphQL client sends an introspection query to discover your entire API schema. Is this a security concern?
A: Yes. Introspection reveals all types, fields, queries, and mutations. In production, disable introspection to prevent schema discovery. Use persisted queries in production. Only enable introspection in development environments.

S18: You have a REST API that returns a paginated list. The total count query is slow (SELECT COUNT(*) on a large table). How do you handle this?
A: (1) Make totalCount optional (only return it if the client requests it via a query parameter). 
(2) Cache the total count with a short TTL. 
(3) Use an estimated count. 
(4) Switch to cursor-based pagination where total count is not needed. 
(5) Use a hasNextPage boolean instead of exact total.

S19: Your API needs to handle a request that creates a user AND their address in a single call. How do you design this?
A: POST /api/users with a body containing both user and address data as a nested object. The API commits both in a single transaction. If either fails, the entire operation is rolled back. Do NOT require two separate API calls for what should be an atomic operation.

S20: A consumer of your API is sending 1000 requests per second and degrading service for other users. How do you handle this?
A: Implement rate limiting (fixed window or sliding window). Use the built-in .NET 7+ RateLimiter middleware. Configure per-client limits using API keys or IP addresses. Return 429 Too Many Requests with a Retry-After header. Consider using a distributed rate limiter (Redis) for multi-instance deployments.


15 ADVANCED DEEP-DIVE QUESTIONS (FINAL ROUND)
================================================================================


D1: Explain the complete lifecycle of an HTTP request in ASP.NET Core from Kestrel to the response.
A:(1) Kestrel receives the TCP connection and parses the HTTP request. 
(2) HttpContext is created. 
(3) The request enters the middleware pipeline (each middleware calls next() or short-circuits). 
(4) UseRouting() middleware matches the endpoint and stores it in HttpContext. 
(5) Middleware between routing and endpoint execution run (Auth, CORS, etc.). 
(6) The endpoint middleware executes the matched RequestDelegate. 
(7) For controllers: the MVC middleware enters. Action selection occurs based on the route. Model binding extracts parameters. Filters execute (Authorization, Resource, Action). The action method runs. The result (IActionResult) executes, serializing the response. Result filters run. 
(8) The response flows back up through the middleware pipeline. 
(9) Kestrel sends the response bytes over the network. 
(10) Logging, diagnostics, and cleanup occur.

D2: How does System.Text.Json differ from Newtonsoft.Json in ASP.NET Core APIs, and when would you choose one over the other?
A: 
System.Text.Json (default since .NET Core 3.0): Higher performance, lower allocations, uses Utf8JsonReader/Utf8JsonWriter for streaming parsing. 
Limitations: no support for $ref/$id (reference handling was added in .NET 5), limited polymorphic serialization (improved in .NET 7+), no JObject equivalent (uses JsonDocument/JsonElement). 

Newtonsoft.Json: More features (LINQ-to-JSON, JsonPath, contract resolvers, extensive customization), better handling of complex scenarios, broader type support. Choose Newtonsoft when you need complex custom serialization, JSON Patch support, or are migrating from older .NET. Choose System.Text.Json for new projects, performance-critical scenarios, or simple serialization needs.

D3: How does the ASP.NET Core DI container handle scoped services in the context of GraphQL resolvers that might execute in parallel?
A: HotChocolate creates a single service scope per GraphQL request. Within that request, resolvers may execute in parallel. This means scoped services like DbContext are shared across parallel resolvers within the same request. This is problematic because DbContext is NOT thread-safe. 
Solutions: 
(1) Use IDbContextFactory<T> to create separate DbContext instances per resolver. 
(2) Use HotChocolate's RegisterDbContext<T>(DbContextKind.Pooled) which uses DbContext pooling and provides a separate instance per resolver. 
(3) Use DataLoaders to serialize database access. 
The key insight is that "scoped per request" in GraphQL does not mean "one at a time" like in REST.

D4: Explain how minimal APIs in .NET 7+ implement filters and how they differ from MVC filters.
A: Minimal API filters implement the IEndpointFilter interface with a single InvokeAsync method that receives EndpointFilterInvocationContext and EndpointFilterDelegate. They form a pipeline similar to middleware. Key differences from MVC filters: 
(1) Minimal API filters are simpler (single interface vs multiple: IActionFilter, IExceptionFilter, etc.). 
(2) They do not have separate phases (OnExecuting/OnExecuted). Instead, code before await next() runs before, and code after runs after. 
(3) They can modify arguments via context.Arguments. 
(4) They are applied via .AddEndpointFilter<T>() on route endpoints. 
(5) They do not have the rich MVC context (no ModelState, no ActionDescriptor). They are essentially middleware scoped to an endpoint.

D5: You need to implement a REST API that supports both JSON Merge Patch (RFC 7386) and JSON Patch (RFC 6902). Explain the differences and implementation approach.
A: JSON Patch (RFC 6902): An array of operations (add, remove, replace, move, copy, test). 
Content-Type: application/json-patch+json. 
In ASP.NET Core: Use JsonPatchDocument<T> from Microsoft.AspNetCore.JsonPatch. Requires Newtonsoft.Json. 
Example: [{ "op": "replace", "path": "/name", "value": "New Name" }]. 
JSON Merge Patch (RFC 7386): A partial JSON document where sent fields replace existing fields, and null removes a field. Content-Type: application/merge-patch+json. 
More intuitive for clients. Example: { "name": "New Name", "description": null }. 
In ASP.NET Core: No built-in support. Implement manually using JsonElement or a DTO with nullable properties. Distinguish between "not sent" (do not update) and "sent as null" (set to null) using a custom wrapper or JsonElement. 
Implementation: Accept JsonElement, iterate over provided properties, update only those fields. This is more complex than JSON Patch but provides a cleaner client experience.

D6: How does HotChocolate's execution engine plan and optimize query execution?
A: (1) Parsing: The query string is parsed into an Abstract Syntax Tree. HotChocolate caches parsed documents for identical query strings. 
(2) Validation: The AST is validated against the schema (field existence, type compatibility, required arguments). (3) Operation compilation: The validated operation is compiled into an optimized execution plan. This plan determines resolver execution order, identifies independent fields for parallel execution, and pre-computes selection sets. 
(4) Execution: The engine traverses the plan. Root fields are resolved first. Independent sibling fields execute in parallel using Task.WhenAll. DataLoaders batch requests across parallel resolvers. 
(5) Completion: Results are assembled into the final JSON response. Field-level errors are collected without stopping execution of other fields. 
(6) HotChocolate uses a compiled resolver pipeline where type converters, middleware, and error handlers are pre-composed into delegates, avoiding runtime reflection.

D7: Explain the security implications of GraphQL introspection and how to properly secure a GraphQL API in production.
A: Introspection Security: The __schema and __type meta-fields reveal the complete API structure including types, fields, arguments, descriptions, and deprecation notices. This gives attackers a blueprint of the API. 
Mitigation: Disable introspection in production using builder.Services.AddGraphQLServer().AllowIntrospection(false). Comprehensive Security Strategy: 
(1) Persisted queries: Only allow pre-registered queries, preventing arbitrary queries from clients. 
(2) Complexity analysis: Set maximum query complexity to prevent resource exhaustion. 
(3) Depth limiting: Cap query depth to prevent deeply nested queries. 
(4) Rate limiting: Limit requests per client/IP. 
(5) Field-level authorization: Use [Authorize] on sensitive fields, not just on the query root. 
(6) Input validation: Validate mutation inputs rigorously. 
(7) Error masking: Do not expose internal errors in production (HotChocolate does this by default). 
(8) Transport security: HTTPS only. 
(9) Disable batch queries or limit batch size.

D8: How would you implement API versioning in a GraphQL API? Is it even necessary?
A: GraphQL's official stance is that versioning is not needed because the schema evolves continuously. 
In practice: (1) Use @deprecated directive on fields with a migration reason: descriptor.Field(x => x.OldField).Deprecated("Use newField instead"). Deprecated fields continue to work but tooling warns developers. 
(2) Add new fields alongside old ones. 
(3) Monitor field usage analytics to know when deprecated fields are no longer used. 
(4) Only then remove deprecated fields. 
(5) If a truly breaking change is necessary, consider a new schema endpoint (/graphql/v2) but this is extremely rare. The advantage over REST is that clients using old fields are not affected by new fields being added, and deprecation is built into the schema itself.

D9: Explain how output caching in .NET 7+ differs from response caching and distributed caching, and when you would use each for APIs.
A: Response Caching: HTTP-based. Sets Cache-Control headers. Can be used by client, proxy, CDN, and server. Limited control. Does not cache authenticated responses. Useful for public, static content. Output Caching (.NET 7+): Server-side only. Ignores HTTP cache headers from clients. Full control over what to cache. Can cache authenticated responses. Supports programmatic cache invalidation by tags. Does not set client-side cache headers (use both together). Stored in-memory by default, can use Redis. Useful for API responses that are expensive to compute. Distributed Caching (IDistributedCache): General-purpose key-value cache for arbitrary data. Not tied to HTTP responses. Used within services/repositories to cache database results, computation results, or external API responses. Manually managed (explicit get/set/remove). 
When to use each: Response caching for public GET endpoints where HTTP caching is appropriate. Output caching for server-side optimization of any endpoint. Distributed caching for fine-grained data caching within business logic.

D10: How would you design an API that needs to handle both real-time updates and traditional request-response patterns?
A: Design approach: 
(1) REST endpoints for CRUD operations (standard request-response). 
(2) Server-Sent Events (SSE) for one-way real-time updates from server to client. In ASP.NET Core: Set Content-Type to text/event-stream, write events with await Response.WriteAsync("data: ..."). 
(3) WebSocket for bidirectional real-time communication. Use SignalR for simplified WebSocket management. 
(4) GraphQL Subscriptions for real-time in the GraphQL context (over WebSocket). 
Implementation: Create REST/GraphQL endpoints for mutations. Mutations publish events (e.g., via SignalR or the GraphQL subscription system). Connected clients receive updates. The REST API covers data fetching and manipulation; the real-time channel covers push notifications.

D11: Explain the internals of ASP.NET Core endpoint routing and how route matching priority works for ambiguous routes.
A: Endpoint routing uses a URL matching algorithm based on a Directed Acyclic Word Graph (DAWG). At startup, all endpoint route templates are compiled into this graph structure. When a request arrives, the algorithm traverses the graph character by character. 
Priority ordering:
(1) Literal segments have highest priority (/api/products matches over /api/{controller}). 
(2) Constrained parameters rank next ({id:int} over {id}). 
(3) Unconstrained parameters follow ({id} over {**catchAll}). 
(4) Catch-all parameters have lowest priority. When ambiguity remains: The framework throws AmbiguousMatchException at runtime. 
Resolve by: (a) Adding constraints, (b) Using [Route("...")] with more specific patterns, (c) Implementing IEndpointSelectorPolicy for custom selection logic. The route table is built once at startup and immutable, making matching highly efficient with O(path length) complexity.

D12: How do you handle batch operations in a REST API? Compare different approaches.
A: Approach 1: Bulk endpoint. POST /api/products/bulk with an array body. Simple but limited to one resource type. Approach 2: Batch endpoint. POST /api/$batch with an array of operation objects: [{ "method": "POST", "url": "/api/products", "body": {...} }, { "method": "DELETE", "url": "/api/products/5" }]. Complex but flexible. 
Approach 3: Collection-level operations. PUT /api/products with array body replaces the entire collection. PATCH /api/products with array body updates specified items. 
Trade-offs: Bulk endpoints are simple but do not support mixed operations. Batch endpoints are flexible but complex to implement (error handling per operation, partial success). All-or-nothing vs partial-success semantics must be decided. 
Transaction scope: Should all operations be atomic or independent? In GraphQL, batch operations are simpler because multiple mutations can be sent in a single query, and each mutation executes independently.

D13: Explain how ASP.NET Core handles request body deserialization with System.Text.Json, including error handling and customization.
A: Flow: 
(1) The input formatter reads the request body stream. 
(2) System.Text.Json's JsonSerializer.DeserializeAsync reads UTF-8 bytes directly (no string allocation). 
(3) It processes tokens through Utf8JsonReader, mapping JSON properties to .NET properties using a metadata cache (JsonTypeInfo).
(4) Property name matching uses the configured JsonNamingPolicy (camelCase by default). 
(5) Type converters handle type mismatches. 
Error Handling: If deserialization fails (malformed JSON, type mismatch), the framework returns 400 Bad Request with a ProblemDetails response. 
Configure behavior: builder.Services.AddControllers().AddJsonOptions(o => { o.JsonSerializerOptions.PropertyNameCaseInsensitive = true; o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()); o.JsonSerializerOptions.ReferenceHandler = ReferenceHandler.IgnoreCycles; }). 
Custom Converters: Implement JsonConverter<T> for custom serialization. Register globally or use [JsonConverter] attribute on properties. The source generator (JsonSerializerContext) eliminates runtime reflection entirely for maximum performance.

D14: How would you implement a multi-tenant REST API where each tenant has isolated data, and tenant identification happens via API headers or subdomains?
A: Tenant Resolution: Create middleware that extracts the tenant ID from the X-Tenant-Id header, subdomain (tenant1.api.example.com), or JWT claim. Store it in HttpContext.Items or a scoped ITenantProvider service. 
Data Isolation: Configure EF Core with query filters: modelBuilder.Entity<Product>().HasQueryFilter(p => p.TenantId == tenantId). This ensures all queries are automatically filtered by tenant. 
Registration: Register ITenantProvider as scoped. Inject into DbContext to set the tenant filter. Middleware runs before any endpoint execution. 
Security: Validate that the authenticated user belongs to the claimed tenant. Never trust the tenant header alone; verify against the JWT claims. 
Performance: Use a tenant-specific connection string for database-per-tenant isolation, or shared database with TenantId column for shared-database isolation. Each approach has different performance and cost trade-offs.

D15: Explain how you would implement request/response logging for an API without impacting performance or leaking sensitive data.
A: Implementation: Create a middleware that captures request and response details. 
Challenges: 
(1) The request body stream is forward-only. Must enable buffering: context.Request.EnableBuffering(). Read the body, then reset the stream position. 
(2) The response body is written to a non-seekable stream. Replace Response.Body with a MemoryStream, capture the response, then copy back to the original stream. 
(3) Sensitive data: Create a sanitizer that redacts authorization headers, passwords, credit card numbers, SSNs from logs. Use a configuration-driven approach to specify which fields to redact. 
(4) Performance: Log asynchronously to a background channel (Channel<T> or ILogger with async provider). Buffer in memory, flush periodically. Do NOT log synchronously or to disk in the request path. 
(5) Size limits: Cap logged body sizes (e.g., first 4KB) to avoid logging large file uploads. 
(6) Structured logging: Use ILogger with structured log messages and correlation IDs for request tracing. ASP.NET Core has built-in HTTP logging middleware (UseHttpLogging) in .NET 6+ that handles many of these concerns.
