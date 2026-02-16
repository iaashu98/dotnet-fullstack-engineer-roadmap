DOCKER_ECS_MASTERY_GUIDE.txt
FILE PART 1 OF 4

=========================================
PHASE 1 -- CONTAINER FUNDAMENTALS (MENTAL MODEL)
=========================================


1.1 WHAT IS A CONTAINER, REALLY?
---------------------------------

Forget the textbook definition. Here is what a container actually is:

A container is a regular Linux process (or group of processes) that has been isolated from other processes using two kernel features: namespaces and cgroups.

That is it. There is no hypervisor. There is no separate operating system loaded. When you run a .NET 8 application inside a Docker container, the Linux kernel on the host machine is the same kernel executing your application code. The container just cannot see or touch anything outside its sandbox.

Think of it this way:

    HOST MACHINE (Linux Kernel)
    |
    |-- Process A (your .NET app, inside container)
    |       Can see: its own filesystem, its own network stack, its own PIDs
    |       Cannot see: Process B, host filesystem, host network
    |
    |-- Process B (PostgreSQL, inside another container)
    |       Can see: its own filesystem, its own network stack, its own PIDs
    |       Cannot see: Process A, host filesystem, host network
    |
    |-- Process C (some host process, not containerized)
            Can see: everything, including containers' processes via PID namespace

Namespaces provide isolation:
    - PID namespace: container thinks its main process is PID 1
    - Network namespace: container gets its own IP address, port space, routing table
    - Mount namespace: container sees its own filesystem tree
    - UTS namespace: container can have its own hostname
    - IPC namespace: inter-process communication is isolated
    - User namespace: container can have its own user/group mappings

Cgroups provide resource limits:
    - How much CPU the container can use
    - How much memory the container can use
    - I/O bandwidth limits

WHY THIS MATTERS TO YOU AS A .NET DEVELOPER:

When your ASP.NET Core app runs inside a container and listens on port 5000, it is listening on port 5000 inside its own network namespace. The host machine has no idea about that port unless you explicitly map it. This is why you need -p 8080:5000 when running docker run. You are creating a bridge between the host network namespace and the container network namespace.

WHAT WOULD BREAK WITHOUT THIS UNDERSTANDING:

You would wonder why your app "works on my machine" but cannot be reached when containerized. You would add EXPOSE in the Dockerfile and assume it opens ports (it does not). You would not understand why two containers running on port 5000 do not conflict -- they each have their own network namespace.


1.2 HOW IS A CONTAINER DIFFERENT FROM A VM?
---------------------------------------------

A virtual machine runs an entire operating system on top of a hypervisor. The hypervisor emulates hardware. Each VM has its own kernel, its own init system, its own drivers.

    VM ARCHITECTURE                    CONTAINER ARCHITECTURE
    +-----------------+                +-----------------+
    |   Your App      |                |   Your App      |
    +-----------------+                +-----------------+
    |   Guest OS      |                |   Container     |
    |   (full kernel) |                |   Runtime       |
    +-----------------+                +-----------------+
    |   Hypervisor    |                |   Host OS       |
    +-----------------+                |   (shared       |
    |   Host OS       |                |    kernel)      |
    +-----------------+                +-----------------+
    |   Hardware      |                |   Hardware      |
    +-----------------+                +-----------------+

Practical differences that affect your daily work:

    PROPERTY            VM                  CONTAINER
    -------------------------------------------------------
    Startup time        30-60 seconds       < 1 second
    Image size          GBs                 MBs (if optimized)
    Resource overhead   High (full OS)      Minimal
    Isolation level     Strong (hw-level)   Process-level
    Density per host    10-20 VMs           100s of containers
    Kernel              Own kernel          Shared with host

WHY THIS MATTERS:

When ECS runs your container on Fargate, it still launches a lightweight VM (Firecracker) per task for security isolation between tenants. But YOUR application does not know or care. It behaves like a container. Fargate uses the VM as a security boundary, not as a deployment artifact. Understanding this distinction helps you reason about the actual security and performance characteristics of your deployment.


1.3 WHAT IS AN IMAGE?
-----------------------

An image is a frozen snapshot of a filesystem plus some metadata (what command to run, what user to run as, what environment variables to set).

Think of it as a template. When you build a Docker image from your .NET project, you are creating a package that contains:
    - The .NET 8 runtime
    - Your compiled DLLs
    - Your appsettings.json
    - Any other files you explicitly copied in
    - Instructions on how to start the application

An image is NOT a running thing. It is a blueprint. You create containers FROM images.

Analogy: An image is like a class definition. A container is like an instance of that class. You can create multiple containers from the same image, just like multiple object instances from one class.

    Image: myapp:v1.0
        |
        +-- Container 1 (running, assigned IP 172.17.0.2)
        +-- Container 2 (running, assigned IP 172.17.0.3)
        +-- Container 3 (stopped)


1.4 WHAT IS A LAYER?
----------------------

This is where Docker gets clever. An image is not one flat file. It is built as a stack of read-only layers, each layer representing a change to the filesystem.

Every instruction in your Dockerfile that modifies the filesystem creates a new layer:

    FROM mcr.microsoft.com/dotnet/sdk:8.0     --> Layer 1: The SDK base image (many sublayers)
    WORKDIR /app                               --> Layer 2: Creates /app directory
    COPY *.csproj .                            --> Layer 3: Adds project files
    RUN dotnet restore                         --> Layer 4: Adds NuGet packages
    COPY . .                                   --> Layer 5: Adds all source code
    RUN dotnet publish -c Release -o /out      --> Layer 6: Adds compiled output

Here is the critical insight: Docker caches layers. If nothing changed in Layer 3, Docker reuses the cached version and only rebuilds from Layer 4 onward if Layer 4's inputs changed.

    BUILD 1 (first time):
    Layer 1  [DOWNLOAD]
    Layer 2  [CREATE]
    Layer 3  [COPY project files]
    Layer 4  [RESTORE packages]  <-- takes 30+ seconds
    Layer 5  [COPY source]
    Layer 6  [PUBLISH]

    BUILD 2 (only changed C# code, not csproj):
    Layer 1  [CACHED]
    Layer 2  [CACHED]
    Layer 3  [CACHED]       <-- csproj unchanged, cache hit
    Layer 4  [CACHED]       <-- restore not needed, cache hit
    Layer 5  [COPY source]  <-- source changed, cache miss
    Layer 6  [PUBLISH]      <-- must rebuild from here

THIS IS WHY WE COPY CSPROJ SEPARATELY FROM THE REST OF THE CODE. If we did COPY . . first (copying everything including source), then any code change would invalidate the restore layer and Docker would re-download all NuGet packages every single build. That turns a 5-second rebuild into a 45-second rebuild.

WHAT WOULD BREAK:

If you put COPY . . before RUN dotnet restore, every single code change triggers a full NuGet restore. In CI/CD pipelines running dozens of builds per day, you waste enormous amounts of time and bandwidth.


1.5 WHY MULTI-STAGE BUILDS EXIST IN .NET
-------------------------------------------

The .NET SDK image (mcr.microsoft.com/dotnet/sdk:8.0) is approximately 900MB. It contains compilers, MSBuild, NuGet CLI, and everything needed to BUILD your application.

The .NET ASP.NET runtime image (mcr.microsoft.com/dotnet/aspnet:8.0) is approximately 220MB. It contains only what is needed to RUN your application.

Your compiled application does not need the compiler at runtime. Shipping the SDK image to production is like shipping the factory along with the car.

Multi-stage builds solve this:

    Stage 1 (build): Use SDK image, compile everything
    Stage 2 (runtime): Use ASP.NET runtime image, copy only the compiled output from Stage 1

    STAGE 1 -- "build"
    +---------------------------------------------+
    |  SDK Image (~900MB)                         |
    |  + Your source code                         |
    |  + NuGet packages                           |
    |  + Compiled DLLs (dotnet publish output)    |
    +---------------------------------------------+
          |
          | COPY --from=build /out ./
          v
    STAGE 2 -- "runtime" (FINAL IMAGE)
    +---------------------------------------------+
    |  ASP.NET Runtime Image (~220MB)             |
    |  + Compiled DLLs only                       |
    +---------------------------------------------+

The final image is ONLY Stage 2. Stage 1 is discarded. Your final production image is 220MB + your DLLs, not 900MB + your DLLs + your source code.

WHAT WOULD BREAK:

Without multi-stage builds, your production image contains:
    - The full .NET SDK (attack surface)
    - Your original source code (intellectual property risk)
    - Build tools that could be exploited
    - An image 4x larger than necessary, meaning slower pulls, slower deployments, more ECS costs

THINKING EXERCISE:

You have a microservices system with 6 services. Each deploys 10 times per day. With a 900MB image, you transfer 54GB of images per day. With a 250MB image, you transfer 15GB. On AWS, data transfer costs money. In ECS, larger images mean slower task startup. In a rolling deployment, slower startup means longer deployment windows and more risk of serving mixed versions.


1.6 WHAT PROBLEM DOES DOCKER ACTUALLY SOLVE IN DISTRIBUTED SYSTEMS?
---------------------------------------------------------------------

Before Docker, deploying a .NET application to a server meant:
    1. Install the correct .NET runtime version on the server
    2. Install any OS-level dependencies
    3. Copy your application files
    4. Configure IIS or reverse proxy
    5. Set environment variables
    6. Hope that nothing conflicts with other apps on the same server

Now multiply this by 6 microservices, each potentially needing different runtime versions, each with different dependencies. And you have 3 environments: dev, staging, production.

Docker solves this by packaging the runtime WITH the application. The image IS the deployment artifact. The same image that passed tests in CI is the same image that runs in production. There is no "but it worked in staging" because the image bytes are identical.

For distributed systems specifically, Docker solves:

    PROBLEM                           DOCKER SOLUTION
    -----------------------------------------------------------------------
    "Works on my machine"             Same image everywhere
    Runtime version conflicts         Each container has its own runtime
    Port conflicts between services   Each container has its own network namespace
    Environment parity                docker-compose replicates production locally
    Service isolation                 One container crash does not kill others
    Dependency management             Everything packaged in the image
    Reproducible builds               Dockerfile IS the build specification
    Scaling                           Run N copies of the same image

ARCHITECTURAL INSIGHT:

Docker itself does NOT solve orchestration. It does not solve service discovery. It does not solve load balancing across multiple instances. It does not solve secrets management. These are the problems that Docker Compose (locally) and ECS/Kubernetes (production) solve on top of Docker.

When you use docker-compose up locally, you are running a lightweight orchestrator. When you deploy to ECS, Amazon is running an industrial-grade orchestrator. The container images are the same. The orchestration layer changes.


=========================================
PHASE 2 -- DOCKERIZING A SINGLE .NET 8 MICROSERVICE
=========================================


2.1 THE DOCKERFILE, LINE BY LINE
----------------------------------

Here is a production-grade Dockerfile for an ASP.NET Core 8 microservice. Every line is explained.

    # ------ STAGE 1: BUILD ------
    FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
    WORKDIR /src

    # Copy only the project file first (for layer caching)
    COPY ["MyService/MyService.csproj", "MyService/"]
    RUN dotnet restore "MyService/MyService.csproj"

    # Now copy everything else
    COPY . .
    WORKDIR /src/MyService
    RUN dotnet publish -c Release -o /app/publish --no-restore

    # ------ STAGE 2: RUNTIME ------
    FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
    WORKDIR /app

    EXPOSE 8080

    # Create a non-root user
    RUN adduser --disabled-password --gecos "" appuser
    USER appuser

    COPY --from=build /app/publish .
    ENTRYPOINT ["dotnet", "MyService.dll"]

Now let us dissect every single line.


2.2 FROM -- THE BASE IMAGE
-----------------------------

    FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build

This pulls the official .NET 8 SDK image from Microsoft Container Registry (mcr.microsoft.com). The "AS build" gives this stage a name so we can reference it later.

The SDK image is based on Debian Linux. It contains:
    - The .NET 8 SDK
    - The .NET 8 runtime
    - MSBuild
    - NuGet
    - Linux system libraries

You can also use Alpine-based images for smaller size:
    mcr.microsoft.com/dotnet/sdk:8.0-alpine

    IMAGE VARIANT        SIZE       TRADEOFF
    -----------------------------------------------------------
    sdk:8.0 (Debian)     ~900MB     Full glibc, widest compatibility
    sdk:8.0-alpine       ~500MB     Uses musl libc, some packages may not work
    aspnet:8.0           ~220MB     Runtime only, Debian-based
    aspnet:8.0-alpine    ~110MB     Smallest, but musl libc
    runtime-deps:8.0     ~120MB     For self-contained publish, no .NET runtime

WHY THIS MATTERS:

If your .NET app uses native libraries (like certain cryptography or image processing packages), they may be compiled against glibc and will fail on Alpine (which uses musl). Always test with Alpine before committing to it.


2.3 WORKDIR -- SETTING THE DIRECTORY
--------------------------------------

    WORKDIR /src

This sets the current working directory inside the container. If the directory does not exist, Docker creates it. All subsequent commands (COPY, RUN) execute relative to this directory.

Think of WORKDIR like cd, except it also creates the directory and persists across layers.

Without WORKDIR, all your files would land in the root directory (/), making the filesystem messy and harder to debug when you need to exec into a running container.


2.4 WHY WE COPY CSPROJ SEPARATELY
------------------------------------

    COPY ["MyService/MyService.csproj", "MyService/"]
    RUN dotnet restore "MyService/MyService.csproj"

This is the single most important optimization in a .NET Dockerfile.

Here is the logic:

    Your .csproj file changes RARELY (only when you add/remove NuGet packages).
    Your source code changes FREQUENTLY (every single commit).

    If we copy csproj FIRST and restore FIRST, Docker caches the restore layer.
    On subsequent builds where only C# code changed, Docker skips the restore entirely.

If you had a solution with shared projects:

    COPY ["MyService/MyService.csproj", "MyService/"]
    COPY ["SharedLibrary/SharedLibrary.csproj", "SharedLibrary/"]
    RUN dotnet restore "MyService/MyService.csproj"

You must copy ALL project files that the restore graph needs. If MyService references SharedLibrary, dotnet restore needs SharedLibrary.csproj to resolve the project reference.

WHAT WOULD BREAK IF YOU DID COPY . . INSTEAD:

    COPY . .                           <-- copies everything including source
    RUN dotnet restore                 <-- restores packages

    On next build where only Program.cs changed:
    COPY . .                           <-- cache MISS (source changed)
    RUN dotnet restore                 <-- must re-execute (previous layer invalidated)

Every code change triggers a full NuGet restore. In a microservice with 50+ packages, that is 20-40 seconds wasted per build.


2.5 RUN DOTNET PUBLISH
------------------------

    COPY . .
    WORKDIR /src/MyService
    RUN dotnet publish -c Release -o /app/publish --no-restore

After restoring, we copy all remaining source code, change to the service directory, and publish.

    -c Release        : Build in Release configuration (optimizations on, debug symbols stripped)
    -o /app/publish    : Output the published artifacts to /app/publish
    --no-restore       : Skip restore because we already did it (avoids double restore)

The publish command produces a self-contained or framework-dependent deployment. By default (without --self-contained), it produces framework-dependent output, meaning the target machine needs the .NET runtime. This is fine because our runtime stage has the aspnet:8.0 image which includes the runtime.

Published output contains:
    - MyService.dll (your compiled application)
    - MyService.deps.json (dependency manifest)
    - MyService.runtimeconfig.json (runtime configuration)
    - All referenced NuGet package DLLs
    - appsettings.json (if your project outputs it)
    - wwwroot/ (if applicable, for static files)


2.6 THE RUNTIME STAGE
-----------------------

    FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
    WORKDIR /app

This starts a FRESH stage. Nothing from the build stage exists here unless we explicitly copy it with COPY --from=build. The aspnet image contains only the ASP.NET Core runtime, not the SDK.


2.7 WHAT EXPOSE ACTUALLY DOES (AND DOES NOT DO)
--------------------------------------------------

    EXPOSE 8080

EXPOSE does NOT open a port. It does NOT make your application accessible. It is purely DOCUMENTATION. It tells anyone reading the Dockerfile (and tools like docker-compose) that the application inside this container expects to receive traffic on port 8080.

What actually opens ports:
    - docker run -p 8080:8080 (maps host port to container port)
    - docker-compose ports: section
    - ECS task definition portMappings

If you remove EXPOSE, your application still works exactly the same. The port is bound by your application code, not by the Dockerfile.

However, EXPOSE is useful because:
    1. docker-compose can auto-map exposed ports
    2. Tools and documentation parsers use it
    3. It communicates intent to other developers

NOTE ON .NET 8 DEFAULT PORT:

Starting with .NET 8, the default port for ASP.NET Core applications in containers changed from port 80 to port 8080. Microsoft made this change to support running as non-root users (binding to ports below 1024 requires root on Linux).

If you are migrating from .NET 6 or 7, your apps defaulted to port 80. In .NET 8, the ASPNETCORE_HTTP_PORTS environment variable defaults to 8080 in the official container images. This is set in the base image itself.


2.8 NON-ROOT USER
-------------------

    RUN adduser --disabled-password --gecos "" appuser
    USER appuser

By default, processes in Docker containers run as root. This is a security risk. If an attacker exploits a vulnerability in your .NET app and escapes the container (container breakout), they would have root access on the host.

Running as a non-root user limits the blast radius. Even if compromised, the attacker has limited permissions.

    --disabled-password  : No password login (container should not have SSH anyway)
    --gecos ""           : Skip the full name/room/phone prompts

The USER instruction switches all subsequent commands (including ENTRYPOINT) to run as this user.

WHAT WOULD BREAK:

If your application tries to write to directories owned by root (like /var/log or /etc), it will fail with permission denied. Make sure your application writes only to directories the appuser owns (like /app or /tmp).

NOTE: Starting with .NET 8 images, Microsoft includes a built-in non-root user called "app" in the base images. You can simply use:

    USER app

instead of creating your own user. Check the specific image documentation.


2.9 COPY FROM BUILD STAGE
---------------------------

    COPY --from=build /app/publish .

This is the multi-stage bridge. It copies the compiled output from the build stage's /app/publish directory into the current directory (/app in the runtime stage).

The key insight: only the compiled DLLs and runtime config files are copied. The source code, SDK tools, NuGet cache, and intermediate build artifacts stay in the build stage and never appear in the final image.


2.10 ENTRYPOINT VS CMD
-------------------------

    ENTRYPOINT ["dotnet", "MyService.dll"]

ENTRYPOINT defines the command that runs when the container starts. The exec form (JSON array) is preferred over shell form because:

    Exec form:  ENTRYPOINT ["dotnet", "MyService.dll"]
        - dotnet is PID 1
        - Receives signals directly (SIGTERM for graceful shutdown)
        - No shell process wrapping

    Shell form: ENTRYPOINT dotnet MyService.dll
        - Runs as /bin/sh -c "dotnet MyService.dll"
        - Shell is PID 1, NOT your application
        - Shell may not forward SIGTERM to your application
        - Your app does not shut down gracefully

ALWAYS USE EXEC FORM FOR .NET APPLICATIONS.

The difference between ENTRYPOINT and CMD:
    - ENTRYPOINT: the command that always runs, cannot be easily overridden
    - CMD: default arguments to ENTRYPOINT, easily overridden at runtime

You can combine them:
    ENTRYPOINT ["dotnet"]
    CMD ["MyService.dll"]

This allows running: docker run myimage AnotherService.dll
But for production, a simple ENTRYPOINT is clearer and less error-prone.


2.11 HOW ENVIRONMENT VARIABLES FLOW INTO ASP.NET CORE
-------------------------------------------------------

ASP.NET Core's configuration system reads from multiple sources in this priority order (last wins):

    1. appsettings.json
    2. appsettings.{Environment}.json
    3. Environment variables
    4. Command-line arguments

Inside a container, environment variables are the primary way to configure your application.

HOW THEY MAP:

ASP.NET Core uses a double-underscore (__) convention to map environment variables to nested configuration.

    In appsettings.json:
    {
        "ConnectionStrings": {
            "DefaultConnection": "Host=localhost;Database=mydb"
        },
        "Logging": {
            "LogLevel": {
                "Default": "Information"
            }
        }
    }

    As environment variables:
    ConnectionStrings__DefaultConnection=Host=pgserver;Database=mydb
    Logging__LogLevel__Default=Warning

HOW TO SET THEM:

    In docker run:
        docker run -e "ConnectionStrings__DefaultConnection=Host=db;..." myimage

    In docker-compose.yml:
        environment:
          - ConnectionStrings__DefaultConnection=Host=db;...

    In ECS task definition:
        "environment": [
            {"name": "ConnectionStrings__DefaultConnection", "value": "Host=..."}
        ]

    From AWS Secrets Manager (in ECS):
        "secrets": [
            {"name": "ConnectionStrings__DefaultConnection", "valueFrom": "arn:aws:secretsmanager:..."}
        ]

WHAT WOULD BREAK:

If you hardcode connection strings in appsettings.json pointing to "localhost", your container will try to connect to its own loopback interface, where there is no PostgreSQL running. Environment variables allow the same image to work in dev (connecting to a Docker PostgreSQL) and production (connecting to RDS) without rebuilding.


2.12 HOW ASP.NET CORE BINDS TO PORTS INSIDE A CONTAINER
----------------------------------------------------------

Your .NET 8 app needs to listen on the correct interface and port inside the container.

CRITICAL RULE: Your app must bind to 0.0.0.0 (all interfaces), NOT 127.0.0.1 (localhost only).

If it binds to 127.0.0.1, it only accepts connections from inside the container itself. No external traffic can reach it. This is the number one mistake developers make.

How to control the binding:

    Option 1: Environment variable (preferred in containers)
        ASPNETCORE_URLS=http://+:8080

    Option 2: In .NET 8 container images, default is already 8080
        The base image sets ASPNETCORE_HTTP_PORTS=8080

    Option 3: In Program.cs
        builder.WebHost.UseUrls("http://+:8080");

    Option 4: Via Kestrel configuration in appsettings.json
        "Kestrel": {
            "Endpoints": {
                "Http": {
                    "Url": "http://0.0.0.0:8080"
                }
            }
        }

The "+" and "0.0.0.0" both mean "listen on all network interfaces."

WHAT WOULD BREAK:

If your app binds to localhost (127.0.0.1):
    - docker run -p 8080:8080 maps host port 8080 to container port 8080
    - Traffic arrives at the container's network interface (e.g., 172.17.0.2:8080)
    - But your app only listens on 127.0.0.1:8080
    - The traffic is NOT on the loopback interface, so the app ignores it
    - You get "connection refused" even though the container is running


THINKING EXERCISE -- PHASE 2:

Before moving on, answer these yourself:

    1. You have two microservices: OrdersService and PaymentsService. Both listen on port 8080. 
       Can you run them both in separate containers on the same host? Why or why not?

    2. You change a single line in OrdersService's Controller code and rebuild the Docker image. 
       Which layers get rebuilt and which are cached?

    3. Your deployment takes 2 minutes to pull the image. Your colleague shows you that the image 
       is 1.2GB. What is likely wrong, and how do you fix it?

    4. Your app works perfectly with "docker run" but returns "connection refused" when accessed 
       from another machine on the same network. What is the first thing you check?


END OF PART 1
--------------
Continues in Part 2 with Phase 3 (PostgreSQL in Docker) and Phase 4 (Multi-Service Architecture with Docker Compose).
