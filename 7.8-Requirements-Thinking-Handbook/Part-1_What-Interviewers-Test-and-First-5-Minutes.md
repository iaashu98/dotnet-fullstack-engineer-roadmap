# Requirements Thinking Handbook — Part 1

> **What Interviewers Are Actually Testing · The First 5 Minutes Framework · Functional vs Non-Functional Requirements**

---

## 1. What Interviewers Are Actually Testing

When an interviewer says *"Design a PII redaction system"* and goes silent, they are **not** testing whether you know a perfect architecture. They are testing **how you think under ambiguity**.

### 🎯 The Real Scorecard

| What They Say | What They're Really Evaluating |
|---|---|
| "Design a URL shortener" | Can you decompose a vague goal into concrete requirements? |
| "Design a notification platform" | Do you ask clarifying questions or assume? |
| "Design a fraud detection system" | Can you identify trade-offs before touching a whiteboard? |
| "Design a loyalty points engine" | Do you think about edge cases, failures, and scale? |

### The 6 Hidden Signals Interviewers Look For

```
┌──────────────────────────────────────────────────────┐
│          What 1 Vague Line Actually Tests            │
├──────────────────────────────────────────────────────┤
│                                                      │
│  1. AMBIGUITY HANDLING                               │
│     → Do you freeze, or do you start asking?         │
│                                                      │
│  2. REQUIREMENT EXTRACTION                           │
│     → Can you turn vague → specific → actionable?    │
│                                                      │
│  3. PRIORITIZATION UNDER PRESSURE                    │
│     → Do you know what to build first vs later?      │
│                                                      │
│  4. TRADE-OFF AWARENESS                              │
│     → Consistency vs availability? Latency vs cost?  │
│                                                      │
│  5. DOMAIN INTUITION                                 │
│     → Can you infer real-world constraints?          │
│                                                      │
│  6. COMMUNICATION                                    │
│     → Can you structure your thinking out loud?      │
│                                                      │
└──────────────────────────────────────────────────────┘
```

### Why Silence Is The Test

The interviewer's silence is **intentional**. They want to see whether you:

| ❌ What Juniors Do | ✅ What Seniors Do |
|---|---|
| Start drawing boxes immediately | Pause, clarify, and ask questions |
| Pick a database within 30 seconds | Understand the data model first |
| Assume "millions of users" | Ask about expected scale |
| Focus on a single happy path | Think about failures, retries, edge cases |
| Dive into microservices | Ask if monolith is acceptable first |
| Skip non-functional requirements entirely | Surface latency, consistency, compliance concerns |

> [!IMPORTANT]
> **The first 5 minutes determine whether you pass or fail.** An interviewer who sees structured thinking in those minutes will be forgiving about gaps later. A candidate who starts drawing databases without asking a single question has already lost credibility.

---

## 2. The First 5 Minutes Thinking Framework

This is your **reusable checklist** — memorize it. Apply it every time you hear a system title.

### 🧠 The CUIDEFS Framework

**C**larify → **U**sers → **I**nputs/Outputs → **D**o (Core Actions) → **E**rrors → **F**ailures → **S**cale

```
HEAR THE PROMPT
      │
      ▼
┌─ C ─ CLARIFY THE GOAL ──────────────────────────┐
│  "What is the single most important thing        │
│   this system must do?"                          │
│  "Is this internal, B2B, or consumer-facing?"    │
│  "Is this real-time or batch?"                   │
└──────────────────────────────────────────────────┘
      │
      ▼
┌─ U ─ IDENTIFY USERS / ACTORS ───────────────────┐
│  "Who interacts with the system?"                │
│  "Are there admin vs regular users?"             │
│  "Are there external systems or APIs?"           │
└──────────────────────────────────────────────────┘
      │
      ▼
┌─ I ─ IDENTIFY INPUTS AND OUTPUTS ───────────────┐
│  "What data comes in?"                           │
│  "What data goes out?"                           │
│  "What format? Files, events, API calls?"        │
└──────────────────────────────────────────────────┘
      │
      ▼
┌─ D ─ CORE ACTIONS (What Must It DO?) ───────────┐
│  "What are the 3–5 things the system MUST do?"   │
│  "What happens in the happy path?"               │
│  "What can it NOT do? What's out of scope?"      │
└──────────────────────────────────────────────────┘
      │
      ▼
┌─ E ─ ERRORS AND EDGE CASES ─────────────────────┐
│  "What happens when input is invalid?"           │
│  "What if a dependent service is down?"          │
│  "What are the top 3 things that can go wrong?"  │
└──────────────────────────────────────────────────┘
      │
      ▼
┌─ F ─ FAILURE AND CONSTRAINTS ────────────────────┐
│  "What must NEVER happen?" (data loss, corruption)│
│  "Are there compliance / legal requirements?"    │
│  "What SLAs exist? What latency is acceptable?"  │
└──────────────────────────────────────────────────┘
      │
      ▼
┌─ S ─ SCALE AND ENVIRONMENT ─────────────────────┐
│  "How many users / requests / events per day?"   │
│  "Is traffic spiky or steady?"                   │
│  "Single region or global?"                      │
│  "Cloud or on-prem?"                             │
└──────────────────────────────────────────────────┘
```

### Applying CUIDEFS — Live Example

**Prompt:** *"Design a PII redaction system"*

| Step | Question You Ask | Why It Matters |
|------|:-----------------|:---------------|
| **C** — Clarify | "Is this for redacting PII in documents, API responses, logs, or all three?" | Scope determines architecture. Document redaction ≠ real-time API masking. |
| **U** — Users | "Who triggers redaction — end users, internal services, or compliance officers?" | Determines auth model and access patterns. |
| **I** — Inputs/Outputs | "What formats? PDFs, JSON payloads, free-text, images?" | Image PII (OCR) is vastly different from text PII. |
| **D** — Do | "Must it detect PII automatically, or is PII location pre-tagged?" | Auto-detection needs NLP/ML. Pre-tagged is a CRUD operation. |
| **E** — Errors | "What happens if PII is missed? Is there a human review fallback?" | Missed PII can be a legal violation. |
| **F** — Failures | "Must redacted data be unrecoverable? Or reversible with a key?" | Determines whether you hash, encrypt, or mask. |
| **S** — Scale | "How many documents/requests per day? What latency is acceptable?" | 100 docs/day is a batch job. 10K requests/sec is a streaming pipeline. |

> [!TIP]
> **Don't ask all questions at once.** Lead with 2–3 high-impact questions first. The interviewer's answers will naturally guide your follow-ups. Think of it as a conversation, not a questionnaire.

### The 5-Minute Timeline

| Minute | What You Do | Example Output |
|--------|-------------|----------------|
| 0:00–0:30 | **Restate the problem** | "So we need a system that identifies and removes personal information from data before it's stored or shared." |
| 0:30–2:00 | **Ask clarifying questions (C, U, I)** | Surface scope, users, data formats |
| 2:00–3:30 | **State functional requirements (D)** | "The system must: detect PII, redact it, log what was redacted, support multiple formats." |
| 3:30–4:30 | **State non-functional requirements (E, F, S)** | "We need high accuracy, low latency, auditability, and compliance with GDPR." |
| 4:30–5:00 | **Propose scope** | "For this exercise, I'll focus on real-time API redaction for text payloads, and assume ~1K req/sec." |

---

## 3. Functional vs Non-Functional Requirements — Mental Model

### The Core Distinction

```
┌─────────────────────────────────────────────────────────────┐
│                                                             │
│   FUNCTIONAL (FR)              NON-FUNCTIONAL (NFR)         │
│   ─────────────                ─────────────────            │
│   WHAT the system does         HOW WELL it does it          │
│                                                             │
│   "The system must..."         "The system must be..."      │
│                                                             │
│   Verifiable by feature        Verifiable by measurement    │
│   test: does it work?          test: how fast? how reliable?│
│                                                             │
│   Examples:                    Examples:                     │
│   • Detect PII in text         • < 200ms latency            │
│   • Shorten a URL              • 99.9% uptime               │
│   • Send a notification        • GDPR compliant             │
│   • Calculate loyalty points   • Handles 10K req/sec        │
│                                                             │
└─────────────────────────────────────────────────────────────┘
```

### The Sentence Test

A simple trick to classify any requirement:

| Template | Type |
|----------|------|
| "The system **must do** X" | **Functional** |
| "The system **must be** Y" | **Non-Functional** |
| "The system **must do X within** Z" | Both — Functional + NFR constraint |

**Examples:**

| Requirement | FR or NFR? | Why |
|-------------|------------|-----|
| The system must send a push notification | FR | It describes a **capability** |
| The system must deliver notifications within 5 seconds | NFR | It describes a **quality constraint** on that capability |
| The system must detect PII in uploaded documents | FR | It's a **behavior** |
| The system must process documents with 99.5% accuracy | NFR | It's a **quality metric** |
| The system must encrypt PII before storage | FR + NFR | **Action** (encrypt) + **quality** (security) |

### How to Extract FR and NFR from Any System Title

Here's the mental model — for any system, think through these **six extraction lenses**:

#### Lens 1: Core Workflows → Functional Requirements

> *"What does the system DO? List the verbs."*

| System | Core Verbs → FRs |
|--------|-------------------|
| URL Shortener | **Create** short URL, **redirect** to original, **track** clicks |
| Notification Platform | **Accept** notification request, **route** to channel, **deliver** to user, **track** delivery status |
| Fraud Detection System | **Ingest** transaction, **evaluate** risk score, **flag** suspicious activity, **block** transaction |
| PII Redaction System | **Scan** content, **detect** PII entities, **redact/mask** PII, **log** redaction actions |

#### Lens 2: Data Lifecycle → Functional Requirements

> *"What data enters, gets processed, gets stored, gets output?"*

| Stage | Question | Example (Loyalty Points System) |
|-------|----------|------|
| **Ingress** | What data comes in? | Purchase events, point redemption requests |
| **Processing** | What transformation happens? | Calculate points based on rules, validate balance |
| **Storage** | What gets persisted? | Point ledger, transaction history, rules |
| **Egress** | What goes out? | Current balance, point statements, webhooks |

#### Lens 3: Quality Attributes → Non-Functional Requirements

> *"What qualities does the system need?"*

Use the **SCALP-DR** mnemonic:

| Letter | NFR Category | Question to Ask |
|--------|-------------|-----------------|
| **S** | **S**ecurity | Who can access what? Encryption needed? |
| **C** | **C**onsistency | Can data be eventually consistent, or must it be strongly consistent? |
| **A** | **A**vailability | What uptime SLA is required? Can it have downtime? |
| **L** | **L**atency | Real-time? Near-real-time? Batch is OK? |
| **P** | **P**erformance / Scale | How many req/sec? How much data? Traffic spikes? |
| **D** | **D**urability | Can we lose data? What's the backup strategy? |
| **R** | **R**egulatory / Compliance | GDPR? HIPAA? PCI-DSS? SOX? |

#### Lens 4: Failure Scenarios → Hidden Requirements

> *"What happens when things go wrong?"*

| Failure | Requirement It Reveals |
|---------|------------------------|
| Payment service is down | FR: Queue and retry; NFR: Fault tolerance |
| Duplicate request received | FR: Deduplication logic; NFR: Idempotency |
| PII detection misses a field | FR: Human review workflow; NFR: Accuracy SLA |
| Notification not delivered | FR: Retry with backoff; NFR: Delivery guarantee |
| Database fails during write | FR: Transaction rollback; NFR: Data durability |

#### Lens 5: Actors → Access Control Requirements

> *"Who interacts with the system, and what can each actor do?"*

| Actor Type | Example (Order Tracking System) | Implied Requirements |
|------------|------|----------------------|
| End User | Customer checking order status | FR: View order status; NFR: Low latency reads |
| Internal User | Support agent updating status | FR: Manual override capability; NFR: Audit trail |
| External System | Warehouse sending shipment events | FR: Webhook/event ingestion; NFR: API rate limiting |
| Admin | Platform admin configuring rules | FR: Admin dashboard; NFR: RBAC, audit logging |

#### Lens 6: Time Sensitivity → Processing Model

> *"When must things happen?"*

| Time Sensitivity | Processing Model | Example |
|---|---|---|
| Immediately (< 100ms) | Synchronous, in-request | Fraud check during payment |
| Soon (seconds to minutes) | Async, event-driven | Notification delivery |
| Eventually (minutes to hours) | Batch processing | Daily loyalty points calculation |
| Scheduled | Cron / scheduled jobs | Monthly compliance report generation |

### Complete Extraction Example: Notification Platform

Starting from just the title *"Design a notification platform"*, here's how the lenses produce requirements:

**Functional Requirements (What it does):**

| # | Requirement | Discovered Via |
|---|-------------|----------------|
| FR1 | Accept notification requests via API | Lens 1 (Core Workflow) |
| FR2 | Route notifications to correct channel (email, SMS, push, in-app) | Lens 1 (Core Workflow) |
| FR3 | Deliver notification to end user | Lens 1 (Core Workflow) |
| FR4 | Support templates with dynamic variables | Lens 2 (Data Lifecycle — what data enters) |
| FR5 | Track delivery status (sent, delivered, failed, read) | Lens 2 (Data Lifecycle — what goes out) |
| FR6 | Support user preferences (opt-in/opt-out, channel preference) | Lens 5 (Actors — end user) |
| FR7 | Retry failed deliveries | Lens 4 (Failures) |
| FR8 | Allow admins to manage templates and channels | Lens 5 (Actors — admin) |
| FR9 | Support scheduling (send at specific time) | Lens 6 (Time Sensitivity) |
| FR10 | Support batch notifications (e.g., marketing campaigns) | Lens 6 (Time Sensitivity) |

**Non-Functional Requirements (How well it does it):**

| # | Requirement | Discovered Via |
|---|-------------|----------------|
| NFR1 | Deliver within 5 seconds for real-time notifications | Lens 3 — Latency |
| NFR2 | Handle 100K+ notifications/minute during peak | Lens 3 — Performance |
| NFR3 | 99.9% delivery success rate | Lens 3 — Availability |
| NFR4 | At-least-once delivery guarantee | Lens 4 — Failure (no silent drops) |
| NFR5 | Idempotent delivery (no duplicate notifications) | Lens 4 — Failure (duplicates) |
| NFR6 | Audit trail of all sent notifications | Lens 3 — Regulatory |
| NFR7 | User data handling compliant with GDPR | Lens 3 — Regulatory |
| NFR8 | Multi-tenant support for SaaS delivery | Lens 5 — Actors (B2B) |
| NFR9 | Horizontally scalable | Lens 3 — Performance |
| NFR10 | Graceful degradation if one channel is down | Lens 4 — Failure |

> [!TIP]
> **Pattern to remember:** Start with the **verbs** (what it does) → then challenge each verb with **"how well?"** and **"what if it fails?"** That naturally produces both FR and NFR.

---

*Continue to [Part 2 →](./Part-2_Requirement-Discovery-and-Thinking-From-Title.md) — Requirement Discovery Framework, Thinking from Title Alone, and Hidden Requirement Patterns*
