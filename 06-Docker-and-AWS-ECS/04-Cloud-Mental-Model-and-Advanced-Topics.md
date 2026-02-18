# Section 7 & 8: Cloud Mental Model & Advanced Topics

> **Part 4 of 4** — Phase 7 & 8: Docker and AWS ECS  
> From Local to Cloud, Advanced Internals, and Final Roadmap

---

## Table of Contents

- [7.1 Mapping Docker Compose Concepts to ECS Concepts](#71-mapping-docker-compose-concepts-to-ecs-concepts)
- [7.2 What Changes When Moving From Local PostgreSQL to RDS](#72-what-changes-when-moving-from-local-postgresql-to-rds)
- [7.3 What Breaks If Misconfigured](#73-what-breaks-if-misconfigured)
- [7.4 Common Production Mistakes](#74-common-production-mistakes)
- [8.1 Container Lifecycle](#81-container-lifecycle)
- [8.2 SIGTERM Handling in ASP.NET Core](#82-sigterm-handling-in-aspnet-core)
- [8.3 Graceful Shutdown Best Practices](#83-graceful-shutdown-best-practices)
- [8.4 Rolling Deployments](#84-rolling-deployments)
- [8.5 Image Registry — ECR Deep Explanation](#85-image-registry--ecr-deep-explanation)
- [8.6 CI/CD High-Level Flow](#86-cicd-high-level-flow)
- [Summary Mental Model Checklist](#summary-mental-model-checklist)
- [Self-Evaluation Test](#self-evaluation-test)
- [7-Day Hands-On Roadmap](#7-day-hands-on-roadmap)

---

## 7.1 Mapping Docker Compose Concepts to ECS Concepts

This is the bridge between local development and production. Every concept you learned with Docker Compose has a direct counterpart in ECS.

| Docker Compose | AWS ECS |
|----------------|---------|
| `docker-compose.yml` | **Task Definition (JSON)** |
| service (e.g., `api:`) | **Container Definition** inside Task Def |
| `docker-compose up` | **ECS Service** (desired count = N) |
| Container | **Task** (running instance of Task Def) |
| Docker network | **VPC + Security Groups** + awsvpc mode |
| Service name DNS | AWS **Cloud Map** or **ALB** |
| ports: "8080:8080" | `portMappings` + ALB listener rules |
| `depends_on` | No equivalent (use retry logic in app) |
| `volumes: pgdata:...` | **EFS** (Elastic File System) or EBS |
| `environment: KEY=VALUE` | `environment` in container definition |
| `.env` file (secrets) | **AWS Secrets Manager** / SSM Parameter Store |
| `docker build` | CodeBuild / GitHub Actions |
| `docker push` | Push to **ECR** (Elastic Container Registry) |

**Visual Mapping:**

```
LOCAL (Docker Compose)              PRODUCTION (ECS + ALB + RDS)
+---------------------------+       +---------------------------------------+
|  docker-compose.yml       |       |  Task Definition                      |
|                           |       |                                       |
|  services:                |       |  containerDefinitions:                |
|    api:                   |  -->  |    - name: api                        |
|      build: ./Api         |       |      image: ECR/api:sha123            |
|      ports: "8080:8080"   |       |      portMappings: [{8080}]           |
|      environment:         |       |      environment: [...]               |
|        DB=Host=db;...     |       |      secrets: [{valueFrom: SM ARN}]   |
|      depends_on: [db]     |       |      (no equivalent -- use retries)   |
|                           |       |                                       |
|    db:                    |  -->  |  AWS RDS PostgreSQL Instance          |
|      image: postgres:16   |       |  (managed, not a container)           |
|      volumes: [pgdata]    |       |  (automatic backups, HA, patching)    |
+---------------------------+       +---------------------------------------+
```

---

## 7.2 What Changes When Moving From Local PostgreSQL to RDS

In local development, PostgreSQL runs as a Docker container. In production, you use AWS RDS.

**What Changes:**

*   **Connection String:**
    *   Local: `Host=db;Port=5432;...`
    *   Production: `Host=mydb.abc123.us-east-1.rds.amazonaws.com;Port=5432;...`
*   **Networking:**
    *   Local: Docker network DNS.
    *   Production: VPC private subnet. RDS Security Group must allow inbound 5432 from ECS Security Group.
*   **Data Persistence:**
    *   Local: Docker named volume (fragile).
    *   Production: RDS managed storage (EBS).
*   **What You Remove:**
    *   The `db` service from your configuration.
    *   Database init scripts (use migrations instead).

**Networking Visual:**

```
LOCAL:
    API Container ---(Docker Network)---> PostgreSQL Container
    172.18.0.2                              172.18.0.3

PRODUCTION:
    ECS Task ---(VPC Private Subnet)---> RDS Instance
    10.0.1.50                             10.0.2.100
                                          mydb.abc123.rds.amazonaws.com
```

---

## 7.3 What Breaks If Misconfigured

| Symptom | Cause | Fix |
|---------|-------|-----|
| **"Connection timed out"** | RDS Security Group blocks ECS. | Add inbound rule: TCP 5432 from ECS SG. |
| **"Cannot resolve hostname"** | RDS in private subnet, ECS in public (no route). | Verify subnets and route tables. |
| **"Could not resolve 'db'"** | Still using `Host=db` in prod. | Update connection string to RDS endpoint. |
| **Connects to wrong DB** | Hardcoded `appsettings.json`. | Override via secrets in Task Definition. |
| **Intermittent failures** | No retry logic. | Use `EnableRetryOnFailure`. |
| **Old code running** | "Latest" tag cached. | Use unique image tags (SHA). |

---

## 7.4 Common Production Mistakes

1.  **Running as Root:** Risk of container breakout. Fix: `USER app`.
2.  **No Health Checks:** ECS routes traffic to crashed tasks. Fix: Implement health endpoints.
3.  **No Resource Limits:** One leaky container kills the host. Fix: Set memory limits.
4.  **Logging to Files:** Logs lost on death. Fix: Log to STDOUT.
5.  **Stateful Containers:** Data lost on restart. Fix: Stateless app + RDS/Redis/S3.
6.  **No .dockerignore:** Bloated images. Fix: Exclude `.git`, `bin`, `obj`.
7.  **Single Instance:** No redundancy. Fix: Desired count ≥ 2.

---

## 8.1 Container Lifecycle

A container goes through these states:
`CREATED` → `RUNNING` → `STOPPED` (Exit 0 or Error)
              ↓
           `OOM KILLED`

**IMPORTANT:** If PID 1 crashes, the **ENTIRE** container stops. There is no supervisor inside the container. ECS must restart the task.

---

## 8.2 SIGTERM Handling in ASP.NET Core

When ECS stops a task (scaling down, deployment), it sends **SIGTERM** to PID 1.
You have 30 seconds (default) to shut down gracefully before **SIGKILL**.

**ECS Shutdown Sequence:**
1.  Deregister from ALB (stop new traffic).
2.  Wait for deregistration delay (drain connections).
3.  Send SIGTERM to PID 1.
4.  Wait 30s.
5.  Send SIGKILL.

**Your .NET App Should:**
1.  Stop accepting requests.
2.  Finish in-flight work.
3.  Close DB connections.
4.  Flush logs.

**Code:**
```csharp
app.Lifetime.ApplicationStopping.Register(() =>
{
    Log.Information("Shutting down gracefully...");
    // Cleanup logic
});
```
**Why Exec Form Matters:** `ENTRYPOINT ["dotnet", "app.dll"]` ensures `dotnet` is PID 1 and receives the signal. Shell form (`ENTRYPOINT dotnet app.dll`) makes `/bin/sh` PID 1, which often swallows the signal.

---

## 8.3 Graceful Shutdown Best Practices

1.  **Always use Exec form** in Dockerfile.
2.  **Configure Shutdown Timeout:** `builder.WebHost.UseShutdownTimeout(TimeSpan.FromSeconds(20));` (Less than ECS timeout).
3.  **Configure ALB Delay:** Set target group deregistration delay to 30-60s.
4.  **Use CancellationToken:** Allow long-running requests to abort.

---

## 8.4 Rolling Deployments

How ECS updates without downtime:

1.  **Start** new task (v2).
2.  **Wait** for health check.
3.  **Register** with ALB.
4.  **Drain** old task (v1).
5.  **Stop** old task.
6.  Repeat until all tasks are v2.

**Visual:**
```
[Task v1] [Task v1] [Task v2 STARTING]
       ↓
[Task v1] [Task v1] [Task v2 HEALTHY]
       ↓
[Task v1 DRAINING]  [Task v2 HEALTHY]
       ↓
[Task v2] [Task v2]
```

---

## 8.5 Image Registry — ECR Deep Explanation

**Workflow:**
1.  **Build:** `docker build -t myapp:sha ...`
2.  **Tag:** `docker tag ... account.dkr.ecr.region.amazonaws.com/...`
3.  **Login:** `aws ecr get-login-password | docker login ...`
4.  **Push:** `docker push ...`

**Lifecycle Policy:**
Auto-delete old images to save money.
```json
{
    "rules": [
        { "selection": { "countType": "imageCountMoreThan", "countNumber": 30 }, "action": { "type": "expire" } }
    ]
}
```

---

## 8.6 CI/CD High-Level Flow

1.  **Git Push**
2.  **CI:** Build & Test
3.  **Docker Build:** Tag with SHA
4.  **Push to ECR**
5.  **CD:** Update ECS Task Definition
6.  **ECS:** Rolling Deployment
7.  **Monitor:** Health Checks

---

## Summary Mental Model Checklist

**Containers:**
- [ ] I can explain a container without saying "lightweight VM".
- [ ] I understand namespaces (isolation) and cgroups (limits).

**Images:**
- [ ] I understand layers and caching order.
- [ ] I understand multi-stage builds.

**Networking:**
- [ ] I know why localhost fails between containers.
- [ ] I can use Docker DNS (service names).
- [ ] I understand binding to 0.0.0.0.

**Production:**
- [ ] I can write a `.dockerignore`.
- [ ] I run as non-root.
- [ ] I use immutable tags.
- [ ] I use Secrets Manager, not env vars.

**ECS:**
- [ ] Task Def vs Service vs Task.
- [ ] EC2 vs Fargate launch types.
- [ ] Traffic flow: Internet → ALB → Task.
- [ ] Rolling deployment steps.

---

## 7-Day Hands-On Roadmap

**Day 1: Containers & Images**
*   Install Docker. Run nginx. Map ports.
*   Containerize a simple .NET Web API.

**Day 2: Layers & Optimization**
*   Experiment with layer caching.
*   Create `.dockerignore`. Compare image sizes.

**Day 3: Postgres & Networking**
*   Run Postgres in Docker. Connect from host.
*   Use Docker Compose to network App + DB.

**Day 4: Multi-Service**
*   Add a second service. Call Service A → Service B via DNS name.
*   Add health checks and retries.

**Day 5: Production Prep**
*   Switch to non-root user.
*   Implement JSON logging.
*   Push to ECR.

**Day 6: ECS Fargate**
*   Create Cluster, Task Def, Service.
*   Deploy single service behind ALB.

**Day 7: Full Pipeline**
*   Connect to RDS (real database).
*   Diagram the full architecture.

---

*End of Phase 7 & 8 — Docker and AWS ECS Mastery*
