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

| Priority | Domain | Type | Files | Focus |
|----------|--------|------|-------|-------|
| ⭐ 1 | [.NET Core Fundamentals](./01-DotNet-Core-Fundamentals/) | Interview Prep | 8 | C#, .NET runtime, ASP.NET Core, EF Core, Dapper, LINQ, Logging |
| ⭐ 2 | [Classes & Object Design](./02-Classes-and-Object-Design/) | Senior Playbook | 6 | Class types, access modifiers, polymorphism, OOP, SOLID, DI lifecycle, patterns |
| ⭐ 3 | [Concurrency & Multithreading](./03-Concurrency-and-Multithreading/) | Interview Prep | 3 | async/await, threading, parallel programming, deadlocks |
| ⭐ 4 | [REST API & GraphQL](./04-REST-API-and-GraphQL/) | Interview Prep | 7 | ASP.NET Core internals, Security, GraphQL, API architecture |
| ⭐ 5 | [System Design](./05-System-Design/) | Interview Prep | 4 | Architecture patterns, scalability, trade-offs |
| ⭐ 6 | [Distributed Systems & MassTransit](./06-Distributed-Systems-and-MassTransit/) | Interview + Deep Dive | 8 | Event-driven architecture, RabbitMQ, Sagas, Observability |
| ⭐ 7 | [Design Patterns](./07-Design-Patterns/) | Interview + Deep Dive | 15 | Priority order → Strategy › Factory › Repository › Unit of Work › Decorator › Proxy › Observer › Command › Chain of Responsibility › Specification › Builder › Singleton › Adapter › Facade › Outbox |
| 8 | [Observability & Monitoring](./08-Observability-Monitoring-Logging/) | Interview Prep | 4 | Structured logging, tracing, metrics, CloudWatch |
| 9 | [Docker & AWS ECS](./09-Docker-and-AWS-ECS/) | Hands-on Guide | 4 | Containerization, Compose, Fargate, deployment pipelines |
| 10 | [AI Foundations](./10-AI-Foundations/) | Conceptual Guide | 4 | LLMs, embeddings, RAG architecture, Semantic Kernel |
| 11 | [AI Production Engineering](./11-AI-Production-Engineering/) | Implementation Guide | 5 | Production RAG in .NET 8, pgvector, resilience, ECS deployment |
| 12 | [RAG Handbook](./12-RAG-Handbook/) | Deep Dive Handbook | 10 | Complete RAG mentorship: chunking, embeddings, pgvector, manual pipeline, interview prep |
| 13 | [React Interview Handbook](./13-React-Interview-Handbook/) | Interview Handbook | 11 | Mental model, rendering, hooks, state management, API handling, performance, forms, debugging, interview traps, rapid-fire |

**Total: 88 files across 13 domains**

---

## 🧭 How to Use This Repo

### First Pass (Learning)
Go domain by domain, in priority order. Each builds on the previous:
1. **.NET Core Fundamentals** → C#, runtime, EF Core, Dapper — your foundation
2. **Classes & Object Design** → how to design classes like a senior architect
3. **Concurrency** → async/await, threading — what happens inside each service
4. **REST API & GraphQL** → how services communicate
5. **System Design** → how to architect the whole system
6. **Distributed Systems** → event-driven, messaging, Sagas
7. **Design Patterns** → battle-tested solutions for robust backend code
8. **Observability** → how to operate it in production
9. **Docker & ECS** → how to ship it
10. **AI Foundations** → new paradigm, mental models
11. **AI Production Engineering** → build the real thing
12. **RAG Handbook** → complete RAG mentorship from chunking to production
13. **React Interview Handbook** → frontend round prep — hooks, rendering, state management, debugging

### Revision Pass (Before Interviews)
- Start with the `Scenarios-and-Rapid-Fire` files in each domain
- Use the [Interview Tracker](./Interview-Tracker.md) to log confidence levels
- Focus on domains where confidence is below 7/10

### Deep Dive Pass (Weak Areas)
- Go back to `Core-Concepts` and `Advanced-Internals` files
- Cross-reference between domains (e.g., Saga patterns ↔ Observability)

---

## 📅 4-Week Revision Plan

| Week | Focus | Domains |
|------|-------|---------|
| **Week 1** | Language & Object Design | .NET Core Fundamentals + **Classes & Object Design** + Concurrency |
| **Week 2** | API & Architecture | REST API & GraphQL + System Design + Design Patterns |
| **Week 3** | Distributed + Ops | Distributed Systems + Observability + Docker & ECS |
| **Week 4** | AI & Polish | AI Foundations + AI Production + RAG Handbook + Full rapid-fire sweep |
| **Ongoing** | Frontend Prep | React Interview Handbook (standalone — work through before frontend rounds) |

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
