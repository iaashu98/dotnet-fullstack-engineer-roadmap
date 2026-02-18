# Section 3 & 4: PostgreSQL in Docker & Docker Compose

> **Part 2 of 4** — Phase 3 & 4: Docker and AWS ECS  
> Running databases in containers and orchestrating multi-service architectures

---

## Table of Contents

- [3.1 How Containers Talk to Each Other](#31-how-containers-talk-to-each-other)
- [3.2 Docker Networks Explained Practically](#32-docker-networks-explained-practically)
- [3.3 Why Localhost Does Not Work Between Containers](#33-why-localhost-does-not-work-between-containers-deep-dive)
- [3.4 What Docker Compose Actually Does Internally](#34-what-docker-compose-actually-does-internally)
- [3.5 Volumes — Why Database Data Disappears](#35-volumes--why-database-data-disappears)
- [3.6 Connection String Best Practices Inside Containers](#36-connection-string-best-practices-inside-containers)
- [4.1 Running Multiple Microservices Plus PostgreSQL](#41-running-multiple-microservices-plus-postgresql)
- [4.2 Service-to-Service Communication](#42-service-to-service-communication)
- [4.3 Container DNS Resolution (Deeper)](#43-container-dns-resolution-deeper)
- [4.4 Startup Ordering Problems](#44-startup-ordering-problems)
- [4.5 Health Checks and Retries](#45-health-checks-and-retries)

---

## 3.1 How Containers Talk to Each Other

Each container has its own network namespace. This means each container has its own IP address, its own port space, and its own loopback interface (`127.0.0.1`).

When your .NET app runs inside Container A and PostgreSQL runs inside Container B, they are on separate network stacks. Container A's "localhost" refers to Container A itself.

```
Container A (.NET App)              Container B (PostgreSQL)
+---------------------+            +---------------------+
| IP: 172.18.0.2      |            | IP: 172.18.0.3      |
| localhost = self     |            | localhost = self     |
| Port 8080: App      |            | Port 5432: Postgres  |
+---------------------+            +---------------------+
          |                                   |
          +------------ Network --------------+
                     (bridge or custom)
```

If your connection string says `Host=localhost` inside Container A, your .NET app tries to connect to `172.18.0.2:5432` (its own IP), where there is no PostgreSQL running. The connection fails.

**THIS IS THE MOST COMMON MISTAKE** when containerizing applications. On your laptop, everything IS localhost. In containers, nothing is localhost to anything else.

---

## 3.2 Docker Networks Explained Practically

Docker provides several network drivers. The ones that matter to you:

| Network Type | Description |
|--------------|-------------|
| **Bridge (default)** | Containers can talk by IP but NOT by name. Fragile. Avoid. |
| **Custom Bridge** | **Recommended.** Provides built-in DNS. Containers find each other by name. |
| **Host** | No isolation. Container shares host networking. Rarely used. |
| **None** | No networking. Completely isolated. |

**Using a Custom Bridge:**

```bash
docker network create myapp-network
docker run --name postgres_db --network myapp-network -d postgres:16
docker run --name myapp --network myapp-network -d myapp:latest
```

Now `myapp` can connect to `postgres_db` using the hostname `"postgres_db"`. Docker's embedded DNS server resolves this name to the container's IP (e.g., `172.19.0.2`).

---

## 3.3 Why Localhost Does Not Work Between Containers (Deep Dive)

Let us trace what happens step by step:

**SCENARIO: App container tries to connect to "localhost:5432"**
1. Your .NET app calls `NpgsqlConnection.Open()` with `Host=localhost`.
2. The TCP stack resolves "localhost" to `127.0.0.1`.
3. `127.0.0.1` is the LOOPBACK interface of the **CURRENT** container.
4. The current container is your .NET app, NOT PostgreSQL.
5. No process is listening on port 5432 in the app container.
6. **Result:** Connection refused. Crash.

**SCENARIO: App container tries to connect to "postgres_db:5432"** (on same network)
1. Your .NET app calls `NpgsqlConnection.Open()` with `Host=postgres_db`.
2. The TCP stack resolves "postgres_db" via Docker's DNS (`127.0.0.11`).
3. Docker DNS returns `172.18.0.3` (the PostgreSQL container's IP).
4. TCP connection is made to `172.18.0.3:5432`.
5. PostgreSQL is listening on `0.0.0.0:5432` inside its container.
6. **Result:** Connection succeeds.

> **CRITICAL:** PostgreSQL inside its container must listen on `0.0.0.0`, not `127.0.0.1`. The official image does this by default.

---

## 3.4 What Docker Compose Actually Does Internally

Docker Compose is NOT magic. It translates YAML into Docker API calls.

**The YAML:**
```yaml
services:
  db:
    image: postgres:16
    volumes:
      - pgdata:/var/lib/postgresql/data
  api:
    build: ./MyService
    environment:
      ConnectionStrings__DefaultConnection: "Host=db;..."
    depends_on:
      - db
volumes:
  pgdata:
```

**What happens internally:**

1.  **Create Network:** `docker network create myproject_default`
2.  **Create Volume:** `docker volume create myproject_pgdata`
3.  **Build/Pull Images:** `docker pull postgres:16` / `docker build ...`
4.  **Run Containers:**
    ```bash
    docker run --name myproject-db-1 --network myproject_default -v myproject_pgdata:/... postgres:16
    docker run --name myproject-api-1 --network myproject_default -e "..." myproject-api
    ```

**Key Insight:** The service name (`db`, `api`) becomes the **hostname** on the Docker network. Your API connects using `Host=db` because Docker Compose named the container's network alias `db`.

---

## 3.5 Volumes — Why Database Data Disappears

Container filesystems are **EPHEMERAL**. When you `docker rm` a container, its data is gone.
For a stateless API, this is fine. For a database, this is catastrophic.

**How Volumes Work:**
A volume is a directory on the HOST filesystem mounted into the container.

```
HOST FILESYSTEM                     CONTAINER FILESYSTEM
/var/lib/docker/volumes/            /var/lib/postgresql/data/
myproject_pgdata/_data/     <--->   (PostgreSQL data directory)
    base/                               base/
    global/                             global/
```

**Types of Volumes:**

1.  **Named Volumes (Recommended for DBs):**
    ```yaml
    volumes:
      - pgdata:/var/lib/postgresql/data
    ```
    Managed by Docker. Survives container removal.

2.  **Bind Mounts (Development):**
    ```yaml
    volumes:
      - ./init-scripts:/docker-entrypoint-initdb.d
    ```
    Maps a specific host path to the container. Great for SQL init scripts or hot reload.

**In Production:** You do NOT use Docker volumes for databases. You use managed services like AWS RDS. Docker volumes are for LOCAL DEVELOPMENT ONLY.

---

## 3.6 Connection String Best Practices Inside Containers

**GOOD:**
`ConnectionStrings__DefaultConnection=Host=db;Port=5432;Database=mydb;Username=myuser;Password=mypassword`

**BAD:**
- `Host=localhost` (Connects to self)
- `Host=172.18.0.3` (Hardcoded IP changes on restart)
- `Host=host.docker.internal` (Docker Desktop specific, breaks in prod)

**Best Practices:**
1. Use service name (`Host=db`).
2. Pass connection strings as environment variables.
3. Keep `appsettings.json` pointing to `localhost` for non-Docker development.
4. Use Npgsql connection pooling.
5. Add **retry logic** (Postgres takes time to start).

---

## 4.1 Running Multiple Microservices Plus PostgreSQL

A realistic `docker-compose.yml`:

```yaml
services:
  db:
    image: postgres:16
    environment:
      POSTGRES_USER: admin
      POSTGRES_PASSWORD: secretpassword
      POSTGRES_DB: loyaltydb
    ports:
      - "5432:5432"
    volumes:
      - pgdata:/var/lib/postgresql/data
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U admin -d loyaltydb"]
      interval: 5s
      timeout: 5s
      retries: 5

  rewards-service:
    build:
      context: .
      dockerfile: src/RewardsService/Dockerfile
    ports:
      - "8081:8080"
    environment:
      ConnectionStrings__DefaultConnection: "Host=db;..."
    depends_on:
      db:
        condition: service_healthy

  points-service:
    build:
      context: .
      dockerfile: src/PointsService/Dockerfile
    ports:
      - "8082:8080"
    environment:
      ConnectionStrings__DefaultConnection: "Host=db;..."
      Services__RewardsServiceUrl: "http://rewards-service:8080"
    depends_on:
      db:
        condition: service_healthy

volumes:
  pgdata:
```

**Key Observations:**
- **Port Mapping:** Services interact on the internal network using port 8080. They are mapped to host ports 8081/8082 only for *your* access (browsers/Postman).
- **Service-to-Service:** `points-service` calls `rewards-service` using the internal port 8080.

---

## 4.2 Service-to-Service Communication

When `points-service` calls `rewards-service`:

**WRONG:** `http://rewards-service:8081` (8081 is the host mapping).
**WRONG:** `http://localhost:8081` (Localhost is the calling container).
**RIGHT:** `http://rewards-service:8080` (Internal hostname + internal port).

Configure via `IHttpClientFactory`:

```csharp
builder.Services.AddHttpClient("RewardsService", client =>
{
    client.BaseAddress = new Uri(builder.Configuration["Services:RewardsServiceUrl"]);
});
```

---

## 4.4 Startup Ordering Problems

`depends_on` only waits for a container to START, not to be READY. Postgres takes seconds to initialize. Your app will crash if it connects too early.

**Solution 1: Health Checks (Docker Compose)**
Use `condition: service_healthy` in `depends_on`.

**Solution 2: App-Level Retries (Production)**
You must have this because ECS has no `depends_on`.

```csharp
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(connectionString, o =>
        o.EnableRetryOnFailure(5, TimeSpan.FromSeconds(10), null)));
```

---

## 4.5 Health Checks and Retries

**For PostgreSQL:**
```yaml
healthcheck:
  test: ["CMD-SHELL", "pg_isready -U admin -d loyaltydb"]
  interval: 5s
  retries: 5
```

**For .NET Apps:**
Install `wget` or `curl` in your image, or use existing tools.
```yaml
healthcheck:
  test: ["CMD-SHELL", "wget --spider http://localhost:8080/health || exit 1"]
```

**In .NET:**
```csharp
builder.Services.AddHealthChecks().AddNpgsql(cs);
app.MapHealthChecks("/health");
```

In ECS, the Load Balancer uses this endpoint to route traffic. If it returns 503, the container is replaced.

---

> **Thinking Exercise:**
> 1. You add a third service. What URL does it use to call `rewards-service`? (`http://rewards-service:8080`).
> 2. You scale `rewards-service=3`. Why might errors assume one instance is buggy? (DNS round-robin hits all 3).
> 3. App crashes on ECS startup? (No `depends_on` in ECS; you forgot retry logic).
> 4. Database goes down? (Health check fails → 503 → ECS kills container).

---

*End of Part 2 — PostgreSQL & Docker Compose*  
*Continues in Part 3: Production Images & Shipping to ECS*
