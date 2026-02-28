# 🔥 .NET Core Rapid-Fire Interview Handbook

> **Senior Backend Engineer · 6 YOE · 72 Questions**

A comprehensive, production-grade .NET Core interview handbook for senior backend engineers. Covers ASP.NET Core internals, EF Core deep behavior, microservices architecture, and real-world debugging — everything EXCEPT pure C# language fundamentals.

After reading once, you should confidently answer **90%+ of .NET Core senior-level backend questions** in 2026 interviews.

---

## 📖 Table of Contents

| Part | Topic | Questions | Key Concepts |
|------|-------|-----------|-------------|
| [Part 1](Part-1_AspNetCore_Foundation.md) | **ASP.NET Core Foundation** | Q1–Q9 | Hosting model, Kestrel, Minimal API vs Controllers, WebApplicationBuilder, IConfiguration, IOptions pattern, logging, configuration providers, API versioning |
| [Part 2](Part-2_Request_Pipeline_DeepDive.md) | **Request Pipeline** | Q10–Q18 | Middleware internals, order impact, short-circuiting, exception handling, filters vs middleware, model binding, endpoint routing, output/response caching, rate limiting |
| [Part 3](Part-3_DependencyInjection_and_Lifetimes.md) | **DI & Lifetimes** | Q19–Q25 | Container internals, Singleton/Scoped/Transient, captive dependency, factory registration, open generics, decorators, scoped in BackgroundService, circular deps |
| [Part 4](Part-4_EFCore_DeepDive.md) | **EF Core Deep Dive** | Q26–Q38 | Change tracker, query pipeline, compiled queries, Include/ThenInclude, N+1, tracking modes, transactions, RowVersion, indexes, DbContext pooling, global filters, interceptors, shadow properties, value converters |
| [Part 5](Part-5_Microservices_and_Architecture.md) | **Microservices & Architecture** | Q39–Q46 | Clean Architecture, CQRS/MediatR, event-driven (MassTransit), BackgroundService, outbox pattern, saga orchestration, idempotency, health checks |
| [Part 6](Part-6_Security_and_Auth.md) | **Security & Auth** | Q47–Q51 | Authentication vs authorization, JWT internals, policy-based auth, refresh tokens, CORS internals |
| [Part 7](Part-7_Performance_and_Scalability.md) | **Performance & Scalability** | Q52–Q56 | Thread pool, async handling, CPU vs IO-bound, caching strategies, Redis, high-throughput design, benchmarking |
| [Part 8](Part-8_Testing_and_CICD.md) | **Testing & CI/CD** | Q57–Q61 | Unit testing, DbContext mocking pitfalls, WebApplicationFactory integration tests, multi-stage Docker builds, Kubernetes health probes |
| [Part 9](Part-9_Production_Debugging_and_Scenarios.md) | **Production Debugging** | Q62–Q72 | Slow APIs, memory leaks, DbContext leak, deadlocks, thread starvation, latency optimization, 50K concurrency, graceful shutdown, zero-downtime deployment, retry/backoff, hanging requests |

---

## 🎯 Who Is This For?

- **Senior .NET Backend Engineers** (5-7 YOE) preparing for product company interviews.
- **Engineers strong in C# fundamentals** who need deep .NET Core framework knowledge.
- **Mid-level engineers** transitioning to senior backend roles.

## 📌 Format

Every question follows this structure:

- **🔹 What** — Clear, intuitive explanation with mental models and internals.
- **🔹 Why** — Why the framework needs this, what breaks without it.
- **🔹 When** — Production scenarios, tradeoffs, when to use and avoid.
- **🔹 How** — Internal mechanics (Kestrel, middleware pipeline, DI container, change tracker, query translation).
- **🔹 Example** — Production-grade C# code (not toy examples).
- **🔹 Common Interview Traps** — Misconceptions, half-knowledge answers, performance traps.

## ⚡ Quick Start

1. **Part 4 (EF Core)** — Most frequently asked. Master change tracker, N+1, tracking modes, transactions.
2. **Part 2-3 (Pipeline + DI)** — Foundation. Middleware order and DI lifetimes are asked in every interview.
3. **Part 9 (Production Debugging)** — What separates "knows .NET" from "shipped .NET in production."
4. **Part 5 (Microservices)** — Architecture-level questions for senior roles.
