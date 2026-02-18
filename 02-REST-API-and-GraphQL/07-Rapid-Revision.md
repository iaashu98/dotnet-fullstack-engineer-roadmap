# Section 7: Rapid Revision — API Interview Questions

> **Part G** — REST APIs in ASP.NET Core Interview Guide  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

1. [Top 40 Rapid-Fire API Questions](#1-top-40-rapid-fire-api-questions-with-answers)
2. [20 Tricky Scenario-Based API Questions](#2-20-tricky-scenario-based-api-questions)
3. [15 Advanced Deep-Dive Questions (Final Round)](#3-15-advanced-deep-dive-questions-final-round)

---

## 1. Top 40 Rapid-Fire API Questions With Answers

**Q1: What are the six REST constraints?**
**A:** Client-server, statelessness, cacheability, uniform interface, layered system, code on demand (optional).

**Q2: What is idempotency? Which HTTP methods are idempotent?**
**A:** Performing an operation multiple times produces the same result as performing it once. GET, PUT, DELETE, HEAD, OPTIONS are idempotent. POST is not.

**Q3: What is the difference between PUT and PATCH?**
**A:** PUT replaces the entire resource (full update). PATCH modifies partial fields. PUT is idempotent, PATCH may or may not be depending on implementation.

**Q4: What status code should you return for a successful POST that creates a resource?**
**A:** `201 Created`, with a `Location` header pointing to the new resource URI.

**Q5: What is the [ApiController] attribute in ASP.NET Core?**
**A:** It enables automatic model validation (returns 400 on invalid ModelState), binding source inference (`[FromBody]` for complex types), and `ProblemDetails` responses for client errors.

**Q6: What is the difference between middleware and action filters?**
**A:** Middleware runs for every request in the ASP.NET Core pipeline. Filters run only for MVC controller actions and have access to MVC-specific context like action arguments and ModelState.

**Q7: What is content negotiation?**
**A:** The process where the server selects the best response format based on the client's `Accept` header. ASP.NET Core resolves it using registered output formatters.

**Q8: What is ProblemDetails?**
**A:** A standard format (RFC 7807) for machine-readable error responses containing type, title, status, detail, and instance fields.

**Q9: How does JWT authentication work?**
**A:** Client sends credentials, server returns a signed token. Client includes the token in the `Authorization` header (Bearer token). Server validates the signature, expiry, and claims on each request.

**Q10: What is the difference between authentication and authorization?**
**A:** Authentication verifies identity (who are you?). Authorization verifies permissions (what can you do?).

**Q11: What is CORS? Why is it needed?**
**A:** Cross-Origin Resource Sharing allows APIs to accept requests from different origins. Browsers block cross-origin requests by default for security. The server explicitly allows specific origins via response headers.

**Q12: How does CORS preflight work?**
**A:** For non-simple requests, the browser sends an `OPTIONS` request with `Origin`, `Access-Control-Request-Method`, and `Access-Control-Request-Headers`. The server responds with allowed origins, methods, and headers.

**Q13: What is the difference between IActionResult and ActionResult\<T\>?**
**A:** `ActionResult<T>` is a generic type that enables Swagger to infer the success response type automatically. `IActionResult` is untyped and requires explicit `[ProducesResponseType]` attributes.

**Q14: Explain the filter execution order in ASP.NET Core.**
**A:** Authorization -> Resource -> Action -> Exception -> Result. Each has OnExecuting and OnExecuted phases.

**Q15: What is model binding in ASP.NET Core?**
**A:** The process of converting HTTP request data (body, query, route, headers, form) into .NET objects used as action method parameters.

**Q16: What are the binding source attributes?**
**A:** `[FromBody]`, `[FromQuery]`, `[FromRoute]`, `[FromHeader]`, `[FromForm]`, `[FromServices]`.

**Q17: What is the difference between attribute routing and conventional routing?**
**A:** Attribute routing defines routes on controllers/actions using attributes (`[Route]`, `[HttpGet]`). Conventional routing defines routes centrally in Program.cs. Attribute routing is required for APIs with `[ApiController]`.

**Q18: How do you handle API versioning in ASP.NET Core?**
**A:** Using the `Asp.Versioning.Http` NuGet package. Configure `ApiVersionReader` for URL segment, query string, or header versioning. Decorate controllers with `[ApiVersion]`.

**Q19: What is HATEOAS?**
**A:** Hypermedia as the Engine of Application State. API responses include links to related resources and available actions. Represents the highest level of REST maturity (Level 3).

**Q20: What is the Richardson Maturity Model?**
**A:** Level 0 (single URI, single verb), Level 1 (multiple URIs/resources), Level 2 (proper HTTP verbs and status codes), Level 3 (HATEOAS).

**Q21: How does response caching differ from output caching?**
**A:** Response caching relies on HTTP cache headers and can be used by clients, proxies, and server. Output caching (.NET 7+) is server-only, gives full control, and supports programmatic invalidation.

**Q22: What is GraphQL?**
**A:** A query language for APIs that lets clients specify exactly what data they need. Uses a single endpoint and a strongly typed schema.

**Q23: What is the N+1 problem in GraphQL?**
**A:** When fetching a list of N items and each item requires a separate database query for a related entity, resulting in N+1 total queries. Solved by the DataLoader pattern.

**Q24: What is a DataLoader?**
**A:** A batching and caching mechanism that collects multiple individual data requests and executes them as a single batch operation.

**Q25: What is the difference between schema-first and code-first in GraphQL?**
**A:** Schema-first writes SDL files first, then implements resolvers. Code-first writes C# classes and generates the schema from code. HotChocolate recommends code-first.

**Q26: What is an idempotency key?**
**A:** A unique client-generated key sent with POST requests to ensure the operation is only performed once, even if the request is retried.

**Q27: How does rate limiting work in ASP.NET Core?**
**A:** .NET 7+ includes built-in middleware with fixed window, sliding window, token bucket, and concurrency limiter algorithms. Applied globally or per-endpoint using `[EnableRateLimiting]`.

**Q28: What is the difference between role-based and claims-based authorization?**
**A:** Role-based uses broad categories (Admin, User). Claims-based uses key-value pairs (Permission:EditProducts) for fine-grained control. Claims are more flexible.

**Q29: Why do JWT APIs not need CSRF protection?**
**A:** CSRF exploits automatic cookie inclusion by browsers. Bearer tokens are manually added to the Authorization header and are not automatically sent, making APIs immune to CSRF.

**Q30: What is a GraphQL subscription?**
**A:** A long-lived operation that pushes real-time data from server to client over WebSocket when an event occurs.

**Q31: What is IAsyncEnumerable and why is it useful for APIs?**
**A:** An async enumerable that yields items one at a time. Useful for streaming large datasets without buffering the entire collection in memory. Reduces memory usage and time-to-first-byte.

**Q32: What is the difference between GraphQL queries and mutations?**
**A:** Queries are read operations (analogous to GET). Mutations are write operations (analogous to POST/PUT/DELETE). Mutations execute sequentially; queries can execute in parallel.

**Q33: How do you handle file uploads in ASP.NET Core?**
**A:** Use `IFormFile` for small files (buffered in memory). For large files, use streaming with `MultipartReader` to avoid memory pressure. Configure request size limits.

**Q34: What is endpoint routing in ASP.NET Core?**
**A:** A two-phase system. `UseRouting()` matches the request to an endpoint. `UseEndpoints()` (or MapControllers/MapGet) executes it. Middleware between them can inspect the matched endpoint.

**Q35: What is the purpose of the Produces and Consumes attributes?**
**A:** `[Produces]` declares the response media types. `[Consumes]` declares the accepted request media types. They help with content negotiation and API documentation.

**Q36: How do you implement global exception handling?**
**A:** Use `IExceptionHandler` (.NET 8+) or `UseExceptionHandler` middleware. Map exceptions to ProblemDetails responses. Never expose stack traces in production.

**Q37: What is query complexity analysis in GraphQL?**
**A:** Assigning a cost to each field and limiting total query complexity to prevent expensive or malicious queries from overloading the server.

**Q38: What are persisted queries in GraphQL?**
**A:** Pre-registered queries stored on the server. Clients send only the query hash. Reduces payload size and prevents arbitrary queries (security benefit).

**Q39: What is schema stitching vs federation?**
**A:** Schema stitching merges multiple schemas at the gateway level. Federation lets each service own its part of the schema and extend types from other services. Federation is more scalable.

**Q40: How does optimistic concurrency work with ETags?**
**A:** Client sends `If-Match` header with the ETag from the last read. Server checks if the resource's current ETag matches. If yes, update proceeds. If no, returns `412 Precondition Failed`.

---

## 2. 20 Tricky Scenario-Based API Questions

**S1: A client sends GET /api/products/123 but the product exists and the user is not authorized to view it. Should you return 403 or 404?**
**A:** It depends on security requirements. Returning `404` hides the existence of the resource (information hiding). Returning `403` reveals it exists but denies access. For public APIs, 404 is often preferred to prevent enumeration attacks. For internal APIs, 403 is more transparent.

**S2: You have a REST endpoint that needs to trigger a complex business operation (e.g., "approve order"). How do you design this RESTfully?**
**A:** Use a sub-resource or state change pattern. `PATCH /api/orders/123` with body `{ "status": "approved" }`. Or create an "approval" sub-resource: `POST /api/orders/123/approvals`. Avoid RPC-style `POST /api/approveOrder`.

**S3: Your GraphQL API fetches data from 3 different databases and 2 external APIs. A client query touches all 5. How do you handle errors?**
**A:** GraphQL supports partial results. Return data for fields that succeeded and errors for fields that failed. Each resolver handles its own errors independently. Use the errors array to report field-level failures while returning available data.

**S4: A mobile client sends a GraphQL query requesting 15 levels of nesting. How do you protect the server?**
**A:** Implement depth limiting (reject queries beyond a max depth, e.g., 10). Add complexity analysis to assign costs to fields and limit total complexity. Use persisted queries to whitelist allowed queries. Disable introspection in production.

**S5: Your POST /api/orders endpoint is called twice due to a network retry. Two orders are created. How do you prevent this?**
**A:** Implement idempotency keys. The client generates a unique key and sends it in a header (`Idempotency-Key`). The server checks if this key was already processed. If yes, return the cached response. Store idempotency keys with responses in a database or cache.

**S6: You need to return a list of 100,000 products from an API. How do you handle this?**
**A:** Never return all at once. Implement pagination (cursor-based for best performance). Use `IAsyncEnumerable` for streaming. Apply response compression. Allow clients to specify field selection. Consider using GraphQL with pagination arguments.

**S7: A client calls PUT /api/products/123 with a partial body (missing some fields). What happens?**
**A:** PUT semantics require a complete resource representation. Missing fields should be set to null/default since PUT is a full replacement. If the client wants partial updates, they should use PATCH instead. This is a common API design mistake.

**S8: Your API returns 200 for all responses and includes a success field in the body. Is this correct?**
**A:** No. This violates REST principles. HTTP status codes should indicate the outcome. Intermediaries (proxies, CDNs, monitoring tools) rely on status codes. A 200 with `{ "success": false }` confuses clients and breaks HTTP semantics.

**S9: Two users simultaneously update the same product. User B's update overwrites User A's changes. How do you solve this?**
**A:** Implement optimistic concurrency with ETags. Each GET returns an ETag. PUT/PATCH requires `If-Match` with the ETag. If the resource changed between read and write, return `412 Precondition Failed`. The client can refresh and retry. In EF Core, use `[ConcurrencyCheck]` or RowVersion.

**S10: A GraphQL mutation creates an order and needs to return the created order with all its related data. How do you handle this efficiently?**
**A:** The mutation resolver creates the order and returns the order entity. Subsequent field resolvers fetch related data as needed. Use DataLoaders to batch any related data fetches. The client's query after the mutation determines what data is resolved.

**S11: Your API serves both web and mobile clients. The web needs 20 fields, the mobile needs 5. How do you handle this with REST?**
**A:** Options: (1) Sparse fieldsets using `$select` query parameter. (2) Different endpoints for different clients. (3) Consider GraphQL for this exact use case. (4) Create a BFF (Backend for Frontend) layer. Option 3 or 4 is the cleanest solution.

**S12: You deploy a new API version that changes the response format. Existing clients break. How could this have been prevented?**
**A:** Implement API versioning from day one. Use URL or header versioning. Deploy the new version as `/v2/` while maintaining `/v1/`. Communicate deprecation via Sunset headers and documentation. Provide a migration guide and timeline.

**S13: A client sends Accept: application/xml but your API only supports JSON. What should happen?**
**A:** If `RespectBrowserAcceptHeader` is true and `ReturnHttpNotAcceptable` is true, the API should return `406 Not Acceptable`. Otherwise, it falls back to JSON. The correct behavior is 406 to be honest about capabilities.

**S14: Your GraphQL endpoint is receiving queries that take 30 seconds to resolve. How do you investigate and fix this?**
**A:** (1) Enable query logging to identify slow queries. (2) Check for N+1 problems (add DataLoaders). (3) Analyze complexity scores. (4) Check database query plans for slow resolvers. (5) Add field-level timing instrumentation. (6) Implement query timeout. (7) Consider persisted queries to control allowed queries.

**S15: You need to design an API that handles both synchronous and asynchronous operations (e.g., instant order vs. order requiring manual approval). How?**
**A:** For synchronous: `POST /api/orders` returns `201` with the created order. For asynchronous: `POST /api/orders` returns `202 Accepted` with a `Location` header pointing to a status endpoint (`GET /api/orders/123/status`). The client polls the status endpoint until the operation completes.

**S16: Your API needs to support both JSON and CSV responses for the same data. How?**
**A:** Implement a custom OutputFormatter for CSV. Register it in the pipeline. Clients use `Accept: text/csv` for CSV or `Accept: application/json` for JSON. Content negotiation handles the rest. Use the `[Produces]` attribute to document supported formats.

**S17: A GraphQL client sends an introspection query to discover your entire API schema. Is this a security concern?**
**A:** Yes. Introspection reveals all types, fields, queries, and mutations. In production, disable introspection to prevent schema discovery. Use persisted queries in production. Only enable introspection in development environments.

**S18: You have a REST API that returns a paginated list. The total count query is slow (SELECT COUNT(*) on a large table). How do you handle this?**
**A:** (1) Make `totalCount` optional (only return it if the client requests it via a query parameter). (2) Cache the total count with a short TTL. (3) Use an estimated count. (4) Switch to cursor-based pagination where total count is not needed. (5) Use a `hasNextPage` boolean instead of exact total.

**S19: Your API needs to handle a request that creates a user AND their address in a single call. How do you design this?**
**A:** `POST /api/users` with a body containing both user and address data as a nested object. The API commits both in a single transaction. If either fails, the entire operation is rolled back. Do NOT require two separate API calls for what should be an atomic operation.

**S20: A consumer of your API is sending 1000 requests per second and degrading service for other users. How do you handle this?**
**A:** Implement rate limiting (fixed window or sliding window). Use the built-in .NET 7+ RateLimiter middleware. Configure per-client limits using API keys or IP addresses. Return `429 Too Many Requests` with a `Retry-After` header. Consider using a distributed rate limiter (Redis) for multi-instance deployments.

---

## 3. 15 Advanced Deep-Dive Questions (Final Round)

**D1: Explain the complete lifecycle of an HTTP request in ASP.NET Core from Kestrel to the response.**
**A:**
1.  **Kestrel** receives the TCP connection and parses the HTTP request.
2.  `HttpContext` is created.
3.  The request enters the **middleware pipeline** (each middleware calls `next()` or short-circuits).
4.  `UseRouting()` middleware matches the endpoint and stores it in HttpContext.
5.  Middleware between routing and endpoint execution run (Auth, CORS, etc.).
6.  The endpoint middleware executes the matched RequestDelegate.
7.  **For controllers:** the MVC middleware enters. Action selection occurs based on the route. Model binding extracts parameters. Filters execute (Authorization, Resource, Action). The action method runs. The result (`IActionResult`) executes, serializing the response. Result filters run.
8.  The response flows back up through the middleware pipeline.
9.  Kestrel sends the response bytes over the network.
10. Logging, diagnostics, and cleanup occur.

**D2: How does System.Text.Json differ from Newtonsoft.Json in ASP.NET Core APIs, and when would you choose one over the other?**
**A:**
*   **System.Text.Json (default since .NET Core 3.0):** Higher performance, lower allocations, uses `Utf8JsonReader`/`Utf8JsonWriter` for streaming parsing.
    *   **Limitations:** Handling of complex scenarios has improved but differs from Newtonsoft. `JObject` equivalent is `JsonNode` (from .NET 6).
*   **Newtonsoft.Json:** More features (LINQ-to-JSON, JsonPath, contract resolvers, extensive customization), better handling of complex scenarios, broader type support.
*   **Recommendation:** Choose Newtonsoft when you need complex custom serialization, JSON Patch support, or are migrating. Choose System.Text.Json for new projects, performance-critical scenarios, or simple serialization needs.

**D3: How does the ASP.NET Core DI container handle scoped services in the context of GraphQL resolvers that might execute in parallel?**
**A:** HotChocolate creates a single service scope per GraphQL request. Within that request, resolvers may execute in parallel. This means scoped services like `DbContext` are shared across parallel resolvers within the same request. This is problematic because `DbContext` is **NOT** thread-safe.
*   **Solutions:**
    1. Use `IDbContextFactory<T>` to create separate DbContext instances per resolver.
    2. Use HotChocolate's `RegisterDbContext<T>(DbContextKind.Pooled)` which uses DbContext pooling and provides a separate instance per resolver.
    3. Use DataLoaders to serialize database access.
*   **Key Insight:** "Scoped per request" in GraphQL does not mean "one at a time" like in REST.

**D4: Explain how minimal APIs in .NET 7+ implement filters and how they differ from MVC filters.**
**A:** Minimal API filters implement the `IEndpointFilter` interface with a single `InvokeAsync` method. They form a pipeline around the endpoint handler.
*   **Key differences:**
    1.  Simpler (single interface vs multiple: IActionFilter, IExceptionFilter, etc.).
    2.  No separate phases (OnExecuting/OnExecuted). Code before `await next()` runs before, code after runs after.
    3.  Applied via `.AddEndpointFilter<T>()`.
    4.  No rich MVC context (no ModelState, no ActionDescriptor). Focus is on the specific endpoint context.

**D5: You need to implement a REST API that supports both JSON Merge Patch (RFC 7386) and JSON Patch (RFC 6902). Explain the differences and implementation approach.**
**A:**
*   **JSON Patch (RFC 6902):** An array of operations (`add`, `remove`, `replace`, `move`, `copy`, `test`).
    *   Content-Type: `application/json-patch+json`.
    *   ASP.NET Core: Use `JsonPatchDocument<T>` (requires Newtonsoft.Json).
    *   Example: `[{ "op": "replace", "path": "/name", "value": "New Name" }]`.
*   **JSON Merge Patch (RFC 7386):** A partial JSON document where sent fields replace existing fields, and null removes a field.
    *   Content-Type: `application/merge-patch+json`.
    *   ASP.NET Core: No built-in support. Implement manually using `JsonElement` or a DTO with nullable properties. Distinguish between "not sent" and "sent as null".
    *   Example: `{ "name": "New Name", "description": null }`.

**D6: How does HotChocolate's execution engine plan and optimize query execution?**
**A:**
1.  **Parsing:** Query string -> Abstract Syntax Tree (AST). Parsed docs are cached.
2.  **Validation:** AST validated against schema.
3.  **Operation compilation:** Optimized execution plan determines resolver order, parallelization, and pre-computes selection sets.
4.  **Execution:** Engine traverses the plan. Root fields resolved first. Independent sibling fields execute in parallel (`Task.WhenAll`). DataLoaders batch requests.
5.  **Completion:** Results assembled into final JSON.
6.  **Pipeline:** Uses expression trees and compiled delegates to avoid runtime reflection.

**D7: Explain the security implications of GraphQL introspection and how to properly secure a GraphQL API in production.**
**A:** Introspection reveals the complete API structure (types, fields, arguments), giving attackers a blueprint.
*   **Mitigation:** `AllowIntrospection(false)` in production.
*   **Comprehensive Strategy:**
    1.  Persisted queries (whitelist allowed queries).
    2.  Complexity analysis (resource exhaustion prevention).
    3.  Depth limiting.
    4.  Rate limiting.
    5.  Field-level authorization.
    6.  Input validation.
    7.  Error masking.

**D8: How would you implement API versioning in a GraphQL API? Is it even necessary?**
**A:** Official stance: not needed because the schema evolves continuously.
*   **In practice:**
    1.  Use `@deprecated` directive with a reason: `descriptor.Field(x => x.OldField).Deprecated("Use newField")`.
    2.  Add new fields alongside old ones.
    3.  Monitor method usage to know when old fields are unused.
    4.  Only then remove them.
    5.  Breaking changes are rare; prefer evolution over versioning.

**D9: Explain how output caching in .NET 7+ differs from response caching and distributed caching, and when you would use each for APIs.**
**A:**
*   **Response Caching:** HTTP-based headers (`Cache-Control`). Used by client/proxy/server. Limited control. Good for public GETs.
*   **Output Caching (.NET 7+):** Server-side only. Ignores client headers. Full control (tag invalidation). Can cache authenticated responses. Stored in-memory/Redis. Good for expensive API computations.
*   **Distributed Caching (IDistributedCache):** Key-value store for arbitrary data (not HTTP responses). Used within business logic.
*   **Usage:** Output cache for endpoint optimization, Distributed cache for data granularity.

**D10: How would you design an API that needs to handle both real-time updates and traditional request-response patterns?**
**A:**
1.  **REST** endpoints for CRUD (request-response).
2.  **SSE** for one-way server-to-client push (`text/event-stream`).
3.  **WebSocket/SignalR** for bidirectional.
4.  **GraphQL Subscriptions** for real-time over WebSocket.
*   **Implementation:** Mutations publish events (e.g., via SignalR hub or GraphQL event sender). Connected clients receive the push.

**D11: Explain the internals of ASP.NET Core endpoint routing and how route matching priority works for ambiguous routes.**
**A:** Uses a **Directed Acyclic Word Graph (DAWG)**.
*   **Priority:**
    1.  Literal segments (`/api/products`).
    2.  Constrained parameters (`{id:int}`).
    3.  Unconstrained parameters (`{id}`).
    4.  Catch-all parameters (`{**slug}`).
*   **Ambiguity:** Throws `AmbiguousMatchException`.
*   Matching is O(path length), highly efficient.

**D12: How do you handle batch operations in a REST API? Compare different approaches.**
**A:**
1.  **Bulk endpoint:** `POST /api/products/bulk` (Array body). Simple, one resource type.
2.  **Batch endpoint:** `POST /api/$batch` (Array of operation objects: method, url, body). Complex, flexible errors.
3.  **Collection-level PUT/PATCH:** Replace or update list.
*   **Trade-offs:** Error handling (all-or-nothing vs. partial success). GraphQL handles this natively via multiple mutations in one request.

**D13: Explain how ASP.NET Core handles request body deserialization with System.Text.Json, including error handling and customization.**
**A:**
1.  Input formatter reads body stream.
2.  `JsonSerializer.DeserializeAsync` reads tokens via `Utf8JsonReader`.
3.  Maps properties using `JsonTypeInfo` metadata and `JsonNamingPolicy`.
4.  **Error:** Malformed/type mismatch → 400 Bad Request (ProblemDetails).
5.  **Customization:** `.AddJsonOptions()` for case sensitivity, enums, etc. Custom `JsonConverter<T>` for specific types.

**D14: How would you implement a multi-tenant REST API where each tenant has isolated data, and tenant identification happens via API headers or subdomains?**
**A:**
1.  **Tenant Resolution:** Middleware extracts ID from Header/Subdomain/JWT. Stores in `ITenantProvider`.
2.  **Data Isolation:** EF Core Global Query Filters: `HasQueryFilter(p => p.TenantId == tenantId)`.
3.  **Security:** Validate user access to the claimed tenant.
4.  **Performance:** Tenant-specific connection strings (Db-per-tenant) or `TenantId` column (Shared-Db).

**D15: Explain how you would implement request/response logging for an API without impacting performance or leaking sensitive data.**
**A:**
1.  `EnableBuffering()` to read/reset request body.
2.  Swap `Response.Body` with `MemoryStream` to capture, then copy back.
3.  **Sanitize:** Redact auth headers, PII, secrets.
4.  **Async Logging:** Log to background channel (`Channel<T>`), flush periodically. Never blocking I/O on request path.
5.  **Limits:** Cap body capture (e.g., 4KB) to avoid large payloads.
6.  **Structured:** Use structured logging with correlation IDs.

---

*End of Section 7 — Rapid Revision*
