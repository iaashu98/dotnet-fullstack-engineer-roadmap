# Section 5: GraphQL in .NET

> **Part A** — GraphQL Fundamentals + Implementation  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

1. [What Is GraphQL?](#1-what-is-graphql)
2. [GraphQL vs REST (Deep Comparison)](#2-graphql-vs-rest-deep-comparison)
3. [Schema](#3-schema)
4. [Queries, Mutations, and Subscriptions](#4-queries-mutations-and-subscriptions)
5. [Resolvers](#5-resolvers)
6. [Schema-First vs Code-First](#6-schema-first-vs-code-first)
7. [Setting Up GraphQL Server](#7-setting-up-graphql-server-in-aspnet-core)
8. [Dependency Injection in Resolvers](#8-dependency-injection-in-resolvers)
9. [DataLoader Pattern](#9-dataloader-pattern)
10. [Field Middleware](#10-field-middleware)
11. [Authorization in GraphQL](#11-authorization-in-graphql)
12. [Validation Rules and Error Handling](#12-validation-rules-and-error-handling)
13. [Custom Scalars, Schema Stitching, and Federation](#13-custom-scalars-schema-stitching-and-federation)
14. [Performance and Optimization](#14-performance-and-optimization)

---

## 1. What Is GraphQL?

**Level: Basic**

GraphQL is a query language for APIs and a runtime for executing those queries against your data. Developed by Facebook in 2012, open-sourced in 2015.

### Key Characteristics
-   **Precise fetching:** Client specifies exactly what data it needs (no more, no less).
-   **Single endpoint:** Typically `/graphql` for all operations.
-   **Strongly typed:** Schema defines the contract.
-   **Introspective:** Clients can query the schema itself.

### In .NET Context
Two main libraries:
1.  **HotChocolate (ChilliCream):** Most popular, feature-rich, actively maintained.
2.  **GraphQL.NET (Joe McBride):** Older, more manual control, less abstraction.

### Real-World Usage
-   Mobile apps needing flexible data queries (different screens need different data shapes).
-   API aggregation layers that combine multiple data sources.
-   When clients have varying data requirements and REST would cause over-fetching or under-fetching.

---

## 2. GraphQL vs REST (Deep Comparison)

**Level: Intermediate**

### Data Fetching
-   **REST:** Multiple endpoints, fixed response shapes.
    -   `GET /api/users/1`
    -   `GET /api/users/1/orders`
-   **GraphQL:** Single endpoint, client specifies fields.
    -   `query { user(id: 1) { name email orders { total } } }`

### Over-fetching
-   **REST:** Returns all fields even if client needs only a few.
-   **GraphQL:** Client requests exactly `{ user { name } }`.

### Under-fetching
-   **REST:** A single endpoint may not return related data, requiring N+1 requests.
-   **GraphQL:** Client can request nested related data in a single query.

### Endpoints
-   **REST:** Multiple endpoints (one per resource).
-   **GraphQL:** Single `/graphql` endpoint.

### HTTP Caching
-   **REST:** Excellent. GET requests are natively cached by HTTP infrastructure.
-   **GraphQL:** Difficult. All requests are POST. Requires application-level caching.

### Versioning
-   **REST:** URL/header/query string versioning.
-   **GraphQL:** No versioning needed. Fields can be deprecated and new fields added without breaking clients.

### Error Handling
-   **REST:** HTTP status codes.
-   **GraphQL:** Always returns 200. Errors are in the response body under "errors" array.

### Learning Curve
-   **REST:** Lower. HTTP methods and status codes are well-understood.
-   **GraphQL:** Higher. Requires understanding schema, resolvers, mutations, DataLoader, complexity analysis.

---

## 3. Schema

**Level: Basic**

The GraphQL schema defines the types, queries, mutations, and subscriptions available in the API. It is the contract between client and server.

### Schema Definition Language (SDL)
```graphql
type Product {
  id: ID!
  name: String!
  price: Float!
  category: Category!
  reviews: [Review!]!
}

type Category {
  id: ID!
  name: String!
  products: [Product!]!
}

type Query {
  products: [Product!]!
  product(id: ID!): Product
}

type Mutation {
  createProduct(input: CreateProductInput!): Product!
}
```

### In HotChocolate (Code-First)

**Annotation-Based (Recommended):**
```csharp
public class Query
{
    public IQueryable<Product> GetProducts([Service] AppDbContext context)
        => context.Products;

    public Product? GetProductById([Service] AppDbContext context, int id)
        => context.Products.Find(id);
}
```

### Types
-   **Scalar Types:** `Int`, `Float`, `String`, `Boolean`, `ID`.
-   **Object Types:** Custom types like `Product`, `Category`.
-   **Input Types:** Used for mutation arguments.
-   **Enum Types:** Mapped from C# enums.

---

## 4. Queries, Mutations, and Subscriptions

**Level: Basic to Intermediate**

### Queries (Read Operations)
```graphql
query {
  product(id: "1") {
    name
    price
    category {
      name
    }
  }
}
```
**In HotChocolate:**
```csharp
public class Query
{
    [UseProjection]
    [UseFiltering]
    [UseSorting]
    public IQueryable<Product> GetProducts([Service] AppDbContext context)
        => context.Products;
}
```

### Mutations (Write Operations)
```graphql
mutation {
  createProduct(input: { name: "Widget", price: 9.99, categoryId: 1 }) {
    id
    name
  }
}
```
**In HotChocolate:**
```csharp
public class Mutation
{
    public async Task<Product> CreateProduct(
        CreateProductInput input, [Service] AppDbContext context)
    {
        var product = new Product { Name = input.Name, Price = input.Price };
        context.Products.Add(product);
        await context.SaveChangesAsync();
        return product;
    }
}
```

### Subscriptions (Real-Time)
```graphql
subscription {
  onProductCreated {
    id
    name
  }
}
```
**In HotChocolate:**
```csharp
public class Subscription
{
    [Subscribe]
    [Topic("ProductCreated")]
    public Product OnProductCreated([EventMessage] Product product) => product;
}
```
Subscriptions use WebSocket transport (`graphql-ws` protocol). HotChocolate supports in-memory and **Redis-backed pub/sub** for multi-instance deployments.

---

## 5. Resolvers

**Level: Intermediate**

Resolvers are functions that compute the value of each field in the schema. They are the heart of GraphQL execution.

### How Resolvers Work
1.  The execution engine starts at the root Query/Mutation type.
2.  For each requested field, it calls the corresponding resolver.
3.  For nested fields, it calls resolvers on the parent object's type.
4.  Resolvers can be synchronous or asynchronous.

### In HotChocolate
```csharp
[ExtendObjectType(typeof(Product))]
public class ProductResolvers
{
    public async Task<Category> GetCategory(
        [Parent] Product product,
        [Service] ICategoryService service)
    {
        return await service.GetByIdAsync(product.CategoryId);
    }
}
```
The `[Parent]` attribute gives access to the already-resolved parent object.

**Default Property Resolvers:**
If a field on a type matches a property name, HotChocolate automatically creates a resolver that returns the property value. You only need explicit resolvers for computed fields or fetching related data.

---

## 6. Schema-First vs Code-First

**Level: Intermediate**

### Schema-First
-   Write SDL files first, then implement resolvers.
-   Schema is the single source of truth.
-   **Pros:** Clear contract, backend-agnostic, easier for API-first design.
-   **Cons:** Mapping between schema and code can be tedious, refactoring is harder.

### Code-First (HotChocolate Default)
-   Write C# classes and types, schema is generated from code.
-   **Pros:** Type safety, IDE support, easier refactoring, no manual mapping.
-   **Cons:** Schema is implicit, may be harder for non-C# developers to understand.

### Recommendation for .NET
**Code-first with annotations** is the most productive approach in HotChocolate. It reduces boilerplate while maintaining type safety.

---

## 7. Setting Up GraphQL Server in ASP.NET Core

**Level: Basic**

### HotChocolate Setup
```csharp
// Program.cs
builder.Services
    .AddGraphQLServer()
    .AddQueryType<Query>()
    .AddMutationType<Mutation>()
    .AddSubscriptionType<Subscription>()
    .AddProjections()
    .AddFiltering()
    .AddSorting()
    .RegisterDbContext<AppDbContext>();

app.MapGraphQL();  // Maps to /graphql by default
```

This configures:
-   Schema generation from sources.
-   IQueryable support with projection, filtering, and sorting.
-   EF Core integration via `RegisterDbContext`.
-   **Banana Cake Pop** (GraphQL IDE) at `/graphql`.

### GraphQL.NET Setup
```csharp
builder.Services.AddSingleton<ISchema, AppSchema>();
builder.Services.AddGraphQL(options => options.EnableMetrics = false)
    .AddSystemTextJson();

app.UseGraphQL<ISchema>();
```

---

## 8. Dependency Injection in Resolvers

**Level: Intermediate**

In HotChocolate, resolvers support constructor injection and parameter injection.

### Parameter Injection (Preferred)
```csharp
public class Query
{
    public async Task<List<Product>> GetProducts([Service] IProductService service)
        => await service.GetAllAsync();
}
```
The `[Service]` attribute resolves the parameter from the DI container (optional in HotChocolate 13+).

### Scoped Services
GraphQL operations can contain multiple resolvers that may run in parallel. HotChocolate creates a **scope per request**, ensuring scoped services like DbContext work correctly.

### Common Mistakes
-   Registering `DbContext` as Singleton (not thread-safe).
-   Not understanding that parallel resolver execution requires thread-safe services or DbContext pooling.

---

## 9. DataLoader Pattern

**Level: Advanced**

The DataLoader pattern solves the **N+1 problem** by batching and caching data fetches within a single request.

### The N+1 Problem
```graphql
query { products { category { name } } }
```
-   **Without DataLoader:** 1 products query + 100 category queries = 101 queries.
-   **With DataLoader:** 1 products query + 1 batch category query = 2 queries.

### Implementation in HotChocolate
```csharp
public class CategoryBatchDataLoader : BatchDataLoader<int, Category>
{
    private readonly ICategoryRepository _repo;

    public CategoryBatchDataLoader(
        ICategoryRepository repo, IBatchScheduler batchScheduler, DataLoaderOptions options)
        : base(batchScheduler, options)
    {
        _repo = repo;
    }

    protected override async Task<IReadOnlyDictionary<int, Category>> LoadBatchAsync(
        IReadOnlyList<int> keys, CancellationToken cancellationToken)
    {
        var categories = await _repo.GetByIdsAsync(keys, cancellationToken);
        return categories.ToDictionary(c => c.Id);
    }
}

// In resolver:
public async Task<Category> GetCategory(
    [Parent] Product product,
    CategoryBatchDataLoader dataLoader)
{
    return await dataLoader.LoadAsync(product.CategoryId);
}
```

### Lifecycle
DataLoaders are **scoped per request**. The cache is cleared between requests.

### Common Mistakes
-   Not using DataLoaders, causing N+1 queries.
-   Creating DataLoaders as singletons (cache leaks).
-   Not implementing the batch function efficiently (should use WHERE IN).

---

## 10. Field Middleware

**Level: Advanced**

Field middleware intercepts resolver execution, similar to ASP.NET Core middleware but for individual fields.

### In HotChocolate
```csharp
descriptor.Field("name").Use(next => async context =>
{
    // Before resolver
    var startTime = DateTime.UtcNow;

    await next(context);

    // After resolver
    var duration = DateTime.UtcNow - startTime;
    context.ContextData["fieldDuration"] = duration;
});
```

### Use Cases
-   Field-level authorization.
-   Logging and tracing.
-   Data transformation.
-   Custom caching per field.

---

## 11. Authorization in GraphQL

**Level: Intermediate**

HotChocolate integrates with ASP.NET Core authorization.

### Code-First Authorization
```csharp
public class Query
{
    [Authorize]
    public List<Product> GetProducts([Service] AppDbContext context)
        => context.Products.ToList();

    [Authorize(Roles = new[] { "Admin" })]
    public Product? GetSecretProduct(int id) { ... }

    [Authorize(Policy = "CanViewProducts")]
    public IQueryable<Product> GetFilteredProducts() { ... }
}
```

### Key Difference from REST
In REST, authorization is per-endpoint. In GraphQL, authorization can be **per-field**, giving fine-grained control. A user might be able to query a product's name and price but not its internal cost.

---

## 12. Validation Rules and Error Handling

**Level: Intermediate**

### Validation Rules
GraphQL has built-in validation (type checking, unknown fields, required arguments). You can add custom validation rules via `.AddValidationRule<T>()`.

### Error Handling
GraphQL always returns **HTTP 200**. Errors are in the response body:
```json
{
  "data": null,
  "errors": [
    {
      "message": "Product not found",
      "locations": [{ "line": 2, "column": 3 }],
      "path": ["product"],
      "extensions": { "code": "PRODUCT_NOT_FOUND" }
    }
  ]
}
```

In HotChocolate, throw `GraphQLException` for client-visible errors:
```csharp
throw new GraphQLException(
    ErrorBuilder.New()
        .SetMessage("Product not found")
        .SetCode("PRODUCT_NOT_FOUND")
        .Build());
```

For unexpected errors, HotChocolate masks them by default to avoid leaking internal details.

---

## 13. Custom Scalars, Schema Stitching, and Federation

**Level: Advanced**

### Custom Scalars
Extend the type system with custom types like `DateTime`, `Decimal`, `URL`, `EmailAddress`.
```csharp
public class EmailType : ScalarType<string> { ... }
```

### Schema Stitching
Combines multiple GraphQL schemas into a unified schema. The gateway merges types, queries, and mutations from downstream services.
```csharp
builder.Services.AddGraphQLServer()
    .AddRemoteSchema("products")
    .AddRemoteSchema("orders");
```

### Federation (Concept Level)
Apollo Federation pattern implemented in HotChocolate. Each service owns part of the schema and extends types from other services.
```csharp
[Key("id")]
[ExtendServiceType]
public class Product
{
    [External]
    public int Id { get; set; }

    public List<Review> Reviews => ...;
}
```
Federation allows teams to independently own their portion of the GraphQL schema while presenting a unified graph to clients.

---

## 14. Performance and Optimization

**Level: Advanced**

### Batching
DataLoaders batch multiple individual data fetch requests into single batch queries. This is the primary optimization technique.

### Persisted Queries
Instead of sending the full query text with each request, clients send a **hash**. The server looks up the full query from a store.
-   Reduces request payload size.
-   Prevents arbitrary queries (security).
-   Enables server-side query caching.

### Complexity Analysis
Assign a cost to each field and limit total query complexity.
```csharp
builder.Services.AddGraphQLServer()
    .AddMaxComplexityRule(1000);
descriptor.Field(p => p.Reviews).Cost(10);
```

### Depth Limiting
Limit nested query depth to prevent deeply nested queries.

### Caching Strategies
-   Response caching: Cache entire query responses.
-   Automatic Persisted Queries (APQ).

### Execution Engine Internals
HotChocolate's execution pipeline:
1.  Parse the query string into an AST.
2.  Validate the AST.
3.  Optimize and compile the execution plan.
4.  Execute resolvers (parallel by default).
5.  Stream results.

---

*End of Section 5 — GraphQL in .NET*
