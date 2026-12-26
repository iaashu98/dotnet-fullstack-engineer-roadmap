# Requirements Thinking Handbook — Part 2

> **Requirement Discovery Framework · Thinking from the Title Alone · Hidden Requirement Patterns**

---

## 4. Requirement Discovery Framework

This framework works for **any** system title — in interviews, sprint planning, story refinement, or modernization discussions. Memorize these eight categories.

### 🔍 The 8-Category Discovery Matrix

For every system you encounter, systematically work through each row:

| # | Category | Key Questions | What It Reveals |
|---|----------|--------------|-----------------|
| 1 | **WHO uses it?** | Who are the primary users? Are there internal vs external users? Are there machines/services as users? | Actors, access control, multi-tenancy |
| 2 | **WHAT is the core workflow?** | What are the 3–5 things the system absolutely must do? What is the happy path? | Core functional requirements |
| 3 | **WHAT data enters and leaves?** | What's the input format? What's the output? What transformations happen? | Data model, API contracts, integrations |
| 4 | **WHAT failures matter most?** | What must NEVER happen? What's the blast radius of a failure? | Error handling, retries, circuit breakers |
| 5 | **WHAT scale matters?** | How many users? Requests/sec? Data volume per day/year? Peak vs average? | Capacity planning, horizontal scaling |
| 6 | **WHAT trade-off matters most?** | Consistency vs Availability? Latency vs Throughput? Accuracy vs Speed? Cost vs Performance? | Architecture decisions, CAP/PACELC |
| 7 | **WHAT legal/security/compliance?** | PII involved? Regulated industry? Audit requirements? Data residency? | Encryption, compliance, data retention |
| 8 | **WHAT edge cases exist?** | What if input is malformed? What about race conditions? Timezone issues? Currency conversion? | Validation logic, idempotency, i18n |

### How to Use This in Practice

**Interview setting:** Ask 2–3 questions from the categories that feel most impactful for the given system. The interviewer's answers unlock the next questions.

**Sprint refinement:** Walk through all 8 categories systematically. Document what's known vs unknown.

**Legacy modernization:** Focus heavily on categories 4 (failures), 5 (scale), and 8 (edge cases) — these are where legacy systems silently break.

### Discovery Matrix Applied: Order Tracking System

**Prompt:** *"Design an order tracking system"*

| Category | Question | Likely Answer | Requirement Extracted |
|----------|----------|---------------|----------------------|
| **WHO** | "Customers, merchants, or internal ops?" | All three | FR: Role-based views; NFR: Multi-tenant RBAC |
| **WORKFLOW** | "Track from when? Order placed? Shipped? Both?" | End-to-end | FR: Status lifecycle management (placed → confirmed → shipped → delivered) |
| **DATA** | "What events update the status?" | Warehouse, carrier, delivery APIs | FR: Webhook ingestion from external systems |
| **FAILURES** | "What if a carrier API goes down?" | Must not lose updates | NFR: Durable event queue; FR: Retry with backoff |
| **SCALE** | "How many orders/day?" | 500K orders, 3M status updates | NFR: High-throughput write path |
| **TRADE-OFFS** | "Consistency vs latency for status display?" | Eventual consistency OK, < 30s staleness | NFR: Eventually consistent reads acceptable |
| **COMPLIANCE** | "Does it store customer addresses?" | Yes | NFR: PII protection, GDPR-compliant data retention |
| **EDGE CASES** | "What if events arrive out of order?" | Must handle reordering | FR: Event sequencing / idempotent processing |

---

## 5. How to Think About the System from the Title Alone

Before the interviewer answers a single question, your brain should already be generating hypotheses. Here's how to **pre-load your thinking** for 10 common system design prompts.

### The Pre-Loading Mental Process

```
HEAR THE TITLE
      │
      ▼
  ┌────────────────────────────────────────┐
  │  Step 1: WHAT'S THE REAL PROBLEM?      │
  │  → What business pain does this solve? │
  │  → Who would pay for this?             │
  └────────────────────────────────────────┘
      │
      ▼
  ┌────────────────────────────────────────┐
  │  Step 2: WHAT ARE THE OBVIOUS FRs?     │
  │  → List the core verbs immediately     │
  │  → What's the happy path?              │
  └────────────────────────────────────────┘
      │
      ▼
  ┌────────────────────────────────────────┐
  │  Step 3: WHAT NFRs MATTER HERE?        │
  │  → Apply SCALP-DR to this domain       │
  │  → Which quality attribute dominates?  │
  └────────────────────────────────────────┘
      │
      ▼
  ┌────────────────────────────────────────┐
  │  Step 4: WHAT SHOULD I ASK FIRST?      │
  │  → 2–3 questions that unlock scope     │
  │  → Focus on the biggest unknowns       │
  └────────────────────────────────────────┘
```

---

### System 1: PII Redaction System

| Aspect | Analysis |
|--------|----------|
| **Real Business Problem** | Prevent exposure of personal data (names, SSNs, emails, credit cards) in logs, documents, API responses, or shared datasets — to avoid legal liability and compliance violations. |
| **Likely Functional Requirements** | • Scan text/documents for PII entities<br>• Support multiple PII types (SSN, email, phone, name, address, credit card)<br>• Redact/mask detected entities<br>• Support multiple input formats (plain text, JSON, PDF, images)<br>• Log what was redacted and where<br>• Provide API for real-time redaction<br>• Allow configuration of redaction rules per tenant |
| **Likely Non-Functional Requirements** | • **Accuracy**: High recall (missed PII = legal breach)<br>• **Latency**: < 200ms for real-time API mode<br>• **Compliance**: GDPR, HIPAA, PCI-DSS relevant<br>• **Auditability**: Every redaction action must be logged<br>• **Security**: Redacted data must be unrecoverable from output<br>• **Scalability**: Handle batch processing of large document sets |
| **Key Clarifying Questions** | 1. Real-time API redaction, batch document processing, or both?<br>2. Must detection be ML-based or pattern-based (regex)?<br>3. Is the redaction reversible (tokenization) or permanent (masking)?<br>4. What PII taxonomy do we follow (NIST, custom)? |

---

### System 2: URL Shortener

| Aspect | Analysis |
|--------|----------|
| **Real Business Problem** | Create short, shareable links that redirect to original URLs. Track engagement. Used in marketing, SMS (character limits), and link management. |
| **Likely Functional Requirements** | • Generate short URL from long URL<br>• Redirect short URL to original<br>• Track click analytics (count, referrer, geography, device)<br>• Support custom aliases ("mysite.co/sale2024")<br>• Support link expiration<br>• Provide API + web UI for creation |
| **Likely Non-Functional Requirements** | • **Latency**: Redirect must happen in < 50ms (read-heavy)<br>• **Availability**: 99.99% — broken links are unacceptable<br>• **Scale**: Billions of reads, millions of writes<br>• **Consistency**: Eventual consistency OK for analytics, strong for redirect mapping<br>• **Durability**: Links must persist for their configured lifetime |
| **Key Clarifying Questions** | 1. Expected read-to-write ratio?<br>2. Do short URLs ever expire? Is TTL configurable?<br>3. Do we need detailed analytics or just click counts?<br>4. Multi-tenant (SaaS) or single-organization use? |

---

### System 3: Ride-Sharing App

| Aspect | Analysis |
|--------|----------|
| **Real Business Problem** | Match riders with nearby drivers in real-time. Handle pricing, payments, navigation, and trust/safety. |
| **Likely Functional Requirements** | • Rider requests ride (pickup, destination)<br>• Match rider with nearest available driver<br>• Real-time driver location tracking<br>• Calculate fare (distance, time, surge pricing)<br>• Process payment on ride completion<br>• Rider and driver ratings<br>• Trip history |
| **Likely Non-Functional Requirements** | • **Latency**: Matching must happen in seconds<br>• **Availability**: 99.99% — riders stranded if system is down<br>• **Consistency**: Strong consistency for payments; eventual for tracking<br>• **Scale**: Millions of concurrent users, high GPS event throughput<br>• **Geospatial**: Efficient proximity queries at scale |
| **Key Clarifying Questions** | 1. Single city or multi-region?<br>2. Do we handle payments in-house or delegate to Stripe/PayPal?<br>3. Is surge pricing in scope?<br>4. Should we support ride-sharing (carpooling)? |

---

### System 4: Chat Application

| Aspect | Analysis |
|--------|----------|
| **Real Business Problem** | Enable real-time messaging between users. Can be 1:1, group, or channel-based. Possibly within a product (Slack-like) or consumer (WhatsApp-like). |
| **Likely Functional Requirements** | • Send and receive messages in real-time<br>• 1:1 and group conversations<br>• Message persistence and history<br>• Read receipts and typing indicators<br>• Media sharing (images, files)<br>• User online/offline presence<br>• Search message history |
| **Likely Non-Functional Requirements** | • **Latency**: Message delivery < 1 second<br>• **Availability**: 99.99% — messaging is core<br>• **Ordering**: Messages must appear in correct order<br>• **Durability**: Messages must never be lost<br>• **Scale**: Millions of concurrent WebSocket connections<br>• **Security**: End-to-end encryption (for consumer), at-rest encryption |
| **Key Clarifying Questions** | 1. 1:1 only, or group chat too? How large can groups be?<br>2. Is message history stored forever or time-bounded?<br>3. End-to-end encryption needed?<br>4. Do we need presence (online/offline/typing)? |

---

### System 5: Fraud Detection System

| Aspect | Analysis |
|--------|----------|
| **Real Business Problem** | Identify and prevent fraudulent transactions in real-time to protect revenue, user accounts, and regulatory compliance. |
| **Likely Functional Requirements** | • Ingest transaction events in real-time<br>• Evaluate risk score per transaction<br>• Apply rules engine (velocity checks, geo anomalies, device fingerprinting)<br>• Flag/block suspicious transactions<br>• Support manual review queue for borderline cases<br>• Feedback loop for false positive/negative labeling<br>• Generate fraud reports |
| **Likely Non-Functional Requirements** | • **Latency**: Must score within 100ms (inline with payment flow)<br>• **Accuracy**: False negatives cost money; false positives lose customers<br>• **Availability**: 99.99% — cannot block all legit transactions<br>• **Auditability**: Every decision must be explainable and logged<br>• **Compliance**: PCI-DSS, SOX for financial systems |
| **Key Clarifying Questions** | 1. Rule-based, ML-based, or hybrid scoring?<br>2. Block in real-time or flag for review?<br>3. What data signals are available (transaction, user history, device, IP)?<br>4. What's the acceptable false positive rate? |

---

### System 6: Search Autocomplete

| Aspect | Analysis |
|--------|----------|
| **Real Business Problem** | Provide instant, relevant search suggestions as the user types — improving search speed, reducing typos, and guiding discovery. |
| **Likely Functional Requirements** | • Return top-N suggestions per keystroke<br>• Rank suggestions by relevance (popularity, personalization, recency)<br>• Support prefix matching and fuzzy matching<br>• Handle typo correction<br>• Update suggestion index with new content/queries<br>• Support multi-language |
| **Likely Non-Functional Requirements** | • **Latency**: < 50ms per keystroke (users expect instant)<br>• **Availability**: 99.9% — degraded search is OK, broken is not<br>• **Scale**: Millions of queries/sec during peak<br>• **Freshness**: New popular queries should appear within minutes<br>• **Personalization**: Trade-off between global vs user-specific rankings |
| **Key Clarifying Questions** | 1. Is this for a search engine, e-commerce, or internal tool?<br>2. Prefix-only or fuzzy/typo-tolerant?<br>3. How often does the suggestion corpus get updated?<br>4. Personalized suggestions or global trending only? |

---

### System 7: Inventory Management System

| Aspect | Analysis |
|--------|----------|
| **Real Business Problem** | Track product stock levels across warehouses and channels. Prevent overselling, support replenishment, and provide real-time visibility. |
| **Likely Functional Requirements** | • Track stock levels per product per location<br>• Reserve inventory on order placement<br>• Deduct on fulfillment, restore on cancellation<br>• Support multi-warehouse with transfer tracking<br>• Low-stock alerts and reorder triggers<br>• Inventory audit/reconciliation<br>• Bulk import/export |
| **Likely Non-Functional Requirements** | • **Consistency**: **Strong** — overselling = revenue loss + angry customers<br>• **Availability**: 99.9% during business hours<br>• **Scale**: Millions of SKUs, thousands of concurrent updates<br>• **Latency**: Stock check during checkout < 100ms<br>• **Auditability**: Full history of every stock movement |
| **Key Clarifying Questions** | 1. Single warehouse or multi-warehouse?<br>2. Does this integrate with e-commerce checkout (real-time reserve)?<br>3. Is there a physical inventory reconciliation process?<br>4. FIFO, LIFO, or specific lot tracking? |

---

### System 8: Notification Platform

| Aspect | Analysis |
|--------|----------|
| **Real Business Problem** | Centralized system to send notifications across channels (email, SMS, push, in-app, webhook). Used by multiple internal services as a shared platform. |
| **Likely Functional Requirements** | • Accept notification requests via API<br>• Route to appropriate channel(s)<br>• Support templates with variable substitution<br>• User preference management (opt-in/out, channel preference, quiet hours)<br>• Delivery tracking and status reporting<br>• Retry failed deliveries<br>• Scheduling and batching |
| **Likely Non-Functional Requirements** | • **Latency**: Real-time notifications < 5s; batch within SLA<br>• **Reliability**: At-least-once delivery; idempotent<br>• **Scale**: 100K+ notifications/minute peak<br>• **Multi-tenancy**: Multiple teams/services use the same platform<br>• **Compliance**: GDPR (consent), CAN-SPAM (unsubscribe), TCPA (SMS) |
| **Key Clarifying Questions** | 1. Which channels are in scope for V1?<br>2. Do we own the channel providers or integrate with third-party (SendGrid, Twilio)?<br>3. Is this a shared platform (multi-tenant) or single-service use?<br>4. What priority levels exist (critical alerts vs marketing)? |

---

### System 9: Loyalty Points System

| Aspect | Analysis |
|--------|----------|
| **Real Business Problem** | Incentivize customer behavior by awarding and redeeming points. Drives retention and repeat purchases. Must be financially accurate — points are a liability on the balance sheet. |
| **Likely Functional Requirements** | • Award points on qualifying actions (purchase, referral, milestone)<br>• Calculate points based on configurable rules<br>• Maintain point balance per user (ledger)<br>• Redeem points toward purchases or rewards<br>• Support point expiration policies<br>• Point transfer between users<br>• Statement/history view |
| **Likely Non-Functional Requirements** | • **Consistency**: **Strong** — double-spend is unacceptable (financial data)<br>• **Auditability**: Full ledger trail; every credit/debit must be traced<br>• **Accuracy**: Zero tolerance for calculation errors in point balance<br>• **Availability**: 99.9% — redemption during checkout is critical<br>• **Compliance**: Financial regulations around loyalty as liability |
| **Key Clarifying Questions** | 1. Is point value fixed (1 point = $0.01) or variable?<br>2. Can points expire? What's the expiration policy?<br>3. Can points be transferred or gifted?<br>4. Do points accrue in real-time or via batch reconciliation? |

---

### System 10: Audit Logging Platform

| Aspect | Analysis |
|--------|----------|
| **Real Business Problem** | Record who did what, when, and where — for security investigation, compliance, debugging, and accountability. Required by almost every regulated industry. |
| **Likely Functional Requirements** | • Capture audit events from multiple services<br>• Standardized event schema (who, what, when, where, outcome)<br>• Immutable log storage (append-only, tamper-evident)<br>• Search and filter logs by actor, action, resource, time range<br>• Retention policy management<br>• Export for compliance reporting<br>• Alert on suspicious patterns |
| **Likely Non-Functional Requirements** | • **Durability**: Logs must NEVER be lost<br>• **Immutability**: Logs must be tamper-proof (append-only, cryptographic chaining)<br>• **Latency**: Write path must be fast (< 50ms) to not block source systems<br>• **Scale**: High write throughput from many services<br>• **Compliance**: SOX, HIPAA, GDPR audit requirements<br>• **Searchability**: Must query across billions of records efficiently |
| **Key Clarifying Questions** | 1. How long must logs be retained (30 days? 7 years?)?<br>2. Must logs be tamper-proof (blockchain-style) or just append-only?<br>3. Real-time alerting on audit events, or query-only?<br>4. What compliance framework drives this (SOX, HIPAA, PCI)? |

---

### Pattern Summary Across All 10 Systems

| System | Dominant FR Theme | Dominant NFR Theme |
|--------|-------------------|---------------------|
| PII Redaction | Detection + Masking | Accuracy + Compliance |
| URL Shortener | Create + Redirect | Latency + Availability |
| Ride-Sharing | Matching + Tracking | Low Latency + Geospatial Scale |
| Chat App | Real-time Messaging | Connection Scale + Ordering |
| Fraud Detection | Risk Scoring + Blocking | Latency + Accuracy |
| Search Autocomplete | Prefix Matching + Ranking | Ultra-Low Latency + Freshness |
| Inventory Management | Stock Tracking + Reservation | Strong Consistency + Auditability |
| Notification Platform | Multi-Channel Delivery | Reliability + Scale |
| Loyalty Points | Ledger Management | Strong Consistency + Financial Accuracy |
| Audit Logging | Immutable Event Capture | Durability + Tamper-Proof + Compliance |

> [!IMPORTANT]
> **Every system has a "dominant NFR" that shapes the entire architecture.** Find it within your first 5 minutes. For financial systems → consistency. For real-time systems → latency. For compliance systems → auditability. This single insight is more valuable than any component diagram.

---

## 6. Hidden Requirement Patterns

These are requirements **interviewers expect you to surface** but almost never mention in the prompt. Raising them proactively signals senior-level thinking.

### 🔒 The 12 Hidden Requirements

| # | Hidden Requirement | What It Means | When It Matters |
|---|-------------------|---------------|-----------------|
| 1 | **Authentication / Authorization** | Who can access the system? What can each role do? | Always. Every system has users. |
| 2 | **Audit Logging** | Tracking who did what, when | Financial systems, healthcare, compliance-heavy domains |
| 3 | **Monitoring & Alerting** | System health observability, dashboards, on-call alerts | Any production system |
| 4 | **Retry Handling** | Automatic retry on transient failures (network, timeout) | Distributed systems, API integrations |
| 5 | **Idempotency** | Same request processed twice must produce one result | Payment processing, notification delivery, order creation |
| 6 | **Disaster Recovery** | RTO/RPO targets; backup and restore strategy | Data-critical systems, financial, healthcare |
| 7 | **Compliance** | GDPR, HIPAA, PCI-DSS, SOX — depends on domain | PII, payments, healthcare, financial reporting |
| 8 | **Data Retention** | How long is data kept? When is it purged? | GDPR (right to delete), storage cost optimization |
| 9 | **Multi-Tenancy** | Isolate data/config between customers or teams | SaaS platforms, shared internal services |
| 10 | **Internationalization (i18n)** | Multi-language, timezone, currency, date formats | Consumer-facing products, global deployments |
| 11 | **Rate Limiting** | Protect the system from abuse or overload | Public APIs, notification systems, shared platforms |
| 12 | **Graceful Degradation** | What happens when a dependency is down? Fallback behavior? | Any system with external dependencies |

### How to Know Which Hidden Requirements Apply

Use this decision guide:

```
Does the system handle money?
  → YES: Idempotency, Audit Logging, Compliance (PCI/SOX), Strong Consistency

Does the system expose a public API?
  → YES: Rate Limiting, Authentication, Input Validation

Does the system store user data?
  → YES: GDPR/Data Retention, Encryption, Right to Delete

Does the system call external services?
  → YES: Retry Handling, Circuit Breaker, Graceful Degradation

Is the system multi-team or multi-customer?
  → YES: Multi-Tenancy, RBAC, Resource Isolation

Is the system used globally?
  → YES: Internationalization, Timezone handling, CDN, Multi-region

Is the system in a regulated industry?
  → YES: Compliance, Audit Logging, Data Residency, Encryption
```

### Hidden Requirements by System — Quick Reference

| System | Hidden Requirements You Should Mention |
|--------|---------------------------------------|
| PII Redaction | Audit logging, compliance (GDPR/HIPAA), data retention, encryption at rest |
| URL Shortener | Rate limiting (abuse prevention), monitoring (link health), analytics GDPR |
| Ride-Sharing | Disaster recovery, i18n, fraud detection, driver background checks |
| Chat Application | E2E encryption, message retention policies, abuse/spam detection |
| Fraud Detection | Audit trail (explainability), model retraining pipeline, compliance |
| Search Autocomplete | Rate limiting, abuse filtering (inappropriate terms), A/B testing support |
| Inventory Management | Audit logging (stock discrepancy investigation), disaster recovery |
| Notification Platform | Rate limiting (spam prevention), GDPR consent, unsubscribe compliance |
| Loyalty Points | Idempotency (no double-earn), audit trail, financial compliance |
| Audit Logging | Tamper-proofing, long-term retention, disaster recovery for logs themselves |

> [!TIP]
> **Interview pro move:** After stating your functional and non-functional requirements, add *"There are also some cross-cutting concerns I'd want to address..."* and mention 2–3 relevant hidden requirements. This instantly signals senior-level thinking.

---

*Continue to [Part 3 →](./Part-3_Prioritization-Mistakes-and-Cheat-Sheet.md) — Requirement Prioritization, Common Mistakes, and the Reusable Cheat Sheet*
