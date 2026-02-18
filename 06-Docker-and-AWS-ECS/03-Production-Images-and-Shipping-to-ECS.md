# Section 5 & 6: Production Images & Shipping to AWS ECS

> **Part 3 of 4** — Phase 5 & 6: Docker and AWS ECS  
> Optimizing images for production and understanding ECS internals

---

## Table of Contents

- [5.1 Why We Do Not Use Docker-Compose in Production](#51-why-we-do-not-use-docker-compose-in-production)
- [5.2 Image Tagging Strategy](#52-image-tagging-strategy)
- [5.3 Layer Optimization](#53-layer-optimization)
- [5.4 Reducing Attack Surface](#54-reducing-attack-surface)
- [5.5 Non-Root Users (Expanded)](#55-non-root-users-expanded)
- [5.6 Secrets Handling](#56-secrets-handling)
- [6.1 What ECS Really Is Internally](#61-what-ecs-really-is-internally)
- [6.2 What is a Task Definition](#62-what-is-a-task-definition)
- [6.3 What is an ECS Service](#63-what-is-an-ecs-service)
- [6.4 EC2 Launch Type vs Fargate](#64-ec2-launch-type-vs-fargate)
- [6.5 How Networking Differs Between EC2 and Fargate](#65-how-networking-differs-between-ec2-and-fargate)
- [6.6 How Container Port Mapping Works in ECS](#66-how-container-port-mapping-works-in-ecs)
- [6.7 How Environment Variables Are Injected](#67-how-environment-variables-are-injected)
- [6.8 How Logging Works in ECS](#68-how-logging-works-in-ecs)
- [6.9 How Scaling Works in ECS](#69-how-scaling-works-in-ecs)

---

## 5.1 Why We Do Not Use Docker-Compose in Production

Docker Compose runs on a single machine. It does not provide:
- High availability (if the machine dies, everything dies).
- Horizontal scaling across multiple machines.
- Automatic restarts with health-based checks.
- Rolling deployments.
- Load balancing across instances.

Think of it this way:

```
LOCAL DEVELOPMENT:       docker-compose up  (single machine, manual)
PRODUCTION:              ECS / Kubernetes    (multi-machine, automated, resilient)
```

The container IMAGES are the same. The orchestration layer changes entirely.

---

## 5.2 Image Tagging Strategy

Every image has a tag. When you build `docker build -t myapp:latest .`, the tag "latest" is just a string. It is NOT automatically the newest image.

**Problem with "latest" in Production:**
1. You deploy `myapp:latest`.
2. You push a new `myapp:latest`.
3. ECS scales up and pulls the new image.
4. Old tasks run old code; new tasks run new code.
5. **You have mixed versions running with no way to know which is which.**

**Recommended Strategy:** Use Immutable Tags.
- **Git Commit SHA:** `myapp:a1b2c3d4` (Best for traceability).
- **SemVer:** `myapp:1.2.3` (Good for release management).

---

## 5.3 Layer Optimization

For production images, size matters.

1.  **Use Multi-Stage Builds:** (See Section 1.5).
2.  **Use Smaller Base Images:** `aspnet:8.0-alpine` (~110MB) vs `aspnet:8.0` (~220MB). *Test for compatibility first.*
3.  **Do Not Copy Unnecessary Files:** Use `.dockerignore`.
    ```
    bin/
    obj/
    .git/
    .vs/
    tests/
    ```
4.  **Combine RUN Commands:**
    ```dockerfile
    # BAD: Creates 3 layers
    RUN apt-get update
    RUN apt-get install -y curl
    RUN rm -rf /var/lib/apt/lists/*

    # GOOD: Creates 1 layer
    RUN apt-get update && \
        apt-get install -y --no-install-recommends curl && \
        rm -rf /var/lib/apt/lists/*
    ```
5.  **Order Layers by Frequency:** Put least-changing things (Base Image, Restore) at the top.

---

## 5.4 Reducing Attack Surface

Every binary in your image is a vulnerability.

| Include | Exclude |
|---------|---------|
| .NET Runtime | .NET SDK |
| Compiled DLLs | Source code |
| Runtime config | Build tools |
| `curl` (maybe) | Git, SSH, Vim |

**Chiseled Images:**
.NET 8 offers "chiseled" images (Ubuntu-based, stripped of everything, including shell).
`FROM mcr.microsoft.com/dotnet/aspnet:8.0-noble-chiseled`
- **Pros:** Ultra-secure, small (~100MB), non-root by default.
- **Cons:** No shell. Cannot `docker exec` to debug.

---

## 5.5 Non-Root Users (Expanded)

**Scenario 1: Root Container**
1. RCE vulnerability exploited.
2. Attacker gets shell as `root`.
3. Can install tools, modify system files, potentially escape to host root.

**Scenario 2: Non-Root Container**
1. RCE vulnerability exploited.
2. Attacker gets shell as `appuser`.
3. Cannot install packages. Cannot read `/etc/shadow`. Limited damage.

**Action:** Always add `USER app` (or similar) to your Dockerfile.

---

## 5.6 Secrets Handling

**NEVER** put secrets in:
- Dockerfile `ENV` instructions.
- `docker-compose.yml` committed to git.
- ECS Task Definition environment variables (plaintext).

**Where Secrets Belong:**
- **Local:** `.env` file (gitignored).
- **Production:** AWS Secrets Manager / SSM Parameter Store.

**In ECS Task Definition:**
```json
"secrets": [
    {
        "name": "ConnectionStrings__DefaultConnection",
        "valueFrom": "arn:aws:secretsmanager:us-east-1:123:secret:prod/db"
    }
]
```
ECS fetches the secret at runtime and injects it as an environment variable. It never appears in the task definition or console.

---

## 6.1 What ECS Really Is Internally

ECS is Amazon's container orchestration service.

| Docker Compose Concept | ECS Concept |
|------------------------|-------------|
| `docker-compose.yml` | **Task Definition** |
| A group of services | **Task** (Instance of Task Def) |
| `docker-compose up` | **ECS Service** (Maintain N copies) |
| Docker Machine | **ECS Cluster** (Logical group of resources) |

**Mental Model:**
```
+------- ECS CLUSTER --------+
|                             |
|  +--- ECS SERVICE ------+  |
|  | Desired count: 3     |  |
|  |                      |  |
|  | Task 1 (Running)     |  |
|  | Task 2 (Running)     |  |
|  | Task 3 (Running)     |  |
|  +----------------------+  |
|                             |
+-----------------------------+
```

---

## 6.2 What is a Task Definition

A JSON document describing HOW to run the container.
- **Image:** `myapp:a1b2c3d`
- **CPU/Memory:** `256` / `512`
- **Role:** `executionRoleArn` (for ECS/ECR access) & `taskRoleArn` (for App access to S3/SQS).
- **Secrets/Env:** Injected here.

---

## 6.3 What is an ECS Service

An ECS Service ensures valid state.
1. Launches N tasks.
2. Registers them with Load Balancer.
3. Monitors health checks.
4. Auto-heals (replaces crashed tasks).
5. Auto-scales (adds tasks on load).

---

## 6.4 EC2 Launch Type vs Fargate

| Aspect | EC2 Launch Type | Fargate |
|--------|-----------------|---------|
| **Infrastructure** | You manage EC2 instances | AWS manages infrastructure |
| **Pricing** | Per EC2 instance/hr | Per Task vCPU/RAM/second |
| **Startup** | Fast (image pull only) | Slower (provision + pull) |
| **Ops Overhead** | High (patching, scaling) | Near Zero |

**Analogy:**
- **EC2:** Renting an apartment building. You decide who lives in which room. You pay for the building even if empty.
- **Fargate:** Booking hotel rooms. You pay only for occupied rooms. Hotel manages maintenance.

---

## 6.5 How Networking Differs Between EC2 and Fargate

**EC2 (Bridge Mode):**
Shares host network stack. Port mapping required (`8081:8080`). prone to **Port Exhaustion** (cannot run two instances of same service on one host unless dynamic ports used).

**Fargate (awsvpc Mode):**
Every task gets its own ENI (Elastic Network Interface) and **Private IP**.
- No port conflicts.
- Security Groups applied per task.
- Performance is consistently high.

**Traffic Flow:**
```
Internet -> ALB -> Target Group (List of Task IPs) -> Task 1 / Task 2 / Task 3
```

---

## 6.6 How Container Port Mapping Works in ECS

**In Docker:** `-p 8081:8080` maps Host:8081 to Container:8080.

**In ECS (Fargate):**
There is no host port. You just expose the container port (`8080`).
The ALB sends traffic directly to that IP and Port.
```json
"portMappings": [{"containerPort": 8080, "protocol": "tcp"}]
```

---

## 6.7 How Environment Variables Are Injected

1. ECS starts new task.
2. Fargate platform reads Task Definition.
3. **Plain Env:** Passed directly.
4. **Secrets:** Fargate calls Secrets Manager API using Execution Role.
5. Value received and injected as env var.
6. Container starts with full configuration.

---

## 6.8 How Logging Works in ECS

Containers should write to **STDOUT/STDERR**.
The `awslogs` driver sends these streams to CloudWatch Logs.

```json
"logConfiguration": {
    "logDriver": "awslogs",
    "options": {
        "awslogs-group": "/ecs/rewards-service",
        "awslogs-stream-prefix": "ecs"
    }
}
```

**For .NET:** Use `builder.Logging.AddJsonConsole()`. Structured logs allow querying in CloudWatch Insights.

---

## 6.9 How Scaling Works in ECS

**Service Auto Scaling:**
- **Target Tracking:** "Keep CPU at 70%".
- **Step Scaling:** "Add 2 tasks if CPU > 80%".
- **Scheduled:** "Scale up at 9am".

**Scaling Flow (Fargate):**
1. Alarm (CPU > 70%).
2. Policy adds 2 tasks to Desired Count.
3. ECS Service starts 2 new tasks.
4. Fargate provisions.
5. Tasks register with ALB.
6. Traffic flows.

---

> **Thinking Exercise:**
> 1. App memory spikes from 300MB to 600MB on a 512MB task? (OOM Kill → Crash → Restart).
> 2. How ECS updates without downtime? (Rolling update: Start new, Health check, Drain old, Stop old).
> 3. Forgot secret permissions? (Task fails to start with `ResourceInitializationError`).
> 4. SSH into Fargate? (No SSH. Use "ECS Exec" feature or chiseled images prevent even that).

---

*End of Part 3 — Production Images & ECS*  
*Continues in Part 4: Mental Models, Advanced Topics, and Certification*
