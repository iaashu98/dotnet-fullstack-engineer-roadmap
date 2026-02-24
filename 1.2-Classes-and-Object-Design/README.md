# Mastering Classes & Object Design in .NET Core — A Senior Engineer Playbook

> **Audience:** Mid-level backend engineers aiming to think and design like a Senior Backend Architect.
> **Stack:** ASP.NET Core, .NET 6/8/9+, EF Core, DI, distributed backend systems.

---

## What Is This?

This is a production-grade, senior-engineering playbook on class design in .NET Core.  
It is NOT a tutorial. It is a **mental model builder and decision framework** for engineers who already know the syntax but want to understand the *why*, *when*, and *what senior engineers actually do* in real codebases.

---

## How to Read This

Read in order. Each part builds on the previous one.

| Part | Title | Covers |
|------|-------|--------|
| [Part 1](./Part-1-Foundations.md) | Foundations & All Class Types | Sections 1–2: memory model, object lifecycle, all class types with backend examples |
| [Part 2](./Part-2-Modifiers-and-Polymorphism.md) | Access Modifiers & Polymorphism Keywords | Sections 3–4: encapsulation through visibility control, virtual dispatch, vtable |
| [Part 3](./Part-3-OOP-and-Case-Studies.md) | OOP Principles & Real Backend Case Studies | Sections 5–6: SOLID mapping, real-world service/repo/middleware/SDK designs |
| [Part 4](./Part-4-Decision-Framework-and-AntiPatterns.md) | Decision Framework & Anti-Patterns | Sections 7–8: mental trees, when to abstract, when to seal, common mistakes |
| [Part 5](./Part-5-Advanced-and-Interview.md) | Advanced Topics, Interview & Summary | Sections 9–10: immutability, records, DI, testability, interview rapid-fire, checklist |

---

## Key Mental Model

```
A class is a control boundary.
Every design decision — which type, which modifier, which keyword —
is a decision about who can see, change, and extend your logic.
Design classes to resist change, not to welcome it carelessly.
```

---

## Prerequisites

- Working knowledge of C# syntax
- Familiarity with ASP.NET Core Web API and DI
- Basic understanding of EF Core entities
- Some exposure to layered or clean architecture
