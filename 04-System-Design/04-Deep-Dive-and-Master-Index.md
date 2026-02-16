INTERVIEW PREP - SYSTEM DESIGN (BACKEND-FOCUSED) - PART 4
FOR SENIOR .NET DEVELOPER (6 YEARS EXPERIENCE)
==========================================================================

CONTINUED FROM PART 3


SECTION 6: DEEP DIVE QUESTIONS (CONTINUED)
==========================================================================


Q53. Deep Dive: Designing Data Pipelines for ETL and Event Processing.

Answer:

ETL vs ELT:
ETL (Extract, Transform, Load): Extract data from sources, transform it (clean, aggregate, enrich), then load into the target (data warehouse). Traditional approach. Transformation happens outside the target.
ELT (Extract, Load, Transform): Extract and load raw data directly into the target, then transform using the target's compute power (e.g., SQL in BigQuery/Snowflake). Modern approach. Leverages cheap cloud compute.
At scale, ELT is preferred because cloud data warehouses have massive compute power and transformation logic is in SQL (easier to maintain than custom ETL code).

Types of Data Pipelines:

Batch Pipeline:
Process data in chunks at scheduled intervals (hourly, daily).
Example: Every night, extract sales data from PostgreSQL, transform into daily aggregates, load into data warehouse.
Tools: Apache Spark, Azure Data Factory, AWS Glue, dbt (for SQL transformations).
Pros: Simple, cost-effective (run on schedule, no always-on infra).
Cons: Data is stale until next batch run. Not suitable for real-time needs.

Streaming Pipeline:
Process data as it arrives, in real-time or near-real-time.
Example: As each purchase event arrives, update the real-time dashboard.
Tools: Apache Kafka + Flink, Azure Stream Analytics, AWS Kinesis.
Pros: Fresh data. Immediate insights.
Cons: More complex, always-on infrastructure, harder to debug.

Lambda Architecture:
Combines batch and streaming.
Batch layer: Processes all data for correctness (batch jobs correct any streaming errors).
Speed layer: Processes recent data for low latency.
Serving layer: Merges results from both layers for queries.
Con: Maintaining two pipelines (batch + streaming) with the same logic is expensive.

Kappa Architecture:
Streaming only. No batch layer.
All data is processed as a stream. Historical reprocessing is done by replaying the stream (Kafka replay).
Simpler than Lambda. One codebase for all processing.
Con: Requires a stream platform that supports replay (Kafka).

Design Example: Sales Analytics Pipeline

Sources: Orders database (PostgreSQL), Payment gateway (Stripe webhooks), User activity (clickstream from Kafka).

Architecture:
PostgreSQL -> Debezium (CDC) -> Kafka -> Stream Processor (Flink) -> Redis (real-time)
                                     |-> S3 (raw Parquet) -> Spark/dbt -> Snowflake (historical)

Real-time path: CDC captures order events from PostgreSQL. Flink aggregates revenue per minute, orders per product. Results written to Redis. Dashboard queries Redis.
Historical path: Raw events stored in S3 as Parquet files (compressed, columnar). Daily Spark job aggregates and loads into Snowflake. dbt transforms into star schema (fact and dimension tables).

Data Quality:
Schema evolution: Use Avro with Schema Registry. New fields are backward-compatible.
Data validation: Validate events at ingestion. Reject malformed events to a dead letter topic.
Monitoring: Track event count, processing lag, error rate. Alert on anomalies.
Backfill: When schema or logic changes, replay events from Kafka or reprocess from S3.

In .NET Context:
Use Confluent.Kafka for producing/consuming Kafka events.
Use Azure Data Factory for orchestrating batch pipelines.
Use Azure Stream Analytics or custom ASP.NET Core workers for stream processing.
Use Dapper or Npgsql for efficient database reads during extraction.

Failure Handling:
Source database down: CDC connector pauses. Resumes when DB is back. No data loss (Kafka retains events).
Stream processor failure: Flink checkpoints to durable storage. Restarts from last checkpoint.
Target database down: Processed data buffers in Kafka/S3. Loaded when target recovers.
Data corruption: Replay from Kafka (within retention period) or reprocess from S3 raw storage.

Common Mistake:
Building a streaming pipeline when batch is sufficient. If dashboards are updated daily, a batch pipeline running every hour is simpler and cheaper.
Not storing raw data. If you only store transformed data and the transformation has a bug, you cannot reprocess. Always keep raw data in cold storage.
Not monitoring pipeline lag. A pipeline that falls hours behind produces stale data without anyone noticing.

Follow-up Questions:
What is the difference between CDC and polling for data extraction?
How do you handle schema evolution in a data pipeline?
How would you design a pipeline that needs exactly-once processing semantics?


Q54. Deep Dive: Microservices Communication Patterns.

Answer:

Synchronous Communication:

HTTP/REST:
Most common. JSON over HTTP/1.1.
Pros: Universal, human-readable, well-tooled (Postman, Swagger).
Cons: Text-based (slow serialization), no streaming, higher latency.
Use for: Public APIs, simple request-response, external integrations.

gRPC:
Binary Protocol Buffers over HTTP/2.
Pros: 2-10x faster serialization, streaming support, strongly-typed contracts, code generation.
Cons: Not browser-friendly (needs gRPC-Web), harder to debug (binary).
Use for: Internal service-to-service, high-throughput, low-latency requirements.

GraphQL:
Client specifies exactly what data it needs. Single endpoint.
Pros: No over-fetching/under-fetching, great for frontend-heavy applications.
Cons: Complexity, N+1 problem at resolver level, caching is harder.
Use for: Frontend APIs (BFF layer), mobile apps with varying data needs.

Asynchronous Communication:

Message Queue (Point-to-Point):
One producer, one consumer. Message is consumed once.
Example: RabbitMQ queue. Payment request goes to one payment worker.
Use for: Task distribution, work queues, command processing.

Publish-Subscribe:
One producer, multiple consumers. Each consumer gets a copy of every message.
Example: OrderCreated event is consumed by Payment, Inventory, and Notification services.
Use for: Event notification, domain events, data synchronization.

Event Streaming (Kafka):
Messages are stored in an append-only log. Consumers read at their own pace.
Replay capability: New consumers can read from the beginning.
Use for: Analytics, audit logs, event sourcing, high-throughput eventing.

Communication Patterns:

Request-Reply:
Service A sends a request and waits for a reply.
Synchronous: HTTP/gRPC call.
Async: Send command to queue, wait for reply on a reply queue. MassTransit supports this with request/response.

Event-Driven:
Services publish events about what happened. Other services react independently.
Loose coupling: Publisher does not know about consumers.
Example: OrderService publishes OrderCreated. NotificationService sends email. AnalyticsService records metric.

Saga/Orchestration:
A central orchestrator coordinates multi-step processes across services.
The orchestrator sends commands and waits for replies. On failure, it sends compensating commands.
MassTransit saga state machine is ideal for this in .NET.

API Composition:
A single API call triggers multiple backend service calls. Results are aggregated and returned.
Used in the API Gateway or BFF layer.
Challenge: If one backend is slow, the entire response is slow. Use parallel calls + timeout.

Domain Event vs Integration Event:
Domain events are internal to a bounded context. They represent something that happened within the domain.
Integration events cross bounded context boundaries. They are published for other services.
Domain events can have rich data. Integration events should be lean (contain IDs, not full objects) to reduce coupling.

Anti-patterns:

1. Chatty Communication:
Service A calls Service B 50 times to load a page. 50 x network round-trip = slow.
Fix: Batch calls. B provides a batch endpoint. Or A caches B's data locally.

2. Distributed Monolith:
All services call each other synchronously. Deploying any service requires deploying all of them.
Fix: Use async communication. Reduce synchronous dependencies. Each service should be independently deployable.

3. Event Spamming:
Publishing too many fine-grained events. PropertyChanged, FieldUpdated for every small change.
Fix: Publish meaningful domain events (OrderConfirmed, PaymentProcessed), not CRUD operations.

4. Shared Database:
Two services use the same database tables. They are coupled through the data model.
Fix: Each service owns its data. Share data through events, not database tables.

Common Mistake:
Defaulting to synchronous HTTP for all communication. Use async for anything that does not need an immediate response.
Not defining clear event contracts. Events are public APIs. Version them, document them, do not change them without backward compatibility.
Over-event-driving simple systems. If you have 3 services, direct HTTP calls might be simpler than setting up a message broker.

Follow-up Questions:
When would you choose choreography over orchestration?
How do you handle versioning of event contracts?
What is the difference between a command and an event in messaging?


Q55. Deep Dive: Designing a Scalable Search System.

Answer:

Why Not Just SQL LIKE Queries:
LIKE '%search term%' requires a full table scan. On 100M products, this takes seconds.
No relevance ranking. No synonyms. No typo tolerance. No faceted filtering.
Full-text search requires specialized infrastructure.

Technology Choice:
Elasticsearch: Most popular. Built on Lucene. RESTful API. Supports full-text search, aggregations, geo-queries.
Azure Cognitive Search: Managed Elasticsearch-like service. AI-enriched (OCR, entity extraction).
Solr: Open-source, similar to Elasticsearch. Less popular in new projects.
Algolia: SaaS search. Extremely fast. Expensive at scale. Good for product search.
PostgreSQL Full-Text Search: Built-in. Adequate for small-medium datasets (under 10M rows). No separate infrastructure.

Architecture:

Source DB -> Change Data Capture (Debezium/CDC) -> Kafka -> Search Indexer -> Elasticsearch Cluster
                                                                                      |
Client -> API Gateway -> Search API -> Elasticsearch (Query)                          |
                                                                                      v
                                                                              Index Lifecycle Management

Data Sync Strategy:
The search index must stay in sync with the source database.
Option 1 - Real-time sync via CDC: Database changes are captured and streamed to Elasticsearch via Kafka. Latency: seconds.
Option 2 - Event-driven: Application publishes ProductUpdated events. Search indexer consumes and updates the index.
Option 3 - Periodic full reindex: Rebuild the entire index every N hours. Simple but wasteful. Used as a safety net.
Best practice: Use event-driven for real-time, periodic full reindex as reconciliation.

Elasticsearch Cluster Design:
Master nodes (3): Cluster management, not data. Odd number for quorum.
Data nodes (N): Store the index shards. Scale based on data size and query load.
Coordinating nodes (optional): Route queries, aggregate results from data nodes.
Index shards: Split the index into shards (1 shard per 30-50GB). Each shard can be on a different node.
Replicas: Each shard has 1-2 replicas for fault tolerance and read scaling.

Index Design:
Define mappings carefully. Field types (text vs keyword), analyzers, tokenizers.
Text field: Analyzed, tokenized, supports full-text search. Use for: product name, description.
Keyword field: Not analyzed, exact match only. Use for: product ID, status, category.
Nested objects: For structured data within a document (e.g., product variants with size and color).

Search Features:
Full-text search: "wireless bluetooth headphones" matches relevant products.
Fuzzy matching: "headphnes" (typo) still matches "headphones" (edit distance 1).
Autocomplete/Suggest: As user types "head...", suggest "headphones", "headband", "headset."
Faceted search: Filter by category, price range, brand, rating. Elasticsearch aggregations.
Relevance tuning: Boost product name matches over description matches. Boost newer products.
Personalization: Factor in user's browsing history for ranking.

Capacity Estimation Example:
10M products, average document size 2KB = 20GB index.
With 1 replica = 40GB total. 2 data nodes with 32GB each handle this easily.
100 searches/sec, average query time 20ms. Single node handles this. Add nodes for growth.
For 1000 searches/sec, shard across 5 nodes with 2 replicas each.

Query Performance:
Cold query (first time, no cache): 50-200ms.
Warm query (filtered/cached): 5-20ms.
Elasticsearch has a built-in query cache and filter cache.
Use filter context (no scoring) for exact matches. Much faster than query context.

Failure Handling:
Node failure: Replicas on other nodes serve reads. Cluster re-allocates shards. No downtime if replicas exist.
Full cluster failure: Fall back to degraded search (database LIKE query or show popular products). Alert operations.
Index corruption: Rebuild from source database using the full reindex job.
Stale index: CDC or event pipeline failure causes the index to lag. Monitor lag. Alert if index is more than 5 minutes behind.

In .NET Context:
Use NEST (Elasticsearch.Net) NuGet package for Elasticsearch client.
Or use the newer Elastic.Clients.Elasticsearch package.
Use Azure.Search.Documents for Azure Cognitive Search.
Implement search-as-you-type with debounce on the frontend (300ms delay before sending search request).

Common Mistake:
Using Elasticsearch as a primary database. It is not ACID-compliant. Data can be lost during updates. Always have a source-of-truth database.
Not defining proper mappings. Elasticsearch guesses field types (dynamic mapping). Guesses are often wrong. Define explicit mappings.
Indexing everything. Only index fields that are searchable or filterable. Reduce index size and improve performance.
Not handling the case where search is down. If Elasticsearch is unavailable, show cached results or a "search unavailable" message.

Follow-up Questions:
How do you handle search relevance tuning?
What is the difference between a search index and a database index?
How would you implement personalized search results?


Q56. Deep Dive: Distributed Tracing and Observability for Production Systems.

Answer:

Why Observability Matters:
In a monolith, a stack trace shows you everything. In microservices, a single request passes through 5-10 services. A stack trace from one service is useless without context from others.
You need to correlate events across services: what happened, in what order, how long each step took, and where it failed.

Three Pillars of Observability:

1. Metrics:
Numeric measurements aggregated over time.
Types: Counters (total requests), Gauges (current connection count), Histograms (latency distribution).
RED metrics for services: Rate (requests/sec), Errors (error/sec), Duration (latency percentiles).
USE metrics for resources: Utilization, Saturation, Errors (CPU, memory, disk, network).
Tools: Prometheus + Grafana, Azure Monitor, DataDog.

2. Logs:
Discrete events with structured context.
Structured logging: log as JSON with fields (correlationId, userId, endpoint, duration, statusCode).
Correlation ID: A unique ID generated at the API gateway, passed to every service. All logs for a single request share this ID.
Tools: Serilog (in .NET) + Seq, ELK (Elasticsearch + Logstash + Kibana), Azure Log Analytics.

3. Traces:
End-to-end request path across services with timing for each span.
A trace contains multiple spans. Each span represents one operation (HTTP call, database query, cache lookup).
Example trace for an order request:
  API Gateway (2ms) -> Order Service (15ms) -> Database Query (8ms)
                                            -> Redis Cache (1ms)
                                            -> Payment Service (200ms) -> Stripe API (180ms)
                                            -> Notification Service (5ms)
  Total: 231ms. Bottleneck: Stripe API (180ms).
Tools: Jaeger, Zipkin, Azure Application Insights, Honeycomb.

OpenTelemetry (OTel):
Vendor-neutral standard for instrumentation.
Provides SDKs for generating metrics, logs, and traces.
Export to any backend: Jaeger, Prometheus, Azure Monitor, DataDog.
In .NET: Use OpenTelemetry.Extensions.Hosting, OpenTelemetry.Instrumentation.AspNetCore, OpenTelemetry.Instrumentation.Http, OpenTelemetry.Instrumentation.SqlClient.
Auto-instrumentation: ASP.NET Core, HttpClient, SqlClient, GrpcClient are automatically instrumented. No code changes needed.

Setting Up in ASP.NET Core:
builder.Services.AddOpenTelemetry()
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddSqlClientInstrumentation()
        .AddJaegerExporter())
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddPrometheusExporter());

Context Propagation:
When Service A calls Service B, the trace context (trace ID, span ID) must be propagated.
For HTTP: W3C Trace Context standard. Headers: traceparent, tracestate.
For message queues: Trace context is embedded in message headers. MassTransit does this automatically.
This is how all spans from the same request are correlated into a single trace.

Alerting Strategy:
Symptom-based alerts (more useful): Alert on high error rate, high latency, SLO violation.
Cause-based alerts (less useful): Alert on high CPU, high memory. These are causes, not symptoms.
SLO-based: If SLO is 99.9% availability, alert when the error budget is being consumed too fast.
Examples:
p99 latency > 500ms for 5 minutes -> alert.
Error rate > 1% for 2 minutes -> alert.
Queue depth > 10000 for 10 minutes -> alert.

Dashboards:
Service health dashboard: Request rate, error rate, latency (p50, p95, p99) per service.
Infrastructure dashboard: CPU, memory, disk, network per host/pod.
Business dashboard: Orders per minute, revenue, conversion rate.
Incident dashboard: Active alerts, recent deployments, error spikes.

Production Debugging Workflow:
1. Alert fires: p99 latency for Order Service increased from 100ms to 2s.
2. Check dashboard: Is it all endpoints or one? Is it correlated with traffic increase?
3. Check traces: Find slow traces. Identify which span is slow.
4. Drill down: The slow span is a database query. Check the query in the database performance dashboard.
5. Identify root cause: Missing index on a new column added in yesterday's deployment.
6. Fix: Add the index. Monitor recovery.
7. Post-incident: Update runbook. Add index creation to the migration review checklist.

Common Mistake:
Logging too much. High-volume debug logs in production degrade performance and fill storage. Use log levels appropriately (Info for business events, Debug for development only).
Not using structured logging. Unstructured log strings like "Order 123 created by user 456" are impossible to query. Use structured fields: {OrderId: 123, UserId: 456, Action: "Created"}.
Not correlating logs with traces. Without a correlation ID, you cannot associate logs from different services for the same request.
Setting up observability after the system is in production. Instrument from day one. Retrofitting is painful.

Follow-up Questions:
How would you implement SLO-based alerting?
What is the difference between instrumentation and profiling?
How do you handle log sampling at high throughput?


Q57. Deep Dive: Designing a Configuration Management System for Microservices.

Answer:

The Problem:
Each microservice has its own configuration: database connection strings, feature flags, API keys, rate limits, timeouts.
In a monolith, one appsettings.json handles everything. In microservices, 20 services need coordinated configuration.
Configuration changes should not require redeployment.

Configuration Sources (in order of precedence):
1. Default values in code (lowest precedence).
2. Configuration files (appsettings.json).
3. Environment-specific files (appsettings.Production.json).
4. Environment variables (set by Kubernetes/Docker).
5. Configuration service / Key Vault (highest precedence, runtime-changeable).

Centralized Configuration Options:

Azure App Configuration:
Centralized key-value store with labels (per environment, per service).
Feature flags with targeting (enable for specific users, percentage rollout).
Change notifications: Services subscribe and reload configuration without restart.
Integration with ASP.NET Core: AddAzureAppConfiguration() in program.cs.

HashiCorp Consul:
Service discovery + configuration management.
Key-value store accessible via HTTP API.
Watch mechanism: Long-poll for changes.

Kubernetes ConfigMaps and Secrets:
ConfigMaps for non-sensitive configuration. Secrets for sensitive data (encrypted at rest).
Mounted as environment variables or files in the pod.
Changes to ConfigMap require pod restart (unless using a sidecar that watches for changes).

Secret Management:
Never store secrets in code or appsettings.json.
Use Azure Key Vault, AWS Secrets Manager, or HashiCorp Vault.
In ASP.NET Core: AddAzureKeyVault() loads secrets as configuration values.
Rotate secrets without downtime: Update the secret in Key Vault, refresh the configuration in the running service.

Feature Flags:
Enable/disable features without deployment.
Gradual rollout: Enable for 5% of users, monitor, increase to 50%, then 100%.
Kill switch: Instantly disable a broken feature in production.
Tools: Azure App Configuration (feature management), LaunchDarkly, Unleash.
In .NET: Microsoft.FeatureManagement NuGet package. Use FeatureGate attribute on controllers/actions.

Dynamic Configuration Reload:
Services should be able to pick up configuration changes without restarting.
ASP.NET Core supports IOptionsMonitor<T> for configuration that changes at runtime.
IOptionsSnapshot<T> reloads per-request. IOptionsMonitor<T> reloads on change notification.
Azure App Configuration supports sentinel keys: a single key that changes when any configuration changes. Services poll the sentinel key.

Configuration for Multiple Environments:
Development, Staging, Production.
Use environment-specific overrides. Base configuration in appsettings.json, environment overrides in appsettings.{env}.json.
Environment is set via ASPNETCORE_ENVIRONMENT variable.
Secrets differ per environment. Production Key Vault has production secrets. Staging has staging secrets.

Common Mistake:
Hardcoding configuration in code. Makes it impossible to change without redeployment.
Using different configuration mechanisms for different services. Standardize on one approach.
Not testing configuration changes. A wrong connection string or flag can bring down production. Test configuration changes in staging first.
Not auditing configuration changes. Track who changed what and when. Azure App Configuration has built-in audit logs.

Follow-up Questions:
How do you handle configuration drift between environments?
How do you implement a gradual feature rollout using feature flags?
What is the difference between IOptions, IOptionsSnapshot, and IOptionsMonitor?


Q58. Deep Dive: Capacity Planning and Auto-Scaling Strategies.

Answer:

Capacity Planning Process:
1. Understand current usage: Average and peak RPS, resource utilization, growth rate.
2. Project future usage: Based on business growth, upcoming features, marketing campaigns.
3. Determine headroom: Plan for 30-50% headroom above projected peak.
4. Right-size infrastructure: Match instance types and counts to projected needs.
5. Implement auto-scaling: For dynamic adjustment based on real-time conditions.

Key Metrics for Scaling Decisions:
CPU utilization: Scale when average exceeds 70%.
Memory utilization: Scale when exceeding 80%.
Request queue depth: Non-zero queue means requests are waiting. Scale up.
Latency: p99 exceeding SLO threshold.
Custom metrics: Queue depth in RabbitMQ, Kafka consumer lag, active database connections.

Auto-Scaling Types:

1. Reactive Auto-Scaling:
Scale based on current metrics. When CPU > 70%, add instances.
Pros: Simple, responds to actual load.
Cons: Reactive. Scaling takes 30-60 seconds. Cold starts. By the time new instances are ready, the spike may have passed.

2. Predictive Auto-Scaling:
Use historical patterns to predict future load. Scale in advance.
Example: Traffic peaks at 2pm every day. Scale up at 1:45pm.
Pros: No cold start penalty. Resources ready when needed.
Cons: Requires historical data. Unexpected spikes are not predicted.

3. Scheduled Scaling:
Manually define scaling schedules. Example: 10 instances during business hours, 3 overnight.
Pros: Predictable, cost-effective.
Cons: Does not adapt to unexpected changes.

Best Practice: Combine all three. Scheduled scaling for known patterns, reactive for unexpected spikes, predictive for improved responsiveness.

Kubernetes HPA (Horizontal Pod Autoscaler):
Scale pods based on CPU, memory, or custom metrics.
apiVersion: autoscaling/v2
kind: HorizontalPodAutoscaler
spec:
  minReplicas: 3
  maxReplicas: 20
  metrics:
  - type: Resource
    resource:
      name: cpu
      target:
        type: Utilization
        averageUtilization: 70

Custom metrics: Use KEDA (Kubernetes Event-Driven Autoscaling) to scale based on RabbitMQ queue depth, Kafka consumer lag, Azure Service Bus messages.

Vertical vs Horizontal Scaling Decision:

Scale vertically (bigger instances) when:
Workload is single-threaded or hard to parallelize.
Database that cannot be sharded.
Quick fix while working on horizontal scaling capability.

Scale horizontally (more instances) when:
Application is stateless.
Workload can be distributed (web servers, API servers, workers).
Long-term scalability is needed.

Cost Optimization:
Right-size instances. Do not use 64GB RAM instances when 8GB suffices.
Use spot/preemptible instances for batch processing and workers (70-90% cheaper).
Use reserved instances for baseline load (30-50% cheaper than on-demand).
Auto-scale down during off-peak hours. Pay only for what you use.
Monitor and eliminate idle resources.

Load Testing for Capacity Validation:
Use tools: k6, Locust, Apache JMeter, NBomber (for .NET).
Simulate production traffic patterns: gradual ramp-up, sustained load, sudden spikes.
Identify the breaking point: at what RPS does latency degrade? What resource exhausts first?
Test auto-scaling: verify that new instances come up in time, handle traffic correctly, and scale down gracefully.

Common Mistake:
Not testing scaling behavior. Auto-scaling is configured but never tested. When a real spike happens, scaling fails due to resource quotas, image pull errors, or database connection limits.
Setting minimum replicas too low. If minimum is 1 and that instance crashes, brief downtime occurs.
Not setting maximum replicas. Runaway scaling due to a bug can consume all cloud resources and cost thousands of dollars.
Ignoring downstream dependencies. You scale API servers from 5 to 20, but the database still has a 100-connection pool. 20 servers with 10 connections each = 200 connections, exceeding the pool.

Follow-up Questions:
How do you handle auto-scaling for stateful services like databases?
What is the difference between scaling based on CPU vs request rate?
How do you prevent flapping (scaling up and down repeatedly)?


Q59. Deep Dive: Security Considerations in System Design.

Answer:

Authentication and Authorization:
Use OAuth 2.0 + OpenID Connect for authentication. JWT tokens for stateless authorization.
API keys for service-to-service and third-party integrations.
RBAC (Role-Based Access Control) for coarse-grained authorization: admin, user, readonly.
ABAC (Attribute-Based Access Control) for fine-grained: "user can access orders only from their own tenant."
In ASP.NET Core: UseAuthentication(), UseAuthorization(), [Authorize] attribute, policy-based authorization.

Data Security:
Encryption at rest: Database encryption (TDE in SQL Server, pgcrypto in PostgreSQL), object storage encryption (SSE in S3).
Encryption in transit: TLS 1.2+ for all communication. HTTPS for external, mTLS for internal service-to-service.
Data masking: PII (email, phone, SSN) should be masked in logs. Use Serilog Destructurama to sanitize sensitive fields.
Key management: Use Azure Key Vault or AWS KMS. Rotate encryption keys periodically.

API Security:
Rate limiting: Prevent abuse. Different tiers for different clients.
Input validation: Validate all inputs. Never trust client data. Use FluentValidation in .NET.
SQL injection: EF Core parameterizes queries by default. Never use string concatenation for SQL.
XSS: ASP.NET Core Razor encodes output by default. Use Content-Security-Policy headers.
CSRF: ASP.NET Core has built-in anti-forgery tokens. For APIs, CSRF is less relevant (use Authorization header instead of cookies).
CORS: Configure precisely. Do not use AllowAnyOrigin in production.

Secret Management:
Secrets (connection strings, API keys, certificates) belong in a vault, not in code or config files.
Azure Key Vault, AWS Secrets Manager, HashiCorp Vault.
Environment-specific secrets. Production secrets are never accessible from development.
Secret rotation: Automate rotation. Secrets should expire and be renewed without manual intervention.

Network Security:
VNet/VPC: Place databases and internal services in private networks. Only the API gateway is public.
Network Security Groups: Whitelist inbound traffic. Block everything else.
WAF (Web Application Firewall): Filter malicious requests (SQL injection attempts, bot traffic). Azure WAF, AWS WAF, Cloudflare.
DDoS protection: Cloud providers have built-in DDoS mitigation. Azure DDoS Protection, AWS Shield.

Audit Logging:
Log all security-relevant events: login attempts, permission changes, data access, configuration changes.
Immutable audit log: Once written, logs cannot be modified or deleted. Use append-only storage.
Retention: Keep audit logs for compliance requirements (1-7 years depending on industry).
Monitor for anomalies: Multiple failed logins, access from unusual locations, privilege escalation attempts.

Common Security Mistakes in System Design:
Not encrypting sensitive data at rest. "The database is in a private network" is not sufficient. Defense in depth.
Logging sensitive data. Credit card numbers, passwords, API keys in logs are a data breach waiting to happen.
Not implementing rate limiting on authentication endpoints. Login and password reset endpoints are prime targets for brute force.
Storing JWT tokens with no expiration. JWTs should expire in 15-60 minutes. Use refresh tokens for longer sessions.
Not validating file uploads. A malicious file can compromise the server if executed.

Follow-up Questions:
How do you implement zero-trust networking in a microservices architecture?
What is the OWASP Top 10 and how do you address each in a .NET application?
How do you handle PII in a GDPR-compliant system?


Q60. Deep Dive: Choosing Between Different Architecture Patterns - Decision Framework.

Answer:

When to Choose a Monolith:
Small team (under 10 developers).
Simple domain that does not benefit from service boundaries.
New project in exploration phase (you do not know the domain well enough to define service boundaries).
Rapid prototyping where speed of development matters more than scalability.
The monolith is NOT bad. It is the right choice for most early-stage products.

When to Choose Microservices:
Team has grown to 20+ developers, and they step on each other's toes.
Different parts of the system need different scaling (search needs 10 servers, payment needs 2).
Independent deployability is critical (deploying a typo fix should not redeploy the entire system).
Different parts benefit from different technologies (search in Elasticsearch, analytics in Python).
You have the DevOps maturity (CI/CD, monitoring, container orchestration, distributed tracing).

When to Choose Event-Driven Architecture:
Multiple services need to react to the same business event (order created -> payment, inventory, notification, analytics).
Temporal decoupling is valuable (producer does not need consumer to be available immediately).
High-throughput data ingestion (analytics, IoT).
Complex workflows that span multiple services (Saga pattern).

When to Choose CQRS:
Read and write workloads are dramatically different (100:1 ratio).
Read model needs denormalized, pre-computed views that are expensive to compute on-the-fly.
Different query patterns for different consumers (mobile vs web vs admin).
Write side has complex business rules that should be isolated from read optimization.

When to Choose Event Sourcing:
Complete audit trail is a business requirement (finance, healthcare, compliance).
Temporal queries are needed (what was the state at time X?).
Event replay for debugging, data migration, or rebuilding read models.
The domain is naturally event-driven (insurance claims, order lifecycle).

Decision Matrix:

Criteria              | Monolith | Microservices | Event-Driven | CQRS | Event Sourcing
Team size             | Small    | Large         | Medium-Large | Any  | Any
Domain complexity     | Low-Med  | High          | High         | High | High
Scale requirements    | Low-Med  | High          | Medium-High  | High | Medium
Operational maturity  | Low      | High          | Medium-High  | Med  | Medium-High
Development speed     | Fast     | Slower        | Medium       | Med  | Slower
Data consistency      | Strong   | Eventual      | Eventual     | Eventual | Eventual
Audit requirements    | Low      | Low-Med       | Medium       | Low  | High

Hybrid Approaches (Real-World):
Most production systems use a combination.
Monolith with extracted services: Start as a monolith, extract hot paths (search, notifications) into services.
Microservices with event-driven communication: Services are independently deployable but communicate via events.
CQRS within a microservice: One service uses CQRS internally while others use simple CRUD.
Event Sourcing for specific aggregates: Use event sourcing only for the order lifecycle, not for user profiles.

The Cardinal Rule:
Start simple. Add complexity only when you have a specific problem that justifies it.
A well-structured monolith that serves millions of users is better than a poorly designed microservices architecture that nobody can debug.

Warning Signs You Made the Wrong Choice:
Monolith: Deployments take 2 hours, merge conflicts every day, one bug takes down everything.
Microservices: Deploying requires coordinating 10 teams, every change causes cascading failures, debugging takes days.
Event Sourcing: Team spends more time managing event versioning than building features.

Common Mistake:
Choosing architecture based on resume-driven development ("microservices look good on my resume") instead of actual requirements.
Not revisiting the architecture decision as the team and product evolve. Architecture should evolve with the system.
Applying a pattern globally when it only benefits a specific part of the system.

Follow-up Questions:
How do you transition from a monolith to microservices incrementally?
What metrics would you use to decide if microservices are working for your team?
How do you evaluate the total cost of ownership for different architecture patterns?


==========================================================================
END OF PART 4 - DOCUMENT COMPLETE
==========================================================================

TOTAL QUESTIONS: 60
SECTION 1 (BASIC): Q1-Q10
SECTION 2 (INTERMEDIATE): Q11-Q17
SECTION 3 (ADVANCED): Q18-Q25
SECTION 4 (SCENARIO-BASED): Q26-Q32
SECTION 5 (RAPID FIRE): Q33-Q47
SECTION 6 (DEEP DIVE): Q48-Q60

This document covers:
- High-scale order processing system
- Payment workflow with idempotency
- Notification system
- File upload and processing pipeline
- Rate-limited public API
- Caching strategy for high read traffic
- Real-time analytics ingestion pipeline
- Capacity estimation and throughput calculations
- Trade-offs and bottleneck identification
- Failure scenarios and back-pressure handling
- Consistency decisions
- Saga, CQRS, Event Sourcing patterns
- Distributed rate limiting, search, tracing
- Resilience, security, and architecture decision frameworks
