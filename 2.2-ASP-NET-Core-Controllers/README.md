# 📘 ASP.NET Core Web API Controller Handbook

A comprehensive, architect-level guide to building ASP.NET Core Web API Controllers from scratch — no IDE scaffolding, no templates, just deep understanding.

## Files

| # | File | Sections Covered |
|---|------|-----------------|
| 1 | [Part 1](./Controller-Handbook-Part1.md) | Mental Model • Creating Controllers • Controller Anatomy • Routing Deep Dive • Model Binding Internals |
| 2 | [Part 2](./Controller-Handbook-Part2.md) | Validation Pipeline • Dependency Injection • Action Results & Response Design • Filters |
| 3 | [Part 3](./Controller-Handbook-Part3.md) | Advanced Patterns • Performance • Common Mistakes • Production Example • Interview Questions |

## What You'll Learn

- How HTTP requests flow from Kestrel → Middleware → Routing → Controller → Response
- Manual controller setup without IDE help
- Attribute routing internals and route constraint engine
- Model binding, FromBody/FromQuery/FromRoute mechanics
- Validation with Data Annotations, FluentValidation, and IValidatableObject
- DI lifetime rules and the captive dependency anti-pattern
- Filter pipeline: Authorization → Resource → Action → Exception → Result
- Filters vs Middleware decision framework
- Advanced patterns: API Versioning, Generic Controllers, Base Controllers
- Streaming responses, file handling, cancellation tokens
- Production-grade CRUD example with clean architecture
- 14 interview questions with senior-level answers
