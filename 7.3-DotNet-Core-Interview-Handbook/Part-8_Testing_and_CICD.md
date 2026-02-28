# Part 8 — Testing & CI/CD

> **Rapid Fire .NET Core Interview Handbook — Senior Backend Engineer (6 YOE)**

---

## Question 57: Unit Testing Controllers

### 🔹 What
Test the controller's logic (input validation, response mapping, service orchestration) in isolation. Mock all dependencies.

### 🔹 How

```csharp
public class OrdersControllerTests
{
    private readonly Mock<IOrderService> _serviceMock;
    private readonly OrdersController _controller;

    public OrdersControllerTests()
    {
        _serviceMock = new Mock<IOrderService>();
        _controller = new OrdersController(_serviceMock.Object);
    }

    [Fact]
    public async Task GetById_OrderExists_ReturnsOkWithOrder()
    {
        // Arrange
        var order = new OrderDto { Id = 1, Total = 99.99m };
        _serviceMock.Setup(s => s.GetByIdAsync(1)).ReturnsAsync(order);

        // Act
        var result = await _controller.GetById(1);

        // Assert
        var okResult = Assert.IsType<OkObjectResult>(result);
        var returned = Assert.IsType<OrderDto>(okResult.Value);
        Assert.Equal(1, returned.Id);
    }

    [Fact]
    public async Task GetById_OrderNotFound_Returns404()
    {
        _serviceMock.Setup(s => s.GetByIdAsync(99)).ReturnsAsync((OrderDto?)null);

        var result = await _controller.GetById(99);

        Assert.IsType<NotFoundResult>(result);
    }
}
```

### 🔹 Common Interview Traps

1. **"Unit test controllers extensively"** — Controllers should be thin. If your controller has complex logic, extract it to a service and test that. Controller tests should be simple.
2. **"Use Moq for everything"** — Moq works for interfaces and virtual members. For complex scenarios, consider NSubstitute or handwritten test doubles.

---

## Question 58: Mocking DbContext Pitfalls

### 🔹 What
Mocking `DbContext` directly is fragile and doesn't test query translation. Mocked `DbSet<T>` uses in-memory LINQ, which behaves differently from SQL.

### 🔹 Why

```csharp
// ❌ Mocked DbSet — doesn't test SQL translation
var mockOrders = new List<Order> { ... }.AsQueryable();
var mockDbSet = new Mock<DbSet<Order>>();
// This tests LINQ-to-Objects, NOT LINQ-to-SQL
// String comparison is case-sensitive in C#, case-insensitive in SQL
// EF-specific functions (like DateDiff) won't work
```

### 🔹 How — Better Approaches

```csharp
// ✅ Option 1: Repository pattern — mock the repository, not DbContext
public interface IOrderRepository
{
    Task<Order?> GetByIdAsync(int id);
    Task<List<Order>> GetActiveAsync();
}

// Unit test mocks IOrderRepository — clean, simple, accurate

// ✅ Option 2: Integration tests with real database (Testcontainers)
public class OrderRepositoryTests : IAsyncLifetime
{
    private PostgreSqlContainer _postgres = null!;
    private AppDbContext _db = null!;

    public async Task InitializeAsync()
    {
        _postgres = new PostgreSqlBuilder().Build();
        await _postgres.StartAsync();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(_postgres.GetConnectionString()).Options);
        await _db.Database.MigrateAsync();
    }

    [Fact]
    public async Task GetActive_ReturnsOnlyActiveOrders()
    {
        _db.Orders.AddRange(
            new Order { Status = "active", Total = 100 },
            new Order { Status = "cancelled", Total = 50 });
        await _db.SaveChangesAsync();

        var results = await _db.Orders.Where(o => o.Status == "active").ToListAsync();

        Assert.Single(results);
        Assert.Equal(100, results[0].Total);
    }
}
```

### 🔹 Common Interview Traps

1. **"InMemory provider is a good substitute for real DB"** — No. InMemory doesn't support transactions, constraints, foreign keys, or SQL-specific behavior. Use Testcontainers for reliable integration tests.
2. **"Just mock DbContext"** — You're testing LINQ-to-Objects, not LINQ-to-SQL. The test passes but production fails because the query can't be translated to SQL.

---

## Question 59: Integration Testing with WebApplicationFactory

### 🔹 What
`WebApplicationFactory<TEntryPoint>` creates an in-memory test server running your actual ASP.NET Core application. Tests hit the full pipeline: middleware → routing → controllers → services → database.

### 🔹 How

```csharp
public class OrderApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public OrderApiTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                // Replace real DB with test container
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.AddDbContext<AppDbContext>(o =>
                    o.UseNpgsql(_testConnectionString));
            });

            builder.ConfigureAppConfiguration((ctx, config) =>
            {
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Jwt:SecretKey"] = "test-secret-key-for-testing-only-32chars!!!"
                });
            });
        }).CreateClient();
    }

    [Fact]
    public async Task CreateOrder_ValidRequest_Returns201()
    {
        // Arrange
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", GenerateTestToken());

        var request = new { customerId = 1, items = new[] { new { productId = 1, quantity = 2 } } };

        // Act
        var response = await _client.PostAsJsonAsync("/api/orders", request);

        // Assert
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var order = await response.Content.ReadFromJsonAsync<OrderDto>();
        Assert.NotNull(order);
        Assert.True(order.Id > 0);
    }

    [Fact]
    public async Task CreateOrder_Unauthorized_Returns401()
    {
        var request = new { customerId = 1 };
        var response = await _client.PostAsJsonAsync("/api/orders", request);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
```

### 🔹 Common Interview Traps

1. **"Integration tests are slow"** — With Testcontainers, they start a Docker container in ~2 seconds. Faster than mocking everything and still missing bugs.
2. **"WebApplicationFactory starts the real server"** — It creates an in-memory TestServer. No real ports are opened. The HttpClient talks to the server in-process.

---

## Question 60: Dockerizing ASP.NET Core — Multi-Stage Builds

### 🔹 What
Multi-stage Docker builds separate the build environment from the runtime environment. The final image contains only the published output — no SDK, no source code, no build tools.

### 🔹 Example

```dockerfile
# Stage 1: Build
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy csproj first — layer caching for NuGet restore
COPY ["src/Api/Api.csproj", "src/Api/"]
COPY ["src/Domain/Domain.csproj", "src/Domain/"]
COPY ["src/Infrastructure/Infrastructure.csproj", "src/Infrastructure/"]
RUN dotnet restore "src/Api/Api.csproj"

# Copy everything and publish
COPY . .
RUN dotnet publish "src/Api/Api.csproj" -c Release -o /app/publish --no-restore

# Stage 2: Runtime
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

# Security: run as non-root
RUN adduser --disabled-password --gecos '' appuser
USER appuser

# Health check
HEALTHCHECK --interval=30s --timeout=3s --start-period=5s \
  CMD curl -f http://localhost:8080/health/live || exit 1

EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENTRYPOINT ["dotnet", "Api.dll"]
```

### 🔹 Common Interview Traps

1. **"Use the SDK image for runtime"** — SDK image is ~800MB. Runtime image is ~150MB. Use `aspnet` image for runtime.
2. **"COPY everything before restore"** — Breaks Docker layer caching. Copy `.csproj` first, restore, then copy source. Source changes don't invalidate the NuGet restore layer.
3. **"Run as root"** — Security vulnerability. Always create and use a non-root user in production containers.

---

## Question 61: Health Probes in Kubernetes

### 🔹 What
Kubernetes uses three types of probes:

| Probe | Purpose | Fails → |
|-------|---------|---------|
| **Liveness** | Is the process healthy? | Container restarted |
| **Readiness** | Can it serve traffic? | Removed from load balancer |
| **Startup** | Is it done initializing? | Liveness/readiness checks paused |

### 🔹 Example

```yaml
# Kubernetes deployment
spec:
  containers:
    - name: api
      image: myapp:latest
      ports:
        - containerPort: 8080
      livenessProbe:
        httpGet:
          path: /health/live
          port: 8080
        initialDelaySeconds: 5
        periodSeconds: 10
      readinessProbe:
        httpGet:
          path: /health/ready
          port: 8080
        initialDelaySeconds: 10
        periodSeconds: 5
      startupProbe:
        httpGet:
          path: /health/live
          port: 8080
        failureThreshold: 30
        periodSeconds: 2
```

```csharp
// ASP.NET Core health checks
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = _ => false  // No dependency checks — just "is the process running?"
});

app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = _ => true   // Check DB, Redis, RabbitMQ connectivity
});
```

### 🔹 Common Interview Traps

1. **"Liveness should check DB"** — If DB is down and liveness fails, Kubernetes restarts your container. That doesn't fix the DB. Liveness should check the process only. Readiness checks dependencies.
2. **"No startup probe needed"** — Without it, slow-starting apps (EF migrations, cache warming) get killed by liveness probes before they're ready.
