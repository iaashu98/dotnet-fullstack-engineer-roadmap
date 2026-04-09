# 🚀 Senior .NET Engineer Roadmap

A curated knowledge system for mastering **Senior .NET Engineering** — from distributed systems and API design to AI/RAG production systems. Built for depth, not breadth.

---

## 🎯 Purpose

This isn't a link dump or a surface-level cheat sheet. Each guide is a **deep-dive** covering:
- Internal workings and architectural reasoning
- Production-grade code patterns
- Common failure modes and how to prevent them
- Real-world scenario-based thinking
- Cross-domain connections

Built with the mindset: *"If you understand WHY, you'll never forget HOW."*

---

## 📂 Knowledge Domains

| Group | # | Domain | Type | Files | Focus |
|-------|---|--------|------|-------|-------|
| **1. Code Foundation** | 1.1 | [.NET Core Fundamentals](./1.1-DotNet-Core-Fundamentals/) | Interview Prep | 8 | C#, .NET runtime, ASP.NET Core, EF Core, Dapper, LINQ, Logging |
| | 1.2 | [Classes & Object Design](./1.2-Classes-and-Object-Design/) | Senior Playbook | 6 | Class types, access modifiers, polymorphism, OOP, SOLID, DI lifecycle, patterns |
| | 1.3 | [Design Patterns](./1.3-Design-Patterns/) | Interview + Deep Dive | 15 | Strategy › Factory › Repository › Unit of Work › Decorator › Proxy › Observer › Command › ... |
| | 1.4 | [Concurrency & Multithreading](./1.4-Concurrency-and-Multithreading/) | Interview Prep | 3 | async/await, threading, parallel programming, deadlocks |
| **2. API Development** | 2.1 | [REST API & GraphQL](./2.1-REST-API-and-GraphQL/) | Interview Prep | 7 | ASP.NET Core internals, Security, GraphQL, API architecture |
| | 2.2 | [ASP.NET Core Controllers](./2.2-ASP-NET-Core-Controllers/) | Deep Dive Handbook | 3 | Controller anatomy, routing internals, model binding, validation, DI, filters, production example |
| | 2.3 | [Middleware & Filters](./2.3-Middleware-and-Filters/) | Deep Dive Handbook | 4 | Request pipeline, middleware patterns, cross-cutting concerns, filter pipeline |
| **3. System Architecture** | 3.1 | [System Design](./3.1-System-Design/) | Interview Prep | 4 | Architecture patterns, scalability, trade-offs |
| | 3.2 | [Distributed Systems & MassTransit](./3.2-Distributed-Systems-and-MassTransit/) | Interview + Deep Dive | 8 | Event-driven architecture, RabbitMQ, Sagas, Observability |
| **4. Ops & Infrastructure** | 4.1 | [Observability & Monitoring](./4.1-Observability-Monitoring-Logging/) | Interview Prep | 4 | Structured logging, tracing, metrics, CloudWatch |
| | 4.2 | [Docker & AWS ECS](./4.2-Docker-and-AWS-ECS/) | Hands-on Guide | 4 | Containerization, Compose, Fargate, deployment pipelines |
| | 4.3 | [LGTM Stack Handbook](./4.3-LGTM-Stack-Handbook/) | Deep Dive Handbook | 13 | Loki, Grafana, Tempo, Prometheus, OpenTelemetry, .NET integration, production setup, capstone |
| **5. Applied AI Engineering**| 5.1 | [AI Foundations](./5.1-AI-Foundations/) | Conceptual Guide | 4 | LLMs, embeddings, RAG architecture, Semantic Kernel |
| | 5.2 | [RAG Handbook](./5.2-RAG-Handbook/) | Deep Dive Handbook | 10 | Complete RAG mentorship: chunking, embeddings, pgvector, manual pipeline, interview prep |
| | 5.3 | [AI Production Engineering](./5.3-AI-Production-Engineering/) | Implementation Guide | 5 | Production RAG in .NET 8, pgvector, resilience, ECS deployment |
| **6. Frontend** | 6.1 | [React Deep Dive](./6.1-React-Deep-Dive/) | Comprehensive Guide | 11 | Mental model, rendering, hooks, state management, API handling, forms, debugging |
| **7. Interview Handbooks** | 7.1 | [C# Interview Handbook](./7.1-CSharp-Interview-Handbook/) | Rapid-Fire Handbook | 9 | 73 Q&A: language fundamentals, OOP, CLR/memory, async, LINQ, exceptions, perf, real-world scenarios |
| | 7.2 | [React Interview Handbook](./7.2-React-Interview-Handbook/) | Rapid-Fire Handbook | 9 | 72 Q&A: fundamentals, hooks, rendering, routing, forms/API, TypeScript, advanced, real-world scenarios |
| | 7.3 | [.NET Core Interview Handbook](./7.3-DotNet-Core-Interview-Handbook/) | Rapid-Fire Handbook | 10 | 72 Q&A: ASP.NET Core, request pipeline, DI, EF Core, microservices, security, performance, production debugging |
| | 7.4 | [System Design Interview Simulation](./7.4-System-Design-Interview-Simulation/) | Interview Simulation | 7 | Full mock interview: HLD, C# LLD, cross-questioning, failure scenarios, performance optimization, tradeoffs |
| | 7.5 | [Angular Interview Handbook](./7.5-Angular-Interview-Handbook/) | Rapid-Fire Handbook | 10 | 70 Q&A: standalone, signals, change detection, routing, forms, RxJS, performance, real-world scenarios |
| | 7.6 | [SOLID Principles Handbook](./7.6-SOLID-Principles-Handbook/) | Deep Dive Handbook | 5 | OCP & LSP deep dive, decision framework, real-world .NET scenarios, SOLID flowchart |
| | 7.7 | [DSA Patterns Handbook](./7.7-DSA-Patterns-Handbook/) | Deep Dive Handbook | 11 | 10 essential patterns: HashMap, Two Sum, Binary Search, Sliding Window, Stack/Queue, Linked List, Tree, Intervals, Top K, LRU Cache + cheat sheet |
| | 7.8 | [Requirements Thinking Handbook](./7.8-Requirements-Thinking-Handbook/) | Deep Dive Handbook | 4 | CUIDEFS framework, FR vs NFR extraction, 10 system breakdowns, hidden requirement patterns, SCALP-DR mnemonic, prioritization, reusable cheat sheet |
| **8. Career** | 8.1 | [New Company Onboarding Handbook](./8.1-New-Company-Onboarding-Handbook/) | Practical Handbook | 4 | 90-day action plan, day-by-day Week 1, 12-category note system, daily/weekly checklists, prioritization framework, milestone map, reusable templates |

**Total: 178 files across 25 domains in 8 groups**

---

## 🧭 How to Use This Repo

### First Pass (Learning)
Go through the roadmap group by group. Each phase builds upon the previous:

**Group 1: Code Foundation (.NET & C#)**\
&emsp; 1.1 **.NET Core Fundamentals** → C#, runtime, EF Core, Dapper — your foundation\
&emsp;  1.2 **Classes & Object Design** → how to design classes like a senior architect\
&emsp;  1.3 **Design Patterns** → battle-tested solutions for robust backend code (requires deep OOP knowledge)\
&emsp;  1.4 **Concurrency** → async/await, threading — what happens inside each service

**Group 2: Web API Development**\
&emsp;  2.1 **REST API & GraphQL** → how services communicate externally\
&emsp;  2.2 **ASP.NET Core Controllers** → deep dive into controller design, routing, validation, DI\
&emsp;  2.3 **Middleware & Filters** → request pipeline architecture, filter pipeline, system cross-cutting

**Group 3: System Architecture**\
&emsp;  3.1 **System Design** → how to architect the whole system\
&emsp;  3.2 **Distributed Systems** → event-driven, messaging, Sagas, MassTransit

**Group 4: Operations & Infrastructure**\
&emsp;  4.1 **Observability** → how to operate and monitor it in production\
&emsp;  4.2 **Docker & ECS** → how to containerize and ship it to AWS\
&emsp;  4.3 **LGTM Stack Handbook** → complete LGTM mentorship: Loki, Grafana, Tempo, Prometheus, OpenTelemetry, .NET integration

**Group 5: Applied AI Engineering**\
&emsp;  5.1 **AI Foundations** → new paradigm, mental models, Semantic Kernel\
&emsp;  5.2 **RAG Handbook** → complete RAG mentorship from chunking to retrieval\
&emsp;  5.3 **AI Production Engineering** → build the real thing, deploy to production

**Group 6: Frontend**\
&emsp;  6.1 **React Deep Dive** → frontend foundation — mental models, rendering, hooks, state architecture

**Group 7: Interview Handbooks**\
&emsp;  7.1 **C# Interview Handbook** → 73 rapid-fire Q&A covering language, CLR, async, LINQ, patterns, performance\
&emsp;  7.2 **React Interview Handbook** → 72 rapid-fire Q&A for fullstack engineers — hooks, rendering, TypeScript, real-world scenarios\
&emsp;  7.3 **.NET Core Interview Handbook** → 72 rapid-fire Q&A for senior backend engineers — ASP.NET Core, EF Core, DI, microservices, production debugging\
&emsp;  7.4 **System Design Interview Simulation** → full mock interview: HLD → LLD → C# internals → failure cases → performance → tradeoffs\
&emsp;  7.5 **Angular Interview Handbook** → 70 rapid-fire Q&A — standalone, signals, RxJS, change detection, real-world scenarios\
&emsp;  7.6 **SOLID Principles Handbook** → OCP & LSP deep dive with decision framework and real-world .NET scenarios\
&emsp;  7.7 **DSA Patterns Handbook** → 10 essential DSA patterns with C# implementations, dry runs, interview variations, and backend analogies\
&emsp;  7.8 **Requirements Thinking Handbook** → how to extract functional and non-functional requirements from vague prompts before drawing any architecture

**Group 8: Career & Professional Development**\
&emsp;  8.1 **New Company Onboarding Handbook** → practical 90-day action plan for ramping up at a new company with checklists, note templates, and prioritization framework

### Revision Pass (Before Interviews)
- Start with the `Scenarios-and-Rapid-Fire` files in each domain
- Use the [Interview Tracker](./Interview-Tracker.md) to log confidence levels
- Focus on domains where confidence is below 7/10

### Deep Dive Pass (Weak Areas)
- Go back to `Core-Concepts` and `Advanced-Internals` files
- Cross-reference between domains (e.g., Saga patterns ↔ Observability)

---

## 🛠️ Tech Stack Covered

| Category | Technologies |
|----------|-------------|
| **Runtime** | .NET 8, ASP.NET Core, C# |
| **Frontend** | React, Redux (Toolkit), Axios, Hooks |
| **Messaging** | MassTransit, RabbitMQ |
| **Data** | PostgreSQL, pgvector |
| **Containers** | Docker, Docker Compose |
| **Cloud** | AWS ECS, Fargate, ECR, Bedrock, CloudWatch, Secrets Manager |
| **AI/ML** | Semantic Kernel, Embeddings, RAG, LLMs |

---

## 📊 Progress & Toolkit

Track your revision progress in the [Interview Tracker](./Interview-Tracker.md).

Review tactical guidelines, "Safe-Code" checklists, and architectural cheat sheets in the [Senior Dotnet Toolkit](./Senior-Dotnet-Toolkit.md).

---

## 📝 Format

All guides are in **Markdown** (`.md`) for GitHub rendering and portability.
