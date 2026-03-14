# 📘 LGTM Stack Handbook — Observability for .NET Engineers

A comprehensive, deep-dive handbook for .NET backend engineers mastering the **LGTM observability stack** (Loki, Grafana, Tempo, Prometheus) with OpenTelemetry — from first principles to production deployment.

---

## 📂 Parts

| # | Part | Focus | Type |
|---|------|-------|------|
| 1 | [Mental Model](./Part-01_Mental-Model.md) | Observability vs monitoring, three pillars, LGTM overview, OpenTelemetry's role | Mental Models |
| 2 | [Grafana Deep Dive](./Part-02_Grafana-Deep-Dive.md) | Architecture, dashboards, panels, alerting, provisioning, cross-signal correlation | Deep Dive |
| 3 | [Loki Deep Dive](./Part-03_Loki-Deep-Dive.md) | Label-based indexing, LogQL, cardinality, .NET integration paths | Deep Dive |
| 4 | [Tempo Deep Dive](./Part-04_Tempo-Deep-Dive.md) | Distributed tracing, TraceQL, context propagation, sampling strategies | Deep Dive |
| 5 | [Prometheus Deep Dive](./Part-05_Prometheus-Deep-Dive.md) | TSDB, pull model, metric types, PromQL, recording rules, exemplars | Deep Dive |
| 6 | [OpenTelemetry Deep Dive](./Part-06_OpenTelemetry-Deep-Dive.md) | SDK, Collector pipeline, semantic conventions, .NET configuration | Deep Dive |
| 7 | [Architecture View](./Part-07_Architecture-View.md) | End-to-end architecture, request flow, push vs pull, storage models | Architecture |
| 8 | [Running LGTM Locally](./Part-08_Running-LGTM-Locally.md) | Docker Compose setup, configs for all components, verification | Hands-on |
| 9 | [.NET Integration](./Part-09_DotNet-Integration.md) | OTel in .NET 8, custom logs/metrics/traces, Grafana correlation | Hands-on |
| 10 | [Real Microservice Example](./Part-10_Real-Microservice-Example.md) | API + Worker + DB, cross-service tracing, correlated telemetry | Hands-on |
| 11 | [Production Setup](./Part-11_Production-Setup.md) | Kubernetes, Helm, scaling, HA, dashboards, SLO-based alerting | Architecture |
| 12 | [Capstone Project](./Part-12_Capstone-Project.md) | E-commerce platform, chaos engineering, failure simulation, debugging | Project |
| 13 | [Interview + Real World](./Part-13_Interview-and-Real-World.md) | Interview Q&A, system design, troubleshooting, cheat sheet, glossary | Interview Prep |

---

## 🧭 How to Use

1. Read Parts **1–7** to build mental models and understand each tool deeply
2. Set up the local stack with Part **8** — hands-on is essential
3. Integrate with .NET in Parts **9–10** — instrument real services
4. Study production patterns in Part **11** before deploying
5. Build the capstone project in Part **12** to prove mastery
6. Use Part **13** for interview preparation and as a reference

---

## 🛠️ Tech Stack

| Component | Technology |
|-----------|-----------|
| Application | .NET 8, ASP.NET Core, C# |
| Instrumentation | OpenTelemetry .NET SDK |
| Collection | OpenTelemetry Collector |
| Logs | Grafana Loki (LogQL) |
| Metrics | Prometheus (PromQL) |
| Traces | Grafana Tempo (TraceQL) |
| Visualization | Grafana |
| Infrastructure | Docker, Docker Compose, Kubernetes |
| Database | PostgreSQL |

---

## 📏 Principles

- **WHY before HOW** — understand the problem before configuring the tool
- **Three pillars together** — logs, metrics, and traces are complementary, not alternatives
- **Instrument once, export anywhere** — OpenTelemetry decouples code from backends
- **Correlation is the superpower** — the ability to jump from metric → trace → log is what makes LGTM work
- **Cost-aware architecture** — Loki and Tempo use object storage by design for 10–100x cost reduction
