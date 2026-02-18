# Section 1: Container Fundamentals (Mental Model)

> **Part 1 of 4** — Phase 1 & 2: Docker and AWS ECS  
> From mental models to production-grade Dockerfiles for .NET 8

---

## Table of Contents

- [1.1 What Is a Container, Really?](#11-what-is-a-container-really)
- [1.2 How Is a Container Different From a VM?](#12-how-is-a-container-different-from-a-vm)
- [1.3 What Is an Image?](#13-what-is-an-image)
- [1.4 What Is a Layer?](#14-what-is-a-layer)
- [1.5 Why Multi-Stage Builds Exist in .NET](#15-why-multi-stage-builds-exist-in-net)
- [1.6 What Problem Does Docker Actually Solve?](#16-what-problem-does-docker-actually-solve-in-distributed-systems)
- [2.1 The Dockerfile, Line by Line](#21-the-dockerfile-line-by-line)
- [2.2 FROM — The Base Image](#22-from--the-base-image)
- [2.3 WORKDIR — Setting the Directory](#23-workdir--setting-the-directory)
- [2.4 Why We Copy csproj Separately](#24-why-we-copy-csproj-separately)
- [2.5 RUN dotnet publish](#25-run-dotnet-publish)
- [2.6 The Runtime Stage](#26-the-runtime-stage)
- [2.7 What EXPOSE Actually Does](#27-what-expose-actually-does-and-does-not-do)
- [2.8 Non-Root User](#28-non-root-user)
- [2.9 COPY --from=build](#29-copy-from-build-stage)
- [2.10 ENTRYPOINT vs CMD](#210-entrypoint-vs-cmd)
- [2.11 Environment Variables & Configuration](#211-how-environment-variables-flow-into-aspnet-core)
- [2.12 Port Binding](#212-how-aspnet-core-binds-to-ports-inside-a-container)

---

## 1.1 What Is a Container, Really?

Forget the textbook definition. Here is what a container actually is:

> **A container is a regular Linux process (or group of processes) that has been isolated from other processes using two kernel features: namespaces and cgroups.**

That is it. There is no hypervisor. There is no separate operating system loaded. When you run a .NET 8 application inside a Docker container, the Linux kernel on the host machine is the same kernel executing your application code. The container just cannot see or touch anything outside its sandbox.

Think of it this way:

```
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
```

**Namespaces provide isolation:**
- **PID namespace:** Container thinks its main process is PID 1.
- **Network namespace:** Container gets its own IP address, port space, routing table.
- **Mount namespace:** Container sees its own filesystem tree.
- **UTS namespace:** Container can have its own hostname.
- **IPC namespace:** Inter-process communication is isolated.
- **User namespace:** Container can have its own user/group mappings.

**Cgroups provide resource limits:**
- How much CPU the container can use.
- How much memory the container can use.
- I/O bandwidth limits.

**WHY THIS MATTERS TO YOU AS A .NET DEVELOPER:**
When your ASP.NET Core app runs inside a container and listens on port 5000, it is listening on port 5000 inside its own network namespace. The host machine has no idea about that port unless you explicitly map it. This is why you need `-p 8080:5000` when running `docker run`. You are creating a bridge between the host network namespace and the container network namespace.

---

## 1.2 How Is a Container Different From a VM?

A virtual machine runs an entire operating system on top of a hypervisor. The hypervisor emulates hardware. Each VM has its own kernel, its own init system, its own drivers.

```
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
```

**Practical differences that affect your daily work:**

| Property | VM | Container |
|----------|----|-----------|
| **Startup time** | 30–60 seconds | < 1 second |
| **Image size** | GBs | MBs (if optimized) |
| **Resource overhead** | High (full OS) | Minimal |
| **Isolation level** | Strong (hw-level) | Process-level |
| **Density per host** | 10–20 VMs | 100s of containers |
| **Kernel** | Own kernel | Shared with host |

**WHY THIS MATTERS:**
When ECS runs your container on Fargate, it still launches a lightweight VM (Firecracker) per task for security isolation between tenants. But YOUR application does not know or care. It behaves like a container. Fargate uses the VM as a security boundary, not as a deployment artifact. Understanding this distinction helps you reason about the actual security and performance characteristics of your deployment.

---

## 1.3 What Is an Image?

An image is a frozen snapshot of a filesystem plus some metadata (what command to run, what user to run as, what environment variables to set).

Think of it as a template. When you build a Docker image from your .NET project, you are creating a package that contains:
- The .NET 8 runtime
- Your compiled DLLs
- Your `appsettings.json`
- Any other files you explicitly copied in
- Instructions on how to start the application

**An image is NOT a running thing. It is a blueprint.** You create containers FROM images.

**Analogy:** An image is like a class definition. A container is like an instance of that class. You can create multiple containers from the same image, just like multiple object instances from one class.

```
Image: myapp:v1.0
    |
    +-- Container 1 (running, assigned IP 172.17.0.2)
    +-- Container 2 (running, assigned IP 172.17.0.3)
    +-- Container 3 (stopped)
```

---

## 1.4 What Is a Layer?

This is where Docker gets clever. An image is not one flat file. It is built as a stack of read-only layers, each layer representing a change to the filesystem.

Every instruction in your Dockerfile that modifies the filesystem creates a new layer:

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:8.0     --> Layer 1: The SDK base image (many sublayers)
WORKDIR /app                               --> Layer 2: Creates /app directory
COPY *.csproj .                            --> Layer 3: Adds project files
RUN dotnet restore                         --> Layer 4: Adds NuGet packages
COPY . .                                   --> Layer 5: Adds all source code
RUN dotnet publish -c Release -o /out      --> Layer 6: Adds compiled output
```

**Here is the critical insight:** Docker caches layers. If nothing changed in Layer 3, Docker reuses the cached version and only rebuilds from Layer 4 onward if Layer 4's inputs changed.

**BUILD 1 (first time):**
- Layer 1 [DOWNLOAD]
- Layer 2 [CREATE]
- Layer 3 [COPY project files]
- Layer 4 [RESTORE packages] `<-- takes 30+ seconds`
- Layer 5 [COPY source]
- Layer 6 [PUBLISH]

**BUILD 2 (only changed C# code, not csproj):**
- Layer 1 [CACHED]
- Layer 2 [CACHED]
- Layer 3 [CACHED] `<-- csproj unchanged, cache hit`
- Layer 4 [CACHED] `<-- restore not needed, cache hit`
- Layer 5 [COPY source] `<-- source changed, cache miss`
- Layer 6 [PUBLISH] `<-- must rebuild from here`

**THIS IS WHY WE COPY CSPROJ SEPARATELY FROM THE REST OF THE CODE.** If we did `COPY . .` first, then any code change would invalidate the restore layer and Docker would re-download all NuGet packages every single build. That turns a 5-second rebuild into a 45-second rebuild.

---

## 1.5 Why Multi-Stage Builds Exist in .NET

The .NET SDK image (`mcr.microsoft.com/dotnet/sdk:8.0`) is approximately 900MB. It contains compilers, MSBuild, NuGet CLI, and everything needed to BUILD your application.

The .NET ASP.NET runtime image (`mcr.microsoft.com/dotnet/aspnet:8.0`) is approximately 220MB. It contains only what is needed to RUN your application.

**Your compiled application does not need the compiler at runtime.** Shipping the SDK image to production is like shipping the factory along with the car.

**Multi-stage builds solve this:**
1. **Stage 1 (build):** Use SDK image, compile everything.
2. **Stage 2 (runtime):** Use ASP.NET runtime image, copy only the compiled output from Stage 1.

```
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
```

The final image is ONLY Stage 2. Stage 1 is discarded. Your final production image is 220MB + your DLLs, not 900MB + your DLLs + your source code.

**Thinking Exercise:**
You have a microservices system with 6 services. Each deploys 10 times per day. With a 900MB image, you transfer 54GB of images per day. With a 250MB image, you transfer 15GB. On AWS, data transfer costs money. In ECS, larger images mean slower task startup.

---

## 1.6 What Problem Does Docker Actually Solve in Distributed Systems?

Before Docker, deploying a .NET application meant installing runtimes, copying files, configuring IIS, and hoping nothing conflicted. Now multiply this by 6 microservices across 3 environments.

Docker packages the runtime WITH the application. The image IS the deployment artifact.

| Problem | Docker Solution |
|---------|-----------------|
| **"Works on my machine"** | Same image everywhere |
| **Runtime version conflicts** | Each container has its own runtime |
| **Port conflicts** | Each container has its own network namespace |
| **Environment parity** | `docker-compose` replicates production locally |
| **Service isolation** | One container crash does not kill others |
| **Dependency management** | Everything packaged in the image |
| **Reproducible builds** | Dockerfile IS the build specification |
| **Scaling** | Run N copies of the same image |

**Architectural Insight:** Docker itself does NOT solve orchestration, service discovery, load balancing, or secrets management. These are problems that Docker Compose (locally) and ECS/Kubernetes (production) solve.

---

# Section 2: Dockerizing a Single .NET 8 Microservice

## 2.1 The Dockerfile, Line by Line

Here is a production-grade Dockerfile for an ASP.NET Core 8 microservice.

```dockerfile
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
```

Now let us dissect every single line.

---

## 2.2 FROM — The Base Image

`FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build`

This pulls the official .NET 8 SDK image (Debian-based).

**Image Variants:**

| Image Variant | Size | Tradeoff |
|--------------|------|----------|
| `sdk:8.0` (Debian) | ~900MB | Full glibc, widest compatibility |
| `sdk:8.0-alpine` | ~500MB | Uses musl libc, some packages may not work |
| `aspnet:8.0` | ~220MB | Runtime only, Debian-based |
| `aspnet:8.0-alpine` | ~110MB | Smallest, but musl libc |
| `runtime-deps:8.0` | ~120MB | For self-contained publish, no .NET runtime |

**Why this matters:** If your app uses native libraries (like System.Drawing or certain cryptography packages), they may fail on Alpine. Always test with Alpine before committing.

---

## 2.3 WORKDIR — Setting the Directory

`WORKDIR /src`

Sets the current working directory inside the container. If it doesn't exist, Docker creates it. Think of it like `mkdir -p /src && cd /src`. Without `WORKDIR`, your files land in the root (`/`), making the filesystem messy.

---

## 2.4 Why We Copy csproj Separately

```dockerfile
COPY ["MyService/MyService.csproj", "MyService/"]
RUN dotnet restore "MyService/MyService.csproj"
```

This is the single most important optimization.
- **Project file changes RARELY.**
- **Source code changes FREQUENTLY.**

By restoring BEFORE copying the rest of the source (`COPY . .`), Docker caches the restore layer. On 99% of builds, the restore step takes 0 seconds because it is cached.

---

## 2.5 RUN dotnet publish

```dockerfile
RUN dotnet publish -c Release -o /app/publish --no-restore
```

- `-c Release`: Optimizations on, debug symbols stripped.
- `-o /app/publish`: Output artifacts here.
- `--no-restore`: Skip restore (we already did it).

Produces: `MyService.dll`, `MyService.deps.json`, `appsettings.json`, and all NuGet DLLs.

---

## 2.6 The Runtime Stage

```dockerfile
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
```

Starts a FRESH stage. Nothing from "build" exists here unless explicitly copied.

---

## 2.7 What EXPOSE Actually Does (And Does Not Do)

`EXPOSE 8080`

**EXPOSE does NOT open a port.** It is pure documentation.
Ports are opened by:
- `docker run -p 8080:8080`
- `docker-compose` ports section.

**Note on .NET 8:** The default port changed from 80 to **8080** to support non-root users.

---

## 2.8 Non-Root User

```dockerfile
RUN adduser --disabled-password --gecos "" appuser
USER appuser
```

By default, Docker runs as root. This is a security risk. If an attacker limits the blast radius.
*Note: .NET 8 images now include a built-in user named `app`. You can just verify `USER app`.*

---

## 2.9 COPY --from=build Stage

`COPY --from=build /app/publish .`

The bridge between stages. Copies strictly the compiled artifacts. Source code stays behind.

---

## 2.10 ENTRYPOINT vs CMD

`ENTRYPOINT ["dotnet", "MyService.dll"]`

Always use the **Exec form** (`["..."]`) not the **Shell form** (`ENTRYPOINT dotnet ...`).
- **Exec form:** Application is PID 1. Receives SIGTERM signals for graceful shutdown.
- **Shell form:** Shell is PID 1. Signals are swallowed. App is killed forcefully.

---

## 2.11 How Environment Variables Flow Into ASP.NET Core

ASP.NET Core maps double-underscores (`__`) to nested JSON keys.

**In appsettings.json:**
```json
{
  "ConnectionStrings": {
    "Default": "Server=localhost..."
  }
}
```

**As Environment Variable:**
`ConnectionStrings__Default=Server=db...`

**How to set them:**
- `docker run -e "ConnectionStrings__Default=..."`
- `docker-compose.yml`:
  ```yaml
  environment:
    - ConnectionStrings__Default=...
  ```
- ECS Task Definition: `"environment": [{ "name": "...", "value": "..." }]`

---

## 2.12 How ASP.NET Core Binds to Ports Inside a Container

**CRITICAL RULE:** Your app must bind to `0.0.0.0` (all interfaces), NOT `127.0.0.1` (localhost).

If it binds to localhost inside the container, it accepts traffic ONLY from inside the container. External traffic (from the host or LB) hits the container interface, but the app isn't listening there.

**Control via:**
- `ASPNETCORE_URLS=http://+:8080`
- `ASPNETCORE_HTTP_PORTS=8080` (Default in .NET 8)

---

> **Thinking Exercise:**
> 1. You have two microservices on port 8080. Can you run them on the same host? (Yes, if mapped to different host ports).
> 2. You change a controller file. Which layers rebuild? (The `COPY . .` layer and everything after it).
> 3. Your image is 1.2GB. What is wrong? (Likely not multi-stage; shipping SDK).
> 4. "Connection refused" from another machine? (Check if bound to `127.0.0.1` instead of `0.0.0.0`).

---

*End of Part 1 — Container Fundamentals*  
*Continues in Part 2: PostgreSQL in Docker & Docker Compose*
