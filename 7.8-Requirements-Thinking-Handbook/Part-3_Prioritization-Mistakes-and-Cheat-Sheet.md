# Requirements Thinking Handbook — Part 3

> **Requirement Prioritization · Common Mistakes · Reusable Requirement Extraction Cheat Sheet**

---

## 7. Requirement Prioritization

You've extracted 15+ requirements. **You cannot build them all.** Interviewers want to see that you can ruthlessly prioritize.

### The MoSCoW Method — Adapted for Interviews

| Priority | Label | Meaning | Interview Rule of Thumb |
|----------|-------|---------|------------------------|
| 🔴 | **Must Have** | System is useless without this | Cover these in your design — if you skip one, you fail |
| 🟡 | **Should Have** | Important but system works without it in V1 | Mention these, explain why you'd add them in V2 |
| 🔵 | **Could Have** | Nice-to-have, adds polish | Mention briefly to show awareness, don't design for them |
| ⚪ | **Won't Have** | Explicitly out of scope | State these to show you can set boundaries |

### Prioritization Applied: Notification Platform

| Requirement | Priority | Reasoning |
|-------------|----------|-----------|
| Accept and deliver notifications | 🔴 Must | Core purpose of the system |
| Multi-channel routing (email, SMS, push) | 🔴 Must | Defining feature |
| Retry failed deliveries | 🔴 Must | Reliability is fundamental |
| Delivery tracking (sent/delivered/failed) | 🔴 Must | Essential for operations |
| Template support with variables | 🟡 Should | Important but hardcoded messages work for V1 |
| User preference management (opt-out) | 🟡 Should | Compliance need, but can be manual initially |
| Scheduling (send at future time) | 🟡 Should | Valuable but not blocking V1 |
| Batch campaigns | 🔵 Could | Marketing feature, not core infrastructure |
| Read receipts | 🔵 Could | Nice analytics but not essential |
| A/B testing for templates | ⚪ Won't | Not V1 scope |
| Multi-language templates | ⚪ Won't | Defer unless global launch |

### How Senior Engineers Prioritize Under Ambiguity

When you don't have perfect information, use these heuristics:

#### Heuristic 1: "What breaks if this is missing?"

```
If removing this requirement makes the system:
  → Useless         → 🔴 Must Have
  → Dangerous       → 🔴 Must Have (safety/compliance)
  → Inconvenient    → 🟡 Should Have
  → Slightly worse  → 🔵 Could Have
```

#### Heuristic 2: "Revenue vs Risk vs Reach"

| Factor | Question | High Impact = Higher Priority |
|--------|----------|-------------------------------|
| **Revenue** | Does this directly affect money flowing through the system? | Payment processing, fraud prevention, pricing |
| **Risk** | Does skipping this create legal, security, or data-loss risk? | Compliance, encryption, audit logging |
| **Reach** | Does this affect all users or a small subset? | Core workflow (all users) vs admin features (few users) |

#### Heuristic 3: "The Dependencies Test"

```
If Requirement A depends on Requirement B being built first:
  → B is higher priority than A

Example:
  "Retry failed deliveries" depends on "Track delivery status"
  → Status tracking is higher priority
```

#### Heuristic 4: "The Reversibility Test"

> *"How hard is it to add this later?"*

| Easy to add later | Hard to add later |
|---|---|
| UI improvements | Data model changes |
| New notification channels | Consistency model (eventual ↔ strong) |
| Analytics dashboards | Encryption at rest |
| Batch processing | Multi-tenancy isolation |
| Template engine | Event schema versioning |

**Defer** easy-to-add requirements. **Prioritize** hard-to-change architectural decisions.

### Interview Prioritization Script

When you're ready to state priorities, use this format:

> *"For the scope of this interview, I'll focus on the core flow: [Must-haves]. I'll mention but not deeply design [Should-haves]. And I'm explicitly deferring [Won't-haves] to keep us focused."*

**Example:**

> *"For this notification platform, I'll focus on: accepting notification requests, routing to email/SMS/push, retry on failure, and delivery tracking. I'll mention but defer template management and user preferences. And I'm explicitly putting batch campaigns and A/B testing out of scope for V1."*

---

## 8. Common Mistakes Candidates Make

### ❌ Mistake 1: Jumping to Database Choice Immediately

```
❌ "So we'll use PostgreSQL because..."    (minute 1)
✅ "Let me first understand what data we    (minute 1)
    need to store and how it's accessed"
```

**Why it's wrong:** The database choice depends on read/write ratio, consistency needs, data shape, and scale — all of which you haven't clarified yet.

**Fix:** Defer technology choices until after requirements are clear. Say: *"I'll choose the storage layer once we understand the access patterns."*

---

### ❌ Mistake 2: Assuming Unrealistic Scale

```
❌ "We need to handle 1 billion users..."   (without asking)
✅ "What scale are we targeting?             (ask first)
    Are we designing for 1K or 1M req/sec?"
```

**Why it's wrong:** Designing for Google-scale when the system serves 1,000 users leads to over-engineering. Interviewers see this as a lack of pragmatism.

**Fix:** Always ask about scale. Then design for the stated scale with a plan for growth. Say: *"I'll design for 10K req/sec with horizontal scaling when we need 100K."*

---

### ❌ Mistake 3: Ignoring Non-Functional Requirements

```
❌ Lists 5 features, then draws boxes       (no NFRs mentioned)
✅ Lists features, THEN says:
    "Now let me think about consistency,
     latency, and fault tolerance needs"
```

**Why it's wrong:** Architecture is shaped by NFRs, not features. A notification system that *must deliver in < 1 second* has a completely different architecture than one that delivers *within 1 hour*.

**Fix:** Explicitly state 3–5 NFRs before designing. Use the **SCALP-DR** mnemonic from Part 1.

---

### ❌ Mistake 4: Missing Compliance and Security

```
❌ Designs a payment system with no mention of PCI-DSS
❌ Designs a health records system with no mention of HIPAA
❌ Stores user emails without mentioning GDPR
```

**Why it's wrong:** In real production, missing compliance can shut down a company. Interviewers expect you to recognize when data is sensitive.

**Fix:** Ask yourself: *"Does this system touch PII, money, or health data?"* If yes, mention the relevant regulation.

| Data Type | Regulation to Mention |
|-----------|----------------------|
| Payment card data | PCI-DSS |
| Health records | HIPAA |
| EU user personal data | GDPR |
| Financial reporting data | SOX |
| Children's data | COPPA |

---

### ❌ Mistake 5: Over-Engineering Before Understanding the Problem

```
❌ "We'll use event sourcing with CQRS and a service mesh with..."
    → Before even knowing if there are 10 or 10M users

✅ "Let me start with the simplest design that meets our requirements,
    then we can discuss where we'd optimize for scale."
```

**Why it's wrong:** Over-engineering signals that you don't understand trade-offs. Every architectural pattern has a cost, and senior engineers justify each choice.

**Fix:** Start simple, then add complexity where NFRs demand it. Say: *"A monolith works here initially. If we need to scale the notification sending independently from template management, that's where I'd split first."*

---

### ❌ Mistake 6: Designing Without Stating Assumptions

```
❌ Silently assumes the system is internal, single-tenant, low-scale
✅ "I'm going to assume this is a customer-facing system with
    ~50K DAU. Let me know if that's off."
```

**Why it's wrong:** Unstated assumptions lead to a design that doesn't match the interviewer's expectations, and you don't even know they disagree until the end.

**Fix:** State every major assumption explicitly. The interviewer will correct you immediately, saving time.

---

### ❌ Mistake 7: Treating Requirements as a One-Time Activity

```
❌ Lists requirements once, then never revisits them
✅ "Now that we've designed the write path, I realize we also
    need a requirement for idempotent writes. Let me add that."
```

**Why it's wrong:** Requirements emerge as you design. Senior engineers iterate between requirements and design, refining both.

**Fix:** As you design, keep checking: *"Does this design reveal any new requirements I missed?"*

---

### Summary: Mistake → Fix Quick Reference

| # | Mistake | Fix |
|---|---------|-----|
| 1 | Jump to database choice | Defer tech choices until access patterns are clear |
| 2 | Assume unrealistic scale | Ask about scale, design for stated target |
| 3 | Skip non-functional requirements | Use SCALP-DR, state 3–5 NFRs explicitly |
| 4 | Miss compliance/security | Ask *"Does this touch PII, money, or health data?"* |
| 5 | Over-engineer prematurely | Start simple, add complexity where NFRs demand it |
| 6 | Hide assumptions | State every assumption; invite correction |
| 7 | Treat requirements as fixed | Iterate between requirements and design continuously |

---

## 9. Reusable Requirement Extraction Cheat Sheet

### 📋 The 60-Second Checklist

Run through this list mentally whenever you hear a new system title:

```
┌────────────────────────────────────────────────────────────┐
│          REQUIREMENT EXTRACTION CHECKLIST                   │
│          ────────────────────────────────                   │
│                                                            │
│  □ 1. Restate the problem in my own words                  │
│  □ 2. Identify the users / actors (who uses this?)         │
│  □ 3. List 3–5 core actions (what must it DO?)             │
│  □ 4. Identify inputs and outputs (what data flows?)       │
│  □ 5. Apply SCALP-DR for non-functional requirements       │
│       S — Security    C — Consistency   A — Availability   │
│       L — Latency     P — Performance   D — Durability     │
│       R — Regulatory                                       │
│  □ 6. Ask "What must NEVER happen?" (uncover failures)     │
│  □ 7. Surface 2–3 hidden requirements (auth, audit,        │
│       idempotency, retry, compliance, rate-limiting)       │
│  □ 8. State assumptions explicitly                         │
│  □ 9. Prioritize: Must / Should / Could / Won't            │
│  □ 10. Set scope for the interview session                 │
│                                                            │
└────────────────────────────────────────────────────────────┘
```

### 📝 The Interview Template

Use this mental template when you start talking:

---

> **"Let me start by restating the problem..."**
>
> *[Restate in your own words. Confirm with interviewer.]*
>
> **"Before diving into design, I'd like to clarify a few things..."**
>
> 1. *[Ask scope question — real-time vs batch? Internal vs external?]*
> 2. *[Ask scale question — how many users/requests/events?]*
> 3. *[Ask constraint question — consistency vs availability priority?]*
>
> **"Based on that, here are the functional requirements I'd focus on..."**
>
> - FR1: *[Core action 1]*
> - FR2: *[Core action 2]*
> - FR3: *[Core action 3]*
> - FR4–5: *[Supporting actions]*
>
> **"And the non-functional requirements..."**
>
> - NFR1: *[Dominant quality attribute — latency / consistency / accuracy]*
> - NFR2: *[Scale target]*
> - NFR3: *[Compliance / security concern]*
>
> **"I'm also keeping in mind these cross-cutting concerns..."**
>
> - *[Hidden requirement 1 — e.g., idempotency]*
> - *[Hidden requirement 2 — e.g., audit logging]*
>
> **"For scope, I'll focus on [Must-haves], mention but defer [Should-haves], and explicitly exclude [Won't-haves]."**
>
> **"Now let me walk through the high-level design..."**

---

### 🧭 The Question Sequence

When you hear a system title, ask questions in this order. Each answer unlocks the next question:

```
ROUND 1 — SCOPE (What are we building?)
├── "What is the primary use case?"
├── "Is this internal, B2B, or consumer-facing?"
└── "Real-time, near-real-time, or batch processing?"

ROUND 2 — USERS (Who uses it?)
├── "Who are the primary actors?"
├── "Are there admin/support roles?"
└── "Are there external system integrations?"

ROUND 3 — DATA (What flows through it?)
├── "What data comes in? In what format?"
├── "What data goes out? To whom?"
└── "What needs to be persisted vs ephemeral?"

ROUND 4 — CONSTRAINTS (What limits us?)
├── "What scale are we designing for?"
├── "What latency is acceptable?"
├── "Consistency vs availability — which wins?"
└── "Any compliance requirements?"

ROUND 5 — FAILURES (What goes wrong?)
├── "What must never happen?"
├── "What's the blast radius of a disruption?"
└── "What's the recovery expectation?"
```

### 🏷️ Requirement Categories Quick Reference Card

| Category | Question Shorthand | FR or NFR |
|----------|-------------------|-----------|
| Core Workflow | "What must it DO?" | FR |
| Data Model | "What data enters, transforms, exits?" | FR |
| Access Control | "Who can do what?" | FR + NFR |
| Error Handling | "What if X fails?" | FR |
| Latency | "How fast?" | NFR |
| Consistency | "How correct?" | NFR |
| Availability | "How reliable?" | NFR |
| Scale | "How much?" | NFR |
| Security | "How safe?" | NFR |
| Compliance | "What regulations?" | NFR |
| Auditability | "Who did what, when?" | FR + NFR |
| Durability | "Can we lose this data?" | NFR |
| Observability | "How do we know it's healthy?" | NFR |

### 🧠 Mnemonics Summary

| Mnemonic | What It Helps With | Expansion |
|----------|-------------------|-----------|
| **CUIDEFS** | First 5 minutes structure | **C**larify · **U**sers · **I**nputs/Outputs · **D**o · **E**rrors · **F**ailures · **S**cale |
| **SCALP-DR** | Non-functional requirements | **S**ecurity · **C**onsistency · **A**vailability · **L**atency · **P**erformance · **D**urability · **R**egulatory |
| **MoSCoW** | Prioritization | **M**ust · **S**hould · **C**ould · **W**on't |

---

### 🎯 The One-Sentence Rule

> **If you remember nothing else, remember this:**
>
> *Before drawing a single box, answer three questions:*
> 1. ***What*** must the system do? — (Functional Requirements)
> 2. ***How well*** must it do it? — (Non-Functional Requirements)
> 3. ***What must never happen?*** — (Failure Modes & Hidden Requirements)
>
> *Everything else is details.*

---

*← Back to [Part 1](./Part-1_What-Interviewers-Test-and-First-5-Minutes.md) · [Part 2](./Part-2_Requirement-Discovery-and-Thinking-From-Title.md)*

*This is Part 3 of the [Requirements Thinking Handbook](./README.md).*
