# Sections 9 & 10: Containerization & ECS Deployment

> **Part 5 of 5** — Phase 2: AI RAG Implementation  
> Dockerizing the RAG service and deploying to AWS ECS with production checklists

---

## Table of Contents

### Section 9 — Containerization
- [9.1 Production Dockerfile for .NET RAG Service](#91-production-dockerfile-for-net-rag-service)
- [9.2 Docker Compose for Local Development](#92-docker-compose-for-local-development)
- [9.3 Optimizing Image Size](#93-optimizing-image-size)

### Section 10 — AWS ECS Deployment
- [10.1 ECR Repository Setup](#101-ecr-repository-setup)
- [10.2 ECS Task Definition](#102-ecs-task-definition)
- [10.3 IAM Roles for Production](#103-iam-roles-for-production)
- [10.4 ECS Service Configuration](#104-ecs-service-configuration)
- [10.5 Networking Architecture](#105-networking-architecture)
- [10.6 Auto-Scaling Configuration](#106-auto-scaling-configuration)
- [10.7 Deployment Pipeline](#107-deployment-pipeline)
- [10.8 Rollback Strategy](#108-rollback-strategy)

### Appendices
- [Implementation Checklist](#implementation-checklist)
- [Troubleshooting Guide](#troubleshooting-guide)
- [Production Readiness Checklist](#production-readiness-checklist)
- [7-Day Implementation Roadmap](#7-day-implementation-roadmap)

---

## 9.1 Production Dockerfile for .NET RAG Service

```dockerfile
# Stage 1: Build
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy project files first for layer caching
COPY RagService.Api/RagService.Api.csproj RagService.Api/
COPY RagService.Application/RagService.Application.csproj \
     RagService.Application/
COPY RagService.Infrastructure/RagService.Infrastructure.csproj \
     RagService.Infrastructure/

# Restore as separate layer
RUN dotnet restore RagService.Api/RagService.Api.csproj

# Copy remaining source
COPY . .

# Build and publish
RUN dotnet publish RagService.Api/RagService.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

# Stage 2: Runtime
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

# Security: Run as non-root user
RUN groupadd -r appuser && useradd -r -g appuser appuser

COPY --from=build /app/publish .

# Set non-root user
USER appuser

# Expose port
EXPOSE 8080

# Health check
HEALTHCHECK --interval=60s --timeout=15s --retries=3 --start-period=30s \
    CMD curl -f http://localhost:8080/health || exit 1

ENTRYPOINT ["dotnet", "RagService.Api.dll"]
```

### Line-by-Line Explanation

**Multi-stage build:** Stage 1 uses the SDK image (large, includes compiler) for building. Stage 2 uses the runtime image (small, production-optimized). The final image does not include the SDK, reducing image size from ~900MB to ~200MB.

**Copy `.csproj` files first:** Docker caches layers. By copying project files and restoring packages as a separate layer, you only re-download NuGet packages when project file dependencies change. Source code changes (which happen constantly) skip the expensive restore step.

**Non-root user:** Security best practice. If the container is compromised, the attacker does not have root access. AWS ECS task definitions can also enforce non-root users.

**`EXPOSE 8080`:** .NET 8 defaults to port 8080 in containers (not 80). This is intentional because ports below 1024 require root.

**`HEALTHCHECK`:** The container runtime (Docker, ECS) uses this command to determine if the container is healthy. The 60-second interval and 15-second timeout account for the fact that health checks call the Bedrock API, which is slower than a typical database ping.

**`start-period=30s`:** Gives the application 30 seconds to start up before health checks begin. This prevents the container from being killed during cold start when the .NET runtime is JIT-compiling and the DI container is initializing.

---

## 9.2 Docker Compose for Local Development

```yaml
# docker-compose.yml
version: '3.8'

services:
  ragservice:
    build:
      context: .
      dockerfile: RagService.Api/Dockerfile
    ports:
      - "5000:8080"
    environment:
      - ASPNETCORE_ENVIRONMENT=Development
      - Bedrock__Region=us-east-1
      - Bedrock__CompletionModelId=anthropic.claude-3-sonnet-20240229-v1:0
      - Bedrock__EmbeddingModelId=amazon.titan-embed-text-v2:0
      - PgVector__ConnectionString=Host=postgres;Port=5432;Database=ragdb;Username=raguser;Password=ragpass
      - AWS_PROFILE=rag-dev
    volumes:
      - ~/.aws:/home/appuser/.aws:ro
    depends_on:
      postgres:
        condition: service_healthy

  postgres:
    image: pgvector/pgvector:pg16
    ports:
      - "5432:5432"
    environment:
      - POSTGRES_DB=ragdb
      - POSTGRES_USER=raguser
      - POSTGRES_PASSWORD=ragpass
    volumes:
      - pgdata:/var/lib/postgresql/data
      - ./init.sql:/docker-entrypoint-initdb.d/01-init.sql
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U raguser -d ragdb"]
      interval: 5s
      timeout: 5s
      retries: 5

volumes:
  pgdata:
```

### Key Decisions

**`pgvector/pgvector:pg16`:** This is the official PostgreSQL image WITH the pgvector extension pre-installed. Using the standard postgres image would require manually installing the extension.

**`volumes ~/.aws:/home/appuser/.aws:ro`:** Mounts your local AWS credentials into the container as READ-ONLY. The container can use your local development credentials without copying them into the image. The `:ro` flag prevents the container from modifying your credential files.

**`init.sql`:** Mounted into `docker-entrypoint-initdb.d/`. PostgreSQL automatically runs scripts in this directory on first start. This is where the `CREATE EXTENSION` and `CREATE TABLE` statements from Section 3.1 go.

**`depends_on` with `service_healthy`:** The RAG service waits for PostgreSQL to be healthy before starting. Without this, the application might start before the database is ready, causing connection errors.

**Environment variables for configuration:** In Docker, environment variables override `appsettings.json` values. The double-underscore syntax (`Bedrock__Region`) maps to nested JSON keys (`Bedrock.Region`).

---

## 9.3 Optimizing Image Size

Production image optimization checklist:

**1. Use trimmed publish:**
```bash
dotnet publish -c Release --self-contained false \
    -p:PublishTrimmed=false -o /app/publish
```

**2. Use Alpine-based runtime (smaller base image):**
```dockerfile
FROM mcr.microsoft.com/dotnet/aspnet:8.0-alpine AS runtime
```

> ⚠️ **Warning:** Alpine uses `musl` instead of `glibc`. Test thoroughly. Some NuGet packages with native dependencies may not work.

**3. Add `.dockerignore`:**
```
bin/
obj/
.git/
*.md
*.sln.DotSettings
tests/
```

`.dockerignore` prevents unnecessary files from being sent to the Docker build context, speeding up builds and reducing image size.

---

## 10.1 ECR Repository Setup

Amazon Elastic Container Registry (ECR) stores your Docker images.

```bash
# Create ECR repository
aws ecr create-repository \
    --repository-name rag-service \
    --region us-east-1 \
    --image-scanning-configuration scanOnPush=true \
    --encryption-configuration encryptionType=AES256

# Login to ECR
aws ecr get-login-password --region us-east-1 | \
    docker login --username AWS --password-stdin \
    <account-id>.dkr.ecr.us-east-1.amazonaws.com

# Tag and push
docker build -t rag-service .
docker tag rag-service:latest \
    <account-id>.dkr.ecr.us-east-1.amazonaws.com/rag-service:latest
docker push \
    <account-id>.dkr.ecr.us-east-1.amazonaws.com/rag-service:latest
```

**`scanOnPush=true`:** ECR automatically scans pushed images for known vulnerabilities using Amazon Inspector. This catches security issues in base images and dependencies before deployment.

---

## 10.2 ECS Task Definition

The task definition tells ECS how to run your container:

```json
{
    "family": "rag-service",
    "networkMode": "awsvpc",
    "requiresCompatibilities": ["FARGATE"],
    "cpu": "1024",
    "memory": "2048",
    "executionRoleArn": "arn:aws:iam::<account>:role/ecsTaskExecutionRole",
    "taskRoleArn": "arn:aws:iam::<account>:role/ragServiceTaskRole",
    "containerDefinitions": [
        {
            "name": "rag-service",
            "image": "<account>.dkr.ecr.us-east-1.amazonaws.com/rag-service:latest",
            "portMappings": [
                {
                    "containerPort": 8080,
                    "protocol": "tcp"
                }
            ],
            "environment": [
                {
                    "name": "ASPNETCORE_ENVIRONMENT",
                    "value": "Production"
                },
                {
                    "name": "Bedrock__Region",
                    "value": "us-east-1"
                }
            ],
            "secrets": [
                {
                    "name": "PgVector__ConnectionString",
                    "valueFrom": "arn:aws:secretsmanager:us-east-1:<account>:secret:rag/db-connection"
                }
            ],
            "logConfiguration": {
                "logDriver": "awslogs",
                "options": {
                    "awslogs-group": "/ecs/rag-service",
                    "awslogs-region": "us-east-1",
                    "awslogs-stream-prefix": "ecs"
                }
            },
            "healthCheck": {
                "command": ["CMD-SHELL", "curl -f http://localhost:8080/health || exit 1"],
                "interval": 60,
                "timeout": 15,
                "retries": 3,
                "startPeriod": 30
            }
        }
    ]
}
```

### Critical Fields Explained

**`executionRoleArn`:** Used by ECS to pull images from ECR and push logs to CloudWatch. This is ECS infrastructure's role.

**`taskRoleArn`:** Used by YOUR APPLICATION CODE to call AWS services (Bedrock, Secrets Manager). This is the role whose credentials the AWS SDK automatically picks up inside the container. This is where you attach the `bedrock:InvokeModel` permission.

**Why two separate roles:** Separation of concerns. The execution role needs ECR pull and CloudWatch permissions. The task role needs Bedrock permissions. Neither needs the other's permissions. This follows the principle of least privilege.

**`secrets` with `valueFrom`:** The database connection string is stored in AWS Secrets Manager, NOT in environment variables. ECS injects the secret value at container startup. The secret never appears in the task definition, CloudFormation template, or container logs.

**`cpu: 1024`** = 1 vCPU. Fargate CPU is measured in CPU units where 1024 = 1 full vCPU. For a RAG service that is mostly waiting for Bedrock responses (I/O bound), 1 vCPU is sufficient.

**`memory: 2048`** = 2 GB. The .NET runtime plus loaded assemblies typically consume 200–400 MB. The remaining memory handles request buffering and transient allocations during concurrent requests.

| Field | Purpose |
|-------|---------|
| `executionRoleArn` | ECS infra: pull images, push logs |
| `taskRoleArn` | App code: call Bedrock, read secrets |
| `secrets.valueFrom` | Secrets Manager injection — never in env vars |
| `cpu: 1024` | 1 vCPU — sufficient for I/O-bound RAG service |
| `memory: 2048` | 2 GB — .NET runtime + request buffering |

---

## 10.3 IAM Roles for Production

Task role policy for the RAG service:

```json
{
    "Version": "2012-10-17",
    "Statement": [
        {
            "Sid": "BedrockInvoke",
            "Effect": "Allow",
            "Action": [
                "bedrock:InvokeModel",
                "bedrock:InvokeModelWithResponseStream"
            ],
            "Resource": [
                "arn:aws:bedrock:us-east-1::foundation-model/anthropic.claude-3-sonnet-20240229-v1:0",
                "arn:aws:bedrock:us-east-1::foundation-model/amazon.titan-embed-text-v2:0"
            ]
        },
        {
            "Sid": "SecretsRead",
            "Effect": "Allow",
            "Action": [
                "secretsmanager:GetSecretValue"
            ],
            "Resource": [
                "arn:aws:secretsmanager:us-east-1:<account>:secret:rag/*"
            ]
        }
    ]
}
```

### Why Resource-Level Restrictions

The Bedrock policy restricts to **SPECIFIC model ARNs**. Without this, a compromised service could call any model, including expensive ones like Claude 3 Opus, running up thousands in unexpected costs.

The Secrets Manager policy restricts to the `rag/*` path. The service can only read its own secrets, not secrets belonging to other services.

---

## 10.4 ECS Service Configuration

The ECS service manages running instances of your task:

```bash
aws ecs create-service \
    --cluster rag-cluster \
    --service-name rag-service \
    --task-definition rag-service:1 \
    --desired-count 2 \
    --launch-type FARGATE \
    --network-configuration \
        "awsvpcConfiguration={
            subnets=[subnet-xxx,subnet-yyy],
            securityGroups=[sg-zzz],
            assignPublicIp=DISABLED}" \
    --load-balancers \
        "targetGroupArn=arn:aws:elasticloadbalancing:...,
         containerName=rag-service,
         containerPort=8080" \
    --health-check-grace-period-seconds 120
```

**`desired-count 2`:** Runs two container instances for high availability. If one fails, the other continues serving.

**`assignPublicIp=DISABLED`:** Containers run in private subnets. Traffic comes through the ALB. The containers access Bedrock and ECR through VPC endpoints or a NAT gateway. No direct internet exposure.

**`health-check-grace-period-seconds 120`:** ECS waits 120 seconds after starting a new task before enforcing health checks. This accounts for .NET cold start time plus the first Bedrock health check call. Without this, ECS might kill healthy containers that are still starting up.

---

## 10.5 Networking Architecture

```
Internet
    |
Application Load Balancer (public subnets)
    |
ECS Tasks (private subnets)
    |
    |----→ Bedrock (via VPC Endpoint or NAT Gateway)
    |----→ PostgreSQL/pgvector (in private subnet or RDS)
    |----→ Secrets Manager (via VPC Endpoint)
    |----→ CloudWatch Logs (via VPC Endpoint)
```

### VPC Endpoints for Cost and Security

Without VPC endpoints, all AWS service calls from private subnets go through a NAT Gateway, which charges per GB of data transferred. VPC endpoints provide private connectivity to AWS services without NAT, reducing cost and keeping traffic off the public internet.

**Recommended VPC endpoints:**
- `com.amazonaws.us-east-1.bedrock-runtime`
- `com.amazonaws.us-east-1.secretsmanager`
- `com.amazonaws.us-east-1.logs` (CloudWatch)
- `com.amazonaws.us-east-1.ecr.api`
- `com.amazonaws.us-east-1.ecr.dkr`
- `com.amazonaws.us-east-1.s3` (for ECR layer pulls)

---

## 10.6 Auto-Scaling Configuration

For a RAG service, scale on request count and CPU, not memory:

```bash
aws application-autoscaling register-scalable-target \
    --service-namespace ecs \
    --resource-id service/rag-cluster/rag-service \
    --scalable-dimension ecs:service:DesiredCount \
    --min-capacity 2 \
    --max-capacity 10

aws application-autoscaling put-scaling-policy \
    --service-namespace ecs \
    --resource-id service/rag-cluster/rag-service \
    --scalable-dimension ecs:service:DesiredCount \
    --policy-name rag-scaling-policy \
    --policy-type TargetTrackingScaling \
    --target-tracking-scaling-policy-configuration \
        "TargetValue=70,
         PredefinedMetricSpecification={
             PredefinedMetricType=ECSServiceAverageCPUUtilization},
         ScaleInCooldown=300,
         ScaleOutCooldown=60"
```

**`min-capacity 2`:** Always run at least 2 tasks for availability.

**`max-capacity 10`:** Cap at 10 tasks to limit Bedrock costs. More tasks mean more concurrent Bedrock calls, which means higher cost. The max capacity should be aligned with your Bedrock provisioned throughput and budget.

**`TargetValue 70` (CPU):** Scale out when average CPU across tasks exceeds 70%. RAG services are I/O bound (waiting for Bedrock), so CPU usage is typically low (10–30%). If CPU hits 70%, it usually means the request queue is backing up.

**`ScaleOutCooldown 60`:** Wait 60 seconds between scale-out actions. New Fargate tasks take 30–60 seconds to start, so scaling faster would launch excessive tasks before measuring the impact of the previous scale-out.

**`ScaleInCooldown 300`:** Wait 5 minutes before scaling in. This prevents flapping (rapidly scaling in and out) during variable traffic patterns.

---

## 10.7 Deployment Pipeline

**Step 1: Build and push image**
```bash
docker build -t rag-service:$(git rev-parse --short HEAD) .
docker tag ... <ecr-uri>:$(git rev-parse --short HEAD)
docker push <ecr-uri>:$(git rev-parse --short HEAD)
```

**Step 2: Update task definition with new image**
```bash
aws ecs register-task-definition \
    --cli-input-json file://task-definition.json
```

**Step 3: Update service to use new task definition**
```bash
aws ecs update-service \
    --cluster rag-cluster \
    --service rag-service \
    --task-definition rag-service:<new-revision> \
    --force-new-deployment
```

**Step 4: Wait for deployment to stabilize**
```bash
aws ecs wait services-stable \
    --cluster rag-cluster \
    --services rag-service
```

**`force-new-deployment`:** Even if the task definition has not changed (just the image tag), this forces ECS to drain old tasks and start new ones.

ECS performs **rolling deployment** by default: it starts new tasks, waits for them to pass health checks, then stops old tasks. Zero downtime.

**Tag with git commit hash:** Every image is traceable to the exact commit that built it. If a deployment causes issues, you can instantly identify the code change and roll back.

---

## 10.8 Rollback Strategy

```bash
# Immediate rollback to previous task definition revision
aws ecs update-service \
    --cluster rag-cluster \
    --service rag-service \
    --task-definition rag-service:<previous-revision> \
    --force-new-deployment
```

Because task definition revisions are immutable, you can always roll back to any previous revision. This is why you never delete old task definition revisions.

---

### Section 10 Deliverable

At this point you have:
- Production Dockerfile with multi-stage build
- Docker Compose for local development with pgvector
- ECR repository with vulnerability scanning
- ECS task definition with proper IAM roles and secrets
- Networking architecture with VPC endpoints
- Auto-scaling configuration
- Zero-downtime deployment pipeline
- Rollback strategy

---

## Implementation Checklist

- [ ] 1. Solution structure with Api, Application, Infrastructure
- [ ] 2. Core interfaces: `IEmbeddingService`, `IRetrievalService`, `ICompletionService`
- [ ] 3. DI registration with correct lifetimes
- [ ] 4. `BedrockOptions` configuration
- [ ] 5. Semantic Kernel with Bedrock connector
- [ ] 6. `BedrockCompletionService` with logging and metrics
- [ ] 7. PostgreSQL with pgvector schema
- [ ] 8. Chunking strategy implemented
- [ ] 9. `BedrockEmbeddingService` with rate limiting
- [ ] 10. Idempotent ingestion pipeline
- [ ] 11. Ingestion API endpoint
- [ ] 12. Vector similarity search with tenant filtering
- [ ] 13. Hybrid search (vector + keyword)
- [ ] 14. Empty result handling
- [ ] 15. Context size enforcement
- [ ] 16. System prompt with grounding rules
- [ ] 17. Context injection with structured format
- [ ] 18. Complete `ChatService` orchestrator
- [ ] 19. Structured output with fallback
- [ ] 20. Plugin creation and registration
- [ ] 21. Function calling security boundaries
- [ ] 22. Retry policy with exponential backoff
- [ ] 23. Circuit breaker
- [ ] 24. Timeout configuration (3 levels)
- [ ] 25. Rate limiter (proactive)
- [ ] 26. SSE streaming endpoint
- [ ] 27. Token budget enforcement
- [ ] 28. Structured logging with AI fields
- [ ] 29. Correlation ID middleware
- [ ] 30. Token usage tracking
- [ ] 31. Multi-tenant isolation (3 levels)
- [ ] 32. Health checks for AI + database
- [ ] 33. Production Dockerfile
- [ ] 34. Docker Compose for local dev
- [ ] 35. ECR repository
- [ ] 36. ECS task definition with IAM roles
- [ ] 37. ECS service with auto-scaling
- [ ] 38. Deployment pipeline

---

## Troubleshooting Guide

| Problem | Cause | Fix |
|---------|-------|-----|
| **Bedrock returns "AccessDeniedException"** | IAM role missing `bedrock:InvokeModel` or model access not enabled in Bedrock console | 1. Enable model access in Bedrock console. 2. Verify IAM policy includes exact model ARN. 3. Verify region matches |
| **Vector search returns no results** | Embedding model mismatch between ingestion and query, or `tenant_id` filter mismatch | 1. Verify same embedding model for ingest and query. 2. Check metadata `tenant_id` values. 3. Lower `MinimumSimilarity` temporarily |
| **LLM responses ignore context** | Weak system prompt, or context too far from user question | 1. Strengthen grounding instructions. 2. Place context immediately before question. 3. Add "Do NOT use training knowledge" rule |
| **High latency (over 15s)** | Large context, slow embedding generation, cold DB connections | 1. Reduce `MaxDocuments`/`MaxContextTokens`. 2. Use connection pooling. 3. Switch to faster model. 4. Implement streaming |
| **Container keeps restarting on ECS** | Health check failing due to slow Bedrock responses | 1. Increase `startPeriod` and grace period. 2. Verify task role credentials. 3. Check CloudWatch logs |
| **Cross-tenant data leakage** | Missing tenant filter in a code path | Use `TenantAwareRetrievalService` wrapper that ALWAYS injects the tenant filter |

---

## Production Readiness Checklist

### Security
- [ ] Non-root container user
- [ ] Secrets in Secrets Manager, not env vars
- [ ] IAM roles scoped to specific model ARNs
- [ ] Tenant isolation at vector, ingestion, and cost levels
- [ ] Plugin security boundaries enforced
- [ ] Input validation on all API endpoints

### Reliability
- [ ] Retry with exponential backoff and jitter
- [ ] Circuit breaker with graceful degradation
- [ ] Timeout at three levels
- [ ] Health checks for all external dependencies
- [ ] Graceful shutdown handling

### Observability
- [ ] Structured logging with AI-specific fields
- [ ] Correlation IDs on every request
- [ ] Token usage tracking
- [ ] CloudWatch log group configured
- [ ] Alerting on latency, error rate, and budget thresholds

### Performance
- [ ] SSE streaming for user-facing endpoints
- [ ] Connection pooling for PostgreSQL
- [ ] Proactive rate limiting
- [ ] Context window budget control

### Cost
- [ ] Daily token budget enforcement
- [ ] Per-tenant usage tracking
- [ ] Model selection strategy (tiered by complexity)
- [ ] Auto-scaling with max capacity aligned to budget

---

## 7-Day Implementation Roadmap

| Day | Focus | Milestone |
|-----|-------|-----------|
| **Day 1** | Foundation — Create solution structure, define interfaces, configure Semantic Kernel + Bedrock, test basic LLM call | API returns an LLM response |
| **Day 2** | Data Pipeline — Set up PostgreSQL with pgvector (Docker), implement chunking, embedding service, ingestion pipeline | Documents ingested and stored with embeddings |
| **Day 3** | Retrieval — Implement similarity search, metadata filtering, hybrid search, defensive patterns | Retrieval endpoint returns relevant documents |
| **Day 4** | Full RAG — Build `ChatService` orchestrator, design system prompt, implement context injection, structured output | Full RAG pipeline returns grounded answers |
| **Day 5** | Plugins + Resilience — Create plugins, add retry/circuit breaker/timeout, rate limiter, token budget | RAG with plugins and production resilience |
| **Day 6** | Observability + Hardening — Structured logging, correlation IDs, token tracking, multi-tenant isolation, health checks | Production-hardened local system |
| **Day 7** | Container + Deploy — Build Dockerfile, push to ECR, create ECS task/service, configure auto-scaling, deploy | Running RAG system on AWS ECS |

---

You now have the complete architectural knowledge and implementation patterns to build a production-grade RAG system in .NET 8 with Semantic Kernel, AWS Bedrock, and PostgreSQL, containerized and deployed on AWS ECS.

Every concept has been explained with backend engineering analogies. Every design decision has been justified. Every code sample has been explained line by line.

> 💡 **Phase 3** (if desired) would cover: advanced retrieval techniques (re-ranking, query expansion, hypothetical document embeddings), evaluation frameworks, fine-tuning, A/B testing, and multi-modal RAG.

---

*End of Part 5 — Containerization & ECS Deployment*  
*End of Phase 2: AI RAG Implementation Guide*
