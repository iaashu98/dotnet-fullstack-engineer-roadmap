# Section 6: REST vs GraphQL — Senior-Level Comparison

> **Part F** — REST APIs in ASP.NET Core Interview Guide  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

1. [When to Use REST](#1-when-to-use-rest)
2. [When to Use GraphQL](#2-when-to-use-graphql)
3. [Performance Trade-Offs](#3-performance-trade-offs)
4. [Caching Differences](#4-caching-differences)
5. [Over-Fetching vs Under-Fetching](#5-over-fetching-vs-under-fetching)
6. [Versioning Differences](#6-versioning-differences)
7. [Security Considerations](#7-security-considerations)
8. [Tooling Maturity in .NET Ecosystem](#8-tooling-maturity-in-net-ecosystem)
9. [Operational Complexity Comparison](#9-operational-complexity-comparison)
10. [Scenario-Based Decision-Making Questions](#10-scenario-based-decision-making-questions)

---

## 1. When to Use REST

### Choose REST when:
-   Your API has a **well-defined, stable resource model** (CRUD-heavy).
-   You need **HTTP caching** (CDN, browser caching, proxy caching). REST's GET requests are inherently cacheable.
-   Your API is **public-facing** and needs to follow industry standards widely understood by third-party developers.
-   You have **simple, predictable data access patterns** where each endpoint returns a fixed shape.
-   Your organization has strong REST expertise and established patterns.
-   You require **strict performance SLAs**, as REST's overhead is lower per request.
-   **File uploads and downloads** are a primary use case (native HTTP support).
-   You need a mature tooling ecosystem (Swagger, API management platforms, testing tools).

### Real Example
A **payment processing API** where each endpoint (create charge, refund, list transactions) has a well-defined request/response contract and needs full HTTP caching support.

---

## 2. When to Use GraphQL

### Choose GraphQL when:
-   **Multiple clients** (web, mobile, IoT) need different data shapes from the same backend.
-   You are experiencing severe **over-fetching or under-fetching** with REST.
-   Your data model is **highly relational** with deep graphs (products -> categories -> subcategories -> tags -> reviews).
-   You need **rapid frontend iteration** without backend changes (new fields can be added without new endpoints).
-   You want a **single endpoint** that reduces the number of HTTP round trips (crucial for mobile on slow networks).
-   You are building a **Backend-for-Frontend (BFF)** or API aggregation layer.
-   Your API evolution needs to be **seamless without versioning**.

### Real Example
A **social media feed** where the desktop app shows user + posts + comments + reactions, the mobile app shows user + posts (no reactions), and a widget shows only post count. GraphQL lets each client query exactly what it needs.

---

## 3. Performance Trade-Offs

### REST Performance Advantages
-   **Native HTTP caching** reduces server load.
-   **Simpler execution:** no query parsing, validation, or complexity analysis.
-   **Predictable memory usage** per endpoint.
-   Status codes enable fast-path responses (**304 Not Modified**).

### GraphQL Performance Advantages
-   **Single request** for complex data graphs (fewer round trips).
-   **No over-fetching** reduces bandwidth.
-   Field-level resolution enables **selective projection** (only query needed columns from database).

### GraphQL Performance Challenges
-   Query parsing and validation add overhead.
-   Complex queries can cause expensive joins and **N+1 problems**.
-   Without **DataLoaders**, performance can be significantly worse than REST.
-   Complexity analysis and depth limiting add CPU overhead.
-   JSON response serialization can be slower for dynamic response shapes.

### Benchmark Insight
For simple CRUD operations, REST is marginally faster. For complex nested queries that would require multiple REST calls, GraphQL is faster overall due to eliminated round trips.

---

## 4. Caching Differences

### REST Caching
-   Uses HTTP caching natively (`Cache-Control`, `ETag`, `Expires`, `Last-Modified`).
-   **CDNs** can cache GET responses without any application changes.
-   Browser and proxy caching work automatically.
-   Each endpoint has its own cache key (URL + headers).
-   Invalidation is straightforward: clear the cache for the specific URL.

### GraphQL Caching
-   HTTP caching does not work natively since all requests are **POST** to `/graphql`.
-   **Workarounds:**
    1.  Use GET requests with **persisted queries** (query hash in URL).
    2.  Application-level caching (Redis, in-memory).
    3.  Response-level caching using `@cacheControl` directives.
    4.  Field-level caching using DataLoader per-request cache.
    5.  Normalized cache on the client (Apollo Client, Relay).
-   Cache invalidation is more complex because a single query may touch many resources.

### Interview Takeaway
This is one of the **strongest arguments for REST**. If caching is critical (high-traffic public APIs), REST has a significant advantage.

---

## 5. Over-Fetching vs Under-Fetching

### Over-Fetching (REST Problem)
The API returns **more data** than the client needs.
-   `GET /api/users/1` returns: `id, name, email, address, phone, preferences, avatar, createdAt, updatedAt`
-   Client only needs: `name, email`.
-   **Result:** Wasted bandwidth and serialization time.

### Under-Fetching (REST Problem)
The API does not return enough data, requiring **multiple requests**.
-   Client needs user + their orders + order items.
-   REST requires: `GET /api/users/1`, `GET /api/users/1/orders`, `GET /api/orders/1/items`, `GET /api/orders/2/items`...
-   **Result:** Multiple round trips, high latency.

### GraphQL Solution
```graphql
query {
  user(id: 1) {
    name
    email
    orders {
      id
      total
      items {
        product { name }
        quantity
      }
    }
  }
}
```
**One request. Exact data needed.**

### REST Mitigation Strategies
-   **Sparse fieldsets:** `GET /api/users/1?fields=name,email` (OData supports `$select`).
-   **Compound documents:** Include related resources in a single response (JSON:API spec).
-   **Custom endpoints:** `GET /api/users/1/profile` (curated response for specific use cases).
These approaches add complexity and reduce REST's simplicity advantage.

---

## 6. Versioning Differences

### REST
-   Versioning is necessary because changing a response shape **breaks clients**.
-   **Strategies:** URL path (`/v1/`, `/v2/`), header, query string.
-   Multiple versions must be maintained simultaneously during migration.
-   Deprecation requires communication and migration timelines.

### GraphQL
-   No versioning needed in the traditional sense.
-   Fields can be marked `@deprecated` with a reason.
-   New fields can be added without affecting existing clients.
-   Deprecated fields can remain for backward compatibility until all clients migrate.
-   Schema evolution happens **continuously** rather than in version jumps.

### Interview Discussion Points
-   GraphQL's approach is more flexible but requires **discipline** in schema design.
-   REST versioning provides **clear contracts** but creates maintenance overhead.
-   In practice, GraphQL's evolution model works better for **internal APIs**; REST versioning is more appropriate for **public APIs**.

---

## 7. Security Considerations

### REST Security
-   Standard HTTP security headers apply (CORS, CSP).
-   Rate limiting is straightforward (per endpoint, per HTTP method).
-   Each endpoint can have its own **authorization policy**.
-   Input validation is per-endpoint, well-understood.
-   Request size limits are easy to enforce.

### GraphQL Security Unique Challenges
1.  **Query Complexity Attacks:** Malicious deeply nested or wide queries can overwhelm the server.
    -   *Mitigation:* Complexity analysis, depth limiting, field cost analysis.
2.  **Introspection Exposure:** The `__schema` query reveals the entire API structure.
    -   *Mitigation:* Disable introspection in production.
3.  **Batching Abuse:** Sending arrays of queries in a single request multiplies server load.
    -   *Mitigation:* Limit batch size.
4.  **Authorization Granularity:** Authorization must be implemented **per field**, not per endpoint.
    -   *Mitigation:* Use field-level `[Authorize]` attributes and custom directives.
5.  **Denial of Service:** A single POST endpoint makes traditional WAF rules harder to apply.
    -   *Mitigation:* Persisted queries to whitelist allowed queries.

---

## 8. Tooling Maturity in .NET Ecosystem

### REST Tooling (.NET)
-   **Swagger/OpenAPI:** Mature, well-supported (Swashbuckle, NSwag).
-   **Client generation:** NSwag, OpenAPI Generator, Kiota.
-   **Testing:** Built-in HTTP testing in Visual Studio, Postman, REST Client extension.
-   **API management:** Full support in Azure API Management, AWS API Gateway.
-   **Monitoring:** Application Insights, standard HTTP metrics.
-   **Maturity:** Very high. Battle-tested over decades.

### GraphQL Tooling (.NET)
-   **HotChocolate:** Comprehensive, actively developed, good documentation.
-   **IDE:** Banana Cake Pop (HotChocolate's built-in IDE), GraphQL Playground.
-   **Client generation:** StrawberryShake (HotChocolate client).
-   **Testing:** Hot Chocolate's testing utilities, manual query testing.
-   **API management:** Limited direct support in standard API gateways.
-   **Monitoring:** Requires custom instrumentation or HotChocolate's diagnostic events.
-   **Maturity:** Growing but less mature than REST. HotChocolate is the clear leader in .NET.

---

## 9. Operational Complexity Comparison

### REST
-   **Lower** operational complexity.
-   Standard HTTP monitoring and alerting.
-   CDN integration is straightforward.
-   Load balancing works natively.
-   **Debugging:** HTTP status codes and request/response pairs are easy to trace.
-   **Team onboarding:** Most developers understand REST intuitively.

### GraphQL
-   **Higher** operational complexity.
-   Custom monitoring needed for query performance.
-   CDN integration requires workarounds (persisted queries, GET requests).
-   **Error tracking:** HTTP 200 for all responses makes status-code-based alerting useless.
-   **Debugging:** Partial success responses complicate error tracking.
-   **Team onboarding:** Requires training on schema design, resolvers, DataLoaders.
-   **Schema management:** Must ensure backward compatibility with continuous evolution.

---

## 10. Scenario-Based Decision-Making Questions

### Scenario 1
**You are building a public API for third-party developers to integrate with your payment platform.**
-   **Decision:** **REST**.
-   **Reason:** Third-party developers expect REST. HTTP caching, standard tooling, and versioning provide the stability needed.

### Scenario 2
**Your mobile app team complains that the user profile page requires 5 separate API calls and returns too much unnecessary data.**
-   **Decision:** **GraphQL** (or BFF with GraphQL).
-   **Reason:** The mobile team can query exactly needed data in a single request.

### Scenario 3
**You are building an internal admin dashboard with complex data relationships (users, roles, permissions, audit logs, activities).**
-   **Decision:** **GraphQL**.
-   **Reason:** The admin dashboard has complex, varying data needs. Different views need different data shapes.

### Scenario 4
**You need a high-performance API for a real-time stock ticker with millions of requests per second.**
-   **Decision:** **REST** (or gRPC).
-   **Reason:** Simpler execution path, HTTP caching, and predictable performance. GraphQL's overhead is unnecessary for a fixed data shape.

### Scenario 5
**You are building a content management system where different frontend applications (web, mobile, smart TV) consume the same content differently.**
-   **Decision:** **GraphQL**.
-   **Reason:** Each client can query the content shape it needs without backend changes.

### Scenario 6
**Your team is small (3 developers), building an MVP with a single React frontend.**
-   **Decision:** **REST**.
-   **Reason:** Simplicity first. The overhead of GraphQL is not justified for a single client with a small team. Consider GraphQL later if data requirements become complex.

---

*End of Section 6 — REST vs GraphQL Comparison*
