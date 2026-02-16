DOCKER_ECS_MASTERY_GUIDE.txt
FILE PART 2 OF 4

=========================================
PHASE 3 -- RUNNING POSTGRESQL IN DOCKER
=========================================


3.1 HOW CONTAINERS TALK TO EACH OTHER
---------------------------------------

Each container has its own network namespace. This means each container has its own IP address, its own port space, and its own loopback interface (127.0.0.1).

When your .NET app runs inside Container A and PostgreSQL runs inside Container B, they are on separate network stacks. Container A's "localhost" refers to Container A itself. Container B's "localhost" refers to Container B itself.

    Container A (.NET App)              Container B (PostgreSQL)
    +---------------------+            +---------------------+
    | IP: 172.18.0.2      |            | IP: 172.18.0.3      |
    | localhost = self     |            | localhost = self     |
    | Port 8080: App      |            | Port 5432: Postgres  |
    +---------------------+            +---------------------+
              |                                   |
              +------------ Network --------------+
                         (bridge or custom)

If your connection string says Host=localhost inside Container A, your .NET app tries to connect to 172.18.0.2:5432 (its own IP), where there is no PostgreSQL running. The connection fails.

THIS IS THE MOST COMMON MISTAKE when containerizing applications that previously ran on a single developer machine. On your laptop, everything IS localhost. In containers, nothing is localhost to anything else.


3.2 DOCKER NETWORKS EXPLAINED PRACTICALLY
--------------------------------------------

Docker provides several network drivers. The ones that matter to you:

BRIDGE NETWORK (default):
    When you run docker run without specifying a network, Docker puts the container on the default bridge network. Containers on the default bridge can communicate by IP address but NOT by container name.

    docker run --name postgres_db -d postgres:16
    docker run --name myapp -d myapp:latest

    These are both on the default bridge network. myapp would need to know the IP address of postgres_db to connect. IPs are dynamically assigned and change on restart. This is fragile and useless in practice.

CUSTOM BRIDGE NETWORK (what you should use):
    When you create a custom network, Docker provides built-in DNS resolution. Containers can find each other by name.

    docker network create myapp-network
    docker run --name postgres_db --network myapp-network -d postgres:16
    docker run --name myapp --network myapp-network -d myapp:latest

    Now myapp can connect to postgres_db using the hostname "postgres_db":
    Host=postgres_db;Port=5432;Database=mydb

    Docker's embedded DNS server resolves "postgres_db" to its container IP (e.g., 172.19.0.2).

HOST NETWORK:
    Container shares the host's network namespace. No isolation. The container's ports are the host's ports. Rarely used except for specific performance scenarios.

NONE:
    No network. Container is completely isolated. Used for batch processing where no network is needed.

HOW DNS RESOLUTION WORKS INTERNALLY:

    1. Container A tries to resolve hostname "postgres_db"
    2. Docker intercepts DNS queries (via embedded DNS at 127.0.0.11)
    3. Docker looks up which container is named "postgres_db" on the same network
    4. Returns that container's IP address
    5. Container A connects to that IP

This is why Docker Compose is so convenient -- it automatically creates a custom network and puts all services on it, enabling name-based resolution out of the box.


3.3 WHY LOCALHOST DOES NOT WORK BETWEEN CONTAINERS (DEEP DIVE)
-----------------------------------------------------------------

Let us trace what happens step by step:

    SCENARIO: App container tries to connect to "localhost:5432"

    1. Your .NET app calls NpgsqlConnection.Open() with Host=localhost
    2. The TCP stack resolves "localhost" to 127.0.0.1
    3. 127.0.0.1 is the LOOPBACK interface of the CURRENT container
    4. The current container is your .NET app, NOT PostgreSQL
    5. No process is listening on port 5432 in the app container
    6. Connection refused. Application crashes.

    SCENARIO: App container tries to connect to "postgres_db:5432"
    (both on the same custom Docker network)

    1. Your .NET app calls NpgsqlConnection.Open() with Host=postgres_db
    2. The TCP stack resolves "postgres_db" via Docker's DNS (127.0.0.11)
    3. Docker DNS returns 172.18.0.3 (the PostgreSQL container's IP)
    4. TCP connection is made to 172.18.0.3:5432
    5. PostgreSQL is listening on 0.0.0.0:5432 inside its container
    6. Connection succeeds.

CRITICAL: PostgreSQL inside its container must listen on 0.0.0.0, not 127.0.0.1. The official PostgreSQL Docker image already configures this. But if you run a custom database container, verify the listen_addresses setting.


3.4 WHAT DOCKER COMPOSE ACTUALLY DOES INTERNALLY
--------------------------------------------------

Docker Compose is NOT a different technology from Docker. It is a tool that reads a YAML file and translates it into Docker API calls. Everything docker-compose does, you could do manually with docker commands.

When you run docker-compose up with this file:

    services:
      db:
        image: postgres:16
        environment:
          POSTGRES_USER: myuser
          POSTGRES_PASSWORD: mypassword
          POSTGRES_DB: mydb
        ports:
          - "5432:5432"
        volumes:
          - pgdata:/var/lib/postgresql/data

      api:
        build: ./MyService
        ports:
          - "8080:8080"
        environment:
          ConnectionStrings__DefaultConnection: "Host=db;Port=5432;Database=mydb;Username=myuser;Password=mypassword"
        depends_on:
          - db

    volumes:
      pgdata:

Docker Compose does the following internally:

    STEP 1: Creates a network named "<project>_default"
            Equivalent to: docker network create myproject_default

    STEP 2: Creates a named volume "pgdata"
            Equivalent to: docker volume create myproject_pgdata

    STEP 3: Pulls/builds images
            For db: Pulls postgres:16 if not cached
            For api: Runs docker build in ./MyService

    STEP 4: Creates and starts containers
            For db:
                docker run \
                    --name myproject-db-1 \
                    --network myproject_default \
                    -e POSTGRES_USER=myuser \
                    -e POSTGRES_PASSWORD=mypassword \
                    -e POSTGRES_DB=mydb \
                    -p 5432:5432 \
                    -v myproject_pgdata:/var/lib/postgresql/data \
                    postgres:16

            For api:
                docker run \
                    --name myproject-api-1 \
                    --network myproject_default \
                    -e "ConnectionStrings__DefaultConnection=Host=db;..." \
                    -p 8080:8080 \
                    myproject-api:latest

    STEP 5: Attaches stdout/stderr of all containers to your terminal

KEY INSIGHT: The service name ("db", "api") becomes the hostname on the Docker network. Your API service connects to PostgreSQL using Host=db because Docker Compose named the PostgreSQL container's network alias "db".


3.5 VOLUMES -- WHY DATABASE DATA DISAPPEARS
----------------------------------------------

Container filesystems are EPHEMERAL. When a container is removed (docker rm), its filesystem is gone. Every container starts fresh from the image.

For a web API, this is fine. Your app is stateless; state lives in the database.

For a database, this is catastrophic. Without volumes, every docker-compose down followed by docker-compose up gives you an empty database.

HOW VOLUMES WORK:

    A volume is a directory on the HOST filesystem that is mounted into the container at a specific path.

    HOST FILESYSTEM                     CONTAINER FILESYSTEM
    /var/lib/docker/volumes/            /var/lib/postgresql/data/
    myproject_pgdata/_data/     <--->   (PostgreSQL data directory)
        base/                               base/
        global/                             global/
        pg_wal/                             pg_wal/

    When PostgreSQL writes data inside the container at /var/lib/postgresql/data,
    it is actually writing to the host at /var/lib/docker/volumes/myproject_pgdata/_data/

    When the container is destroyed and recreated, Docker mounts the same volume.
    PostgreSQL sees its data from the previous run.

TYPES OF VOLUMES:

    Named volumes (recommended for databases):
        volumes:
          - pgdata:/var/lib/postgresql/data

        Docker manages the storage location. Survives container removal.
        Lives at /var/lib/docker/volumes/pgdata/_data on the host.

    Bind mounts (useful for development):
        volumes:
          - ./init-scripts:/docker-entrypoint-initdb.d

        Maps a specific host directory into the container.
        Useful for mounting SQL init scripts, source code for hot reload, etc.

    Anonymous volumes:
        volumes:
          - /var/lib/postgresql/data

        Docker creates a volume with a random hash name.
        Hard to manage. Avoid for databases.

WHAT WOULD BREAK WITHOUT VOLUMES:

    1. docker-compose down removes containers
    2. docker-compose up creates new containers from images
    3. PostgreSQL starts with a fresh, empty data directory
    4. All tables, rows, sequences, indexes -- gone
    5. Your application starts getting "relation does not exist" errors
    6. You realize your demo data from yesterday is permanently lost

IN PRODUCTION: You do NOT use Docker volumes for databases. You use managed services like AWS RDS. RDS handles data persistence, backups, replication, and failover. Docker volumes are for LOCAL DEVELOPMENT ONLY.


3.6 CONNECTION STRING BEST PRACTICES INSIDE CONTAINERS
--------------------------------------------------------

    GOOD:
        ConnectionStrings__DefaultConnection=Host=db;Port=5432;Database=mydb;Username=myuser;Password=mypassword

    Where "db" is the service name in docker-compose.yml. Docker DNS resolves it.

    BAD:
        Host=localhost       --> connects to self, not to database container
        Host=172.18.0.3      --> hardcoded IP, changes on every docker-compose up
        Host=host.docker.internal  --> works on Mac/Windows Docker Desktop only, not in production

BEST PRACTICES:

    1. Use the service name as the hostname (e.g., Host=db)
    2. Pass connection strings as environment variables, not hardcoded in appsettings.json
    3. Keep appsettings.json with development defaults (localhost) for running outside Docker
    4. Override via environment in docker-compose.yml and ECS task definitions
    5. Use Npgsql connection pooling settings: Pooling=true;Minimum Pool Size=5;Maximum Pool Size=20
    6. Add connection retry logic in Program.cs:

        builder.Services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString, npgsqlOptions =>
                npgsqlOptions.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(30),
                    errorCodesToAdd: null)));

    This handles the case where your app starts before PostgreSQL is ready.


THINKING EXERCISE -- PHASE 3:

    1. You run docker-compose up. Your API starts and immediately crashes with 
       "connection refused" to the database. The database container shows it is still 
       "initializing." What is happening, and how do you fix it?

    2. You use docker-compose down and then docker-compose up. Your database is empty. 
       Last time it had data. What did you forget?

    3. Your connection string uses Host=db. It works from within Docker Compose. 
       But when you run your API outside Docker (dotnet run) for debugging, 
       connecting to the same PostgreSQL container, what should Host be?


=========================================
PHASE 4 -- MULTI-SERVICE ARCHITECTURE WITH DOCKER COMPOSE
=========================================


4.1 RUNNING MULTIPLE MICROSERVICES PLUS POSTGRESQL
----------------------------------------------------

Here is a realistic docker-compose.yml for a system with two microservices and a shared database:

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
          - ./init-scripts:/docker-entrypoint-initdb.d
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
          ASPNETCORE_ENVIRONMENT: Development
          ConnectionStrings__DefaultConnection: "Host=db;Port=5432;Database=loyaltydb;Username=admin;Password=secretpassword"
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
          ASPNETCORE_ENVIRONMENT: Development
          ConnectionStrings__DefaultConnection: "Host=db;Port=5432;Database=loyaltydb;Username=admin;Password=secretpassword"
          Services__RewardsServiceUrl: "http://rewards-service:8080"
        depends_on:
          db:
            condition: service_healthy
          rewards-service:
            condition: service_started

    volumes:
      pgdata:

KEY OBSERVATIONS:

    PORT MAPPING:
        Both services listen on port 8080 INSIDE their containers (each has its own network namespace).
        But they map to DIFFERENT HOST PORTS: 8081 and 8082.
        There is no conflict because 8080 inside each container is independent.

            Host:8081 --> rewards-service container:8080
            Host:8082 --> points-service container:8080

    BUILD CONTEXT:
        The build context is "." (the repository root), but each service has its own Dockerfile.
        This allows the Dockerfile to COPY shared projects that live outside the service directory.

    INIT SCRIPTS:
        ./init-scripts is bind-mounted to /docker-entrypoint-initdb.d in the PostgreSQL container.
        PostgreSQL automatically executes .sql files in this directory on FIRST STARTUP ONLY (when the data directory is empty).


4.2 SERVICE-TO-SERVICE COMMUNICATION
--------------------------------------

When points-service needs to call rewards-service, it uses the service name as the hostname:

    Services__RewardsServiceUrl: "http://rewards-service:8080"

Note: it uses port 8080, the INTERNAL container port, NOT 8081 (the host-mapped port). Service-to-service communication happens on the Docker network, not through the host.

    WRONG:  http://rewards-service:8081   (8081 is the host mapping, not the container port)
    WRONG:  http://localhost:8081          (localhost is the calling container itself)
    RIGHT:  http://rewards-service:8080   (service name + internal port)

Inside your .NET code, you would use HttpClient to call:

    var rewardsClient = httpClientFactory.CreateClient();
    var response = await rewardsClient.GetAsync("http://rewards-service:8080/api/rewards");

Or better, configure it via IHttpClientFactory with the URL injected from environment variables:

    builder.Services.AddHttpClient("RewardsService", client =>
    {
        client.BaseAddress = new Uri(builder.Configuration["Services:RewardsServiceUrl"]);
    });


4.3 CONTAINER DNS RESOLUTION (DEEPER)
---------------------------------------

When docker-compose creates the network, every service gets two DNS entries:
    1. The service name: "rewards-service" resolves to the container's IP
    2. The container name: "myproject-rewards-service-1" also resolves

If you scale a service (replicas: 3), the service name resolves to ALL container IPs in round-robin fashion. This is Docker's built-in load balancing for development.

    docker compose up --scale rewards-service=3

    DNS lookup for "rewards-service" might return:
        172.18.0.4
        172.18.0.5
        172.18.0.6

    Each HTTP request from points-service to "rewards-service" goes to a different instance.

This is a rudimentary load balancer. In production (ECS), you would use an Application Load Balancer (ALB) instead of DNS round-robin.


4.4 STARTUP ORDERING PROBLEMS
-------------------------------

depends_on controls the ORDER in which containers start, but by default it only waits for the container to be CREATED, not for the application inside to be READY.

    depends_on:
      - db

This means: Start the db container before starting my container. But PostgreSQL takes several seconds to initialize (create system tables, create the specified database, run init scripts). Your .NET app might start and try to connect before PostgreSQL is accepting connections.

RESULT: Npgsql throws "connection refused" and your app crashes.

SOLUTIONS:

    SOLUTION 1: Health checks with condition (recommended in Compose):

        depends_on:
          db:
            condition: service_healthy

        Combined with a health check on db:
        healthcheck:
          test: ["CMD-SHELL", "pg_isready -U admin -d loyaltydb"]
          interval: 5s
          timeout: 5s
          retries: 5

        Docker Compose waits until the db health check passes before starting your service.

    SOLUTION 2: Retry logic in the application (recommended for production):

        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(connectionString, o =>
                o.EnableRetryOnFailure(5, TimeSpan.FromSeconds(10), null)));

        Your app starts, fails to connect, retries 5 times with 10-second delays.
        This is ESSENTIAL for production because in ECS there is no depends_on.
        Your app must handle the database being temporarily unavailable.

    SOLUTION 3: Wait script (bash-based, sometimes used):

        entrypoint: ["./wait-for-it.sh", "db:5432", "--", "dotnet", "MyService.dll"]

        A script that polls the port until PostgreSQL responds, then starts the app.
        Works but adds complexity. Prefer application-level retries.

WHAT HAPPENS IN ECS:

    There is NO depends_on in ECS. Containers in a task start simultaneously.
    If your app cannot handle the database being unavailable for a few seconds at startup,
    it will crash, ECS will restart it, it will crash again, and enter a restart loop.

    This is why retry logic is NOT optional. It is required for production.


4.5 HEALTH CHECKS AND RETRIES
-------------------------------

Health checks serve two purposes:
    1. Tell Docker/ECS whether your container is working correctly
    2. Enable dependency ordering (in Compose) and traffic routing (in ECS)

FOR POSTGRESQL (in docker-compose):

    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U admin -d loyaltydb"]
      interval: 5s       # Check every 5 seconds
      timeout: 5s        # Fail if check takes longer than 5 seconds
      retries: 5         # Container is "unhealthy" after 5 consecutive failures
      start_period: 10s  # Grace period after container start

FOR YOUR .NET MICROSERVICE (in docker-compose):

    healthcheck:
      test: ["CMD", "curl", "-f", "http://localhost:8080/health"]
      interval: 10s
      timeout: 5s
      retries: 3

    This requires curl installed in the container (which the aspnet image does not have by default).

    Alternative without curl:

    healthcheck:
      test: ["CMD", "dotnet", "MyService.dll", "--health-check"]

    Or better, use wget which IS available in Debian-based images:
    healthcheck:
      test: ["CMD-SHELL", "wget --no-verbose --tries=1 --spider http://localhost:8080/health || exit 1"]

FOR .NET HEALTH CHECK ENDPOINT:

    In Program.cs:
        builder.Services.AddHealthChecks()
            .AddNpgsql(connectionString)
            .AddCheck("self", () => HealthCheckResult.Healthy());

        app.MapHealthChecks("/health");

    This endpoint returns:
        200 OK with "Healthy" if the app AND database connection are working
        503 Service Unavailable with "Unhealthy" if either fails

    In ECS, the load balancer uses this health check endpoint to decide whether to send
    traffic to this container. If unhealthy, the container is deregistered from the target
    group and ECS replaces it.


THINKING EXERCISE -- PHASE 4:

    1. You add a third microservice to docker-compose. It needs to call both
       rewards-service and points-service. What environment variables do you set,
       and what ports do you use in the URLs?

    2. You run docker compose up --scale rewards-service=3. You notice that
       points-service sometimes gets errors when calling rewards-service. One of the
       three instances has a bug. Why is this hard to debug, and what would you do
       differently in production?

    3. Your docker-compose has depends_on with condition: service_healthy. But you
       deploy to ECS and the app keeps crashing at startup. Why?

    4. You have a health check endpoint that checks the database connection.
       The database goes down temporarily. Your health check returns 503. What happens
       in Docker Compose vs. what happens in ECS?


END OF PART 2
--------------
Continues in Part 3 with Phase 5 (Preparing Image for Production) and Phase 6 (Shipping to AWS ECS).
