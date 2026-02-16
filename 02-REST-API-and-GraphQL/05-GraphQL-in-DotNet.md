================================================================================
SECTION 2 - GRAPHQL IN .NET
PART A: GRAPHQL FUNDAMENTALS + IMPLEMENTATION
================================================================================


WHAT IS GRAPHQL?
--------------------------------------------------------------------------------

Level: Basic

GraphQL is a query language for APIs and a runtime for executing those queries against your data. Developed by Facebook in 2012, open-sourced in 2015.

Key Characteristics:
- Client specifies exactly what data it needs (no more, no less).
- Single endpoint (typically /graphql) for all operations.
- Strongly typed schema defines the contract.
- Introspective: clients can query the schema itself.

In .NET Context:
Two main libraries:
1. HotChocolate (ChilliCream) - Most popular, feature-rich, actively maintained.
2. GraphQL.NET (Joe McBride) - Older, more manual control, less abstraction.

Real-World Usage:
- Mobile apps needing flexible data queries (different screens need different data shapes).
- API aggregation layers that combine multiple data sources.
- When clients have varying data requirements and REST would cause over-fetching or under-fetching.


GRAPHQL vs REST (DEEP COMPARISON)
--------------------------------------------------------------------------------

Level: Intermediate

Data Fetching:
  REST: Multiple endpoints, fixed response shapes.
        GET /api/users/1 (returns all user fields)
        GET /api/users/1/orders (separate request for orders)
  GraphQL: Single endpoint, client specifies fields.
        query { user(id: 1) { name email orders { total } } }

Over-fetching:
  REST: Returns all fields even if client needs only a few. Example: GET /api/users returns name, email, address, phone, preferences even if only name is needed.
  GraphQL: Client requests exactly { user { name } }.

Under-fetching:
  REST: A single endpoint may not return related data, requiring multiple requests.
  GraphQL: Client can request nested related data in a single query.

Endpoints:
  REST: Multiple endpoints (one per resource).
  GraphQL: Single /graphql endpoint.

HTTP Caching:
  REST: Excellent. GET requests are natively cached by HTTP infrastructure.
  GraphQL: Difficult. All requests are POST to a single endpoint. Requires application-level caching.

Versioning:
  REST: URL/header/query string versioning.
  GraphQL: No versioning needed. Fields can be deprecated and new fields added without breaking clients.

Error Handling:
  REST: HTTP status codes.
  GraphQL: Always returns 200. Errors are in the response body under "errors" array.

Learning Curve:
  REST: Lower. HTTP methods and status codes are well-understood.
  GraphQL: Higher. Requires understanding schema, resolvers, queries, mutations, subscriptions, DataLoader, complexity analysis.


SCHEMA
--------------------------------------------------------------------------------

Level: Basic

The GraphQL schema defines the types, queries, mutations, and subscriptions available in the API. It is the contract between client and server.

Schema Definition Language (SDL):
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

In HotChocolate (Code-First):
  public class ProductType : ObjectType<Product>
  {
      protected override void Configure(IObjectTypeDescriptor<Product> descriptor)
      {
          descriptor.Field(p => p.Id).Type<NonNullType<IdType>>();
          descriptor.Field(p => p.Name).Type<NonNullType<StringType>>();
      }
  }

In HotChocolate (Annotation-Based, Recommended):
  public class Query
  {
      public IQueryable<Product> GetProducts([Service] AppDbContext context)
          => context.Products;

      public Product? GetProductById([Service] AppDbContext context, int id)
          => context.Products.Find(id);
  }

Scalar Types: Int, Float, String, Boolean, ID.
Object Types: Custom types like Product, Category.
Input Types: Used for mutation arguments.
Enum Types: Mapped from C# enums.


QUERIES, MUTATIONS, AND SUBSCRIPTIONS
--------------------------------------------------------------------------------

Level: Basic to Intermediate

Queries (Read Operations):
  query {
    product(id: "1") {
      name
      price
      category {
        name
      }
    }
  }

In HotChocolate:
  public class Query
  {
      [UseProjection]
      [UseFiltering]
      [UseSorting]
      public IQueryable<Product> GetProducts([Service] AppDbContext context)
          => context.Products;
  }

Mutations (Write Operations):
  mutation {
    createProduct(input: { name: "Widget", price: 9.99, categoryId: 1 }) {
      id
      name
    }
  }

In HotChocolate:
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

Subscriptions (Real-Time):
  subscription {
    onProductCreated {
      id
      name
    }
  }

In HotChocolate:
  public class Subscription
  {
      [Subscribe]
      [Topic("ProductCreated")]
      public Product OnProductCreated([EventMessage] Product product) => product;
  }

  Subscriptions use WebSocket transport (graphql-ws protocol). HotChocolate supports in-memory and Redis-backed pub/sub for multi-instance deployments.


RESOLVERS
--------------------------------------------------------------------------------

Level: Intermediate

Resolvers are functions that compute the value of each field in the schema. They are the heart of GraphQL execution.

How Resolvers Work:
1. The execution engine starts at the root Query/Mutation type.
2. For each requested field, it calls the corresponding resolver.
3. For nested fields, it calls resolvers on the parent object's type.
4. Resolvers can be synchronous or asynchronous.

In HotChocolate:
Resolvers can be:
- Methods on the Query/Mutation class
- Extension methods on types
- Resolver classes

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

The [Parent] attribute gives access to the already-resolved parent object.

Default Property Resolvers:
If a field on a type matches a property name, HotChocolate automatically creates a resolver that returns the property value. You only need explicit resolvers for computed fields or fields requiring additional data fetching.


SCHEMA-FIRST vs CODE-FIRST
--------------------------------------------------------------------------------

Level: Intermediate

Schema-First:
- Write SDL files first, then implement resolvers.
- Schema is the single source of truth.
- In GraphQL.NET: Load schema from .graphql files and connect resolver classes.
- Pros: Clear contract, backend-agnostic, easier for API-first design.
- Cons: Mapping between schema and code can be tedious, refactoring is harder.

Code-First (HotChocolate Default):
- Write C# classes and types, schema is generated from code.
- Two sub-approaches:
  a. Annotation-based: Use attributes like [GraphQLType], [GraphQLNonNullType].
  b. Fluent API: Use type descriptors (ObjectType<T>, Configure method).
- Pros: Type safety, IDE support, easier refactoring, no manual mapping.
- Cons: Schema is implicit, may be harder for non-C# developers to understand.

Recommendation for .NET:
Code-first with annotations is the most productive approach in HotChocolate. It reduces boilerplate while maintaining type safety.


SETTING UP GRAPHQL SERVER IN ASP.NET CORE
--------------------------------------------------------------------------------

Level: Basic

HotChocolate Setup:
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

This configures:
- Schema generation from the Query, Mutation, Subscription types.
- IQueryable support with projection, filtering, and sorting.
- EF Core integration via RegisterDbContext.
- Banana Cake Pop (GraphQL IDE) at /graphql when browsing in a browser.

GraphQL.NET Setup:
  builder.Services.AddSingleton<ISchema, AppSchema>();
  builder.Services.AddGraphQL(options => options.EnableMetrics = false)
      .AddSystemTextJson();

  app.UseGraphQL<ISchema>();


DEPENDENCY INJECTION IN RESOLVERS
--------------------------------------------------------------------------------

Level: Intermediate

In HotChocolate:
Resolvers support constructor injection and parameter injection.

Parameter Injection (Preferred):
  public class Query
  {
      public async Task<List<Product>> GetProducts([Service] IProductService service)
          => await service.GetAllAsync();
  }

The [Service] attribute tells HotChocolate to resolve the parameter from the DI container. In HotChocolate 13+, [Service] is often optional as the framework infers service types.

Scoped Services:
GraphQL operations can contain multiple resolvers that may run in parallel. HotChocolate creates a scope per request, ensuring scoped services like DbContext work correctly.

Custom Service Provider:
For advanced scenarios, you can configure a custom service scope for resolvers.

Common Mistakes:
- Registering DbContext as Singleton (not thread-safe).
- Not understanding that parallel resolver execution requires thread-safe services or DbContext pooling.


DATALOADER PATTERN
--------------------------------------------------------------------------------

Level: Advanced

The DataLoader pattern solves the N+1 problem by batching and caching data fetches within a single request.

The N+1 Problem:
  query { products { category { name } } }
  Without DataLoader:
    1 query to get products (returns 100 products)
    100 queries to get each product's category (N+1)

  With DataLoader:
    1 query to get products (returns 100 products)
    1 batch query to get all referenced categories (2 total)

Implementation in HotChocolate:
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

DataLoader Types:
  BatchDataLoader<TKey, TValue>: Batches multiple LoadAsync calls into one batch call.
  GroupedDataLoader<TKey, TValue>: For one-to-many relationships (one key maps to multiple values).
  CacheDataLoader<TKey, TValue>: Caching only, no batching.

Lifecycle: DataLoaders are scoped per request. The cache is cleared between requests.

Common Mistakes:
- Not using DataLoaders, causing N+1 queries.
- Creating DataLoaders as singletons (cache leaks between requests).
- Not implementing the batch function efficiently (should use WHERE IN queries).


FIELD MIDDLEWARE
--------------------------------------------------------------------------------

Level: Advanced

Field middleware intercepts resolver execution, similar to ASP.NET Core middleware but for individual fields.

In HotChocolate:
  descriptor.Field("name").Use(next => async context =>
  {
      // Before resolver
      var startTime = DateTime.UtcNow;

      await next(context);

      // After resolver
      var duration = DateTime.UtcNow - startTime;
      context.ContextData["fieldDuration"] = duration;
  });

Use Cases:
- Field-level authorization
- Logging and tracing
- Data transformation
- Custom caching per field


AUTHORIZATION IN GRAPHQL
--------------------------------------------------------------------------------

Level: Intermediate

HotChocolate integrates with ASP.NET Core authorization:
  builder.Services
      .AddGraphQLServer()
      .AddAuthorization();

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

Field-Level Authorization:
  public class ProductType : ObjectType<Product>
  {
      protected override void Configure(IObjectTypeDescriptor<Product> descriptor)
      {
          descriptor.Field(p => p.InternalCost).Authorize("Admin");
      }
  }

Key Difference from REST:
In REST, authorization is per-endpoint. In GraphQL, authorization can be per-field, giving fine-grained control. A user might be able to query a product's name and price but not its cost or supplier information.


VALIDATION RULES AND ERROR HANDLING
--------------------------------------------------------------------------------

Level: Intermediate

Validation Rules:
GraphQL has built-in validation (type checking, unknown fields, required arguments). You can add custom validation rules.

In HotChocolate:
  builder.Services.AddGraphQLServer()
      .AddValidationRule<CustomValidationRule>();

Error Handling:
GraphQL always returns HTTP 200. Errors are in the response body:
  {
    "data": null,
    "errors": [
      {
        "message": "Product not found",
        "locations": [{ "line": 2, "column": 3 }],
        "path": ["product"],
        "extensions": {
          "code": "PRODUCT_NOT_FOUND"
        }
      }
    ]
  }

In HotChocolate, throw GraphQLException for client-visible errors:
  throw new GraphQLException(
      ErrorBuilder.New()
          .SetMessage("Product not found")
          .SetCode("PRODUCT_NOT_FOUND")
          .Build());

For unexpected errors, HotChocolate masks them by default (returns "Unexpected Execution Error" in production) to avoid leaking internal details.

Partial Results:
GraphQL supports partial results. If one field's resolver fails, other fields still return data. The errors array contains the field-level error.


CUSTOM SCALARS, SCHEMA STITCHING, AND FEDERATION
--------------------------------------------------------------------------------

Level: Advanced

Custom Scalars:
Extend the type system with custom types like DateTime, Decimal, URL, EmailAddress.

  public class EmailType : ScalarType<string>
  {
      public EmailType() : base("Email") { }
      public override IValueNode ParseResult(object? resultValue) { ... }
      public override object? ParseLiteral(IValueNode valueSyntax) { ... }
      public override bool IsInstanceOfType(IValueNode valueSyntax) { ... }
  }

HotChocolate includes many extended scalars via HotChocolate.Types.Scalars.

Schema Stitching:
Combines multiple GraphQL schemas into a unified schema. The gateway merges types, queries, and mutations from downstream services.

In HotChocolate:
  builder.Services
      .AddGraphQLServer()
      .AddRemoteSchema("products")
      .AddRemoteSchema("orders");

Federation (Concept Level):
Apollo Federation pattern implemented in HotChocolate. Each service owns part of the schema and extends types from other services.

  [Key("id")]
  [ExtendServiceType]
  public class Product
  {
      [External]
      public int Id { get; set; }

      public List<Review> Reviews => ...;
  }

Federation allows teams to independently own their portion of the GraphQL schema while presenting a unified graph to clients. HotChocolate supports Apollo Federation v1 and v2.


PERFORMANCE AND OPTIMIZATION
--------------------------------------------------------------------------------

Level: Advanced

Batching:
DataLoaders batch multiple individual data fetch requests into single batch queries. This is the primary optimization technique.

Persisted Queries:
Instead of sending the full query text with each request, clients send a hash. The server looks up the full query from a store. Benefits:
- Reduces request payload size.
- Prevents arbitrary queries (security).
- Enables server-side query caching.

In HotChocolate:
  builder.Services.AddGraphQLServer()
      .UsePersistedQueryPipeline()
      .AddFileSystemQueryStorage("./persisted-queries");

Complexity Analysis:
Assign a cost to each field and limit total query complexity.
  builder.Services.AddGraphQLServer()
      .AddMaxComplexityRule(1000)
      .AddDefaultComplexityRules();

  descriptor.Field(p => p.Reviews).Cost(10);

This prevents expensive queries like:
  { products { reviews { author { reviews { author { reviews } } } } } }

Depth Limiting:
Limit nested query depth to prevent deeply nested queries.
  builder.Services.AddGraphQLServer()
      .SetMaxAllowedValidationErrors(10);

  Use a custom depth rule or max execution depth configuration.

Caching Strategies:
- Response caching: Cache entire query responses.
- Field-level caching: Cache resolver results for specific fields.
- DataLoader caching: Automatic within-request caching.
- Automatic Persisted Queries (APQ): Client sends hash, server checks cache, if miss, client resends full query.

Execution Engine Internals:
HotChocolate's execution pipeline:
1. Parse the query string into an AST (Abstract Syntax Tree).
2. Validate the AST against the schema.
3. Optimize and compile the execution plan.
4. Execute resolvers. Leaf fields are resolved first, then parent fields assemble results.
5. HotChocolate uses parallel resolver execution by default for independent fields.
6. Results are streamed if @defer or @stream directives are used.
