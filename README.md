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

| # | Domain | Type | Files | Focus |
|---|--------|------|-------|-------|
| 01 | [Distributed Systems & MassTransit](./01-Distributed-Systems-and-MassTransit/) | Interview + Deep Dive | 8 | Event-driven architecture, RabbitMQ, Sagas, Observability |
| 02 | [REST API & GraphQL](./02-REST-API-and-GraphQL/) | Interview Prep | 7 | ASP.NET Core internals, Security, GraphQL, API architecture |
| 03 | [Concurrency & Multithreading](./03-Concurrency-and-Multithreading/) | Interview Prep | 3 | async/await, threading, parallel programming, deadlocks |
| 04 | [System Design](./04-System-Design/) | Interview Prep | 4 | Architecture patterns, scalability, trade-offs |
| 05 | [Observability & Monitoring](./05-Observability-Monitoring-Logging/) | Interview Prep | 4 | Structured logging, tracing, metrics, CloudWatch |
| 06 | [Docker & AWS ECS](./06-Docker-and-AWS-ECS/) | Hands-on Guide | 4 | Containerization, Compose, Fargate, deployment pipelines |
| 07 | [AI Foundations](./07-AI-Foundations/) | Conceptual Guide | 4 | LLMs, embeddings, RAG architecture, Semantic Kernel |
| 08 | [AI Production Engineering](./08-AI-Production-Engineering/) | Implementation Guide | 5 | Production RAG in .NET 8, pgvector, resilience, ECS deployment |

**Total: 39 files across 8 domains**

---

## 🧭 How to Use This Repo

### First Pass (Learning)
Go domain by domain, in order. Each domain builds on the previous:
1. **Distributed Systems** → foundational architecture thinking
2. **APIs** → how services communicate
3. **Concurrency** → what happens inside each service
4. **System Design** → how to design the whole system
5. **Observability** → how to operate it in production
6. **Docker & ECS** → how to ship it
7. **AI Foundations** → new paradigm, mental models
8. **AI Production Engineering** → build the real thing

### Revision Pass (Before Interviews)
- Start with the `Scenarios-and-Rapid-Fire` files in each domain
- Use the [Interview Tracker](./00-Interview-Tracker.md) to log confidence levels
- Focus on domains where confidence is below 7/10

### Deep Dive Pass (Weak Areas)
- Go back to `Core-Concepts` and `Advanced-Internals` files
- Cross-reference between domains (e.g., Saga patterns ↔ Observability)

---

## 📅 4-Week Revision Plan

| Week | Focus | Domains |
|------|-------|---------|
| **Week 1** | Foundations | 01 (Distributed Systems) + 03 (Concurrency) |
| **Week 2** | API & Design | 02 (APIs) + 04 (System Design) |
| **Week 3** | Production | 05 (Observability) + 06 (Docker & ECS) |
| **Week 4** | AI & Polish | 07 + 08 (AI/RAG) + Full rapid-fire sweep |

---

## 🛠️ Tech Stack Covered

| Category | Technologies |
|----------|-------------|
| **Runtime** | .NET 8, ASP.NET Core, C# |
| **Messaging** | MassTransit, RabbitMQ |
| **Data** | PostgreSQL, pgvector |
| **Containers** | Docker, Docker Compose |
| **Cloud** | AWS ECS, Fargate, ECR, Bedrock, CloudWatch, Secrets Manager |
| **AI/ML** | Semantic Kernel, Embeddings, RAG, LLMs |

---

## 📊 Progress

Track your revision progress in [00-Interview-Tracker.md](./00-Interview-Tracker.md).

---

## 📝 Format

All guides are in **Markdown** (`.md`) for GitHub rendering and portability.
