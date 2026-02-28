# 🔥 C# Rapid-Fire Interview Handbook

> **Senior Backend Engineer · 6 Years of Experience · 73 Questions**

A comprehensive, production-aligned C# interview handbook designed to help you confidently answer **90%+ of interview questions** at top-tier companies. Every answer follows a consistent format: **What → Why → When → How → Example → Interview Traps**.

---

## 📖 Table of Contents

| Part | Topic | Questions | Key Concepts |
|------|-------|-----------|-------------|
| [Part 1](Part-1_Basics.md) | **Core Language Fundamentals** | Q1–Q19 | Value/ref types, stack/heap, boxing, var/dynamic, readonly/const, ref/out/in, records, immutability, strings, equality, pattern matching, nullable types, init/required |
| [Part 2](Part-2_OOP-and-Design.md) | **OOP & Design** | Q20–Q31 | Abstraction/encapsulation/polymorphism, overloading/overriding, virtual/new/sealed, abstract vs interface, DIMs, explicit implementation, SOLID, DI internals, generics, covariance, IEnumerable vs IQueryable |
| [Part 3](Part-3_Memory-and-CLR-Internals.md) | **Memory & CLR Internals** | Q32–Q40 | CLR architecture, JIT compilation, GC generations, IDisposable/finalizers, Span/Memory, ValueTask, WeakReference, GC pressure, stackalloc |
| [Part 4](Part-4_Async-and-Concurrency.md) | **Async & Concurrency** | Q41–Q47 | async/await internals, SynchronizationContext, CancellationToken, deadlocks, lock/semaphore/mutex, concurrent collections, thread safety |
| [Part 5](Part-5_LINQ-and-Collections.md) | **LINQ & Collections** | Q48–Q52 | Deferred execution, Select/SelectMany, First/Single variants, GroupBy, Dictionary internals |
| [Part 6](Part-6_Exceptions-and-Error-Handling.md) | **Exceptions & Error Handling** | Q53–Q56 | throw vs throw ex, exception filters, global exception handling, retry patterns/Polly |
| [Part 7](Part-7_Advanced-Language-Features.md) | **Advanced Language Features** | Q57–Q62 | Delegates/events, Func/Action/Predicate, closures, expression trees, reflection, attributes |
| [Part 8](Part-8_Performance-Engineering.md) | **Performance Engineering** | Q63–Q66 | Benchmarking, allocation hotspots, struct vs class perf, CPU vs IO bound |
| [Part 9](Part-9_Real-World-Scenarios.md) | **Real-World Scenarios** | Q67–Q73 | Thread-safe cache, high-throughput API, memory leaks, 10K connections, deadlock diagnosis, latency optimization, async best practices |

---

## 🎯 Who Is This For?

- **Senior .NET Engineers** preparing for interviews at product companies.
- **Mid-level Engineers** aiming to level up their C# depth.
- **Tech Leads** who want a quick reference for mentor reviews.

## 📌 Format

Every question follows this structure:

- **🔹 What** — Clear, concise definition (no textbook fluff).
- **🔹 Why** — Real-world motivation (why does this matter in production?).
- **🔹 When** — Practical guidance on when to use (and when NOT to).
- **🔹 How** — Internal mechanics (CLR, compiler, IL — what actually happens).
- **🔹 Example** — Production-grade C# code (not toy examples).
- **🔹 Common Interview Traps** — Gotchas interviewers use to test depth.

## ⚡ Quick Start

1. Start with **Part 1** for fundamentals — even seniors get tripped up here.
2. Focus on **Parts 3–4** (Memory/CLR + Async) — these separate mid-level from senior.
3. End with **Part 9** (Scenarios) — the questions that test your architectural thinking.
