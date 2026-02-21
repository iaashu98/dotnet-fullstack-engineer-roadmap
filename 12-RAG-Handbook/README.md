# 📘 RAG Handbook — Foundational-to-Advanced (.NET Backend)

A complete, deep-dive technical mentorship handbook for .NET backend engineers learning **Retrieval-Augmented Generation (RAG)** from scratch.

---

## 📂 Modules

| # | Module | Focus | Type |
|---|--------|-------|------|
| 1 | [Big Picture Intuition](./01-Big-Picture-Intuition.md) | What RAG solves, why LLMs hallucinate, embeddings in plain English | Mental Models |
| 2 | [Chunking Mastery](./02-Chunking-Mastery.md) | 6 strategies with C# implementations | Hands-on |
| 3 | [Embeddings Deep Dive](./03-Embeddings-Deep-Dive.md) | Vectors, cosine similarity, OpenAI/Ollama C# client | Hands-on |
| 4 | [Storing & Retrieving (pgvector)](./04-Storing-and-Retrieving-with-pgvector.md) | Schema design, HNSW indexes, Npgsql C# repository | Hands-on |
| 5 | [Full Manual RAG Loop](./05-Full-Manual-RAG-Loop.md) | Complete console app — ingestion + query pipeline, no frameworks | Hands-on |
| 6 | [What LLM Is & Isn't Doing](./06-What-LLM-Is-and-Isnt-Doing.md) | LLM as reader/writer, not search engine | Mental Models |
| 7 | [Junior → Senior RAG](./07-From-Junior-RAG-to-Senior-RAG.md) | Metadata filtering, hybrid search, reranking, citations | Architecture |
| 8 | [System Design & Production](./08-System-Design-and-Production-Awareness.md) | Ingestion pipelines, workers, monitoring, cost, scaling | Architecture |
| 9 | [Interview Readiness](./09-Interview-Readiness.md) | 10 questions, structured answers, tradeoff framework | Interview Prep |
| 10 | [Final Mastery Check](./10-Final-Mastery-Check.md) | 5 self-assessment challenges with rubric | Self-Assessment |

---

## 🧭 How to Use

1. Read modules **in order** — each builds on the previous
2. Do not skip Module 1 or Module 2 — they are the most important
3. Implement the code in Modules 2–5 on your machine
4. Answer reflection questions and mastery challenges out loud
5. If you can pass Module 10's mastery check, you're ready for production RAG work

---

## 🛠️ Tech Stack

| Component | Technology |
|-----------|-----------|
| Language | C# / .NET 8+ |
| Database | PostgreSQL + pgvector |
| Embeddings | OpenAI `text-embedding-3-small` or Ollama `nomic-embed-text` |
| LLM | OpenAI GPT-4o-mini (or any chat completions API) |
| Data Access | Npgsql + Pgvector.Npgsql |

---

## 📏 Principles

- **Depth over speed** — every concept is explained from first principles
- **WHY before HOW** — understand the problem before seeing the solution
- **Build manually first** — no frameworks until you've built the pipeline yourself
- **Architecture over hype** — focus on backend engineering, not AI buzzwords
