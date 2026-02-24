# Design Patterns — Senior .NET Engineer Playbook

Part of the [Senior .NET Engineer Roadmap](../README.md).

> Read in priority order. Patterns lower on the list build on concepts from patterns above them.

---

## 📚 Pattern Index — Priority Order

| Priority | Pattern | Category | Depends On | Why This Order |
|----------|---------|----------|-----------|---------------|
| ⭐ 1 | [Strategy](./Strategy-Pattern.md) | Behavioral | — | Most fundamental; teaches interface-based polymorphism and behavior swapping |
| ⭐ 2 | [Factory](./Factory-Pattern.md) | Creational | Strategy | Object creation abstraction; Strategy implementations are typically factory-created |
| ⭐ 3 | [Repository](./Repository-Pattern.md) | Architectural | Factory | Ubiquitous in .NET; every project uses it; required before Unit of Work |
| ⭐ 4 | [Unit of Work](./Unit-Of-Work-Pattern.md) | Architectural | Repository | Builds directly on Repository; completes the data-access picture |
| ⭐ 5 | [Decorator](./Decorator-Pattern.md) | Structural | Strategy | Wraps interfaces; powers DI-based caching, logging, retry decorators |
| ⭐ 6 | [Proxy](./Proxy-Pattern.md) | Structural | Decorator | Similar to Decorator; intercepts calls; lazy loading, access control |
| ⭐ 7 | [Observer](./Observer-Pattern.md) | Behavioral | Strategy | Event-driven backbone; underpins event sourcing, domain events |
| ⭐ 8 | [Command](./Command-Pattern.md) | Behavioral | Observer, Strategy | CQRS commands; MediatR; builds on behavioral pattern foundations |
| ⭐ 9 | [Chain of Responsibility](./Chain-Of-Responsibility-Pattern.md) | Behavioral | Command | ASP.NET Core middleware is this pattern; builds on Command concepts |
| 10 | [Specification](./Specification-Pattern.md) | Behavioral | Repository | Query composition; reads much better after understanding Repository |
| 11 | [Builder](./Builder-Pattern.md) | Creational | Factory | Complex object construction; after Factory solidifies creational thinking |
| 12 | [Singleton](./Singleton-Pattern.md) | Creational | Factory | DI mostly replaces it; but must be understood clearly |
| 13 | [Adapter](./Adapter-Pattern.md) | Structural | Decorator | Anti-corruption layer; third-party SDK wrapping; needs interface fluency |
| 14 | [Facade](./Facade-Pattern.md) | Structural | Adapter | Simplification layer over subsystems; straightforward after Adapter |
| 15 | [Outbox](./Outbox-Pattern.md) | Distributed | UoW + Observer + Command | Most advanced; distributed reliability pattern; needs all foundational patterns |

---

## 🧭 Dependency Map

```
Strategy ──► Factory ──► Repository ──► Unit of Work
    │                         │
    ▼                         ▼
Decorator ──► Proxy     Specification
    │
    ▼
Observer ──► Command ──► Chain of Responsibility
                │
                ▼
           [Outbox Pattern]  ◄── also needs UoW + Observer
```

---

## 🗂️ By Category

| Category | Patterns |
|----------|---------|
| **Creational** | Factory, Builder, Singleton |
| **Structural** | Decorator, Proxy, Adapter, Facade |
| **Behavioral** | Strategy, Observer, Command, Chain of Responsibility, Specification |
| **Architectural** | Repository, Unit of Work |
| **Distributed** | Outbox |

---

## ⚡ Quick Pick Guide

| Situation | Pattern |
|-----------|---------|
| Swapping algorithm/behavior at runtime | Strategy |
| Abstracting object creation | Factory |
| Data access abstraction | Repository |
| Coordinating multiple repos in one transaction | Unit of Work |
| Adding cross-cutting concerns (logging, caching, retry) | Decorator |
| Controlling access or adding lazy loading | Proxy |
| Pub/sub or domain events | Observer |
| Encapsulating a request as an object (CQRS) | Command |
| ASP.NET Core middleware / validation pipeline | Chain of Responsibility |
| Complex query composition | Specification |
| Complex object with many optional parts | Builder |
| Single shared instance | Singleton |
| Wrapping incompatible third-party SDKs | Adapter |
| Simplifying a complex subsystem | Facade |
| Reliable messaging in distributed systems | Outbox |
