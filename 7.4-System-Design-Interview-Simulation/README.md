# 🎯 System Design Interview Simulation

> **Scalable Loyalty Points System — Full-Stack Senior Backend Interview**
> HLD → LLD → C# Internals → Failure Cases → Performance → Tradeoffs

A complete, realistic system design interview simulation for Senior .NET Backend Engineers (6 YOE). Covers every phase an interviewer would probe, from high-level architecture to C# runtime internals, with production-grade answers.

---

## 📖 Parts

| Part | Focus | Key Topics |
|------|-------|------------|
| [Part 1](Part-1_HLD.md) | **High-Level Design** | Problem statement, traffic estimates, consistency model, database/cache choice, architecture diagram, multi-tenancy, observability, deployment |
| [Part 2](Part-2_LLD.md) | **Low-Level Design (C#)** | Domain entities, service interfaces, repository contracts, DTOs, commands, RedemptionService, EarnConsumer, ExpiryWorker, validation, project structure |
| [Part 3](Part-3_CSharp_Cross_Exam.md) | **C# Cross-Questioning** | Async internals, ConfigureAwait, thread starvation, GC pressure, Task vs ValueTask, struct vs class, IEnumerable vs IQueryable, cache thread-safety, profiling |
| [Part 4](Part-4_Failure_Scenarios.md) | **Failure & Edge Cases** | DB outage, partial failure (saga compensation), message duplication, retry storms, race conditions, stale cache, memory leaks, poison messages |
| [Part 5](Part-5_Performance_Optimization.md) | **Performance Optimization** | Latency reduction, bottleneck analysis, GC pressure mitigation, throughput improvement, metrics dashboard, thread starvation detection, benchmarking |
| [Part 6](Part-6_Architectural_Tradeoffs.md) | **Architectural Tradeoffs** | Over-engineering, monolith vs microservices, when to avoid async/caching/sagas, YAGNI hierarchy, decision frameworks, interviewer assessment rubric |

---

## 🎯 Who Is This For?

- **Senior .NET Backend Engineers** (5-7 YOE) preparing for system design + LLD rounds at product companies.
- **Engineers transitioning** from implementation-focused to architecture-level interviews.
- **Interview preparation** — study the questions, internalize the reasoning frameworks, practice articulating tradeoffs.

## ⚡ Quick Start

1. **Read Part 1** — Understand the problem and HLD reasoning. Practice drawing the architecture.
2. **Study Part 2** — Internalize the entity design patterns, service contracts, and Clean Architecture layout.
3. **Drill Part 3** — These cross-questions are asked in EVERY senior .NET interview. Know the answers cold.
4. **Master Part 4** — "What happens when X fails?" is the #1 differentiator between mid and senior.
5. **Review Part 6** — Tradeoff discussions reveal architectural maturity. The assessment rubric shows what interviewers look for.
