# Section 4: System Design — Deep Dive & Master Index

> **Part 4 of 4** — System Design (Backend-Focused) Interview Guide  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents

### Deep Dive Continued (Q53–Q60)
53. [Data Pipelines for ETL and Event Processing](#q53-data-pipelines-for-etl-and-event-processing)
54. [Microservices Communication Patterns](#q54-microservices-communication-patterns)
55. [Scalable Search System Design](#q55-designing-a-scalable-search-system)
56. [Distributed Tracing & Observability](#q56-distributed-tracing-and-observability)
57. [Configuration Management for Microservices](#q57-configuration-management-for-microservices)
58. [Capacity Planning & Auto-Scaling](#q58-capacity-planning-and-auto-scaling-strategies)
59. [Security in System Design](#q59-security-considerations-in-system-design)
60. [Architecture Pattern Decision Framework](#q60-choosing-between-different-architecture-patterns)

---

## Q53: Data Pipelines for ETL and Event Processing

**🔺 Advanced**

### ETL vs ELT
*   **ETL (Extract, Transform, Load):** Extract data, transform it (clean/aggregate) outside the target, then load. Traditional approach.
*   **ELT (Extract, Load, Transform):** Extract and load raw data directly into the target (e.g., Snowflake), then transform using the target's compute power. Modern approach.
*   **Why ELT?** Scales better because cloud data warehouses have massive compute power.

### Pipeline Architectures
1.  **Batch Pipeline:** Process data in chunks at intervals (e.g., nightly). Simple, cheap, but data is stale. Use for daily reports.
2.  **Streaming Pipeline:** Process data as it arrives (real-time). Complex, always-on. Use for live dashboards.
3.  **Lambda Architecture:** Batch (correctness) + Streaming (speed). High maintenance (two codebases).
4.  **Kappa Architecture:** Streaming only. Replay stream for historical data. Simpler.

### Design Example: Sales Analytics
**Sources:** PostgreSQL (Orders), Stripe (Payments), Kafka (Clickstream).

**Architecture:**
```match
PostgreSQL -> Debezium (CDC) -> Kafka -> Flink (Stream Proc) -> Redis (Real-time DB)
                                      |-> S3 (Raw Parquet) -> Spark -> Snowflake (Historical DW)
```

*   **Real-time Path:** CDC captures events -> Flink aggregates revenue -> Redis stores results -> Dashboard reads Redis.
*   **Historical Path:** Raw events to S3 -> Spark aggregates daily -> Snowflake stores Star Schema.

### Data Quality & Failure Handling
*   **Schema Evolution:** Use Avro with Schema Registry.
*   **Validation:** Reject malformed events to a Dead Letter Queue (DLQ).
*   **Source Down:** CDC pauses, resumes when DB is back (no data loss).
*   **Processor Failure:** Flink checkpoints to storage, restarts from last checkpoint.
*   **Corruption:** Replay from Kafka or reprocess from S3.

---

## Q54: Microservices Communication Patterns

**🔺 Advanced**

### Synchronous Communication
1.  **HTTP/REST:** JSON over HTTP. Universal, easy to debug. Slow serialization. Use for public APIs.
2.  **gRPC:** Binary (Protobuf) over HTTP/2. 2-10x faster. Strongly typed. Use for internal service-to-service.
3.  **GraphQL:** Client specifies data. Prevents over-fetching. Use for Frontend/BFF.

### Asynchronous Communication
1.  **Message Queue (Point-to-Point):** RabbitMQ. One consumer per message. Use for work distribution.
2.  **Publish-Subscribe:** SNS/Service Bus. Multiple consumers per message. Use for events.
3.  **Event Streaming:** Kafka. Append-only log with replay. Use for analytics/event sourcing.

### Communication Patterns
*   **Request-Reply:** Sync call or Async request/reply queues.
*   **Event-Driven:** Fire-and-forget events. Decoupled.
*   **Saga/Orchestration:** Central coordinator (State Machine) manages multi-step flows.
*   **API Composition:** API Gateway aggregates results from multiple services.

### Anti-Patterns
*   **Chatty Communication:** 50 calls to load one page. Fix: Batching or Aggregation.
*   **Distributed Monolith:** All services dependent on each other synchronously.
*   **Event Spamming:** Publishing `PropertyChanged` for every field. Use coarse-grained Domain Events (`OrderConfirmed`).

---

## Q55: Designing a Scalable Search System

**🔺 Advanced**

### Why not SQL `LIKE`?
`LIKE '%term%'` forces a full table scan. Slow on large datasets. No relevance, synonyms, or typo tolerance.

### Technology Choice
*   **Elasticsearch:** Most popular. Full-text, geo, aggregations.
*   **Azure Cognitive Search:** Managed, AI-enriched.
*   **Algolia:** SaaS, fast, expensive.

### Architecture
```match
Source DB -> CDC -> Kafka -> Search Indexer -> Elasticsearch
                                                 ^
Client -> API Gateway -> Search API -------------|
```
*   **Sync Strategy:** Real-time via CDC/Events. Periodic full re-index as safety net.

### Elasticsearch Cluster Design
*   **Master Nodes (3):** Cluster management.
*   **Data Nodes (N):** Store index shards. Scale with data size.
*   **Sharding:** Split index into shards (e.g., 1 shard per 30GB).
*   **Replicas:** 1-2 replicas per shard for High Availability and Read Scaling.

### Search Features
*   **Fuzzy Matching:** Handle typos ("iphnoe" -> "iphone").
*   **Facets:** Filter by category, price, brand.
*   **Relevance:** Boost name match over description match.
*   **Autocomplete:** Suggest-as-you-type.

---

## Q56: Distributed Tracing and Observability

**🔺 Advanced**

### Three Pillars of Observability
1.  **Metrics (The WHEN):** Numeric data (RPS, Latency). Prometheus/Grafana.
2.  **Logs (The WHAT):** Structured events. Serilog/ELK.
3.  **Traces (The WHERE):** End-to-end request path. Jaeger/Zipkin.

### OpenTelemetry (OTel)
Vendor-neutral standard.
*   **In .NET:** `AddOpenTelemetry()`. Auto-instruments ASP.NET Core, HttpClient, SQL Client.
*   **Context Propagation:** W3C Trace Context headers (`traceparent`) allow linking spans across services.

### Alerting Strategy
*   **Symptom-based (Good):** Alert on High Error Rate or High Latency (p99 > 500ms).
*   **Cause-based (Weak):** High CPU/Memory.
*   **SLO-based (Best):** Alert when Error Budget is burning too fast.

### Production Debugging
1.  Alert fires (High Latency).
2.  Check Dashboard (Isolate service).
3.  Check Traces (Find slow span -> DB Query).
4.  Fix (Add Index).

---

## Q57: Configuration Management for Microservices

**🔺 Advanced**

### The Problem
Managing config for 50 services across Dev/Staging/Prod.

### Configuration Sources (Precedence)
1.  Configuration Service (Highest).
2.  Environment Variables.
3.  `appsettings.{Env}.json`.
4.  `appsettings.json`.
5.  Code defaults (Lowest).

### Centralized Configuration
*   **Tools:** Azure App Configuration, Consul, AWS Parameter Store.
*   **Features:** Dynamic reload without restart, Feature Flags.
*   **Secrets:** Never in config files. Use Key Vault / Secrets Manager.

### Feature Flags
Enable/disable features at runtime.
*   **Gradual Rollout:** 1% -> 10% -> 100%.
*   **Kill Switch:** Disable buggy feature instantly.
*   **Targeting:** Enable only for internal users.

### Best Practices
*   **Audit:** Track who changed what config.
*   **Consistency:** Use same mechanism for all services.
*   **Test:** Validate config changes in Staging.

---

## Q58: Capacity Planning and Auto-Scaling Strategies

**🔺 Advanced**

### Capacity Planning Steps
1.  Measure baseline (RPS, Resource Usage).
2.  Project growth (Marketing, Seasonality).
3.  Add Headroom (30-50%).
4.  Right-size Instances.

### Auto-Scaling Types
1.  **Reactive:** Scale when CPU > 70%. Simple. High lag (cold starts).
2.  **Predictive:** Scale based on history (e.g., scale up at 8 AM). No lag.
3.  **Scheduled:** Manual rules (High count during day, low at night).

### Kubernetes HPA
Scale pods based on metrics.
*   **Metrics:** CPU, Memory, Custom (Queue Depth).
*   **KEDA:** Event-driven autoscaling (Scale based on RabbitMQ lag).

### Cost Optimization
*   **Right-sizing:** Don't pay for idle resources.
*   **Spot Instances:** Use for stateless/batch workloads (cheap).
*   **Reserved Instances:** Commit to 1-3 years for baseline load.

---

## Q59: Security Considerations in System Design

**🔺 Advanced**

### Layers of Security
1.  **Network:** VNet/VPC, NSGs (whitelist only), WAF (block attacks).
2.  **API:** Rate Limiting, Input Validation, HTTPS Only.
3.  **Auth:** OAuth2 + OIDC (Identity), JWT (Stateless), RBAC/ABAC.
4.  **Data:** Encryption at Rest (TDE), Encryption in Transit (TLS), Masking (Logs).

### Security Checklist
*   **Secrets:** Never committed to code. Use Vault.
*   **JWT:** Short expiry + Refresh Tokens. Validate audience/issuer.
*   **SQL Injection:** Always use parameterized queries (EF Core does this).
*   **XSS:** Encode output. CSP Headers.
*   **CSRF:** Anti-forgery tokens (for cookie-based auth).

### Zero Trust
Assume breach. Verify every request, even inside the internal network. mTLS for service-to-service communication.

---

## Q60: Choosing Between Different Architecture Patterns

**🔺 Advanced**

### Decision Framework

| Criterion | Monolith | Microservices | Event-Driven | CQRS | Event Sourcing |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **Team Size** | < 10 | 20+ | Medium+ | Any | Any |
| **Complexity** | Low | High | High | High | Very High |
| **Scale** | Low-Med | High | High | High Read | Medium |
| **Consistency** | Strong | Eventual | Eventual | Eventual | Eventual |
| **Audit** | Poor | Fair | Good | Fair | Excellent |

### When to Choose...
*   **Monolith:** Start here. Fast iteration, simple deployment.
*   **Microservices:** Use when scaling teams or independent deployment is blocking.
*   **Event-Driven:** Use for decoupling and high concurrency.
*   **CQRS:** Use when Read logic differs vastly from Write logic.
*   **Event Sourcing:** Use only when Audit/Replay is a business requirement (Finance/Legal).

### Cardinal Rule
Start simple. Complexity is a cost, not a feature. Don't build microservices for resume-driven development.

---

## Master Index

| # | Question | Category | Level |
|---|----------|----------|-------|
| **1** | Approaching System Design Problems | Core | 🔹 Basic |
| **2** | Horizontal vs Vertical Scaling | Core | 🔹 Basic |
| **3** | Load Balancers | Core | 🔹 Basic |
| **4** | SQL vs NoSQL | Core | 🔹 Basic |
| **5** | Database Sharding | Core | 🔹 Basic |
| **6** | CDN | Core | 🔹 Basic |
| **7** | API Gateway | Core | 🔹 Basic |
| **8** | Database Replication | Core | 🔹 Basic |
| **9** | Message Queues | Core | 🔹 Basic |
| **10** | Caching Strategies | Core | 🔹 Basic |
| **11** | High-Scale Order Processing | Intermediate | 🔸 Intermediate |
| **12** | Payment Workflow with Idempotency | Intermediate | 🔸 Intermediate |
| **13** | Notification System | Intermediate | 🔸 Intermediate |
| **14** | File Upload Pipeline | Intermediate | 🔸 Intermediate |
| **15** | Rate-Limited Public API | Intermediate | 🔸 Intermediate |
| **16** | Caching for High Read Traffic | Advanced | 🔺 Advanced |
| **17** | Real-Time Analytics Pipeline | Advanced | 🔺 Advanced |
| **18** | CQRS Pattern | Advanced | 🔺 Advanced |
| **19** | Event Sourcing | Advanced | 🔺 Advanced |
| **20** | Distributed Rate Limiter | Advanced | 🔺 Advanced |
| **21** | Capacity Estimation | Advanced | 🔺 Advanced |
| **22** | Identifying Bottlenecks | Advanced | 🔺 Advanced |
| **23** | Back-Pressure in Async Systems | Advanced | 🔺 Advanced |
| **24** | Saga vs 2PC | Advanced | 🔺 Advanced |
| **25** | Consistency Models | Advanced | 🔺 Advanced |
| **26** | Flash Sale Spike Handling | Scenario | 🎯 Scenario |
| **27** | Double Payment Prevention | Scenario | 🎯 Scenario |
| **28** | Duplicate Notification Diagnosis | Scenario | 🎯 Scenario |
| **29** | Redis Failure Handling | Scenario | 🎯 Scenario |
| **30** | Monolith to Microservices | Scenario | 🎯 Scenario |
| **31** | API Latency Degradation | Scenario | 🎯 Scenario |
| **32** | Multi-Tenant SaaS Design | Scenario | 🎯 Scenario |
| **33-47** | Rapid Fire (15 questions) | Rapid Fire | ⚡ Quick |
| **48** | Redis In-Depth | Deep Dive | 🔬 Deep |
| **49** | Database Indexing | Deep Dive | 🔬 Deep |
| **50** | Resilience Patterns | Deep Dive | 🔬 Deep |
| **51** | Globally Distributed Systems | Deep Dive | 🔬 Deep |
| **52** | Idempotency | Deep Dive | 🔬 Deep |
| **53** | Data Pipelines (ETL/Streaming) | Deep Dive | 🔬 Deep |
| **54** | Microservices Communication | Deep Dive | 🔬 Deep |
| **55** | Scalable Search System | Deep Dive | 🔬 Deep |
| **56** | Distributed Tracing & Observability | Deep Dive | 🔬 Deep |
| **57** | Configuration Management | Deep Dive | 🔬 Deep |
| **58** | Capacity Planning & Auto-Scaling | Deep Dive | 🔬 Deep |
| **59** | Security in System Design | Deep Dive | 🔬 Deep |
| **60** | Architecture Decision Framework | Deep Dive | 🔬 Deep |

---

*End of Section 4 — Deep Dive & Master Index*  
*System Design Guide Complete — 60 Questions*
