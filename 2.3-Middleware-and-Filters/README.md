# 📘 ASP.NET Core Middleware & Filters Handbook

A system-oriented, architect-level guide to the ASP.NET Core request pipeline — from Kestrel through middleware to filters and back. 70% middleware, 30% filters.

## Files

| # | File | Sections Covered |
|---|------|-----------------|
| 1 | [Middleware Pipeline Mental Model](./Middleware-Pipeline-Mental-Model.md) | Request pipeline architecture • Writing middleware from scratch • Built-in middleware explained |
| 2 | [Middleware Execution & Cross-Cutting](./Middleware-Execution-and-Cross-Cutting.md) | Execution order • Short-circuiting • Logging, exception handling, correlation IDs, rate limiting, multi-tenancy • Middleware vs MVC |
| 3 | [Advanced Middleware Patterns](./Advanced-Middleware-Patterns.md) | Branching (Map/MapWhen/UseWhen) • Scoped services • Memory leaks • Performance • Common mistakes • Production example |
| 4 | [Filters Pipeline & Patterns](./Filters-Pipeline-and-Patterns.md) | Filter types & execution order • Custom filters with DI • Filters vs Middleware decision framework • Common mistakes • Layered architecture |

## What You'll Learn

- The Russian doll mental model of the middleware pipeline
- How `RequestDelegate` chains compile at startup
- Convention-based vs `IMiddleware` patterns
- Why middleware ordering is your architecture
- Designing cross-cutting concerns: logging, exceptions, correlation IDs, rate limiting, multi-tenancy
- Branching pipelines with Map, MapWhen, UseWhen
- Performance: allocations, async overhead, blocking calls, large payloads
- 9 common middleware mistakes with fixes
- Complete filter pipeline: Authorization → Resource → Action → Exception → Result
- When to use Filters vs Middleware (decision tree)
- Production middleware stack with clean Program.cs registration
