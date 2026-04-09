# Part 1 — Mental Model, Week 1 Breakdown & Note-Taking Framework

---

## 1. The Mental Model for Joining a New Company

### How a 5 YOE Engineer Should Think

You are **not** starting from scratch. You already know how to write code, debug systems, and ship features. What you *don't* know is the **context** — the domain, the team's conventions, the historical decisions, the things that broke before.

Your job in the first 90 days is **context acquisition**, not proving yourself.

**The hierarchy of what actually matters:**

```
Week 1-2:  SURVIVE   → Set up, observe, take notes, ask questions
Week 3-4:  NAVIGATE  → Ship small things, understand the domain, build relationships
Month 2:   CONTRIBUTE → Take medium tickets, participate in design discussions
Month 3:   OWN       → Own a feature area, identify improvements, propose changes
```

### What Matters in the First 90 Days

| ✅ Actually Matters | ❌ Does Not Matter Yet |
|---------------------|----------------------|
| Understanding the **domain** (what does this business actually do?) | Memorizing the entire architecture |
| Knowing **2–3 core services** deeply | Understanding every microservice |
| Being able to **run the system locally** | Optimizing the local dev setup |
| Shipping **one small PR** in Week 2 | Shipping a large feature |
| Building **trust** with your immediate team | Networking with the whole org |
| Understanding the **deployment flow** end-to-end | Mastering the CI/CD pipeline internals |
| Knowing **who owns what** | Understanding every team's roadmap |
| Asking **targeted questions** | Asking questions you can Google |

### What Not to Optimize Too Early

> 🚫 **Do NOT do these in the first 2 weeks:**
> - Suggest architectural changes
> - Refactor code you just read for the first time
> - Try to "fix" the CI/CD pipeline
> - Propose new tools or frameworks
> - Have opinions about tech debt (you don't have enough context yet)
> - Compare things to your previous company out loud

Every codebase has ugly parts that exist for a reason you don't know yet. The first 90 days is **listen → understand → then (maybe) suggest**.

### What Success Looks Like

By the end of 90 days, a manager internally describes you as:

> *"They ramped up fast. They ask good questions. They shipped real work. They understand the domain. I trust them with a feature."*

That's it. That's the bar. Not "they rewrote the auth service" or "they introduced Kubernetes."

---

## 2. What to Prioritize in the First Week

### The Meta-Goal of Week 1

> **Goal**: Be able to answer "What does this company/team actually build, how does it run, and how do I contribute code?"

You will **not** understand the system by Friday. That's fine. You should understand **enough to not be lost in meetings**.

---

### Day 1 — Survive and Observe

| Aspect | Details |
|--------|---------|
| **Main Goal** | Get access, install tools, meet people, absorb context |
| **Your mindset** | You are a sponge. Absorb everything. Judge nothing. |

**What to do:**

- [ ] Complete all HR/IT onboarding (accounts, email, Slack, VPN, SSO)
- [ ] Get access to: **source code repos**, **CI/CD dashboards**, **cloud console**, **monitoring/logging tools**, **ticket board**
- [ ] Set up your IDE and clone the **main 2–3 repositories** your team owns
- [ ] Ask your manager: *"Which 2–3 services should I focus on first?"*
- [ ] Ask your manager: *"Who is the best person to pair with for context?"*
- [ ] Attend any intro meetings — take notes on **names, roles, what they own**
- [ ] Read any onboarding docs provided (skim, don't memorize — flag gaps for later)

**Questions to ask Day 1:**

| Ask | Why |
|-----|-----|
| "What are the 2–3 most important repos/services I should understand first?" | Prevents you from trying to learn everything |
| "What's the deployment process for getting code to production?" | Grounds your mental model immediately |
| "Is there a team glossary or acronym list?" | Saves hours of confusion |
| "What's the typical PR workflow?" | So your first PR doesn't violate unwritten conventions |
| "Who should I go to for quick questions vs. deep-dive questions?" | Helps you calibrate who to bother and when |

**What to save in notes:**

- Every acronym you hear and don't understand → add to your **Acronyms** note
- Names + what they own → add to **Team Map** note
- Tools and URLs you set up → add to **Local Setup** note
- Access requests still pending → add to **Blockers** note

**What to revisit later:**

- Architecture diagrams (skim today, revisit Day 3)
- Onboarding docs (you'll re-read these with more context next week)

**What not to worry about yet:**

- Understanding the database schema
- The CI/CD pipeline details
- Why certain design decisions were made
- How monitoring/alerting works

---

### Day 2 — Understand the Big Picture

| Aspect | Details |
|--------|---------|
| **Main Goal** | Build a mental map of the system: services, data flow, and deployment |
| **Your mindset** | Think in boxes and arrows. What talks to what? |

**What to do:**

- [ ] Ask for (or find) an **architecture diagram** — even a napkin sketch from a teammate
- [ ] If none exists, **draw one yourself** by asking: *"Can you walk me through how a request flows from the user to the database and back?"*
- [ ] Identify the **top 3 services** your team owns. For each, write down:
  - What does it do? (one sentence)
  - What does it talk to? (upstream/downstream)
  - What database/datastore does it use?
  - Where is the repo?
- [ ] Read the **README** of your team's main repo. Run nothing yet — just read.
- [ ] Skim the **recent merged PRs** (last 2 weeks) to see what kind of work the team does
- [ ] Identify the **primary programming language, framework, and key libraries** used

**Questions to ask Day 2:**

| Ask | Why |
|-----|-----|
| "Can you draw me the high-level architecture of our domain?" | Even an informal whiteboard session is worth more than any doc |
| "What's the most critical service we own and why?" | Tells you where the risk and complexity live |
| "What are the main data stores and how do they relate?" | Data model understanding unlocks everything else |
| "What's our on-call/incident process?" | Sets expectations for your future responsibilities |

**What to save in notes:**

- Architecture diagram (photo/screenshot/your sketch) → **Architecture** note
- Service table (name, purpose, repo, datastore) → **Services** note
- Key libraries and frameworks → **Tech Stack** note

**What to revisit later:**

- Database schemas and data models
- How services communicate (sync vs. async, REST vs. events)

**What not to worry about yet:**

- Understanding every service outside your team's domain
- Internal libraries or shared packages
- Performance characteristics of the system

---

### Day 3 — Get the System Running Locally

| Aspect | Details |
|--------|---------|
| **Main Goal** | Run the main service locally. Hit an endpoint. See logs. |
| **Your mindset** | Local setup is a gauntlet. Document every pain point. |

**What to do:**

- [ ] Follow the README setup instructions for the **primary service**
- [ ] If setup instructions are outdated/broken, **pair with a teammate** — don't waste hours alone
- [ ] Get the service running and **hit at least one API endpoint** (via Postman, curl, or the app's UI)
- [ ] Check that you can **see logs** locally
- [ ] Document every step that wasn't in the README:
  - Missing env vars
  - Docker / container requirements
  - Database seed/migration steps
  - Secrets or config files needed
- [ ] If you fixed setup issues, consider making your **first PR**: a README improvement

**Questions to ask Day 3:**

| Ask | Why |
|-----|-----|
| "What env vars / secrets do I need for local dev?" | These are almost never documented properly |
| "Do we use Docker Compose, or do I run services natively?" | Determines your local dev workflow |
| "Is there a shared dev/staging database or do I need a local one?" | Prevents you from accidentally hitting production data |
| "What do I do if local setup doesn't work?" | Identifies the tribal knowledge holder |

**What to save in notes:**

- Step-by-step setup (what actually worked, not what the README says) → **Local Setup** note
- Required env vars and where to get them → **Local Setup** note
- Common setup errors and fixes → **Debugging Tips** note

**What to revisit later:**

- Running the full suite of dependent services
- Integration test setup

**What not to worry about yet:**

- Running all microservices simultaneously
- Understanding the test framework deeply
- Performance profiling setup

---

### Day 4 — Read Real Code and Understand One Flow

| Aspect | Details |
|--------|---------|
| **Main Goal** | Trace one end-to-end request through the code. Understand the layers. |
| **Your mindset** | Pick ONE feature. Understand it top to bottom. |

**What to do:**

- [ ] Pick a **recent ticket** that was completed (ask your buddy/lead to suggest one)
- [ ] Read the **PR diff** for that ticket
- [ ] Trace the code path: **Controller → Service → Repository → Database**
- [ ] Identify the project's patterns:
  - How is dependency injection configured?
  - Where do business rules live?
  - How are errors handled?
  - How is authentication/authorization implemented?
  - What does the test structure look like?
- [ ] Write down the **code conventions** you observe:
  - Naming conventions
  - Folder structure
  - How DTOs/models are organized
  - Configuration patterns

**Questions to ask Day 4:**

| Ask | Why |
|-----|-----|
| "What's a good recent PR I can study to understand our patterns?" | Learning from real work beats reading docs |
| "How do we handle errors and validation?" | Error handling reveals architectural maturity |
| "Where do business rules/domain logic live?" | Tells you if it's anemic vs. rich domain |
| "How are database migrations handled?" | Critical for your first feature work |

**What to save in notes:**

- Code patterns and conventions → **Code Conventions** note
- Folder/project structure → **Architecture** note
- Error handling patterns → **Code Conventions** note
- Names of key classes / entry points → **Services** note

**What to revisit later:**

- Testing patterns and how to write your first test
- Authentication/authorization details
- Shared libraries and internal packages

**What not to worry about yet:**

- Understanding every design pattern choice
- Reading code of services your team doesn't own
- Understanding the full test suite

---

### Day 5 — Ship or Start Something Small

| Aspect | Details |
|--------|---------|
| **Main Goal** | Pick up your first ticket or ship a small contribution. |
| **Your mindset** | Nothing too big. A typo fix counts. A README update counts. Something real. |

**What to do:**

- [ ] Ask your lead for a **starter ticket** (bug fix, small feature, doc improvement)
- [ ] If no ticket is ready, find a **low-hanging fruit**:
  - Fix a typo in docs
  - Update an outdated README
  - Add a missing unit test
  - Fix a compiler warning
- [ ] Create your **first PR** following the team's PR conventions
- [ ] Pay attention to the **code review process**: who reviews, how long it takes, what gets commented on
- [ ] Attend any end-of-week team meetings — take notes on priorities and blockers
- [ ] Do a **personal Week 1 retro**:
  - What do I know?
  - What am I still confused about?
  - What should I focus on next week?

**Questions to ask Day 5:**

| Ask | Why |
|-----|-----|
| "Is there a good first ticket I can pick up?" | Shows initiative without overcommitting |
| "What are the PR conventions (reviewers, labels, branch naming)?" | Avoids embarrassing first PR mistakes |
| "What's the team's biggest priority this sprint?" | Aligns your learning with what matters now |
| "Is there anything I can pair on next week?" | Pairing is the fastest way to learn context |

**What to save in notes:**

- PR workflow and conventions → **Deployment Flow** note
- Sprint priorities and team focus → **Domain Understanding** note
- Your Week 1 retro → **Weekly Reviews** note

**What to revisit later:**

- Your Week 1 notes (re-read on Monday — things will make more sense)
- Architecture diagram (now you have code context)

**What not to worry about yet:**

- Taking on a "real" ticket
- Understanding sprint velocity or team processes deeply
- Knowing every team member's responsibilities

---

### Week 1 Summary Checklist

Before you leave on Friday, you should have:

- [ ] All accounts and access set up
- [ ] IDE configured, main repos cloned
- [ ] Primary service running locally
- [ ] A mental map of the top 3 services (what, why, where)
- [ ] Traced one request end-to-end through the code
- [ ] Read at least 3 recent PRs
- [ ] Notes started in at least 5 categories (see Section 3)
- [ ] Submitted or started your first PR
- [ ] Met your manager, buddy, and key teammates
- [ ] Identified 3 things you're still confused about (for next week)

---

## 3. The Core Categories I Should Build Notes Around

> **Rule**: If you hear something twice and don't understand it, write it down. If you look something up twice, write it down. Your notes are not documentation — they are your personal survival map.

Use whatever tool you prefer (Notion, Obsidian, Markdown files, Apple Notes). The tool doesn't matter. The **categories** and **consistency** do.

---

### Category 1: Business / Domain Understanding

| Aspect | Details |
|--------|---------|
| **What to write down** | What the company does, who the customers are, the core product flow, key business metrics, domain-specific terminology |
| **Example entries** | "Our platform connects merchants to payment gateways. A 'settlement' is when funds are transferred to the merchant's bank account after T+2 days." |
| **Why it matters** | Every technical decision is rooted in the business. You cannot design good solutions without understanding the domain. Engineers who understand the domain get trusted faster. |
| **How often to revisit** | Twice in Week 1, then weekly for the first month |

**Starter questions:**
- What is the core product and who uses it?
- What is the revenue model?
- What are the most important user workflows?
- What are the business KPIs the engineering team cares about?

---

### Category 2: Acronyms and Internal Terminology

| Aspect | Details |
|--------|---------|
| **What to write down** | Every acronym, internal name, or shorthand you don't immediately understand |
| **Example entries** | "**OMS** = Order Management System", "**T+2** = Transaction + 2 business days (settlement delay)", "**The Monolith** = Legacy PHP app being migrated" |
| **Why it matters** | Teams develop their own language. You will be lost in meetings if you don't decode this fast. |
| **How often to revisit** | Add to it daily in Week 1–2, then weekly |

**Format:**

```
| Acronym/Term | Full Name / Meaning              | Context/Where Used     |
|--------------|----------------------------------|------------------------|
| OMS          | Order Management System          | Core backend service   |
| PG           | Payment Gateway                  | Integration layer      |
| The Monolith | Legacy PHP app (being migrated)  | Sprint discussions     |
```

---

### Category 3: Architecture Overview

| Aspect | Details |
|--------|---------|
| **What to write down** | High-level system diagram (draw your own), request flow, sync vs. async communication paths, external integrations |
| **Example entries** | A diagram showing: "Mobile App → API Gateway → Order Service → Payment Service → Payment Gateway (3rd party). Events published to Kafka for Notification Service and Analytics." |
| **Why it matters** | This is your "map of the territory." Without it, you're navigating blind. |
| **How often to revisit** | Once in Week 1 (initial sketch), refine at end of Week 2, then monthly |

**What to capture:**
- Boxes: each service / major component
- Arrows: who calls whom, sync (REST/gRPC) vs. async (events/queues)
- Storage: which DB each service uses
- External: 3rd party integrations
- Mark what your **team owns** (highlight or color-code)

---

### Category 4: Services and Repositories

| Aspect | Details |
|--------|---------|
| **What to write down** | For each service your team owns: name, repo URL, purpose (one line), tech stack, owner, datastore |
| **Why it matters** | You need a quick-reference "phone book" of services when you're debugging or reading code |
| **How often to revisit** | Build in Week 1–2, update as you discover new services |

**Format:**

```
| Service         | Repo                        | Purpose                    | Stack       | DB         | Owner   |
|-----------------|-----------------------------|----------------------------|-------------|------------|---------|
| order-service   | github.com/co/order-svc     | Manages order lifecycle    | .NET 8      | PostgreSQL | Team A  |
| payment-worker  | github.com/co/payment-wkr   | Processes async payments   | .NET 8      | Redis + PG | Team A  |
| notification-svc| github.com/co/notif-svc     | Sends emails/SMS/push      | Node.js     | MongoDB    | Team B  |
```

---

### Category 5: Local Setup

| Aspect | Details |
|--------|---------|
| **What to write down** | Step-by-step commands to run each service locally. Include what actually worked, not what the README says. |
| **Example entries** | "1. Clone repo. 2. Copy `.env.example` → `.env`. 3. Set `DB_HOST=localhost`. 4. Run `docker compose up -d`. 5. Run `dotnet run`. 6. Hit `GET /health` to verify." |
| **Why it matters** | You will need to re-setup after a laptop wipe, branch switch, or helping a new joiner. This saves hours. |
| **How often to revisit** | Build in Week 1, update whenever something breaks |

---

### Category 6: Deployment Flow

| Aspect | Details |
|--------|---------|
| **What to write down** | How code gets from a PR merge to production. Every step. |
| **Example entries** | "PR merged → GitHub Actions runs tests → Docker image built → Pushed to ECR → ArgoCD deploys to staging → Manual approval → Deployed to prod → Datadog monitors for errors" |
| **Why it matters** | You will be deploying code soon. Understanding the pipeline prevents "I merged but nothing happened" moments. |
| **How often to revisit** | Learn the basics in Week 1, understand details in Week 3, revisit when your first deploy happens |

**What to capture:**
- Where are CI/CD configs? (`.github/workflows/`, Jenkinsfile, etc.)
- How are environments structured? (dev → staging → prod? feature branches?)
- How do you rollback a bad deploy?
- Is there a deploy schedule / freeze period?
- Who approves production deploys?

---

### Category 7: Team Members and Ownership

| Aspect | Details |
|--------|---------|
| **What to write down** | Name, role, what they own/know, best way to reach them |
| **Why it matters** | Knowing who to ask for what saves you hours of digging through code or docs. |
| **How often to revisit** | Build in Week 1, update as you meet more people |

**Format:**

```
| Name       | Role              | Owns / Knows Best          | Best Contact Method |
|------------|-------------------|----------------------------|---------------------|
| Priya      | Tech Lead         | Order service, architecture| Slack DM, mornings  |
| James      | Senior BE         | Payment integration        | Pairing sessions    |
| Maya       | DevOps            | CI/CD, infrastructure      | #devops channel     |
| Rahul      | Product Manager   | Roadmap, business context  | Stand-up, Slack     |
```

---

### Category 8: Important Recurring Meetings

| Aspect | Details |
|--------|---------|
| **What to write down** | Meeting name, cadence, purpose, whether you need to prepare anything |
| **Why it matters** | You need to know which meetings to actively engage in vs. passively attend |
| **How often to revisit** | Set up in Week 1, recalibrate after Week 3 |

**Format:**

```
| Meeting              | Cadence   | Purpose                          | My Role             |
|----------------------|-----------|----------------------------------|---------------------|
| Daily Standup        | Daily     | Status updates, blockers         | Share what I'm doing|
| Sprint Planning      | Bi-weekly | Pick work for next sprint        | Volunteer for tasks |
| Architecture Review  | Monthly   | Discuss system changes           | Listen + learn      |
| 1:1 with Manager     | Weekly    | Feedback, career, blockers       | Prepare talking pts |
| Incident Retro       | As needed | Post-mortem on outages           | Attend + take notes |
```

---

### Category 9: Frequently Used Commands

| Aspect | Details |
|--------|---------|
| **What to write down** | Commands you type more than twice. Build, run, test, deploy, debug commands. |
| **Why it matters** | Saves time. Reduces context-switching. Becomes your personal cheat sheet. |
| **How often to revisit** | Add to it continuously for the first month |

**Format:**

```bash
# Run the main service
cd order-service && dotnet run

# Run tests
dotnet test --filter "Category=Unit"

# Start dependencies (DB, Redis, RabbitMQ)
docker compose -f docker-compose.deps.yml up -d

# View recent logs
docker logs -f order-service --tail 100

# Connect to staging DB
psql -h staging-db.internal -U readonly -d orders

# Trigger a local migration
dotnet ef database update
```

---

### Category 10: CI/CD Flow

| Aspect | Details |
|--------|---------|
| **What to write down** | Pipeline stages, where configs live, how to debug a failed build, how to trigger a deploy |
| **Why it matters** | You will break a build. You need to know how to fix it without asking someone every time. |
| **How often to revisit** | Understand basics in Week 2, deep-dive when your first build breaks |

**What to capture:**
- CI tool (GitHub Actions, Jenkins, GitLab CI, etc.)
- Pipeline stages (lint → build → test → deploy)
- Where pipeline configs are stored
- How to re-run a failed job
- Common failure reasons and fixes
- How to deploy to staging vs. production

---

### Category 11: Debugging Tips

| Aspect | Details |
|--------|---------|
| **What to write down** | How to debug common issues. Logging, tracing, breakpoints, database inspection. |
| **Why it matters** | This is the knowledge that makes you fast. Every team has "tricks" for debugging their system. |
| **How often to revisit** | Add to it every time you debug something. This note grows over months. |

**Format:**

```
| Problem                  | How to Debug                                      |
|--------------------------|---------------------------------------------------|
| Order stuck in PENDING   | Check payment-worker logs, look for DLQ messages  |
| 500 on /api/orders       | Check order-service logs, likely DB connection     |
| Tests failing on CI      | Usually a timing issue — check for flaky tests doc |
| Can't connect to DB      | Check VPN is active + env vars are correct         |
```

---

### Category 12: Common Incidents and Pitfalls

| Aspect | Details |
|--------|---------|
| **What to write down** | Past outages, known fragile areas, things the team warns you about |
| **Example entries** | "The notification service sometimes drops messages under load — there's a retry mechanism but it's not reliable." |
| **Why it matters** | Knowing where the landmines are prevents you from stepping on them. Also helps in on-call. |
| **How often to revisit** | Add whenever you hear about an incident. Review before going on-call. |

**What to capture:**
- What broke?
- Root cause
- How it was fixed
- Is it likely to happen again?
- Any workaround in place?

---

### Note-Taking Summary

| Category | When to Start | Update Frequency | Priority |
|----------|--------------|-----------------|----------|
| Business/Domain | Day 1 | Weekly | 🔴 Critical |
| Acronyms | Day 1 | Daily (Week 1–2) | 🔴 Critical |
| Architecture | Day 2 | Bi-weekly | 🔴 Critical |
| Services & Repos | Day 2 | As discovered | 🟡 High |
| Local Setup | Day 3 | When things break | 🟡 High |
| Deployment Flow | Day 5 | Bi-weekly | 🟡 High |
| Team Map | Day 1 | Weekly | 🟡 High |
| Meetings | Day 1 | After Week 3 | 🟢 Medium |
| Commands | Day 3 | Continuously | 🟢 Medium |
| CI/CD Flow | Week 2 | Monthly | 🟢 Medium |
| Debugging Tips | Week 2 | Continuously | 🟡 High |
| Incidents | Week 2 | As they happen | 🟢 Medium |
