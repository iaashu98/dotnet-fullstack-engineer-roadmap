# Section 1: REST API Fundamentals

> **Part A** — REST APIs in ASP.NET Core Interview Guide  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

1. [What Is REST?](#1-what-is-rest)
2. [REST Constraints](#2-rest-constraints)
3. [REST vs RPC](#3-rest-vs-rpc)
4. [HTTP Methods](#4-http-methods)
5. [Idempotency](#5-idempotency)
6. [Safe vs Unsafe Methods](#6-safe-vs-unsafe-methods)
7. [Status Codes](#7-status-codes)
8. [Content Negotiation](#8-content-negotiation)
9. [Media Types](#9-media-types)
10. [Versioning Strategies](#10-versioning-strategies)
11. [HATEOAS](#11-hateoas)

---

## 1. What Is REST?

**REST** (Representational State Transfer) is an architectural style defined by Roy Fielding in his 2000 doctoral dissertation. It is **not a protocol** or standard but a set of constraints for designing networked applications.

### In .NET Context
ASP.NET Core provides first-class support for building RESTful APIs through both **Controller-based APIs** and **Minimal APIs**. The framework's middleware pipeline, endpoint routing, and content negotiation features are designed around REST principles.

### How It Works Internally
When a request hits an ASP.NET Core application, the **Kestrel** web server receives it, passes it through the middleware pipeline, and the endpoint routing system matches it to a specific action method or endpoint delegate. The framework handles serialization/deserialization of resources (typically JSON via `System.Text.Json` or `Newtonsoft.Json`), maps HTTP verbs to operations, and returns appropriate status codes.

### Real-World Usage
Nearly all modern web and mobile backends expose REST APIs. In .NET, you would typically create a Web API project, define controllers or minimal API endpoints, and expose resources like `/api/customers`, `/api/orders`, etc.

### Common Follow-Up Questions
- **Is REST the same as HTTP?** No. REST is an architectural style; HTTP is a protocol commonly used to implement REST.
- **Can REST work over protocols other than HTTP?** Theoretically yes, but HTTP is the standard.

### Common Mistakes
- Confusing REST with CRUD. REST is an architectural style with constraints, not just database operations over HTTP.
- Calling any HTTP API "RESTful" even when it violates REST constraints.

---

## 2. REST Constraints

The six REST constraints are:

### 1. Client-Server Separation
The client and server are independent. The client does not need to know about data storage, and the server does not need to know about the UI.

### 2. Statelessness
Each request from the client must contain **all** information needed to process it. The server does not store session state between requests.
*   **In .NET:** ASP.NET Core APIs are stateless by default. Authentication is typically handled via JWT tokens sent with each request rather than server-side sessions.

### 3. Cacheability
Responses must define themselves as cacheable or non-cacheable. In ASP.NET Core, this is done through `Cache-Control` headers, `ETag`, and the Response Caching or Output Caching middleware.

### 4. Uniform Interface
This is the central constraint and is broken into four sub-constraints:
- Resource identification through URIs
- Resource manipulation through representations
- Self-descriptive messages
- HATEOAS (Hypermedia as the Engine of Application State)

### 5. Layered System
The client cannot tell whether it is connected directly to the end server or an intermediary (load balancer, API gateway, CDN).

### 6. Code on Demand (Optional)
The server can extend client functionality by transferring executable code (e.g., JavaScript).

### Performance Implications
Statelessness means every request carries authentication overhead (token validation). Cacheability, when properly implemented, significantly reduces server load. ASP.NET Core's **Output Caching** in .NET 7+ provides server-side response caching without requiring a distributed cache.

### Common Mistakes
- Storing session state on the server for API clients.
- Not implementing proper cache headers, leading to unnecessary load.
- Ignoring the Uniform Interface constraint by designing RPC-style endpoints.

---

## 3. REST vs RPC

**REST** is resource-oriented: endpoints represent resources (nouns), and HTTP verbs represent actions.
```http
GET    /api/orders/123
POST   /api/orders
DELETE /api/orders/123
```

**RPC** is action-oriented: endpoints represent operations (verbs).
```http
POST /api/getOrder        (body: { id: 123 })
POST /api/createOrder     (body: { ... })
POST /api/deleteOrder     (body: { id: 123 })
```

### In .NET Context
ASP.NET Core naturally supports REST through attribute routing (`[HttpGet]`, `[HttpPost]`, etc.). However, it is common to see developers creating RPC-style APIs in ASP.NET Core by using only POST methods with action-name URLs.

**gRPC** (Google RPC) is also supported in ASP.NET Core for inter-service communication and uses HTTP/2 with Protocol Buffers. It is a different paradigm from REST.

### When to Use Which
- **REST:** Public-facing APIs, mobile app backends, CRUD-heavy applications.
- **RPC/gRPC:** Internal service-to-service communication, performance-critical scenarios, streaming.

### Common Mistakes
- Creating endpoints like `POST /api/GetAllUsers`. This is RPC disguised as REST.
- Using verbs in REST URIs (`POST /api/createUser` instead of `POST /api/users`).

---

## 4. HTTP Methods

| Method | Purpose | Idempotent? | Safe? |
| :--- | :--- | :---: | :---: |
| **GET** | Retrieves a resource or collection. Must be safe (no side effects). | ✅ | ✅ |
| **POST** | Creates a new resource. Not idempotent. | ❌ | ❌ |
| **PUT** | Replaces an entire resource. Idempotent. | ✅ | ❌ |
| **PATCH** | Partially updates a resource. | ⚠️ | ❌ |
| **DELETE** | Removes a resource. Idempotent. | ✅ | ❌ |
| **HEAD** | Identical to GET but returns no body. | ✅ | ✅ |
| **OPTIONS** | Returns allowed methods. Used for CORS. | ✅ | ✅ |

### Implementation in ASP.NET Core
- **GET:** `[HttpGet]`. Returns 200 OK or 404 Not Found.
- **POST:** `[HttpPost]`. Returns 201 Created with `Location` header. Use `CreatedAtAction()` or `CreatedAtRoute()`.
- **PUT:** `[HttpPut("{id}")]`. Returns 200 OK or 204 No Content. Client sends complete resource.
- **PATCH:** `[HttpPatch]`. Uses `JsonPatchDocument<T>` (RFC 6902) or nullable DTO.
- **DELETE:** `[HttpDelete("{id}")]`. Returns 204 No Content.

---

## 5. Idempotency

An operation is **idempotent** if performing it multiple times produces the same result as performing it once.

### Why It Matters
In unreliable networks, clients may retry requests. If POST is retried, it could create duplicate resources. This is why **idempotency keys** are used in practice.

### Implementation in .NET
For POST endpoints that need idempotency, implement an **Idempotency Key** pattern:
1.  Client sends a unique key in a header (e.g., `Idempotency-Key`).
2.  Server checks if this key was already processed.
3.  If yes, return the cached response.
4.  If no, process the request and cache the result.

### Common Mistakes
- Assuming PATCH is always idempotent. It depends on the operations defined.
- Not implementing idempotency for payment or critical POST operations.
- Confusing idempotent with safe. DELETE is idempotent but not safe (it changes state).

---

## 6. Safe vs Unsafe Methods

**Safe methods** do not modify server state: GET, HEAD, OPTIONS.
**Unsafe methods** may modify server state: POST, PUT, PATCH, DELETE.

### This distinction matters for:
1.  **Caching:** Only safe methods should be cached by intermediaries.
2.  **Crawlers/bots:** They should only invoke safe methods.
3.  **Retry logic:** Safe methods can be freely retried.

### Common Mistakes
- Using GET to trigger side effects (e.g., `GET /api/orders/123/approve`).
- Exposing DELETE operations without proper authorization.

---

## 7. Status Codes

### 2xx Success
*   **200 OK:** Request succeeded.
*   **201 Created:** Resource created. Must include `Location` header.
*   **202 Accepted:** Request accepted for async processing (queued).
*   **204 No Content:** Success with no response body (DELETE, PUT).

### 3xx Redirection
*   **301 Moved Permanently:** Resource has a new permanent URI.
*   **304 Not Modified:** Used with conditional requests (`ETag`). Use cached version.

### 4xx Client Errors
*   **400 Bad Request:** Malformed request or validation failure.
*   **401 Unauthorized:** Authentication required or failed.
*   **403 Forbidden:** Authenticated but not authorized.
*   **404 Not Found:** Resource does not exist.
*   **405 Method Not Allowed:** HTTP method not supported.
*   **409 Conflict:** Concurrency conflict or duplicate creation.
*   **415 Unsupported Media Type:** Content-Type not supported.
*   **422 Unprocessable Entity:** Semantically invalid request (logical error).
*   **429 Too Many Requests:** Rate limit exceeded. Include `Retry-After`.

### 5xx Server Errors
*   **500 Internal Server Error:** Unhandled server error. **Never** expose stack traces in production.
*   **502 Bad Gateway:** Upstream service returned invalid response.
*   **503 Service Unavailable:** Server overloaded. Include `Retry-After`.
*   **504 Gateway Timeout:** Upstream service timed out.

### Common Mistakes
- Returning 200 for everything and embedding error codes in the body.
- Returning 500 for client errors.
- Not using 201 with Location header for POST creation.
- Using 404 when 403 is appropriate (or vice versa for security).

---

## 8. Content Negotiation

Process by which the server selects the best representation based on the Client's `Accept` header.

### Configuration in ASP.NET Core
```csharp
builder.Services.AddControllers(options =>
{
    options.RespectBrowserAcceptHeader = true;
    options.ReturnHttpNotAcceptable = true;  // Returns 406 if no formatter matches
})
.AddXmlDataContractSerializerFormatters();
```
By default, ASP.NET Core includes only the JSON formatter. You must explicitly add XML or other formatters.

### Custom Formatters
You can create custom formatters by implementing `InputFormatter` (request) or `OutputFormatter` (response). Example: CSV, Protobuf, VCard.

### Common Mistakes
- Not setting `ReturnHttpNotAcceptable = true`, causing fallback to JSON even if the client explicitly requested XML.
- Ignoring content negotiation entirely and hardcoding JSON responses.

---

## 9. Media Types

*   `application/json`: Standard REST.
*   `application/xml`: Legacy.
*   `application/problem+json`: RFC 7807 (Standard Error Response).
*   `application/json-patch+json`: JSON Patch.
*   `multipart/form-data`: File uploads.
*   `application/vnd.mycompany.v1+json`: Custom (Versioning).

In ASP.NET Core, use `[Consumes]` and `[Produces]` attributes to enforce media types.

---

## 10. Versioning Strategies

| Strategy | Example | Pros | Cons |
| :--- | :--- | :--- | :--- |
| **URL Path** | `/api/v1/products` | Simple, explicit. | Violates "Resource Identification". |
| **Query String** | `?api-version=1.0` | Clean URI. | Easy to forget. |
| **Header** | `X-Api-Version: 1.0` | Clean URI, correct HTTP usage. | Not visible in URL. |
| **Media Type** | `Accept: .../v1+json` | Most RESTful. | Complex. |

### Implementation
Use **Asp.Versioning.Http** (formerly `Microsoft.AspNetCore.Mvc.Versioning`):
```csharp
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
```

### Common Mistakes
- Not versioning from day one.
- Breaking changes without version increment.
- Mixing strategies inconsistently.

---

## 11. HATEOAS

**HATEOAS** (Hypermedia as the Engine of Application State) means API responses include links to related actions.

### Example Response
```json
{
  "id": 123,
  "name": "Widget",
  "links": [
    { "rel": "self",   "href": "/api/products/123", "method": "GET" },
    { "rel": "update", "href": "/api/products/123", "method": "PUT" },
    { "rel": "delete", "href": "/api/products/123", "method": "DELETE" }
  ]
}
```

### Richardson Maturity Model
*   **Level 0:** The Swamp of POX (RPC).
*   **Level 1:** Resources (URIs).
*   **Level 2:** Verbs + Status Codes (Most APIs are here).
*   **Level 3:** Hypermedia Controls (HATEOAS).

### Value
HATEOAS allows the server to guide the client state transitions without hardcoding logic on the client. **In practice**, it is complex to implement and Level 3 is rare in commercial APIs.

---

*End of Section 1 — REST API Fundamentals*
